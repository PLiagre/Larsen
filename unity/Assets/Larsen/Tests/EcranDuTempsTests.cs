using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Larsen.Coeur;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La pause : quatre lignes qu'on parcourt en boucle, la tolérance qui ne sort pas de ses bornes et avance d'un cran
    // par pression, par la molette ou par ◄ ►, le calibrage qui règle le décalage sur les tapes lues à l'horloge audio,
    // un calibrage interrompu qui ne change rien, quitter qui demande une seconde validation, un clic qui choisit et
    // valide la ligne sous le pointeur, la pause ouverte qui coupe les entrées du héros sans arrêter le morceau, et la
    // toile : un voile, un panneau opaque qui couvre tout le texte, une phrase par ligne de réglage et la ligne des
    // touches tirée des liaisons. L'horloge audio est posée là où le test la veut et n'avance que quand il la déplace.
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

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        EcranDuTemps ecran;
        SourceAudioPosee source;
        string dossier;
        string chemin;
        int quittes;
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
            for (int i = 0; i < 4 && ecran.Ligne != ligne; i++) ecran.Descendre();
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
        public void MonterEtDescendreFontLeTourDesQuatreLignes()
        {
            ecran.Ouvrir();
            var attendues = new[] { LigneDeLEcran.Tolerance, LigneDeLEcran.RetardDuSon, LigneDeLEcran.Quitter, LigneDeLEcran.Reprendre };
            foreach (var attendue in attendues)
            {
                ecran.Descendre();
                Assert.That(ecran.Ligne, Is.EqualTo(attendue));
            }
            ecran.Monter();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.Quitter), "monter depuis « Reprendre » ne fait pas le tour");
            ecran.Monter();
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.RetardDuSon));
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
        [TestCase(LigneDeLEcran.RetardDuSon)]
        [TestCase(LigneDeLEcran.Quitter)]
        public void HorsDeSaLigneGaucheEtDroiteNeChangentPasLaTolerance(LigneDeLEcran ligne)
        {
            AllerA(ligne);
            float depart = Preferences.DemiFenetreMs;
            ecran.Gauche();
            ecran.Droite();
            ecran.Droite();
            Assert.That(Preferences.DemiFenetreMs, Is.EqualTo(depart));
            Assert.That(ecran.Ligne, Is.EqualTo(ligne));
            Assert.That(File.Exists(chemin), Is.False, "rien n'a changé : rien ne s'enregistre");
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
                ecran.RectDeLaLigne(LigneDeLEcran.RetardDuSon), ecran.RectDeLaLigne(LigneDeLEcran.Quitter),
                ecran.FlecheGauche, ecran.FlecheDroite,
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
        public void LaMoletteInterromptLeCalibrageSansRienChanger()
        {
            float decalage = Preferences.DecalageMs;
            LancerLeCalibrage();
            for (int i = 0; i < TAPES_DEJA_FAITES; i++) Taper(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
            ecran.Traiter(new EntreesDuTemps.Image { molette = 1 });
            Assert.That(ecran.CalibrageEnCours, Is.False);
            Assert.That(ecran.TapesFaites, Is.EqualTo(0));
            Assert.That(Preferences.DecalageMs, Is.EqualTo(decalage), "le décalage a changé");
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
            string tolerance = string.Format("±{0:0} ms", Preferences.DemiFenetreMs);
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
            Assert.That(ecran.Texte, Does.Contain(string.Format("±{0:0} ms", Preferences.DemiFenetreMs)));
            Assert.That(Preferences.DemiFenetreMs, Is.Not.EqualTo(temps.demiFenetreDeDepart));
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
            Assert.That(retard.text, Does.Contain("valider").And.Contain("taper " + temps.tapesDuCalibrage + " fois"),
                "la phrase ne dit pas comment mesurer : valider, puis taper sur le temps");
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
            foreach (var texte in ecran.Toile.GetComponentsInChildren<Text>(true))
                Assert.That(texte.transform.IsChildOf(panneau.transform), Is.True, texte.name + " n'est pas posé sur le panneau");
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
            foreach (var couleur in new[] { temps.couleurDuTexte, temps.couleurDuChoix, temps.couleurDesPhrases })
            {
                Assert.That(couleur.a, Is.EqualTo(1f), "un texte de la pause est transparent");
                Assert.That(couleur.r, Is.LessThan(Mathf.Max(couleur.g, couleur.b)), "le rouge domine : c'est la couleur du danger");
            }
        }

        // La toile suit la hauteur de l'écran : à 1280 × 720 comme à 1920 × 1080, elle mesure la largeur de l'écran
        // fois la hauteur de référence sur sa hauteur, sur la hauteur de référence. Le panneau y tient en entier, et
        // chaque texte tient dans le panneau, à sa hauteur, le titre et les noms sur une seule ligne, sans toucher les
        // flèches.
        [TestCase(1280, 720)]
        [TestCase(1920, 1080)]
        public void LePanneauCouvreToutLeTexteEtTientALEcran(int largeur, int hauteur)
        {
            // La confirmation est le plus long des noms de « Quitter le jeu ».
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
