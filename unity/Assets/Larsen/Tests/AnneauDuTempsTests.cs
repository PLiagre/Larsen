using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Larsen.Coeur;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'anneau du temps sous le héros ne se montre qu'à la réussite. Battement au sol caché (le départ) : aucun rendu
    // allumé sans geste, ni après des gestes hors du temps ; un geste sur le temps l'allume à l'image de sa pression, à la
    // taille de l'éclat et blanchi, et il s'éteint quand l'horloge audio a avancé de `dureeDeLEclat`, quelles que soient
    // les images. Le seul son d'un geste juste est la banque `geste_juste` du Studio : l'anneau n'en a pas à lui.
    // Battement affiché : l'anneau se montre et bat sur l'horloge audio comme avant. Il suit le héros, a le maillage et la
    // matière que les réglages disent. L'horloge audio est posée là où le test la veut et n'avance que quand il la déplace.
    // Le héros, le morceau et l'anneau sont posés loin de l'arène et détruits après chaque test. Tous les chiffres viennent
    // des réglages livrés.
    public class AnneauDuTempsTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);
        const string CHEMIN_DE_LA_MATIERE = "Assets/Larsen/Rendu/Anneau.mat";
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");
        // Le temps du morceau où les gestes se jouent : assez loin du départ pour que rien ne tombe avant.
        const int TEMPS_VISE = 8;
        const double TOLERANCE = 1e-5;
        // La fiche : 600 temps sans geste, vingt gestes hors du temps.
        const int TEMPS_SANS_GESTE = 600;
        const int GESTES_HORS_DU_TEMPS = 20;
        // Une image du jeu à soixante par seconde, et le plus d'images qu'un geste peut mettre à finir avant le suivant.
        const float UNE_IMAGE_S = 1f / 60f;
        const int IMAGES_MAX_ENTRE_DEUX_GESTES = 600;

        // Une horloge audio arrêtée, que le test pose où il veut.
        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence { get; }
            public SourceAudioPosee(int frequence) { Frequence = frequence; }
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        PreferencesDuTemps preferences;
        AnneauDuTemps anneau;
        SourceAudioPosee source;
        readonly List<GameObject> poses = new List<GameObject>();

        double DureeDUnTemps => 60.0 / temps.tempo;
        // Le demi-temps : le plus loin qu'un geste puisse être d'un temps.
        double DemiTempsMs => DureeDUnTemps * 1000 / 2;
        MeshRenderer Rendu => anneau.GetComponent<MeshRenderer>();

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();

            var objet = Poser(new GameObject("Héros d'essai"));
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);
            dashsPartis = 0;
            controle.UnGesteEstJuge += CompterLesDashs;

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            // Les préférences de départ, sans fichier : le battement au sol est caché, comme au premier lancement.
            preferences = new PreferencesDuTemps(temps, null);
            horloge.UtiliserLesPreferences(preferences);
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            var cercle = Poser(new GameObject("Anneau d'essai", typeof(MeshFilter), typeof(MeshRenderer)));
            cercle.transform.position = AILLEURS;
            anneau = cercle.AddComponent<AnneauDuTemps>();
            anneau.heros = controle;
            anneau.horloge = horloge;
            var matiere = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DE_LA_MATIERE);
            Assert.That(matiere, Is.Not.Null, "la matière de l'anneau n'est pas à " + CHEMIN_DE_LA_MATIERE);
            Rendu.sharedMaterial = matiere;
            anneau.Brancher();
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // Pose l'horloge audio à `ecartMs` du temps visé.
        void PoserLHorloge(double ecartMs) => PoserLHorloge(TEMPS_VISE, ecartMs);

        // Pose l'horloge audio à `ecartMs` du temps `k` du morceau.
        void PoserLHorloge(int k, double ecartMs) =>
            source.TempsDsp = horloge.Depart + k * DureeDUnTemps + ecartMs / 1000;

        // Un dash pressé : un geste du héros, jugé à l'horloge audio du moment.
        void Presser()
        {
            controle.Automate.Diriger(Vector2.left);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash est refusé");
        }

        // Un dash pressé dès que le héros peut repartir : les images passent (le héros avance), l'horloge audio ne bouge
        // pas. Une pression refusée pendant le dash d'avant est gardée et part d'elle-même à sa fin : le dash est pressé une
        // fois, puis les images passent jusqu'à ce qu'il parte, de l'appel ou de l'appui gardé, sans pression de plus qui
        // ferait partir un dash de trop.
        void PresserDesQuePossible()
        {
            controle.Automate.Diriger(Vector2.left);
            int numero = dashsPartis;
            if (controle.Commander(ActionDuHeros.Dash)) return;
            for (int i = 0; i < IMAGES_MAX_ENTRE_DEUX_GESTES; i++)
            {
                controle.Avancer(UNE_IMAGE_S);
                anneau.Actualiser();
                if (dashsPartis != numero) return;
                if (!controle.Appui.Garde && controle.Commander(ActionDuHeros.Dash)) return;
            }
            Assert.Fail("le dash n'a pas pu repartir en " + IMAGES_MAX_ENTRE_DEUX_GESTES + " images");
        }

        // Les dashs partis, comptés à leur annonce : un dash gardé s'annonce quand il part.
        int dashsPartis;
        void CompterLesDashs(GesteDuHeros geste)
        {
            if (geste.Action == ActionDuHeros.Dash) dashsPartis++;
        }

        Color CouleurPeinte()
        {
            var bloc = new MaterialPropertyBlock();
            Rendu.GetPropertyBlock(bloc);
            return bloc.GetColor(COULEUR);
        }

        // Les instants, sur `nombre` temps depuis le premier, où l'anneau sans geste se dessine : pile sur chaque temps, au
        // milieu de son battement et à un demi-temps.
        List<string> AllumesSansGeste(int nombre)
        {
            var allumes = new List<string>();
            double battementMs = DureeDUnTemps * 1000 * temps.dureeDuBattement;
            var ecarts = new[] { 0, battementMs / 2, DemiTempsMs };
            for (int k = 0; k < nombre; k++)
            {
                foreach (double ecart in ecarts)
                {
                    PoserLHorloge(k, ecart);
                    anneau.Actualiser();
                    if (Rendu.enabled) allumes.Add("temps " + k + " + " + ecart.ToString("0.#") + " ms");
                }
            }
            return allumes;
        }

        // ------------------------------- le battement caché : rien sans geste juste

        [Test]
        public void BattementCacheLAnneauNeSeDessineJamaisSansGeste()
        {
            Assert.That(preferences.BattementAuSol, Is.False, "le battement au sol est affiché au départ : le test ne prouve rien");
            var allumes = AllumesSansGeste(TEMPS_SANS_GESTE);
            Assert.That(allumes, Is.Empty, "l'anneau se dessine sans geste juste : " + string.Join(", ", allumes.GetRange(0, Mathf.Min(5, allumes.Count))));
        }

        // Le même contrôle sur un anneau au battement affiché le voit allumé : il sait échouer.
        [Test]
        public void LeControleDuSolNuVoitUnAnneauAuBattementAffiche()
        {
            preferences.BattementAuSol = true;
            Assert.That(AllumesSansGeste(TEMPS_SANS_GESTE), Has.Count.EqualTo(TEMPS_SANS_GESTE * 3), "le contrôle ne voit pas un anneau qui se dessine");
        }

        [Test]
        public void VingtGestesHorsDuTempsNeMontrentRien()
        {
            PoserLHorloge(DemiTempsMs);
            anneau.Actualiser();
            Assert.That(anneau.Allume, Is.False);

            int juges = 0, surLeTemps = 0;
            System.Action<GesteDuHeros> compter = geste =>
            {
                juges++;
                if (geste.SurLeTemps) surLeTemps++;
            };
            controle.UnGesteEstJuge += compter;
            for (int i = 0; i < GESTES_HORS_DU_TEMPS; i++)
            {
                PresserDesQuePossible();
                Assert.That(anneau.Allume, Is.False, "le geste hors du temps n° " + (i + 1) + " allume l'anneau");
                anneau.Actualiser();
                Assert.That(anneau.Allume, Is.False, "l'anneau s'allume après le geste hors du temps n° " + (i + 1));
            }
            controle.UnGesteEstJuge -= compter;

            Assert.That(juges, Is.EqualTo(GESTES_HORS_DU_TEMPS), "les vingt gestes ne sont pas tous jugés : le test ne prouve rien");
            Assert.That(surLeTemps, Is.EqualTo(0), "un geste à un demi-temps est jugé sur le temps : le test ne prouve rien");
            Assert.That(anneau.EclatEnCours, Is.False);
            Assert.That(Rendu.HasPropertyBlock(), Is.False, "la couleur de l'anneau a changé hors du temps");
        }

        // ------------------------------- l'éclat d'un geste juste

        [Test]
        public void UnGesteSurLeTempsLAllumeALImageDeLaPression()
        {
            PoserLHorloge(0);
            anneau.Actualiser();
            Assert.That(anneau.Allume, Is.False, "l'anneau se dessine avant le geste");

            // Aucun `Actualiser` entre la pression et la lecture : l'anneau s'allume dans l'appel même qui juge le geste.
            Presser();

            Assert.That(anneau.EclatEnCours, Is.True);
            Assert.That(anneau.Allume, Is.True, "le geste juste n'allume pas l'anneau à l'image de sa pression");
            Assert.That(anneau.Taille, Is.EqualTo(1 + temps.tailleDeLEclat).Within(TOLERANCE), "l'éclat n'est pas à sa taille pleine, sans battement");
            Assert.That(anneau.transform.localScale.x, Is.EqualTo(anneau.Taille).Within(TOLERANCE));
            Assert.That(CouleurPeinte(), Is.EqualTo(Color.white), "l'éclat ne commence pas blanc");
        }

        [Test]
        public void LEclatSEteintSurLHorlogeAudioEtPasSurLesImages()
        {
            PoserLHorloge(0);
            Presser();
            var couleurDeLaMatiere = Rendu.sharedMaterial.GetColor(COULEUR);

            // Les images passent, l'horloge audio ne bouge pas : l'éclat reste.
            int images = Mathf.CeilToInt(temps.dureeDeLEclat / UNE_IMAGE_S) * 4;
            for (int i = 0; i < images; i++)
            {
                controle.Avancer(UNE_IMAGE_S);
                anneau.Actualiser();
            }
            Assert.That(anneau.Allume, Is.True, "l'éclat s'éteint parce que des images passent, l'horloge audio arrêtée");

            double dureeMs = temps.dureeDeLEclat * 1000;
            PoserLHorloge(dureeMs / 2);
            anneau.Actualiser();
            Assert.That(anneau.Allume, Is.True, "l'éclat s'éteint avant sa durée");
            var enRoute = CouleurPeinte();
            Assert.That(enRoute.r, Is.GreaterThan(couleurDeLaMatiere.r).And.LessThan(1), "la couleur ne va pas de la matière vers le blanc");
            Assert.That(anneau.Taille, Is.EqualTo(1 + temps.tailleDeLEclat * 0.5f).Within(1e-4), "l'éclat ne décroît pas avec l'horloge audio");

            PoserLHorloge(dureeMs - 1);
            anneau.Actualiser();
            Assert.That(anneau.Allume, Is.True, "l'éclat s'éteint avant sa durée");

            PoserLHorloge(dureeMs + 1);
            anneau.Actualiser();
            Assert.That(anneau.EclatEnCours, Is.False, "l'éclat ne finit pas");
            Assert.That(anneau.Allume, Is.False, "le rendu reste allumé après l'éclat");
            Assert.That(Rendu.HasPropertyBlock(), Is.False, "la couleur de l'éclat reste");
        }

        // Le contrôle de l'extinction voit un anneau qui reste dessiné après l'éclat : celui dont le battement est affiché.
        [Test]
        public void LeControleDeLExtinctionVoitUnRenduLaisseAllume()
        {
            PoserLHorloge(0);
            Presser();
            preferences.BattementAuSol = true;
            PoserLHorloge(temps.dureeDeLEclat * 1000 + 1);
            anneau.Actualiser();
            Assert.That(anneau.EclatEnCours, Is.False);
            Assert.That(anneau.Allume, Is.True, "le contrôle ne voit pas un rendu resté allumé après l'éclat");
        }

        [Test]
        public void UnGesteALUnDemiTempsNeFaitNiEclatNiRendu()
        {
            PoserLHorloge(DemiTempsMs);
            anneau.Actualiser();
            float avant = anneau.Taille;

            Presser();

            Assert.That(anneau.EclatEnCours, Is.False);
            Assert.That(anneau.Allume, Is.False);
            Assert.That(anneau.Taille, Is.EqualTo(avant));
            Assert.That(Rendu.HasPropertyBlock(), Is.False, "la couleur de l'anneau a changé hors du temps");
        }

        // ------------------------------- le son : la banque du Studio, et elle seule

        // Le catalogue livré, un habilleur qui suit le héros, et une attaque sur le temps sans rien à toucher : un seul son
        // part, de la banque `geste_juste`. L'anneau n'a pas de source à lui. Hors du temps, rien ne part.
        [Test]
        public void UnGesteSurLeTempsNeFaitPartirQueLaBanqueDuGesteJuste()
        {
            var catalogue = Resources.Load<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.NOM_RESSOURCE);
            Assert.That(catalogue, Is.Not.Null, "le catalogue du Studio n'est pas livré");
            Assert.That(catalogue.ClipsSon(HabilleurStudio.SON_GESTE_JUSTE), Is.Not.Empty, "la banque geste_juste est vide : le test ne prouve rien");
            var habilleur = Poser(new GameObject("Habilleur d'essai")).AddComponent<HabilleurStudio>();
            habilleur.catalogue = catalogue;
            habilleur.Suivre(controle);

            Assert.That(anneau.GetComponentsInChildren<AudioSource>(true), Is.Empty, "l'anneau a une source audio : un second son partirait");

            PoserLHorloge(DemiTempsMs);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.left), Is.True, "l'attaque hors du temps est refusée");
            // Le coup qui part fait partir le sifflement de sa lame, et lui seul : le temps n'y ajoute rien.
            Assert.That(habilleur.SonsPartis, Has.Count.EqualTo(1), "une attaque hors du temps ne fait pas partir son seul sifflement");
            Assert.That(habilleur.SonsPartis[0].banqueDeLaLigne, Is.EqualTo(controle.reglages.suiteDeLAttaque[0].sifflement.banque), "le son d'une attaque hors du temps n'est pas son sifflement");
            Assert.That(anneau.Allume, Is.False, "une attaque hors du temps allume l'anneau");

            for (int i = 0; i < IMAGES_MAX_ENTRE_DEUX_GESTES && controle.Automate.Etat != EtatDuHeros.Libre; i++)
                controle.Avancer(UNE_IMAGE_S);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "l'attaque hors du temps ne finit pas");
            PoserLHorloge(TEMPS_VISE + 1, 0);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.left), Is.True, "l'attaque sur le temps est refusée");

            Assert.That(anneau.Allume, Is.True, "l'attaque sur le temps n'allume pas l'anneau");
            // Sur le temps, le coup garde son sifflement, et le geste juste ajoute son seul son.
            var partis = habilleur.SonsPartis.Skip(1).ToList();
            Assert.That(partis, Has.Count.EqualTo(2), "un geste juste ne fait pas partir son sifflement et un seul son du temps : " + string.Join(", ", partis.Select(s => s.cle)));
            Assert.That(partis.Count(s => s.cle == HabilleurStudio.SON_GESTE_JUSTE), Is.EqualTo(1), "le geste juste ne fait pas partir un seul geste_juste");
            Assert.That(partis.Count(s => s.banqueDeLaLigne == controle.Automate.AttaqueEnCours.sifflement.banque), Is.EqualTo(1), "le coup sur le temps ne garde pas son seul sifflement");
            Assert.That(habilleur.Joues(HabilleurStudio.SON_GESTE_JUSTE), Is.EqualTo(1));
        }

        // ------------------------------- le battement affiché

        [Test]
        public void BattementAfficheLAnneauBatSurLHorlogeAudioEtPasSurLesImages()
        {
            preferences.BattementAuSol = true;
            int images = Time.frameCount;
            PoserLHorloge(0);
            anneau.Actualiser();
            float surLeTemps = anneau.Taille;
            Assert.That(anneau.Allume, Is.True, "le battement affiché ne se dessine pas");
            PoserLHorloge(DemiTempsMs);
            anneau.Actualiser();
            float aUnDemiTemps = anneau.Taille;

            Assert.That(Time.frameCount, Is.EqualTo(images), "le temps du jeu a passé : le test ne prouve plus rien");
            Assert.That(surLeTemps, Is.EqualTo(1 + temps.amplitudeDuBattement).Within(TOLERANCE));
            Assert.That(aUnDemiTemps, Is.EqualTo(1).Within(TOLERANCE));
            Assert.That(anneau.Allume, Is.True, "le battement affiché s'éteint entre deux temps");
            Assert.That(anneau.transform.localScale.x, Is.EqualTo(aUnDemiTemps).Within(TOLERANCE));
            Assert.That(anneau.transform.localScale.z, Is.EqualTo(aUnDemiTemps).Within(TOLERANCE));
            Assert.That(anneau.transform.localScale.y, Is.EqualTo(1));
        }

        [Test]
        public void BattementAfficheLeBattementRetombeAuReposApresSaDuree()
        {
            preferences.BattementAuSol = true;
            double duree = DureeDUnTemps * 1000 * temps.dureeDuBattement;
            PoserLHorloge(duree / 2);
            anneau.Actualiser();
            float reste = 1 - 0.5f;
            Assert.That(anneau.Taille, Is.EqualTo(1 + temps.amplitudeDuBattement * reste * reste).Within(TOLERANCE), "le battement ne décroît pas en carré");

            PoserLHorloge(duree + 1);
            anneau.Actualiser();
            Assert.That(anneau.Taille, Is.EqualTo(1).Within(TOLERANCE), "l'anneau ne revient pas au repos");
        }

        // Battement affiché, un geste juste éclate par-dessus le battement : la taille est le battement multiplié par
        // l'éclat.
        [Test]
        public void BattementAfficheLEclatSAjouteAuBattement()
        {
            preferences.BattementAuSol = true;
            PoserLHorloge(0);
            Presser();
            Assert.That(anneau.Taille, Is.EqualTo((1 + temps.amplitudeDuBattement) * (1 + temps.tailleDeLEclat)).Within(TOLERANCE));
        }

        // Le morceau est programmé mais son premier échantillon n'a pas joué : l'anneau ne bat pas sur un temps 0 que
        // personne n'entend.
        [Test]
        public void BattementAfficheAvantLePremierEchantillonDuMorceauLAnneauNeBatPas()
        {
            preferences.BattementAuSol = true;
            source.TempsDsp = horloge.Depart - temps.delaiDuDepart / 2;
            Assert.That(horloge.Commence, Is.False);
            anneau.Actualiser();
            Assert.That(anneau.Taille, Is.EqualTo(1));

            source.TempsDsp = horloge.Depart;
            anneau.Actualiser();
            Assert.That(anneau.Taille, Is.EqualTo(1 + temps.amplitudeDuBattement).Within(TOLERANCE), "au premier échantillon, le temps 0 bat");
        }

        // Le battement affiché ne lit pas le décalage calibré : il bat sur les temps de la musique.
        [Test]
        public void BattementAfficheLeDecalageNeLeDeplacePas()
        {
            preferences.BattementAuSol = true;
            preferences.ReglerLeDecalage(temps.decalageMax);
            PoserLHorloge(0);
            anneau.Actualiser();
            Assert.That(anneau.Taille, Is.EqualTo(1 + temps.amplitudeDuBattement).Within(TOLERANCE), "le décalage du joueur déplace le battement de l'anneau");
        }

        [Test]
        public void SansMorceauQuiJoueLAnneauResteEteint()
        {
            var muet = Poser(new GameObject("Morceau muet", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            muet.reglages = temps;
            muet.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            anneau.horloge = muet;
            Assert.That(muet.Joue, Is.False);

            anneau.Actualiser();
            Assert.That(anneau.Taille, Is.EqualTo(1));
            Assert.That(anneau.EclatEnCours, Is.False);
            Assert.That(anneau.Allume, Is.False);
        }

        // ------------------------------- la place, le maillage, la matière

        [Test]
        public void LAnneauSuitLeHeros()
        {
            var ailleurs = AILLEURS + new Vector3(7, 3, -5);
            controle.Placer(ailleurs);
            Physics.SyncTransforms();
            PoserLHorloge(0);
            anneau.Actualiser();

            var pieds = controle.transform.position.y + controle.Corps.center.y - controle.Corps.height / 2;
            var position = anneau.transform.position;
            Assert.That(position.x, Is.EqualTo(ailleurs.x).Within(TOLERANCE));
            Assert.That(position.z, Is.EqualTo(ailleurs.z).Within(TOLERANCE));
            Assert.That(position.y, Is.EqualTo(pieds + temps.hauteurDeLAnneau).Within(1e-4), "l'anneau n'est pas juste au-dessus des pieds");
            Assert.That(position.y, Is.GreaterThan(pieds));
        }

        [Test]
        public void LeMaillageALesRayonsDesReglagesEtSesNormalesVontVersLeHaut()
        {
            anneau.Actualiser();
            var maillage = anneau.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(maillage, Is.Not.Null);

            var sommets = maillage.vertices;
            Assert.That(sommets.Length, Is.EqualTo(2 * temps.segmentsDeLAnneau));
            float petit = float.MaxValue, grand = 0;
            foreach (var s in sommets)
            {
                Assert.That(s.y, Is.EqualTo(0), "l'anneau n'est pas plat");
                float rayon = new Vector2(s.x, s.z).magnitude;
                petit = Mathf.Min(petit, rayon);
                grand = Mathf.Max(grand, rayon);
            }
            Assert.That(grand, Is.EqualTo(temps.rayonDeLAnneau).Within(1e-4));
            Assert.That(petit, Is.EqualTo(temps.rayonDeLAnneau - temps.epaisseurDeLAnneau).Within(1e-4));

            foreach (var n in maillage.normals) Assert.That(n, Is.EqualTo(Vector3.up));

            // Chaque triangle regarde vers le haut : sa face, dans le sens des aiguilles d'une montre, est celle qu'on voit.
            var indices = maillage.triangles;
            Assert.That(indices.Length, Is.EqualTo(6 * temps.segmentsDeLAnneau));
            for (int t = 0; t < indices.Length; t += 3)
            {
                var a = sommets[indices[t]];
                var face = Vector3.Cross(sommets[indices[t + 1]] - a, sommets[indices[t + 2]] - a);
                Assert.That(face.y, Is.GreaterThan(0), "le triangle " + t / 3 + " est à l'envers ou dégénéré");
            }
        }

        [Test]
        public void LaMatiereEstUnlitFroideEtJamaisRouge()
        {
            var matiere = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DE_LA_MATIERE);
            Assert.That(matiere.shader.name, Is.EqualTo("Universal Render Pipeline/Unlit"));
            var couleur = matiere.GetColor(COULEUR);
            Assert.That(couleur.b, Is.GreaterThan(couleur.r), "la couleur de l'anneau n'est pas froide");
            Assert.That(couleur.r, Is.LessThan(Mathf.Max(couleur.g, couleur.b)), "le rouge domine : la couleur n'est pas froide");
        }
    }
}
