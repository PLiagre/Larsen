using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le jeu se joue à la manette seule : chaque geste de chaque écran (le héros, le seuil, l'étal, les pierres des
    // contraintes, la borne des lieux, la pause, l'écran de mort, l'écran de fin, le banc de réglage) a une liaison de manette, lue dans les liaisons des entrées réelles de l'écran telles qu'elles
    // valent. Chaque action publique des entrées du héros, de la pause et du banc, lue par réflexion, appartient à un geste. Les
    // écrans qui lisent les entrées d'un autre disent les actions mêmes qu'ils lisent, et les gestes du banc portent
    // exactement les actions qu'il lit. Un geste au clavier seul, une
    // liaison de manette remplacée par une touche, une action hors de tout geste et une liste vide sont vus.
    public class ManetteSeuleTests
    {
        static readonly string[] ECRANS = { "héros", "seuil", "étal", "pierres", "borne", "pause", "mort", "fin", "banc" };

        ControleDuHeros heros;
        ButinDuSeuil seuil;
        MarchandDeLaHalte etal;
        PierresDesContraintes pierres;
        BorneDesLieux borne;
        EcranDuTemps pause;
        EcranDeMort mort;
        EcranDeFin fin;
        BancDeReglage banc;
        readonly List<GameObject> poses = new List<GameObject>();
        readonly List<InputAction> actionsDEssai = new List<InputAction>();

        T Poser<T>(string nom) where T : Component
        {
            var objet = new GameObject(nom);
            poses.Add(objet);
            return objet.AddComponent<T>();
        }

        InputAction Action(string nom, params string[] chemins)
        {
            var action = new InputAction(nom, InputActionType.Button);
            foreach (var chemin in chemins) action.AddBinding(chemin);
            actionsDEssai.Add(action);
            return action;
        }

        [SetUp]
        public void Preparer()
        {
            heros = Poser<ControleDuHeros>("Héros d'essai");
            seuil = Poser<ButinDuSeuil>("Seuil d'essai");
            seuil.heros = heros;
            etal = Poser<MarchandDeLaHalte>("Étal d'essai");
            etal.heros = heros;
            pierres = Poser<PierresDesContraintes>("Pierres d'essai");
            pierres.heros = heros;
            borne = Poser<BorneDesLieux>("Borne d'essai");
            borne.heros = heros;
            pause = Poser<EcranDuTemps>("Pause d'essai");
            mort = Poser<EcranDeMort>("Écran de mort d'essai");
            fin = Poser<EcranDeFin>("Écran de fin d'essai");
            banc = Poser<BancDeReglage>("Banc d'essai");
        }

        [TearDown]
        public void Ranger()
        {
            heros.Entrees.Dispose();
            pause.Entrees.Dispose();
            mort.Entrees.Dispose();
            fin.Entrees.Dispose();
            banc.Entrees.Dispose();
            foreach (var action in actionsDEssai) action.Dispose();
            actionsDEssai.Clear();
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
        }

        IReadOnlyList<GesteDuJoueur> GestesDe(string ecran)
        {
            switch (ecran)
            {
                case "héros": return heros.Entrees.Gestes;
                case "seuil": return seuil.Gestes;
                case "étal": return etal.Gestes;
                case "pierres": return pierres.Gestes;
                case "borne": return borne.Gestes;
                case "pause": return pause.Entrees.Gestes;
                case "mort": return mort.Gestes;
                case "fin": return fin.Gestes;
                case "banc": return banc.Entrees.Gestes;
                default: throw new AssertionException("écran inconnu : " + ecran);
            }
        }

        [TestCaseSource(nameof(ECRANS))]
        public void ChaqueGesteDeLEcranAUneLiaisonDeManette(string ecran)
        {
            var gestes = GestesDe(ecran);
            Assert.That(gestes, Is.Not.Empty, ecran + " : aucun geste, le contrôle ne prouve rien");
            Assert.That(gestes.SelectMany(g => g.actions), Is.Not.Empty, ecran + " : aucune action");
            var sans = Manette.GestesSansManette(gestes);
            Assert.That(sans, Is.Empty, ecran + " : des gestes ne se font pas à la manette : " + string.Join(", ", sans));
        }

        [Test]
        public void ChaqueActionPubliqueDesEntreesAppartientAUnGeste()
        {
            var duHeros = Manette.ActionsHorsDesGestes(heros.Entrees, heros.Entrees.Gestes);
            Assert.That(duHeros, Is.Empty, "des actions du héros n'ont pas de geste : " + string.Join(", ", duHeros));
            var deLaPause = Manette.ActionsHorsDesGestes(pause.Entrees, pause.Entrees.Gestes);
            Assert.That(deLaPause, Is.Empty, "des actions de la pause n'ont pas de geste : " + string.Join(", ", deLaPause));
            var duBanc = Manette.ActionsHorsDesGestes(banc.Entrees, banc.Entrees.Gestes);
            Assert.That(duBanc, Is.Empty, "des actions du banc n'ont pas de geste : " + string.Join(", ", duBanc));
        }

        // Le seuil, l'étal, les pierres des contraintes et la borne des lieux lisent l'action d'équipement du héros ; l'écran de mort et celui de
        // fin, les actions de valider et du clic de leurs propres entrées pour relancer, et celles de gauche, de droite et du
        // stick pour changer l'objet gardé ; le banc, les sept actions de ses propres entrées : leurs gestes portent ces
        // actions mêmes, pas des copies.
        [Test]
        public void LesGestesDesEcransPortentLesActionsQuIlsLisent()
        {
            Assert.That(seuil.Gestes.Single().actions, Is.EqualTo(new[] { heros.Entrees.Equiper }));
            Assert.That(etal.Gestes.Single().actions, Is.EqualTo(new[] { heros.Entrees.Equiper }));
            Assert.That(pierres.Gestes.Single().actions, Is.EqualTo(new[] { heros.Entrees.Equiper }), "les pierres ne lisent pas le bouton d'équipement du héros");
            Assert.That(borne.Gestes.Single().actions, Is.EqualTo(new[] { heros.Entrees.Equiper }), "la borne ne lit pas le bouton d'équipement du héros");
            foreach (var (nom, gestes, entrees) in new[] { ("mort", mort.Gestes, mort.Entrees), ("fin", fin.Gestes, fin.Entrees) })
            {
                Assert.That(gestes.Select(g => g.nom), Is.EqualTo(new[] { "relancer", "changer l'objet gardé" }), nom + " : les gestes de l'écran ne sont pas relancer et changer l'objet gardé");
                Assert.That(gestes[0].actions, Is.EqualTo(new[] { entrees.Valider, entrees.Clic }), nom);
                Assert.That(gestes[1].actions, Is.EqualTo(new[] { entrees.Gauche, entrees.Droite, entrees.Stick }), nom);
                Assert.That(Manette.GestesSansManette(new[] { gestes[1] }), Is.Empty, nom + " : changer l'objet gardé ne se fait pas à la manette");
            }
            var duBanc = banc.Entrees;
            var luesParLeBanc = new[] { duBanc.Ouvrir, duBanc.Monter, duBanc.Descendre, duBanc.Moins, duBanc.Plus, duBanc.Rejouer, duBanc.Ecrire };
            Assert.That(duBanc.Actions, Is.EquivalentTo(luesParLeBanc), "le banc ne lit pas ses sept actions");
            Assert.That(duBanc.Gestes.SelectMany(g => g.actions), Is.EquivalentTo(duBanc.Actions), "les gestes du banc ne portent pas exactement les actions qu'il lit");
        }

        [Test]
        public void UnGesteAuClavierSeulEstVu()
        {
            var gestes = heros.Entrees.Gestes.ToList();
            gestes.Add(new GesteDuJoueur("geste d'essai", Action("Essai", "<Keyboard>/k", "<Mouse>/middleButton")));
            Assert.That(Manette.GestesSansManette(gestes), Is.EqualTo(new[] { "geste d'essai" }));
        }

        [Test]
        public void LesPartiesDeCompositeComptent()
        {
            var clavier = new InputAction("Clavier", InputActionType.Value, expectedControlType: "Vector2");
            clavier.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s");
            var croix = new InputAction("Croix", InputActionType.Value, expectedControlType: "Vector2");
            croix.AddCompositeBinding("2DVector").With("Up", "<Gamepad>/dpad/up").With("Down", "<Gamepad>/dpad/down");
            actionsDEssai.Add(clavier);
            actionsDEssai.Add(croix);
            var sans = Manette.GestesSansManette(new[] { new GesteDuJoueur("au clavier", clavier), new GesteDuJoueur("à la croix", croix) });
            Assert.That(sans, Is.EqualTo(new[] { "au clavier" }));
        }

        // Une liaison remplacée compte pour son remplaçant : l'attaque dont le bouton de manette est remplacé par une
        // touche n'a plus de manette.
        [Test]
        public void UneLiaisonDeManetteRemplaceeParUneToucheEstVue()
        {
            var attaque = heros.Entrees.Attaque;
            int indice = attaque.bindings.ToList().FindIndex(l => l.path.StartsWith("<Gamepad>"));
            Assert.That(indice, Is.GreaterThanOrEqualTo(0), "l'attaque n'a pas de liaison de manette à remplacer");
            attaque.ApplyBindingOverride(indice, "<Keyboard>/k");
            Assert.That(Manette.GestesSansManette(heros.Entrees.Gestes), Is.EqualTo(new[] { "attaquer" }));
        }

        sealed class EntreesDEssai
        {
            public InputAction Connue;
            public InputAction Ajoutee;
            public InputAction PasUneAction => Connue;
        }

        [Test]
        public void UneActionHorsDeToutGesteEstVue()
        {
            var entrees = new EntreesDEssai { Connue = Action("Connue", "<Gamepad>/buttonSouth"), Ajoutee = Action("Ajoutée", "<Gamepad>/buttonNorth") };
            Assert.That(Manette.ActionsHorsDesGestes(entrees, new[] { new GesteDuJoueur("connu", entrees.Connue) }), Is.EqualTo(new[] { "Ajoutee" }));

            var sansParer = heros.Entrees.Gestes.Where(g => !g.actions.Contains(heros.Entrees.Parade));
            Assert.That(Manette.ActionsHorsDesGestes(heros.Entrees, sansParer), Is.EqualTo(new[] { "Parade" }));
        }

        [Test]
        public void UneListeVideEchoue()
        {
            Assert.That(Manette.GestesSansManette(new GesteDuJoueur[0]), Is.Not.Empty);
            Assert.That(Manette.GestesSansManette(null), Is.Not.Empty);
            Assert.That(Manette.GestesSansManette(new[] { new GesteDuJoueur("sans action") }), Is.EqualTo(new[] { "sans action" }));
            seuil.heros = null;
            Assert.That(Manette.GestesSansManette(seuil.Gestes), Is.Not.Empty, "un seuil sans héros n'a aucun geste : le contrôle ne prouve rien");
        }
    }
}
