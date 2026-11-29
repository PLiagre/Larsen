using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le tir du tireur, en scène : un tireur fabriqué par le catalogue, à portée d'un héros d'essai, sur une horloge audio
    // posée par le test. Sa zone est un couloir vers le héros, qui se remplit depuis le tireur ; le trait du tir ne se voit
    // qu'entre son départ, sur le contretemps, et sa frappe ; le tir se pare, se renvoie et s'évite comme un coup. Le
    // lourd se pare de même : hors du temps la parade le bloque, sur le temps elle le renvoie. Chaque type fait entendre
    // sa note. Tous les chiffres
    // viennent des réglages livrés.
    public class TirDuTireurTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, 300);
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel l'ennemi décide : la frappe tombe ensuite sur un temps de son motif.
        const int TEMPS_DE_LA_DECISION = 8;
        // Les images d'un temps du morceau : le temps du jeu avance du même pas que l'horloge audio.
        const int IMAGES_PAR_TEMPS = 64;
        const float TOLERANCE = 1e-3f;

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        SourceAudioPosee source;
        readonly List<Object> aDetruire = new List<Object>();
        readonly List<IssueDuCoup> issues = new List<IssueDuCoup>();

        double DureeDUnTemps => 60.0 / temps.tempo;
        float DT => (float)(DureeDUnTemps / IMAGES_PAR_TEMPS);

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            var objet = new GameObject("Héros d'essai");
            aDetruire.Add(objet);
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);

            var morceau = new GameObject("Morceau d'essai", typeof(AudioSource));
            aDetruire.Add(morceau);
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            issues.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
        }

        // Pose l'horloge audio au temps `t` du morceau (un nombre de temps, fractions comprises).
        void PoserLHorloge(double t) => source.TempsDsp = horloge.Depart + t * DureeDUnTemps;

        // Un ennemi du type `type`, éveillé, à `distance` du héros vers +x, qui regarde le héros.
        ControleDeLEnnemi Fabriquer(string type, float distance)
        {
            var auSol = new Vector3(controle.transform.position.x + distance, AILLEURS.y, controle.transform.position.z);
            var ennemi = TroisEnnemisTests.CatalogueLivre().Fabriquer(type, auSol, controle, horloge, Vector3.left);
            aDetruire.Add(ennemi.gameObject);
            aDetruire.Add(ennemi.Zone.gameObject);
            ennemi.Automate.Eveiller();
            ennemi.UnCoupEstResolu += issues.Add;
            Physics.SyncTransforms();
            return ennemi;
        }

        // Une image au temps `t` : le héros, l'ennemi, puis sa zone, comme dans le jeu.
        void Image(ControleDeLEnnemi ennemi, double t)
        {
            PoserLHorloge(t);
            controle.Avancer(DT);
            ennemi.Avancer(DT);
            ennemi.Zone.Actualiser();
        }

        // Le tireur décide au milieu du temps de la décision : rend son attaque.
        AttaqueDeLEnnemi Decider(ControleDeLEnnemi ennemi)
        {
            Image(ennemi, TEMPS_DE_LA_DECISION + 0.5);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "l'ennemi n'a pas décidé son attaque : le test ne prouve rien");
            return ennemi.Automate.Attaque;
        }

        // ------------------------------- le couloir dessiné

        [Test]
        public void LeCouloirSeDessineVersLeHerosEtSeRemplitDepuisLeTireur()
        {
            var tireur = Fabriquer("tireur", 6);
            var r = tireur.reglages;
            var attaque = Decider(tireur);
            var zone = tireur.Zone;
            Assert.That(attaque.Forme, Is.EqualTo(FormeDeLaZone.Couloir));
            Assert.That(attaque.Direction.x, Is.EqualTo(-1).Within(TOLERANCE), "le couloir ne part pas vers le héros");
            var ou = controle.transform.position;
            Assert.That(attaque.Touche(new Vector2(ou.x, ou.z), controle.Corps.radius), Is.True, "le héros n'est pas dans le couloir");

            // Entre la décision et le temps du début, rien ne se voit.
            if (attaque.Debut > TEMPS_DE_LA_DECISION + 1)
            {
                Image(tireur, attaque.Debut - 0.25);
                Assert.That(zone.Visible, Is.False, "le couloir se voit avant le temps du début");
            }

            // À mi-annonce : le cadre entier, le remplissage à mi-longueur, tourné vers le héros.
            Image(tireur, (attaque.Debut + attaque.Frappe) / 2.0);
            Assert.That(zone.Visible, Is.True, "le couloir ne se voit pas à mi-annonce");
            Assert.That(zone.RenduDuContour.enabled && zone.RenduDuRemplissage.enabled, Is.True);
            Assert.That(zone.LongueurDuRemplissage, Is.EqualTo(r.longueurDeLaZone / 2).Within(TOLERANCE));
            Assert.That(zone.RenduDuRemplissage.transform.localScale, Is.EqualTo(new Vector3(1, 1, 0.5f)));
            Assert.That(Vector3.Angle(zone.transform.forward, Vector3.left), Is.LessThan(0.1f), "le couloir dessiné ne va pas vers le héros");
            Assert.That(zone.transform.position.x, Is.EqualTo(attaque.Centre.x).Within(TOLERANCE));
            Assert.That(zone.transform.position.y, Is.EqualTo(AILLEURS.y), "la zone a quitté le sol");

            // Les maillages ont les mesures des réglages : le cadre va de l'ennemi au bout du couloir, sur sa largeur.
            var cadre = zone.MaillageDuContour.bounds;
            Assert.That(cadre.size.z, Is.EqualTo(r.longueurDeLaZone).Within(TOLERANCE));
            Assert.That(cadre.size.x, Is.EqualTo(r.largeurDeLaZone).Within(TOLERANCE));
            Assert.That(cadre.min.z, Is.EqualTo(0).Within(TOLERANCE), "le couloir ne part pas de son origine");
            Assert.That(zone.MaillageDuRemplissage.bounds.size.z, Is.EqualTo(r.longueurDeLaZone).Within(TOLERANCE));
            foreach (var normale in zone.MaillageDuContour.normals) Assert.That(normale, Is.EqualTo(Vector3.up));
            foreach (var rendu in new[] { zone.RenduDuContour, zone.RenduDuRemplissage, zone.RenduDuTrait })
                Assert.That(rendu.sharedMaterial, Is.SameAs(TroisEnnemisTests.CatalogueLivre().matiereDuDanger), "un dessin du couloir n'a pas la matière du danger");
        }

        [Test]
        public void LeTraitNeSeVoitQuEntreLeDepartDuTirEtSaFrappe()
        {
            var tireur = Fabriquer("tireur", 6);
            var r = tireur.reglages;
            var attaque = Decider(tireur);
            var zone = tireur.Zone;
            double contretemps = attaque.Frappe - r.avanceDuDepart;

            Image(tireur, contretemps - 0.05);
            Assert.That(zone.Visible, Is.True);
            Assert.That(zone.TraitVisible, Is.False, "le trait se voit avant le départ du tir");
            Assert.That(zone.RenduDuTrait.enabled, Is.False);

            Image(tireur, contretemps);
            Assert.That(zone.TraitVisible, Is.True, "le trait ne se voit pas à l'instant où le tir part, sur le contretemps");
            Assert.That(zone.AvanceeDuTrait, Is.EqualTo(0).Within(TOLERANCE));

            Image(tireur, (contretemps + attaque.Frappe) / 2);
            Assert.That(zone.RenduDuTrait.enabled, Is.True);
            Assert.That(zone.AvanceeDuTrait, Is.EqualTo(r.longueurDeLaZone / 2).Within(TOLERANCE), "à mi-course, le trait n'est pas au milieu du couloir");
            Assert.That(zone.RenduDuTrait.transform.localPosition.z, Is.EqualTo(r.longueurDeLaZone / 2).Within(TOLERANCE));
            Assert.That(zone.RenduDuTrait.GetComponent<MeshFilter>().sharedMesh.bounds.extents.x, Is.EqualTo(r.rayonDuTrait).Within(TOLERANCE));

            // Après la résolution, tout est caché.
            Image(tireur, attaque.Frappe + 1);
            Assert.That(zone.Visible, Is.False, "le couloir se voit après le coup");
            Assert.That(zone.TraitVisible, Is.False);
            Assert.That(zone.RenduDuTrait.enabled, Is.False);
            Assert.That(issues, Has.Count.EqualTo(1));
        }

        // Des images sans que l'horloge audio bouge ne font avancer ni le couloir ni le trait.
        [Test]
        public void SansHorlogeQuiBougeLeTraitNAvancePas()
        {
            var tireur = Fabriquer("tireur", 6);
            var attaque = Decider(tireur);
            double instant = attaque.Frappe - tireur.reglages.avanceDuDepart / 2;
            Image(tireur, instant);
            float avancee = tireur.Zone.AvanceeDuTrait;
            float longueur = tireur.Zone.LongueurDuRemplissage;
            Assert.That(avancee, Is.GreaterThan(0));
            for (int i = 0; i < 100; i++) Image(tireur, instant);
            Assert.That(tireur.Zone.AvanceeDuTrait, Is.EqualTo(avancee));
            Assert.That(tireur.Zone.LongueurDuRemplissage, Is.EqualTo(longueur));
        }

        // ------------------------------- le tir se pare et se renvoie comme un coup

        // Mène l'attaque jusqu'après sa résolution ; `geste`, s'il y en a un, est pressé à `ecartEnTemps` du temps de la
        // frappe.
        IssueDuCoup Jouer(ControleDeLEnnemi ennemi, ActionDuHeros? geste, double ecartEnTemps, Vector2 marche = default)
        {
            var attaque = Decider(ennemi);
            double presse = attaque.Frappe + ecartEnTemps;
            bool fait = false;
            for (double t = TEMPS_DE_LA_DECISION + 0.5; t <= attaque.Frappe + 1; t += 1.0 / IMAGES_PAR_TEMPS)
            {
                if (geste.HasValue && !fait && t >= presse)
                {
                    PoserLHorloge(presse);
                    controle.Automate.Diriger(marche);
                    Assert.That(controle.Commander(geste.Value), Is.True, geste + " est refusé");
                    controle.Automate.Diriger(Vector2.zero);
                    fait = true;
                }
                Image(ennemi, t);
            }
            Assert.That(issues, Has.Count.EqualTo(1), "le coup ne s'est pas résolu une fois");
            return issues[0];
        }

        [Test]
        public void LeTirToucheLeHerosResteDansLeCouloir()
        {
            var tireur = Fabriquer("tireur", 6);
            Assert.That(Jouer(tireur, null, 0), Is.EqualTo(IssueDuCoup.Touche));
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie - tireur.reglages.degatsDuCoup));
        }

        [Test]
        public void UneParadeSurLeTempsRenvoieLeTirAuTireur()
        {
            var tireur = Fabriquer("tireur", 6);
            Assert.That(Jouer(tireur, ActionDuHeros.Parade, 0), Is.EqualTo(IssueDuCoup.Renvoye), "le tir ne se renvoie pas comme un coup");
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie));
            Assert.That(tireur.Automate.PointsDeVie, Is.EqualTo(tireur.reglages.pointsDeVie - tireur.reglages.degatsDuRenvoi), "le tir renvoyé ne blesse pas le tireur, à distance");
            Assert.That(tireur.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Etourdi));
        }

        [Test]
        public void UneParadeHorsDuTempsBloqueLeTir()
        {
            var tireur = Fabriquer("tireur", 6);
            // Pressée un quart de temps avant la frappe : hors de la fenêtre, mais encore en cours à la résolution.
            Assert.That(Jouer(tireur, ActionDuHeros.Parade, -0.25), Is.EqualTo(IssueDuCoup.Bloque));
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie));
        }

        [Test]
        public void UnDashDeCoteSortDuCouloir()
        {
            var tireur = Fabriquer("tireur", 6);
            // Le dash part sur le contretemps, de côté (+z) : hors du temps, il emporte le corps hors du couloir.
            Assert.That(Jouer(tireur, ActionDuHeros.Dash, -0.5, Vector2.up), Is.EqualTo(IssueDuCoup.Evite), "un pas de côté n'évite pas le tir");
        }

        // ------------------------------- le lourd

        // Hors du temps, la parade garde son effet entier face au lourd aussi : le tempo ne punit jamais.
        [Test]
        public void UneParadeHorsDuTempsBloqueAussiLeCoupDuLourd()
        {
            var lourd = Fabriquer("lourd", 2);
            Assert.That(Jouer(lourd, ActionDuHeros.Parade, -0.25), Is.EqualTo(IssueDuCoup.Bloque), "une parade hors du temps ne bloque pas le coup du lourd : le hors-temps est puni");
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie));
        }

        // Sans défense, le coup du lourd fait plus mal que celui du contact.
        [Test]
        public void LeCoupDuLourdRetireSesDegats()
        {
            var lourd = Fabriquer("lourd", 2);
            Assert.That(Jouer(lourd, null, 0), Is.EqualTo(IssueDuCoup.Touche));
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie - lourd.reglages.degatsDuCoup));
        }

        [Test]
        public void UneParadeSurLeTempsRenvoieLeCoupDuLourd()
        {
            var lourd = Fabriquer("lourd", 2);
            Assert.That(Jouer(lourd, ActionDuHeros.Parade, 0), Is.EqualTo(IssueDuCoup.Renvoye));
            Assert.That(lourd.Automate.PointsDeVie, Is.EqualTo(lourd.reglages.pointsDeVie - lourd.reglages.degatsDuRenvoi));
        }

        [Test]
        public void LeLourdFrappeUnTempsSurDeuxApresUneLongueAnnonce()
        {
            var lourd = Fabriquer("lourd", 2);
            var attaque = Decider(lourd);
            Assert.That(attaque.Frappe % lourd.reglages.periodeDuMotif, Is.EqualTo(lourd.reglages.tempsDuMotif[0]));
            Assert.That(attaque.Frappe - attaque.Debut, Is.EqualTo(lourd.reglages.tempsDAnnonce));
            Assert.That(attaque.Rayon, Is.EqualTo(lourd.reglages.rayonDeLaZone));
            Image(lourd, (attaque.Debut + attaque.Frappe) / 2.0);
            Assert.That(lourd.Zone.RayonDuRemplissage, Is.EqualTo(lourd.reglages.rayonDeLaZone / 2).Within(TOLERANCE));
            Assert.That(lourd.Zone.RenduDuTrait, Is.Null, "une zone en disque a un trait");
        }

        // ------------------------------- la note de chaque type

        [TestCase("contact", 1)]
        [TestCase("lourd", 1)]
        [TestCase("tireur", 2)]
        public void ChaqueTypeFaitEntendreSaNoteASonAnnonceEtLeTireurASonTir(string type, int notes)
        {
            var ennemi = Fabriquer(type, type == "tireur" ? 6 : 2);
            var attaque = Decider(ennemi);
            Assert.That(ennemi.SonsJoues, Is.EqualTo(attaque.Debut <= TEMPS_DE_LA_DECISION ? 1 : 0));
            Image(ennemi, attaque.Debut + 0.1);
            Assert.That(ennemi.SonsJoues, Is.EqualTo(1), "l'annonce commencée ne fait pas entendre la note du " + type);
            Image(ennemi, attaque.Debut + 0.2);
            Assert.That(ennemi.SonsJoues, Is.EqualTo(1), "la note de l'annonce sonne à chaque image");
            Image(ennemi, attaque.Frappe - 0.1);
            Assert.That(ennemi.SonsJoues, Is.EqualTo(notes), type == "tireur" ? "le tir parti ne s'entend pas" : "un coup de mêlée fait entendre un tir");
            Image(ennemi, attaque.Frappe + 1);
            Assert.That(ennemi.SonsJoues, Is.EqualTo(notes));
        }

        // ------------------------------- la zone part avec l'ennemi

        [Test]
        public void LaZoneDUnEnnemiFabriquePartAvecLui()
        {
            var tireur = Fabriquer("tireur", 6);
            var zone = tireur.Zone.gameObject;
            Object.DestroyImmediate(tireur.gameObject);
            Assert.That(zone == null, Is.True, "la zone d'un ennemi détruit reste au sol");
        }
    }
}
