using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Larsen
{
    // Quand le héros tombe (`EstTombe`), sa chute reste à l'écran `dureeDeLaChute` secondes de jeu, puis la scène
    // recommence, une seule fois : la scène active se recharge, le héros repart avec toute sa vie et l'ennemi à sa place,
    // en attente. Pendant la chute, le héros tombé suspend le combat par lui-même. L'action de recommencer se remplace
    // (`Recommencer`) : un test y met la sienne au lieu de recharger la scène. La durée vient des réglages du héros.
    public sealed class Recommencement : MonoBehaviour
    {
        public ControleDuHeros heros;

        // Ce que la fin de la chute déclenche ; par défaut, recharger la scène active.
        public Action Recommencer = RechargerLaScene;

        public int Recommencements { get; private set; }
        // Le héros est tombé, et la scène n'a pas encore recommencé.
        public bool ChuteEnCours { get; private set; }

        ControleDuHeros herosBranche;
        float resteDeLaChute;

        void OnEnable() => Brancher();

        void OnDisable() => Debrancher();

        void Update() => Avancer(Time.deltaTime);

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

        // Fait passer `dt` secondes de jeu : la chute en cours s'écoule, et la scène recommence quand elle est finie.
        public void Avancer(float dt)
        {
            if (!ChuteEnCours) return;
            resteDeLaChute -= dt;
            if (resteDeLaChute > 0) return;
            ChuteEnCours = false;
            Recommencements++;
            Recommencer?.Invoke();
        }

        void Tomber()
        {
            if (ChuteEnCours) return;
            ChuteEnCours = true;
            resteDeLaChute = heros != null && heros.reglages != null ? heros.reglages.dureeDeLaChute : 0;
        }

        static void RechargerLaScene() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
