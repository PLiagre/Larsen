using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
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

        // ------------------------------- les rangées du panneau en icônes

        List<RangeeDuPanneau> Rangees(FamilleDAppareil famille, int coups = 3) => LegendesDesCommandes.Rangees(heros, temps, coups, famille, Azerty, DessinsLivres().Connait);

        // Les dessins livrés des icônes, lus une fois par test.
        DessinDesIcones dessins;
        DessinDesIcones DessinsLivres()
        {
            if (dessins != null) return dessins;
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(reglages, Is.Not.Null, "les réglages du héros ne sont pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(reglages.dessinsDesIcones, Is.Not.Null, "les réglages du héros n'ont pas les dessins des icônes");
            return dessins = DessinDesIcones.Lire(reglages.dessinsDesIcones.text);
        }

        [TearDown]
        public void RangerLesDessins()
        {
            dessins?.Detruire();
            dessins = null;
        }

        static IconeDuPanneau BoutonDe(List<RangeeDuPanneau> rangees, string action) => rangees.SelectMany(r => r.boutons).First(b => b.action == action);

        // Rouge d'abord : autant d'appuis d'attaque que la suite a de coups, puis ses coups ; le dash puis l'attaque, puis le
        // coup de dash ; la parade, la spéciale, l'ultime ; puis marcher, dasher, équiper, la pause, chacun son bouton puis
        // son pictogramme. Chaque action du héros a sa rangée.
        [Test]
        public void LesRangeesVontDeLaSuiteALaPauseEtChaqueActionASaRangee()
        {
            var rangees = Rangees(FamilleDAppareil.Lettres);
            Assert.That(rangees.Select(r => r.nom), Is.EqualTo(new[] { "suite", "coup-de-dash", "parade", "speciale", "ultime", "marcher", "dasher", "equiper", "pause" }));
            Assert.That(rangees[0].boutons.Select(b => b.action), Is.EqualTo(new[] { "Attaque", "Attaque", "Attaque" }));
            Assert.That(rangees[0].coups.Select(c => c.dessin), Is.EqualTo(new[] { "coup-1", "coup-2", "coup-3" }));
            Assert.That(rangees[1].boutons.Select(b => b.action), Is.EqualTo(new[] { "Dash", "Attaque" }));
            Assert.That(rangees[1].coups.Single().coup, Is.EqualTo(LegendesDesCommandes.COUP_DE_DASH));
            Assert.That(rangees.Skip(5).Select(r => r.boutons.Single().action), Is.EqualTo(new[] { "Marche", "Dash", "Equiper", "Ouvrir" }));
            Assert.That(rangees.Skip(5).Select(r => r.coups.Single().coup), Has.All.Null, "marcher, dasher, équiper ou la pause s'allumeraient comme un coup");
            var montrees = rangees.SelectMany(r => r.boutons).Select(b => b.action).Distinct();
            Assert.That(montrees, Is.SupersetOf(LegendesDesCommandes.ActionsPubliques(heros).Select(a => a.name)), "une action du héros n'a pas de rangée");
        }

        // Une arme qui n'enchaîne pas (un seul coup) montre un seul appui et un seul coup, entier comme replié.
        [Test]
        public void UneArmeQuiNEnchainePasMontreUnSeulCoup()
        {
            var rangees = Rangees(FamilleDAppareil.Lettres, 1);
            Assert.That(rangees[0].boutons, Has.Count.EqualTo(1));
            Assert.That(rangees[0].coups.Select(c => c.coup), Is.EqualTo(new[] { "coup-1" }));
            var repliee = LegendesDesCommandes.RangeeRepliee(heros, temps, 1, FamilleDAppareil.Lettres, Azerty, DessinsLivres().Connait);
            Assert.That(repliee.Where(i => i.coup != null).Select(i => i.coup), Is.EqualTo(new[] { "coup-1", "coup-de-dash", "parade", "speciale", "ultime" }));
            Assert.That(repliee.Last().action, Is.EqualTo("Ouvrir"));
            Assert.Throws<InvalidOperationException>(() => Rangees(FamilleDAppareil.Lettres, 0), "une suite sans coup donne une rangée vide");
        }

        // Un bouton se lit dans les liaisons de la famille : la lettre et sa partie allumée sur une manette à lettres, la forme
        // sur une PlayStation, la touche et son nom dans la disposition du joueur, ou la souris et son bouton.
        [Test]
        public void LesBoutonsSeLisentDansLesLiaisonsDeLaFamille()
        {
            var lettres = Rangees(FamilleDAppareil.Lettres);
            Assert.That(BoutonDe(lettres, "Attaque"), Is.EqualTo(new IconeDuPanneau("Attaque", "losange", "ouest", "X", null, null)));
            Assert.That(BoutonDe(lettres, "Dash"), Is.EqualTo(new IconeDuPanneau("Dash", "losange", "sud", "A", null, null)));
            Assert.That(BoutonDe(lettres, "Parade"), Is.EqualTo(new IconeDuPanneau("Parade", "tranche", "presse", "LB", null, null)));
            Assert.That(BoutonDe(lettres, "Speciale").signe, Is.EqualTo("Y"));
            Assert.That(BoutonDe(lettres, "Ultime").signe, Is.EqualTo("RB"));
            Assert.That(BoutonDe(lettres, "Equiper").signe, Is.EqualTo("B"));
            Assert.That(BoutonDe(lettres, "Marche").dessin, Is.EqualTo("stick"));
            Assert.That(BoutonDe(lettres, "Ouvrir"), Is.EqualTo(new IconeDuPanneau("Ouvrir", "menu", "presse", "Start", null, null)));

            var formes = Rangees(FamilleDAppareil.PlayStation);
            Assert.That(BoutonDe(formes, "Attaque"), Is.EqualTo(new IconeDuPanneau("Attaque", "losange", "ouest", null, "forme-carre", null)));
            Assert.That(BoutonDe(formes, "Dash").forme, Is.EqualTo("forme-croix"));
            Assert.That(BoutonDe(formes, "Speciale").forme, Is.EqualTo("forme-triangle"));
            Assert.That(BoutonDe(formes, "Equiper").forme, Is.EqualTo("forme-rond"));
            Assert.That(BoutonDe(formes, "Parade").signe, Is.EqualTo("L1"));
            Assert.That(BoutonDe(formes, "Ultime").signe, Is.EqualTo("R1"));

            var clavier = Rangees(FamilleDAppareil.Clavier);
            Assert.That(BoutonDe(clavier, "Attaque"), Is.EqualTo(new IconeDuPanneau("Attaque", "souris", "gauche", null, null, null)));
            Assert.That(BoutonDe(clavier, "Parade").allume, Is.EqualTo("droite"));
            Assert.That(BoutonDe(clavier, "Dash"), Is.EqualTo(new IconeDuPanneau("Dash", "touche", null, "Espace", null, null)));
            Assert.That(BoutonDe(clavier, "Marche").signe, Is.EqualTo("ZQSD"), "sur un AZERTY, marcher n'est pas ZQSD");
            Assert.That(BoutonDe(clavier, "Ouvrir").signe, Is.EqualTo("Échap"));
            Assert.That(LegendesDesCommandes.Rangees(heros, temps, 3, FamilleDAppareil.Clavier, Qwerty).SelectMany(r => r.boutons).First(b => b.action == "Marche").signe, Is.EqualTo("WASD"));
        }

        // Rouge d'abord : changer une liaison change son icône, et rien d'autre ; le reste du panneau ne bouge pas.
        [Test]
        public void ChangerUneLiaisonChangeSonIconeSansToucherAuPanneau()
        {
            var avant = Rangees(FamilleDAppareil.Lettres);
            heros.Parade.ApplyBindingOverride(heros.Parade.bindings.ToList().FindIndex(l => l.path == "<Gamepad>/leftShoulder"), "<Gamepad>/rightTrigger");
            var apres = Rangees(FamilleDAppareil.Lettres);
            Assert.That(BoutonDe(apres, "Parade"), Is.EqualTo(new IconeDuPanneau("Parade", "gachette", "presse", "RT", null, null)), "la parade ne suit pas sa liaison");
            Assert.That(apres.Select(r => r.nom), Is.EqualTo(avant.Select(r => r.nom)));
            for (int i = 0; i < avant.Count; i++)
            {
                if (avant[i].nom == "parade") continue;
                Assert.That(apres[i].boutons, Is.EqualTo(avant[i].boutons), "la rangée « " + avant[i].nom + " » a changé avec la liaison de la parade");
                Assert.That(apres[i].coups, Is.EqualTo(avant[i].coups));
            }
        }

        // Une action sans icône est une erreur, jamais une case vide : une action ajoutée aux entrées sans rangée, une liaison
        // sans dessin, une action sans liaison de la famille, un dessin manquant.
        [Test]
        public void UneActionSansIconeEchoue()
        {
            heros.Parade.ApplyBindingOverride(heros.Parade.bindings.ToList().FindIndex(l => l.path == "<Gamepad>/leftShoulder"), "<Gamepad>/rightStickPress");
            var liaison = Assert.Throws<InvalidOperationException>(() => Rangees(FamilleDAppareil.Lettres));
            Assert.That(liaison.Message, Does.Contain("Parade").And.Contain("rightStickPress").And.Contain("icône"));
            heros.Parade.RemoveAllBindingOverrides();

            var sansManette = ActionDEssai("Marche", null, "<Keyboard>/w");
            var aucune = Assert.Throws<InvalidOperationException>(() => LegendesDesCommandes.Bouton(sansManette, FamilleDAppareil.Lettres, Azerty));
            Assert.That(aucune.Message, Does.Contain("Marche").And.Contain("manette"));
            sansManette.Dispose();

            var manquant = Assert.Throws<InvalidOperationException>(() => LegendesDesCommandes.Rangees(heros, temps, 3, FamilleDAppareil.Lettres, Azerty, nom => nom != "parade"));
            Assert.That(manquant.Message, Does.Contain("parade").And.Contain("dessinée"));
            var sansCoup = Assert.Throws<InvalidOperationException>(() => LegendesDesCommandes.Rangees(heros, temps, 4, FamilleDAppareil.Lettres, Azerty, DessinsLivres().Connait));
            Assert.That(sansCoup.Message, Does.Contain("coup-4"), "un quatrième coup sans pictogramme passe");
        }

        // Une action ajoutée aux entrées du héros, lue par réflexion, sans rangée, échoue en se nommant.
        [Test]
        public void UneActionAjouteeSansRangeeEchoue()
        {
            var entrees = new EntreesDEssai();
            Assert.That(LegendesDesCommandes.ActionsPubliques(entrees).Select(a => a.name), Does.Contain("Saut"));
            Assert.That(typeof(EntreesDuHeros).GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => f.FieldType == typeof(InputAction)).Select(f => ((InputAction)f.GetValue(heros)).name),
                Is.EquivalentTo(new[] { "Marche", "Attaque", "Dash", "Parade", "Speciale", "Ultime", "Equiper" }),
                "les actions du héros ont changé : une action nouvelle doit avoir sa rangée, et ce test aussi");
            var dessinsLivres = DessinsLivres();
            Assert.That(new[] { "marcher", "dasher", "equiper", "pause", "coup-1", "coup-2", "coup-3", "coup-de-dash", "parade", "speciale", "ultime", "puis" }, Has.All.Matches<string>(dessinsLivres.Connait),
                "un pictogramme n'est pas dessiné");
        }

        // ------------------------------- les dessins

        // Chaque dessin dont le panneau se sert existe ; les formes d'une PlayStation, les quatre parties du losange et les
        // trois boutons de la souris ont leur étiquette.
        [Test]
        public void LesDessinsLivresSeLisentEtPortentLeursEtiquettes()
        {
            var lus = DessinsLivres();
            foreach (var nom in new[] { "losange", "tranche", "gachette", "stick", "menu", "touche", "souris", "forme-triangle", "forme-rond", "forme-carre", "forme-croix" })
                Assert.That(lus.Connait(nom), Is.True, "le dessin « " + nom + " » manque");
            foreach (var etiquette in new[] { "nord", "est", "sud", "ouest" }) Assert.That(lus.Boite("losange", etiquette), Is.Not.Null, "le losange n'a pas « " + etiquette + " »");
            foreach (var etiquette in new[] { "gauche", "droite", "milieu" }) Assert.That(lus.Boite("souris", etiquette), Is.Not.Null, "la souris n'a pas « " + etiquette + " »");
            Assert.That(lus.Boite("touche", "signe"), Is.Not.Null, "la touche n'a pas où poser son nom");
            Assert.That(lus.Boite("losange", "rien"), Is.Null);
        }

        // Rouge d'abord : un dessin se trace à la résolution demandée, la partie allumée de la couleur allumée et le reste de
        // la couleur du dessin ; hors des formes, rien ; un texte qui ne se lit pas est refusé en nommant sa ligne.
        [Test]
        public void UnDessinSeTraceEtUnTexteFautifEstRefuse()
        {
            var dessin = DessinDesIcones.Lire("dessin essai\npave 0 0 0.5 1 0 @allume\npave 0.5 0 0.5 0.5 0\n");
            try
            {
                var texture = dessin.Texture("essai", 8, Color.blue, "allume", Color.white);
                Assert.That(texture.width, Is.EqualTo(8));
                Assert.That(texture.GetPixel(1, 6), Is.EqualTo(Color.white), "la partie allumée n'est pas de la couleur allumée");
                Assert.That(texture.GetPixel(6, 1), Is.EqualTo(Color.blue), "la partie éteinte n'est pas de la couleur du dessin");
                Assert.That(texture.GetPixel(6, 6).a, Is.EqualTo(0), "hors des formes, l'icône n'est pas transparente");
                Assert.That(dessin.Texture("essai", 8, Color.blue, "allume", Color.white), Is.SameAs(texture), "le dessin est tracé deux fois");
                var eteinte = dessin.Texture("essai", 8, Color.blue);
                Assert.That(eteinte.GetPixel(1, 6), Is.EqualTo(Color.blue), "sans étiquette allumée, la partie s'allume quand même");
            }
            finally
            {
                dessin.Detruire();
            }
            foreach (var (texte, ligne) in new[]
            {
                ("dessin a\nspirale 0 0 1\n", "ligne 2"),
                ("dessin a\ndisque 0 0\n", "ligne 2"),
                ("dessin a\ndisque 0 0 x\n", "ligne 2"),
                ("disque 0 0 1\n", "ligne 1"),
                ("dessin a\ndisque 0 0 1\ndessin a\ndisque 0 0 1\n", "ligne 3"),
                ("dessin a\nforme 0 0 1 1 2 2\n", "ligne 2"),
                ("dessin a\ndessin b\ndisque 0 0 1\n", "ligne 2"),
            })
            {
                var erreur = Assert.Throws<FormatException>(() => DessinDesIcones.Lire(texte), "le texte « " + texte.Replace("\n", " / ") + " » passe");
                Assert.That(erreur.Message, Does.Contain(ligne), "l'erreur ne nomme pas la ligne fautive : " + erreur.Message);
            }
            Assert.Throws<FormatException>(() => DessinDesIcones.Lire(""));
            Assert.Throws<FormatException>(() => DessinDesIcones.Lire("dessin vide\n"));
        }

        // ------------------------------- l'appareil du joueur

        // Le dernier appareil qui a donné une entrée choisit les boutons : une DualShock donne ses formes, une manette à
        // lettres ses lettres, une touche ou un clic le clavier ; une manette qui ne fait que bruire ne change rien. Avant
        // toute entrée, la manette branchée, sinon le clavier.
        public class LAppareilDuJoueur : InputTestFixture
        {
            Keyboard clavier;
            Mouse souris;

            public override void Setup()
            {
                base.Setup();
                AppareilDuJoueur.Remettre();
                clavier = InputSystem.AddDevice<Keyboard>();
                souris = InputSystem.AddDevice<Mouse>();
                AppareilDuJoueur.Ecouter();
            }

            public override void TearDown()
            {
                AppareilDuJoueur.Remettre();
                base.TearDown();
            }

            [Test]
            public void SansManetteLeClavierEtUneManetteBrancheeLaPrend()
            {
                Assert.That(AppareilDuJoueur.Famille, Is.EqualTo(FamilleDAppareil.Clavier), "sans manette, les boutons ne sont pas ceux du clavier");
                var manette = InputSystem.AddDevice<Gamepad>();
                manette.MakeCurrent();
                Assert.That(AppareilDuJoueur.Famille, Is.EqualTo(FamilleDAppareil.Lettres), "une manette branchée avant toute entrée ne prend pas la main");
            }

            [Test]
            public void UneDualShockDonneSesFormes()
            {
                var dualShock = InputSystem.AddDevice<DualShock4GamepadHID>();
                Press(dualShock.buttonSouth);
                Release(dualShock.buttonSouth);
                Assert.That(AppareilDuJoueur.Dernier, Is.SameAs(dualShock));
                Assert.That(AppareilDuJoueur.Famille, Is.EqualTo(FamilleDAppareil.PlayStation), "une DualShock ne donne pas ses formes");
                using (var heros = new EntreesDuHeros())
                using (var temps = new EntreesDuTemps())
                {
                    var rangees = LegendesDesCommandes.Rangees(heros, temps, 3, AppareilDuJoueur.Famille, touche => touche);
                    var attaque = rangees.SelectMany(r => r.boutons).First(b => b.action == "Attaque");
                    Assert.That(attaque.forme, Is.EqualTo("forme-carre"));
                    Assert.That(attaque.signe, Is.Null, "une DualShock porte une lettre");
                }
            }

            [Test]
            public void LeDernierAppareilUtiliseChangeLesBoutons()
            {
                var manette = InputSystem.AddDevice<Gamepad>();
                Press(manette.buttonWest);
                Release(manette.buttonWest);
                Assert.That(AppareilDuJoueur.Famille, Is.EqualTo(FamilleDAppareil.Lettres), "un bouton de manette ne donne pas ses lettres");
                Press(clavier.spaceKey);
                Release(clavier.spaceKey);
                Assert.That(AppareilDuJoueur.Famille, Is.EqualTo(FamilleDAppareil.Clavier), "une touche ne donne pas le clavier");
                Press(manette.leftShoulder);
                Release(manette.leftShoulder);
                Assert.That(AppareilDuJoueur.Famille, Is.EqualTo(FamilleDAppareil.Lettres), "la manette reprise ne rend pas ses lettres");
                Press(souris.rightButton);
                Release(souris.rightButton);
                Assert.That(AppareilDuJoueur.Famille, Is.EqualTo(FamilleDAppareil.Clavier), "un clic ne donne pas le clavier");
            }

            [Test]
            public void UneManetteQuiBruitOuUneSourisQuiBougeNeChangeRien()
            {
                var manette = InputSystem.AddDevice<Gamepad>();
                Press(clavier.spaceKey);
                Release(clavier.spaceKey);
                Assert.That(AppareilDuJoueur.Famille, Is.EqualTo(FamilleDAppareil.Clavier));
                Set(manette.leftStick, new UnityEngine.Vector2(0.1f, 0));
                Move(souris.position, new UnityEngine.Vector2(300, 200));
                Assert.That(AppareilDuJoueur.Famille, Is.EqualTo(FamilleDAppareil.Clavier), "un stick à peine poussé ou la souris qui bouge prend la main");
                Set(manette.leftStick, new UnityEngine.Vector2(1, 0));
                Assert.That(AppareilDuJoueur.Famille, Is.EqualTo(FamilleDAppareil.Lettres), "un stick poussé à fond ne prend pas la main");
            }

            // Le panneau montré prend les boutons du dernier appareil : une touche pressée change ses boutons.
            [Test]
            public void LePanneauMontrePrendLesBoutonsDuDernierAppareil()
            {
                var manette = InputSystem.AddDevice<Gamepad>();
                Press(manette.buttonSouth);
                Release(manette.buttonSouth);
                var reglages = HerosTests.ReglageLivre();
                var objet = new GameObject("Héros d'essai");
                var panneauObjet = new GameObject("Panneau d'essai");
                try
                {
                    var controle = objet.AddComponent<ControleDuHeros>();
                    controle.reglages = reglages;
                    var panneau = panneauObjet.AddComponent<PanneauDesCommandes>();
                    panneau.heros = controle;
                    panneau.NomDeLaTouche = touche => touche.ToUpperInvariant();
                    panneau.Fabriquer();
                    Assert.That(panneau.FamilleDerivee, Is.EqualTo(FamilleDAppareil.Lettres));
                    Press(clavier.escapeKey);
                    Release(clavier.escapeKey);
                    panneau.Actualiser();
                    Assert.That(panneau.FamilleDerivee, Is.EqualTo(FamilleDAppareil.Clavier), "une touche pressée ne change pas les boutons du panneau montré");
                    Assert.That(panneau.Icones.First(i => i.donnee.action == "Dash").signe.text, Is.EqualTo("Espace"));
                }
                finally
                {
                    Object.DestroyImmediate(panneauObjet);
                    Object.DestroyImmediate(objet);
                    Object.DestroyImmediate(reglages);
                }
            }
        }    }
}
