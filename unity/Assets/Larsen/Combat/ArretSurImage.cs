using UnityEngine;

namespace Larsen
{
    // L'arrêt sur image d'un coup porté : pendant sa durée, le temps du jeu ne passe plus. Deux coups de suite ne
    // l'allongent pas : il repart pour sa durée, sans s'additionner. Une pression du joueur le lève (`Lever`),
    // pour que l'action parte à son image.
    public sealed class ArretSurImage
    {
        float restant;

        public bool EnCours => restant > 0;
        // Les secondes d'arrêt qui restent ; 0 hors d'un arrêt.
        public float Restant => restant;

        public void Declencher(float duree) => restant = Mathf.Max(restant, duree);

        public void Lever() => restant = 0;

        // Le temps du jeu qui passe pendant `dt` secondes : 0 tant que l'arrêt dure, puis ce qui le dépasse.
        public float Filtrer(float dt)
        {
            if (restant <= 0) return dt;
            if (dt <= restant)
            {
                restant -= dt;
                return 0;
            }
            float reste = dt - restant;
            restant = 0;
            return reste;
        }
    }
}
