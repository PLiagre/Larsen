using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Larsen.Tests
{
    // Les entrées de la pause, jouées par un clavier, une souris et une manette simulés par le paquet Input System : chaque
    // pression traverse les liaisons jusqu'à l'image que la pause lit (`Lire`). Le système d'entrée réel est mis de côté
    // pendant chaque test et rendu après. Le seuil du stick vient des réglages livrés.
    public class EntreesDuTempsTests : InputTestFixture
    {
        EntreesDuTemps entrees;
        Keyboard clavier;
        Mouse souris;
        Gamepad manette;
        ReglagesDuTemps temps;

        float Seuil => temps.seuilDuStick;

        public override void Setup()
        {
            base.Setup();
            clavier = InputSystem.AddDevice<Keyboard>();
            souris = InputSystem.AddDevice<Mouse>();
            manette = InputSystem.AddDevice<Gamepad>();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            entrees = new EntreesDuTemps();
            entrees.Activer();
        }

        public override void TearDown()
        {
            entrees?.Dispose();
            entrees = null;
            if (temps != null) Object.DestroyImmediate(temps);
            base.TearDown();
        }

        InputAction Action(string nom)
        {
            var action = entrees.Actions.FirstOrDefault(a => a.name == nom);
            if (action == null) throw new AssertionException("action inconnue : " + nom);
            return action;
        }

        string[] Chemins(string nom) => Action(nom).bindings.Select(lien => lien.path).ToArray();

        // Une image sans rien de neuf : le système d'entrée avance, puis la pause lit.
        EntreesDuTemps.Image ImageSuivante()
        {
            InputSystem.Update();
            return entrees.Lire(Seuil);
        }

        [TestCase("Ouvrir", new[] { "<Gamepad>/start", "<Keyboard>/escape" })]
        [TestCase("Reprendre", new[] { "<Gamepad>/buttonEast" })]
        [TestCase("Monter", new[] { "<Gamepad>/dpad/up", "<Keyboard>/upArrow", "<Keyboard>/w" })]
        [TestCase("Descendre", new[] { "<Gamepad>/dpad/down", "<Keyboard>/downArrow", "<Keyboard>/s" })]
        [TestCase("Gauche", new[] { "<Gamepad>/dpad/left", "<Keyboard>/leftArrow", "<Keyboard>/a" })]
        [TestCase("Droite", new[] { "<Gamepad>/dpad/right", "<Keyboard>/rightArrow", "<Keyboard>/d" })]
        [TestCase("Valider", new[] { "<Gamepad>/buttonSouth", "<Keyboard>/space", "<Keyboard>/enter", "<Keyboard>/numpadEnter" })]
        [TestCase("Stick", new[] { "<Gamepad>/leftStick" })]
        [TestCase("Clic", new[] { "<Mouse>/leftButton" })]
        [TestCase("Molette", new[] { "<Mouse>/scroll/y" })]
        public void LesLiaisonsSontCellesDeLaRegle(string nom, string[] chemins)
        {
            Assert.That(Chemins(nom), Is.EquivalentTo(chemins), "les liaisons de l'action " + nom);
        }

        [TestCase("Monter")]
        [TestCase("Descendre")]
        [TestCase("Gauche")]
        [TestCase("Droite")]
        [TestCase("Valider")]
        public void ChaqueGesteDeLaPauseSeJoueALaManetteEtAuClavier(string nom)
        {
            var chemins = Chemins(nom);
            Assert.That(Action(nom).type, Is.EqualTo(InputActionType.Button), "l'action " + nom + " n'est pas un bouton");
            Assert.That(chemins.Any(c => c.StartsWith("<Gamepad>")), Is.True, "l'action " + nom + " n'a aucun lien de manette");
            Assert.That(chemins.Any(c => c.StartsWith("<Keyboard>")), Is.True, "l'action " + nom + " n'a aucun lien de clavier");
        }

        [Test]
        public void ActiverEtCouperChangentLEtatDeToutesLesActions()
        {
            var actions = entrees.Actions.ToArray();
            Assert.That(actions, Has.Length.EqualTo(11));
            foreach (var action in actions) Assert.That(action.enabled, Is.True, action.name + " devrait être active");
            entrees.Couper();
            foreach (var action in actions) Assert.That(action.enabled, Is.False, action.name + " devrait être coupée");
        }

        // Entrée valide comme Espace et le bouton sud : une pression, une validation, à l'image de la pression seule.
        [TestCase("enter")]
        [TestCase("numpadEnter")]
        [TestCase("space")]
        [TestCase("sud")]
        public void UneTouchePresseeValideUneFois(string touche)
        {
            ButtonControl bouton = touche == "sud" ? manette.buttonSouth
                : touche == "enter" ? clavier.enterKey
                : touche == "numpadEnter" ? clavier.numpadEnterKey
                : clavier.spaceKey;
            Assert.That(entrees.Lire(Seuil).valider, Is.False, "une validation sans pression");
            Press(bouton);
            Assert.That(entrees.Lire(Seuil).valider, Is.True, touche + " ne valide pas");
            Assert.That(ImageSuivante().valider, Is.False, touche + " tenue valide encore à l'image suivante");
            Release(bouton);
            Assert.That(entrees.Lire(Seuil).valider, Is.False, "relâcher valide");
        }

        // Z, Q, S et D se lisent à leur place sur le clavier : celles de W, A, S et D sur un QWERTY.
        [TestCase(Key.W, "monter")]
        [TestCase(Key.S, "descendre")]
        [TestCase(Key.A, "gauche")]
        [TestCase(Key.D, "droite")]
        [TestCase(Key.UpArrow, "monter")]
        [TestCase(Key.DownArrow, "descendre")]
        [TestCase(Key.LeftArrow, "gauche")]
        [TestCase(Key.RightArrow, "droite")]
        public void LesTouchesDuClavierChoisissentEtChangent(Key touche, string geste)
        {
            Press(clavier[touche]);
            var image = entrees.Lire(Seuil);
            Assert.That(Geste(image, geste), Is.True, touche + " ne fait pas " + geste);
            Assert.That(Gestes(image), Is.EqualTo(1), touche + " fait plus d'un geste");
        }

        [Test]
        public void LaCroixChoisitEtChange()
        {
            Press(manette.dpad.up);
            Assert.That(entrees.Lire(Seuil).monter, Is.True);
            Release(manette.dpad.up);
            Press(manette.dpad.right);
            Assert.That(entrees.Lire(Seuil).droite, Is.True);
        }

        [Test]
        public void LeBoutonDeDroiteReprendEtStartOuvre()
        {
            Press(manette.buttonEast);
            Assert.That(entrees.Lire(Seuil).reprendre, Is.True);
            Release(manette.buttonEast);
            Press(manette.startButton);
            var image = entrees.Lire(Seuil);
            Assert.That(image.ouvrir, Is.True);
            Assert.That(image.reprendre, Is.False);
            Release(manette.startButton);
            Press(clavier.escapeKey);
            Assert.That(entrees.Lire(Seuil).ouvrir, Is.True);
        }

        // Une poussée tenue longtemps compte une pression et une seule ; une seconde poussée, après être repassé sous le
        // seuil, en compte une autre.
        [Test]
        public void UnePousseeDuStickCompteUnePressionEtUneSeule()
        {
            Assert.That(Seuil, Is.GreaterThan(0f).And.LessThan(1f), "le seuil du stick n'est pas réglé dans l'asset livré");
            var loin = new Vector2(0, Mathf.Min(1, Seuil + 0.3f));
            int monter = 0;
            for (int poussee = 0; poussee < 2; poussee++)
            {
                Set(manette.leftStick, loin);
                if (entrees.Lire(Seuil).monter) monter++;
                for (int i = 0; i < 30; i++)
                    if (ImageSuivante().monter) monter++;
                Assert.That(monter, Is.EqualTo(poussee + 1), "la poussée " + (poussee + 1) + " tenue compte " + monter + " pressions");
                Set(manette.leftStick, Vector2.zero);
                if (entrees.Lire(Seuil).monter) monter++;
            }
            Assert.That(monter, Is.EqualTo(2));
        }

        [TestCase(1f, "monter")]
        [TestCase(-1f, "descendre")]
        public void LeStickVaVersLeHautEtLeBas(float y, string geste)
        {
            Set(manette.leftStick, new Vector2(0, y));
            Assert.That(Geste(entrees.Lire(Seuil), geste), Is.True);
        }

        [TestCase(1f, "droite")]
        [TestCase(-1f, "gauche")]
        public void LeStickVaAGaucheEtADroite(float x, string geste)
        {
            Set(manette.leftStick, new Vector2(x, 0.2f));
            var image = entrees.Lire(Seuil);
            Assert.That(Geste(image, geste), Is.True);
            Assert.That(Gestes(image), Is.EqualTo(1), "une poussée de côté fait aussi monter");
        }

        // La poussée qui compte suit le seuil de la donnée : juste au-dessus, elle compte ; juste au-dessous, non. Un seuil
        // changé déplace la poussée qui compte.
        [Test]
        public void LeSeuilDeLaDonneeDecideDeLaPousseeQuiCompte()
        {
            const float PRES = 0.05f;
            Set(manette.leftStick, new Vector2(0, Seuil + PRES));
            Assert.That(entrees.Lire(Seuil).monter, Is.True, "une poussée au-delà du seuil livré ne compte pas");
            Set(manette.leftStick, Vector2.zero);
            entrees.Lire(Seuil);

            Set(manette.leftStick, new Vector2(0, Seuil - PRES));
            Assert.That(entrees.Lire(Seuil).monter, Is.False, "une poussée en deçà du seuil livré compte");
            Set(manette.leftStick, Vector2.zero);
            entrees.Lire(Seuil);

            float plusHaut = Seuil + 2 * PRES;
            Set(manette.leftStick, new Vector2(0, Seuil + PRES));
            Assert.That(entrees.Lire(plusHaut).monter, Is.False, "le seuil relevé ne change pas la poussée qui compte");
        }

        [TestCase(0f)]
        [TestCase(1f)]
        [TestCase(-0.5f)]
        public void UnSeuilNonRegleNeCompteAucunePoussee(float seuil)
        {
            Set(manette.leftStick, new Vector2(0, 1));
            var image = entrees.Lire(seuil);
            Assert.That(Gestes(image), Is.EqualTo(0), "un seuil de " + seuil + " compte une poussée");
        }

        // Un cran de molette, une pression dans son sens ; rien à l'image suivante.
        [Test]
        public void UnCranDeMoletteFaitUnePression()
        {
            Assert.That(entrees.Lire(Seuil).molette, Is.EqualTo(0));
            Set(souris.scroll, new Vector2(0, 120));
            Assert.That(entrees.Lire(Seuil).molette, Is.EqualTo(1), "un cran vers le haut");
            Assert.That(ImageSuivante().molette, Is.EqualTo(0), "le cran compte encore à l'image suivante");
            Set(souris.scroll, new Vector2(0, -120));
            Assert.That(entrees.Lire(Seuil).molette, Is.EqualTo(-1), "un cran vers le bas");
            Assert.That(ImageSuivante().molette, Is.EqualTo(0));
        }

        [Test]
        public void CouperOublieLesCransEnAttente()
        {
            Set(souris.scroll, new Vector2(0, 120));
            entrees.Couper();
            entrees.Activer();
            Assert.That(entrees.Lire(Seuil).molette, Is.EqualTo(0));
        }

        [Test]
        public void LeClicDonneLaPositionDuPointeur()
        {
            var ou = new Vector2(412, 233);
            Move(souris.position, ou);
            Assert.That(entrees.Lire(Seuil).clic, Is.False);
            Press(souris.leftButton);
            var image = entrees.Lire(Seuil);
            Assert.That(image.clic, Is.True, "le clic ne se lit pas");
            Assert.That(image.pointeur, Is.EqualTo(ou), "le clic n'a pas la position du pointeur");
            Assert.That(ImageSuivante().clic, Is.False, "le clic tenu compte encore");
        }

        // Le pointeur se lit à chaque image, sans clic : la pause éclaire la ligne qu'il survole.
        [Test]
        public void LePointeurSeLitAChaqueImageSansClic()
        {
            var ou = new Vector2(412, 233);
            Move(souris.position, ou);
            var image = entrees.Lire(Seuil);
            Assert.That(image.clic, Is.False);
            Assert.That(image.pointeurPresent, Is.True, "le pointeur de la souris branchée n'est pas lu");
            Assert.That(image.survol, Is.EqualTo(ou), "le survol n'a pas la position du pointeur");
            var plusLoin = new Vector2(20, 700);
            Move(souris.position, plusLoin);
            Assert.That(entrees.Lire(Seuil).survol, Is.EqualTo(plusLoin), "le survol ne suit pas le pointeur");
            Assert.That(Chemins("Pointeur"), Is.EqualTo(new[] { "<Mouse>/position" }));
        }

        [Test]
        public void SansSourisAucunPointeurNEstLu()
        {
            InputSystem.RemoveDevice(souris);
            Assert.That(entrees.Lire(Seuil).pointeurPresent, Is.False, "un pointeur est lu sans souris");
        }

        [Test]
        public void LesActionsCoupeesNeLisentRien()
        {
            entrees.Couper();
            Press(clavier.enterKey);
            Set(manette.leftStick, new Vector2(0, 1));
            Press(souris.leftButton);
            var image = entrees.Lire(Seuil);
            Assert.That(Gestes(image) + (image.clic ? 1 : 0) + (image.valider ? 1 : 0), Is.EqualTo(0));
        }

        // La description dit chaque liaison en mots de joueur.
        [Test]
        public void LaDescriptionNommeChaqueLiaison()
        {
            Assert.That(EntreesDuTemps.Noms(entrees.Valider), Is.EqualTo(new[] { "bouton du bas", "Espace", "Entrée" }));
            Assert.That(EntreesDuTemps.Noms(entrees.Ouvrir), Is.EqualTo(new[] { "Start", "Échap" }));
            Assert.That(EntreesDuTemps.Noms(entrees.Reprendre), Is.EqualTo(new[] { "bouton de droite" }));
            Assert.That(EntreesDuTemps.Noms(entrees.Monter, entrees.Descendre), Is.EqualTo(new[] { "croix", "↑", "W", "↓", "S" }));
            Assert.That(EntreesDuTemps.Noms(entrees.Stick, entrees.Clic, entrees.Molette), Is.EqualTo(new[] { "stick gauche", "clic", "molette" }));
            Assert.That(EntreesDuTemps.Decrire(entrees.Ouvrir), Is.EqualTo("Start, Échap"));
        }

        // Une liaison changée change ce que la description dit : le texte se tire des liaisons, pas d'une phrase écrite.
        [Test]
        public void UneLiaisonChangeeChangeLaDescription()
        {
            string avant = EntreesDuTemps.Decrire(entrees.Valider);
            Assert.That(avant, Does.Contain("Espace"));
            int espace = entrees.Valider.bindings.ToList().FindIndex(lien => lien.path == "<Keyboard>/space");
            Assert.That(espace, Is.GreaterThanOrEqualTo(0));
            entrees.Valider.ApplyBindingOverride(espace, "<Keyboard>/tab");

            string apres = EntreesDuTemps.Decrire(entrees.Valider);
            Assert.That(apres, Is.Not.EqualTo(avant));
            Assert.That(apres, Does.Not.Contain("Espace"), "la description garde la liaison remplacée");
            Assert.That(apres, Does.Contain(EntreesDuTemps.NomDuControle("<Keyboard>/tab")));
            Assert.That(EntreesDuTemps.NomDuControle("<Keyboard>/tab"), Is.Not.Empty);
        }

        // Une lettre se lit sur le clavier branché, à sa place : sur un AZERTY, la touche de `<Keyboard>/w` est Z.
        [Test]
        public void UneLettreSeLitSurLeClavierBranche()
        {
            SetKeyInfo(Key.W, "z");
            SetKeyInfo(Key.A, "q");
            Assert.That(EntreesDuTemps.Noms(entrees.Monter), Does.Contain("Z").And.Not.Contain("W"));
            Assert.That(EntreesDuTemps.Noms(entrees.Gauche), Does.Contain("Q").And.Not.Contain("A"));
        }

        static bool Geste(EntreesDuTemps.Image image, string geste)
        {
            switch (geste)
            {
                case "monter": return image.monter;
                case "descendre": return image.descendre;
                case "gauche": return image.gauche;
                case "droite": return image.droite;
            }
            throw new AssertionException("geste inconnu : " + geste);
        }

        static int Gestes(EntreesDuTemps.Image image) =>
            (image.monter ? 1 : 0) + (image.descendre ? 1 : 0) + (image.gauche ? 1 : 0) + (image.droite ? 1 : 0);
    }
}
