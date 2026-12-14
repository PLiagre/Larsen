using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.LowLevel;

namespace Larsen
{
    // Les boutons que le panneau des commandes dessine : ceux d'une manette à lettres (Xbox, Steam Deck et toute autre),
    // ceux d'une manette PlayStation (des formes), ou le clavier et la souris.
    public enum FamilleDAppareil { Lettres, PlayStation, Clavier }

    // Le dernier appareil qui a donné une entrée : un bouton pressé, une touche, un clic, ou un stick poussé au-delà du
    // seuil d'appui du paquet Input System, lus dans chaque événement (`InputSystem.onEvent`). La souris qui bouge, la
    // molette et ce qui ne fait que bruire ne comptent pas. Avant toute entrée : la manette branchée, sinon le clavier.
    // L'écoute se pose au lancement du jeu, et à chaque `Ecouter` (le panneau l'appelle à sa fabrication) ; elle ne se
    // pose jamais deux fois.
    public static class AppareilDuJoueur
    {
        static InputDevice dernier;

        // L'appareil retenu ; nul s'il n'y a ni manette ni clavier.
        public static InputDevice Dernier
        {
            get
            {
                if (dernier != null && dernier.added) return dernier;
                if (Gamepad.current != null) return Gamepad.current;
                if (Keyboard.current != null) return Keyboard.current;
                return null;
            }
        }

        // La famille des boutons de l'appareil retenu ; le clavier sans appareil.
        public static FamilleDAppareil Famille => FamilleDe(Dernier);

        // La famille des boutons d'un appareil : une manette PlayStation a ses formes, toute autre manette ses lettres ; le
        // clavier, la souris et l'absence d'appareil, le clavier.
        public static FamilleDAppareil FamilleDe(InputDevice appareil)
        {
            if (appareil is DualShockGamepad) return FamilleDAppareil.PlayStation;
            if (appareil is Gamepad) return FamilleDAppareil.Lettres;
            return FamilleDAppareil.Clavier;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Oublier() => dernier = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Ecouter()
        {
            InputSystem.onEvent -= Lire;
            InputSystem.onEvent += Lire;
        }

        // Retient `appareil` comme le dernier qui a donné une entrée.
        public static void Retenir(InputDevice appareil)
        {
            if (appareil is Gamepad || appareil is Keyboard || appareil is Mouse) dernier = appareil;
        }

        // Oublie l'appareil retenu : la manette branchée, sinon le clavier, reprennent la main.
        public static void Remettre() => dernier = null;

        static void Lire(InputEventPtr evenement, InputDevice appareil)
        {
            if (appareil == null || !(appareil is Gamepad || appareil is Keyboard || appareil is Mouse)) return;
            if (!evenement.IsA<StateEvent>() && !evenement.IsA<DeltaStateEvent>()) return;
            float seuil = InputSystem.settings.defaultButtonPressPoint;
            foreach (var controle in evenement.EnumerateChangedControls(appareil, seuil))
            {
                bool compte = controle is ButtonControl || (controle is AxisControl && controle.parent is StickControl);
                if (!compte || controle.noisy) continue;
                dernier = appareil;
                return;
            }
        }
    }
}
