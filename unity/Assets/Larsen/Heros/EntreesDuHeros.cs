using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Larsen
{
    // Les entrées du héros, par le paquet Input System : la manette et le clavier-souris, toujours actifs ensemble.
    //   - marcher : le stick gauche ; ZQSD, flèches. Les touches se lisent à leur place sur le clavier, pas à leur
    //     lettre : `<Keyboard>/w` est la touche Z d'un clavier AZERTY et la touche W d'un QWERTY.
    //   - attaquer : le bouton ouest de la manette ; le clic gauche, qui vise le point du sol sous le curseur.
    //   - dasher : le bouton sud de la manette ; la barre d'espace.
    //   - parer : la gâchette haute gauche de la manette ; le clic droit.
    // Une pression se lit à l'image où elle arrive (`Lire`), et aucune n'attend la musique.
    public sealed class EntreesDuHeros : IDisposable
    {
        public readonly InputAction Marche;
        public readonly InputAction Attaque;
        public readonly InputAction Dash;
        public readonly InputAction Parade;

        // Ce que le joueur a fait à cette image.
        public struct Image
        {
            public Vector2 marche;
            public bool attaque, dash, parade;
            // L'attaque vient de la souris : elle vise `pointeur`, en pixels d'écran.
            public bool attaqueALaSouris;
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
        }

        public void Activer()
        {
            Marche.Enable();
            Attaque.Enable();
            Dash.Enable();
            Parade.Enable();
        }

        public void Couper()
        {
            Marche.Disable();
            Attaque.Disable();
            Dash.Disable();
            Parade.Disable();
        }

        public Image Lire()
        {
            var image = new Image
            {
                marche = Marche.ReadValue<Vector2>(),
                attaque = Attaque.WasPressedThisFrame(),
                dash = Dash.WasPressedThisFrame(),
                parade = Parade.WasPressedThisFrame(),
            };
            if (image.attaque && Attaque.activeControl?.device is Mouse souris)
            {
                image.attaqueALaSouris = true;
                image.pointeur = souris.position.ReadValue();
            }
            return image;
        }

        public void Dispose()
        {
            Marche.Dispose();
            Attaque.Dispose();
            Dash.Dispose();
            Parade.Dispose();
        }
    }
}
