using UnityEngine;

namespace Larsen
{
    // Les chiffres de l'affichage du jeu construit : le mode d'écran, la synchronisation verticale, le plafond d'images
    // par seconde et la plus petite taille de texte permise, puis le seuil de cadence de la finition (les images par
    // seconde à tenir et la part des images qui les tiennent). Les quatre premiers règlent l'affichage, que
    // `AffichageDuJeu` lit au lancement ; les deux derniers ne règlent rien, ils jugent la mesure de la cadence. Aucun
    // n'a de valeur dans le code : ils vivent dans `ReglagesDeLAffichage.asset`.
    [CreateAssetMenu(menuName = "Larsen/Réglages de l'affichage", fileName = "ReglagesDeLAffichage")]
    public sealed class ReglagesDeLAffichage : ScriptableObject
    {
        [Tooltip("le mode d'écran au lancement : le plein écran fenêtré prend la taille native de l'écran")]
        public FullScreenMode modeDEcran = FullScreenMode.FullScreenWindow;
        [Tooltip("le nombre d'images de l'écran par image du jeu : 1 suit le rythme de l'écran, au moins 1")]
        public int synchronisationVerticale = 1;
        [Tooltip("images par seconde : le plafond de la cadence du jeu, au-dessus de 0")]
        public int imagesParSecondeAuPlus = 60;
        [Tooltip("pixels : la plus petite taille de texte permise à l'écran, au-dessus de 0")]
        public int tailleMinimaleDuTexte = 12;
        [Tooltip("images par seconde : le seuil de la finition, mesuré sans synchronisation verticale ni plafond, au-dessus de 0")]
        public int imagesParSecondeAuMoins;
        [Tooltip("part des images (entre 0 et 1) qui doivent tenir le seuil `imagesParSecondeAuMoins`")]
        public float partDesImagesTenues;
    }
}
