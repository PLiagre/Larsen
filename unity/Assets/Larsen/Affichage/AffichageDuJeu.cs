using UnityEngine;

namespace Larsen
{
    // L'affichage du jeu construit : la synchronisation verticale, le plafond d'images par seconde, puis le plein écran à
    // la taille native de l'écran. Les chiffres viennent de `ReglagesDeLAffichage`, jamais du code.
    public static class AffichageDuJeu
    {
        // Le chemin des réglages sous un dossier `Resources`, sans extension.
        public const string CHEMIN_DANS_RESOURCES = "ReglagesDeLAffichage";

        // Règle l'affichage d'après `reglages` ; rend vrai s'ils sont appliqués. Des réglages nuls ne changent rien : le
        // journal le dit et la fonction rend faux. La résolution ne se règle que dans le jeu construit : dans l'éditeur,
        // `Screen.SetResolution` toucherait la vue du jeu sans sens.
        public static bool Appliquer(ReglagesDeLAffichage reglages)
        {
            if (reglages == null)
            {
                Debug.LogError("AFFICHAGE : aucun réglage de l'affichage, l'affichage reste tel quel.");
                return false;
            }
            QualitySettings.vSyncCount = reglages.synchronisationVerticale;
            Application.targetFrameRate = reglages.imagesParSecondeAuPlus;
            if (!Application.isEditor)
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, reglages.modeDEcran);
            return true;
        }

        // Au lancement du jeu construit, avant la première scène : charge les réglages livrés et les applique. L'éditeur, la
        // capture et les tests ne changent pas l'affichage de la machine : ils sortent d'ici sans rien toucher.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void AuLancement()
        {
            if (Application.isEditor) return;
            Appliquer(Resources.Load<ReglagesDeLAffichage>(CHEMIN_DANS_RESOURCES));
        }
    }
}
