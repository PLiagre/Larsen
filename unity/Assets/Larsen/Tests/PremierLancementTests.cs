using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le premier lancement : sans fichier de préférences lisible, la pause s'ouvre sur « Retard du son », la même pause et
    // le même texte qu'ouverte à la main, les entrées du héros coupées ; la reprendre, mesure faite ou non, écrit le
    // fichier avec les valeurs en cours, et le lancement suivant reste sur l'arène. Un fichier abîmé compte comme absent et
    // rouvre la pause une fois. Quitter depuis cette pause n'écrit rien ; une pause ouverte à la main et reprise non plus.
    // Un lancement est rejoué en relisant le fichier, comme l'horloge le lit au démarrage du jeu. Le fichier vit dans un
    // dossier temporaire neuf, supprimé après chaque test ; tous les chiffres viennent des réglages livrés.
    public class PremierLancementTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);
        const double TOLERANCE_MS = 1e-3;
        const double ECART_DU_MATERIEL_MS = 40;
        // Le temps du morceau où commence la mesure : assez loin du départ pour que rien ne tombe avant.
        const int PREMIER_TEMPS_VISE = 8;
        const int APPUIS_AVANT_LA_REPRISE = 3;
        const string FICHIER_ABIME = "{ ceci n'est pas du json";

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence { get; }
            public SourceAudioPosee(int frequence) { Frequence = frequence; }
        }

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
        GameObject[] poses;

        double DureeDUnTemps => 60.0 / temps.tempo;
        PreferencesDuTemps Preferences => horloge.Preferences;

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            dossier = Path.Combine(Path.GetTempPath(), "larsen-lancement-" + Guid.NewGuid().ToString("N"));
            chemin = Path.Combine(dossier, "temps.json");

            var objet = new GameObject("Héros d'essai");
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);

            var morceau = new GameObject("Morceau d'essai", typeof(AudioSource));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            var pause = new GameObject("Pause d'essai");
            ecran = pause.AddComponent<EcranDuTemps>();
            ecran.horloge = horloge;
            ecran.heros = controle;
            quittes = 0;
            ecran.Quitter = () => quittes++;
            poses = new[] { objet, morceau, pause };
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
            if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
        }

        // Un lancement du jeu : l'horloge lit le fichier du joueur, puis la pause regarde s'il faut s'ouvrir.
        bool Lancer()
        {
            horloge.UtiliserLesPreferences(PreferencesDuTemps.Lire(temps, chemin));
            return ecran.OuvrirAuLancement();
        }

        void EcrireLeFichier(string contenu)
        {
            Directory.CreateDirectory(dossier);
            File.WriteAllText(chemin, contenu);
        }

        void PoserLHorloge(int tempsVise, double ecartMs) =>
            source.TempsDsp = horloge.Depart + tempsVise * DureeDUnTemps + ecartMs / 1000;

        // Lance la mesure depuis la ligne du retard, choisie, puis fait `appuis` appuis en retard de l'écart du matériel.
        void Mesurer(int appuis)
        {
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.RetardDuSon));
            PoserLHorloge(PREMIER_TEMPS_VISE - 1, 0);
            ecran.Valider();
            Assert.That(ecran.CalibrageEnCours, Is.True, "la mesure ne se lance pas");
            for (int i = 0; i < appuis; i++)
            {
                PoserLHorloge(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
                ecran.Valider();
            }
        }

        void Reprendre(string comment)
        {
            switch (comment)
            {
                case "reprendre": ecran.Traiter(new EntreesDuTemps.Image { reprendre = true }); break;
                case "ouvrir": ecran.Traiter(new EntreesDuTemps.Image { ouvrir = true }); break;
                case "valider":
                    while (ecran.Ligne != LigneDeLEcran.Reprendre) ecran.Monter();
                    ecran.Valider();
                    break;
                default: throw new AssertionException("reprise inconnue : " + comment);
            }
            Assert.That(ecran.Ouvert, Is.False, "« " + comment + " » ne reprend pas");
        }

        [Test]
        public void SansFichierLaPauseSOuvreSurLeRetardDuSonAvecLeTexteDeLaPause()
        {
            Assert.That(File.Exists(chemin), Is.False);
            Assert.That(Lancer(), Is.True, "sans fichier, la pause ne s'ouvre pas au lancement");
            Assert.That(ecran.Ouvert, Is.True);
            Assert.That(ecran.OuverteAuLancement, Is.True);
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.RetardDuSon));
            Assert.That(ecran.PageOuverte, Is.False);
            Assert.That(ecran.Choix, Is.EqualTo(0), "l'ouverture au lancement a compté un choix");
            Assert.That(controle.EntreesCoupees, Is.True, "les entrées du héros ne sont pas coupées");
            Assert.That(controle.CombatSuspendu, Is.True, "le combat n'est pas suspendu");
            Assert.That(ecran.Toile, Is.Not.Null);
            Assert.That(ecran.Toile.gameObject.activeSelf, Is.True, "la toile de la pause est éteinte");
            Assert.That(File.Exists(chemin), Is.False, "ouvrir la pause a écrit le fichier");

            // La même pause ouverte à la main et menée sur la même ligne dit exactement le même texte : rien de plus.
            var autre = new GameObject("Pause ouverte à la main").AddComponent<EcranDuTemps>();
            try
            {
                autre.horloge = horloge;
                autre.heros = controle;
                autre.Ouvrir();
                while (autre.Ligne != LigneDeLEcran.RetardDuSon) autre.Descendre();
                Assert.That(ecran.Texte, Is.EqualTo(autre.Texte));
            }
            finally
            {
                Object.DestroyImmediate(autre.gameObject);
            }
        }

        [TestCase("reprendre")]
        [TestCase("ouvrir")]
        [TestCase("valider")]
        public void ReprendreEcritLeFichierAvecLesValeursEnCours(string comment)
        {
            Assert.That(Lancer(), Is.True);
            float decalage = temps.decalageDeDepart + 3 * temps.pasDuDecalage;
            Preferences.ReglerLeDecalage(decalage);
            Assert.That(File.Exists(chemin), Is.False);

            Reprendre(comment);

            Assert.That(ecran.OuverteAuLancement, Is.False);
            Assert.That(controle.EntreesCoupees, Is.False, "les entrées du héros ne sont pas rendues");
            Assert.That(File.Exists(chemin), Is.True, "reprendre la pause du lancement n'écrit pas le fichier");
            var relues = PreferencesDuTemps.Lire(temps, chemin);
            Assert.That(relues.FichierLu, Is.True);
            Assert.That(relues.DecalageMs, Is.EqualTo(decalage).Within(TOLERANCE_MS));
            Assert.That(relues.DemiFenetreMs, Is.EqualTo(Preferences.DemiFenetreMs));
            Assert.That(relues.BattementAuSol, Is.False, "la reprise du premier lancement n'enregistre pas le battement au sol caché");

            Assert.That(Lancer(), Is.False, "le lancement suivant s'ouvre encore sur la pause");
            Assert.That(ecran.Ouvert, Is.False);
        }

        // Le battement au sol affiché pendant la pause du lancement est gardé par la reprise.
        [Test]
        public void ReprendreGardeLeBattementAuSolAffiche()
        {
            Assert.That(Lancer(), Is.True);
            while (ecran.Ligne != LigneDeLEcran.BattementAuSol) ecran.Descendre();
            ecran.Droite();
            Assert.That(Preferences.BattementAuSol, Is.True, "droite n'affiche pas le battement au sol");

            Reprendre("reprendre");

            Assert.That(PreferencesDuTemps.Lire(temps, chemin).BattementAuSol, Is.True, "la reprise perd le battement au sol affiché");
            Assert.That(Lancer(), Is.False);
        }

        [Test]
        public void AvecUnFichierLeJeuSOuvreSurLArene()
        {
            new PreferencesDuTemps(temps, chemin).Enregistrer();
            Assert.That(Lancer(), Is.False);
            Assert.That(ecran.Ouvert, Is.False);
            Assert.That(ecran.OuverteAuLancement, Is.False);
            Assert.That(controle.EntreesCoupees, Is.False);
        }

        // Un fichier écrit avant que le battement au sol s'enregistre n'a que la fenêtre et le décalage : il compte comme
        // lu, le jeu s'ouvre sur l'arène, et le battement est caché.
        [Test]
        public void UnFichierSansLeBattementOuvreSurLAreneBattementCache()
        {
            EcrireLeFichier("{\"demiFenetre\":" + temps.demiFenetreDeDepart.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ",\"decalage\":" + temps.decalageDeDepart.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
            Assert.That(Lancer(), Is.False, "un fichier d'avant le battement rouvre la pause du premier lancement");
            Assert.That(ecran.Ouvert, Is.False);
            Assert.That(Preferences.FichierLu, Is.True);
            Assert.That(Preferences.BattementAuSol, Is.False, "un fichier sans la clé affiche le battement au sol");
        }

        [Test]
        public void UnFichierAbimeRouvreLaPauseUneFois()
        {
            EcrireLeFichier(FICHIER_ABIME);
            LogAssert.Expect(LogType.Warning, new Regex("PRÉFÉRENCES"));
            Assert.That(Lancer(), Is.True, "un fichier abîmé n'ouvre pas la pause");
            Assert.That(ecran.Ligne, Is.EqualTo(LigneDeLEcran.RetardDuSon));

            Reprendre("reprendre");

            Assert.That(File.ReadAllText(chemin), Is.Not.EqualTo(FICHIER_ABIME), "le fichier abîmé n'est pas réécrit");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).FichierLu, Is.True);
            Assert.That(Lancer(), Is.False, "le fichier réécrit rouvre encore la pause");
        }

        [Test]
        public void UneMesureReussieALaPremiereOuverturePuisRepriseGardeLeDecalageMesure()
        {
            Assert.That(Lancer(), Is.True);
            Mesurer(temps.tapesDuCalibrage);
            Assert.That(ecran.CalibrageReussi, Is.True, "la mesure n'a pas réussi");

            Reprendre("reprendre");

            var relues = PreferencesDuTemps.Lire(temps, chemin);
            Assert.That(relues.DecalageMs, Is.EqualTo(ECART_DU_MATERIEL_MS).Within(TOLERANCE_MS));
            Assert.That(Lancer(), Is.False);
        }

        [Test]
        public void UneMesureInterrompueParLaRepriseEnregistreLesValeursDeDepart()
        {
            Assert.That(Lancer(), Is.True);
            Mesurer(APPUIS_AVANT_LA_REPRISE);
            Assert.That(ecran.TapesFaites, Is.EqualTo(APPUIS_AVANT_LA_REPRISE));

            Reprendre("reprendre");

            Assert.That(File.Exists(chemin), Is.True, "reprendre sans mesure finie n'écrit pas le fichier");
            var relues = PreferencesDuTemps.Lire(temps, chemin);
            Assert.That(relues.DecalageMs, Is.EqualTo(temps.decalageDeDepart), "une mesure interrompue a changé le décalage");
            Assert.That(relues.DemiFenetreMs, Is.EqualTo(temps.demiFenetreDeDepart));
            Assert.That(relues.BattementAuSol, Is.False);
            Assert.That(Lancer(), Is.False);
        }

        [Test]
        public void QuitterDepuisLaPauseDuLancementNEcritRien()
        {
            Assert.That(Lancer(), Is.True);
            while (ecran.Ligne != LigneDeLEcran.Quitter) ecran.Descendre();
            ecran.Valider();
            ecran.Valider();
            Assert.That(quittes, Is.EqualTo(1), "la seconde validation ne quitte pas");
            // Le jeu qui se ferme éteint la pause, qui se ferme alors sans être reprise.
            ecran.Fermer();
            Assert.That(File.Exists(chemin), Is.False, "quitter a écrit le fichier");
        }

        [Test]
        public void UnePauseOuverteALaMainEtRepriseNEcritRien()
        {
            ecran.Ouvrir();
            Assert.That(ecran.OuverteAuLancement, Is.False);
            Reprendre("reprendre");
            Assert.That(File.Exists(chemin), Is.False, "une pause ouverte à la main a écrit le fichier en reprenant");
            Assert.That(Lancer(), Is.True, "sans fichier, le lancement suivant ne s'ouvre pas sur la pause");
        }
    }
}
