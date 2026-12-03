using UnityEngine;

namespace Larsen
{
    // Les chiffres du butin en scène : où l'objet est posé sur le seuil, la couleur et la note de chaque rareté, la carte
    // qui le décrit, les cases de l'équipement sous le combo et les rangées de la pause. Aucun n'a de valeur dans le
    // code : ils vivent dans `ReglagesDuButin.asset`, et un champ à 0 veut dire « non réglé ». Ce que sont les objets
    // (leurs raretés, leurs couches) vit dans leur fichier, lu par le cœur. Les distances sont en mètres, les tailles
    // d'écran en pixels, les notes en hertz. Les tableaux ont un élément par rareté, dans l'ordre commun, rare, légendaire.
    [CreateAssetMenu(menuName = "Larsen/Réglages du butin", fileName = "ReglagesDuButin")]
    public sealed class ReglagesDuButin : ScriptableObject
    {
        [Header("Le seuil")]
        [Tooltip("m : devant la porte, dans la salle, où l'objet est posé")]
        public float distanceDuSeuil;
        [Tooltip("m : à plat, de centre à centre ; à cette distance le héros voit la carte et peut équiper")]
        public float rayonDuButin;
        [Tooltip("m : le côté de la forme posée au sol")]
        public float tailleDeLObjet;
        [Tooltip("m : le centre de la forme au-dessus du sol")]
        public float hauteurDeLObjet;

        [Header("Les raretés")]
        [Tooltip("la couleur de chaque rareté, dans l'ordre commun, rare, légendaire : froide, jamais celle du danger")]
        public Color[] couleursDesRaretes;
        [Tooltip("Hz : la note qui sonne quand on équipe un objet de chaque rareté, dans l'ordre commun, rare, légendaire")]
        public float[] frequencesDesRaretes;

        [Header("La note")]
        [Tooltip("× la note : la fréquence du second partiel, joué avec la note")]
        public float rapportDuPartielDeLaNote;
        [Tooltip("s : la durée de la note")]
        public float dureeDeLaNote;
        [Tooltip("part de la pleine échelle : le volume de la note")]
        public float volumeDeLaNote;

        [Header("La carte")]
        [Tooltip("px : la largeur de la carte de l'objet")]
        public float largeurDeLaCarte;
        [Tooltip("px : la hauteur de la carte de l'objet")]
        public float hauteurDeLaCarte;
        [Tooltip("px : entre le bord de l'écran et la carte")]
        public float margeDeLaCarte;
        [Tooltip("points : la taille du texte de la carte")]
        public int tailleDuTexteDeLaCarte;
        [Tooltip("la couleur du fond de la carte : froide, jamais celle du danger")]
        public Color couleurDuFondDeLaCarte;
        [Tooltip("la couleur du texte de la carte : froide, jamais celle du danger")]
        public Color couleurDuTexteDeLaCarte;
        [Tooltip("la couleur du mot « nouveau » sur la carte d'un objet jamais vu : froide, jamais celle du danger")]
        public Color couleurDeLaMarqueNouveau;

        [Header("Les cases")]
        [Tooltip("px : le côté d'une case de l'équipement")]
        public float coteDUneCase;
        [Tooltip("px : l'écart entre deux cases")]
        public float ecartEntreLesCases;
        [Tooltip("px : entre le bas de la rangée du combo et le haut des cases")]
        public float ecartSousLaRangee;
        [Tooltip("la couleur d'une case sans objet : froide, jamais celle du danger")]
        public Color couleurDUneCaseVide;

        [Header("L'objet gardé, sur l'écran de mort et l'écran de fin")]
        [Tooltip("unités de la toile (un pixel à la hauteur de référence) : le côté de la case d'un objet porté")]
        public float coteDUneCaseGardee;
        [Tooltip("unités de la toile : la largeur de la place d'un objet porté, celle de son nom")]
        public float largeurDUnePlaceGardee;
        [Tooltip("unités de la toile : l'écart entre deux places")]
        public float ecartEntreLesPlacesGardees;
        [Tooltip("unités de la toile : l'épaisseur du cadre autour de la case de l'objet choisi")]
        public float epaisseurDuCadreDuChoix;
        [Tooltip("unités de la toile : entre le bas du cadre et le haut du nom")]
        public float ecartSousLaCaseGardee;
        [Tooltip("rangées : les rangées de texte réservées au nom d'un objet porté")]
        public int rangeesDuNomGarde;
        [Tooltip("unités de la toile : la hauteur d'une rangée du nom")]
        public float hauteurDUneRangeeDuNomGarde;
        [Tooltip("la couleur du cadre autour de l'objet choisi : froide, jamais celle du danger")]
        public Color couleurDuCadreDuChoix;

        [Header("La pause")]
        [Tooltip("rangées : les rangées de texte réservées aux emplacements dans la pause, une par emplacement")]
        public int rangeesDesEmplacements;

        [Header("Le répertoire, dans la pause")]
        [Tooltip("unités de la toile (un pixel à la hauteur de référence) : le côté de la case d'un objet sur la page du répertoire")]
        public float coteDUneCaseDuRepertoire;
        [Tooltip("unités de la toile : la largeur de la place d'un objet sur la page du répertoire, celle de son nom")]
        public float largeurDUnePlaceDuRepertoire;
        [Tooltip("unités de la toile : l'écart entre deux places d'une même rangée")]
        public float ecartEntreLesPlacesDuRepertoire;
        [Tooltip("unités de la toile : entre le bas de la case et le haut du nom")]
        public float ecartSousLaCaseDuRepertoire;
        [Tooltip("unités de la toile : l'écart entre deux rangées d'emplacements")]
        public float ecartEntreLesRangeesDuRepertoire;
        [Tooltip("rangées : les rangées de texte réservées au nom d'un objet, à la hauteur de rangée et à la taille de texte de la page")]
        public int rangeesDuNomDuRepertoire;
        [Tooltip("la couleur de la case d'un objet que le joueur ne connaît pas encore : froide, jamais celle du danger")]
        public Color couleurDUnObjetInconnu;
    }
}
