using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Larsen
{
    // Les entrées du héros, par le paquet Input System : la manette et le clavier-souris, toujours actifs ensemble.
    //   - marcher : le stick gauche ; ZQSD, flèches. Les touches se lisent à leur place sur le clavier, pas à leur
    //     lettre : `<Keyboard>/w` est la touche Z d'un clavier AZERTY et la touche W d'un QWERTY.
    //   - attaquer : le bouton ouest de la manette ; le clic gauche, qui vise le point du sol sous le curseur.
    //   - dasher : le bouton sud de la manette ; la barre d'espace.
    //   - parer : le bouton de tranche gauche de la manette ; le clic droit.
    //   - la spéciale : le bouton nord de la manette ; la touche E, lue à sa place sur le clavier. Au clavier, elle vise
    //     le point du sol sous le curseur, comme l'attaque.
    //   - l'ultime : le bouton de tranche droit de la manette ; la touche R, lue à sa place.
    //   - équiper l'objet du seuil : le bouton de droite de la manette ; la touche F, lue à sa place. Ce n'est pas un geste
    //     du combat : le héros ne le lit pas, le butin du seuil le lit (`ButinDuSeuil`), et aucune de ses liaisons ne sert
    //     aux cinq actions ni à la marche.
    // Une pression se lit à l'image où elle arrive (`Lire`), et aucune n'attend la musique.
    public sealed class EntreesDuHeros : IDisposable
    {
        public readonly InputAction Marche;
        public readonly InputAction Attaque;
        public readonly InputAction Dash;
        public readonly InputAction Parade;
        public readonly InputAction Speciale;
        public readonly InputAction Ultime;
        public readonly InputAction Equiper;

        // Ce que le joueur a fait à cette image.
        public struct Image
        {
            public Vector2 marche;
            public bool attaque, dash, parade, speciale, ultime;
            // L'attaque vient de la souris, ou la spéciale du clavier d'un joueur à la souris : elles visent `pointeur`,
            // en pixels d'écran.
            public bool attaqueALaSouris;
            public bool specialeALaSouris;
            public Vector2 pointeur;
        }

        public EntreesDuHeros()
        {
            Marche = new InputAction("Marche", InputActionType.Value, expectedControlType: "Vector2");
            Marche.AddBinding("<Gamepad>/leftStick");
            Marche.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            Marche.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");

            Attaque = new InputAction("Attaque", InputActionType.Button);
            Attaque.AddBinding("<Gamepad>/buttonWest");
            Attaque.AddBinding("<Mouse>/leftButton");

            Dash = new InputAction("Dash", InputActionType.Button);
            Dash.AddBinding("<Gamepad>/buttonSouth");
            Dash.AddBinding("<Keyboard>/space");

            Parade = new InputAction("Parade", InputActionType.Button);
            Parade.AddBinding("<Gamepad>/leftShoulder");
            Parade.AddBinding("<Mouse>/rightButton");

            Speciale = new InputAction("Speciale", InputActionType.Button);
            Speciale.AddBinding("<Gamepad>/buttonNorth");
            Speciale.AddBinding("<Keyboard>/e");

            Ultime = new InputAction("Ultime", InputActionType.Button);
            Ultime.AddBinding("<Gamepad>/rightShoulder");
            Ultime.AddBinding("<Keyboard>/r");

            Equiper = new InputAction("Equiper", InputActionType.Button);
            Equiper.AddBinding("<Gamepad>/buttonEast");
            Equiper.AddBinding("<Keyboard>/f");
        }

        // Chaque geste du héros et les actions qui le font, pour le contrôle de la manette : chaque action publique y est.
        public IReadOnlyList<GesteDuJoueur> Gestes => new[]
        {
            new GesteDuJoueur("marcher", Marche),
            new GesteDuJoueur("attaquer", Attaque),
            new GesteDuJoueur("dasher", Dash),
            new GesteDuJoueur("parer", Parade),
            new GesteDuJoueur("la spéciale", Speciale),
            new GesteDuJoueur("l'ultime", Ultime),
            new GesteDuJoueur("équiper l'objet du seuil ou acheter à l'étal", Equiper),
        };

        public void Activer()
        {
            Marche.Enable();
            Attaque.Enable();
            Dash.Enable();
            Parade.Enable();
            Speciale.Enable();
            Ultime.Enable();
            Equiper.Enable();
        }

        public void Couper()
        {
            Marche.Disable();
            Attaque.Disable();
            Dash.Disable();
            Parade.Disable();
            Speciale.Disable();
            Ultime.Disable();
            Equiper.Disable();
        }

        public Image Lire()
        {
            var image = new Image
            {
                marche = Marche.ReadValue<Vector2>(),
                attaque = Attaque.WasPressedThisFrame(),
                dash = Dash.WasPressedThisFrame(),
                parade = Parade.WasPressedThisFrame(),
                speciale = Speciale.WasPressedThisFrame(),
                ultime = Ultime.WasPressedThisFrame(),
            };
            if (image.attaque && Attaque.activeControl?.device is Mouse souris)
            {
                image.attaqueALaSouris = true;
                image.pointeur = souris.position.ReadValue();
            }
            // La spéciale pressée au clavier vise le curseur, s'il y a une souris.
            if (image.speciale && Speciale.activeControl?.device is Keyboard && Mouse.current != null)
            {
                image.specialeALaSouris = true;
                image.pointeur = Mouse.current.position.ReadValue();
            }
            return image;
        }

        public void Dispose()
        {
            Marche.Dispose();
            Attaque.Dispose();
            Dash.Dispose();
            Parade.Dispose();
            Speciale.Dispose();
            Ultime.Dispose();
            Equiper.Dispose();
        }
    }
}
