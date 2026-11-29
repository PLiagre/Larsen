using System.Linq;
using NUnit.Framework;
using UnityEngine.InputSystem;

namespace Larsen.Tests
{
    // Les liens de chaque action du héros : chacune se joue à la manette comme au clavier-souris, et la manette
    // promise au joueur est celle qu'il trouve. Les liens se lisent sans activer les actions.
    public class EntreesTests
    {
        EntreesDuHeros entrees;

        [SetUp]
        public void Preparer() => entrees = new EntreesDuHeros();

        [TearDown]
        public void Ranger() => entrees.Dispose();

        InputAction Action(string nom)
        {
            switch (nom)
            {
                case "Marche": return entrees.Marche;
                case "Attaque": return entrees.Attaque;
                case "Dash": return entrees.Dash;
                case "Parade": return entrees.Parade;
            }
            throw new AssertionException("action inconnue : " + nom);
        }

        // Tous les chemins de l'action, les parties de composite comprises.
        string[] Chemins(string nom) => Action(nom).bindings.Select(lien => lien.path).ToArray();

        [TestCase("Marche")]
        [TestCase("Attaque")]
        [TestCase("Dash")]
        [TestCase("Parade")]
        public void ChaqueActionSeJoueALaManette(string nom)
        {
            Assert.That(Chemins(nom).Any(c => c.StartsWith("<Gamepad>")), Is.True,
                "l'action " + nom + " n'a aucun lien de manette : " + string.Join(", ", Chemins(nom)));
        }

        [TestCase("Marche")]
        [TestCase("Attaque")]
        [TestCase("Dash")]
        [TestCase("Parade")]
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
        }
    }
}
