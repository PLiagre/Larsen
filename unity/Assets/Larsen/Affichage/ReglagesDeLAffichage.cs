using UnityEngine;

namespace Larsen
{
    // Les chiffres de l'affichage du jeu construit : le mode d'écran, la synchronisation verticale, le plafond d'images
    // par seconde et la plus petite taille de texte permise. Aucun n'a de valeur dans le code : ils vivent dans
    // `ReglagesDeLAffichage.asset`, que `AffichageDuJeu` lit au lancement.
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
    }
}
