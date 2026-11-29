using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Larsen.Coeur;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'écran de réglage du temps : la fenêtre ne sort pas de ses bornes et avance d'un cran par pression, le
    // calibrage règle le décalage sur les tapes lues à l'horloge audio, un calibrage interrompu ne change rien, l'écran
    // ouvert coupe les entrées du héros sans arrêter le morceau, et la toile suit l'écran. L'horloge audio est posée
    // là où le test la veut et n'avance que quand il la déplace. Les objets sont posés loin de l'arène et détruits après
    // chaque test ; le fichier de préférences vit dans un dossier temporaire neuf, supprimé aussi. Tous les chiffres
    // viennent des réglages livrés.
    public class EcranDuTempsTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);
        const double TOLERANCE_MS = 1e-3;
        const double ECART_DU_MATERIEL_MS = 40;
        // Le temps du morceau où commence le calibrage : assez loin du départ pour que rien ne tombe avant.
        const int PREMIER_TEMPS_VISE = 8;
        const int TAPES_DEJA_FAITES = 3;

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
        EcranDuTemps ecran;
        SourceAudioPosee source;
        string dossier;
        string chemin;
        readonly List<GameObject> poses = new List<GameObject>();

        double DureeDUnTemps => 60.0 / temps.tempo;
        PreferencesDuTemps Preferences => horloge.Preferences;

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            dossier = Path.Combine(Path.GetTempPath(), "larsen-ecran-" + Guid.NewGuid().ToString("N"));
            chemin = Path.Combine(dossier, "temps.json");

            var objet = Poser(new GameObject("Héros d'essai"));
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, chemin));
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            ecran = Poser(new GameObject("Écran d'essai")).AddComponent<EcranDuTemps>();
            ecran.horloge = horloge;
            ecran.heros = controle;
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
            if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // Pose l'horloge audio à `ecartMs` du temps `tempsVise` du morceau.
        void PoserLHorloge(int tempsVise, double ecartMs) =>
            source.TempsDsp = horloge.Depart + tempsVise * DureeDUnTemps + ecartMs / 1000;

        // Une tape : le temps du morceau à `ecartMs` près, puis la validation.
        void Taper(int tempsVise, double ecartMs)
        {
            PoserLHorloge(tempsVise, ecartMs);
            ecran.Valider();
        }

        // Ouvre l'écran, passe sur la ligne du calibrage et le lance : la première validation ne tape pas.
        void LancerLeCalibrage()
        {
            ecran.Ouvrir();
            ecran.Descendre();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Calibrage));
            // Le morceau a commencé : avant son premier échantillon, rien ne se lance.
            PoserLHorloge(PREMIER_TEMPS_VISE - 1, 0);
            ecran.Valider();
            Assert.That(ecran.CalibrageEnCours, Is.True, "le calibrage ne se lance pas");
            Assert.That(ecran.TapesFaites, Is.EqualTo(0), "la première validation a tapé");
        }

        // Le nombre de crans entre les deux bornes de la fenêtre, plus de quoi les dépasser.
        int CransPourTraverser => Mathf.CeilToInt((temps.demiFenetreMax - temps.demiFenetreMin) / temps.pasDeLaFenetre) + 10;

        [Test]
        public void LaFenetreNeSortPasDeSesBornes()
        {
            ecran.Ouvrir();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Fenetre));
            for (int i = 0; i < CransPourTraverser * 3; i++) ecran.Droite();
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMax), "la fenêtre dépasse son maximum");
            for (int i = 0; i < CransPourTraverser * 3; i++) ecran.Gauche();
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMin), "la fenêtre passe sous son minimum");
        }

        [Test]
        public void LaFenetreAvanceDUnCranParPression()
        {
            ecran.Ouvrir();
            float depart = Preferences.DemiFenetreMs;
            Assert.That(depart + temps.pasDeLaFenetre, Is.LessThanOrEqualTo(temps.demiFenetreMax), "le départ n'a pas de place pour un cran");
            Assert.That(depart - temps.pasDeLaFenetre, Is.GreaterThanOrEqualTo(temps.demiFenetreMin), "le départ n'a pas de place pour un cran");

            ecran.Droite();
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart + temps.pasDeLaFenetre).Within(TOLERANCE_MS));
            ecran.Droite();
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart + temps.pasDeLaFenetre * 2).Within(TOLERANCE_MS));
            ecran.Gauche();
            ecran.Gauche();
            ecran.Gauche();
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart - temps.pasDeLaFenetre).Within(TOLERANCE_MS));
        }

        [Test]
        public void SurLaLigneDuCalibrageLaFenetreNeBougePas()
        {
            ecran.Ouvrir();
            float depart = Preferences.DemiFenetreMs;
            ecran.Descendre();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Calibrage));
            ecran.Gauche();
            ecran.Droite();
            ecran.Droite();
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart));
            Assert.That(File.Exists(chemin), Is.False, "rien n'a changé : rien ne s'enregistre");
        }

        [Test]
        public void MonterEtDescendrePassentDUneLigneALAutre()
        {
            ecran.Ouvrir();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Fenetre));
            ecran.Descendre();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Calibrage));
            ecran.Monter();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Fenetre));
            ecran.Monter();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Calibrage));
        }

        [Test]
        public void HuitTapesEnRetardDeQuaranteMillisecondesReglentLeDecalage()
        {
            LancerLeCalibrage();
            int demandees = temps.tapesDuCalibrage;
            Assert.That(demandees, Is.GreaterThan(0));
            for (int i = 0; i < demandees; i++)
            {
                Assert.That(ecran.CalibrageEnCours, Is.True, "le calibrage s'arrête avant la dernière tape");
                Assert.That(Preferences.DecalageMs, Is.EqualTo(temps.decalageDeDepart), "le décalage change avant la fin");
                Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
                Assert.That(ecran.TapesFaites, Is.EqualTo(i + 1 < demandees ? i + 1 : 0));
            }

            Assert.That(ecran.CalibrageEnCours, Is.False, "le calibrage ne finit pas");
            Assert.That(Preferences.DecalageMs, Is.EqualTo(ECART_DU_MATERIEL_MS).Within(TOLERANCE_MS));
            Assert.That(ecran.Texte, Does.Contain(string.Format("{0:+0;-0;0} ms", ECART_DU_MATERIEL_MS)));
            Assert.That(File.Exists(chemin), Is.True, "le décalage n'est pas enregistré");
            var relu = PreferencesDuTemps.Lire(temps, chemin);
            Assert.That(relu.DecalageMs, Is.EqualTo(ECART_DU_MATERIEL_MS).Within(TOLERANCE_MS));
        }

        [Test]
        public void UnCalibrageEnAvanceDonneUnDecalageNegatif()
        {
            LancerLeCalibrage();
            for (int i = 0; i < temps.tapesDuCalibrage; i++) Taper(PREMIER_TEMPS_VISE + i, -ECART_DU_MATERIEL_MS);
            Assert.That(Preferences.DecalageMs, Is.EqualTo(-ECART_DU_MATERIEL_MS).Within(TOLERANCE_MS));
            Assert.That(ecran.Texte, Does.Contain(string.Format("{0:+0;-0;0} ms", -ECART_DU_MATERIEL_MS)));
        }

        [Test]
        public void LeCalibrageNeFinitPasAvantLaDerniereTape()
        {
            LancerLeCalibrage();
            for (int i = 0; i < temps.tapesDuCalibrage - 1; i++) Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
            Assert.That(ecran.CalibrageEnCours, Is.True);
            Assert.That(ecran.TapesFaites, Is.EqualTo(temps.tapesDuCalibrage - 1));
            Assert.That(Preferences.DecalageMs, Is.EqualTo(temps.decalageDeDepart));
            Assert.That(File.Exists(chemin), Is.False);
            Assert.That(ecran.Texte, Does.Contain(string.Format("({0} / {1})", temps.tapesDuCalibrage - 1, temps.tapesDuCalibrage)));
        }

        [TestCase("fermer")]
        [TestCase("monter")]
        [TestCase("rouvrir")]
        public void UnCalibrageInterrompuNeChangeRien(string interruption)
        {
            float decalage = Preferences.DecalageMs;
            LancerLeCalibrage();
            for (int i = 0; i < TAPES_DEJA_FAITES; i++) Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
            Assert.That(ecran.TapesFaites, Is.EqualTo(TAPES_DEJA_FAITES));

            switch (interruption)
            {
                case "fermer": ecran.Fermer(); break;
                case "monter": ecran.Monter(); break;
                case "rouvrir": ecran.Ouvrir(); break;
                default: throw new AssertionException("interruption inconnue : " + interruption);
            }

            Assert.That(ecran.CalibrageEnCours, Is.False, "le calibrage continue après " + interruption);
            Assert.That(ecran.TapesFaites, Is.EqualTo(0));
            Assert.That(Preferences.DecalageMs, Is.EqualTo(decalage), "le décalage a changé");
            Assert.That(File.Exists(chemin), Is.False, "le fichier a été écrit");
        }

        [Test]
        public void ApresUneInterruptionLeCalibrageRepartDeZero()
        {
            LancerLeCalibrage();
            for (int i = 0; i < TAPES_DEJA_FAITES; i++) Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
            ecran.Fermer();
            ecran.Ouvrir();
            ecran.Descendre();

            ecran.Valider();
            Assert.That(ecran.CalibrageEnCours, Is.True);
            Assert.That(ecran.TapesFaites, Is.EqualTo(0), "les tapes d'avant l'interruption restent");
        }

        [Test]
        public void AvantLePremierEchantillonDuMorceauLeCalibrageNeSeLancePas()
        {
            source.TempsDsp = horloge.Depart - temps.delaiDuDepart / 2;
            Assert.That(horloge.Commence, Is.False);

            ecran.Ouvrir();
            ecran.Descendre();
            ecran.Valider();
            Assert.That(ecran.CalibrageEnCours, Is.False, "le calibrage tape sur un morceau qui ne joue pas encore");
        }

        // Des tapes au hasard ne mesurent rien : le calibrage est refusé, le décalage et le fichier restent tels quels,
        // et l'écran dit de recommencer. Un calibrage régulier passe ensuite.
        [Test]
        public void DesTapesTropDisperseesSontRefuseesEtLeCalibrageSeRecommence()
        {
            float avant = horloge.Preferences.DecalageMs;
            double[] auHasard = { -210, 140, -60, 230, 10, -180, 95, -120 };
            Assert.That(auHasard.Length, Is.GreaterThanOrEqualTo(temps.tapesDuCalibrage), "pas assez de tapes d'essai pour finir un calibrage");
            LancerLeCalibrage();
            for (int i = 0; i < temps.tapesDuCalibrage; i++) Taper(PREMIER_TEMPS_VISE + i, auHasard[i]);

            Assert.That(ecran.CalibrageEnCours, Is.False);
            Assert.That(ecran.CalibrageRefuse, Is.True, "des tapes au hasard ont été acceptées");
            Assert.That(horloge.Preferences.DecalageMs, Is.EqualTo(avant), "un calibrage refusé a changé le décalage");
            Assert.That(File.Exists(chemin), Is.False, "un calibrage refusé a écrit le fichier");
            Assert.That(ecran.Texte, Does.Contain("recommence"));

            PoserLHorloge(PREMIER_TEMPS_VISE - 1, 0);
            ecran.Valider();
            Assert.That(ecran.CalibrageEnCours, Is.True, "le calibrage ne se recommence pas");
            for (int i = 0; i < temps.tapesDuCalibrage; i++) Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
            Assert.That(ecran.CalibrageRefuse, Is.False);
            Assert.That(horloge.Preferences.DecalageMs, Is.EqualTo(ECART_DU_MATERIEL_MS).Within(TOLERANCE_MS));
        }

        [Test]
        public void SansMorceauQuiJoueLeCalibrageNeSeLancePas()
        {
            var muet = Poser(new GameObject("Morceau muet", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            muet.reglages = temps;
            muet.UtiliserLesPreferences(new PreferencesDuTemps(temps, chemin));
            Assert.That(muet.Joue, Is.False);
            ecran.horloge = muet;

            ecran.Ouvrir();
            ecran.Descendre();
            ecran.Valider();
            Assert.That(ecran.CalibrageEnCours, Is.False);
            Assert.That(ecran.TapesFaites, Is.EqualTo(0));
        }

        [Test]
        public void LEcranOuvertCoupeLesEntreesDuHerosEtFermeLesRend()
        {
            controle.Entrees.Activer();
            Assert.That(controle.Entrees.Marche.enabled && controle.Entrees.Attaque.enabled && controle.Entrees.Dash.enabled && controle.Entrees.Parade.enabled, Is.True,
                "les entrées du héros ne sont pas actives au départ : le test ne prouve rien");
            Assert.That(controle.EntreesCoupees, Is.False);

            ecran.Ouvrir();
            Assert.That(ecran.Ouvert, Is.True);
            Assert.That(controle.EntreesCoupees, Is.True);
            Assert.That(controle.Entrees.Marche.enabled, Is.False, "le héros marche encore");
            Assert.That(controle.Entrees.Attaque.enabled, Is.False, "le héros attaque encore");
            Assert.That(controle.Entrees.Dash.enabled, Is.False, "le héros dashe encore");
            Assert.That(controle.Entrees.Parade.enabled, Is.False, "le héros pare encore");

            ecran.Fermer();
            Assert.That(ecran.Ouvert, Is.False);
            Assert.That(controle.EntreesCoupees, Is.False);
            Assert.That(controle.Entrees.Marche.enabled, Is.True, "le héros ne marche pas après la fermeture");
            Assert.That(controle.Entrees.Attaque.enabled, Is.True);
            Assert.That(controle.Entrees.Dash.enabled, Is.True);
            Assert.That(controle.Entrees.Parade.enabled, Is.True);
        }

        [Test]
        public void BasculerOuvreEtFerme()
        {
            ecran.Basculer();
            Assert.That(ecran.Ouvert, Is.True);
            ecran.Basculer();
            Assert.That(ecran.Ouvert, Is.False);
        }

        [Test]
        public void LaMusiqueContinueEcranOuvert()
        {
            float echelle = Time.timeScale;
            var avant = horloge.Horloge;
            PoserLHorloge(PREMIER_TEMPS_VISE, 0);
            long echantillons = horloge.EchantillonsJoues;

            ecran.Ouvrir();
            ecran.Descendre();
            ecran.Valider();

            Assert.That(horloge.Joue, Is.True, "le morceau s'arrête");
            Assert.That(Time.timeScale, Is.EqualTo(echelle), "le temps du jeu est touché");
            Assert.That(horloge.Horloge, Is.SameAs(avant));
            Assert.That(horloge.EchantillonsJoues, Is.EqualTo(echantillons), "l'écran déplace l'horloge audio");
            PoserLHorloge(PREMIER_TEMPS_VISE + 1, 0);
            Assert.That(horloge.EchantillonsJoues, Is.GreaterThan(echantillons), "l'horloge audio n'avance plus");
        }

        [Test]
        public void LaToileEstSurLEcranEtAllumeeSeulementOuverte()
        {
            ecran.Construire();
            ecran.Construire();
            var toile = ecran.Toile;
            Assert.That(toile, Is.Not.Null);
            Assert.That(ecran.GetComponentsInChildren<Canvas>(true).Length, Is.EqualTo(1), "la toile est fabriquée plusieurs fois");
            Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(toile.GetComponent<CanvasScaler>(), Is.Not.Null);
            Assert.That(toile.gameObject.activeSelf, Is.False, "la toile est allumée écran fermé");

            ecran.Ouvrir();
            Assert.That(toile.gameObject.activeSelf, Is.True, "la toile est éteinte écran ouvert");
            Assert.That(ecran.Affichage.text, Is.EqualTo(ecran.Texte));
            Assert.That(ecran.Texte, Is.Not.Empty);

            ecran.Descendre();
            Assert.That(ecran.Affichage.text, Is.EqualTo(ecran.Texte), "le texte de la toile ne suit pas l'écran");

            ecran.Fermer();
            Assert.That(toile.gameObject.activeSelf, Is.False, "la toile reste allumée écran fermé");
        }

        [Test]
        public void LaToileALeFondEtLeTexteDesReglages()
        {
            ecran.Ouvrir();
            var fond = ecran.Toile.GetComponentInChildren<Image>(true);
            Assert.That(fond, Is.Not.Null, "pas de fond");
            Assert.That(fond.color, Is.EqualTo(temps.couleurDuFondDeLEcran));
            Assert.That(fond.rectTransform.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(fond.rectTransform.anchorMax, Is.EqualTo(Vector2.one));

            var texte = ecran.Affichage;
            Assert.That(texte.fontSize, Is.EqualTo(temps.tailleDuTexteDeLEcran));
            Assert.That(texte.alignment, Is.EqualTo(TextAnchor.MiddleCenter));
            Assert.That(texte.color, Is.EqualTo(Color.white));
            Assert.That(texte.font, Is.Not.Null);
            Assert.That(texte.rectTransform.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(texte.rectTransform.anchorMax, Is.EqualTo(Vector2.one));
        }

        [Test]
        public void LeFondEstSombreEtFroidJamaisRouge()
        {
            var couleur = temps.couleurDuFondDeLEcran;
            Assert.That(temps.tailleDuTexteDeLEcran, Is.GreaterThan(0), "la taille du texte n'est pas réglée");
            Assert.That(couleur.a, Is.GreaterThan(0), "le fond est transparent");
            Assert.That(couleur.b, Is.GreaterThan(couleur.r), "le fond n'est pas froid");
            Assert.That(couleur.r, Is.LessThan(Mathf.Max(couleur.g, couleur.b)), "le rouge domine : c'est la couleur du danger");
            Assert.That(Mathf.Max(couleur.r, couleur.g, couleur.b), Is.LessThan(0.5f), "le fond n'est pas sombre");
        }

        [Test]
        public void LeTexteMarqueLaLigneChoisieEtDitLaFenetre()
        {
            ecran.Ouvrir();
            string fenetre = string.Format("±{0:0} ms", Preferences.DemiFenetreMs);
            Assert.That(ecran.Texte, Does.Contain("> Fenêtre : " + fenetre));
            Assert.That(ecran.Texte, Does.Contain("  Calibrage"));

            ecran.Descendre();
            Assert.That(ecran.Texte, Does.Contain("  Fenêtre : " + fenetre));
            Assert.That(ecran.Texte, Does.Contain("> Calibrage"));

            ecran.Monter();
            ecran.Droite();
            Assert.That(ecran.Texte, Does.Contain(string.Format("±{0:0} ms", Preferences.DemiFenetreMs)));
            Assert.That(Preferences.DemiFenetreMs, Is.Not.EqualTo(temps.demiFenetreDeDepart));
        }

        [Test]
        public void LesPreferencesRegleesParLEcranSurviventAUneRelecture()
        {
            ecran.Ouvrir();
            ecran.Droite();
            ecran.Droite();
            ecran.Gauche();
            float attendue = Preferences.DemiFenetreMs;
            Assert.That(attendue, Is.EqualTo(temps.demiFenetreDeDepart + temps.pasDeLaFenetre).Within(TOLERANCE_MS));

            Assert.That(File.Exists(chemin), Is.True, "la fenêtre n'est pas enregistrée");
            var relues = PreferencesDuTemps.Lire(temps, chemin);
            Assert.That(relues.DemiFenetreMs, Is.EqualTo(attendue).Within(TOLERANCE_MS));
            Assert.That(relues.DecalageMs, Is.EqualTo(temps.decalageDeDepart));
        }
    }
}
