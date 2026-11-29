using System.Linq;
using NUnit.Framework;
using UnityEngine.InputSystem;

namespace Larsen.Tests
{
    // Les liens de chaque action de l'écran du temps : chacune se joue à la manette comme au clavier, et les touches
    // promises au joueur sont celles des liens. Les liens se lisent sans activer les actions.
    public class EntreesDuTempsTests
    {
        EntreesDuTemps entrees;

        [SetUp]
        public void Preparer() => entrees = new EntreesDuTemps();

        [TearDown]
        public void Ranger() => entrees.Dispose();

        InputAction Action(string nom)
        {
            switch (nom)
            {
                case "Ouvrir": return entrees.Ouvrir;
                case "Monter": return entrees.Monter;
                case "Descendre": return entrees.Descendre;
                case "Gauche": return entrees.Gauche;
                case "Droite": return entrees.Droite;
                case "Valider": return entrees.Valider;
            }
            throw new AssertionException("action inconnue : " + nom);
        }

        string[] Chemins(string nom) => Action(nom).bindings.Select(lien => lien.path).ToArray();

        [TestCase("Ouvrir")]
        [TestCase("Monter")]
        [TestCase("Descendre")]
        [TestCase("Gauche")]
        [TestCase("Droite")]
        [TestCase("Valider")]
        public void ChaqueActionSeJoueALaManetteEtAuClavier(string nom)
        {
            var chemins = Chemins(nom);
            Assert.That(Action(nom).type, Is.EqualTo(InputActionType.Button), "l'action " + nom + " n'est pas un bouton");
            Assert.That(chemins.Any(c => c.StartsWith("<Gamepad>")), Is.True,
                "l'action " + nom + " n'a aucun lien de manette : " + string.Join(", ", chemins));
            Assert.That(chemins.Any(c => c.StartsWith("<Keyboard>")), Is.True,
                "l'action " + nom + " n'a aucun lien de clavier : " + string.Join(", ", chemins));
        }

        [TestCase("Ouvrir", "<Gamepad>/start", "<Keyboard>/escape")]
        [TestCase("Monter", "<Gamepad>/dpad/up", "<Keyboard>/upArrow")]
        [TestCase("Descendre", "<Gamepad>/dpad/down", "<Keyboard>/downArrow")]
        [TestCase("Gauche", "<Gamepad>/dpad/left", "<Keyboard>/leftArrow")]
        [TestCase("Droite", "<Gamepad>/dpad/right", "<Keyboard>/rightArrow")]
        [TestCase("Valider", "<Gamepad>/buttonSouth", "<Keyboard>/space")]
        public void LesTouchesPromisesAuJoueurSontCellesDesLiens(string nom, string manette, string clavier)
        {
            Assert.That(Chemins(nom), Is.EquivalentTo(new[] { manette, clavier }), "les liens de l'action " + nom);
        }

        [Test]
        public void ActiverEtCouperChangentLEtatDeToutesLesActions()
        {
            var noms = new[] { "Ouvrir", "Monter", "Descendre", "Gauche", "Droite", "Valider" };
            entrees.Activer();
            foreach (var nom in noms) Assert.That(Action(nom).enabled, Is.True, nom + " devrait être active");
            entrees.Couper();
            foreach (var nom in noms) Assert.That(Action(nom).enabled, Is.False, nom + " devrait être coupée");
        }
    }
}
