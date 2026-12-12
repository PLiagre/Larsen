using UnityEngine;

namespace Larsen
{
    // Pose les réglages du rendu à contours en variables globales du shader « Larsen/AContours » : tout modèle qui porte
    // cette matière lit les mêmes chiffres, ceux de `ReglagesDuRendu.asset`, jamais ceux du code.
    //   - Dans le jeu, avant la première scène.
    //   - Dans l'éditeur, après chaque rechargement du code : la vue de la scène, les tests et la capture voient le
    //     rendu réglé sans entrer en jeu.
    public static class RenduAContours
    {
        // Le nom du shader, et le chemin des réglages sous un dossier `Resources`, sans extension.
        public const string NOM_DU_SHADER = "Larsen/AContours";
        public const string CHEMIN_DANS_RESOURCES = "ReglagesDuRendu";

        public static readonly int EPAISSEUR_DU_CONTOUR = Shader.PropertyToID("_LarsenEpaisseurDuContour");
        public static readonly int SEUIL_DE_L_OMBRE = Shader.PropertyToID("_LarsenSeuilDeLOmbre");
        public static readonly int PART_DE_L_OMBRE = Shader.PropertyToID("_LarsenPartDeLOmbre");
        public static readonly int COULEUR_DU_CONTOUR = Shader.PropertyToID("_LarsenCouleurDuContour");
        public static readonly int COULEUR_DE_L_ECLAIR = Shader.PropertyToID("_LarsenCouleurDeLEclair");
        public static readonly int PART_DE_L_ECLAIR = Shader.PropertyToID("_LarsenPartDeLEclair");

        // Les derniers réglages posés : `EclairDuCoup` y lit l'éclair des matières qui ne sont pas à contours. Nul tant que
        // rien n'est posé.
        public static ReglagesDuRendu ReglagesPoses { get; private set; }

        // Pose `reglages` ; rend vrai s'ils sont posés. Des réglages nuls ne changent rien : le journal le dit et la
        // fonction rend faux.
        public static bool Appliquer(ReglagesDuRendu reglages)
        {
            if (reglages == null)
            {
                Debug.LogError("RENDU : aucun réglage du rendu à contours, les variables du shader restent telles quelles.");
                return false;
            }
            Shader.SetGlobalFloat(EPAISSEUR_DU_CONTOUR, reglages.epaisseurDuContour);
            Shader.SetGlobalFloat(SEUIL_DE_L_OMBRE, reglages.seuilDeLOmbre);
            Shader.SetGlobalFloat(PART_DE_L_OMBRE, reglages.partDeLOmbre);
            Shader.SetGlobalColor(COULEUR_DU_CONTOUR, CouleurPourLeShader(reglages.couleurDuContour));
            Shader.SetGlobalColor(COULEUR_DE_L_ECLAIR, CouleurPourLeShader(reglages.couleurDeLEclair));
            Shader.SetGlobalFloat(PART_DE_L_ECLAIR, reglages.partDeLEclair);
            ReglagesPoses = reglages;
            return true;
        }

        // La couleur telle que le shader doit la lire : une variable globale ne passe pas en linéaire comme une couleur de
        // matière, elle y passe ici quand le projet rend en linéaire.
        public static Color CouleurPourLeShader(Color couleur) =>
            QualitySettings.activeColorSpace == ColorSpace.Linear ? couleur.linear : couleur;

        // Les réglages livrés, posés.
        public static bool AppliquerLesReglagesLivres() => Appliquer(Resources.Load<ReglagesDuRendu>(CHEMIN_DANS_RESOURCES));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void AuLancement() => AppliquerLesReglagesLivres();

#if UNITY_EDITOR
        // Après un rechargement du code, une fois la base des assets prête : un chargement plus tôt peut ne rien trouver.
        [UnityEditor.InitializeOnLoadMethod]
        static void DansLEditeur() => UnityEditor.EditorApplication.delayCall += () => AppliquerLesReglagesLivres();
#endif
    }
}
