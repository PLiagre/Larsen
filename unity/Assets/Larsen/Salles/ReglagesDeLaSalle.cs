using UnityEngine;

namespace Larsen
{
    // Les chiffres d'une salle en scène : le cercle de départ qui la lance, les repères de ses entrées, l'écart entre deux
    // ennemis qui entrent par la même. Aucun n'a de valeur dans le code : ils vivent dans `ReglagesDeLaSalle.asset`, et
    // un champ à 0 veut dire « non réglé ». Ce que la salle joue (ses vagues, leurs ennemis, leurs instants) vit dans
    // son fichier, lu par le cœur. Les distances sont en mètres.
    [CreateAssetMenu(menuName = "Larsen/Réglages de la salle", fileName = "ReglagesDeLaSalle")]
    public sealed class ReglagesDeLaSalle : ScriptableObject
    {
        [Header("Le cercle de départ")]
        [Tooltip("m : le héros qui entre à cette distance du centre du cercle lance la salle")]
        public float rayonDuDepart;
        [Tooltip("m : la largeur du trait du cercle")]
        public float epaisseurDuCercle;
        [Tooltip("segments : en combien de pans le cercle est découpé")]
        public int segmentsDuCercle;
        [Tooltip("m : au-dessus du sol, pour ne pas s'y confondre")]
        public float hauteurDuCercle;

        [Header("Les entrées")]
        [Tooltip("m : le rayon du repère au sol de chaque entrée")]
        public float rayonDUneEntree;
        [Tooltip("m : l'épaisseur du repère d'une entrée")]
        public float epaisseurDUneEntree;
        [Tooltip("m : quand plusieurs ennemis d'une vague entrent par la même entrée, l'écart entre deux d'entre eux")]
        public float ecartALEntree;
    }
}
