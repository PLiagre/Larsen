using UnityEngine;

namespace Larsen
{
    // Les chiffres de la run à l'écran : le compteur de la bourse à droite des cases de l'équipement, la note qui sonne
    // quand la bourse gagne, et les mots qui se lisent au-dessus des portes. Aucun n'a de valeur dans le code : ils vivent
    // dans `ReglagesDeLaRun.asset`, et un champ à 0 veut dire « non réglé ». Ce que gagne la bourse vit dans le fichier de
    // run, lu par le cœur. Les distances sont en mètres, les tailles d'écran en pixels, les tailles de texte en points, la
    // note en hertz.
    [CreateAssetMenu(menuName = "Larsen/Réglages de la run", fileName = "ReglagesDeLaRun")]
    public sealed class ReglagesDeLaRun : ScriptableObject
    {
        [Header("Le compteur de la bourse")]
        [Tooltip("px : entre la droite de la dernière case de l'équipement et le compteur")]
        public float ecartALaDroiteDesCases;
        [Tooltip("px : la largeur du compteur")]
        public float largeurDuCompteur;
        [Tooltip("points : la taille du texte du compteur")]
        public int tailleDuTexteDuCompteur;
        [Tooltip("la couleur du texte du compteur : froide, jamais celle du danger")]
        public Color couleurDuCompteur;

        [Header("La note de la bourse")]
        [Tooltip("Hz : la note qui sonne quand la bourse gagne du cuivre ; distincte de celles des raretés")]
        public float frequenceDeLaNote;
        [Tooltip("× la note : la fréquence du second partiel, joué avec la note")]
        public float rapportDuPartielDeLaNote;
        [Tooltip("s : la durée de la note")]
        public float dureeDeLaNote;
        [Tooltip("part de la pleine échelle : le volume de la note")]
        public float volumeDeLaNote;

        [Header("Les mots des portes")]
        [Tooltip("points : la taille du texte des mots au-dessus des portes")]
        public int tailleDuTexteDesMots;
        [Tooltip("m : la hauteur des mots au-dessus du centre de la porte")]
        public float hauteurDesMots;
        [Tooltip("px : entre un mot et le bord de son fond")]
        public float rembourrageDesMots;
        [Tooltip("px : la largeur du fond d'un mot, jamais mesurée sur le texte")]
        public float largeurDUnMot;
        [Tooltip("px : la hauteur du fond d'un mot, jamais mesurée sur le texte")]
        public float hauteurDUnMot;
        [Tooltip("px : l'écart gardé entre un mot et l'interface ou le bord de l'écran")]
        public float margeDesMots;
        [Tooltip("la couleur du texte des mots : froide, jamais celle du danger")]
        public Color couleurDesMots;
        [Tooltip("la couleur du fond des mots : froide et sombre, jamais celle du danger")]
        public Color couleurDuFondDesMots;
    }
}
