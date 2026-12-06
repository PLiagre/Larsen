using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Larsen
{
    // Les entrées de la pause, par le paquet Input System : la manette, le clavier et la souris, toujours actifs ensemble.
    //   - ouvrir : le bouton start ; Échap. Ouvrir la pause ouverte la referme.
    //   - reprendre : le bouton est de la manette.
    //   - monter, descendre : la croix ; les flèches ; Z et S, lues à leur place sur le clavier (`<Keyboard>/w` est la
    //     touche Z d'un clavier AZERTY et la touche W d'un QWERTY).
    //   - gauche, droite : la croix ; les flèches ; Q et D, lues à leur place.
    //   - valider : le bouton sud ; Espace, Entrée et l'Entrée du pavé.
    //   - le stick gauche monte, descend, va à gauche ou à droite : une poussée compte une pression quand sa direction
    //     dominante dépasse le seuil donné à `Lire`, et la suivante attend qu'il repasse sous le seuil ou change de
    //     direction. Un seuil hors de ]0 ; 1[ n'est pas réglé : le stick ne compte rien.
    //   - le clic gauche, avec la position du pointeur ; la molette, une pression par cran reçu, dans le sens du cran.
    //   - le pointeur de la souris, lu à chaque image tant qu'une souris est branchée : la pause éclaire la ligne qu'il
    //     survole.
    // Une pression se lit à l'image où elle arrive (`Lire`). Ce que le joueur lit des touches se tire des liaisons
    // (`Decrire`), jamais d'un texte écrit à la main.
    public sealed class EntreesDuTemps : IDisposable
    {
        public readonly InputAction Ouvrir;
        public readonly InputAction Reprendre;
        public readonly InputAction Monter;
        public readonly InputAction Descendre;
        public readonly InputAction Gauche;
        public readonly InputAction Droite;
        public readonly InputAction Valider;
        public readonly InputAction Stick;
        public readonly InputAction Clic;
        public readonly InputAction Molette;
        public readonly InputAction Pointeur;

        // Ce que le joueur a fait à cette image.
        public struct Image
        {
            public bool ouvrir, reprendre, monter, descendre, gauche, droite, valider;
            // Le clic gauche, et la position du pointeur à ce clic, en pixels d'écran.
            public bool clic;
            public Vector2 pointeur;
            // Les crans de molette reçus depuis la dernière lecture : positif vers le haut, négatif vers le bas.
            public int molette;
            // Une souris est branchée, et son pointeur est à `survol`, en pixels d'écran.
            public bool pointeurPresent;
            public Vector2 survol;
        }

        // Les quatre directions d'une poussée du stick ; `Aucune` sous le seuil.
        enum Direction { Aucune, Haut, Bas, Gauche, Droite }

        Direction poussee;
        int crans;

        public EntreesDuTemps()
        {
            Ouvrir = Bouton("Ouvrir", "<Gamepad>/start", "<Keyboard>/escape");
            Reprendre = Bouton("Reprendre", "<Gamepad>/buttonEast");
            Monter = Bouton("Monter", "<Gamepad>/dpad/up", "<Keyboard>/upArrow", "<Keyboard>/w");
            Descendre = Bouton("Descendre", "<Gamepad>/dpad/down", "<Keyboard>/downArrow", "<Keyboard>/s");
            Gauche = Bouton("Gauche", "<Gamepad>/dpad/left", "<Keyboard>/leftArrow", "<Keyboard>/a");
            Droite = Bouton("Droite", "<Gamepad>/dpad/right", "<Keyboard>/rightArrow", "<Keyboard>/d");
            Valider = Bouton("Valider", "<Gamepad>/buttonSouth", "<Keyboard>/space", "<Keyboard>/enter", "<Keyboard>/numpadEnter");
            Clic = Bouton("Clic", "<Mouse>/leftButton");

            Stick = new InputAction("Stick", InputActionType.Value, expectedControlType: "Vector2");
            Stick.AddBinding("<Gamepad>/leftStick");

            // Chaque évènement de la molette qui porte un cran en compte un, dans son sens ; le retour à zéro du début
            // de l'image suivante ne compte rien.
            Molette = new InputAction("Molette", InputActionType.PassThrough, expectedControlType: "Axis");
            Molette.AddBinding("<Mouse>/scroll/y");
            Molette.performed += contexte =>
            {
                float valeur = contexte.ReadValue<float>();
                if (valeur > 0) crans++;
                else if (valeur < 0) crans--;
            };

            Pointeur = new InputAction("Pointeur", InputActionType.PassThrough, expectedControlType: "Vector2");
            Pointeur.AddBinding("<Mouse>/position");
        }

        static InputAction Bouton(string nom, params string[] chemins)
        {
            var action = new InputAction(nom, InputActionType.Button);
            foreach (var chemin in chemins) action.AddBinding(chemin);
            return action;
        }

        // Toutes les actions, dans l'ordre où la pause les lit.
        public IEnumerable<InputAction> Actions
        {
            get
            {
                yield return Ouvrir;
                yield return Reprendre;
                yield return Monter;
                yield return Descendre;
                yield return Gauche;
                yield return Droite;
                yield return Valider;
                yield return Stick;
                yield return Clic;
                yield return Molette;
                yield return Pointeur;
            }
        }

        // Chaque geste de la pause et les actions qui le font, pour le contrôle de la manette : chaque action publique y
        // est. Quitter le jeu, c'est valider sur sa ligne ; la souris double les gestes que la manette fait.
        public IReadOnlyList<GesteDuJoueur> Gestes => new[]
        {
            new GesteDuJoueur("ouvrir la pause", Ouvrir),
            new GesteDuJoueur("reprendre", Ouvrir, Reprendre),
            new GesteDuJoueur("choisir une ligne", Monter, Descendre, Stick, Pointeur),
            new GesteDuJoueur("changer un réglage", Gauche, Droite, Stick, Molette, Clic),
            new GesteDuJoueur("valider", Valider, Clic),
        };

        public void Activer()
        {
            foreach (var action in Actions) action.Enable();
        }

        // Coupées, les actions ne lisent plus rien ; la poussée du stick et les crans en attente sont oubliés.
        public void Couper()
        {
            foreach (var action in Actions) action.Disable();
            poussee = Direction.Aucune;
            crans = 0;
        }

        // Ce que le joueur a fait à cette image ; `seuilDuStick`, en part de la course du stick, vient des réglages du
        // temps. Les crans de molette sont rendus une fois, puis oubliés.
        public Image Lire(float seuilDuStick)
        {
            var image = new Image
            {
                ouvrir = Ouvrir.WasPressedThisFrame(),
                reprendre = Reprendre.WasPressedThisFrame(),
                monter = Monter.WasPressedThisFrame(),
                descendre = Descendre.WasPressedThisFrame(),
                gauche = Gauche.WasPressedThisFrame(),
                droite = Droite.WasPressedThisFrame(),
                valider = Valider.WasPressedThisFrame(),
                clic = Clic.WasPressedThisFrame(),
                molette = crans,
            };
            crans = 0;
            if (image.clic && Clic.activeControl?.device is Mouse souris) image.pointeur = souris.position.ReadValue();
            if (Pointeur.enabled && Pointeur.controls.Count > 0)
            {
                image.pointeurPresent = true;
                image.survol = Pointeur.ReadValue<Vector2>();
            }

            var direction = Pousser(Stick.ReadValue<Vector2>(), seuilDuStick);
            if (direction != poussee)
            {
                if (direction == Direction.Haut) image.monter = true;
                if (direction == Direction.Bas) image.descendre = true;
                if (direction == Direction.Gauche) image.gauche = true;
                if (direction == Direction.Droite) image.droite = true;
            }
            poussee = direction;
            return image;
        }

        // La direction dominante du stick, si elle dépasse le seuil : l'axe le plus poussé l'emporte.
        static Direction Pousser(Vector2 stick, float seuil)
        {
            if (!(seuil > 0 && seuil < 1)) return Direction.Aucune;
            float x = Mathf.Abs(stick.x);
            float y = Mathf.Abs(stick.y);
            if (Mathf.Max(x, y) <= seuil) return Direction.Aucune;
            if (y >= x) return stick.y > 0 ? Direction.Haut : Direction.Bas;
            return stick.x > 0 ? Direction.Droite : Direction.Gauche;
        }

        // Les noms que le joueur lit, pour les contrôles de la pause. Une lettre n'y est pas : elle se lit sur le
        // clavier branché (`NomDuControle`).
        static readonly Dictionary<string, string> NOMS = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "<Keyboard>/escape", "Échap" },
            { "<Keyboard>/space", "Espace" },
            { "<Keyboard>/enter", "Entrée" },
            { "<Keyboard>/numpadEnter", "Entrée" },
            { "<Keyboard>/upArrow", "↑" },
            { "<Keyboard>/downArrow", "↓" },
            { "<Keyboard>/leftArrow", "←" },
            { "<Keyboard>/rightArrow", "→" },
            { "<Gamepad>/start", "Start" },
            { "<Gamepad>/select", "Select" },
            { "<Gamepad>/buttonSouth", "bouton du bas" },
            { "<Gamepad>/buttonEast", "bouton de droite" },
            { "<Gamepad>/buttonWest", "bouton de gauche" },
            { "<Gamepad>/buttonNorth", "bouton du haut" },
            { "<Gamepad>/dpad", "croix" },
            { "<Gamepad>/dpad/up", "croix" },
            { "<Gamepad>/dpad/down", "croix" },
            { "<Gamepad>/dpad/left", "croix" },
            { "<Gamepad>/dpad/right", "croix" },
            { "<Gamepad>/leftStick", "stick gauche" },
            { "<Gamepad>/rightStick", "stick droit" },
            { "<Mouse>/leftButton", "clic" },
            { "<Mouse>/rightButton", "clic droit" },
            { "<Mouse>/scroll", "molette" },
            { "<Mouse>/scroll/y", "molette" },
        };

        // Le nom qu'un joueur lit pour le contrôle de `chemin`. Une lettre du clavier se lit sur le clavier branché, à
        // sa place (`<Keyboard>/w` est « Z » sur un clavier AZERTY) ; sans clavier, la lettre du chemin. Un contrôle
        // que la table ne connaît pas prend le nom lisible que le paquet donne à son chemin.
        public static string NomDuControle(string chemin)
        {
            if (string.IsNullOrEmpty(chemin)) return "";
            if (NOMS.TryGetValue(chemin, out var nom)) return nom;
            const string CLAVIER = "<Keyboard>/";
            if (chemin.StartsWith(CLAVIER, StringComparison.OrdinalIgnoreCase))
            {
                string touche = chemin.Substring(CLAVIER.Length);
                if (touche.Length == 1 && char.IsLetter(touche[0]))
                {
                    var clavier = Keyboard.current;
                    var controle = clavier != null ? InputControlPath.TryFindControl(clavier, chemin) : null;
                    string lu = controle != null ? controle.displayName : null;
                    return string.IsNullOrEmpty(lu) ? touche.ToUpperInvariant() : lu.ToUpperInvariant();
                }
            }
            return InputControlPath.ToHumanReadableString(chemin, InputControlPath.HumanReadableStringOptions.OmitDevice);
        }

        // Les noms des liaisons de `actions`, telles qu'elles valent maintenant (une liaison remplacée donne son
        // remplaçant), dans l'ordre des liaisons et sans doublon.
        public static List<string> Noms(params InputAction[] actions)
        {
            var noms = new List<string>();
            foreach (var action in actions)
            {
                if (action == null) continue;
                foreach (var liaison in action.bindings)
                {
                    if (liaison.isComposite) continue;
                    string nom = NomDuControle(liaison.effectivePath);
                    if (!string.IsNullOrEmpty(nom) && !noms.Contains(nom)) noms.Add(nom);
                }
            }
            return noms;
        }

        // Ce que le joueur lit des liaisons de `actions` : leurs noms, séparés par « , ».
        public static string Decrire(params InputAction[] actions) => string.Join(", ", Noms(actions));

        public void Dispose()
        {
            foreach (var action in Actions) action.Dispose();
        }
    }
}
