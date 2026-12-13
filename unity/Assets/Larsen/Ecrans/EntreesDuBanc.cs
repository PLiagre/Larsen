using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace Larsen
{
    // Les entrées du banc de réglage, par le paquet Input System : la manette et le clavier, toujours actifs ensemble. Aucune
    // ne sert au combat, ni au butin : la croix et des touches que ni le héros ni la pause n'emploient.
    //   - ouvrir ou fermer : le bouton select ; F1.
    //   - choisir une ligne : la croix en haut et en bas ; Page↑ et Page↓.
    //   - changer le chiffre d'un cran : la croix à gauche et à droite ; les touches « - » et « = », lues à leur place sur
    //     le clavier.
    //   - rejouer la première salle : le clic du stick droit ; F5.
    //   - écrire les chiffres : le clic du stick gauche ; F6.
    // La croix sert aussi à la pause et à l'écran de mort, mais jamais en même temps : le banc ne lit rien tant que le combat
    // est suspendu, et ces écrans ne lisent rien tant qu'il ne l'est pas. Une pression se lit à l'image où elle arrive
    // (`Lire`).
    public sealed class EntreesDuBanc : IDisposable
    {
        public readonly InputAction Ouvrir;
        public readonly InputAction Monter;
        public readonly InputAction Descendre;
        public readonly InputAction Moins;
        public readonly InputAction Plus;
        public readonly InputAction Rejouer;
        public readonly InputAction Ecrire;

        // Ce que le joueur a fait à cette image.
        public struct Image
        {
            public bool ouvrir, monter, descendre, moins, plus, rejouer, ecrire;
        }

        // Les noms des clics des sticks, que la table de la pause ne porte pas.
        static readonly Dictionary<string, string> NOMS = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "<Gamepad>/leftStickPress", "clic du stick gauche" },
            { "<Gamepad>/rightStickPress", "clic du stick droit" },
        };

        public EntreesDuBanc()
        {
            Ouvrir = Bouton("Ouvrir le banc", "<Gamepad>/select", "<Keyboard>/f1");
            Monter = Bouton("Monter au banc", "<Gamepad>/dpad/up", "<Keyboard>/pageUp");
            Descendre = Bouton("Descendre au banc", "<Gamepad>/dpad/down", "<Keyboard>/pageDown");
            Moins = Bouton("Moins au banc", "<Gamepad>/dpad/left", "<Keyboard>/minus");
            Plus = Bouton("Plus au banc", "<Gamepad>/dpad/right", "<Keyboard>/equals");
            Rejouer = Bouton("Rejouer au banc", "<Gamepad>/rightStickPress", "<Keyboard>/f5");
            Ecrire = Bouton("Écrire au banc", "<Gamepad>/leftStickPress", "<Keyboard>/f6");
        }

        static InputAction Bouton(string nom, params string[] chemins)
        {
            var action = new InputAction(nom, InputActionType.Button);
            foreach (var chemin in chemins) action.AddBinding(chemin);
            return action;
        }

        // Toutes les actions, dans l'ordre où le banc les lit.
        public IEnumerable<InputAction> Actions
        {
            get
            {
                yield return Ouvrir;
                yield return Monter;
                yield return Descendre;
                yield return Moins;
                yield return Plus;
                yield return Rejouer;
                yield return Ecrire;
            }
        }

        // Chaque geste du banc et les actions qui le font, pour le contrôle de la manette : chaque action publique y est.
        public IReadOnlyList<GesteDuJoueur> Gestes => new[]
        {
            new GesteDuJoueur("ouvrir ou fermer le banc", Ouvrir),
            new GesteDuJoueur("choisir un chiffre", Monter, Descendre),
            new GesteDuJoueur("changer un chiffre", Moins, Plus),
            new GesteDuJoueur("rejouer la première salle", Rejouer),
            new GesteDuJoueur("écrire les chiffres", Ecrire),
        };

        public bool Actives => Ouvrir.enabled;

        public void Activer()
        {
            foreach (var action in Actions) action.Enable();
        }

        public void Couper()
        {
            foreach (var action in Actions) action.Disable();
        }

        public Image Lire() => new Image
        {
            ouvrir = Ouvrir.WasPressedThisFrame(),
            monter = Monter.WasPressedThisFrame(),
            descendre = Descendre.WasPressedThisFrame(),
            moins = Moins.WasPressedThisFrame(),
            plus = Plus.WasPressedThisFrame(),
            rejouer = Rejouer.WasPressedThisFrame(),
            ecrire = Ecrire.WasPressedThisFrame(),
        };

        // Ce que le joueur lit des liaisons de `actions` : leurs noms, séparés par « , », tirés des liaisons telles qu'elles
        // valent.
        public static string Decrire(params InputAction[] actions)
        {
            var noms = new List<string>();
            foreach (var action in actions)
            {
                if (action == null) continue;
                foreach (var liaison in action.bindings)
                {
                    if (liaison.isComposite) continue;
                    string chemin = liaison.effectivePath;
                    string nom = NOMS.TryGetValue(chemin ?? "", out var connu) ? connu : EntreesDuTemps.NomDuControle(chemin);
                    if (!string.IsNullOrEmpty(nom) && !noms.Contains(nom)) noms.Add(nom);
                }
            }
            return string.Join(", ", noms);
        }

        public void Dispose()
        {
            foreach (var action in Actions) action.Dispose();
        }
    }
}
