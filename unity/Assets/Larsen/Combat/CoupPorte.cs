using UnityEngine;

namespace Larsen
{
    // Ce qu'un coup porté par le héros fait au corps de la cible qu'il touche, en plus de ses dégâts : sa force, son sens au
    // sol (du héros vers la cible, de longueur 1), la part du recul du type touché que sa ligne d'impact donne, et l'arrêt
    // sur image de sa ligne, en secondes. La part et l'arrêt sont déjà sous leurs plafonds : la cible les prend tels quels.
    // Un arrêt de 0 ne fige rien.
    public readonly struct CoupPorte
    {
        public readonly ForceDuCoup force;
        public readonly Vector2 sens;
        public readonly float partDuRecul;
        public readonly float arret;

        public CoupPorte(ForceDuCoup force, Vector2 sens, float partDuRecul, float arret)
        {
            this.force = force;
            this.sens = sens;
            this.partDuRecul = partDuRecul;
            this.arret = arret;
        }
    }
}
