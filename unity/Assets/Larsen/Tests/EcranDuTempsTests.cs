using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Larsen.Coeur;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La pause : huit lignes qu'on parcourt en boucle, la tolérance qui ne sort pas de ses bornes et avance d'un cran
    // par pression, par la molette ou par ◄ ►, le calibrage qui règle le décalage sur les tapes lues à l'horloge audio,
    // un calibrage interrompu qui ne change rien, le battement au sol et les chiffres des dégâts qui se cachent ou
    // s'affichent par ◄ ►, par la validation ou par un clic, disent leur état dans leur nom, s'enregistrent et ne
    // suivent pas la molette,
    // quitter qui demande une seconde validation, un clic qui choisit et
    // valide la ligne sous le pointeur, le pointeur qui bouge sur une ligne et la choisit, la pause ouverte qui coupe les
    // entrées du héros sans arrêter le morceau et dit le combo gardé avec son délai, la page « Commandes et règles » : le panneau des
    // commandes en icônes à gauche, les cinq phrases de règles à droite, et la toile : un voile, un panneau opaque qui couvre tout le texte, une phrase par ligne de réglage et
    // la ligne des touches tirée des liaisons, et les emplacements du butin dits sous la phrase du combat, une rangée
    // chacun. L'horloge audio est posée là où le test la veut et n'avance que quand il la déplace.
    // Les objets sont posés loin de l'arène et détruits après chaque test ; le fichier de préférences vit dans un
    // dossier temporaire neuf, supprimé aussi. Tous les chiffres viennent des réglages livrés.
    public class EcranDuTempsTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);
        const double TOLERANCE_MS = 1e-3;
        const double ECART_DU_MATERIEL_MS = 40;
        // Le temps du morceau où commence le calibrage : assez loin du départ pour que rien ne tombe avant.
        const int PREMIER_TEMPS_VISE = 8;
        const int TAPES_DEJA_FAITES = 3;
        // L'écart toléré sur une mesure de la toile, en unités de la toile.
        const float JEU_DE_LA_TOILE = 0.5f;

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence { get; }
            public SourceAudioPosee(int frequence) { Frequence = frequence; }
        }

        // Une source qui ne joue rien : l'horloge ne se recale pas sur elle quand le combo la lit.
        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        EcranDuTemps ecran;
        SourceAudioPosee source;
        string dossier;
        string chemin;
        int quittes;
        ReglagesDesCouches couchesDuCombo;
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
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            ecran = Poser(new GameObject("Pause d'essai")).AddComponent<EcranDuTemps>();
            ecran.horloge = horloge;
            ecran.heros = controle;
            quittes = 0;
            ecran.Quitter = () => quittes++;
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
            if (couchesDuCombo != null) Object.DestroyImmediate(couchesDuCombo);
            couchesDuCombo = null;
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

        // Ouvre la pause et descend jusqu'à `ligne`.
        void AllerA(LigneDeLEcran ligne)
        {
            if (!ecran.Ouvert) ecran.Ouvrir();
            for (int i = 0; i < Enum.GetValues(typeof(LigneDeLEcran)).Length && ecran.Ligne != ligne; i++) ecran.Descendre();
            Assert.That(ecran.Ligne, Is.EqualTo(ligne));
        }

        // Ouvre la pause, passe sur la ligne du retard du son et lance le calibrage : la première validation ne tape pas.
        void LancerLeCalibrage()
        {
            AllerA(LigneDeLEcran.RetardDuSon);
            // Le morceau a commencé : avant son premier échantillon, rien ne se lance.
            PoserLHorloge(PREMIER_TEMPS_VISE - 1, 0);
            ecran.Valider();
            Assert.That(ecran.CalibrageEnCours, Is.True, "le calibrage ne se lance pas");
            Assert.That(ecran.TapesFaites, Is.EqualTo(0), "la première validation a tapé");
        }

        // Le point d'écran au centre de `rect`, là où un clic le vise.
        static Vector2 Centre(RectTransform rect)
        {
            Assert.That(rect, Is.Not.Null, "le rectangle visé n'existe pas");
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        void Cliquer(RectTransform rect) => ecran.Traiter(new EntreesDuTemps.Image { clic = true, pointeur = Centre(rect) });

        // Le nombre de crans entre les deux bornes de la tolérance, plus de quoi les dépasser.
        int CransPourTraverser => Mathf.CeilToInt((temps.demiFenetreMax - temps.demiFenetreMin) / temps.pasDeLaFenetre) + 10;

        [Test]
        public void LaPauseSOuvreSurReprendre()
        {
            ecran.Ouvrir();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Reprendre));
            AllerA(LigneDeLEcran.Quitter);
            ecran.Fermer();
            ecran.Ouvrir();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Reprendre), "la pause rouverte ne revient pas sur « Reprendre »");
        }

        [Test]
        public void MonterEtDescendreFontLeTourDesHuitLignes()
        {
            ecran.Ouvrir();
            var attendues = new[]
            {
                LigneDeLEcran.Tolerance, LigneDeLEcran.RetardDuSon, LigneDeLEcran.BattementAuSol, LigneDeLEcran.ChiffresDesDegats,
                LigneDeLEcran.CommandesEtRegles, LigneDeLEcran.Repertoire, LigneDeLEcran.Quitter, LigneDeLEcran.Reprendre
            };
            Assert.That(Enum.GetValues(typeof(LigneDeLEcran)).Length, Is.EqualTo(attendues.Length), "la pause n'a pas huit lignes");
            foreach (var attendue in attendues)
            {
                ecran.Descendre();
                Assert.That(ecran.Ligne, Is.EqualTo(attendue));
            }
            ecran.Monter();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Quitter), "monter depuis « Reprendre » ne fait pas le tour");
            ecran.Monter();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Repertoire), "« Répertoire » n'est pas juste avant « Quitter le jeu »");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.Repertoire).text, Does.Contain("Répertoire"));
            ecran.Monter();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.CommandesEtRegles), "« Commandes et règles » n'est pas juste avant « Répertoire »");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.CommandesEtRegles).text, Does.Contain("Commandes et règles"));
            ecran.Monter();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.ChiffresDesDegats), "« Chiffres des dégâts » n'est pas juste avant « Commandes et règles »");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.ChiffresDesDegats).text, Does.Contain("Chiffres des dégâts"));
            ecran.Monter();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.BattementAuSol), "« Battement au sol » n'est pas juste avant « Chiffres des dégâts »");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.BattementAuSol).text, Does.Contain("Battement au sol"));
            ecran.Monter();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.RetardDuSon), "« Retard du son » n'est pas juste avant « Battement au sol »");
        }

        [Test]
        public void LaToleranceNeSortPasDeSesBornes()
        {
            AllerA(LigneDeLEcran.Tolerance);
            for (int i = 0; i < CransPourTraverser * 3; i++) ecran.Droite();
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMax), "la tolérance dépasse son maximum");
            for (int i = 0; i < CransPourTraverser * 3; i++) ecran.Gauche();
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMin), "la tolérance passe sous son minimum");
        }

        [Test]
        public void LaToleranceAvanceDUnCranParPression()
        {
            AllerA(LigneDeLEcran.Tolerance);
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

        [TestCase(LigneDeLEcran.Reprendre)]
        [TestCase(LigneDeLEcran.Quitter)]
        public void HorsDUneLigneDeReglageGaucheEtDroiteNeChangentRien(LigneDeLEcran ligne)
        {
            AllerA(ligne);
            float depart = Preferences.DemiFenetreMs;
            float retard = Preferences.DecalageMs;
            ecran.Gauche();
            ecran.Droite();
            ecran.Droite();
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart));
            Assert.That(Preferences.DecalageMs, Is.EqualTo(retard));
            Assert.That(Preferences.BattementAuSol, Is.False, "gauche et droite hors d'une ligne de réglage ont affiché le battement au sol");
            Assert.That(Preferences.ChiffresAffiches, Is.True, "gauche et droite hors d'une ligne de réglage ont changé les chiffres des dégâts");
            Assert.That(ecran.Ligne, Is.EqualTo(ligne));
            Assert.That(File.Exists(chemin), Is.False, "rien n'a changé : rien ne s'enregistre");
        }

        // ------------------------------- le battement au sol

        [Test]
        public void LeBattementAuSolEstCacheAuDepartEtLeDitDansSonNom()
        {
            ecran.Ouvrir();
            Assert.That(Preferences.BattementAuSol, Is.False, "le battement au sol n'est pas caché au départ");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.BattementAuSol).text, Is.EqualTo("Battement au sol : caché"),
                "la ligne ne dit pas que le battement est caché");
            Assert.That(EcranDuTemps.BATTEMENT_CACHE, Is.EqualTo("caché"));
            Assert.That(EcranDuTemps.BATTEMENT_AFFICHE, Is.EqualTo("affiché"));
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.BattementAuSol), Is.Null, "le battement au sol porte une phrase : le joueur découvre le temps en jouant");
            Assert.That(File.Exists(chemin), Is.False, "ouvrir la pause a enregistré un fichier");
        }

        [Test]
        public void DroiteAfficheGaucheCacheEtChaqueChangementSEnregistre()
        {
            AllerA(LigneDeLEcran.BattementAuSol);
            float fenetre = Preferences.DemiFenetreMs;
            float retard = Preferences.DecalageMs;

            ecran.Droite();
            Assert.That(Preferences.BattementAuSol, Is.True, "droite n'affiche pas le battement au sol");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.BattementAuSol).text, Does.Contain("Battement au sol : affiché"), "la ligne ne dit pas que le battement est affiché");
            Assert.That(File.Exists(chemin), Is.True, "le battement affiché n'est pas enregistré");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).BattementAuSol, Is.True, "le fichier ne garde pas le battement affiché");

            ecran.Droite();
            Assert.That(Preferences.BattementAuSol, Is.True, "droite une seconde fois cache le battement au sol");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).BattementAuSol, Is.True);

            ecran.Gauche();
            Assert.That(Preferences.BattementAuSol, Is.False, "gauche ne cache pas le battement au sol");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.BattementAuSol).text, Does.Contain("Battement au sol : caché"));
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).BattementAuSol, Is.False, "le fichier ne garde pas le battement caché");

            ecran.Gauche();
            Assert.That(Preferences.BattementAuSol, Is.False, "gauche une seconde fois affiche le battement au sol");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).BattementAuSol, Is.False);

            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(fenetre), "régler le battement a changé la tolérance");
            Assert.That(Preferences.DecalageMs, Is.EqualTo(retard), "régler le battement a changé le retard");
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.BattementAuSol));
        }

        [Test]
        public void ValiderBasculeLeBattementAuSol()
        {
            AllerA(LigneDeLEcran.BattementAuSol);
            ecran.Valider();
            Assert.That(Preferences.BattementAuSol, Is.True, "valider n'affiche pas le battement caché");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).BattementAuSol, Is.True, "le fichier ne garde pas le battement affiché par la validation");
            ecran.Valider();
            Assert.That(Preferences.BattementAuSol, Is.False, "valider ne cache pas le battement affiché");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).BattementAuSol, Is.False, "le fichier ne garde pas le battement caché par la validation");
            Assert.That(ecran.Ouvert, Is.True, "valider sur le battement au sol ferme la pause");
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.BattementAuSol), "valider sur le battement au sol change de ligne");
        }

        [Test]
        public void LesFlechesDuBattementSEteignentASonBout()
        {
            Assert.That(temps.couleurDeLaFlecheEteinte, Is.Not.EqualTo(temps.couleurDuChoix), "la flèche éteinte a la couleur de la flèche allumée");
            AllerA(LigneDeLEcran.BattementAuSol);
            var gauche = ecran.FlecheGaucheDeLaLigne(LigneDeLEcran.BattementAuSol);
            var droite = ecran.FlecheDroiteDeLaLigne(LigneDeLEcran.BattementAuSol);
            Assert.That(gauche, Is.Not.Null, "la ligne du battement n'a pas de flèche ◄");
            Assert.That(droite, Is.Not.Null, "la ligne du battement n'a pas de flèche ►");
            Assert.That(gauche.color, Is.EqualTo(temps.couleurDeLaFlecheEteinte), "caché, ◄ reste allumée");
            Assert.That(droite.color, Is.EqualTo(temps.couleurDuChoix), "caché, ► est éteinte");
            ecran.Droite();
            Assert.That(gauche.color, Is.EqualTo(temps.couleurDuChoix), "affiché, ◄ reste éteinte");
            Assert.That(droite.color, Is.EqualTo(temps.couleurDeLaFlecheEteinte), "affiché, ► reste allumée");
        }

        [Test]
        public void UnClicSurLesFlechesOuSurLaLigneDuBattementLeRegle()
        {
            ecran.Ouvrir();
            var gauche = ecran.FlecheGaucheDeLaLigne(LigneDeLEcran.BattementAuSol);
            var droite = ecran.FlecheDroiteDeLaLigne(LigneDeLEcran.BattementAuSol);
            var ligne = ecran.RectDeLaLigne(LigneDeLEcran.BattementAuSol);
            Assert.That(gauche, Is.Not.Null, "la ligne du battement n'a pas de flèche ◄");
            Assert.That(droite, Is.Not.Null, "la ligne du battement n'a pas de flèche ►");
            Assert.That(gauche.text, Is.EqualTo("◄"));
            Assert.That(droite.text, Is.EqualTo("►"));
            // Le centre de la ligne n'est sur aucune flèche : un clic au centre valide la ligne, il ne règle pas.
            Assert.That(RectTransformUtility.RectangleContainsScreenPoint(gauche.rectTransform, Centre(ligne), null), Is.False, "le centre de la ligne est sur ◄");
            Assert.That(RectTransformUtility.RectangleContainsScreenPoint(droite.rectTransform, Centre(ligne), null), Is.False, "le centre de la ligne est sur ►");
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Reprendre));

            Cliquer(droite.rectTransform);
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.BattementAuSol), "le clic sur ► ne choisit pas la ligne du battement");
            Assert.That(Preferences.BattementAuSol, Is.True, "le clic sur ► n'affiche pas le battement");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).BattementAuSol, Is.True, "le clic sur ► n'enregistre pas le battement affiché");

            Cliquer(gauche.rectTransform);
            Assert.That(Preferences.BattementAuSol, Is.False, "le clic sur ◄ ne cache pas le battement");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).BattementAuSol, Is.False, "le clic sur ◄ n'enregistre pas le battement caché");

            Cliquer(ligne);
            Assert.That(Preferences.BattementAuSol, Is.True, "un clic sur la ligne n'affiche pas le battement caché");
            Assert.That(ecran.Ouvert, Is.True, "un clic sur la ligne du battement ferme la pause");
            Cliquer(ligne);
            Assert.That(Preferences.BattementAuSol, Is.False, "un second clic sur la ligne ne cache pas le battement affiché");
        }

        [Test]
        public void LaMoletteNeChangePasLeBattementAuSol()
        {
            AllerA(LigneDeLEcran.BattementAuSol);
            float depart = Preferences.DemiFenetreMs;
            ecran.Tourner(1);
            Assert.That(Preferences.BattementAuSol, Is.False, "la molette a affiché le battement au sol");
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart + temps.pasDeLaFenetre).Within(TOLERANCE_MS), "la molette sur le battement ne change pas la tolérance d'un cran");
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Tolerance), "la molette sur le battement ne choisit pas la ligne de la tolérance");
        }

        // ------------------------------- les chiffres des dégâts

        [Test]
        public void LesChiffresDesDegatsSontAffichesAuDepartEtLeDisentDansLeurNom()
        {
            ecran.Ouvrir();
            Assert.That(Preferences.ChiffresAffiches, Is.True, "les chiffres des dégâts ne sont pas affichés au départ");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.ChiffresDesDegats).text, Is.EqualTo("Chiffres des dégâts : affichés"),
                "la ligne ne dit pas que les chiffres sont affichés");
            Assert.That(EcranDuTemps.CHIFFRES_AFFICHES, Is.EqualTo("affichés"));
            Assert.That(EcranDuTemps.CHIFFRES_CACHES, Is.EqualTo("cachés"));
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.ChiffresDesDegats), Is.Null, "les chiffres des dégâts portent une phrase : le joueur les découvre en jouant");
            Assert.That(File.Exists(chemin), Is.False, "ouvrir la pause a enregistré un fichier");
        }

        [Test]
        public void GaucheCacheDroiteAfficheLesChiffresEtChaqueChangementSEnregistre()
        {
            AllerA(LigneDeLEcran.ChiffresDesDegats);
            float fenetre = Preferences.DemiFenetreMs;
            float retard = Preferences.DecalageMs;
            bool battement = Preferences.BattementAuSol;

            ecran.Gauche();
            Assert.That(Preferences.ChiffresAffiches, Is.False, "gauche ne cache pas les chiffres des dégâts");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.ChiffresDesDegats).text, Does.Contain("Chiffres des dégâts : cachés"), "la ligne ne dit pas que les chiffres sont cachés");
            Assert.That(File.Exists(chemin), Is.True, "les chiffres cachés ne sont pas enregistrés");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).ChiffresAffiches, Is.False, "le fichier ne garde pas les chiffres cachés");

            ecran.Gauche();
            Assert.That(Preferences.ChiffresAffiches, Is.False, "gauche une seconde fois affiche les chiffres des dégâts");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).ChiffresAffiches, Is.False);

            ecran.Droite();
            Assert.That(Preferences.ChiffresAffiches, Is.True, "droite n'affiche pas les chiffres des dégâts");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.ChiffresDesDegats).text, Does.Contain("Chiffres des dégâts : affichés"));
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).ChiffresAffiches, Is.True, "le fichier ne garde pas les chiffres affichés");

            ecran.Droite();
            Assert.That(Preferences.ChiffresAffiches, Is.True, "droite une seconde fois cache les chiffres des dégâts");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).ChiffresAffiches, Is.True);

            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(fenetre), "régler les chiffres a changé la tolérance");
            Assert.That(Preferences.DecalageMs, Is.EqualTo(retard), "régler les chiffres a changé le retard");
            Assert.That(Preferences.BattementAuSol, Is.EqualTo(battement), "régler les chiffres a changé le battement au sol");
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.ChiffresDesDegats));
        }

        [Test]
        public void ValiderBasculeLesChiffresDesDegats()
        {
            AllerA(LigneDeLEcran.ChiffresDesDegats);
            ecran.Valider();
            Assert.That(Preferences.ChiffresAffiches, Is.False, "valider ne cache pas les chiffres affichés");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).ChiffresAffiches, Is.False, "le fichier ne garde pas les chiffres cachés par la validation");
            ecran.Valider();
            Assert.That(Preferences.ChiffresAffiches, Is.True, "valider n'affiche pas les chiffres cachés");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).ChiffresAffiches, Is.True, "le fichier ne garde pas les chiffres affichés par la validation");
            Assert.That(ecran.Ouvert, Is.True, "valider sur les chiffres des dégâts ferme la pause");
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.ChiffresDesDegats), "valider sur les chiffres des dégâts change de ligne");
        }

        [Test]
        public void LesFlechesDesChiffresSEteignentASonBout()
        {
            Assert.That(temps.couleurDeLaFlecheEteinte, Is.Not.EqualTo(temps.couleurDuChoix), "la flèche éteinte a la couleur de la flèche allumée");
            AllerA(LigneDeLEcran.ChiffresDesDegats);
            var gauche = ecran.FlecheGaucheDeLaLigne(LigneDeLEcran.ChiffresDesDegats);
            var droite = ecran.FlecheDroiteDeLaLigne(LigneDeLEcran.ChiffresDesDegats);
            Assert.That(gauche, Is.Not.Null, "la ligne des chiffres n'a pas de flèche ◄");
            Assert.That(droite, Is.Not.Null, "la ligne des chiffres n'a pas de flèche ►");
            Assert.That(gauche.color, Is.EqualTo(temps.couleurDuChoix), "affichés, ◄ est éteinte");
            Assert.That(droite.color, Is.EqualTo(temps.couleurDeLaFlecheEteinte), "affichés, ► reste allumée");
            ecran.Gauche();
            Assert.That(gauche.color, Is.EqualTo(temps.couleurDeLaFlecheEteinte), "cachés, ◄ reste allumée");
            Assert.That(droite.color, Is.EqualTo(temps.couleurDuChoix), "cachés, ► est éteinte");
        }

        [Test]
        public void UnClicSurLesFlechesOuSurLaLigneDesChiffresLeRegle()
        {
            ecran.Ouvrir();
            var gauche = ecran.FlecheGaucheDeLaLigne(LigneDeLEcran.ChiffresDesDegats);
            var droite = ecran.FlecheDroiteDeLaLigne(LigneDeLEcran.ChiffresDesDegats);
            var ligne = ecran.RectDeLaLigne(LigneDeLEcran.ChiffresDesDegats);
            Assert.That(gauche, Is.Not.Null, "la ligne des chiffres n'a pas de flèche ◄");
            Assert.That(droite, Is.Not.Null, "la ligne des chiffres n'a pas de flèche ►");
            Assert.That(gauche.text, Is.EqualTo("◄"));
            Assert.That(droite.text, Is.EqualTo("►"));
            // Le centre de la ligne n'est sur aucune flèche : un clic au centre valide la ligne, il ne règle pas.
            Assert.That(RectTransformUtility.RectangleContainsScreenPoint(gauche.rectTransform, Centre(ligne), null), Is.False, "le centre de la ligne est sur ◄");
            Assert.That(RectTransformUtility.RectangleContainsScreenPoint(droite.rectTransform, Centre(ligne), null), Is.False, "le centre de la ligne est sur ►");
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Reprendre));

            Cliquer(gauche.rectTransform);
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.ChiffresDesDegats), "le clic sur ◄ ne choisit pas la ligne des chiffres");
            Assert.That(Preferences.ChiffresAffiches, Is.False, "le clic sur ◄ ne cache pas les chiffres");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).ChiffresAffiches, Is.False, "le clic sur ◄ n'enregistre pas les chiffres cachés");

            Cliquer(droite.rectTransform);
            Assert.That(Preferences.ChiffresAffiches, Is.True, "le clic sur ► n'affiche pas les chiffres");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).ChiffresAffiches, Is.True, "le clic sur ► n'enregistre pas les chiffres affichés");

            Cliquer(ligne);
            Assert.That(Preferences.ChiffresAffiches, Is.False, "un clic sur la ligne ne cache pas les chiffres affichés");
            Assert.That(ecran.Ouvert, Is.True, "un clic sur la ligne des chiffres ferme la pause");
            Cliquer(ligne);
            Assert.That(Preferences.ChiffresAffiches, Is.True, "un second clic sur la ligne n'affiche pas les chiffres cachés");
        }

        [Test]
        public void LaMoletteNeChangePasLesChiffresDesDegats()
        {
            AllerA(LigneDeLEcran.ChiffresDesDegats);
            float depart = Preferences.DemiFenetreMs;
            ecran.Tourner(-1);
            Assert.That(Preferences.ChiffresAffiches, Is.True, "la molette a caché les chiffres des dégâts");
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart - temps.pasDeLaFenetre).Within(TOLERANCE_MS), "la molette sur les chiffres ne change pas la tolérance d'un cran");
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Tolerance), "la molette sur les chiffres ne choisit pas la ligne de la tolérance");
        }

        // ------------------------------- le retard du son, réglé à la main

        // Le nombre de crans entre les deux bornes du retard, plus de quoi les dépasser.
        int CransDuRetardPourTraverser => Mathf.CeilToInt(2 * temps.decalageMax / temps.pasDuDecalage) + 10;

        [Test]
        public void SurSaLigneLeRetardAvanceDUnCranParPressionSansToucherLaTolerance()
        {
            Assert.That(temps.pasDuDecalage, Is.GreaterThan(0), "le cran du retard n'est pas réglé");
            AllerA(LigneDeLEcran.RetardDuSon);
            float depart = Preferences.DecalageMs;
            float fenetre = Preferences.DemiFenetreMs;
            ecran.Droite();
            Assert.That(Preferences.DecalageMs, Is.EqualTo(depart + temps.pasDuDecalage).Within(TOLERANCE_MS), "droite n'avance pas le retard d'un cran");
            ecran.Gauche();
            ecran.Gauche();
            Assert.That(Preferences.DecalageMs, Is.EqualTo(depart - temps.pasDuDecalage).Within(TOLERANCE_MS), "gauche ne recule pas le retard d'un cran");
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(fenetre), "régler le retard a changé la tolérance");
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.RetardDuSon));
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.RetardDuSon).text, Does.Contain(string.Format("{0:+0;-0;0} ms", depart - temps.pasDuDecalage)),
                "la ligne ne dit pas la valeur réglée");

            Assert.That(File.Exists(chemin), Is.True, "le retard réglé à la main n'est pas enregistré");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).DecalageMs, Is.EqualTo(depart - temps.pasDuDecalage).Within(TOLERANCE_MS));
        }

        [Test]
        public void LeRetardRegleALaMainNeSortPasDeSesBornes()
        {
            AllerA(LigneDeLEcran.RetardDuSon);
            for (int i = 0; i < CransDuRetardPourTraverser; i++) ecran.Droite();
            Assert.That(Preferences.DecalageMs, Is.EqualTo(temps.decalageMax), "le retard dépasse sa borne haute, ou ne l'atteint pas");
            for (int i = 0; i < CransDuRetardPourTraverser; i++) ecran.Gauche();
            Assert.That(Preferences.DecalageMs, Is.EqualTo(-temps.decalageMax), "le retard dépasse sa borne basse, ou ne l'atteint pas");
        }

        [Test]
        public void LeCranDuRetardVientDeLaDonnee()
        {
            temps.pasDuDecalage *= 3;
            AllerA(LigneDeLEcran.RetardDuSon);
            float depart = Preferences.DecalageMs;
            ecran.Droite();
            Assert.That(Preferences.DecalageMs, Is.EqualTo(depart + temps.pasDuDecalage).Within(TOLERANCE_MS), "le cran du retard ne suit pas la donnée");
        }

        // Une mesure laisse une valeur quelconque : le réglage à la main repart du cran le plus proche.
        [Test]
        public void LeReglageALaMainRepartDuCranLePlusProcheDeLaValeurMesuree()
        {
            Preferences.ReglerLeDecalage(temps.pasDuDecalage * 7 + temps.pasDuDecalage * 0.3f);
            AllerA(LigneDeLEcran.RetardDuSon);
            ecran.Droite();
            Assert.That(Preferences.DecalageMs, Is.EqualTo(temps.pasDuDecalage * 8).Within(TOLERANCE_MS));
        }

        [Test]
        public void UnClicSurLesFlechesDuRetardLeRegleEtChoisitSaLigne()
        {
            ecran.Ouvrir();
            float depart = Preferences.DecalageMs;
            float fenetre = Preferences.DemiFenetreMs;
            var gauche = ecran.FlecheGaucheDeLaLigne(LigneDeLEcran.RetardDuSon);
            var droite = ecran.FlecheDroiteDeLaLigne(LigneDeLEcran.RetardDuSon);
            Assert.That(gauche, Is.Not.Null, "la ligne du retard n'a pas de flèche ◄");
            Assert.That(droite, Is.Not.Null, "la ligne du retard n'a pas de flèche ►");
            Assert.That(gauche.text, Is.EqualTo("◄"));
            Assert.That(droite.text, Is.EqualTo("►"));
            Cliquer(droite.rectTransform);
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.RetardDuSon), "le clic sur ► ne choisit pas la ligne du retard");
            Assert.That(ecran.CalibrageEnCours, Is.False, "le clic sur ► a lancé une mesure");
            Assert.That(Preferences.DecalageMs, Is.EqualTo(depart + temps.pasDuDecalage).Within(TOLERANCE_MS));
            Cliquer(gauche.rectTransform);
            Cliquer(gauche.rectTransform);
            Assert.That(Preferences.DecalageMs, Is.EqualTo(depart - temps.pasDuDecalage).Within(TOLERANCE_MS));
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(fenetre));

            var centres = new[] { ecran.FlecheGauche, ecran.FlecheDroite, gauche.rectTransform, droite.rectTransform }.Select(Centre).ToArray();
            Assert.That(centres.Distinct().Count(), Is.EqualTo(centres.Length), "deux flèches se confondent");
        }

        // Régler à la main pendant une mesure l'abandonne : les appuis faits sont oubliés, et la phrase redit le réglage.
        [Test]
        public void ReglerLeRetardALaMainAbandonneLaMesureEnCours()
        {
            LancerLeCalibrage();
            for (int i = 0; i < TAPES_DEJA_FAITES; i++) Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
            float depart = Preferences.DecalageMs;
            ecran.Droite();
            Assert.That(ecran.CalibrageEnCours, Is.False);
            Assert.That(ecran.TapesFaites, Is.EqualTo(0));
            Assert.That(Preferences.DecalageMs, Is.EqualTo(depart + temps.pasDuDecalage).Within(TOLERANCE_MS));
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text, Does.Contain("à la main"));
        }

        // Après un refus, le joueur n'est pas sans recours : gauche et droite règlent le retard, et la phrase le lui a dit.
        [Test]
        public void ApresUnRefusLeRetardSeRegleALaMain()
        {
            double[] auHasard = { -210, 140, -60, 230, 10, -180, 95, -120 };
            LancerLeCalibrage();
            for (int i = 0; i < temps.tapesDuCalibrage; i++) Taper(PREMIER_TEMPS_VISE + i, auHasard[i]);
            Assert.That(ecran.CalibrageRefuse, Is.True);
            var phrase = ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text;
            Assert.That(phrase, Does.Contain("à la main").And.Contain("◄").And.Contain("►"), "le refus ne dit pas qu'on peut régler à la main");
            Assert.That(phrase, Does.Contain(string.Format("{0:0} ms d'écart", ecran.DispersionMesuree)), "le refus ne dit pas de combien les appuis s'écartent");
            Assert.That(phrase, Does.Contain(string.Format("{0:0} ms au plus", temps.dispersionMaxDuCalibrage)), "le refus ne dit pas combien il faut au plus");
            Assert.That(ecran.DispersionMesuree, Is.GreaterThan(temps.dispersionMaxDuCalibrage));
            Assert.That(phrase, Does.Not.Contain("ape"), "le refus dit encore « tapes »");

            float depart = Preferences.DecalageMs;
            ecran.Droite();
            Assert.That(Preferences.DecalageMs, Is.EqualTo(depart + temps.pasDuDecalage).Within(TOLERANCE_MS));
            Assert.That(ecran.CalibrageRefuse, Is.False, "le refus reste affiché après un réglage à la main");
        }

        [Test]
        public void LaDispersionToleeVientDeLaDonnee()
        {
            // Des appuis réguliers à ±15 ms : acceptés avec la donnée livrée, refusés avec une dispersion permise de 5 ms.
            double[] ecarts = { 25, 55, 25, 55, 25, 55, 25, 55 };
            temps.dispersionMaxDuCalibrage = 5;
            LancerLeCalibrage();
            for (int i = 0; i < temps.tapesDuCalibrage; i++) Taper(PREMIER_TEMPS_VISE + i, ecarts[i]);
            Assert.That(ecran.CalibrageRefuse, Is.True, "la dispersion permise ne vient pas de la donnée");
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text, Does.Contain("5 ms au plus"));
        }

        [Test]
        public void UneMesureReussieDitLaValeurMesuree()
        {
            LancerLeCalibrage();
            for (int i = 0; i < temps.tapesDuCalibrage; i++) Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
            Assert.That(ecran.CalibrageReussi, Is.True);
            Assert.That(ecran.CalibrageRefuse, Is.False);
            var phrase = ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text;
            Assert.That(phrase, Does.Contain("Retard mesuré : +" + ECART_DU_MATERIEL_MS + " ms"), "la réussite ne dit pas la valeur mesurée : " + phrase);

            // Changer de ligne l'oublie : la phrase redit ce que la ligne règle.
            ecran.Monter();
            ecran.Descendre();
            Assert.That(ecran.CalibrageReussi, Is.False);
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text, Does.Contain("Valider pour le mesurer"));
        }

        // ------------------------------- les touches de la mesure

        [Test]
        public void PendantLaMesureLaPhraseNommeLesTouchesTireesDesLiaisons()
        {
            LancerLeCalibrage();
            var phrase = ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text;
            foreach (var nom in EntreesDuTemps.Noms(ecran.Entrees.Valider, ecran.Entrees.Clic))
                Assert.That(phrase, Does.Contain(nom), "la phrase de la mesure ne nomme pas « " + nom + " »");
            Assert.That(phrase, Does.Contain("Espace").And.Contain("Entrée").And.Contain("bouton du bas").And.Contain(" ou clic"), phrase);
            Assert.That(phrase, Does.Contain("0 / " + temps.tapesDuCalibrage));
        }

        [Test]
        public void UneLiaisonDeValiderChangeeChangeLaPhraseDeLaMesure()
        {
            var valider = ecran.Entrees.Valider;
            ecran.Entrees.Couper();
            valider.ChangeBinding(valider.bindings.ToList().FindIndex(l => l.path == "<Keyboard>/space")).WithPath("<Keyboard>/tab");
            ecran.Entrees.Activer();
            LancerLeCalibrage();
            var phrase = ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text;
            Assert.That(phrase, Does.Not.Contain("Espace"), "la phrase nomme une touche qui ne valide plus");
            Assert.That(phrase, Does.Contain(EntreesDuTemps.NomDuControle("<Keyboard>/tab")), "la phrase ne nomme pas la touche qui valide maintenant");
        }

        // ------------------------------- les plages et les bornes

        [Test]
        public void ChaqueReglageDitSaPlageEtSaValeurDeDepart()
        {
            ecran.Ouvrir();
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.Tolerance).text,
                Does.Contain(string.Format("De ±{0:0} à ±{1:0} ms ; ±{2:0} ms au départ.", temps.demiFenetreMin, temps.demiFenetreMax, temps.demiFenetreDeDepart)));
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text,
                Does.Contain(string.Format("De {0:+0;-0;0} ms à {1:+0;-0;0} ms ; {2:+0;-0;0} ms au départ.", -temps.decalageMax, temps.decalageMax, temps.decalageDeDepart)));

            // Les plages affichées suivent les réglages.
            temps.demiFenetreMax += 25;
            temps.decalageMax += 50;
            ecran.Actualiser();
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.Tolerance).text, Does.Contain(string.Format("à ±{0:0} ms", temps.demiFenetreMax)));
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text, Does.Contain(string.Format("à {0:+0;-0;0} ms", temps.decalageMax)));
        }

        [Test]
        public void UneFlecheSEteintAuBoutDeSaPlage()
        {
            Assert.That(temps.couleurDeLaFlecheEteinte, Is.Not.EqualTo(temps.couleurDuChoix), "la flèche éteinte a la couleur de la flèche allumée");
            AllerA(LigneDeLEcran.Tolerance);
            var gauche = ecran.FlecheGaucheDeLaLigne(LigneDeLEcran.Tolerance);
            var droite = ecran.FlecheDroiteDeLaLigne(LigneDeLEcran.Tolerance);
            Assert.That(gauche.color, Is.EqualTo(temps.couleurDuChoix), "au départ, ◄ est éteinte");
            Assert.That(droite.color, Is.EqualTo(temps.couleurDuChoix), "au départ, ► est éteinte");
            for (int i = 0; i < CransPourTraverser; i++) ecran.Droite();
            Assert.That(droite.color, Is.EqualTo(temps.couleurDeLaFlecheEteinte), "à la borne haute, ► reste allumée");
            Assert.That(gauche.color, Is.EqualTo(temps.couleurDuChoix));
            ecran.Gauche();
            Assert.That(droite.color, Is.EqualTo(temps.couleurDuChoix), "un cran sous la borne, ► reste éteinte");
            for (int i = 0; i < CransPourTraverser; i++) ecran.Gauche();
            Assert.That(gauche.color, Is.EqualTo(temps.couleurDeLaFlecheEteinte), "à la borne basse, ◄ reste allumée");

            AllerA(LigneDeLEcran.RetardDuSon);
            var gaucheDuRetard = ecran.FlecheGaucheDeLaLigne(LigneDeLEcran.RetardDuSon);
            var droiteDuRetard = ecran.FlecheDroiteDeLaLigne(LigneDeLEcran.RetardDuSon);
            for (int i = 0; i < CransDuRetardPourTraverser; i++) ecran.Droite();
            Assert.That(droiteDuRetard.color, Is.EqualTo(temps.couleurDeLaFlecheEteinte), "à la borne haute du retard, ► reste allumée");
            Assert.That(gaucheDuRetard.color, Is.EqualTo(temps.couleurDuChoix));
            ecran.Gauche();
            Assert.That(droiteDuRetard.color, Is.EqualTo(temps.couleurDuChoix), "un cran sous la borne haute du retard, ► reste éteinte");
            for (int i = 0; i < CransDuRetardPourTraverser; i++) ecran.Gauche();
            Assert.That(gaucheDuRetard.color, Is.EqualTo(temps.couleurDeLaFlecheEteinte), "à la borne basse du retard, ◄ reste allumée");
            Assert.That(droiteDuRetard.color, Is.EqualTo(temps.couleurDuChoix));
            ecran.Droite();
            Assert.That(gaucheDuRetard.color, Is.EqualTo(temps.couleurDuChoix), "un cran au-dessus de la borne basse du retard, ◄ reste éteinte");
        }

        // ------------------------------- le survol

        // Le pointeur est à `point` à cette image, sans rien presser.
        void Pointer(Vector2 point) => ecran.Traiter(new EntreesDuTemps.Image { pointeurPresent = true, survol = point });

        // Un point d'écran hors du panneau de la pause, sous son coin bas gauche.
        Vector2 HorsDuPanneau()
        {
            var cadre = ecran.Panneau.rectTransform;
            return RectTransformUtility.WorldToScreenPoint(null, cadre.TransformPoint(cadre.rect.min)) - new Vector2(10, 10);
        }

        // Les lignes dont le fond est éclairé ou le nom marqué : celles que le joueur voit désignées.
        List<LigneDeLEcran> Designees() => Enum.GetValues(typeof(LigneDeLEcran)).Cast<LigneDeLEcran>()
            .Where(l => ecran.FondDeLaLigne(l).color.a > 0 || ecran.NomDeLaLigne(l).text.StartsWith("» ")).ToList();

        // Le pointeur qui bouge sur une ligne la choisit, sans la valider ; le fond éclairé suit la ligne choisie, et une
        // seule ligne est désignée à la fois.
        [Test]
        public void LePointeurQuiBougeSurUneLigneLaChoisitSansLaValider()
        {
            ecran.Ouvrir();
            Assert.That(temps.couleurDuSurvol.a, Is.GreaterThan(0), "la couleur du survol est transparente");
            Assert.That(temps.couleurDuSurvol, Is.Not.EqualTo(temps.couleurDuPanneau), "la ligne survolée a la couleur du panneau : elle ne se voit pas");
            Pointer(HorsDuPanneau());
            Assert.That(Designees(), Is.EqualTo(new[] { LigneDeLEcran.Reprendre }), "à l'ouverture, une autre ligne que « Reprendre » est désignée");

            Pointer(Centre(ecran.RectDeLaLigne(LigneDeLEcran.Quitter)));
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Quitter), "le pointeur posé sur « Quitter le jeu » ne la choisit pas");
            Assert.That(ecran.FondDeLaLigne(LigneDeLEcran.Quitter).color, Is.EqualTo(temps.couleurDuSurvol), "la ligne sous le pointeur ne s'éclaire pas");
            Assert.That(ecran.ConfirmationDeQuitter, Is.False, "le pointeur posé sur « Quitter le jeu » la valide");
            Assert.That(quittes, Is.EqualTo(0));
            Assert.That(Designees(), Is.EqualTo(new[] { LigneDeLEcran.Quitter }), "deux lignes sont désignées");

            Pointer(Centre(ecran.RectDeLaLigne(LigneDeLEcran.Tolerance)));
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Tolerance));
            Assert.That(Designees(), Is.EqualTo(new[] { LigneDeLEcran.Tolerance }), "la ligne quittée reste désignée");

            // Valider agit sur la ligne désignée, et sur elle seule : la tolérance n'a rien à valider, rien ne quitte.
            ecran.Valider();
            Assert.That(ecran.Ouvert, Is.True, "valider sur la tolérance ferme la pause");
            Assert.That(ecran.ConfirmationDeQuitter, Is.False, "valider agit sur « Quitter le jeu », que le pointeur a quittée");

            // Hors du panneau, la ligne choisie le reste, sans fond éclairé.
            Pointer(HorsDuPanneau());
            Assert.That(ecran.LigneSurvolee, Is.Null);
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Tolerance), "le pointeur sorti du panneau change la ligne choisie");
            foreach (LigneDeLEcran ligne in Enum.GetValues(typeof(LigneDeLEcran)))
                Assert.That(ecran.FondDeLaLigne(ligne).color.a, Is.EqualTo(0), "hors du panneau, la ligne " + ligne + " reste éclairée");
        }

        // Le pointeur posé sur « Reprendre » puis validé : la pause se ferme, et le clavier qui choisit ensuite une autre
        // ligne la désigne seule, le fond du pointeur éteint.
        [Test]
        public void ValiderAgitSurLaLigneQueLePointeurAChoisie()
        {
            ecran.Ouvrir();
            Pointer(HorsDuPanneau());
            Pointer(Centre(ecran.RectDeLaLigne(LigneDeLEcran.Quitter)));
            ecran.Valider();
            Assert.That(ecran.ConfirmationDeQuitter, Is.True, "valider n'agit pas sur la ligne que le pointeur a choisie");
            ecran.Monter();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Repertoire));
            Assert.That(Designees(), Is.EqualTo(new[] { LigneDeLEcran.Repertoire }), "le fond du pointeur reste sur la ligne que le clavier a quittée");

            Pointer(Centre(ecran.RectDeLaLigne(LigneDeLEcran.Reprendre)));
            ecran.Valider();
            Assert.That(ecran.Ouvert, Is.False, "valider sur « Reprendre », choisie par le pointeur, ne ferme pas la pause");
            Assert.That(quittes, Is.EqualTo(0));
        }

        // Un pointeur immobile ne choisit rien : posé sur une ligne avant l'ouverture, il ne la choisit pas en ouvrant, ni
        // tant qu'il ne bouge pas.
        [Test]
        public void UnPointeurImmobileNeChoisitRien()
        {
            ecran.Ouvrir();
            var surQuitter = Centre(ecran.RectDeLaLigne(LigneDeLEcran.Quitter));
            ecran.Fermer();
            Pointer(surQuitter);
            ecran.Traiter(new EntreesDuTemps.Image { ouvrir = true, pointeurPresent = true, survol = surQuitter });
            Assert.That(ecran.Ouvert, Is.True);
            for (int i = 0; i < 3; i++) Pointer(surQuitter);
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Reprendre), "le pointeur immobile sur « Quitter le jeu » la choisit");
            Assert.That(Designees(), Is.EqualTo(new[] { LigneDeLEcran.Reprendre }));
            ecran.Descendre();
            for (int i = 0; i < 3; i++) Pointer(surQuitter);
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Tolerance), "le pointeur immobile reprend la main au clavier");
        }

        // Une mesure en cours survit au pointeur qui passe sur une autre ligne, qui n'est ni choisie ni éclairée ; la pause
        // rouverte n'éclaire rien.
        [Test]
        public void UneMesureEnCoursSurvitAuPointeurQuiPasseSurUneAutreLigne()
        {
            LancerLeCalibrage();
            Pointer(HorsDuPanneau());
            Taper(PREMIER_TEMPS_VISE, 0);
            foreach (var autre in new[] { LigneDeLEcran.Tolerance, LigneDeLEcran.Quitter, LigneDeLEcran.Reprendre })
            {
                Pointer(Centre(ecran.RectDeLaLigne(autre)));
                Assert.That(ecran.CalibrageEnCours, Is.True, "le pointeur sur « " + autre + " » interrompt la mesure");
                Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.RetardDuSon), "le pointeur sur « " + autre + " » choisit sa ligne pendant la mesure");
                Assert.That(Designees(), Is.EqualTo(new[] { LigneDeLEcran.RetardDuSon }), "pendant la mesure, une autre ligne est désignée");
            }
            Assert.That(ecran.TapesFaites, Is.EqualTo(1));
            Taper(PREMIER_TEMPS_VISE + 1, 0);
            Assert.That(ecran.TapesFaites, Is.EqualTo(2), "l'appui suivant ne compte plus après le passage du pointeur");
            ecran.Fermer();
            ecran.Ouvrir();
            Assert.That(ecran.LigneSurvolee, Is.Null);
            Assert.That(ecran.FondDeLaLigne(LigneDeLEcran.Tolerance).color.a, Is.EqualTo(0));
        }

        // ------------------------------- la mise en page ne saute pas

        // La hauteur du panneau et la place de chaque ligne sont les mêmes quoi que disent les phrases : au repos, pendant
        // la mesure, après un refus, après une réussite, et pendant la confirmation de quitter.
        [Test]
        public void LaMiseEnPageNeSautePasQuandLesPhrasesChangent()
        {
            ecran.Ouvrir();
            float Hauteur() => ecran.Panneau.rectTransform.rect.height;
            float[] Places() => Enum.GetValues(typeof(LigneDeLEcran)).Cast<LigneDeLEcran>().Select(l => ecran.RectDeLaLigne(l).anchoredPosition.y).ToArray();
            float hauteur = Hauteur();
            var places = Places();
            Assert.That(hauteur, Is.GreaterThan(0), "le panneau n'a pas de hauteur : le contrôle ne prouve rien");

            void Verifier(string quand)
            {
                Assert.That(Hauteur(), Is.EqualTo(hauteur).Within(JEU_DE_LA_TOILE), "le panneau change de hauteur " + quand);
                Assert.That(Places(), Is.EqualTo(places).Within(JEU_DE_LA_TOILE), "les lignes changent de place " + quand);
            }

            LancerLeCalibrage();
            Verifier("quand la mesure commence");
            double[] auHasard = { -210, 140, -60, 230, 10, -180, 95, -120 };
            for (int i = 0; i < temps.tapesDuCalibrage; i++) Taper(PREMIER_TEMPS_VISE + i, auHasard[i]);
            Assert.That(ecran.CalibrageRefuse, Is.True);
            Verifier("après un refus");
            PoserLHorloge(PREMIER_TEMPS_VISE - 1, 0);
            ecran.Valider();
            for (int i = 0; i < temps.tapesDuCalibrage; i++) Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
            Assert.That(ecran.CalibrageReussi, Is.True);
            Verifier("après une mesure réussie");
            AllerA(LigneDeLEcran.Quitter);
            ecran.Valider();
            Verifier("pendant la confirmation de quitter");
            AllerA(LigneDeLEcran.BattementAuSol);
            ecran.Droite();
            Assert.That(Preferences.BattementAuSol, Is.True, "le battement au sol ne s'affiche pas : le contrôle ne prouve rien");
            Verifier("quand le battement au sol est affiché");
        }

        // Chaque phrase tient dans les rangées qu'elle se réserve, quoi qu'elle dise ; la hauteur réservée est bien celle
        // des réglages.
        [Test]
        public void ChaquePhraseTientDansSesRangeesQuoiQuElleDise()
        {
            ecran.Ouvrir();
            var tolerance = ecran.PhraseDeLaLigne(LigneDeLEcran.Tolerance);
            var retard = ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon);
            Assert.That(tolerance.rectTransform.rect.height, Is.EqualTo(temps.rangeesDeLaPhraseDeLaTolerance * temps.hauteurDUneRangeeDePhrase).Within(JEU_DE_LA_TOILE));
            Assert.That(retard.rectTransform.rect.height, Is.EqualTo(temps.rangeesDeLaPhraseDuRetard * temps.hauteurDUneRangeeDePhrase).Within(JEU_DE_LA_TOILE));

            void Tient(Text phrase, string quand) =>
                Assert.That(phrase.preferredHeight, Is.LessThanOrEqualTo(phrase.rectTransform.rect.height + JEU_DE_LA_TOILE), "la phrase déborde ses rangées " + quand + " : " + phrase.text);

            Tient(tolerance, "au repos");
            Tient(retard, "au repos");
            Assert.That(tolerance.preferredHeight, Is.GreaterThan(tolerance.rectTransform.rect.height - temps.hauteurDUneRangeeDePhrase), "la phrase de la tolérance laisse une rangée vide");
            Assert.That(retard.preferredHeight, Is.GreaterThan(retard.rectTransform.rect.height - temps.hauteurDUneRangeeDePhrase), "la phrase du retard laisse une rangée vide au repos");
            LancerLeCalibrage();
            Tient(retard, "pendant la mesure");
            double[] auHasard = { -210, 140, -60, 230, 10, -180, 95, -120 };
            for (int i = 0; i < temps.tapesDuCalibrage; i++) Taper(PREMIER_TEMPS_VISE + i, auHasard[i]);
            Tient(retard, "après un refus");
            PoserLHorloge(PREMIER_TEMPS_VISE - 1, 0);
            ecran.Valider();
            for (int i = 0; i < temps.tapesDuCalibrage; i++) Taper(PREMIER_TEMPS_VISE + i, -ECART_DU_MATERIEL_MS);
            Assert.That(ecran.CalibrageReussi, Is.True);
            Tient(retard, "après une réussite");
        }

        // ------------------------------- le témoin du temps

        [Test]
        public void LeTemoinBatSurLeTempsEtSEteintEntreDeuxTemps()
        {
            AllerA(LigneDeLEcran.RetardDuSon);
            var temoin = ecran.Temoin;
            Assert.That(temoin, Is.Not.Null, "la ligne du retard n'a pas de témoin du temps");
            Assert.That(temoin.sprite, Is.Not.Null, "le témoin n'a pas de disque à montrer");
            Assert.That(temoin.transform.IsChildOf(ecran.RectDeLaLigne(LigneDeLEcran.RetardDuSon)), Is.True, "le témoin n'est pas sur la ligne du retard");
            Assert.That(temoin.rectTransform.sizeDelta, Is.EqualTo(new Vector2(temps.tailleDuTemoin, temps.tailleDuTemoin)));

            PoserLHorloge(PREMIER_TEMPS_VISE, 0);
            ecran.ActualiserLeTemoin();
            Assert.That(ecran.BattementDuTemoin, Is.EqualTo(1).Within(1e-3), "pile sur le temps, le témoin ne bat pas");
            Assert.That(temoin.color, Is.EqualTo(temps.couleurDuChoix), "sur le temps, le témoin n'est pas allumé");
            Assert.That(temoin.rectTransform.localScale.x, Is.EqualTo(1 + temps.amplitudeDuBattement).Within(1e-3));

            PoserLHorloge(PREMIER_TEMPS_VISE, DureeDUnTemps * 1000 / 2);
            ecran.ActualiserLeTemoin();
            Assert.That(ecran.BattementDuTemoin, Is.EqualTo(0), "entre deux temps, le témoin bat encore");
            Assert.That(temoin.color, Is.EqualTo(temps.couleurDuTemoinEteint));
            Assert.That(temoin.rectTransform.localScale.x, Is.EqualTo(1).Within(1e-6));
            Assert.That(temps.couleurDuTemoinEteint, Is.Not.EqualTo(temps.couleurDuChoix), "le témoin éteint a la couleur du témoin allumé");
        }

        // Le témoin montre le temps entendu : retardé du décalage du joueur. Avec +40 ms, il ne bat pas encore à l'instant
        // du temps, et bat 40 ms plus tard.
        [Test]
        public void LeTemoinEstRetardeDuDecalageDuJoueur()
        {
            AllerA(LigneDeLEcran.RetardDuSon);
            Preferences.ReglerLeDecalage((float)ECART_DU_MATERIEL_MS);
            PoserLHorloge(PREMIER_TEMPS_VISE, 0);
            ecran.ActualiserLeTemoin();
            Assert.That(ecran.BattementDuTemoin, Is.EqualTo(0), "le témoin bat à l'instant du temps malgré le retard réglé");
            PoserLHorloge(PREMIER_TEMPS_VISE, ECART_DU_MATERIEL_MS);
            ecran.ActualiserLeTemoin();
            Assert.That(ecran.BattementDuTemoin, Is.EqualTo(1).Within(1e-3), "le témoin ne bat pas à l'instant du temps plus le retard");

            // Régler à la main déplace le témoin d'autant.
            ecran.Droite();
            PoserLHorloge(PREMIER_TEMPS_VISE, ECART_DU_MATERIEL_MS + temps.pasDuDecalage);
            ecran.ActualiserLeTemoin();
            Assert.That(ecran.BattementDuTemoin, Is.EqualTo(1).Within(1e-3), "un cran réglé à la main ne déplace pas le témoin");
        }

        // ------------------------------- le sens du retard, dit depuis le témoin

        // Le son du temps T est entendu 60 ms après T sur l'horloge.
        const double SON_ENTENDU_EN_RETARD_MS = 60;

        // Le signe que la phrase du retard nomme pour `moment` (« avant le son » ou « après le son »).
        string SigneNomme(string moment)
        {
            var trouve = Regex.Match(ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text, moment + " : aller vers (.)");
            Assert.That(trouve.Success, Is.True, "la phrase du retard ne dit pas le sens « " + moment + " » : " + ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text);
            return trouve.Groups[1].Value;
        }

        static string Contraire(string signe) => signe == "+" ? "−" : "+";

        // Un cran dans le sens de `signe` : droite pour « + », gauche pour « − ».
        void UnCranVers(string signe)
        {
            Assert.That(signe, Is.EqualTo("+").Or.EqualTo("−"), "la phrase nomme un signe qui n'en est pas un");
            if (signe == "+") ecran.Droite();
            else ecran.Gauche();
        }

        // Le battement du témoin à `ecartMs` du temps `tempsVise`, strictement entre 0 et 1 : sans cela, comparer deux
        // battements ne prouve rien.
        float BattementDuTemoinA(int tempsVise, double ecartMs)
        {
            PoserLHorloge(tempsVise, ecartMs);
            ecran.ActualiserLeTemoin();
            Assert.That(ecran.BattementDuTemoin, Is.GreaterThan(0).And.LessThan(1), "le battement comparé n'est pas dans la décroissance du témoin, à " + ecartMs + " ms");
            return ecran.BattementDuTemoin;
        }

        float EcartAuSon() => (float)Math.Abs(SON_ENTENDU_EN_RETARD_MS - Preferences.DecalageMs);

        // Le témoin bat à T + décalage. Décalage 0 et son entendu à T + 60 ms : il bat avant le son, et le signe nommé pour
        // « avant le son » le rapproche du son, l'autre l'en éloigne. L'horloge est lue à l'instant où le son est entendu.
        [Test]
        public void LeSensNommePourUnTemoinAvantLeSonLeRapprocheDuSon()
        {
            Assert.That(Preferences.DecalageMs, Is.EqualTo(0), "le départ n'est pas un décalage nul");
            AllerA(LigneDeLEcran.RetardDuSon);
            Assert.That(ecran.CalibrageEnCours, Is.False);
            string versLeSon = SigneNomme("avant le son");
            Assert.That(SigneNomme("Après le son"), Is.EqualTo(Contraire(versLeSon)), "les deux sens nomment le même signe");

            float battement = BattementDuTemoinA(PREMIER_TEMPS_VISE, SON_ENTENDU_EN_RETARD_MS);
            float ecart = EcartAuSon();
            Assert.That(ecart, Is.EqualTo(SON_ENTENDU_EN_RETARD_MS), "le départ n'est pas à l'écart du son");

            UnCranVers(versLeSon);
            Assert.That(EcartAuSon(), Is.LessThan(ecart), "le sens nommé n'avance pas le témoin vers le son");
            Assert.That(BattementDuTemoinA(PREMIER_TEMPS_VISE, SON_ENTENDU_EN_RETARD_MS), Is.GreaterThan(battement), "dans le sens nommé, le battement lu au son ne grandit pas");

            UnCranVers(Contraire(versLeSon));
            Assert.That(BattementDuTemoinA(PREMIER_TEMPS_VISE, SON_ENTENDU_EN_RETARD_MS), Is.EqualTo(battement).Within(1e-6), "revenir ne ramène pas le battement");
            UnCranVers(Contraire(versLeSon));
            Assert.That(EcartAuSon(), Is.GreaterThan(ecart), "l'autre sens ne recule pas le témoin du son");
            Assert.That(BattementDuTemoinA(PREMIER_TEMPS_VISE, SON_ENTENDU_EN_RETARD_MS), Is.LessThan(battement), "dans l'autre sens, le battement lu au son ne baisse pas");
        }

        // Décalage 120 ms et même son : le témoin bat à T + 120, après le son. Le signe nommé pour « après le son » le
        // rapproche du son, donc le fait battre plus tôt : à un instant fixe après son battement, le battement baisse.
        // L'autre signe le fait battre plus tard : le battement monte.
        [Test]
        public void LeSensNommePourUnTemoinApresLeSonLeRapprocheDuSon()
        {
            const double DECALAGE_MS = 120;
            Preferences.ReglerLeDecalage((float)DECALAGE_MS);
            AllerA(LigneDeLEcran.RetardDuSon);
            string versLeSon = SigneNomme("Après le son");
            Assert.That(SigneNomme("avant le son"), Is.EqualTo(Contraire(versLeSon)), "les deux sens nomment le même signe");

            // 60 ms après le battement du témoin : dans sa décroissance.
            double instant = DECALAGE_MS + SON_ENTENDU_EN_RETARD_MS;
            float battement = BattementDuTemoinA(PREMIER_TEMPS_VISE, instant);
            float ecart = EcartAuSon();
            Assert.That(ecart, Is.EqualTo(DECALAGE_MS - SON_ENTENDU_EN_RETARD_MS));

            UnCranVers(versLeSon);
            Assert.That(EcartAuSon(), Is.LessThan(ecart), "le sens nommé n'avance pas le témoin vers le son");
            Assert.That(BattementDuTemoinA(PREMIER_TEMPS_VISE, instant), Is.LessThan(battement), "dans le sens nommé, le témoin ne bat pas plus tôt");

            UnCranVers(Contraire(versLeSon));
            Assert.That(BattementDuTemoinA(PREMIER_TEMPS_VISE, instant), Is.EqualTo(battement).Within(1e-6), "revenir ne ramène pas le battement");
            UnCranVers(Contraire(versLeSon));
            Assert.That(EcartAuSon(), Is.GreaterThan(ecart), "l'autre sens ne recule pas le témoin du son");
            Assert.That(BattementDuTemoinA(PREMIER_TEMPS_VISE, instant), Is.GreaterThan(battement), "dans l'autre sens, le témoin ne bat pas plus tard");
        }

        // Le sens dit à l'écran sort du calcul du témoin : un décalage plus grand fait lire un échantillon plus ancien, donc
        // battre plus tard, et la phrase nomme « + » pour un témoin qui bat avant le son.
        [Test]
        public void LeSensDuRetardSuitLeCalculDuTemoin()
        {
            const int FREQUENCE = 48000;
            const long JOUES = 480000;
            long plusGrand = EcranDuTemps.EchantillonDuTemoin(JOUES, temps.pasDuDecalage, FREQUENCE);
            long depart = EcranDuTemps.EchantillonDuTemoin(JOUES, 0, FREQUENCE);
            Assert.That(plusGrand, Is.LessThan(depart), "un décalage plus grand ne fait pas lire un échantillon plus ancien");
            Assert.That(EcranDuTemps.UnDecalagePlusGrandFaitBattrePlusTard(temps.pasDuDecalage, FREQUENCE), Is.True);

            AllerA(LigneDeLEcran.RetardDuSon);
            Assert.That(SigneNomme("avant le son"), Is.EqualTo("+"), "un décalage plus grand fait battre le témoin plus tard : « + » le sort d'avant le son");
            Assert.That(SigneNomme("Après le son"), Is.EqualTo("−"));
        }

        [Test]
        public void EchantillonDuTemoinRetireLeDecalageEnEchantillons()
        {
            const long JOUES = 123456;
            Assert.That(EcranDuTemps.EchantillonDuTemoin(JOUES, 0, 44100), Is.EqualTo(JOUES));
            Assert.That(EcranDuTemps.EchantillonDuTemoin(JOUES, 10, 48000), Is.EqualTo(JOUES - 480));
            Assert.That(EcranDuTemps.EchantillonDuTemoin(JOUES, -10, 48000), Is.EqualTo(JOUES + 480));
        }

        // La mesure mesure ce que le joueur entend : tant qu'elle est en cours, aucun temps n'est montré à l'image, même
        // l'horloge pile sur un temps et après un appui pile sur un temps. Finie, refusée, ou abandonnée (ligne changée,
        // retard réglé à la main), le témoin rebat sur le temps entendu : la preuve du repos peut échouer.
        [Test]
        public void PendantLaMesureLeTemoinNeBatPas()
        {
            AllerA(LigneDeLEcran.RetardDuSon);
            LeTemoinBat(PREMIER_TEMPS_VISE - 1, "avant la mesure");

            LancerLeCalibrage();
            LeTemoinEstAuRepos(PREMIER_TEMPS_VISE - 1, "la mesure lancée, l'horloge sur le temps entendu");
            Taper(PREMIER_TEMPS_VISE, 0);
            Assert.That(ecran.TapesFaites, Is.EqualTo(1));
            LeTemoinEstAuRepos(PREMIER_TEMPS_VISE, "après un appui pile sur un temps");

            // Abandonnée par une ligne changée.
            ecran.Monter();
            ecran.Descendre();
            Assert.That(ecran.CalibrageEnCours, Is.False);
            LeTemoinBat(PREMIER_TEMPS_VISE + 1, "la mesure abandonnée par une ligne changée");

            // Abandonnée par un cran réglé à la main.
            LancerLeCalibrage();
            LeTemoinEstAuRepos(PREMIER_TEMPS_VISE + 1, "la mesure relancée");
            ecran.Droite();
            Assert.That(ecran.CalibrageEnCours, Is.False);
            LeTemoinBat(PREMIER_TEMPS_VISE + 2, "la mesure abandonnée par un cran réglé à la main");

            // Refusée.
            double[] auHasard = { -210, 140, -60, 230, 10, -180, 95, -120 };
            LancerLeCalibrage();
            for (int i = 0; i < temps.tapesDuCalibrage; i++)
            {
                Taper(PREMIER_TEMPS_VISE + i, auHasard[i % auHasard.Length]);
                if (ecran.CalibrageEnCours) LeTemoinEstAuRepos(PREMIER_TEMPS_VISE + i, "pendant une mesure, après " + ecran.TapesFaites + " appuis");
            }
            Assert.That(ecran.CalibrageRefuse, Is.True);
            LeTemoinBat(PREMIER_TEMPS_VISE + temps.tapesDuCalibrage + 1, "la mesure refusée");

            // Réussie : le témoin bat au temps entendu, retardé de la valeur mesurée.
            LancerLeCalibrage();
            for (int i = 0; i < temps.tapesDuCalibrage; i++) Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
            Assert.That(ecran.CalibrageReussi, Is.True);
            Assert.That(Preferences.DecalageMs, Is.EqualTo((float)ECART_DU_MATERIEL_MS).Within(TOLERANCE_MS));
            LeTemoinBat(PREMIER_TEMPS_VISE + temps.tapesDuCalibrage + 1, "la mesure réussie");
        }

        // L'horloge à l'instant où le temps `tempsVise` est entendu, le témoin est au repos : aucun battement, sa couleur
        // éteinte, sa taille de repos.
        void LeTemoinEstAuRepos(int tempsVise, string quand)
        {
            PoserLHorloge(tempsVise, Preferences.DecalageMs);
            ecran.ActualiserLeTemoin();
            Assert.That(ecran.BattementDuTemoin, Is.EqualTo(0), quand + ", le témoin bat");
            Assert.That(ecran.Temoin.color, Is.EqualTo(temps.couleurDuTemoinEteint), quand + ", le témoin est allumé");
            Assert.That(ecran.Temoin.rectTransform.localScale.x, Is.EqualTo(1).Within(1e-6), quand + ", le témoin a grossi");
        }

        // L'horloge à l'instant où le temps `tempsVise` est entendu (retardé du décalage du joueur) : le témoin bat.
        void LeTemoinBat(int tempsVise, string quand)
        {
            PoserLHorloge(tempsVise, Preferences.DecalageMs);
            ecran.ActualiserLeTemoin();
            Assert.That(ecran.BattementDuTemoin, Is.EqualTo(1).Within(1e-3), quand + ", le témoin ne bat pas sur le temps entendu");
        }

        [Test]
        public void PauseFermeeOuSansMorceauLeTemoinResteAuRepos()
        {
            ecran.Ouvrir();
            ecran.Fermer();
            PoserLHorloge(PREMIER_TEMPS_VISE, 0);
            ecran.ActualiserLeTemoin();
            Assert.That(ecran.Temoin.color, Is.EqualTo(temps.couleurDuTemoinEteint).Or.EqualTo(temps.couleurDuChoix));

            // Avant le premier échantillon du morceau, le témoin ne bat pas.
            ecran.Ouvrir();
            source.TempsDsp = horloge.Depart - 0.05;
            ecran.ActualiserLeTemoin();
            Assert.That(ecran.BattementDuTemoin, Is.EqualTo(0), "le témoin bat avant le premier échantillon du morceau");
        }

        // La molette change la tolérance d'un cran par cran reçu, dans ses bornes, d'où que la pause soit : elle choisit
        // la ligne de la tolérance.
        [Test]
        public void LaMoletteChangeLaToleranceDUnCranDansSesBornes()
        {
            ecran.Ouvrir();
            float depart = Preferences.DemiFenetreMs;
            ecran.Traiter(new EntreesDuTemps.Image { molette = 1 });
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Tolerance), "la molette ne choisit pas la tolérance");
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart + temps.pasDeLaFenetre).Within(TOLERANCE_MS));
            ecran.Traiter(new EntreesDuTemps.Image { molette = -1 });
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart).Within(TOLERANCE_MS));

            for (int i = 0; i < CransPourTraverser; i++) ecran.Traiter(new EntreesDuTemps.Image { molette = 1 });
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMax));
            for (int i = 0; i < CransPourTraverser; i++) ecran.Traiter(new EntreesDuTemps.Image { molette = -1 });
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMin));
            Assert.That(File.Exists(chemin), Is.True, "la tolérance changée par la molette n'est pas enregistrée");
        }

        // Un clic sur ◄ ou ► change la tolérance d'un cran, dans ses bornes, et choisit sa ligne.
        [Test]
        public void UnClicSurLesFlechesChangeLaToleranceDUnCranDansSesBornes()
        {
            AllerA(LigneDeLEcran.Quitter);
            float depart = Preferences.DemiFenetreMs;
            Cliquer(ecran.FlecheDroite);
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Tolerance));
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart + temps.pasDeLaFenetre).Within(TOLERANCE_MS), "► n'élargit pas d'un cran");
            Cliquer(ecran.FlecheGauche);
            Cliquer(ecran.FlecheGauche);
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart - temps.pasDeLaFenetre).Within(TOLERANCE_MS), "◄ ne rétrécit pas d'un cran");

            for (int i = 0; i < CransPourTraverser; i++) Cliquer(ecran.FlecheGauche);
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMin));
            for (int i = 0; i < CransPourTraverser; i++) Cliquer(ecran.FlecheDroite);
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMax));
        }

        [Test]
        public void LesRectanglesDuClicSeVoientEtNeSeConfondentPas()
        {
            ecran.Ouvrir();
            var rects = new[]
            {
                ecran.RectDeLaLigne(LigneDeLEcran.Reprendre), ecran.RectDeLaLigne(LigneDeLEcran.Tolerance),
                ecran.RectDeLaLigne(LigneDeLEcran.RetardDuSon), ecran.RectDeLaLigne(LigneDeLEcran.BattementAuSol),
                ecran.RectDeLaLigne(LigneDeLEcran.ChiffresDesDegats), ecran.RectDeLaLigne(LigneDeLEcran.CommandesEtRegles),
                ecran.RectDeLaLigne(LigneDeLEcran.Repertoire), ecran.RectDeLaLigne(LigneDeLEcran.Quitter),
                ecran.FlecheGauche, ecran.FlecheDroite,
                ecran.FlecheGaucheDeLaLigne(LigneDeLEcran.RetardDuSon).rectTransform, ecran.FlecheDroiteDeLaLigne(LigneDeLEcran.RetardDuSon).rectTransform,
            };
            foreach (var rect in rects)
            {
                Assert.That(rect.rect.width, Is.GreaterThan(0), rect.name + " n'a pas de largeur");
                Assert.That(rect.rect.height, Is.GreaterThan(0), rect.name + " n'a pas de hauteur");
            }
            var centres = rects.Select(Centre).ToArray();
            Assert.That(centres.Distinct().Count(), Is.EqualTo(centres.Length), "deux rectangles du clic ont le même centre");
        }

        [Test]
        public void UnClicSurUneLigneLaChoisitEtLaValide()
        {
            ecran.Ouvrir();
            Cliquer(ecran.RectDeLaLigne(LigneDeLEcran.Quitter));
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Quitter));
            Assert.That(ecran.ConfirmationDeQuitter, Is.True, "le clic sur « Quitter le jeu » ne valide pas");
            Assert.That(quittes, Is.EqualTo(0));
            Cliquer(ecran.RectDeLaLigne(LigneDeLEcran.Quitter));
            Assert.That(quittes, Is.EqualTo(1), "deux clics sur « Quitter le jeu » ne quittent pas");

            Cliquer(ecran.RectDeLaLigne(LigneDeLEcran.Reprendre));
            Assert.That(ecran.Ouvert, Is.False, "le clic sur « Reprendre » ne ferme pas la pause");
        }

        // Au clic, le calibrage se lance sur sa ligne, puis chaque clic est une tape.
        [Test]
        public void AuClicLeCalibrageSeLanceEtTape()
        {
            ecran.Ouvrir();
            PoserLHorloge(PREMIER_TEMPS_VISE - 1, 0);
            Cliquer(ecran.RectDeLaLigne(LigneDeLEcran.RetardDuSon));
            Assert.That(ecran.CalibrageEnCours, Is.True, "le clic ne lance pas le calibrage");
            for (int i = 0; i < temps.tapesDuCalibrage; i++)
            {
                PoserLHorloge(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
                Cliquer(ecran.RectDeLaLigne(LigneDeLEcran.RetardDuSon));
            }
            Assert.That(ecran.CalibrageEnCours, Is.False);
            Assert.That(Preferences.DecalageMs, Is.EqualTo(ECART_DU_MATERIEL_MS).Within(TOLERANCE_MS));
        }

        [Test]
        public void UnClicHorsDuPanneauNeFaitRien()
        {
            AllerA(LigneDeLEcran.Tolerance);
            float depart = Preferences.DemiFenetreMs;
            var cadre = ecran.Panneau.rectTransform;
            var coin = RectTransformUtility.WorldToScreenPoint(null, cadre.TransformPoint(cadre.rect.min));
            ecran.Traiter(new EntreesDuTemps.Image { clic = true, pointeur = coin - new Vector2(10, 10) });
            Assert.That(ecran.Ouvert, Is.True);
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Tolerance));
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart));
        }

        [Test]
        public void ValiderReprendreFermeLaPause()
        {
            ecran.Ouvrir();
            ecran.Valider();
            Assert.That(ecran.Ouvert, Is.False);
            Assert.That(controle.EntreesCoupees, Is.False, "les entrées du héros restent coupées après la reprise");
        }

        [Test]
        public void OuvrirEtReprendreSeLisentDansLImage()
        {
            ecran.Traiter(new EntreesDuTemps.Image { monter = true, valider = true });
            Assert.That(ecran.Ouvert, Is.False, "la pause fermée suit les gestes");
            ecran.Traiter(new EntreesDuTemps.Image { ouvrir = true });
            Assert.That(ecran.Ouvert, Is.True);
            ecran.Traiter(new EntreesDuTemps.Image { reprendre = true });
            Assert.That(ecran.Ouvert, Is.False, "le bouton de droite ne reprend pas");
            ecran.Traiter(new EntreesDuTemps.Image { ouvrir = true });
            ecran.Traiter(new EntreesDuTemps.Image { ouvrir = true });
            Assert.That(ecran.Ouvert, Is.False, "Start ou Échap ne referme pas la pause");
        }

        // Quitter : une validation demande la confirmation et ne quitte pas ; une seconde quitte, une fois.
        [Test]
        public void DeuxValidationsSurQuitterQuittentUneFoisEtUneSeule()
        {
            AllerA(LigneDeLEcran.Quitter);
            Assert.That(ecran.Texte, Does.Contain("Quitter le jeu"));
            ecran.Valider();
            Assert.That(quittes, Is.EqualTo(0), "une seule validation quitte");
            Assert.That(ecran.ConfirmationDeQuitter, Is.True);
            Assert.That(ecran.Texte, Does.Contain("Valider encore pour quitter"));
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.Quitter).text, Does.Contain("Valider encore pour quitter"), "la ligne ne répond pas");
            ecran.Valider();
            Assert.That(quittes, Is.EqualTo(1), "la seconde validation ne quitte pas");
            Assert.That(ecran.ConfirmationDeQuitter, Is.False);
            ecran.Valider();
            Assert.That(quittes, Is.EqualTo(1), "une troisième validation quitte encore : elle redemande la confirmation");
        }

        [TestCase("monter")]
        [TestCase("descendre")]
        [TestCase("fermer")]
        [TestCase("reprendre")]
        [TestCase("rouvrir")]
        public void ChangerDeLigneOuReprendreAnnuleLaConfirmation(string interruption)
        {
            AllerA(LigneDeLEcran.Quitter);
            ecran.Valider();
            Assert.That(ecran.ConfirmationDeQuitter, Is.True);
            switch (interruption)
            {
                case "monter": ecran.Monter(); ecran.Descendre(); break;
                case "descendre": ecran.Descendre(); ecran.Monter(); break;
                case "fermer": ecran.Fermer(); AllerA(LigneDeLEcran.Quitter); break;
                case "reprendre": ecran.Traiter(new EntreesDuTemps.Image { reprendre = true }); AllerA(LigneDeLEcran.Quitter); break;
                case "rouvrir": ecran.Ouvrir(); AllerA(LigneDeLEcran.Quitter); break;
                default: throw new AssertionException("interruption inconnue : " + interruption);
            }
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Quitter));
            Assert.That(ecran.ConfirmationDeQuitter, Is.False, "la confirmation survit à « " + interruption + " »");
            Assert.That(ecran.Texte, Does.Not.Contain("Valider encore pour quitter"));
            ecran.Valider();
            Assert.That(quittes, Is.EqualTo(0), "après « " + interruption + " », une seule validation quitte");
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
            Assert.That(ecran.Texte, Does.Contain(string.Format("{0} / {1}", temps.tapesDuCalibrage - 1, temps.tapesDuCalibrage)));
        }

        [TestCase("fermer")]
        [TestCase("monter")]
        [TestCase("descendre")]
        [TestCase("rouvrir")]
        [TestCase("reprendre")]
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
                case "descendre": ecran.Descendre(); break;
                case "rouvrir": ecran.Ouvrir(); break;
                case "reprendre": ecran.Traiter(new EntreesDuTemps.Image { reprendre = true }); break;
                default: throw new AssertionException("interruption inconnue : " + interruption);
            }

            Assert.That(ecran.CalibrageEnCours, Is.False, "le calibrage continue après " + interruption);
            Assert.That(ecran.TapesFaites, Is.EqualTo(0));
            Assert.That(Preferences.DecalageMs, Is.EqualTo(decalage), "le décalage a changé");
            Assert.That(File.Exists(chemin), Is.False, "le fichier a été écrit");
        }

        [Test]
        public void SurLaLigneDuRetardLaMoletteAbandonneLaMesureEtRegleLeRetardALaMain()
        {
            float decalage = Preferences.DecalageMs;
            float fenetre = Preferences.DemiFenetreMs;
            LancerLeCalibrage();
            for (int i = 0; i < TAPES_DEJA_FAITES; i++) Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
            ecran.Traiter(new EntreesDuTemps.Image { molette = 1 });
            Assert.That(ecran.CalibrageEnCours, Is.False, "régler à la main n'abandonne pas la mesure en cours");
            Assert.That(ecran.TapesFaites, Is.EqualTo(0));
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.RetardDuSon), "la molette a quitté la ligne du retard");
            Assert.That(Preferences.DecalageMs, Is.EqualTo(decalage + temps.pasDuDecalage).Within(TOLERANCE_MS), "le retard n'a pas avancé d'un cran, et d'un seul");
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(fenetre), "la molette a changé la tolérance depuis la ligne du retard");
        }

        [Test]
        public void ApresUneInterruptionLeCalibrageRepartDeZero()
        {
            LancerLeCalibrage();
            for (int i = 0; i < TAPES_DEJA_FAITES; i++) Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
            ecran.Fermer();
            AllerA(LigneDeLEcran.RetardDuSon);

            ecran.Valider();
            Assert.That(ecran.CalibrageEnCours, Is.True);
            Assert.That(ecran.TapesFaites, Is.EqualTo(0), "les tapes d'avant l'interruption restent");
        }

        [Test]
        public void AvantLePremierEchantillonDuMorceauLeCalibrageNeSeLancePas()
        {
            source.TempsDsp = horloge.Depart - temps.delaiDuDepart / 2;
            Assert.That(horloge.Commence, Is.False);

            AllerA(LigneDeLEcran.RetardDuSon);
            ecran.Valider();
            Assert.That(ecran.CalibrageEnCours, Is.False, "le calibrage tape sur un morceau qui ne joue pas encore");
        }

        // Des tapes au hasard ne mesurent rien : le calibrage est refusé, le décalage et le fichier restent tels quels,
        // et la ligne dit de recommencer. Un calibrage régulier passe ensuite.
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
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text, Does.Contain("recommence"));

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

            AllerA(LigneDeLEcran.RetardDuSon);
            ecran.Valider();
            Assert.That(ecran.CalibrageEnCours, Is.False);
            Assert.That(ecran.TapesFaites, Is.EqualTo(0));
        }

        [Test]
        public void LaPauseOuverteCoupeLesEntreesDuHerosEtFermeeLesRend()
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
        public void LaMusiqueContinuePauseOuverte()
        {
            float echelle = Time.timeScale;
            var avant = horloge.Horloge;
            PoserLHorloge(PREMIER_TEMPS_VISE, 0);
            long echantillons = horloge.EchantillonsJoues;

            AllerA(LigneDeLEcran.RetardDuSon);
            ecran.Valider();

            Assert.That(horloge.Joue, Is.True, "le morceau s'arrête");
            Assert.That(Time.timeScale, Is.EqualTo(echelle), "le temps du jeu est touché");
            Assert.That(horloge.Horloge, Is.SameAs(avant));
            Assert.That(horloge.EchantillonsJoues, Is.EqualTo(echantillons), "la pause déplace l'horloge audio");
            PoserLHorloge(PREMIER_TEMPS_VISE + 1, 0);
            Assert.That(horloge.EchantillonsJoues, Is.GreaterThan(echantillons), "l'horloge audio n'avance plus");
        }

        [Test]
        public void LaToileEstFabriqueeUneFoisAuDessusDeToutEtAllumeeSeulementOuverte()
        {
            ecran.Construire();
            ecran.Construire();
            var toile = ecran.Toile;
            Assert.That(toile, Is.Not.Null);
            Assert.That(ecran.GetComponentsInChildren<Canvas>(true).Length, Is.EqualTo(1), "la toile est fabriquée plusieurs fois");
            Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(toile.sortingOrder, Is.EqualTo((int)short.MaxValue), "la toile de la pause ne passe pas au-dessus de toutes les autres");
            Assert.That(toile.gameObject.activeSelf, Is.False, "la toile est allumée pause fermée");

            var echelle = toile.GetComponent<CanvasScaler>();
            Assert.That(echelle, Is.Not.Null);
            Assert.That(echelle.uiScaleMode, Is.EqualTo(CanvasScaler.ScaleMode.ScaleWithScreenSize));
            Assert.That(echelle.referenceResolution, Is.EqualTo(new Vector2(temps.largeurDeReference, temps.hauteurDeReference)));
            Assert.That(echelle.screenMatchMode, Is.EqualTo(CanvasScaler.ScreenMatchMode.MatchWidthOrHeight));
            Assert.That(echelle.matchWidthOrHeight, Is.EqualTo(1f), "la toile ne suit pas la hauteur de l'écran");

            ecran.Ouvrir();
            Assert.That(toile.gameObject.activeSelf, Is.True, "la toile est éteinte pause ouverte");
            ecran.Fermer();
            Assert.That(toile.gameObject.activeSelf, Is.False, "la toile reste allumée pause fermée");
        }

        // Les textes de la toile disent ce que `Texte` dit, et le suivent.
        [Test]
        public void LesTextesDeLaToileSuiventLaPause()
        {
            ecran.Ouvrir();
            Assert.That(ecran.Titre.text, Is.EqualTo("Pause"));
            Assert.That(ecran.Texte, Does.StartWith("Pause"));
            foreach (LigneDeLEcran ligne in Enum.GetValues(typeof(LigneDeLEcran)))
                Assert.That(ecran.Texte, Does.Contain(ecran.NomDeLaLigne(ligne).text));
            Assert.That(ecran.Texte, Does.EndWith(ecran.Aide.text));

            ecran.Descendre();
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.Tolerance).text, Does.StartWith("» Tolérance du geste"), "le texte de la toile ne suit pas la pause");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.Reprendre).text, Is.EqualTo("Reprendre"));
        }

        [Test]
        public void LeTexteMarqueLaLigneChoisieEtDitLaToleranceEnMillisecondes()
        {
            ecran.Ouvrir();
            string tolerance = string.Format("{0:0} ms avant ou après le temps", Preferences.DemiFenetreMs);
            Assert.That(ecran.Texte, Does.Contain("» Reprendre"));
            Assert.That(ecran.Texte, Does.Not.Contain("» Tolérance"));
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.Tolerance).text, Does.Contain(tolerance));
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.Tolerance).text, Does.Contain("<size=" + temps.tailleDesMillisecondes + ">"),
                "les millisecondes ne sont pas en petit");
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.RetardDuSon).text, Does.Contain(string.Format("{0:+0;-0;0} ms", Preferences.DecalageMs)));
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.Reprendre).color, Is.EqualTo(temps.couleurDuChoix));
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.Quitter).color, Is.EqualTo(temps.couleurDuTexte));

            ecran.Descendre();
            ecran.Droite();
            Assert.That(ecran.Texte, Does.Contain("» Tolérance du geste"));
            Assert.That(ecran.Texte, Does.Contain(string.Format("{0:0} ms avant ou après le temps", Preferences.DemiFenetreMs)));
            Assert.That(Preferences.DemiFenetreMs, Is.Not.EqualTo(temps.demiFenetreDeDepart));
            Assert.That(ecran.NomDeLaLigne(LigneDeLEcran.Tolerance).text, Does.Not.Contain("±"), "le nom de la tolérance garde l'ancien format");
        }

        // Chaque ligne de réglage porte sa phrase, en mots de joueur : ce qu'elle change, et pour le retard du son,
        // quand et comment le mesurer. Les autres lignes n'en ont pas.
        [Test]
        public void ChaqueLigneDeReglagePorteSaPhrase()
        {
            ecran.Ouvrir();
            var tolerance = ecran.PhraseDeLaLigne(LigneDeLEcran.Tolerance);
            Assert.That(tolerance, Is.Not.Null, "la tolérance n'a pas de phrase");
            Assert.That(tolerance.text, Does.Contain("large").And.Contain("facile"), "la phrase ne dit pas qu'une tolérance plus large rend le geste juste plus facile");
            Assert.That(tolerance.fontSize, Is.EqualTo(temps.tailleDesPhrases));

            var retard = ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon);
            Assert.That(retard, Is.Not.Null, "le retard du son n'a pas de phrase");
            Assert.That(retard.text, Does.Contain("quand"), "la phrase ne dit pas quand mesurer");
            Assert.That(retard.text, Does.Contain("Valider").And.Contain(temps.tapesDuCalibrage + " appuis"),
                "la phrase ne dit pas comment mesurer : valider, puis appuyer sur le temps");
            Assert.That(retard.text, Does.Contain("à la main").And.Contain("◄").And.Contain("►").And.Contain("témoin"),
                "la phrase ne dit pas qu'on peut régler à la main, ni sur quoi se guider");
            Assert.That(ecran.Texte, Does.Not.Contain("tape").And.Not.Contain("Tape"), "la pause dit encore « tapes » au joueur");
            Assert.That(ecran.Texte, Does.Contain(tolerance.text).And.Contain(retard.text));

            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.Reprendre), Is.Null);
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.Quitter), Is.Null);
        }

        [Test]
        public void PendantLeCalibrageLaPhraseCompteLesTapes()
        {
            LancerLeCalibrage();
            Taper(PREMIER_TEMPS_VISE, 0);
            Assert.That(ecran.PhraseDeLaLigne(LigneDeLEcran.RetardDuSon).text, Does.Contain("1 / " + temps.tapesDuCalibrage));
        }

        // La ligne des touches se tire des liaisons : chaque geste de la pause y nomme ses liaisons, et une liaison
        // changée change le texte.
        [Test]
        public void LaLigneDesTouchesNommeChaqueLiaison()
        {
            ecran.Ouvrir();
            var e = ecran.Entrees;
            string aide = ecran.Aide.text;
            Assert.That(aide, Is.EqualTo(ecran.LigneDesTouches()));
            Assert.That(ecran.Aide.fontSize, Is.EqualTo(temps.tailleDeLAide));
            foreach (var geste in new[] { "Choisir", "Changer", "Valider", "Reprendre" })
                Assert.That(aide, Does.Contain(geste + " : "), "la ligne des touches ne dit pas comment " + geste.ToLowerInvariant());
            foreach (var action in new[] { e.Ouvrir, e.Reprendre, e.Monter, e.Descendre, e.Gauche, e.Droite, e.Valider, e.Stick, e.Clic, e.Molette })
                foreach (var nom in EntreesDuTemps.Noms(action))
                    Assert.That(aide, Does.Contain(nom), "la ligne des touches ne nomme pas « " + nom + " » de " + action.name);
        }

        [Test]
        public void UneLiaisonChangeeChangeLaLigneDesTouches()
        {
            ecran.Ouvrir();
            string avant = ecran.Aide.text;
            Assert.That(avant, Does.Contain("Espace"));
            var valider = ecran.Entrees.Valider;
            int espace = valider.bindings.ToList().FindIndex(lien => lien.path == "<Keyboard>/space");
            Assert.That(espace, Is.GreaterThanOrEqualTo(0));
            valider.ApplyBindingOverride(espace, "<Keyboard>/tab");
            ecran.Descendre();

            Assert.That(ecran.Aide.text, Is.Not.EqualTo(avant), "la ligne des touches ne suit pas la liaison changée");
            Assert.That(ecran.Aide.text, Does.Not.Contain("Espace"));
            Assert.That(ecran.Aide.text, Does.Contain(EntreesDuTemps.NomDuControle("<Keyboard>/tab")));
        }

        [Test]
        public void LeVoileCouvreLEcranEtLePanneauEstOpaque()
        {
            ecran.Ouvrir();
            var voile = ecran.Voile;
            Assert.That(voile, Is.Not.Null, "pas de voile");
            Assert.That(voile.color, Is.EqualTo(temps.couleurDuFondDeLEcran));
            Assert.That(voile.rectTransform.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(voile.rectTransform.anchorMax, Is.EqualTo(Vector2.one));

            var panneau = ecran.Panneau;
            Assert.That(panneau, Is.Not.Null, "pas de panneau");
            Assert.That(panneau.color, Is.EqualTo(temps.couleurDuPanneau));
            Assert.That(panneau.color.a, Is.EqualTo(1f), "le panneau laisse voir l'arène à travers les lettres");
            Assert.That(panneau.rectTransform.anchorMin, Is.EqualTo(new Vector2(0.5f, 0.5f)), "le panneau n'est pas centré");
            Assert.That(panneau.rectTransform.anchorMax, Is.EqualTo(new Vector2(0.5f, 0.5f)), "le panneau n'est pas centré");
            Assert.That(panneau.transform.GetSiblingIndex(), Is.GreaterThan(voile.transform.GetSiblingIndex()), "le voile passe devant le panneau");

            // La page « Commandes et règles » est opaque et centrée comme le panneau, et passe devant le voile.
            var page = ecran.Page;
            Assert.That(page, Is.Not.Null, "pas de page des commandes");
            Assert.That(page.color, Is.EqualTo(temps.couleurDuPanneau));
            Assert.That(page.rectTransform.anchorMin, Is.EqualTo(new Vector2(0.5f, 0.5f)), "la page n'est pas centrée");
            Assert.That(page.rectTransform.anchorMax, Is.EqualTo(new Vector2(0.5f, 0.5f)), "la page n'est pas centrée");
            Assert.That(page.transform.GetSiblingIndex(), Is.GreaterThan(voile.transform.GetSiblingIndex()), "le voile passe devant la page");

            // La page du répertoire, de même.
            var repertoire = ecran.PageDuRepertoire;
            Assert.That(repertoire, Is.Not.Null, "pas de page du répertoire");
            Assert.That(repertoire.color, Is.EqualTo(temps.couleurDuPanneau));
            Assert.That(repertoire.rectTransform.anchorMin, Is.EqualTo(new Vector2(0.5f, 0.5f)), "la page du répertoire n'est pas centrée");
            Assert.That(repertoire.rectTransform.anchorMax, Is.EqualTo(new Vector2(0.5f, 0.5f)), "la page du répertoire n'est pas centrée");
            Assert.That(repertoire.transform.GetSiblingIndex(), Is.GreaterThan(voile.transform.GetSiblingIndex()), "le voile passe devant la page du répertoire");
            foreach (var texte in ecran.Toile.GetComponentsInChildren<Text>(true))
                Assert.That(texte.transform.IsChildOf(panneau.transform) || texte.transform.IsChildOf(page.transform) || texte.transform.IsChildOf(repertoire.transform), Is.True,
                    texte.name + " n'est posé ni sur le panneau ni sur une page");
        }

        [Test]
        public void LesCouleursDeLaPauseSontSombresOuFroidesJamaisRouges()
        {
            Assert.That(temps.tailleDuTexteDeLEcran, Is.GreaterThan(0), "la taille du texte n'est pas réglée");
            var fond = temps.couleurDuFondDeLEcran;
            Assert.That(fond.a, Is.GreaterThan(0), "le voile est transparent");
            Assert.That(fond.a, Is.LessThan(1), "le voile cache toute l'arène");
            foreach (var couleur in new[] { fond, temps.couleurDuPanneau })
            {
                Assert.That(couleur.b, Is.GreaterThan(couleur.r), "le fond n'est pas froid");
                Assert.That(Mathf.Max(couleur.r, couleur.g, couleur.b), Is.LessThan(0.5f), "le fond n'est pas sombre");
            }
            foreach (var couleur in new[] { temps.couleurDuSurvol, temps.couleurDeLaFlecheEteinte, temps.couleurDuTemoinEteint })
            {
                Assert.That(couleur.a, Is.EqualTo(1f), "une couleur de la pause est transparente");
                Assert.That(couleur.b, Is.GreaterThan(couleur.r), "une couleur de la pause n'est pas froide");
                Assert.That(Mathf.Max(couleur.r, couleur.g, couleur.b), Is.LessThan(0.5f), "le survol, la flèche éteinte ou le témoin éteint n'est pas sombre");
            }
            foreach (var couleur in new[] { temps.couleurDuTexte, temps.couleurDuChoix, temps.couleurDesPhrases })
            {
                Assert.That(couleur.a, Is.EqualTo(1f), "un texte de la pause est transparent");
                Assert.That(couleur.r, Is.LessThan(Mathf.Max(couleur.g, couleur.b)), "le rouge domine : la couleur n'est pas froide");
            }
        }

        // La toile suit la hauteur de l'écran : de 1280 × 720 à 1920 × 1080, elle mesure la largeur de l'écran fois la
        // hauteur de référence sur sa hauteur, sur la hauteur de référence. Le panneau y tient en entier, et chaque texte
        // tient dans le panneau, à sa hauteur, le titre et les noms sur une seule ligne, sans toucher les flèches.
        [TestCase(1280, 720)]
        [TestCase(1600, 900)]
        [TestCase(1920, 1080)]
        [TestCase(1280, 800)]
        public void LePanneauCouvreToutLeTexteEtTientALEcran(int largeur, int hauteur) => VerifierLePanneauALEcran(largeur, hauteur);

        void VerifierLePanneauALEcran(int largeur, int hauteur)
        {
            // La confirmation est le plus long des noms de « Quitter le jeu » ; le retard à sa borne basse, le plus long
            // des noms du retard (« -250 ms » avec la donnée livrée) ; la tolérance à sa borne haute, le plus long des
            // noms de la tolérance (« 150 ms avant ou après le temps » avec la donnée livrée) ; le battement au sol affiché,
            // le plus long des deux noms du battement.
            Preferences.ReglerLeDecalage(-temps.decalageMax);
            Preferences.ReglerLaFenetre(temps.demiFenetreMax);
            Preferences.BattementAuSol = true;
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMax), "la tolérance n'est pas à sa borne haute");
            AllerA(LigneDeLEcran.Quitter);
            ecran.Valider();
            Assert.That(ecran.ConfirmationDeQuitter, Is.True);
            var toile = new Vector2(largeur * temps.hauteurDeReference / hauteur, temps.hauteurDeReference);

            var cadre = ecran.Panneau.rectTransform;
            var panneau = cadre.rect;
            Assert.That(panneau.width, Is.GreaterThan(0));
            Assert.That(panneau.height, Is.GreaterThan(0), "le panneau n'a pas de hauteur : son texte n'est pas mis en page");
            Assert.That(panneau.width, Is.LessThanOrEqualTo(toile.x), "le panneau déborde de l'écran en largeur à " + largeur + " × " + hauteur);
            Assert.That(panneau.height, Is.LessThanOrEqualTo(toile.y), "le panneau déborde de l'écran en hauteur à " + largeur + " × " + hauteur);

            var textes = ecran.Panneau.GetComponentsInChildren<Text>(true);
            Assert.That(textes.Length, Is.GreaterThanOrEqualTo(8), "le panneau n'a pas ses textes : le contrôle ne prouve rien");
            var coins = new Vector3[4];
            foreach (var texte in textes)
            {
                Assert.That(texte.text, Is.Not.Empty, texte.name + " est vide");
                texte.rectTransform.GetWorldCorners(coins);
                foreach (var coin in coins)
                {
                    var dansLePanneau = (Vector2)cadre.InverseTransformPoint(coin);
                    Assert.That(dansLePanneau.x, Is.InRange(panneau.xMin - JEU_DE_LA_TOILE, panneau.xMax + JEU_DE_LA_TOILE), texte.name + " sort du panneau");
                    Assert.That(dansLePanneau.y, Is.InRange(panneau.yMin - JEU_DE_LA_TOILE, panneau.yMax + JEU_DE_LA_TOILE), texte.name + " sort du panneau");
                }
                Assert.That(texte.preferredHeight, Is.LessThanOrEqualTo(texte.rectTransform.rect.height + JEU_DE_LA_TOILE), texte.name + " déborde en hauteur : " + texte.text);
            }

            var uneLigne = new List<Text> { ecran.Titre };
            foreach (LigneDeLEcran ligne in Enum.GetValues(typeof(LigneDeLEcran))) uneLigne.Add(ecran.NomDeLaLigne(ligne));
            foreach (var texte in uneLigne)
                Assert.That(texte.preferredWidth, Is.LessThanOrEqualTo(texte.rectTransform.rect.width), texte.name + " revient à la ligne : " + texte.text);
            var tolerance = ecran.NomDeLaLigne(LigneDeLEcran.Tolerance);
            Assert.That(tolerance.preferredWidth, Is.LessThanOrEqualTo(tolerance.rectTransform.rect.width - 2 * temps.largeurDesFleches),
                "le nom de la tolérance passe sous ses flèches");
            var retard = ecran.NomDeLaLigne(LigneDeLEcran.RetardDuSon);
            Assert.That(retard.preferredWidth, Is.LessThanOrEqualTo(retard.rectTransform.rect.width - 2 * temps.largeurDesFleches),
                "le nom du retard passe sous ses flèches");
            var battement = ecran.NomDeLaLigne(LigneDeLEcran.BattementAuSol);
            Assert.That(battement.text, Does.Contain(EcranDuTemps.BATTEMENT_AFFICHE), "le battement au sol n'est pas affiché : le contrôle mesure le mauvais nom");
            Assert.That(battement.preferredWidth, Is.LessThanOrEqualTo(battement.rectTransform.rect.width - 2 * temps.largeurDesFleches),
                "le nom du battement passe sous ses flèches");
            var chiffres = ecran.NomDeLaLigne(LigneDeLEcran.ChiffresDesDegats);
            Assert.That(chiffres.text, Does.Contain(EcranDuTemps.CHIFFRES_AFFICHES), "les chiffres des dégâts ne sont pas affichés : le contrôle mesure le mauvais nom");
            Assert.That(chiffres.preferredWidth, Is.LessThanOrEqualTo(chiffres.rectTransform.rect.width - 2 * temps.largeurDesFleches),
                "le nom des chiffres des dégâts passe sous ses flèches");
        }

        // ------------------------------- le combat suspendu

        const string COMBAT_SUSPENDU = "Le combat est suspendu : la Vie, le combo et l'ultime ne bougent pas.";

        // Un combo du héros d'essai, à zéro, branché sur ses gestes et relié à la pause. Ses réglages sont détruits après
        // le test.
        ComboDuHeros PoserUnCombo()
        {
            couchesDuCombo = CouchesEnSceneTests.CouchesLivrees();
            var combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.horloge = horloge;
            combo.reglages = couchesDuCombo;
            combo.Brancher();
            ecran.combo = combo;
            return combo;
        }

        // `n` dashs pressés pile sur le temps, à partir du temps `premier`, chacun mené jusqu'au bout et lu par le combo
        // sur l'horloge audio : rend le temps du dernier.
        long GestesJustes(ComboDuHeros combo, int n, long premier = PREMIER_TEMPS_VISE)
        {
            int avant = combo.Valeur;
            for (int i = 0; i < n; i++)
            {
                source.TempsDsp = horloge.Depart + (premier + i) * DureeDUnTemps;
                Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash ne part pas");
                controle.Avancer(reglages.dureeDuDash * 2);
                combo.Actualiser();
            }
            Assert.That(combo.Valeur, Is.EqualTo(Math.Min(avant + n, couchesDuCombo.comboMaximal)), "les dashs ne sont pas tous jugés sur le temps : le test ne prouve rien");
            return premier + n - 1;
        }

        // Pose l'horloge audio 10 ms après le temps `t` du morceau, puis lit le combo et le compteur, dans l'ordre d'une
        // image.
        void Image(ComboDuHeros combo, double t, CompteurDuCombo compteur = null)
        {
            source.TempsDsp = horloge.Depart + t * DureeDUnTemps + 0.010;
            combo.Actualiser();
            if (compteur != null) compteur.Actualiser();
        }

        // Le délai que la phrase de la pause dit, en temps ; -1 quand elle n'en dit pas.
        static int DelaiDit(string phrase)
        {
            var lu = Regex.Match(phrase, @"retomber dans (\d+) temps");
            return lu.Success ? int.Parse(lu.Groups[1].Value) : -1;
        }

        // Sous le titre, la pause dit que le combat est suspendu, ce que vaut le combo du héros et dans combien de temps il
        // commence à retomber, sur les rangées que les réglages lui réservent. La phrase qui ne dit que « Combo : 3. »
        // échoue.
        [Test]
        public void LaPauseDitQueLeCombatEstSuspenduEtCeQueVautLeComboAvecSonDelai()
        {
            var combo = PoserUnCombo();
            const int TEMPS_ATTENDUS = 2;
            int delai = couchesDuCombo.tempsAvantLErosion;
            Assert.That(TEMPS_ATTENDUS, Is.LessThan(delai), "le délai livré est trop court pour qu'il en reste à l'ouverture");
            long dernier = GestesJustes(combo, 3);
            Image(combo, dernier + TEMPS_ATTENDUS);
            Assert.That(combo.TempsAvantLErosion, Is.EqualTo(delai - TEMPS_ATTENDUS), "le combo ne lit pas le délai qui reste : le test ne prouve rien");

            ecran.Ouvrir();
            var phrase = ecran.PhraseDuCombat;
            Assert.That(phrase, Is.Not.Null, "la pause n'a pas de phrase du combat");
            Assert.That(phrase.text, Is.EqualTo(COMBAT_SUSPENDU + " Combo : 3, qui commence à retomber dans " + (delai - TEMPS_ATTENDUS) + " temps."));
            Assert.That(phrase.text, Does.Not.EndWith("Combo : 3."), "la pause ne dit que le nombre, pas son délai");
            Assert.That(ecran.Texte, Does.Contain(phrase.text));
            Assert.That(phrase.transform.GetSiblingIndex(), Is.EqualTo(ecran.Titre.transform.GetSiblingIndex() + 1), "la phrase n'est pas sous le titre");
            Assert.That(phrase.rectTransform.rect.height, Is.EqualTo(temps.rangeesDeLaPhraseDuCombat * temps.hauteurDUneRangeeDePhrase).Within(JEU_DE_LA_TOILE));
            Assert.That(phrase.preferredHeight, Is.LessThanOrEqualTo(phrase.rectTransform.rect.height + JEU_DE_LA_TOILE), "la phrase du combat déborde ses rangées");

            // Le combo qui change entre deux ouvertures se lit à la suivante, son délai aussi.
            ecran.Fermer();
            GestesJustes(combo, 1, dernier + TEMPS_ATTENDUS + 1);
            ecran.Ouvrir();
            Assert.That(phrase.text, Does.EndWith("Combo : 4, qui commence à retomber dans " + delai + " temps."));
        }

        // Le combo qui retombe déjà se dit avec son érosion, et le combo nul sans délai.
        [Test]
        public void LaPauseDitLeComboQuiRetombeEtLeComboNul()
        {
            var combo = PoserUnCombo();
            ecran.Ouvrir();
            Assert.That(ecran.PhraseDuCombat.text, Is.EqualTo(COMBAT_SUSPENDU + " Combo : 0."), "le combo nul se dit avec un délai");
            ecran.Fermer();

            int delai = couchesDuCombo.tempsAvantLErosion;
            long dernier = GestesJustes(combo, 3);
            Image(combo, dernier + delai + 1);
            Assert.That(combo.Valeur, Is.EqualTo(3 - couchesDuCombo.erosionParTemps), "le combo ne retombe pas encore : le test ne prouve rien");
            Assert.That(combo.TempsAvantLErosion, Is.EqualTo(0));
            ecran.Ouvrir();
            Assert.That(ecran.PhraseDuCombat.text, Is.EqualTo(COMBAT_SUSPENDU + " Combo : " + combo.Valeur + ", qui retombe de " + couchesDuCombo.erosionParTemps + " par temps dès la reprise."),
                "le combo qui retombe ne se dit pas");
            Assert.That(DelaiDit(ecran.PhraseDuCombat.text), Is.EqualTo(-1), "le combo qui retombe se dit avec un délai");
            ecran.Fermer();

            for (long t = dernier + delai + 2; combo.Valeur > 0; t++) Image(combo, t);
            ecran.Ouvrir();
            Assert.That(ecran.PhraseDuCombat.text, Is.EqualTo(COMBAT_SUSPENDU + " Combo : 0."), "le combo retombé à zéro se dit encore en train de retomber");
        }

        // Les phrases les plus longues des trois cas, au combo le plus haut, tiennent dans les rangées de la phrase.
        [Test]
        public void LaPhraseDuCombatTientDansSesRangeesDansLesTroisCas()
        {
            var combo = PoserUnCombo();
            float rangees = temps.rangeesDeLaPhraseDuCombat * temps.hauteurDUneRangeeDePhrase;
            void Verifier(string quand)
            {
                ecran.Ouvrir();
                var phrase = ecran.PhraseDuCombat;
                Assert.That(phrase.rectTransform.rect.height, Is.EqualTo(rangees).Within(JEU_DE_LA_TOILE));
                Assert.That(phrase.preferredHeight, Is.LessThanOrEqualTo(rangees + JEU_DE_LA_TOILE), quand + " : la phrase déborde ses rangées : " + phrase.text);
                ecran.Fermer();
            }
            Verifier("combo nul");
            long dernier = GestesJustes(combo, couchesDuCombo.comboMaximal);
            Assert.That(ecran.combo.TempsAvantLErosion, Is.EqualTo(couchesDuCombo.tempsAvantLErosion));
            Verifier("au combo le plus haut, le délai entier");
            Image(combo, dernier + couchesDuCombo.tempsAvantLErosion + 1);
            Assert.That(combo.Valeur, Is.GreaterThanOrEqualTo(10), "le combo qui retombe n'a plus deux chiffres : la phrase la plus longue n'est pas éprouvée");
            Verifier("au combo le plus haut qui retombe");
        }

        // Combat suspendu pendant 60 s d'horloge audio, lue image par image : le délai que la pause dit à l'ouverture est le
        // nombre de marques allumées à la reprise, et le combo est celui qu'elle a dit.
        [Test]
        public void LeDelaiDitALOuvertureEstCeluiDesMarquesALaReprise()
        {
            var combo = PoserUnCombo();
            var compteur = Poser(new GameObject("Compteur d'essai")).AddComponent<CompteurDuCombo>();
            compteur.combo = combo;
            compteur.heros = controle;
            compteur.Fabriquer();
            const int TEMPS_ATTENDUS = 2;
            long dernier = GestesJustes(combo, 3);
            double ouverture = dernier + TEMPS_ATTENDUS;
            Image(combo, ouverture, compteur);

            ecran.Ouvrir();
            Assert.That(controle.CombatSuspendu, Is.True, "la pause ne suspend pas le combat");
            int dit = DelaiDit(ecran.PhraseDuCombat.text);
            Assert.That(dit, Is.GreaterThan(0), "la pause ne dit pas de délai : « " + ecran.PhraseDuCombat.text + " »");
            int tempsDeLaPause = (int)Math.Round(60 / DureeDUnTemps);
            for (int t = 0; t <= tempsDeLaPause * 2; t++) Image(combo, ouverture + t / 2.0, compteur);
            ecran.Fermer();
            Assert.That(controle.CombatSuspendu, Is.False, "la reprise ne rend pas le combat");

            Image(combo, ouverture + tempsDeLaPause, compteur);
            Assert.That(compteur.MarquesAllumees, Is.EqualTo(dit), "le délai dit à l'ouverture n'est pas celui des marques à la reprise");
            Assert.That(combo.TempsAvantLErosion, Is.EqualTo(dit));
            Assert.That(compteur.TexteFixe.text, Is.EqualTo("Combo 3"), "la reprise ne rend pas le combo dit par la pause");
        }

        // Sans combo relié, la phrase ne dit pas de nombre, et un avertissement le déclare.
        [Test]
        public void SansComboRelieLaPhraseNeDitPasDeNombreEtLeJournalLeDit()
        {
            LogAssert.Expect(LogType.Warning, new Regex("PAUSE : aucun combo relié"));
            ecran.Ouvrir();
            Assert.That(ecran.PhraseDuCombat.text, Is.EqualTo(EcranDuTemps.PHRASE_DU_COMBAT));
            ecran.Fermer();
            ecran.Ouvrir();
            Assert.That(ecran.PhraseDuCombat.text, Does.Not.Contain("Combo :"));
        }

        // ------------------------------- les emplacements du butin

        // Relie à la pause l'équipement du jeu, vide, et les réglages du butin livrés.
        EquipementDuHeros RelierLEquipement()
        {
            var porteur = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            porteur.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(porteur.Preparer(), Is.True, "le fichier d'objets du jeu est refusé : " + porteur.Refus);
            var butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(butin, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            ecran.equipement = porteur;
            ecran.reglagesDuButin = butin;
            return porteur;
        }

        // Les lignes que la pause doit dire pour `porteur`, tirées de ses données : un emplacement par rangée, « rien » quand
        // il est vide, sinon le nom de l'objet à l'écran.
        static string[] LignesAttendues(EquipementDuHeros porteur) =>
            porteur.Butin.Emplacements.Select(e => e + " : " + (porteur.Porte(e) != null ? porteur.Porte(e).Nom.Replace('-', ' ') : "rien")).ToArray();

        // Sous la phrase du combat, la pause dit chaque emplacement et ce qu'il porte, une rangée chacun : « rien » d'abord,
        // puis le nom à l'écran de l'objet équipé, relu à la réouverture. Un texte qui n'écrit que les emplacements, ou
        // qui garde le nom du fichier, échoue.
        [Test]
        public void LaPauseDitChaqueEmplacementEtCeQuIlPorte()
        {
            var porteur = RelierLEquipement();
            ecran.Ouvrir();
            var texte = ecran.Emplacements;
            Assert.That(texte, Is.Not.Null, "la pause n'a pas de texte des emplacements");
            Assert.That(porteur.Butin.Emplacements.Count, Is.GreaterThan(1), "le jeu n'a qu'un emplacement : le contrôle ne prouve rien");
            var vide = LignesAttendues(porteur);
            Assert.That(vide, Is.All.EndsWith(" : rien"));
            Assert.That(texte.text, Is.EqualTo(string.Join("\n", vide)), "la pause ne dit pas trois emplacements vides");
            Assert.That(ecran.Texte, Does.Contain(texte.text), "le texte de la pause ne contient pas les emplacements");
            Assert.That(texte.transform.GetSiblingIndex(), Is.EqualTo(ecran.PhraseDuCombat.transform.GetSiblingIndex() + 1), "les emplacements ne sont pas sous la phrase du combat");

            ecran.Fermer();
            var objet = porteur.Butin.Objets.First(o => o.Rarete == Rarete.Rare && o.Nom.Contains("-"));
            porteur.Echanger(objet.Emplacement, objet);
            ecran.Ouvrir();
            var equipe = LignesAttendues(porteur);
            Assert.That(equipe.Count(l => !l.EndsWith(" : rien")), Is.EqualTo(1), "le test n'a équipé qu'un objet");
            Assert.That(texte.text, Is.EqualTo(string.Join("\n", equipe)), "la pause ne dit pas l'objet équipé à la réouverture");
            Assert.That(texte.text, Does.Contain(objet.Emplacement + " : " + objet.Nom.Replace('-', ' ')));
            Assert.That(texte.text, Does.Not.Contain(objet.Nom), "la pause dit le nom du fichier, tirets compris");

            ecran.Fermer();
            porteur.Vider();
            ecran.Ouvrir();
            Assert.That(texte.text, Is.EqualTo(string.Join("\n", vide)), "la pause ne dit pas l'équipement vidé");
        }

        // Les emplacements gardent leurs rangées quoi qu'ils disent : la hauteur du panneau ne bouge pas quand un objet est
        // équipé, et le texte tient dans les rangées que les réglages du butin lui réservent.
        [Test]
        public void LesEmplacementsGardentLeursRangeesEtLaHauteurDuPanneauNeBougePas()
        {
            var porteur = RelierLEquipement();
            var butin = ecran.reglagesDuButin;
            ecran.Ouvrir();
            var texte = ecran.Emplacements;
            float reservee = butin.rangeesDesEmplacements * temps.hauteurDUneRangeeDePhrase;
            Assert.That(butin.rangeesDesEmplacements, Is.EqualTo(porteur.Butin.Emplacements.Count), "les rangées réservées ne sont pas une par emplacement");
            Assert.That(texte.rectTransform.rect.height, Is.EqualTo(reservee).Within(JEU_DE_LA_TOILE));
            Assert.That(texte.preferredHeight, Is.LessThanOrEqualTo(reservee + JEU_DE_LA_TOILE), "les emplacements débordent leurs rangées : " + texte.text);
            float hauteur = ecran.Panneau.rectTransform.rect.height;

            foreach (var objet in porteur.Butin.Objets)
            {
                ecran.Fermer();
                porteur.Echanger(objet.Emplacement, objet);
                ecran.Ouvrir();
                Assert.That(texte.preferredHeight, Is.LessThanOrEqualTo(reservee + JEU_DE_LA_TOILE), "les emplacements débordent leurs rangées avec " + objet.Nom + " : " + texte.text);
                Assert.That(texte.preferredWidth, Is.LessThanOrEqualTo(texte.rectTransform.rect.width), "un emplacement revient à la ligne avec " + objet.Nom + " : " + texte.text);
                Assert.That(ecran.Panneau.rectTransform.rect.height, Is.EqualTo(hauteur).Within(JEU_DE_LA_TOILE), "le panneau change de hauteur avec " + objet.Nom);
            }
        }

        // Sans équipement relié, ou sans les réglages du butin, la pause n'a ni texte ni rangées : son panneau est plus bas
        // des rangées réservées et de l'écart qui les sépare.
        [Test]
        public void SansEquipementLaPauseNeDitRienDesEmplacementsEtNeReservePasDeRangees()
        {
            ecran.Ouvrir();
            Assert.That(ecran.Emplacements, Is.Null, "la pause a un texte des emplacements sans équipement");
            Assert.That(ecran.Texte, Does.Not.Contain(" : rien"));
            float sans = ecran.Panneau.rectTransform.rect.height;
            Assert.That(sans, Is.GreaterThan(0), "le panneau n'a pas de hauteur : le contrôle ne prouve rien");
            ecran.Fermer();

            var autre = Poser(new GameObject("Autre pause d'essai")).AddComponent<EcranDuTemps>();
            autre.horloge = horloge;
            autre.heros = controle;
            var porteur = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            porteur.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            autre.equipement = porteur;
            autre.Ouvrir();
            Assert.That(autre.Emplacements, Is.Null, "sans réglages du butin, la pause réserve des rangées");
            Assert.That(autre.Panneau.rectTransform.rect.height, Is.EqualTo(sans).Within(JEU_DE_LA_TOILE));
            autre.Fermer();

            RelierLEquipement();
            var avec = Poser(new GameObject("Pause équipée d'essai")).AddComponent<EcranDuTemps>();
            avec.horloge = horloge;
            avec.heros = controle;
            avec.equipement = ecran.equipement;
            avec.reglagesDuButin = ecran.reglagesDuButin;
            avec.Ouvrir();
            Assert.That(avec.Emplacements, Is.Not.Null);
            float reservee = avec.reglagesDuButin.rangeesDesEmplacements * temps.hauteurDUneRangeeDePhrase + temps.ecartEntreLesLignes;
            Assert.That(avec.Panneau.rectTransform.rect.height, Is.EqualTo(sans + reservee).Within(JEU_DE_LA_TOILE), "le panneau n'est pas plus haut des rangées réservées");
            avec.Fermer();
        }

        // Avec l'équipement relié, le panneau de la pause tient encore à l'écran et chaque texte dans sa boîte, aux quatre
        // tailles d'écran, au pire des noms, tous les emplacements pleins.
        [TestCase(1280, 720)]
        [TestCase(1600, 900)]
        [TestCase(1920, 1080)]
        [TestCase(1280, 800)]
        public void AvecLEquipementLePanneauTientEncoreALEcran(int largeur, int hauteur)
        {
            var porteur = RelierLEquipement();
            foreach (var emplacement in porteur.Butin.Emplacements)
            {
                var plusLong = porteur.Butin.Objets.Where(o => o.Emplacement == emplacement).OrderByDescending(o => o.Nom.Length).First();
                porteur.Echanger(emplacement, plusLong);
            }
            VerifierLePanneauALEcran(largeur, hauteur);
            Assert.That(ecran.Emplacements.text, Does.Not.Contain(" : rien"), "un emplacement est vide : le pire des noms n'est pas éprouvé");
        }

        // ------------------------------- la page « Commandes et règles »

        // Ouvre la pause et la page des commandes, par la validation de sa ligne.
        void OuvrirLaPage()
        {
            AllerA(LigneDeLEcran.CommandesEtRegles);
            ecran.Valider();
            Assert.That(ecran.PageOuverte, Is.True, "valider « Commandes et règles » n'ouvre pas sa page");
        }

        [Test]
        public void LaPageSOuvreALaPlaceDuPanneauEtSeRefermeSurSaLigne()
        {
            OuvrirLaPage();
            Assert.That(ecran.Page.gameObject.activeInHierarchy, Is.True, "la page ouverte ne se voit pas");
            Assert.That(ecran.Panneau.gameObject.activeInHierarchy, Is.False, "le panneau des lignes reste sous la page");
            Assert.That(ecran.Ouvert, Is.True);

            // La page ouverte, choisir et changer ne font rien : ni ligne, ni réglage.
            float tolerance = Preferences.DemiFenetreMs;
            ecran.Traiter(new EntreesDuTemps.Image { descendre = true });
            ecran.Traiter(new EntreesDuTemps.Image { droite = true, molette = 2 });
            Assert.That(ecran.PageOuverte, Is.True);
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.CommandesEtRegles));
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(tolerance));

            foreach (var (geste, image) in new[]
            {
                ("valider", new EntreesDuTemps.Image { valider = true }),
                ("cliquer", new EntreesDuTemps.Image { clic = true, pointeur = HorsDuPanneau() }),
                ("reprendre", new EntreesDuTemps.Image { reprendre = true }),
                ("ouvrir", new EntreesDuTemps.Image { ouvrir = true }),
            })
            {
                if (!ecran.PageOuverte) ecran.Valider();
                Assert.That(ecran.PageOuverte, Is.True, "la page ne se rouvre pas avant « " + geste + " »");
                ecran.Traiter(image);
                Assert.That(ecran.PageOuverte, Is.False, "« " + geste + " » ne referme pas la page");
                Assert.That(ecran.Ouvert, Is.True, "« " + geste + " » ferme la pause au lieu de la page");
                Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.CommandesEtRegles), "« " + geste + " » ne revient pas sur « Commandes et règles »");
                Assert.That(ecran.Panneau.gameObject.activeInHierarchy, Is.True, "le panneau ne revient pas après « " + geste + " »");
                Assert.That(ecran.Page.gameObject.activeInHierarchy, Is.False);
            }

            // Fermer la pause referme la page : la pause rouverte montre ses lignes.
            ecran.Valider();
            ecran.Fermer();
            Assert.That(ecran.PageOuverte, Is.False, "la pause fermée laisse la page ouverte");
            ecran.Ouvrir();
            Assert.That(ecran.PageOuverte, Is.False);
            Assert.That(ecran.Panneau.gameObject.activeInHierarchy, Is.True);
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Reprendre));

            // Un clic sur la ligne l'ouvre aussi.
            Cliquer(ecran.RectDeLaLigne(LigneDeLEcran.CommandesEtRegles));
            Assert.That(ecran.PageOuverte, Is.True, "un clic sur « Commandes et règles » n'ouvre pas sa page");
        }

        // Les rangées que la page doit montrer pour la famille `famille` : celles des légendes, sur les liaisons du héros et de
        // la pause, la suite de l'arme portée comptant ses coups.
        List<RangeeDuPanneau> RangeesAttendues(FamilleDAppareil famille) =>
            LegendesDesCommandes.Rangees(controle.Entrees, ecran.Entrees, PanneauDesCommandes.CoupsDeLaSuiteDe(controle), famille, ecran.NomDeLaTouche);

        // Les icônes de la page, avec la boîte de chacune depuis le coin haut gauche de la page, en unités de la toile.
        List<(PanneauDesCommandes.IconeALEcran icone, Rect boite)> BoitesDesIcones()
        {
            var conteneur = (RectTransform)ecran.IconesDeLaPage[0].image.rectTransform.parent;
            var colonne = new Rect(conteneur.anchoredPosition.x, -conteneur.anchoredPosition.y, conteneur.sizeDelta.x, conteneur.sizeDelta.y);
            return ecran.IconesDeLaPage.Select(i =>
            {
                var rect = i.image.rectTransform;
                return (i, new Rect(colonne.x + rect.anchoredPosition.x, colonne.y + colonne.height - rect.anchoredPosition.y, rect.sizeDelta.x, rect.sizeDelta.y));
            }).ToList();
        }

        // La page porte, à gauche, le panneau des commandes entier en icônes (les mêmes rangées que les légendes pour la
        // famille de l'appareil, une icône par bouton, une pointe et une icône par coup) et, à droite, exactement les cinq
        // phrases de règles, avec leurs rangées : la zone, le hors-temps, la vie, le combo, l'ultime ; puis le retour tiré des
        // liaisons. Le panneau n'a plus les phrases : la page est seule à les dire.
        [Test]
        public void LaPagePorteLePanneauEnIconesACaucheEtLesCinqPhrasesADroite()
        {
            couchesDuCombo = CouchesEnSceneTests.CouchesLivrees();
            var couches = couchesDuCombo;
            horloge.couches = couches;
            ecran.NomDeLaTouche = touche => touche;
            ecran.FamilleImposee = FamilleDAppareil.Lettres;
            OuvrirLaPage();

            var attendues = RangeesAttendues(FamilleDAppareil.Lettres);
            Assert.That(attendues, Is.Not.Empty, "aucune rangée des légendes : la comparaison ne prouve rien");
            var phrasesAttendues = new (string texte, int rangees)[]
            {
                (LegendesDesCommandes.PHRASE_DE_LA_ZONE, reglages.rangeesDeLaPhraseDeLaZone),
                (LegendesDesCommandes.PHRASE_HORS_DU_TEMPS, reglages.rangeesDeLaPhraseHorsDuTemps),
                (LegendesDesCommandes.PHRASE_DE_LA_VIE, reglages.rangeesDeLaPhraseDeLaVie),
                (LegendesDesCommandes.PhraseDuCombo(couches), reglages.rangeesDeLaPhraseDuCombo),
                (LegendesDesCommandes.PhraseDeLUltime(reglages), reglages.rangeesDeLaPhraseDeLUltime),
            };
            Assert.That(phrasesAttendues, Has.Length.EqualTo(5));
            Assert.That(phrasesAttendues.Select(p => p.rangees), Has.All.GreaterThan(0), "une phrase n'a pas ses rangées réglées : la preuve ne prouve rien");
            var duPanneau = PanneauDesCommandes.PhrasesDuPanneau(reglages, couches);
            Assert.That(duPanneau.Select(f => (f.texte, f.rangees)), Is.EqualTo(phrasesAttendues), "les phrases que lit la pause ne sont pas les cinq attendues, avec leurs rangées");

            // À gauche : les rangées des légendes, et une icône par bouton, par pointe et par coup.
            Assert.That(ecran.RangeesDeLaPage.Select(r => r.nom), Is.EqualTo(attendues.Select(r => r.nom)), "la page ne montre pas les rangées du panneau");
            for (int i = 0; i < attendues.Count; i++)
            {
                Assert.That(ecran.RangeesDeLaPage[i].boutons, Is.EqualTo(attendues[i].boutons), "les boutons de la rangée « " + attendues[i].nom + " » ne sont pas ceux des légendes");
                Assert.That(ecran.RangeesDeLaPage[i].coups, Is.EqualTo(attendues[i].coups), "les coups de la rangée « " + attendues[i].nom + " » ne sont pas ceux des légendes");
            }
            int boutons = attendues.Sum(r => r.boutons.Count);
            int coups = attendues.Sum(r => r.coups.Count);
            var icones = ecran.IconesDeLaPage;
            Assert.That(icones.Count(i => i.donnee.EstUnBouton), Is.EqualTo(boutons), "la page n'a pas une icône par bouton");
            Assert.That(icones.Count(i => i.donnee.dessin == LegendesDesCommandes.PUIS), Is.EqualTo(attendues.Count), "la page n'a pas une pointe par rangée");
            Assert.That(icones.Count(i => !i.donnee.EstUnBouton && i.donnee.dessin != LegendesDesCommandes.PUIS), Is.EqualTo(coups), "la page n'a pas une icône par coup");
            Assert.That(icones.Count(i => i.donnee.coup != null), Is.GreaterThan(0), "aucune icône de la page ne dit un coup : la preuve ne prouve rien");
            Assert.That(icones.Select(i => i.donnee.dessin), Is.Not.Empty);
            Assert.That(icones.Select(i => i.donnee.dessin), Has.All.Not.Empty);
            foreach (var icone in icones)
            {
                Assert.That(icone.image.texture, Is.Not.Null, "l'icône « " + icone.donnee.dessin + " » n'est pas dessinée");
                Assert.That(icone.image.rectTransform.sizeDelta.y, Is.EqualTo(reglages.tailleDUneIcone).Within(JEU_DE_LA_TOILE), "l'icône « " + icone.donnee.dessin + " » n'a pas la taille des réglages");
            }
            Assert.That(icones.Where(i => i.signe != null).Select(i => i.signe.fontSize), Has.All.EqualTo(temps.tailleDuSigneDeLaPage), "un signe de la page n'a pas la taille réglée pour elle");

            // À droite : les cinq phrases, chacune sur ses rangées.
            Assert.That(ecran.PhrasesDeLaPage.Select(f => (f.texte, f.rangees)), Is.EqualTo(phrasesAttendues), "la page ne dit pas les cinq phrases, dans l'ordre, avec leurs rangées");
            var textes = ecran.TextesDeLaPage;
            Assert.That(textes.Select(t => t.text), Is.EqualTo(phrasesAttendues.Select(p => p.texte)), "la colonne de droite ne dit pas les cinq phrases, et elles seules");
            for (int i = 0; i < textes.Count; i++)
                Assert.That(textes[i].rectTransform.sizeDelta.y, Is.EqualTo(phrasesAttendues[i].rangees * temps.hauteurDUneRangeeDeLaPage).Within(JEU_DE_LA_TOILE),
                    "la phrase " + i + " n'a pas les rangées qu'elle se réserve");

            // Deux colonnes : les icônes à gauche, les règles à droite, chacune de haut en bas.
            var droite = textes.Select(t => t.rectTransform.anchoredPosition).ToList();
            Assert.That(droite.Select(p => p.x).Distinct().Count(), Is.EqualTo(1), "les règles ne sont pas en colonne");
            for (int i = 1; i < droite.Count; i++) Assert.That(droite[i].y, Is.LessThan(droite[i - 1].y), "les règles ne descendent pas");
            var boites = BoitesDesIcones();
            Assert.That(boites.Max(b => b.boite.xMax), Is.LessThanOrEqualTo(droite[0].x + JEU_DE_LA_TOILE), "les icônes mordent sur la colonne des règles");
            Assert.That(boites.Min(b => b.boite.xMin), Is.GreaterThanOrEqualTo(temps.margeDeLaPage - JEU_DE_LA_TOILE), "les icônes sortent de la page à gauche");
            var hauts = boites.Select(b => b.boite.y).Distinct().OrderBy(y => y).ToList();
            Assert.That(hauts, Has.Count.EqualTo(PanneauDesCommandes.LignesDuPanneau(attendues).Count), "les icônes ne sont pas posées une ligne par ligne du panneau");
            Assert.That(boites.Min(b => b.boite.y), Is.EqualTo(temps.margeDeLaPage + temps.hauteurDuTitreDeLaPage + temps.ecartEntreLesTextesDeLaPage).Within(JEU_DE_LA_TOILE), "les icônes ne commencent pas sous le titre");

            Assert.That(ecran.TitreDeLaPage.text, Is.EqualTo("Commandes et règles"));
            var e = ecran.Entrees;
            foreach (var nom in EntreesDuTemps.Noms(e.Valider, e.Clic, e.Ouvrir, e.Reprendre))
                Assert.That(ecran.RetourDeLaPage.text, Does.Contain(nom), "la ligne du retour ne nomme pas « " + nom + " »");
        }

        // Les textes d'une page qui seraient encore des lignes de commande : « verbe : manette | clavier », un nom de manette
        // après deux points, ce que le temps donne.
        static readonly Regex UNE_LIGNE_EN_TEXTE = new Regex(@" \| |: (A|B|X|Y|LB|RB|LT|RT|stick|Start|Select)\b|plus fort|le coup est (renvoyé|traversé)");

        static List<string> LignesEnTexte(IEnumerable<string> textes) => textes.Where(t => UNE_LIGNE_EN_TEXTE.IsMatch(t)).ToList();

        // Rouge d'abord : le contrôle voit une ancienne ligne et ne voit ni une phrase de règles ni un signe.
        [Test]
        public void LeControleDesLignesEnTexteSaitEchouer()
        {
            Assert.That(LignesEnTexte(new[] { "parer : LB (bouton de tranche gauche) | clic droit — sur le temps : le coup est renvoyé" }), Has.Count.EqualTo(1), "une ancienne ligne passe");
            Assert.That(LignesEnTexte(new[] { "frapper : X | clic gauche" }), Has.Count.EqualTo(1));
            Assert.That(LignesEnTexte(new[] { LegendesDesCommandes.PHRASE_DE_LA_ZONE, LegendesDesCommandes.PHRASE_HORS_DU_TEMPS, LegendesDesCommandes.PHRASE_DE_LA_VIE, "LB", "ZQSD", "Espace" }), Is.Empty,
                "une phrase de règles ou un signe est vu comme une ligne en texte");
        }

        // La page ne porte plus aucune ligne en texte : tout ce qu'elle écrit, hors son titre, son retour et ses cinq phrases,
        // est le signe d'un bouton, d'un seul mot, et aucun texte ne dit « verbe : manette | clavier » ni « sur le temps »
        // à gauche.
        [TestCase(FamilleDAppareil.Lettres)]
        [TestCase(FamilleDAppareil.PlayStation)]
        [TestCase(FamilleDAppareil.Clavier)]
        public void LaPageNePorteAucuneLigneEnTexte(FamilleDAppareil famille)
        {
            couchesDuCombo = CouchesEnSceneTests.CouchesLivrees();
            horloge.couches = couchesDuCombo;
            ecran.NomDeLaTouche = touche => touche.ToUpperInvariant();
            ecran.FamilleImposee = famille;
            OuvrirLaPage();

            var tous = ecran.Page.GetComponentsInChildren<Text>(true).ToList();
            var signes = ecran.IconesDeLaPage.Where(i => i.signe != null).Select(i => i.signe).ToList();
            Assert.That(signes, Is.Not.Empty, "la page n'a aucun signe : la preuve ne prouve rien");
            var phrases = ecran.TextesDeLaPage.ToList();
            var autres = tous.Except(signes).Except(phrases).Except(new[] { ecran.TitreDeLaPage, ecran.RetourDeLaPage }).ToList();
            Assert.That(autres, Is.Empty, "la page écrit autre chose que des signes, ses phrases, son titre et son retour : " + string.Join(" / ", autres.Select(t => t.text)));
            Assert.That(signes.Select(t => t.text), Has.All.Not.Contain(" "), "un signe de la page est une phrase");
            Assert.That(signes.Select(t => t.text), Has.All.Not.Empty);
            Assert.That(LignesEnTexte(signes.Concat(phrases).Select(t => t.text)), Is.Empty, "la page porte encore une ligne de commande en texte");
            var conteneur = (RectTransform)ecran.IconesDeLaPage[0].image.rectTransform.parent;
            var textesDeGauche = conteneur.GetComponentsInChildren<Text>(true).Select(t => t.text).ToList();
            Assert.That(textesDeGauche, Is.EquivalentTo(signes.Select(t => t.text)), "la colonne de gauche porte un autre texte que des signes");
            Assert.That(textesDeGauche, Has.None.Contain("sur le temps"), "la colonne de gauche dit encore ce que le temps donne");
        }

        // La phrase de la vie, celle du combo et celle de l'ultime se lisent sur la page, avec leurs chiffres tirés des réglages.
        [Test]
        public void LaPageDitLaVieLeComboEtLUltimeAvecLeursChiffres()
        {
            couchesDuCombo = CouchesEnSceneTests.CouchesLivrees();
            horloge.couches = couchesDuCombo;
            OuvrirLaPage();
            var textes = ecran.TextesDeLaPage.Select(t => t.text).ToList();
            Assert.That(textes, Has.Member(LegendesDesCommandes.PHRASE_DE_LA_VIE), "la page ne dit pas la vie");
            Assert.That(LegendesDesCommandes.PHRASE_DE_LA_VIE, Does.StartWith("Vie").And.Contain("coup reçu").And.Contain("carré").And.Contain("tombe").And.Contain("relance").And.Not.Contain("un carré"));
            Assert.That(textes, Has.Member(LegendesDesCommandes.PhraseDeLUltime(reglages)), "la page ne dit pas l'ultime");
            Assert.That(LegendesDesCommandes.PhraseDeLUltime(reglages), Does.Contain("Pleine (" + reglages.chargeMaximaleDeLUltime + ")"));
            string combo = textes.FirstOrDefault(t => t.StartsWith("Combo"));
            Assert.That(combo, Is.Not.Null, "la page n'a pas de phrase du combo");
            Assert.That(combo, Does.Contain("−" + couchesDuCombo.chuteSurUnCoup + " par coup reçu."));
            Assert.That(combo, Does.Contain("les " + couchesDuCombo.tempsAvantLErosion + " éteints, −" + couchesDuCombo.erosionParTemps + " par temps."));
            Assert.That(combo, Does.Not.Contain("couche"), "la phrase du combo de la page nomme une couche : le combo n'en ouvre aucune");
        }

        // Sans les couches du morceau, le combo n'a pas de règles à dire : la page n'a que quatre phrases, et pas celle du combo.
        [Test]
        public void SansCouchesLaPageNePorteQueQuatrePhrases()
        {
            Assert.That(horloge.couches, Is.Null, "le morceau d'essai a des couches : le test ne prouve rien");
            OuvrirLaPage();
            Assert.That(ecran.PhrasesDeLaPage, Has.Count.EqualTo(4), "sans couches, la page ne porte pas quatre phrases");
            Assert.That(ecran.TextesDeLaPage.Select(t => t.text), Has.None.StartsWith("Combo"));
            Assert.That(ecran.TextesDeLaPage, Has.Count.EqualTo(4));
        }

        // Ce que le héros porte ne change rien à la phrase du combo de la page : sans objet, avec un rare porté puis
        // l'équipement vidé, la page dit la même phrase, celle des réglages des couches, et elle ne nomme aucune couche. La
        // hauteur de la page et la place de ses textes et de ses icônes ne bougent pas.
        [Test]
        public void LaPhraseDuComboDeLaPageNeChangePasQuandOnEquipeUnRareNiQuandOnVideLEquipement()
        {
            couchesDuCombo = CouchesEnSceneTests.CouchesLivrees();
            horloge.couches = couchesDuCombo;
            var equipement = RelierLEquipement();
            string attendue = LegendesDesCommandes.PhraseDuCombo(couchesDuCombo);
            Assert.That(attendue, Does.Not.Contain("couche"), "la phrase du combo nomme une couche");

            string Phrase() => ecran.TextesDeLaPage.Select(t => t.text).Single(t => t.StartsWith("Combo :"));

            OuvrirLaPage();
            float hauteur = ecran.Page.rectTransform.sizeDelta.y;
            var tailles = ecran.TextesDeLaPage.Select(t => t.rectTransform.sizeDelta).ToList();
            var positions = ecran.TextesDeLaPage.Select(t => t.rectTransform.anchoredPosition).ToList();
            var placesDesIcones = ecran.IconesDeLaPage.Select(i => i.image.rectTransform.anchoredPosition).ToList();
            Assert.That(placesDesIcones, Is.Not.Empty, "la page n'a aucune icône : la preuve ne prouve rien");
            Assert.That(Phrase(), Is.EqualTo(attendue), "sans objet, la page ne dit pas la phrase des réglages");

            ecran.FermerLaPage();
            var rare = equipement.Butin.Objets.First(o => o.Rarete == Rarete.Rare);
            equipement.Echanger(rare.Emplacement, rare);
            Assert.That(equipement.Porte(rare.Emplacement), Is.Not.Null, "le rare n'est pas porté : le test ne prouve rien");
            OuvrirLaPage();
            Assert.That(Phrase(), Is.EqualTo(attendue), "un rare porté change la phrase du combo de la page");
            Assert.That(Phrase(), Does.Not.Contain("couche"), "un rare porté, la page nomme une couche");
            Assert.That(ecran.PhrasesDeLaPage.Select(f => f.texte), Has.Member(attendue), "la liste des phrases de la page ne suit pas son texte");
            Assert.That(ecran.Page.rectTransform.sizeDelta.y, Is.EqualTo(hauteur).Within(JEU_DE_LA_TOILE), "un rare porté a changé la hauteur de la page");
            Assert.That(ecran.TextesDeLaPage.Select(t => t.rectTransform.sizeDelta), Is.EqualTo(tailles), "un rare porté a changé la hauteur d'un texte");
            Assert.That(ecran.TextesDeLaPage.Select(t => t.rectTransform.anchoredPosition), Is.EqualTo(positions), "un rare porté a déplacé un texte");
            Assert.That(ecran.IconesDeLaPage.Select(i => i.image.rectTransform.anchoredPosition), Is.EqualTo(placesDesIcones), "un rare porté a déplacé une icône");

            ecran.FermerLaPage();
            equipement.Vider();
            Assert.That(equipement.Porte(rare.Emplacement), Is.Null, "l'équipement n'est pas vidé : le test ne prouve rien");
            OuvrirLaPage();
            Assert.That(Phrase(), Is.EqualTo(attendue), "l'équipement vidé change la phrase du combo de la page");
        }

        // Les phrases de la page dont la boîte garde une rangée entière vide : un blanc où l'on croit qu'une ligne manque.
        List<string> PhrasesAvecUneRangeeVide()
        {
            var r = temps;
            return ecran.TextesDeLaPage
                .Where(t => t.preferredHeight <= t.rectTransform.sizeDelta.y - r.hauteurDUneRangeeDeLaPage)
                .Select(t => t.text).ToList();
        }

        // Une phrase qui se réserve une rangée de trop laisse un blanc sur la page : le contrôle le voit. La phrase de la
        // vie, à ses rangées livrées, n'en laisse aucun ; une rangée de plus, si.
        [Test]
        public void UnePhraseQuiSeReserveUneRangeeDeTropSurLaPageEstVue()
        {
            couchesDuCombo = CouchesEnSceneTests.CouchesLivrees();
            horloge.couches = couchesDuCombo;
            OuvrirLaPage();
            Assert.That(ecran.PhrasesDeLaPage, Has.Count.EqualTo(5));
            Assert.That(PhrasesAvecUneRangeeVide(), Has.None.EqualTo(LegendesDesCommandes.PHRASE_DE_LA_VIE), "la phrase de la vie laisse un blanc à ses rangées livrées : la preuve ne prouve rien");
            ecran.FermerLaPage();

            reglages.rangeesDeLaPhraseDeLaVie += 1;
            OuvrirLaPage();
            Assert.That(PhrasesAvecUneRangeeVide(), Has.Member(LegendesDesCommandes.PHRASE_DE_LA_VIE), "une rangée de trop n'est pas vue : la preuve du blanc ne sait pas échouer");
        }

        // Le signe de l'icône du bouton de `action` sur la page.
        string SigneDe(string action) => ecran.IconesDeLaPage.First(i => i.donnee.EstUnBouton && i.donnee.action == action).signe.text;

        // Une liaison du héros changée change l'icône de la page comme celle du panneau ; une liaison de la pause changée
        // change la ligne du retour. La page se refait à chaque ouverture.
        [Test]
        public void UneLiaisonChangeeChangeLaPageEtLesLegendes()
        {
            ecran.FamilleImposee = FamilleDAppareil.Lettres;
            OuvrirLaPage();
            Assert.That(SigneDe("Parade"), Is.EqualTo("LB"));
            ecran.FermerLaPage();

            controle.Entrees.Couper();
            controle.Entrees.Parade.ChangeBinding(controle.Entrees.Parade.bindings.ToList().FindIndex(l => l.path == "<Gamepad>/leftShoulder")).WithPath("<Gamepad>/rightShoulder");
            var valider = ecran.Entrees.Valider;
            valider.ApplyBindingOverride(valider.bindings.ToList().FindIndex(l => l.path == "<Keyboard>/space"), "<Keyboard>/tab");
            ecran.Valider();
            Assert.That(ecran.PageOuverte, Is.True);

            Assert.That(SigneDe("Parade"), Is.EqualTo("RB"), "la page ne suit pas la liaison changée");
            Assert.That(ecran.IconesDeLaPage.Where(i => i.signe != null).Select(i => i.signe.text), Has.None.EqualTo("LB"), "l'ancienne liaison se lit encore sur la page");
            var legende = LegendesDesCommandes.Bouton(controle.Entrees.Parade, FamilleDAppareil.Lettres);
            Assert.That(ecran.IconesDeLaPage.Single(i => i.donnee.EstUnBouton && i.donnee.action == "Parade").donnee, Is.EqualTo(legende), "la page et les légendes ne disent pas la même icône");
            Assert.That(ecran.RetourDeLaPage.text, Does.Not.Contain("Espace").And.Contain(EntreesDuTemps.NomDuControle("<Keyboard>/tab")),
                "la ligne du retour ne suit pas la liaison changée");
        }

        // Les boutons de la page sont ceux de la famille de l'appareil : des lettres sur une manette, des formes sur une
        // PlayStation, des touches et la souris au clavier.
        [Test]
        public void LaPageSuitLaFamilleDeLAppareil()
        {
            ecran.NomDeLaTouche = touche => touche.ToUpperInvariant();
            ecran.FamilleImposee = FamilleDAppareil.PlayStation;
            OuvrirLaPage();
            var attaque = ecran.IconesDeLaPage.First(i => i.donnee.EstUnBouton && i.donnee.action == "Attaque");
            Assert.That(attaque.signe, Is.Null, "une manette PlayStation porte une lettre sur la page");
            Assert.That(attaque.forme, Is.Not.Null, "une manette PlayStation n'a pas sa forme sur la page");
            Assert.That(ecran.IconesDeLaPage.Single(i => i.donnee.EstUnBouton && i.donnee.action == "Parade").signe.text, Is.EqualTo("L1"));
            ecran.FermerLaPage();

            ecran.FamilleImposee = FamilleDAppareil.Clavier;
            ecran.Valider();
            Assert.That(ecran.PageOuverte, Is.True);
            Assert.That(SigneDe("Dash"), Is.EqualTo("Espace"), "au clavier, la page ne dit pas la touche du dash");
            Assert.That(SigneDe("Marche"), Is.EqualTo("WASD"));
            Assert.That(ecran.IconesDeLaPage.First(i => i.donnee.EstUnBouton && i.donnee.action == "Attaque").donnee.dessin, Is.EqualTo("souris"), "au clavier, frapper n'est pas le clic");
        }

        // La page garde ses dessins pour la vie de l'écran : rouverte, elle ne les relit pas ; l'écran détruit, il les libère.
        [Test]
        public void LaPageRefaitSesIconesAChaqueOuvertureEtGardeSesDessins()
        {
            ecran.FamilleImposee = FamilleDAppareil.Lettres;
            OuvrirLaPage();
            var premieres = ecran.IconesDeLaPage.ToList();
            var texture = premieres[0].image.texture;
            Assert.That(premieres, Is.Not.Empty);
            ecran.FermerLaPage();
            ecran.Valider();
            Assert.That(ecran.IconesDeLaPage, Has.Count.EqualTo(premieres.Count));
            Assert.That(ecran.IconesDeLaPage.Select(i => i.image).Intersect(premieres.Select(i => i.image)), Is.Empty, "la page rouverte garde les icônes de la précédente");
            Assert.That(ecran.IconesDeLaPage[0].image.texture, Is.SameAs(texture), "la page rouverte retrace ses dessins");
            Assert.That(ecran.Page.GetComponentsInChildren<RawImage>(true).Count(i => i.name.StartsWith("Icône")), Is.EqualTo(ecran.IconesDeLaPage.Count), "des icônes d'une ouverture restent sous la page");
        }

        // La hauteur de la page suit la plus haute des deux colonnes : les phrases tant que les icônes (sans le rembourrage du
        // panneau) sont plus basses, les icônes dès qu'elles dépassent.
        [Test]
        public void LaHauteurDeLaPageSuitLaPlusHauteDesDeuxColonnes()
        {
            couchesDuCombo = CouchesEnSceneTests.CouchesLivrees();
            horloge.couches = couchesDuCombo;
            OuvrirLaPage();
            float icones = PanneauDesCommandes.HauteurDesIcones(reglages, ecran.RangeesDeLaPage);
            float phrases = ecran.PhrasesDeLaPage.Sum(p => p.rangees) * temps.hauteurDUneRangeeDeLaPage + (ecran.PhrasesDeLaPage.Count - 1) * temps.ecartEntreLesTextesDeLaPage;
            Assert.That(icones, Is.GreaterThan(0));
            Assert.That(icones, Is.EqualTo(PanneauDesCommandes.Rectangle(reglages, ecran.RangeesDeLaPage).height - reglages.rembourrageDuPanneau - reglages.rembourrageDuPanneau).Within(JEU_DE_LA_TOILE),
                "la hauteur des icônes n'est pas celle du panneau sans son rembourrage");
            Assert.That(icones, Is.LessThan(phrases), "les icônes sont plus hautes que les phrases : le test de la hauteur des phrases ne prouve rien");
            float fixe = temps.margeDeLaPage + temps.hauteurDuTitreDeLaPage + temps.ecartEntreLesTextesDeLaPage + temps.ecartEntreLesTextesDeLaPage
                + temps.rangeesDuRetourDeLaPage * temps.hauteurDUneRangeeDeLaPage + temps.margeDeLaPage;
            Assert.That(ecran.Page.rectTransform.sizeDelta.y, Is.EqualTo(fixe + phrases).Within(JEU_DE_LA_TOILE), "la page n'a pas la hauteur de la colonne des phrases");

            ecran.FermerLaPage();
            reglages.tailleDUneIcone = 70;
            ecran.Valider();
            float hautes = PanneauDesCommandes.HauteurDesIcones(reglages, ecran.RangeesDeLaPage);
            Assert.That(hautes, Is.GreaterThan(phrases), "les icônes agrandies ne dépassent pas les phrases : le test ne prouve rien");
            Assert.That(ecran.Page.rectTransform.sizeDelta.y, Is.EqualTo(fixe + hautes).Within(JEU_DE_LA_TOILE), "la page ne suit pas la hauteur des icônes");
            Assert.That(ecran.Page.rectTransform.sizeDelta.y, Is.EqualTo(EcranDuTemps.HauteurDeLaPage(temps, hautes, ecran.PhrasesDeLaPage)).Within(JEU_DE_LA_TOILE));
        }

        // Les textes de la page tiennent dans leurs rangées, et la page dans la toile, aux quatre tailles d'écran.
        [TestCase(1280, 720)]
        [TestCase(1600, 900)]
        [TestCase(1920, 1080)]
        [TestCase(1280, 800)]
        public void LesTextesDeLaPageTiennentALEcran(int largeur, int hauteur)
        {
            var couches = CouchesEnSceneTests.CouchesLivrees();
            try
            {
                horloge.couches = couches;
                OuvrirLaPage();
                var fautes = ecran.FautesDeLaPage(largeur, hauteur);
                Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));
                Assert.That(ecran.IconesDeLaPage, Is.Not.Empty, "la page n'a aucune icône : la preuve ne prouve rien");
                Assert.That(ecran.Page.rectTransform.sizeDelta.y,
                    Is.EqualTo(EcranDuTemps.HauteurDeLaPage(temps, PanneauDesCommandes.HauteurDesIcones(reglages, ecran.RangeesDeLaPage), ecran.PhrasesDeLaPage)).Within(JEU_DE_LA_TOILE));

                // La phrase de la vie tient dans les rangées qu'elle se réserve, et les réserve toutes.
                var vie = ecran.TextesDeLaPage.FirstOrDefault(t => t.text == LegendesDesCommandes.PHRASE_DE_LA_VIE);
                Assert.That(vie, Is.Not.Null, "la page n'a pas de texte pour la phrase de la vie");
                float reservee = reglages.rangeesDeLaPhraseDeLaVie * temps.hauteurDUneRangeeDeLaPage;
                Assert.That(vie.rectTransform.sizeDelta.y, Is.EqualTo(reservee).Within(JEU_DE_LA_TOILE), "la phrase de la vie n'a pas les rangées réglées");
                Assert.That(vie.preferredHeight, Is.LessThanOrEqualTo(reservee + JEU_DE_LA_TOILE),
                    "à " + largeur + " × " + hauteur + ", la phrase de la vie déborde ses " + reglages.rangeesDeLaPhraseDeLaVie + " rangées");
            }
            finally
            {
                horloge.couches = null;
                Object.DestroyImmediate(couches);
            }
        }

        // Avec l'équipement relié, la page tient aussi à l'écran aux quatre tailles : les emplacements ne la touchent pas.
        [TestCase(1280, 720)]
        [TestCase(1600, 900)]
        [TestCase(1920, 1080)]
        [TestCase(1280, 800)]
        public void AvecLEquipementLesTextesDeLaPageTiennentALEcran(int largeur, int hauteur)
        {
            var couches = CouchesEnSceneTests.CouchesLivrees();
            try
            {
                horloge.couches = couches;
                RelierLEquipement();
                OuvrirLaPage();
                var fautes = ecran.FautesDeLaPage(largeur, hauteur);
                Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));
            }
            finally
            {
                horloge.couches = null;
                Object.DestroyImmediate(couches);
            }
        }

        // Une colonne de gauche trop étroite pour ses icônes, une page trop basse pour elles, ou sans icône : le contrôle les voit.
        [Test]
        public void UneIconeQuiSortDeSaColonneOuDeLaPageEstVue()
        {
            ecran.FamilleImposee = FamilleDAppareil.Lettres;
            OuvrirLaPage();
            Assert.That(ecran.FautesDeLaPage(1920, 1080), Is.Empty, "la page livrée est fautive : la preuve ne prouve rien");

            // Une page trop basse : le bas des icônes sort d'elle.
            ecran.Page.rectTransform.sizeDelta = new Vector2(ecran.Page.rectTransform.sizeDelta.x, temps.hauteurDuTitreDeLaPage);
            var basse = ecran.FautesDeLaPage(1920, 1080);
            Assert.That(basse.Any(f => f.Contains("icône") && f.Contains("sort de la page")), Is.True, "une page trop basse pour ses icônes n'est pas vue : " + string.Join("\n", basse));
            ecran.FermerLaPage();

            // Une colonne trop étroite : les icônes les plus longues sortent d'elle.
            temps.largeurDeLaPage = 400;
            OuvrirLaPage();
            var etroite = ecran.FautesDeLaPage(1920, 1080);
            Assert.That(etroite.Any(f => f.Contains("icône") && f.Contains("sort de la colonne de gauche")), Is.True, "une colonne trop étroite pour ses icônes n'est pas vue : " + string.Join("\n", etroite));

            // Une page haute comme la toile, une page sans icône.
            var colonne = new Rect(40, 100, 700, 300);
            Assert.That(EcranDuTemps.FautesDesIcones(colonne, new Vector2(1640, 900), new (string, Rect)[0]), Is.Not.Empty, "une page sans icône passe");
            Assert.That(EcranDuTemps.FautesDesIcones(colonne, new Vector2(1640, 900), new[] { ("une icône", new Rect(40, 100, 36, 36)) }), Is.Empty, "une icône dans sa colonne est vue fautive");
            Assert.That(EcranDuTemps.FautesDesIcones(colonne, new Vector2(1640, 900), new[] { ("une icône", new Rect(720, 100, 36, 36)) }), Has.Count.EqualTo(1), "une icône qui dépasse la colonne n'est pas vue");
            Assert.That(EcranDuTemps.FautesDesIcones(colonne, new Vector2(1640, 350), new[] { ("une icône", new Rect(40, 360, 36, 36)) }).Count, Is.GreaterThanOrEqualTo(1), "une icône hors de la page n'est pas vue");
        }

        // Une page trop étroite fait déborder ses textes, une page trop large dépasse la toile du Steam Deck : le contrôle
        // les voit.
        [Test]
        public void UnePageTropEtroiteOuTropLargeEstVueFautive()
        {
            temps.largeurDeLaPage = 600;
            OuvrirLaPage();
            var etroite = ecran.FautesDeLaPage(1920, 1080);
            Assert.That(etroite.Any(f => f.Contains("déborde")), Is.True, "une page trop étroite n'est pas vue : " + string.Join("\n", etroite));

            var toileDuDeck = new Vector2(1280 * temps.hauteurDeReference / 800, temps.hauteurDeReference);
            var large = EcranDuTemps.Fautes(new Vector2(toileDuDeck.x + 1, 500), toileDuDeck, 1, new[] { ("un texte", 10f, new Rect(0, 0, 100, 20)) });
            Assert.That(large.Any(f => f.Contains("dépasse la toile")), Is.True, "une page plus large que la toile n'est pas vue");
            var sortie = EcranDuTemps.Fautes(new Vector2(500, 500), toileDuDeck, 1, new[] { ("un texte", 10f, new Rect(450, 0, 100, 20)) });
            Assert.That(sortie.Any(f => f.Contains("sort de la page")), Is.True, "un texte qui sort de la page n'est pas vu");
            var vide = EcranDuTemps.Fautes(new Vector2(500, 500), toileDuDeck, 0, new (string, float, Rect)[0]);
            Assert.That(vide, Is.Not.Empty, "une page vide ne prouve rien et passe");
        }

        [Test]
        public void LesPreferencesRegleesParLaPauseSurviventAUneRelecture()
        {
            AllerA(LigneDeLEcran.Tolerance);
            ecran.Droite();
            ecran.Droite();
            ecran.Gauche();
            float attendue = Preferences.DemiFenetreMs;
            Assert.That(attendue, Is.EqualTo(temps.demiFenetreDeDepart + temps.pasDeLaFenetre).Within(TOLERANCE_MS));

            Assert.That(File.Exists(chemin), Is.True, "la tolérance n'est pas enregistrée");
            var relues = PreferencesDuTemps.Lire(temps, chemin);
            Assert.That(relues.DemiFenetreMs, Is.EqualTo(attendue).Within(TOLERANCE_MS));
            Assert.That(relues.DecalageMs, Is.EqualTo(temps.decalageDeDepart));
        }
    }
}
