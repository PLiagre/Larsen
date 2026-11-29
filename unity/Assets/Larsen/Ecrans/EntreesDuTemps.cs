using System;
using UnityEngine.InputSystem;

namespace Larsen
{
    // Les entrées de l'écran du temps, par le paquet Input System : la manette et le clavier, toujours actifs ensemble.
    //   - ouvrir : le bouton start ; Échap.
    //   - monter, descendre, gauche, droite : la croix de la manette ; les flèches.
    //   - valider : le bouton sud de la manette ; la barre d'espace.
    // Une pression se lit à l'image où elle arrive (`Lire`).
    public sealed class EntreesDuTemps : IDisposable
    {
        public readonly InputAction Ouvrir;
        public readonly InputAction Monter;
        public readonly InputAction Descendre;
        public readonly InputAction Gauche;
        public readonly InputAction Droite;
        public readonly InputAction Valider;

        // Ce que le joueur a fait à cette image.
        public struct Image
        {
            public bool ouvrir, monter, descendre, gauche, droite, valider;
        }

        public EntreesDuTemps()
        {
            Ouvrir = Bouton("Ouvrir", "<Gamepad>/start", "<Keyboard>/escape");
            Monter = Bouton("Monter", "<Gamepad>/dpad/up", "<Keyboard>/upArrow");
            Descendre = Bouton("Descendre", "<Gamepad>/dpad/down", "<Keyboard>/downArrow");
            Gauche = Bouton("Gauche", "<Gamepad>/dpad/left", "<Keyboard>/leftArrow");
            Droite = Bouton("Droite", "<Gamepad>/dpad/right", "<Keyboard>/rightArrow");
            Valider = Bouton("Valider", "<Gamepad>/buttonSouth", "<Keyboard>/space");
        }

        static InputAction Bouton(string nom, string manette, string clavier)
        {
            var action = new InputAction(nom, InputActionType.Button);
            action.AddBinding(manette);
            action.AddBinding(clavier);
            return action;
        }

        public void Activer()
        {
            Ouvrir.Enable();
            Monter.Enable();
            Descendre.Enable();
            Gauche.Enable();
            Droite.Enable();
            Valider.Enable();
        }

        public void Couper()
        {
            Ouvrir.Disable();
            Monter.Disable();
            Descendre.Disable();
            Gauche.Disable();
            Droite.Disable();
            Valider.Disable();
        }

        public Image Lire() => new Image
        {
            ouvrir = Ouvrir.WasPressedThisFrame(),
            monter = Monter.WasPressedThisFrame(),
            descendre = Descendre.WasPressedThisFrame(),
            gauche = Gauche.WasPressedThisFrame(),
            droite = Droite.WasPressedThisFrame(),
            valider = Valider.WasPressedThisFrame(),
        };

        public void Dispose()
        {
            Ouvrir.Dispose();
            Monter.Dispose();
            Descendre.Dispose();
            Gauche.Dispose();
            Droite.Dispose();
            Valider.Dispose();
        }
    }
}
