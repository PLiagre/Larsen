using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les lignes du panneau des commandes sont dérivées des liaisons réelles : une par action d'`EntreesDuHeros` et une
    // pour l'ouverture de la pause, chacune avec un nom de manette et un nom de clavier ou de souris. Une liaison changée
    // change le texte ; une action sans verbe, une liaison sans nom français, une action sans manette ou sans clavier et un
    // jeu sans ligne échouent. Les touches du clavier portent le nom de la disposition du joueur : le test en simule un
    // AZERTY et un QWERTY par la fonction de nom. Le bonus du temps vient des réglages du temps.
    public class LegendesDesCommandesTests
    {
        EntreesDuHeros heros;
        EntreesDuTemps temps;
        ReglagesDuTemps reglagesDuTemps;

        [SetUp]
        public void Preparer()
        {
            heros = new EntreesDuHeros();
            temps = new EntreesDuTemps();
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(HorlogeDuMorceauTests.CHEMIN_DES_REGLAGES);
            Assert.That(livre, Is.Not.Null, "les réglages du temps ne sont pas à " + HorlogeDuMorceauTests.CHEMIN_DES_REGLAGES);
            reglagesDuTemps = Object.Instantiate(livre);
            reglagesDuTemps.bonusDeDegats = 0.5f;
        }

        [TearDown]
        public void Ranger()
        {
            heros.Dispose();
            temps.Dispose();
            Object.DestroyImmediate(reglagesDuTemps);
        }

        // Le nom que donne un clavier AZERTY aux touches de la marche, placées comme sur un QWERTY : la touche `w` est le Z.
        static string Azerty(string touche)
        {
            switch (touche)
            {
                case "w": return "Z";
                case "a": return "Q";
                default: return touche.ToUpperInvariant();
            }
        }

        static string Qwerty(string touche) => touche.ToUpperInvariant();

        List<LigneDeCommande> Lignes(Func<string, string> disposition = null) =>
            LegendesDesCommandes.Lignes(heros, temps, reglagesDuTemps, disposition ?? Azerty);

        LigneDeCommande Ligne(string verbe, Func<string, string> disposition = null)
        {
            var lignes = Lignes(disposition).Where(l => l.verbe == verbe).ToList();
            Assert.That(lignes, Has.Count.EqualTo(1), "il n'y a pas exactement une ligne « " + verbe + " »");
            return lignes[0];
        }

        static int ActionsDe(Type type) =>
            type.GetFields(BindingFlags.Public | BindingFlags.Instance).Count(f => f.FieldType == typeof(InputAction));

        // Une action d'essai, liée à la manette et au clavier, que le test enrichit.
        static InputAction ActionDEssai(string nom, string manette, string clavier)
        {
            var action = new InputAction(nom, InputActionType.Button);
            if (manette != null) action.AddBinding(manette);
            if (clavier != null) action.AddBinding(clavier);
            return action;
        }

        // ------------------------------- une ligne par action

        [Test]
        public void ILYAUneLigneParActionDuHerosEtUneLignePourLaPause()
        {
            var lignes = Lignes();
            Assert.That(ActionsDe(typeof(EntreesDuHeros)), Is.GreaterThan(0), "aucune action lue sur les entrées du héros : le test ne prouve rien");
            Assert.That(lignes, Has.Count.EqualTo(ActionsDe(typeof(EntreesDuHeros)) + 1), "il n'y a pas une ligne par action du héros, plus la pause");
            Assert.That(lignes.Select(l => l.action), Is.EqualTo(new[] { heros.Marche.name, heros.Attaque.name, heros.Dash.name, heros.Parade.name, heros.Speciale.name, heros.Ultime.name, heros.Equiper.name, temps.Ouvrir.name }));
            Assert.That(lignes.Select(l => l.verbe), Is.EqualTo(new[] { "marcher", "frapper", "dasher", "parer", "spéciale", "ultime", "équiper", "pause" }));
        }

        // Le bouton d'équipement a sa ligne, et la carte du seuil le nomme en mots courts, tirés des mêmes liaisons : une
        // liaison changée change ce que la carte dit.
        [Test]
        public void EquiperNommeLeBoutonDeDroiteEtFEtLaCarteLeDitEnCourt()
        {
            var equiper = Ligne("équiper");
            Assert.That(equiper.manette, Is.EqualTo("B (bouton de droite)"));
            Assert.That(equiper.clavier, Is.EqualTo("F"));
            Assert.That(equiper.effetDuTemps, Is.Empty, "équiper n'est pas jugé sur le temps : le temps ne lui donne rien");
            Assert.That(LegendesDesCommandes.TouchesCourtes(heros.Equiper, Azerty), Is.EqualTo("B | F"));

            heros.Equiper.ApplyBindingOverride(0, "<Gamepad>/buttonNorth");
            heros.Equiper.ApplyBindingOverride(1, "<Keyboard>/g");
            Assert.That(LegendesDesCommandes.TouchesCourtes(heros.Equiper, Azerty), Is.EqualTo("Y | G"), "la carte ne suit pas les liaisons");
            Assert.That(() => LegendesDesCommandes.TouchesCourtes(null), Throws.InvalidOperationException);
        }

        [Test]
        public void ChaqueLigneADesNomsDeManetteEtDeClavier()
        {
            foreach (var ligne in Lignes())
            {
                Assert.That(ligne.manette, Is.Not.Empty, "la ligne « " + ligne.verbe + " » n'a aucun nom de manette");
                Assert.That(ligne.clavier, Is.Not.Empty, "la ligne « " + ligne.verbe + " » n'a aucun nom de clavier ni de souris");
                foreach (var nom in new[] { ligne.manette, ligne.clavier })
                    Assert.That(nom, Does.Not.Contain("<").And.Not.Contain("/"), "la ligne « " + ligne.verbe + " » montre un chemin de liaison : " + nom);
                Assert.That(ligne.Texte, Does.Contain(ligne.verbe).And.Contain(ligne.manette).And.Contain(ligne.clavier));
            }
        }

        // ------------------------------- les noms promis au joueur

        [Test]
        public void LaParadeNommeLaGachetteHauteGaucheEtLeClicDroitEtDitCeQueLeTempsLuiDonne()
        {
            var parade = Ligne("parer");
            Assert.That(parade.manette, Is.EqualTo("LB (bouton de tranche gauche)"));
            Assert.That(parade.clavier, Is.EqualTo("clic droit"));
            Assert.That(parade.effetDuTemps, Does.Contain("sur le temps").And.Contain("renvoyé"));
            Assert.That(parade.Texte, Does.Contain("LB (bouton de tranche gauche)").And.Contain("clic droit").And.Contain("renvoyé"));
            Assert.That(parade.Texte, Does.Not.Contain("gâchette"), "LB est un bouton de tranche : la gâchette est LT");
        }

        [Test]
        public void FrapperNommeLeBoutonDeGaucheEtLeClicGaucheEtDitLePlusFort()
        {
            var frappe = Ligne("frapper");
            Assert.That(frappe.manette, Is.EqualTo("X (bouton de gauche)"));
            Assert.That(frappe.clavier, Is.EqualTo("clic gauche"));
            Assert.That(frappe.effetDuTemps, Does.Contain("sur le temps").And.Contain("plus fort").And.Contain("+50 %"));
            Assert.That(frappe.Texte, Does.Contain("X (bouton de gauche)").And.Contain("clic gauche").And.Contain("+50 %"));
        }

        [Test]
        public void LePlusFortSuitLeBonusDesReglagesDuTemps()
        {
            reglagesDuTemps.bonusDeDegats = 0.25f;
            var frappe = Ligne("frapper");
            Assert.That(frappe.effetDuTemps, Does.Contain("+25 %"), "le bonus dit ne vient pas des réglages du temps");
            Assert.That(frappe.effetDuTemps, Does.Not.Contain("+50 %"));
        }

        [Test]
        public void DasherNommeLeBoutonDuBasEtEspaceEtDitQueLeCoupEstTraverse()
        {
            var dash = Ligne("dasher");
            Assert.That(dash.manette, Is.EqualTo("A (bouton du bas)"));
            Assert.That(dash.clavier, Is.EqualTo("Espace"));
            Assert.That(dash.effetDuTemps, Does.Contain("sur le temps").And.Contain("traversé"));
        }

        [Test]
        public void LaPauseNommeStartEtEchapEtNeDonneRienDuTemps()
        {
            var pause = Ligne("pause");
            Assert.That(pause.manette, Is.EqualTo("Start"));
            Assert.That(pause.clavier, Is.EqualTo("Échap"));
            Assert.That(pause.effetDuTemps, Is.Empty);
        }

        [Test]
        public void MarcherNommeLeStickGaucheEtLesTouchesDeLaDispositionDuJoueur()
        {
            var azerty = Ligne("marcher", Azerty);
            Assert.That(azerty.manette, Is.EqualTo("stick gauche"));
            Assert.That(azerty.clavier, Does.Contain("ZQSD"), "sur un AZERTY, la marche dit ZQSD");
            Assert.That(azerty.clavier, Does.Contain("flèches"));
            Assert.That(azerty.effetDuTemps, Is.Empty, "marcher ne reçoit rien du temps");

            var qwerty = Ligne("marcher", Qwerty);
            Assert.That(qwerty.clavier, Does.Contain("WASD"), "sur un QWERTY, la marche dit WASD");
            Assert.That(qwerty.clavier, Does.Not.Contain("ZQSD"));
        }

        [Test]
        public void UneToucheSansNomDansLaDispositionRetombeSurLeNomDeLaTouche()
        {
            foreach (Func<string, string> muette in new Func<string, string>[] { t => null, t => "" })
                Assert.That(Ligne("marcher", muette).clavier, Does.Contain("WASD"));
        }

        // ------------------------------- une liaison changée change le texte

        static int IndexDe(InputAction action, string chemin)
        {
            int index = action.bindings.ToList().FindIndex(l => l.path == chemin);
            Assert.That(index, Is.GreaterThanOrEqualTo(0), "l'action " + action.name + " n'a pas la liaison " + chemin);
            return index;
        }

        [Test]
        public void UneLiaisonDeManetteChangeeChangeLeTexte()
        {
            heros.Parade.ChangeBinding(IndexDe(heros.Parade, "<Gamepad>/leftShoulder")).WithPath("<Gamepad>/rightShoulder");
            var parade = Ligne("parer");
            Assert.That(parade.manette, Is.EqualTo("RB (bouton de tranche droit)"));
            Assert.That(parade.Texte, Does.Not.Contain("LB"));
        }

        [Test]
        public void UneLiaisonDeClavierChangeeChangeLeTexte()
        {
            heros.Dash.ChangeBinding(IndexDe(heros.Dash, "<Keyboard>/space")).WithPath("<Keyboard>/e");
            var dash = Ligne("dasher");
            Assert.That(dash.clavier, Is.EqualTo("E"));
            Assert.That(dash.Texte, Does.Not.Contain("Espace"));
        }

        [Test]
        public void UneLiaisonDePauseChangeeChangeLeTexte()
        {
            temps.Ouvrir.ChangeBinding(IndexDe(temps.Ouvrir, "<Keyboard>/escape")).WithPath("<Keyboard>/p");
            Assert.That(Ligne("pause").clavier, Is.EqualTo("P"));
        }

        [Test]
        public void UneLiaisonAjouteeSAjouteAuTexte()
        {
            heros.Attaque.AddBinding("<Gamepad>/rightTrigger");
            Assert.That(Ligne("frapper").manette, Is.EqualTo("X (bouton de gauche) ou RT (gâchette droite)"));
        }

        [Test]
        public void LaSpecialeNommeLeBoutonDuHautEtLaToucheEEtDitLePlusFort()
        {
            var speciale = Ligne("spéciale");
            Assert.That(speciale.manette, Is.EqualTo("Y (bouton du haut)"));
            Assert.That(speciale.clavier, Is.EqualTo("E"));
            Assert.That(speciale.effetDuTemps, Does.Contain("plus large").And.Contain("sur le temps").And.Contain("+50 %"));
        }

        [Test]
        public void LUltimeNommeLeBoutonDeTrancheDroitEtLaToucheREtDitSaJauge()
        {
            var ultime = Ligne("ultime");
            Assert.That(ultime.manette, Is.EqualTo("RB (bouton de tranche droit)"));
            Assert.That(ultime.clavier, Is.EqualTo("R"));
            Assert.That(ultime.effetDuTemps, Does.Contain("jauge pleine").And.Contain("sur le temps").And.Contain("+50 %"));
        }

        [Test]
        public void LaPhraseDeLUltimeDitSaChargeEtSuitLesReglages()
        {
            var reglages = HerosTests.ReglageLivre();
            try
            {
                string phrase = LegendesDesCommandes.PhraseDeLUltime(reglages);
                Assert.That(phrase, Does.StartWith("Ultime").And.Contain("geste sur le temps").And.Contain("Pleine (" + reglages.chargeMaximaleDeLUltime + ")").And.Contain("se vide"));
                reglages.chargeMaximaleDeLUltime += 4;
                Assert.That(LegendesDesCommandes.PhraseDeLUltime(reglages), Does.Contain("Pleine (" + reglages.chargeMaximaleDeLUltime + ")"), "la phrase ne suit pas la charge de la donnée");
                Assert.That(() => LegendesDesCommandes.PhraseDeLUltime(null), Throws.InvalidOperationException);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reglages);
            }
        }

        // ------------------------------- ce qui doit échouer

        [Test]
        public void UneActionSansVerbeEchoue()
        {
            var saut = ActionDEssai("Saut", "<Gamepad>/buttonNorth", "<Keyboard>/e");
            var erreur = Assert.Throws<InvalidOperationException>(() => LegendesDesCommandes.Lignes(new[] { saut }, reglagesDuTemps, Azerty));
            Assert.That(erreur.Message, Does.Contain("Saut"), "l'erreur ne nomme pas l'action sans verbe");
            saut.Dispose();
        }

        // Des entrées d'essai : les actions sont lues par réflexion, comme celles du héros ; ce qui n'est ni public ni une
        // action est ignoré.
        sealed class EntreesDEssai
        {
            public readonly InputAction Marche = ActionDEssai("Marche", "<Gamepad>/leftStick", "<Keyboard>/w");
            public readonly InputAction Saut = ActionDEssai("Saut", "<Gamepad>/buttonNorth", "<Keyboard>/e");
            public readonly int pas = 3;
            readonly InputAction cachee = ActionDEssai("Cachee", null, null);
            public static readonly InputAction statique = ActionDEssai("Statique", null, null);
        }

        [Test]
        public void UneActionAjouteeAuxEntreesEstVueParLaReflexionEtEchoueSansVerbe()
        {
            var entrees = new EntreesDEssai();
            var actions = LegendesDesCommandes.ActionsPubliques(entrees);
            Assert.That(actions.Select(a => a.name), Is.EqualTo(new[] { "Marche", "Saut" }));
            Assert.That(actions[0], Is.SameAs(entrees.Marche));

            var erreur = Assert.Throws<InvalidOperationException>(() => LegendesDesCommandes.Lignes(actions, reglagesDuTemps, Azerty));
            Assert.That(erreur.Message, Does.Contain("Saut"));
        }

        [Test]
        public void LesActionsDuHerosSontCellesDesEntreesDuHeros()
        {
            var actions = LegendesDesCommandes.ActionsPubliques(heros);
            Assert.That(actions, Has.Count.EqualTo(ActionsDe(typeof(EntreesDuHeros))));
            Assert.That(actions, Is.EquivalentTo(new[] { heros.Marche, heros.Attaque, heros.Dash, heros.Parade, heros.Speciale, heros.Ultime, heros.Equiper }));
        }

        [TestCase("<Gamepad>/rightStickPress", "<Keyboard>/e", "rightStickPress", TestName = "UneLiaisonDeManetteSansNomEchoue")]
        [TestCase("<Gamepad>/buttonNorth", "<Keyboard>/leftShift", "leftShift", TestName = "UneToucheSansNomFrancaisEchoue")]
        [TestCase("<Gamepad>/buttonNorth", "<Mouse>/scroll/up", "scroll/up", TestName = "UneLiaisonDeSourisSansNomEchoue")]
        [TestCase("<Gamepad>/buttonNorth", "<Joystick>/trigger", "Joystick", TestName = "UnPeripheriqueInconnuEchoue")]
        public void UneLiaisonSansNomFrancaisEchoue(string manette, string clavier, string fautif)
        {
            var action = ActionDEssai("Marche", manette, clavier);
            var erreur = Assert.Throws<InvalidOperationException>(() => LegendesDesCommandes.Lignes(new[] { action }, reglagesDuTemps, Azerty));
            Assert.That(erreur.Message, Does.Contain(fautif), "l'erreur ne nomme pas la liaison sans nom");
            action.Dispose();
        }

        [TestCase(null, "<Keyboard>/w", "manette", TestName = "UneActionSansManetteEchoue")]
        [TestCase("<Gamepad>/leftStick", null, "clavier", TestName = "UneActionSansClavierNiSourisEchoue")]
        public void UneActionSansManetteOuSansClavierEchoue(string manette, string clavier, string manquant)
        {
            var action = ActionDEssai("Marche", manette, clavier);
            var erreur = Assert.Throws<InvalidOperationException>(() => LegendesDesCommandes.Lignes(new[] { action }, reglagesDuTemps, Azerty));
            Assert.That(erreur.Message, Does.Contain("Marche").And.Contain(manquant));
            action.Dispose();
        }

        [Test]
        public void UnJeuSansLigneEchoue()
        {
            Assert.Throws<InvalidOperationException>(() => LegendesDesCommandes.Lignes(new InputAction[0], reglagesDuTemps, Azerty));
            Assert.Throws<InvalidOperationException>(() => LegendesDesCommandes.Lignes((IEnumerable<InputAction>)null, reglagesDuTemps, Azerty));
        }

        [Test]
        public void SansReglagesDuTempsLeBonusNEstPasDevine()
        {
            var erreur = Assert.Throws<InvalidOperationException>(() => LegendesDesCommandes.Lignes(heros, temps, null, Azerty));
            Assert.That(erreur.Message, Does.Contain("temps"));
        }

        // ------------------------------- les composites

        [Test]
        public void UnCompositeSeLitDansLOrdreHautGaucheBasDroiteQuelQueSoitSonOrdreDAjout()
        {
            var action = new InputAction("Marche", InputActionType.Value, expectedControlType: "Vector2");
            action.AddBinding("<Gamepad>/leftStick");
            action.AddCompositeBinding("2DVector")
                .With("Right", "<Keyboard>/d").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Up", "<Keyboard>/w");
            var marche = LegendesDesCommandes.Lignes(new[] { action }, reglagesDuTemps, Azerty).Single();
            Assert.That(marche.clavier, Is.EqualTo("ZQSD"));
            action.Dispose();
        }

        [Test]
        public void UnCompositeDeFlechesSeDitFleches()
        {
            var action = new InputAction("Marche", InputActionType.Value, expectedControlType: "Vector2");
            action.AddBinding("<Gamepad>/leftStick");
            action.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            var marche = LegendesDesCommandes.Lignes(new[] { action }, reglagesDuTemps, Azerty).Single();
            Assert.That(marche.clavier, Is.EqualTo("flèches"));
            action.Dispose();
        }

        // ------------------------------- les phrases

        [Test]
        public void LesPhrasesDitesAuJoueurSontEcrites()
        {
            Assert.That(LegendesDesCommandes.PHRASE_DE_LA_ZONE, Does.Contain("zone").And.Contain("ennemi").And.Contain("pleine"));
            Assert.That(LegendesDesCommandes.PHRASE_HORS_DU_TEMPS, Does.Contain("rien n'est perdu"));
            Assert.That(LegendesDesCommandes.PHRASE_DE_LA_VIE, Does.Contain("carré").And.Contain("tombe"));
        }

        // Les phrases qui disent « anneau », sans égard à la casse.
        static List<string> PhrasesQuiParlentDeLAnneau(IEnumerable<string> phrases) =>
            phrases.Where(p => p.IndexOf("anneau", StringComparison.OrdinalIgnoreCase) >= 0).ToList();

        // L'anneau ne se montre qu'à la réussite : le joueur découvre le temps en jouant, aucune phrase de la page ne le lui
        // explique. Les phrases rendues pour les réglages livrés sont exactement cinq, et aucune ne dit « anneau ».
        [Test]
        public void AucunePhraseDeLaPageNeParleDeLAnneau()
        {
            var reglagesDuHeros = HerosTests.ReglageLivre();
            var couches = CouchesEnSceneTests.CouchesLivrees();
            try
            {
                var phrases = PanneauDesCommandes.PhrasesDuPanneau(reglagesDuHeros, couches).Select(p => p.texte).ToList();
                Assert.That(phrases, Has.Count.EqualTo(5), "la page ne dit pas exactement cinq phrases : la preuve ne prouve rien");
                Assert.That(phrases, Has.All.Not.Empty, "une phrase de la page est vide");
                Assert.That(PhrasesQuiParlentDeLAnneau(phrases), Is.Empty, "une phrase de la page parle de l'anneau");
            }
            finally
            {
                Object.DestroyImmediate(reglagesDuHeros);
                Object.DestroyImmediate(couches);
            }
        }

        [Test]
        public void LeControleDeLAnneauSaitEchouer()
        {
            const string ancienne = "L'anneau sous le héros bat sur le temps.";
            Assert.That(PhrasesQuiParlentDeLAnneau(new[] { ancienne }), Is.Not.Empty, "une phrase sur l'anneau passe : le contrôle ne sait pas échouer");
            Assert.That(PhrasesQuiParlentDeLAnneau(new[] { ancienne.ToUpperInvariant() }), Is.Not.Empty, "une phrase en capitales passe : le contrôle est sensible à la casse");
            Assert.That(PhrasesQuiParlentDeLAnneau(new[] { LegendesDesCommandes.PHRASE_DE_LA_ZONE }), Is.Empty, "une phrase sans anneau est vue fautive à tort");
        }

        [Test]
        public void LaPhraseDeLaVieDitQuUnCoupEteintDesCarresEtCeQuiArriveAuDernier()
        {
            Assert.That(LegendesDesCommandes.PHRASE_DE_LA_VIE, Does.StartWith("Vie").And.Contain("coup reçu").And.Contain("carrés").And.Contain("tombe").And.Contain("relance")
                .And.Not.Contain("un carré"));
        }

        // Les fautes de la phrase de la vie au regard des dégâts de chaque coup : elle ne dit « un carré » que si tous les
        // coups en éteignent un seul. Sans aucun dégât lu, la preuve ne prouve rien.
        public static List<string> FautesDeLaPhraseDeLaVie(string phrase, IReadOnlyCollection<int> degats)
        {
            var fautes = new List<string>();
            if (degats == null || degats.Count == 0)
            {
                fautes.Add("aucun dégât lu : la preuve ne prouve rien");
                return fautes;
            }
            if (phrase.Contains("un carré") && degats.Any(d => d != 1))
                fautes.Add("la phrase dit « un carré » alors que les dégâts sont " + string.Join(", ", degats));
            return fautes;
        }

        // Les dégâts d'un coup de chaque type d'ennemi du catalogue livré, puis de chaque attaque du boss.
        static List<int> DegatsLivres()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var degats = new List<int>();
            foreach (var type in catalogue.types) degats.Add(type.degatsDuCoup);
            foreach (var attaque in catalogue.boss.attaques) degats.Add(attaque.degatsDuCoup);
            return degats;
        }

        [Test]
        public void LaPhraseDeLaVieDitJusteLesDegatsLivres()
        {
            var degats = DegatsLivres();
            Assert.That(degats.Any(d => d != 1), Is.True, "tous les dégâts livrés valent 1 : la preuve ne prouve rien");
            Assert.That(FautesDeLaPhraseDeLaVie(LegendesDesCommandes.PHRASE_DE_LA_VIE, degats), Is.Empty,
                "la phrase de la vie ne dit pas les dégâts livrés (" + string.Join(", ", degats) + ")");
        }

        [Test]
        public void LeControleDeLaPhraseDeLaVieSaitEchouer()
        {
            const string ancienne = "Vie : un coup reçu éteint un carré. Au dernier, le héros tombe : un geste relance la run, la vie pleine.";
            Assert.That(FautesDeLaPhraseDeLaVie(ancienne, DegatsLivres()), Is.Not.Empty, "l'ancienne phrase passe avec les dégâts livrés : le contrôle ne sait pas échouer");
            Assert.That(FautesDeLaPhraseDeLaVie(LegendesDesCommandes.PHRASE_DE_LA_VIE, new List<int>()), Is.Not.Empty, "une liste vide passe : le contrôle ne sait pas échouer");
            Assert.That(FautesDeLaPhraseDeLaVie(LegendesDesCommandes.PHRASE_DE_LA_VIE, null), Is.Not.Empty, "une liste nulle passe : le contrôle ne sait pas échouer");
            Assert.That(FautesDeLaPhraseDeLaVie(ancienne, new List<int> { 1, 1, 1 }), Is.Empty, "avec des dégâts tous à 1, « un carré » est vu fautif à tort");
        }

        [Test]
        public void LaPhraseDuComboDitLesChiffresDesReglagesDesCouches()
        {
            var couches = CouchesEnSceneTests.CouchesLivrees();
            try
            {
                string combo = LegendesDesCommandes.PhraseDuCombo(couches);
                Assert.That(combo, Does.StartWith("Combo"));
                Assert.That(combo, Does.Contain("+1 par geste sur le temps"), "la phrase ne dit pas ce qui fait monter le combo");
                Assert.That(combo, Does.Contain("−" + couches.chuteSurUnCoup + " par coup reçu."), "la phrase ne dit pas ce qu'un coup reçu retire");
                Assert.That(combo, Does.Contain("Sans geste juste, les carrés à côté du combo s'éteignent, un par temps"), "la phrase ne nomme pas les carrés du combo");
                Assert.That(combo, Does.Contain("les " + couches.tempsAvantLErosion + " éteints, −" + couches.erosionParTemps + " par temps."),
                    "la phrase ne dit pas le nombre de carrés et l'érosion");
                Assert.That(combo, Does.Not.Contain("couche"), "la phrase du combo nomme une couche : le combo n'en ouvre aucune");
                Assert.That(combo, Does.Not.Contain("morceau"), "la phrase du combo parle du morceau : le combo ne le fait pas monter");
            }
            finally
            {
                Object.DestroyImmediate(couches);
            }
        }

        [Test]
        public void UnChiffreDuComboChangeDansLaDonneeChangeLaPhrase()
        {
            var couches = CouchesEnSceneTests.CouchesLivrees();
            try
            {
                string avant = LegendesDesCommandes.PhraseDuCombo(couches);
                couches.chuteSurUnCoup += 3;
                couches.tempsAvantLErosion += 2;
                couches.erosionParTemps += 2;
                string apres = LegendesDesCommandes.PhraseDuCombo(couches);
                Assert.That(apres, Is.Not.EqualTo(avant));
                Assert.That(apres, Does.Contain("−" + couches.chuteSurUnCoup + " par coup reçu."));
                Assert.That(apres, Does.Contain("les " + couches.tempsAvantLErosion + " éteints, −" + couches.erosionParTemps + " par temps."));
            }
            finally
            {
                Object.DestroyImmediate(couches);
            }
        }

        [Test]
        public void LaPhraseDuComboNeNommeAucuneCoucheQuelsQueSoientLesSeuils()
        {
            var couches = CouchesEnSceneTests.CouchesLivrees();
            try
            {
                string livree = LegendesDesCommandes.PhraseDuCombo(couches);
                Assert.That(livree, Does.Not.Contain("couche"), "la phrase livrée nomme une couche");
                Assert.That(couches.seuils, Has.Length.GreaterThan(1), "les réglages livrés n'ont qu'un seuil : le test ne prouve rien");

                var livres = couches.seuils;
                // Des seuils plus bas, plus hauts, plus nombreux ou moins nombreux, et l'intensité plus haute : la phrase ne bouge pas.
                var autres = new[]
                {
                    new[] { 0 },
                    new[] { 0, 1 },
                    couches.seuils.Select(s => s == 0 ? 0 : s + 5).ToArray(),
                    couches.seuils.Concat(new[] { couches.seuils[couches.seuils.Length - 1] + 7 }).ToArray(),
                };
                foreach (var seuils in autres)
                {
                    Assert.That(seuils, Is.Not.EqualTo(livres), "des seuils identiques aux livrés : le test ne prouve rien");
                    couches.seuils = seuils;
                    couches.intensiteMaximale = seuils[seuils.Length - 1] + 20;
                    string phrase = LegendesDesCommandes.PhraseDuCombo(couches);
                    Assert.That(phrase, Is.EqualTo(livree), "des seuils de " + string.Join(", ", seuils) + " changent la phrase du combo");
                    Assert.That(phrase, Does.Not.Contain("couche"));
                }
            }
            finally
            {
                Object.DestroyImmediate(couches);
            }
        }

        [Test]
        public void SansLesReglagesDesCouchesLaPhraseDuComboEchoue()
        {
            Assert.That(() => LegendesDesCommandes.PhraseDuCombo(null), Throws.InvalidOperationException.With.Message.Contains("couches"));
        }

        // ------------------------------- la disposition du joueur

        [Test]
        public void LaDispositionDuJoueurDonneUnNomOuRienSiAucunClavierNExiste()
        {
            string nom = LegendesDesCommandes.NomDeLaToucheDuJoueur("w");
            if (Keyboard.current == null) Assert.That(nom, Is.Null, "aucun clavier, et pourtant un nom : " + nom);
            else Assert.That(nom, Is.Not.Empty, "un clavier existe et la touche w n'a pas de nom");
        }
    }
}
