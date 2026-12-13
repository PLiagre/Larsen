using System;
using UnityEngine;

namespace Larsen
{
    // Une ligne du banc de réglage : un chiffre d'une donnée du jeu, que le propriétaire change en jouant. Elle nomme la
    // donnée (`asset`), le chemin du champ dans cette donnée (`champ`, `champ.sous` ou `champ[i].sous`), le pas d'un cran, les
    // bornes où le chiffre reste, et le chemin du plafond que la donnée porte pour lui (vide s'il n'en a pas) : le chiffre ne
    // le dépasse jamais, même si le maximum de la ligne le dépasse.
    [Serializable]
    public struct LigneDuBanc
    {
        [Tooltip("le nom du chiffre à l'écran du banc")]
        public string nom;
        [Tooltip("la donnée qui porte le chiffre")]
        public ScriptableObject asset;
        [Tooltip("le chemin du champ dans la donnée : `champ`, `champ.sous`, `champ[i].sous` ; un nombre décimal")]
        public string champ;
        [Tooltip("ce qu'un cran ajoute ou retire au chiffre ; plus que 0")]
        public float pas;
        [Tooltip("le plus petit chiffre que le banc permet ; plus que 0, car 0 veut dire « non réglé »")]
        public float minimum;
        [Tooltip("le plus grand chiffre que le banc permet ; jamais au-dessus du plafond de la donnée")]
        public float maximum;
        [Tooltip("le chemin, dans la même donnée, du plafond de ce chiffre ; vide s'il n'en a pas")]
        public string plafond;
    }

    // Les réglages du banc de réglage, l'outil du propriétaire : s'il est allumé, la liste des chiffres qu'il montre, le
    // fichier où il écrit ceux qui ont changé, et sa mise en page. Éteint, aucune touche ne l'ouvre et aucun écran n'existe.
    // Le fichier se pose à côté de l'exécutable du build. Tailles et marges en pixels de référence de la toile, couleurs
    // froides, jamais celle du danger.
    [CreateAssetMenu(menuName = "Larsen/Réglages du banc", fileName = "ReglagesDuBanc")]
    public sealed class ReglagesDuBanc : ScriptableObject
    {
        [Tooltip("vrai : le banc s'ouvre d'une touche et relit son fichier au lancement ; faux : rien n'existe")]
        public bool allume;
        [Tooltip("le nom du fichier texte où le banc écrit les chiffres qui diffèrent du livré, à côté de l'exécutable")]
        public string nomDuFichier;
        [Tooltip("les chiffres que le banc montre, un par ligne, dans l'ordre de l'écran")]
        public LigneDuBanc[] lignes;

        [Header("La mise en page")]
        [Tooltip("pixels : la distance du panneau au bord droit de l'écran")]
        public float margeDuBanc;
        [Tooltip("pixels : la largeur du panneau ; étroit, pour que le combat se lise à côté")]
        public float largeurDuBanc;
        [Tooltip("pixels : l'espace entre le bord du panneau et son texte, sur les quatre côtés")]
        public float rembourrageDuBanc;
        [Tooltip("rangées de lignes montrées à la fois ; la fenêtre suit la ligne choisie")]
        public int rangeesMontrees;
        [Tooltip("rangées montrées au-dessus de la ligne choisie, tant que la liste le permet : la fenêtre la garde à cette place")]
        public int rangeesAuDessusDuChoix;
        [Tooltip("rangées de texte que la ligne des touches se réserve, sous les lignes")]
        public int rangeesDeLAide;
        [Tooltip("points : la taille du texte du panneau")]
        public int tailleDuTexte;
        [Tooltip("pixels : la hauteur d'une rangée de texte")]
        public float hauteurDUneRangee;
        [Tooltip("pixels : l'espace entre le bas du bandeau de l'arène et le haut du panneau")]
        public float ecartSousLeBandeau;
        [Tooltip("couleur du fond du panneau : froide et sombre, jamais celle du danger")]
        public Color couleurDuFond;
        [Tooltip("couleur du texte d'une ligne : froide, jamais rouge")]
        public Color couleurDuTexte;
        [Tooltip("couleur de la ligne choisie : claire et froide")]
        public Color couleurDeLaLigneChoisie;
        [Tooltip("couleur d'un chiffre qui diffère du livré : froide, jamais celle du danger")]
        public Color couleurDuChiffreChange;
    }
}
