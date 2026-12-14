using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La pause se joue en entier au clavier, à la souris et à la manette, chaque pression traversant les vraies liaisons
    // d'`EntreesDuTemps` : le paquet Input System simule la touche, le bouton, le clic, la molette ou la poussée du stick,
    // puis la pause lit ses entrées et le héros les siennes, image après image, comme dans le jeu. Aucune méthode de la
    // pause n'est appelée à la main : une liaison retirée ou mal écrite fait échouer le cas de son matériel, et le
    // message nomme le matériel et la touche.
    //   - Le parcours, par matériel : ouvrir la pause, aller à la tolérance et la changer d'un cran ou plus, aller au
    //     retard du son, lancer le calibrage, taper autant de fois que les réglages le demandent à 40 ms après un temps
    //     du morceau, reprendre. À la fin, la pause est fermée, les entrées du héros sont rendues, et le fichier relu
    //     porte la tolérance changée du bon nombre de crans et un décalage de +40 ms.
    //   - Quitter, par matériel : rejoindre « Quitter le jeu », une première validation qui demande de valider encore
    //     sans quitter ; changer de ligne l'annule, reprendre aussi ; puis deux validations de suite quittent une fois et
    //     une seule.
    //   - Le retard à la main, par matériel : rejoindre « Retard du son », lancer une mesure, puis chaque pression de
    //     gauche ou de droite (Q et D, la croix, le stick, un clic sur ◄ ou ►, la molette) déplace le décalage d'un cran de
    //     `pasDuDecalage` et l'enregistre ; la pression faite pendant la mesure l'abandonne et déplace quand même le
    //     décalage. À la fin, le fichier relu porte le décalage de départ plus les crans attendus, et la tolérance de
    //     départ.
    //   - Le battement au sol, par matériel : rejoindre « Battement au sol », caché au départ, puis chaque pression de
    //     gauche ou de droite (Q et D, la croix, le stick, un clic sur ◄ ou ►) le cache ou l'affiche, valider le bascule
    //     (Entrée et Espace, le bouton du bas, un clic sur la ligne), et chaque changement est enregistré : le fichier
    //     relu porte le même état. La molette ne le change pas : elle change la tolérance et choisit sa ligne. À la fin,
    //     la pause est fermée, les entrées du héros rendues, et le fichier relu porte le battement attendu, le décalage
    //     de départ et la tolérance de départ (plus le cran de la molette à la souris).
    // La souris ne sait pas ouvrir la pause : elle s'ouvre par Échap, puis tout le reste se fait à la souris. Les lettres
    // du clavier se lisent à leur place (Z est la touche W du paquet). Tous les chiffres viennent des réglages livrés,
    // copiés et détruits après chaque cas ; le fichier de préférences vit dans un dossier temporaire neuf, supprimé aussi.
    public class PauseAuxTroisMaterielsTests : InputTestFixture
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);
        const int FREQUENCE = 48000;
        const double TOLERANCE_MS = 1e-3;
        const double ECART_DU_MATERIEL_MS = 40;
        // Le temps du morceau où commence le calibrage, et celui de la première tape : le morceau a commencé.
        const int TEMPS_DU_LANCEMENT = 7;
        const int PREMIER_TEMPS_VISE = 8;

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        EcranDuTemps pause;
        SourceAudioPosee source;
        Keyboard clavier;
        Mouse souris;
        Gamepad manette;
        string dossier;
        string chemin;
        int quittes;
        string materiel;
        float toleranceDeDepart;
        readonly List<GameObject> poses = new List<GameObject>();

        PreferencesDuTemps Preferences => horloge.Preferences;

        public override void Setup()
        {
            base.Setup();
            clavier = InputSystem.AddDevice<Keyboard>();
            souris = InputSystem.AddDevice<Mouse>();
            manette = InputSystem.AddDevice<Gamepad>();

            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            dossier = Path.Combine(Path.GetTempPath(), "larsen-pause-materiels-" + Guid.NewGuid().ToString("N"));
            chemin = Path.Combine(dossier, "temps.json");

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, chemin));
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            toleranceDeDepart = Preferences.DemiFenetreMs;

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.horloge = horloge;
            controle.Placer(AILLEURS + Vector3.up);

            pause = Poser(new GameObject("Pause d'essai")).AddComponent<EcranDuTemps>();
            pause.horloge = horloge;
            pause.heros = controle;
            quittes = 0;
            pause.Quitter = () => quittes++;

            // En EditMode, OnEnable n'est pas appelé : les entrées s'activent à la main.
            pause.Entrees.Activer();
            controle.Entrees.Activer();
        }

        public override void TearDown()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
            if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
            base.TearDown();
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // Une image du jeu : la pause lit ses entrées, puis le héros les siennes.
        void Image()
        {
            pause.Traiter(pause.Entrees.Lire(temps.seuilDuStick));
            controle.JouerUneImage(1f / 60f);
        }

        void PoserLHorloge(int tempsVise, double ecartMs) =>
            source.TempsDsp = horloge.Depart + tempsVise * (60.0 / temps.tempo) + ecartMs / 1000;

        // Une pression qui n'a pas traversé fait échouer le cas en nommant le matériel et la touche.
        void Constater(string touche, Func<bool> effet, string attendu) =>
            Assert.That(effet(), Is.True, materiel + " : « " + touche + " » " + attendu);

        // Presse un bouton, regarde l'effet à l'image de la pression, puis relâche.
        void Presser(string touche, ButtonControl bouton, Func<bool> effet, string attendu)
        {
            Press(bouton);
            Image();
            Constater(touche, effet, attendu);
            Release(bouton);
            Image();
        }

        // Pousse le stick, regarde l'effet, puis le ramène au centre : la poussée suivante compte de nouveau.
        void Pousser(string touche, Vector2 poussee, Func<bool> effet, string attendu)
        {
            Assert.That(Mathf.Max(Mathf.Abs(poussee.x), Mathf.Abs(poussee.y)), Is.GreaterThan(temps.seuilDuStick),
                "la poussée d'essai ne dépasse pas le seuil du stick : le test ne prouve rien");
            Set(manette.leftStick, poussee);
            Image();
            Constater(touche, effet, attendu);
            Set(manette.leftStick, Vector2.zero);
            Image();
        }

        // Un cran de molette vers le haut, regardé à l'image où il est reçu.
        void Rouler(string touche, Func<bool> effet, string attendu)
        {
            Set(souris.scroll, new Vector2(0, 120));
            Image();
            Constater(touche, effet, attendu);
            Set(souris.scroll, Vector2.zero);
            Image();
        }

        // Un clic au centre de `rect`, regardé à l'image du clic.
        void Cliquer(string touche, RectTransform rect, Func<bool> effet, string attendu)
        {
            Assert.That(rect, Is.Not.Null, materiel + " : le rectangle visé par « " + touche + " » n'existe pas");
            Move(souris.position, RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)));
            Press(souris.leftButton);
            Image();
            Constater(touche, effet, attendu);
            Release(souris.leftButton);
            Image();
        }

        // Ouvre la pause avec `bouton` et vérifie qu'elle s'est ouverte sur « Reprendre », le héros arrêté.
        void Ouvrir(string touche, ButtonControl bouton)
        {
            Assert.That(pause.Ouvert, Is.False, "la pause est ouverte avant la première pression : le test ne prouve rien");
            Presser(touche, bouton, () => pause.Ouvert, "n'ouvre pas la pause");
            Constater(touche, () => pause.Ligne == LigneDeLEcran.Reprendre, "n'ouvre pas la pause sur « Reprendre »");
            Constater(touche, () => controle.EntreesCoupees, "ouvre la pause sans couper les entrées du héros");
        }

        bool SurLaLigne(LigneDeLEcran ligne) => pause.Ligne == ligne;

        // La tolérance de départ, plus `crans` crans.
        bool ToleranceA(int crans) =>
            Math.Abs(Preferences.DemiFenetreMs - (toleranceDeDepart + crans * temps.pasDeLaFenetre)) < TOLERANCE_MS;

        // Lance le calibrage : le morceau a commencé, la première validation ne tape pas.
        bool CalibrageLance() => pause.CalibrageEnCours && pause.TapesFaites == 0;

        // Les tapes demandées, chacune à 40 ms après un temps du morceau ; `taper` fait la pression du matériel. La
        // dernière mesure : le calibrage est fini, le décalage vaut l'écart du matériel.
        void TaperLesTapesDuCalibrage(Action<Func<bool>, string> taper)
        {
            int demandees = temps.tapesDuCalibrage;
            Assert.That(demandees, Is.GreaterThan(1), "le calibrage demande trop peu de tapes : le test ne prouve rien");
            for (int i = 0; i < demandees; i++)
            {
                int faites = i + 1;
                bool derniere = faites == demandees;
                PoserLHorloge(PREMIER_TEMPS_VISE + i, ECART_DU_MATERIEL_MS);
                if (derniere)
                    taper(() => !pause.CalibrageEnCours && Math.Abs(Preferences.DecalageMs - ECART_DU_MATERIEL_MS) < TOLERANCE_MS,
                        "ne fait pas la dernière tape (" + faites + " sur " + demandees + ") : le calibrage ne se termine pas sur +40 ms");
                else
                    taper(() => pause.CalibrageEnCours && pause.TapesFaites == faites,
                        "ne fait pas la tape " + faites + " sur " + demandees);
            }
        }

        // La fin de tout parcours : pause fermée, entrées du héros rendues, préférences enregistrées.
        void VerifierLaFin(int cransAttendus)
        {
            Assert.That(pause.Ouvert, Is.False, materiel + " : la pause est encore ouverte à la fin du parcours");
            Assert.That(controle.EntreesCoupees, Is.False, materiel + " : les entrées du héros restent coupées à la fin du parcours");
            Assert.That(File.Exists(chemin), Is.True, materiel + " : aucun fichier de préférences enregistré");
            var relues = PreferencesDuTemps.Lire(temps, chemin);
            Assert.That(relues.DemiFenetreMs, Is.Not.EqualTo(temps.demiFenetreDeDepart), materiel + " : la tolérance enregistrée est celle de départ");
            Assert.That(relues.DemiFenetreMs, Is.EqualTo(temps.demiFenetreDeDepart + cransAttendus * temps.pasDeLaFenetre).Within(TOLERANCE_MS),
                materiel + " : la tolérance enregistrée ne vaut pas " + cransAttendus + " cran(s) de plus");
            Assert.That(relues.DecalageMs, Is.EqualTo(ECART_DU_MATERIEL_MS).Within(TOLERANCE_MS), materiel + " : le décalage enregistré n'est pas +40 ms");
        }

        // Le départ du parcours : de quoi mettre un cran de plus que le départ sans sortir des bornes, et aucun fichier.
        void VerifierLeDepart()
        {
            Assert.That(toleranceDeDepart, Is.EqualTo(temps.demiFenetreDeDepart).Within(TOLERANCE_MS));
            Assert.That(toleranceDeDepart + 2 * temps.pasDeLaFenetre, Is.LessThanOrEqualTo(temps.demiFenetreMax), "le départ n'a pas de place pour deux crans");
            Assert.That(File.Exists(chemin), Is.False, "un fichier existe avant la première pression");
        }

        [Test]
        public void ParcoursAuClavier()
        {
            materiel = "clavier";
            VerifierLeDepart();
            Ouvrir("Échap", clavier.escapeKey);

            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.Tolerance), "ne descend pas à « Tolérance du geste »");
            Presser("D", clavier.dKey, () => ToleranceA(1), "n'élargit pas la tolérance d'un cran");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.RetardDuSon), "ne descend pas à « Retard du son »");

            PoserLHorloge(TEMPS_DU_LANCEMENT, 0);
            Presser("Entrée", clavier.enterKey, CalibrageLance, "ne lance pas le calibrage");
            TaperLesTapesDuCalibrage((effet, attendu) => Presser("Entrée", clavier.enterKey, effet, attendu));

            Presser("Échap", clavier.escapeKey, () => !pause.Ouvert, "ne reprend pas");
            VerifierLaFin(1);
        }

        // La pause ne s'ouvre qu'au clavier ou à la manette : Échap l'ouvre, puis la souris fait tout le reste.
        [Test]
        public void ParcoursALaSouris()
        {
            materiel = "souris";
            VerifierLeDepart();
            Ouvrir("Échap", clavier.escapeKey);

            Cliquer("clic sur ►", pause.FlecheDroite,
                () => SurLaLigne(LigneDeLEcran.Tolerance) && ToleranceA(1), "ne choisit pas la tolérance ni ne l'élargit d'un cran");
            Rouler("molette vers le haut",
                () => SurLaLigne(LigneDeLEcran.Tolerance) && ToleranceA(2), "n'élargit pas la tolérance d'un cran de plus");

            var retard = pause.RectDeLaLigne(LigneDeLEcran.RetardDuSon);
            PoserLHorloge(TEMPS_DU_LANCEMENT, 0);
            Cliquer("clic sur « Retard du son »", retard,
                () => SurLaLigne(LigneDeLEcran.RetardDuSon) && CalibrageLance(), "ne lance pas le calibrage");
            TaperLesTapesDuCalibrage((effet, attendu) => Cliquer("clic sur « Retard du son »", retard, effet, attendu));

            Cliquer("clic sur « Reprendre »", pause.RectDeLaLigne(LigneDeLEcran.Reprendre), () => !pause.Ouvert, "ne reprend pas");
            VerifierLaFin(2);
        }

        [Test]
        public void ParcoursALaManette()
        {
            materiel = "manette";
            VerifierLeDepart();
            Ouvrir("Start", manette.startButton);

            Presser("croix bas", manette.dpad.down, () => SurLaLigne(LigneDeLEcran.Tolerance), "ne descend pas à « Tolérance du geste »");
            Presser("croix droite", manette.dpad.right, () => ToleranceA(1), "n'élargit pas la tolérance d'un cran");
            Pousser("stick à droite", new Vector2(1, 0), () => ToleranceA(2), "n'élargit pas la tolérance d'un cran de plus");
            Pousser("stick en bas", new Vector2(0, -1), () => SurLaLigne(LigneDeLEcran.RetardDuSon), "ne descend pas à « Retard du son »");

            PoserLHorloge(TEMPS_DU_LANCEMENT, 0);
            Presser("bouton du bas", manette.buttonSouth, CalibrageLance, "ne lance pas le calibrage");
            TaperLesTapesDuCalibrage((effet, attendu) => Presser("bouton du bas", manette.buttonSouth, effet, attendu));

            Presser("bouton de droite", manette.buttonEast, () => !pause.Ouvert, "ne reprend pas");
            VerifierLaFin(2);
        }

        // Le décalage de départ, plus `crans` crans.
        float DecalageAttendu(int crans) => temps.decalageDeDepart + crans * temps.pasDuDecalage;

        bool RetardA(int crans) => Math.Abs(Preferences.DecalageMs - DecalageAttendu(crans)) < TOLERANCE_MS;

        // Le retard a bougé de `crans` crans, sa ligne est toujours choisie et la tolérance n'a pas bougé.
        bool RetardSurLaLigneA(int crans) => SurLaLigne(LigneDeLEcran.RetardDuSon) && RetardA(crans) && ToleranceA(0);

        // Comme `RetardSurLaLigneA`, et la mesure en cours est abandonnée.
        bool RetardAbandonneA(int crans) => RetardSurLaLigneA(crans) && !pause.CalibrageEnCours && pause.TapesFaites == 0;

        // Le fichier enregistré porte, relu, le décalage de départ plus `crans` crans.
        bool FichierDuRetardA(int crans) =>
            File.Exists(chemin) && Math.Abs(PreferencesDuTemps.Lire(temps, chemin).DecalageMs - DecalageAttendu(crans)) < TOLERANCE_MS;

        // Le départ du retard à la main : de la place pour deux crans de chaque côté, un cran réglé, le décalage au départ.
        void VerifierLeDepartDuRetard()
        {
            Assert.That(temps.pasDuDecalage, Is.GreaterThan(0), "le pas du décalage n'est pas réglé : le test ne prouve rien");
            // Le réglage à la main repart du cran le plus proche : un départ hors cran ne se compterait pas en crans entiers.
            Assert.That(Mathf.Round(temps.decalageDeDepart / temps.pasDuDecalage) * temps.pasDuDecalage, Is.EqualTo(temps.decalageDeDepart).Within(TOLERANCE_MS),
                "le décalage de départ n'est pas sur un cran");
            Assert.That(DecalageAttendu(2), Is.LessThanOrEqualTo(temps.decalageMax), "le départ n'a pas de place pour deux crans vers le haut");
            Assert.That(DecalageAttendu(-2), Is.GreaterThanOrEqualTo(-temps.decalageMax), "le départ n'a pas de place pour deux crans vers le bas");
            Assert.That(RetardA(0), Is.True, "le décalage n'est pas celui de départ avant la première pression");
        }

        // La fin du retard à la main : pause fermée, entrées du héros rendues, fichier relu au décalage de départ plus
        // `crans` crans et à la tolérance de départ.
        void VerifierLaFinDuRetard(int crans)
        {
            Assert.That(pause.Ouvert, Is.False, materiel + " : la pause est encore ouverte à la fin du parcours");
            Assert.That(controle.EntreesCoupees, Is.False, materiel + " : les entrées du héros restent coupées à la fin du parcours");
            Assert.That(File.Exists(chemin), Is.True, materiel + " : aucun fichier de préférences enregistré");
            var relues = PreferencesDuTemps.Lire(temps, chemin);
            Assert.That(relues.DecalageMs, Is.EqualTo(DecalageAttendu(crans)).Within(TOLERANCE_MS),
                materiel + " : le décalage enregistré ne vaut pas " + crans + " cran(s) de plus que celui de départ");
            Assert.That(relues.DemiFenetreMs, Is.EqualTo(toleranceDeDepart).Within(TOLERANCE_MS),
                materiel + " : la tolérance enregistrée n'est pas celle de départ");
        }

        // Au clavier : D et Q déplacent le retard d'un cran, D pendant la mesure l'abandonne.
        [Test]
        public void RetardALaMainAuClavier()
        {
            materiel = "clavier";
            VerifierLeDepart();
            VerifierLeDepartDuRetard();
            Ouvrir("Échap", clavier.escapeKey);

            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.Tolerance), "ne descend pas à « Tolérance du geste »");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.RetardDuSon), "ne descend pas à « Retard du son »");

            PoserLHorloge(TEMPS_DU_LANCEMENT, 0);
            Presser("Entrée", clavier.enterKey, CalibrageLance, "ne lance pas le calibrage");
            Presser("D", clavier.dKey, () => RetardAbandonneA(1), "n'abandonne pas la mesure ni ne monte le retard d'un cran");
            Presser("D", clavier.dKey, () => RetardSurLaLigneA(2), "ne monte pas le retard d'un cran de plus");
            Presser("Q", clavier.aKey, () => RetardSurLaLigneA(1), "ne redescend pas le retard d'un cran");

            Presser("Échap", clavier.escapeKey, () => !pause.Ouvert, "ne reprend pas");
            VerifierLaFinDuRetard(1);
        }

        // À la souris : un clic sur ► abandonne la mesure et monte d'un cran, ◄ redescend, la molette monte.
        [Test]
        public void RetardALaMainALaSouris()
        {
            materiel = "souris";
            VerifierLeDepart();
            VerifierLeDepartDuRetard();
            Ouvrir("Échap", clavier.escapeKey);

            var retard = pause.RectDeLaLigne(LigneDeLEcran.RetardDuSon);
            PoserLHorloge(TEMPS_DU_LANCEMENT, 0);
            Cliquer("clic sur « Retard du son »", retard,
                () => SurLaLigne(LigneDeLEcran.RetardDuSon) && CalibrageLance(), "ne choisit pas la ligne ni ne lance le calibrage");
            Cliquer("clic sur ►", pause.FlecheDroiteDeLaLigne(LigneDeLEcran.RetardDuSon).rectTransform,
                () => RetardAbandonneA(1), "n'abandonne pas la mesure ni ne monte le retard d'un cran");
            Cliquer("clic sur ◄", pause.FlecheGaucheDeLaLigne(LigneDeLEcran.RetardDuSon).rectTransform,
                () => RetardSurLaLigneA(0), "ne redescend pas le retard d'un cran");
            Rouler("molette vers le haut", () => RetardSurLaLigneA(1), "ne monte pas le retard d'un cran");

            Cliquer("clic sur « Reprendre »", pause.RectDeLaLigne(LigneDeLEcran.Reprendre), () => !pause.Ouvert, "ne reprend pas");
            VerifierLaFinDuRetard(1);
        }

        // À la manette : la croix abandonne la mesure et déplace le retard, le stick aussi ; le fichier suit chaque cran.
        [Test]
        public void RetardALaMainALaManette()
        {
            materiel = "manette";
            VerifierLeDepart();
            VerifierLeDepartDuRetard();
            Ouvrir("Start", manette.startButton);

            Presser("croix bas", manette.dpad.down, () => SurLaLigne(LigneDeLEcran.Tolerance), "ne descend pas à « Tolérance du geste »");
            Presser("croix bas", manette.dpad.down, () => SurLaLigne(LigneDeLEcran.RetardDuSon), "ne descend pas à « Retard du son »");

            PoserLHorloge(TEMPS_DU_LANCEMENT, 0);
            Presser("bouton du bas", manette.buttonSouth, CalibrageLance, "ne lance pas le calibrage");
            Presser("croix droite", manette.dpad.right, () => RetardAbandonneA(1) && FichierDuRetardA(1),
                "n'abandonne pas la mesure, ne monte pas le retard d'un cran ou ne l'enregistre pas");
            Presser("croix gauche", manette.dpad.left, () => RetardSurLaLigneA(0), "ne redescend pas le retard d'un cran");
            Pousser("stick à droite", new Vector2(1, 0), () => RetardSurLaLigneA(1), "ne monte pas le retard d'un cran");
            Pousser("stick à gauche", new Vector2(-1, 0), () => RetardSurLaLigneA(0), "ne redescend pas le retard d'un cran");

            Presser("bouton de droite", manette.buttonEast, () => !pause.Ouvert, "ne reprend pas");
            VerifierLaFinDuRetard(0);
        }

        // ------------------------------- le battement au sol

        // Le battement est à l'état demandé, en mémoire et dans le fichier relu.
        bool BattementA(bool affiche) =>
            Preferences.BattementAuSol == affiche && File.Exists(chemin) && PreferencesDuTemps.Lire(temps, chemin).BattementAuSol == affiche;

        // Comme `BattementA`, et la ligne du battement est choisie.
        bool BattementSurLaLigneA(bool affiche) => SurLaLigne(LigneDeLEcran.BattementAuSol) && BattementA(affiche);

        // Le départ du battement : caché, aucun fichier enregistré, le retard et la tolérance au départ.
        void VerifierLeDepartDuBattement()
        {
            VerifierLeDepart();
            Assert.That(Preferences.BattementAuSol, Is.False, "le battement est affiché avant la première pression : le test ne prouve rien");
            Assert.That(RetardA(0), Is.True, "le décalage n'est pas celui de départ avant la première pression");
        }

        // La fin du battement au sol : pause fermée, entrées du héros rendues, fichier relu au battement attendu, au
        // décalage de départ et à la tolérance de départ plus `crans` crans.
        void VerifierLaFinDuBattement(bool affiche, int crans)
        {
            Assert.That(pause.Ouvert, Is.False, materiel + " : la pause est encore ouverte à la fin du parcours");
            Assert.That(controle.EntreesCoupees, Is.False, materiel + " : les entrées du héros restent coupées à la fin du parcours");
            Assert.That(File.Exists(chemin), Is.True, materiel + " : aucun fichier de préférences enregistré");
            var relues = PreferencesDuTemps.Lire(temps, chemin);
            Assert.That(relues.BattementAuSol, Is.EqualTo(affiche), materiel + " : le battement enregistré n'est pas " + (affiche ? "affiché" : "caché"));
            Assert.That(relues.DecalageMs, Is.EqualTo(temps.decalageDeDepart).Within(TOLERANCE_MS), materiel + " : le décalage enregistré n'est pas celui de départ");
            Assert.That(relues.DemiFenetreMs, Is.EqualTo(toleranceDeDepart + crans * temps.pasDeLaFenetre).Within(TOLERANCE_MS),
                materiel + " : la tolérance enregistrée ne vaut pas " + crans + " cran(s) de plus que celle de départ");
        }

        // Au clavier : D l'affiche, Q le cache, Entrée et Espace le basculent ; chaque état est enregistré.
        [Test]
        public void BattementAuSolAuClavier()
        {
            materiel = "clavier";
            VerifierLeDepartDuBattement();
            Ouvrir("Échap", clavier.escapeKey);

            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.Tolerance), "ne descend pas à « Tolérance du geste »");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.RetardDuSon), "ne descend pas à « Retard du son »");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.BattementAuSol) && !Preferences.BattementAuSol,
                "ne descend pas à « Battement au sol », ou l'affiche déjà");

            Presser("D", clavier.dKey, () => BattementSurLaLigneA(true), "n'affiche pas le battement ou ne l'enregistre pas");
            Presser("Q", clavier.aKey, () => BattementSurLaLigneA(false), "ne cache pas le battement ou ne l'enregistre pas");
            Presser("Entrée", clavier.enterKey, () => BattementSurLaLigneA(true), "ne bascule pas le battement caché en affiché");
            Presser("Espace", clavier.spaceKey, () => BattementSurLaLigneA(false), "ne bascule pas le battement affiché en caché");
            Presser("D", clavier.dKey, () => BattementSurLaLigneA(true), "n'affiche pas le battement ou ne l'enregistre pas");

            Presser("Échap", clavier.escapeKey, () => !pause.Ouvert, "ne reprend pas");
            VerifierLaFinDuBattement(true, 0);
        }

        // À la souris : ► l'affiche, ◄ le cache, un clic sur la ligne le bascule ; la molette change la tolérance, pas lui.
        [Test]
        public void BattementAuSolALaSouris()
        {
            materiel = "souris";
            VerifierLeDepartDuBattement();
            Ouvrir("Échap", clavier.escapeKey);

            Cliquer("clic sur ►", pause.FlecheDroiteDeLaLigne(LigneDeLEcran.BattementAuSol).rectTransform,
                () => BattementSurLaLigneA(true), "ne choisit pas la ligne, n'affiche pas le battement ou ne l'enregistre pas");
            Cliquer("clic sur ◄", pause.FlecheGaucheDeLaLigne(LigneDeLEcran.BattementAuSol).rectTransform,
                () => BattementSurLaLigneA(false), "ne cache pas le battement ou ne l'enregistre pas");
            Cliquer("clic sur « Battement au sol »", pause.RectDeLaLigne(LigneDeLEcran.BattementAuSol),
                () => BattementSurLaLigneA(true), "ne bascule pas le battement caché en affiché");
            Rouler("molette vers le haut", () => SurLaLigne(LigneDeLEcran.Tolerance) && ToleranceA(1) && BattementA(true),
                "ne change pas la tolérance d'un cran et ne choisit pas sa ligne, ou touche au battement");

            Cliquer("clic sur « Reprendre »", pause.RectDeLaLigne(LigneDeLEcran.Reprendre), () => !pause.Ouvert, "ne reprend pas");
            VerifierLaFinDuBattement(true, 1);
        }

        // À la manette : la croix et le stick l'affichent et le cachent, le bouton du bas le bascule.
        [Test]
        public void BattementAuSolALaManette()
        {
            materiel = "manette";
            VerifierLeDepartDuBattement();
            Ouvrir("Start", manette.startButton);

            Presser("croix bas", manette.dpad.down, () => SurLaLigne(LigneDeLEcran.Tolerance), "ne descend pas à « Tolérance du geste »");
            Presser("croix bas", manette.dpad.down, () => SurLaLigne(LigneDeLEcran.RetardDuSon), "ne descend pas à « Retard du son »");
            Presser("croix bas", manette.dpad.down, () => SurLaLigne(LigneDeLEcran.BattementAuSol) && !Preferences.BattementAuSol,
                "ne descend pas à « Battement au sol », ou l'affiche déjà");

            Presser("croix droite", manette.dpad.right, () => BattementSurLaLigneA(true), "n'affiche pas le battement ou ne l'enregistre pas");
            Presser("croix gauche", manette.dpad.left, () => BattementSurLaLigneA(false), "ne cache pas le battement ou ne l'enregistre pas");
            Pousser("stick à droite", new Vector2(1, 0), () => BattementSurLaLigneA(true), "n'affiche pas le battement ou ne l'enregistre pas");
            Pousser("stick à gauche", new Vector2(-1, 0), () => BattementSurLaLigneA(false), "ne cache pas le battement ou ne l'enregistre pas");
            Presser("bouton du bas", manette.buttonSouth, () => BattementSurLaLigneA(true), "ne bascule pas le battement caché en affiché");

            Presser("bouton de droite", manette.buttonEast, () => !pause.Ouvert, "ne reprend pas");
            VerifierLaFinDuBattement(true, 0);
        }

        // ------------------------------- les chiffres des dégâts

        // Les chiffres sont à l'état demandé, en mémoire et dans le fichier relu.
        bool ChiffresA(bool affiches) =>
            Preferences.ChiffresAffiches == affiches && File.Exists(chemin) && PreferencesDuTemps.Lire(temps, chemin).ChiffresAffiches == affiches;

        // Au clavier : Q les cache, D les affiche, Entrée et Espace les basculent ; chaque état est enregistré.
        [Test]
        public void ChiffresDesDegatsAuClavier()
        {
            materiel = "clavier";
            Assert.That(Preferences.ChiffresAffiches, Is.True, "les chiffres sont cachés avant la première pression : le test ne prouve rien");
            Ouvrir("Échap", clavier.escapeKey);
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.Tolerance), "ne descend pas à « Tolérance du geste »");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.RetardDuSon), "ne descend pas à « Retard du son »");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.BattementAuSol), "ne descend pas à « Battement au sol »");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.ChiffresDesDegats) && Preferences.ChiffresAffiches,
                "ne descend pas à « Chiffres des dégâts », ou les cache déjà");

            Presser("Q", clavier.aKey, () => SurLaLigne(LigneDeLEcran.ChiffresDesDegats) && ChiffresA(false), "ne cache pas les chiffres ou ne l'enregistre pas");
            Presser("D", clavier.dKey, () => ChiffresA(true), "n'affiche pas les chiffres ou ne l'enregistre pas");
            Presser("Entrée", clavier.enterKey, () => ChiffresA(false), "ne bascule pas les chiffres affichés en cachés");
            Presser("Espace", clavier.spaceKey, () => ChiffresA(true), "ne bascule pas les chiffres cachés en affichés");
            Assert.That(Preferences.BattementAuSol, Is.False, materiel + " : régler les chiffres a affiché le battement au sol");

            Presser("Échap", clavier.escapeKey, () => !pause.Ouvert, "ne reprend pas");
            Assert.That(PreferencesDuTemps.Lire(temps, chemin).ChiffresAffiches, Is.True, materiel + " : le fichier ne garde pas les chiffres affichés");
        }

        // ------------------------------- la page « Commandes et règles »

        // La page est ouverte à la place du panneau, la pause restée ouverte, le héros toujours arrêté.
        bool PageOuverte() => pause.Ouvert && pause.PageOuverte && pause.TextesDeLaPage.Count > 0 && controle.EntreesCoupees;

        // La page est refermée sur sa ligne, la pause restée ouverte.
        bool PageRefermee() => pause.Ouvert && !pause.PageOuverte && SurLaLigne(LigneDeLEcran.CommandesEtRegles);

        // Au clavier : Entrée l'ouvre, S n'y change rien, Échap puis Espace la referment sans fermer la pause.
        [Test]
        public void PageDesCommandesAuClavier()
        {
            materiel = "clavier";
            Ouvrir("Échap", clavier.escapeKey);
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.Tolerance), "ne descend pas à « Tolérance du geste »");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.RetardDuSon), "ne descend pas à « Retard du son »");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.BattementAuSol), "ne descend pas à « Battement au sol »");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.ChiffresDesDegats), "ne descend pas à « Chiffres des dégâts »");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.CommandesEtRegles), "ne descend pas à « Commandes et règles »");
            Presser("Entrée", clavier.enterKey, PageOuverte, "n'ouvre pas la page des commandes");
            Presser("S", clavier.sKey, () => PageOuverte() && SurLaLigne(LigneDeLEcran.CommandesEtRegles), "change de ligne sous la page");
            Presser("Échap", clavier.escapeKey, PageRefermee, "ne referme pas la page, ou ferme la pause");
            Presser("Entrée", clavier.enterKey, PageOuverte, "ne rouvre pas la page");
            Presser("Espace", clavier.spaceKey, PageRefermee, "ne referme pas la page");
            Presser("Échap", clavier.escapeKey, () => !pause.Ouvert, "ne reprend pas");
            Assert.That(controle.EntreesCoupees, Is.False, materiel + " : les entrées du héros restent coupées");
        }

        // À la souris : un clic sur la ligne l'ouvre, un clic n'importe où la referme.
        [Test]
        public void PageDesCommandesALaSouris()
        {
            materiel = "souris";
            Ouvrir("Échap", clavier.escapeKey);
            var ligne = pause.RectDeLaLigne(LigneDeLEcran.CommandesEtRegles);
            Cliquer("clic sur « Commandes et règles »", ligne, PageOuverte, "n'ouvre pas la page des commandes");
            Cliquer("clic sur la page", pause.TextesDeLaPage[0].rectTransform, PageRefermee, "ne referme pas la page, ou ferme la pause");
            Cliquer("clic sur « Commandes et règles »", ligne, PageOuverte, "ne rouvre pas la page");
            Cliquer("clic sur le titre de la page", pause.TitreDeLaPage.rectTransform, PageRefermee, "ne referme pas la page");
            Cliquer("clic sur « Reprendre »", pause.RectDeLaLigne(LigneDeLEcran.Reprendre), () => !pause.Ouvert, "ne reprend pas");
        }

        // À la manette : le bouton du bas l'ouvre, le bouton de droite, Start et le bouton du bas la referment.
        [Test]
        public void PageDesCommandesALaManette()
        {
            materiel = "manette";
            Ouvrir("Start", manette.startButton);
            Presser("croix haut", manette.dpad.up, () => SurLaLigne(LigneDeLEcran.Quitter), "ne monte pas à « Quitter le jeu »");
            Presser("croix haut", manette.dpad.up, () => SurLaLigne(LigneDeLEcran.Repertoire), "ne monte pas à « Répertoire »");
            Presser("croix haut", manette.dpad.up, () => SurLaLigne(LigneDeLEcran.CommandesEtRegles), "ne monte pas à « Commandes et règles »");
            Presser("bouton du bas", manette.buttonSouth, PageOuverte, "n'ouvre pas la page des commandes");
            Presser("bouton de droite", manette.buttonEast, PageRefermee, "ne referme pas la page, ou ferme la pause");
            Presser("bouton du bas", manette.buttonSouth, PageOuverte, "ne rouvre pas la page");
            Presser("Start", manette.startButton, PageRefermee, "ne referme pas la page, ou ferme la pause");
            Presser("bouton du bas", manette.buttonSouth, PageOuverte, "ne rouvre pas la page");
            Presser("bouton du bas", manette.buttonSouth, PageRefermee, "ne referme pas la page");
            Presser("bouton de droite", manette.buttonEast, () => !pause.Ouvert, "ne reprend pas");
            Assert.That(quittes, Is.EqualTo(0), materiel + " : la page a quitté le jeu");
        }

        bool Confirme() =>
            SurLaLigne(LigneDeLEcran.Quitter) && pause.ConfirmationDeQuitter && quittes == 0
            && pause.NomDeLaLigne(LigneDeLEcran.Quitter).text.Contains("Valider encore pour quitter");

        // La fin de « quitter » : une seule fois, même si les images passent ensuite sans pression.
        void VerifierQuitterUneFois()
        {
            Assert.That(quittes, Is.EqualTo(1), materiel + " : la seconde validation ne quitte pas exactement une fois");
            Assert.That(pause.ConfirmationDeQuitter, Is.False, materiel + " : la confirmation reste levée après avoir quitté");
            for (int i = 0; i < 5; i++) Image();
            Assert.That(quittes, Is.EqualTo(1), materiel + " : le jeu est quitté plus d'une fois");
        }

        // La confirmation est tombée, et rien n'a quitté.
        bool Annulee() => !pause.ConfirmationDeQuitter && quittes == 0
            && !pause.NomDeLaLigne(LigneDeLEcran.Quitter).text.Contains("Valider encore pour quitter");

        // Au clavier : la confirmation tombe quand on change de ligne, puis quand on reprend ; deux validations de suite
        // quittent ensuite une fois.
        [Test]
        public void QuitterAuClavier()
        {
            materiel = "clavier";
            Ouvrir("Échap", clavier.escapeKey);
            Presser("Z", clavier.wKey, () => SurLaLigne(LigneDeLEcran.Quitter), "ne monte pas de « Reprendre » à « Quitter le jeu »");
            Presser("Entrée", clavier.enterKey, Confirme, "ne demande pas de valider encore, ou quitte déjà");
            Presser("S", clavier.sKey, () => SurLaLigne(LigneDeLEcran.Reprendre) && Annulee(), "qui change de ligne n'annule pas la confirmation");
            Presser("Z", clavier.wKey, () => SurLaLigne(LigneDeLEcran.Quitter) && Annulee(), "ramène une confirmation déjà annulée");
            Presser("Entrée", clavier.enterKey, Confirme, "ne demande pas de valider encore");
            Presser("Échap", clavier.escapeKey, () => !pause.Ouvert && Annulee(), "qui reprend n'annule pas la confirmation");
            Ouvrir("Échap", clavier.escapeKey);
            Presser("Z", clavier.wKey, () => SurLaLigne(LigneDeLEcran.Quitter) && Annulee(), "retrouve la confirmation à la réouverture");
            Presser("Entrée", clavier.enterKey, Confirme, "ne demande pas de valider encore, ou quitte déjà");
            Presser("Entrée", clavier.enterKey, () => quittes == 1, "ne quitte pas");
            VerifierQuitterUneFois();
        }

        // À la souris : un clic sur une autre ligne annule la confirmation, un clic sur « Reprendre » aussi.
        [Test]
        public void QuitterALaSouris()
        {
            materiel = "souris";
            Ouvrir("Échap", clavier.escapeKey);
            var quitter = pause.RectDeLaLigne(LigneDeLEcran.Quitter);
            Cliquer("clic sur « Quitter le jeu »", quitter, Confirme, "ne demande pas de valider encore, ou quitte déjà");
            Cliquer("clic sur « Tolérance du geste »", pause.RectDeLaLigne(LigneDeLEcran.Tolerance),
                () => SurLaLigne(LigneDeLEcran.Tolerance) && Annulee(), "qui change de ligne n'annule pas la confirmation");
            Cliquer("clic sur « Quitter le jeu »", quitter, Confirme, "ne demande pas de valider encore");
            Cliquer("clic sur « Reprendre »", pause.RectDeLaLigne(LigneDeLEcran.Reprendre), () => !pause.Ouvert && Annulee(),
                "qui reprend n'annule pas la confirmation");
            Ouvrir("Échap", clavier.escapeKey);
            Cliquer("clic sur « Quitter le jeu »", quitter, Confirme, "ne demande pas de valider encore, ou quitte déjà");
            Cliquer("second clic sur « Quitter le jeu »", quitter, () => quittes == 1, "ne quitte pas");
            VerifierQuitterUneFois();
        }

        // À la manette : la croix qui change de ligne annule la confirmation, le bouton de droite qui reprend aussi.
        [Test]
        public void QuitterALaManette()
        {
            materiel = "manette";
            Ouvrir("Start", manette.startButton);
            Presser("croix haut", manette.dpad.up, () => SurLaLigne(LigneDeLEcran.Quitter), "ne monte pas de « Reprendre » à « Quitter le jeu »");
            Presser("bouton du bas", manette.buttonSouth, Confirme, "ne demande pas de valider encore, ou quitte déjà");
            Presser("croix bas", manette.dpad.down, () => SurLaLigne(LigneDeLEcran.Reprendre) && Annulee(), "qui change de ligne n'annule pas la confirmation");
            Presser("croix haut", manette.dpad.up, () => SurLaLigne(LigneDeLEcran.Quitter) && Annulee(), "ramène une confirmation déjà annulée");
            Presser("bouton du bas", manette.buttonSouth, Confirme, "ne demande pas de valider encore");
            Presser("bouton de droite", manette.buttonEast, () => !pause.Ouvert && Annulee(), "qui reprend n'annule pas la confirmation");
            Ouvrir("Start", manette.startButton);
            Presser("croix haut", manette.dpad.up, () => SurLaLigne(LigneDeLEcran.Quitter) && Annulee(), "retrouve la confirmation à la réouverture");
            Presser("bouton du bas", manette.buttonSouth, Confirme, "ne demande pas de valider encore, ou quitte déjà");
            Presser("bouton du bas", manette.buttonSouth, () => quittes == 1, "ne quitte pas");
            VerifierQuitterUneFois();
        }
    }
}
