using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Larsen.Coeur;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'anneau du temps sous le héros : il bat sur l'horloge audio du morceau (jamais sur les images), éclate et sonne
    // sur un geste juste et se tait sur un geste hors du temps, suit le héros, a le maillage et la matière que les
    // réglages disent. L'horloge audio est posée là où le test la veut et n'avance que quand il la déplace. Le héros,
    // le morceau et l'anneau sont posés loin de l'arène et détruits après chaque test. Tous les chiffres viennent des
    // réglages livrés.
    public class AnneauDuTempsTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);
        const string CHEMIN_DE_LA_MATIERE = "Assets/Larsen/Rendu/Anneau.mat";
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");
        // Le temps du morceau où les gestes se jouent : assez loin du départ pour que rien ne tombe avant.
        const int TEMPS_VISE = 8;
        const double TOLERANCE = 1e-5;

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

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            var cercle = Poser(new GameObject("Anneau d'essai", typeof(MeshFilter), typeof(MeshRenderer), typeof(AudioSource)));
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
        void PoserLHorloge(double ecartMs) =>
            source.TempsDsp = horloge.Depart + TEMPS_VISE * DureeDUnTemps + ecartMs / 1000;

        // Un dash pressé : un geste du héros, jugé à l'horloge audio du moment.
        void Presser()
        {
            controle.Automate.Diriger(Vector2.left);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash est refusé");
        }

        Color CouleurPeinte()
        {
            var bloc = new MaterialPropertyBlock();
            Rendu.GetPropertyBlock(bloc);
            return bloc.GetColor(COULEUR);
        }

        [Test]
        public void LAnneauLitLHorlogeAudioEtPasLesImages()
        {
            int images = Time.frameCount;
            PoserLHorloge(0);
            anneau.Actualiser();
            float surLeTemps = anneau.Taille;
            PoserLHorloge(DemiTempsMs);
            anneau.Actualiser();
            float aUnDemiTemps = anneau.Taille;

            Assert.That(Time.frameCount, Is.EqualTo(images), "le temps du jeu a passé : le test ne prouve plus rien");
            Assert.That(surLeTemps, Is.EqualTo(1 + temps.amplitudeDuBattement).Within(TOLERANCE));
            Assert.That(aUnDemiTemps, Is.EqualTo(1).Within(TOLERANCE));
            Assert.That(surLeTemps, Is.Not.EqualTo(aUnDemiTemps));
            Assert.That(anneau.transform.localScale.x, Is.EqualTo(aUnDemiTemps).Within(TOLERANCE));
            Assert.That(anneau.transform.localScale.z, Is.EqualTo(aUnDemiTemps).Within(TOLERANCE));
            Assert.That(anneau.transform.localScale.y, Is.EqualTo(1));
        }

        [Test]
        public void LeBattementRetombeAuReposApresSaDuree()
        {
            double duree = DureeDUnTemps * 1000 * temps.dureeDuBattement;
            PoserLHorloge(duree / 2);
            anneau.Actualiser();
            float reste = 1 - 0.5f;
            Assert.That(anneau.Taille, Is.EqualTo(1 + temps.amplitudeDuBattement * reste * reste).Within(TOLERANCE), "le battement ne décroît pas en carré");

            PoserLHorloge(duree + 1);
            anneau.Actualiser();
            Assert.That(anneau.Taille, Is.EqualTo(1).Within(TOLERANCE), "l'anneau ne revient pas au repos");
        }

        // Le morceau est programmé mais son premier échantillon n'a pas joué : l'anneau ne bat pas sur un temps 0 que
        // personne n'entend.
        [Test]
        public void AvantLePremierEchantillonDuMorceauLAnneauNeBatPas()
        {
            source.TempsDsp = horloge.Depart - temps.delaiDuDepart / 2;
            Assert.That(horloge.Commence, Is.False);
            anneau.Actualiser();
            Assert.That(anneau.Taille, Is.EqualTo(1));

            source.TempsDsp = horloge.Depart;
            anneau.Actualiser();
            Assert.That(anneau.Taille, Is.EqualTo(1 + temps.amplitudeDuBattement).Within(TOLERANCE), "au premier échantillon, le temps 0 bat");
        }

        [Test]
        public void SansMorceauQuiJoueLAnneauResteAuRepos()
        {
            var muet = Poser(new GameObject("Morceau muet", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            muet.reglages = temps;
            anneau.horloge = muet;
            Assert.That(muet.Joue, Is.False);

            anneau.Actualiser();
            Assert.That(anneau.Taille, Is.EqualTo(1));
            Assert.That(anneau.EclatEnCours, Is.False);
        }

        [Test]
        public void UnGesteSurLeTempsEclateEtSonne()
        {
            PoserLHorloge(0);
            anneau.Actualiser();
            float sansEclat = anneau.Taille;
            Assert.That(anneau.EclatEnCours, Is.False);
            Assert.That(anneau.SonsJoues, Is.EqualTo(0));

            Presser();

            Assert.That(anneau.EclatEnCours, Is.True);
            Assert.That(anneau.Taille, Is.GreaterThan(sansEclat));
            Assert.That(anneau.Taille, Is.EqualTo(sansEclat * (1 + temps.tailleDeLEclat)).Within(TOLERANCE), "l'éclat au geste est à sa taille pleine");
            Assert.That(anneau.SonsJoues, Is.EqualTo(1));

            var attendu = SonDeReussite.Fabriquer(temps.RecetteDeLaReussite(), source.Frequence);
            Assert.That(anneau.ClipDeReussite, Is.Not.Null);
            Assert.That(anneau.ClipDeReussite.samples, Is.EqualTo(attendu.Length));
            Assert.That(anneau.ClipDeReussite.frequency, Is.EqualTo(source.Frequence));
            Assert.That(anneau.ClipDeReussite.channels, Is.EqualTo(1));
        }

        [Test]
        public void UnGesteSurLeTempsNeSonneQuUneFoisMemeBranchePlusieursFois()
        {
            anneau.Brancher();
            anneau.Brancher();
            PoserLHorloge(0);
            Presser();
            Assert.That(anneau.SonsJoues, Is.EqualTo(1));
        }

        [Test]
        public void UnGesteALUnDemiTempsNeFaitNiEclatNiSon()
        {
            PoserLHorloge(DemiTempsMs);
            anneau.Actualiser();
            float avant = anneau.Taille;

            Presser();

            Assert.That(anneau.EclatEnCours, Is.False);
            Assert.That(anneau.SonsJoues, Is.EqualTo(0));
            Assert.That(anneau.Taille, Is.EqualTo(avant));
            Assert.That(Rendu.HasPropertyBlock(), Is.False, "la couleur de l'anneau a changé hors du temps");
        }

        [Test]
        public void LEclatSEteintQuandLHorlogeAudioAAvanceDeSaDuree()
        {
            PoserLHorloge(0);
            Presser();
            Assert.That(anneau.EclatEnCours, Is.True);
            var couleurDeLaMatiere = Rendu.sharedMaterial.GetColor(COULEUR);
            Assert.That(CouleurPeinte(), Is.EqualTo(Color.white), "l'éclat commence blanc");

            double dureeMs = temps.dureeDeLEclat * 1000;
            PoserLHorloge(dureeMs / 2);
            anneau.Actualiser();
            Assert.That(anneau.EclatEnCours, Is.True, "l'éclat s'éteint avant sa durée");
            var enRoute = CouleurPeinte();
            Assert.That(enRoute.r, Is.GreaterThan(couleurDeLaMatiere.r).And.LessThan(1), "la couleur ne va pas de la matière vers le blanc");
            float avecEclat = anneau.Taille;

            PoserLHorloge(dureeMs + 1);
            anneau.Actualiser();
            Assert.That(anneau.EclatEnCours, Is.False, "l'éclat ne s'éteint pas");
            Assert.That(anneau.Taille, Is.LessThan(avecEclat));
            Assert.That(Rendu.HasPropertyBlock(), Is.False, "la couleur de l'éclat reste");
        }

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
            Assert.That(couleur.r, Is.LessThan(Mathf.Max(couleur.g, couleur.b)), "le rouge domine : c'est la couleur du danger");
        }
    }
}
