using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Larsen
{
    // Quand le héros tombe (`EstTombe`), la scène recommence : la scène active se recharge, le héros repart avec toute
    // sa vie et l'ennemi à sa place. L'action de recommencer se remplace (`Recommencer`) : un test y met la sienne au
    // lieu de recharger la scène.
    public sealed class Recommencement : MonoBehaviour
    {
        public ControleDuHeros heros;

        // Ce que la chute du héros déclenche ; par défaut, recharger la scène active.
        public Action Recommencer = RechargerLaScene;

        public int Recommencements { get; private set; }

        ControleDuHeros herosBranche;

        void OnEnable() => Brancher();

        void OnDisable() => Debrancher();

        // S'abonne à la chute du héros, une seule fois même si on l'appelle deux fois.
        public void Brancher()
        {
            Debrancher();
            if (heros == null) return;
            herosBranche = heros;
            herosBranche.EstTombe += Tomber;
        }

        void Debrancher()
        {
            if (herosBranche == null) return;
            herosBranche.EstTombe -= Tomber;
            herosBranche = null;
        }

        void Tomber()
        {
            Recommencements++;
            Recommencer?.Invoke();
        }

        static void RechargerLaScene() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
