using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine.InputSystem;

namespace Larsen.Tests
{
    // Les liens de chaque action du héros : chacune se joue à la manette comme au clavier-souris, et la manette
    // promise au joueur est celle qu'il trouve. Les liens se lisent sans activer les actions. Ceux du banc de réglage
    // ne servent ni au combat, ni à la pause au clavier, ni à deux de ses propres actions ; un lien du banc posé sur le
    // combat est vu.
    public class EntreesTests
    {
        static readonly string[] ACTIONS_DU_COMBAT = { "Marche", "Attaque", "Dash", "Parade", "Speciale", "Ultime", "Equiper" };

        EntreesDuHeros entrees;
        EntreesDuBanc banc;
        EntreesDuTemps pause;

        [SetUp]
        public void Preparer()
        {
            entrees = new EntreesDuHeros();
            banc = new EntreesDuBanc();
            pause = new EntreesDuTemps();
        }

        [TearDown]
        public void Ranger()
        {
            entrees.Dispose();
            banc.Dispose();
            pause.Dispose();
        }

        // Les chemins de toutes les liaisons des actions données, les parties de composite comprises.
        static List<string> CheminsDe(IEnumerable<InputAction> actions) => actions.SelectMany(a => a.bindings).Select(lien => lien.path).ToList();

        InputAction Action(string nom)
        {
            switch (nom)
            {
                case "Marche": return entrees.Marche;
                case "Attaque": return entrees.Attaque;
                case "Dash": return entrees.Dash;
                case "Parade": return entrees.Parade;
                case "Speciale": return entrees.Speciale;
                case "Ultime": return entrees.Ultime;
                case "Equiper": return entrees.Equiper;
            }
            throw new AssertionException("action inconnue : " + nom);
        }

        // Tous les chemins de l'action, les parties de composite comprises.
        string[] Chemins(string nom) => Action(nom).bindings.Select(lien => lien.path).ToArray();

        [TestCase("Marche")]
        [TestCase("Attaque")]
        [TestCase("Dash")]
        [TestCase("Parade")]
        [TestCase("Speciale")]
        [TestCase("Ultime")]
        [TestCase("Equiper")]
        public void ChaqueActionSeJoueALaManette(string nom)
        {
            Assert.That(Chemins(nom).Any(c => c.StartsWith("<Gamepad>")), Is.True,
                "l'action " + nom + " n'a aucun lien de manette : " + string.Join(", ", Chemins(nom)));
        }

        [TestCase("Marche")]
        [TestCase("Attaque")]
        [TestCase("Dash")]
        [TestCase("Parade")]
        [TestCase("Speciale")]
        [TestCase("Ultime")]
        [TestCase("Equiper")]
        public void ChaqueActionSeJoueAuClavierOuALaSouris(string nom)
        {
            Assert.That(Chemins(nom).Any(c => c.StartsWith("<Keyboard>") || c.StartsWith("<Mouse>")), Is.True,
                "l'action " + nom + " n'a aucun lien de clavier ni de souris : " + string.Join(", ", Chemins(nom)));
        }

        [Test]
        public void LaManettePromiseAuJoueurEstCelleDesLiens()
        {
            Assert.That(Chemins("Attaque"), Does.Contain("<Gamepad>/buttonWest"), "l'attaque est au bouton ouest");
            Assert.That(Chemins("Attaque"), Does.Contain("<Mouse>/leftButton"), "l'attaque est au clic gauche");
            Assert.That(Chemins("Dash"), Does.Contain("<Gamepad>/buttonSouth"), "le dash est au bouton sud");
            Assert.That(Chemins("Dash"), Does.Contain("<Keyboard>/space"), "le dash est à la barre d'espace");
            Assert.That(Chemins("Parade"), Does.Contain("<Gamepad>/leftShoulder"), "la parade est au bouton de tranche gauche");
            Assert.That(Chemins("Parade"), Does.Contain("<Mouse>/rightButton"), "la parade est au clic droit");
            Assert.That(Chemins("Marche"), Does.Contain("<Gamepad>/leftStick"), "la marche est au stick gauche");
            Assert.That(Chemins("Speciale"), Does.Contain("<Gamepad>/buttonNorth"), "la spéciale est au bouton nord");
            Assert.That(Chemins("Speciale"), Does.Contain("<Keyboard>/e"), "la spéciale est à la touche E");
            Assert.That(Chemins("Ultime"), Does.Contain("<Gamepad>/rightShoulder"), "l'ultime est au bouton de tranche droit");
            Assert.That(Chemins("Ultime"), Does.Contain("<Keyboard>/r"), "l'ultime est à la touche R");
            Assert.That(Chemins("Equiper"), Is.EquivalentTo(new[] { "<Gamepad>/buttonEast", "<Keyboard>/f" }), "équiper est au bouton de droite et à la touche F, et à eux seuls");
        }

        // Les cinq actions et le bouton d'équipement tombent sous des doigts différents : aucun bouton de la manette, aucune
        // touche, ne sert à deux d'entre eux, ni à l'un d'eux et à la marche.
        [Test]
        public void AucuneLiaisonNeSertADeuxActions()
        {
            var tous = new[] { "Marche", "Attaque", "Dash", "Parade", "Speciale", "Ultime", "Equiper" }.SelectMany(Chemins).Where(c => c.StartsWith("<")).ToList();
            Assert.That(tous, Is.Not.Empty);
            Assert.That(tous.GroupBy(c => c).Where(g => g.Count() > 1).Select(g => g.Key), Is.Empty, "une liaison sert à deux actions");
        }

        // Le bouton d'équipement ne prend aucune liaison des cinq actions ni de la marche : le presser ne fait aucun geste.
        // Une liaison partagée est vue.
        [Test]
        public void AucuneLiaisonDEquiperNeSertAUneActionDuCombat()
        {
            var combat = new[] { "Marche", "Attaque", "Dash", "Parade", "Speciale", "Ultime" }.SelectMany(Chemins).ToList();
            Assert.That(Chemins("Equiper"), Is.Not.Empty);
            Assert.That(Chemins("Equiper").Intersect(combat), Is.Empty, "une liaison d'équiper sert aussi au combat");

            entrees.Equiper.ApplyBindingOverride(0, "<Gamepad>/buttonSouth");
            var effectifs = entrees.Equiper.bindings.Select(lien => lien.effectivePath);
            Assert.That(effectifs.Intersect(combat), Is.Not.Empty, "un bouton d'équipement posé sur le dash n'est pas vu : le contrôle ne sait pas échouer");
        }

        // Aucune liaison du banc ne sert au héros : l'ouvrir, choisir, changer, rejouer ou écrire ne fait aucun geste du combat.
        [Test]
        public void AucuneLiaisonDuBancNeSertAuCombat()
        {
            var duBanc = CheminsDe(banc.Actions);
            var combat = ACTIONS_DU_COMBAT.SelectMany(Chemins).ToList();
            Assert.That(duBanc, Is.Not.Empty, "le banc n'a aucune liaison : le contrôle ne prouve rien");
            Assert.That(combat, Is.Not.Empty);
            Assert.That(duBanc.Intersect(combat, StringComparer.OrdinalIgnoreCase), Is.Empty, "une liaison du banc sert aussi au combat");
        }

        // Les touches du banc ne sont à aucune action de la pause : ouvrir le banc ne fait pas ouvrir la pause.
        [Test]
        public void AucuneToucheDeClavierDuBancNeSertALaPause()
        {
            var touches = CheminsDe(banc.Actions).Where(c => c.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase)).ToList();
            var dePause = CheminsDe(pause.Actions);
            Assert.That(touches, Is.Not.Empty, "le banc n'a aucune touche de clavier : le contrôle ne prouve rien");
            Assert.That(dePause, Is.Not.Empty);
            Assert.That(touches.Intersect(dePause, StringComparer.OrdinalIgnoreCase), Is.Empty, "une touche du banc sert aussi à la pause");
        }

        // Dans le banc, aucun bouton ni aucune touche ne sert à deux actions.
        [Test]
        public void DansLeBancAucuneLiaisonNeSertADeuxActions()
        {
            var tous = CheminsDe(banc.Actions).Where(c => c.StartsWith("<")).ToList();
            Assert.That(tous, Is.Not.Empty);
            Assert.That(tous.GroupBy(c => c, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key), Is.Empty, "une liaison du banc sert à deux actions");
        }

        // Une liaison du banc posée sur le dash est vue : le contrôle sait échouer.
        [Test]
        public void UneLiaisonDuBancPoseeSurLeDashEstVue()
        {
            var combat = ACTIONS_DU_COMBAT.SelectMany(Chemins).ToList();
            banc.Ouvrir.ApplyBindingOverride(0, "<Gamepad>/buttonSouth");
            var effectifs = banc.Actions.SelectMany(a => a.bindings).Select(lien => lien.effectivePath);
            Assert.That(effectifs.Intersect(combat, StringComparer.OrdinalIgnoreCase), Is.Not.Empty, "un bouton du banc posé sur le dash n'est pas vu : le contrôle ne sait pas échouer");
        }
    }
}
