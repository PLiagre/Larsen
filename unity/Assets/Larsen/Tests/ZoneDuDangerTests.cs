using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La zone du danger au sol : elle apparaît au temps où l'annonce commence, se remplit jusqu'au temps de la frappe
    // et se cache quand le coup est résolu, le tout lu sur une horloge audio que le test déplace (jamais sur les
    // images). Elle se pose sur le centre de l'attaque, fabrique ses maillages une fois avec les réglages de l'ennemi,
    // et prend la matière du danger, verte, quand le corps de l'ennemi reste froid. Le héros, le morceau, l'ennemi et la
    // zone sont posés loin de l'arène et détruits après chaque test. Tous les chiffres viennent des réglages livrés.
    public class ZoneDuDangerTests
    {
        static readonly Vector3 AILLEURS = new Vector3(300, 0, -300);
        const int FREQUENCE = 48000;
        const string CHEMIN_DU_DANGER = "Assets/Larsen/Rendu/Danger.mat";
        const string CHEMIN_DE_L_ENNEMI = "Assets/Larsen/Rendu/Ennemi.mat";
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");
        // Le temps du morceau où l'ennemi décide son attaque, à mi-chemin du temps d'avant : l'annonce commence ici.
        const int TEMPS_DU_DEBUT = 8;
        const int TEMPS_DE_LA_DECISION_EN_DEMI_TEMPS = 15;
        // La hauteur où le test pose la zone : l'objet suit l'attaque en x et en z, et garde ce y.
        const float HAUTEUR_DU_SOL = 0.25f;

        // Une horloge audio arrêtée, que le test pose où il veut.
        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ReglagesDeLEnnemi reglagesDeLEnnemi;
        ControleDuHeros controle;
        ControleDeLEnnemi ennemi;
        HorlogeDuMorceau horloge;
        ZoneDuDanger zone;
        Material danger;
        SourceAudioPosee source;
        readonly List<GameObject> poses = new List<GameObject>();

        long EchantillonsParTemps => (long)Math.Round(60.0 / temps.tempo * FREQUENCE);
        long Debut => TEMPS_DU_DEBUT * EchantillonsParTemps;
        long Frappe => (TEMPS_DU_DEBUT + reglagesDeLEnnemi.tempsDAnnonce) * EchantillonsParTemps;
        long Decision => TEMPS_DE_LA_DECISION_EN_DEMI_TEMPS * EchantillonsParTemps / 2;

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            reglagesDeLEnnemi = EnnemiTests.ReglageLivre();
            danger = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DANGER);
            Assert.That(danger, Is.Not.Null, "la matière du danger n'est pas à " + CHEMIN_DU_DANGER);

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);

            var objet = Poser(new GameObject("Héros d'essai"));
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.horloge = horloge;
            controle.Placer(AILLEURS + Vector3.up);

            var corps = Poser(new GameObject("Ennemi d'essai"));
            corps.AddComponent<MeshFilter>();
            corps.AddComponent<MeshRenderer>();
            ennemi = corps.AddComponent<ControleDeLEnnemi>();
            ennemi.reglages = reglagesDeLEnnemi;
            ennemi.heros = controle;
            ennemi.horloge = horloge;
            // À mi-portée de déclenchement : l'ennemi frappe sans approcher.
            PoserLEnnemi(controle.transform.position + Vector3.right * (reglagesDeLEnnemi.porteeDeDeclenchement * 0.8f));

            var plan = Poser(new GameObject("Zone du danger d'essai"));
            plan.transform.position = AILLEURS + Vector3.up * HAUTEUR_DU_SOL;
            zone = plan.AddComponent<ZoneDuDanger>();
            zone.ennemi = ennemi;
            zone.matiere = danger;
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Ranger()
        {
            // Hors du jeu, la destruction d'un composant n'appelle pas son `OnDestroy` : les maillages se rendent à la main.
            if (zone != null)
            {
                if (zone.MaillageDuContour != null) Object.DestroyImmediate(zone.MaillageDuContour);
                if (zone.MaillageDuRemplissage != null) Object.DestroyImmediate(zone.MaillageDuRemplissage);
            }
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
            Object.DestroyImmediate(reglagesDeLEnnemi);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        void PoserLEnnemi(Vector3 position)
        {
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = position;
            ennemi.CorpsDeLEnnemi.enabled = true;
            Physics.SyncTransforms();
        }

        void PoserLHorloge(long echantillons) => source.TempsDsp = horloge.Depart + (double)echantillons / FREQUENCE;

        // Une image : l'horloge posée, l'ennemi qui avance, puis la zone, qui passe après lui.
        void Image(long echantillons, float dt = 1f / 60)
        {
            PoserLHorloge(echantillons);
            ennemi.Avancer(dt);
            zone.Actualiser();
        }

        // L'ennemi décide son attaque au milieu du temps qui précède le début de l'annonce.
        void Decider()
        {
            Image(Decision);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "l'ennemi n'a pas décidé son attaque : le test ne prouve rien");
            Assert.That(ennemi.Automate.Attaque.Debut, Is.EqualTo(TEMPS_DU_DEBUT), "l'annonce ne commence pas au temps attendu");
        }

        void EstCachee(string quand)
        {
            Assert.That(zone.Visible, Is.False, "la zone se voit " + quand);
            Assert.That(zone.RenduDuContour.enabled, Is.False, "le contour est allumé " + quand);
            Assert.That(zone.RenduDuRemplissage.enabled, Is.False, "le remplissage est allumé " + quand);
            Assert.That(zone.RayonDuRemplissage, Is.EqualTo(0), "le remplissage a un rayon " + quand);
        }

        void EstVisible(string quand)
        {
            Assert.That(zone.Visible, Is.True, "la zone ne se voit pas " + quand);
            Assert.That(zone.RenduDuContour.enabled, Is.True, "le contour est éteint " + quand);
            Assert.That(zone.RenduDuRemplissage.enabled, Is.True, "le remplissage est éteint " + quand);
        }

        [Test]
        public void AvantLAnnonceLaZoneEstCacheeLEnnemiLoinDuHeros()
        {
            PoserLEnnemi(controle.transform.position + Vector3.right * (reglagesDeLEnnemi.porteeDeDeclenchement * 4));
            Image(Decision);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Attente), "l'ennemi lointain n'attend pas : le test ne prouve rien");
            EstCachee("alors que l'ennemi attend, loin du héros");
            ennemi.Automate.Eveiller();
            Image(Decision);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "l'ennemi lointain a décidé son attaque : le test ne prouve rien");
            EstCachee("alors que l'ennemi approche, loin du héros");
        }

        [Test]
        public void AvantLePremierTempsLaZoneEstCachee()
        {
            Image(-EchantillonsParTemps);
            Assert.That(horloge.Commence, Is.False, "le morceau a commencé : le test ne prouve rien");
            EstCachee("avant le premier temps du morceau");
        }

        [Test]
        public void SansRienFaireLaZoneEstCachee()
        {
            zone.Actualiser();
            EstCachee("à la première image");
        }

        [Test]
        public void LaZoneSeVoitDuTempsDuDebutVideSeRempliJusquAuTempsDeLaFrappeEtSeCacheAuCoup()
        {
            Decider();
            EstCachee("entre la décision et le temps du début");
            Image(Debut - 1);
            EstCachee("un échantillon avant le temps du début");

            Image(Debut);
            EstVisible("au temps du début");
            Assert.That(zone.RayonDuRemplissage, Is.EqualTo(0).Within(1e-4), "le remplissage n'est pas vide au temps du début");

            Image((Debut + Frappe) / 2);
            EstVisible("à mi-annonce");
            Assert.That(zone.RayonDuRemplissage, Is.EqualTo(reglagesDeLEnnemi.rayonDeLaZone / 2).Within(1e-4), "le remplissage n'est pas à moitié à mi-annonce");
            Assert.That(zone.RenduDuRemplissage.transform.localScale.x, Is.EqualTo(0.5f).Within(1e-4), "l'échelle du remplissage en x ne suit pas la part remplie");
            Assert.That(zone.RenduDuRemplissage.transform.localScale.z, Is.EqualTo(0.5f).Within(1e-4), "l'échelle du remplissage en z ne suit pas la part remplie");
            Assert.That(zone.RenduDuRemplissage.transform.localScale.y, Is.EqualTo(1), "le remplissage change d'échelle en y");
            Assert.That(zone.RenduDuContour.transform.localScale, Is.EqualTo(Vector3.one), "le contour change d'échelle");

            Image(Frappe);
            EstVisible("au temps de la frappe");
            Assert.That(zone.RayonDuRemplissage, Is.EqualTo(reglagesDeLEnnemi.rayonDeLaZone).Within(1e-4), "le remplissage n'est pas plein au temps de la frappe");

            Image(Frappe + (long)(0.2 * FREQUENCE));
            Assert.That(ennemi.CoupsResolus, Is.EqualTo(1), "le coup ne s'est pas résolu : le test ne prouve rien");
            EstCachee("après la résolution du coup");
        }

        [Test]
        public void VisibleLaZoneEstSurLeCentreDeLAttaqueEtPorteLaMatiereDuDanger()
        {
            Decider();
            Image((Debut + Frappe) / 2);
            var centre = ennemi.Automate.Attaque.Centre;
            Assert.That(zone.transform.position.x, Is.EqualTo(centre.x).Within(1e-4), "la zone n'est pas sur le centre de l'attaque en x");
            Assert.That(zone.transform.position.z, Is.EqualTo(centre.y).Within(1e-4), "la zone n'est pas sur le centre de l'attaque en z");
            Assert.That(zone.transform.position.y, Is.EqualTo(AILLEURS.y + HAUTEUR_DU_SOL), "la zone a quitté le sol en y");
            Assert.That(zone.RenduDuContour.sharedMaterial, Is.SameAs(danger), "le contour n'a pas la matière du danger");
            Assert.That(zone.RenduDuRemplissage.sharedMaterial, Is.SameAs(danger), "le remplissage n'a pas la matière du danger");
            Assert.That(zone.RenduDuContour.transform.localPosition.y, Is.EqualTo(reglagesDeLEnnemi.hauteurDeLaZone), "le contour n'est pas à la hauteur réglée");
            Assert.That(zone.RenduDuRemplissage.transform.localPosition.y, Is.EqualTo(reglagesDeLEnnemi.hauteurDeLaZone), "le remplissage n'est pas à la hauteur réglée");
            Assert.That(zone.transform.childCount, Is.EqualTo(2), "la zone n'a pas ses deux dessins");
        }

        [Test]
        public void LaZoneNeBougePasQuandSeulesLesImagesPassent()
        {
            Decider();
            Image((Debut + Frappe) / 2);
            float rayon = zone.RayonDuRemplissage;
            var place = zone.transform.position;
            Assert.That(rayon, Is.GreaterThan(0), "le remplissage est vide à mi-annonce : le test ne prouve rien");
            for (int i = 0; i < 100; i++)
            {
                ennemi.Avancer(1f / 60);
                zone.Actualiser();
            }
            Assert.That(zone.RayonDuRemplissage, Is.EqualTo(rayon), "le remplissage a grandi avec les images alors que l'horloge audio n'a pas bougé");
            Assert.That(zone.transform.position, Is.EqualTo(place), "la zone a bougé avec les images");
            Assert.That(ennemi.CoupsResolus, Is.EqualTo(0), "le coup s'est résolu avec les images");
        }

        // Le plus petit et le plus grand rayon des sommets, dans le plan x, z ; tous les sommets sont à plat.
        static (float petit, float grand) Rayons(Mesh maillage)
        {
            float petit = float.MaxValue, grand = 0;
            foreach (var s in maillage.vertices)
            {
                Assert.That(s.y, Is.EqualTo(0), "le maillage de " + maillage.name + " n'est pas plat");
                float rayon = new Vector2(s.x, s.z).magnitude;
                petit = Mathf.Min(petit, rayon);
                grand = Mathf.Max(grand, rayon);
            }
            return (petit, grand);
        }

        // Les normales vont vers le haut, et chaque triangle, vu d'en haut, est dans le sens que Unity affiche.
        static void RegardeVersLeHaut(Mesh maillage)
        {
            foreach (var n in maillage.normals)
                Assert.That(n, Is.EqualTo(Vector3.up), "une normale de " + maillage.name + " ne va pas vers le haut");
            var sommets = maillage.vertices;
            var indices = maillage.triangles;
            Assert.That(indices.Length, Is.GreaterThan(0), "le maillage de " + maillage.name + " n'a aucun triangle");
            for (int t = 0; t < indices.Length; t += 3)
            {
                var a = sommets[indices[t]];
                var face = Vector3.Cross(sommets[indices[t + 1]] - a, sommets[indices[t + 2]] - a);
                Assert.That(face.y, Is.GreaterThan(0), "le triangle " + t / 3 + " de " + maillage.name + " est à l'envers ou dégénéré");
            }
        }

        [Test]
        public void LeMaillageReprendLesReglagesEtSesNormalesVontVersLeHaut()
        {
            zone.Actualiser();
            var r = reglagesDeLEnnemi;
            Assert.That(zone.MaillageDuContour, Is.Not.Null, "le contour n'a pas de maillage");
            Assert.That(zone.MaillageDuRemplissage, Is.Not.Null, "le remplissage n'a pas de maillage");

            var contour = Rayons(zone.MaillageDuContour);
            Assert.That(contour.grand, Is.EqualTo(r.rayonDeLaZone).Within(1e-4), "le contour n'a pas le rayon extérieur réglé");
            Assert.That(contour.petit, Is.EqualTo(r.rayonDeLaZone - r.epaisseurDuContour).Within(1e-4), "le contour n'a pas le rayon intérieur réglé");
            Assert.That(zone.MaillageDuContour.vertexCount, Is.EqualTo(2 * r.segmentsDeLaZone), "le contour n'a pas deux sommets par segment");
            Assert.That(zone.MaillageDuContour.triangles.Length, Is.EqualTo(6 * r.segmentsDeLaZone), "le contour n'a pas deux triangles par segment");
            RegardeVersLeHaut(zone.MaillageDuContour);

            var disque = Rayons(zone.MaillageDuRemplissage);
            Assert.That(disque.grand, Is.EqualTo(r.rayonDeLaZone).Within(1e-4), "le remplissage n'a pas le rayon réglé");
            Assert.That(zone.MaillageDuRemplissage.vertexCount, Is.EqualTo(r.segmentsDeLaZone + 1), "le remplissage n'a pas un sommet par segment et son centre");
            Assert.That(zone.MaillageDuRemplissage.triangles.Length, Is.EqualTo(3 * r.segmentsDeLaZone), "le remplissage n'a pas un triangle par segment");
            RegardeVersLeHaut(zone.MaillageDuRemplissage);
        }

        [Test]
        public void UnRayonDoubleDansLeReglageAgrandiLeContourEtLeRemplissage()
        {
            reglagesDeLEnnemi.rayonDeLaZone *= 2;
            zone.Actualiser();
            var r = reglagesDeLEnnemi;
            Assert.That(Rayons(zone.MaillageDuContour).grand, Is.EqualTo(r.rayonDeLaZone).Within(1e-4), "le contour ne suit pas le rayon doublé");
            Assert.That(Rayons(zone.MaillageDuContour).petit, Is.EqualTo(r.rayonDeLaZone - r.epaisseurDuContour).Within(1e-4), "le bord intérieur ne suit pas le rayon doublé");
            Assert.That(Rayons(zone.MaillageDuRemplissage).grand, Is.EqualTo(r.rayonDeLaZone).Within(1e-4), "le remplissage ne suit pas le rayon doublé");
        }

        [Test]
        public void LesDeuxMaillagesSontFabriquesUneSeuleFois()
        {
            zone.Actualiser();
            var contour = zone.MaillageDuContour;
            var remplissage = zone.MaillageDuRemplissage;
            var rendus = (zone.RenduDuContour, zone.RenduDuRemplissage);
            Assert.That(contour, Is.Not.Null);
            Assert.That(remplissage, Is.Not.Null);
            Assert.That(contour, Is.Not.SameAs(remplissage), "le contour et le remplissage partagent un maillage");

            Decider();
            Image((Debut + Frappe) / 2);
            Image(Frappe);
            zone.Actualiser();
            Assert.That(zone.MaillageDuContour, Is.SameAs(contour), "le maillage du contour est refabriqué");
            Assert.That(zone.MaillageDuRemplissage, Is.SameAs(remplissage), "le maillage du remplissage est refabriqué");
            Assert.That(zone.RenduDuContour, Is.SameAs(rendus.RenduDuContour), "le contour est refabriqué");
            Assert.That(zone.RenduDuRemplissage, Is.SameAs(rendus.RenduDuRemplissage), "le remplissage est refabriqué");
            Assert.That(zone.transform.childCount, Is.EqualTo(2), "la zone a fabriqué d'autres enfants");
        }

        // La teinte du vert spectral, en degrés : entre le vert et le cyan, jamais vers le jaune ni vers le bleu.
        const float TEINTE_MIN_DU_VERT = 90;
        const float TEINTE_MAX_DU_VERT = 180;

        [Test]
        public void LaMatiereDuDangerEstTransparenteEtVerteEtCelleDeLEnnemiFroideEtSombre()
        {
            Assert.That(danger.GetFloat("_Surface"), Is.EqualTo(1), "la matière du danger n'est pas transparente");
            var vert = danger.GetColor(COULEUR);
            Assert.That(vert.g, Is.GreaterThan(vert.r), "le vert du danger ne domine pas le rouge");
            Assert.That(vert.g, Is.GreaterThan(vert.b), "le vert du danger ne domine pas le bleu");
            Color.RGBToHSV(vert, out float teinte, out _, out _);
            Assert.That(teinte * 360, Is.InRange(TEINTE_MIN_DU_VERT, TEINTE_MAX_DU_VERT), "la teinte du danger n'est pas celle d'un vert spectral");

            var corps = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DE_L_ENNEMI);
            Assert.That(corps, Is.Not.Null, "la matière de l'ennemi n'est pas à " + CHEMIN_DE_L_ENNEMI);
            var froide = corps.GetColor(COULEUR);
            Assert.That(froide.b, Is.GreaterThan(froide.r), "le corps de l'ennemi n'est pas froid");
            Assert.That(froide.b, Is.GreaterThan(froide.g), "le vert domine le corps de l'ennemi : il tire vers la couleur du danger");
            Assert.That(Mathf.Max(froide.r, froide.g, froide.b), Is.LessThan(0.5f), "le corps de l'ennemi n'est pas sombre");
        }
    }
}
