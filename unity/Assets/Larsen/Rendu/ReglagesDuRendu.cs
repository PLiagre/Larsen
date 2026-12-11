using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Les chiffres du rendu à contours, communs à tout modèle passé par `Modeles/` ou par le Studio : l'épaisseur et la
    // couleur du contour, le seuil où la lumière passe à l'ombre, la part du ton que garde l'ombre, et l'éclair du coup reçu
    // (sa couleur, et la part du ton qu'il remplace). Aucun n'a de valeur dans le code : ils vivent dans
    // `ReglagesDuRendu.asset`, que `RenduAContours` pose en variables globales du shader « Larsen/AContours ».
    [CreateAssetMenu(menuName = "Larsen/Réglages du rendu", fileName = "ReglagesDuRendu")]
    public sealed class ReglagesDuRendu : ScriptableObject
    {
        [Tooltip("m : l'épaisseur du contour autour du modèle, au-dessus de 0")]
        public float epaisseurDuContour;
        [Tooltip("part de la lumière (demi-Lambert × ombre portée), entre 0 et 1 exclus : au-dessus, le ton ; en dessous, l'ombre")]
        public float seuilDeLOmbre;
        [Tooltip("part du ton que garde l'ombre, entre 0 et 1 exclus")]
        public float partDeLOmbre;
        [Tooltip("la couleur du contour : sombre et froide, jamais celle du danger")]
        public Color couleurDuContour;
        [Tooltip("la couleur que l'éclair d'un coup reçu mêle au ton du corps touché, texture comprise : jamais celle du danger")]
        public Color couleurDeLEclair;
        [Tooltip("part du ton que l'éclair remplace par sa couleur, au-dessus de 0 et jusqu'à 1 (le corps entier de la couleur de l'éclair)")]
        public float partDeLEclair;

        // Ce qui rend ces réglages faux, une ligne par champ fautif ; vide s'ils sont bons.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            if (!(epaisseurDuContour > 0)) fautes.Add("epaisseurDuContour : " + epaisseurDuContour + " m, il faut plus de 0");
            if (!(seuilDeLOmbre > 0 && seuilDeLOmbre < 1)) fautes.Add("seuilDeLOmbre : " + seuilDeLOmbre + ", il faut entre 0 et 1 exclus");
            if (!(partDeLOmbre > 0 && partDeLOmbre < 1)) fautes.Add("partDeLOmbre : " + partDeLOmbre + ", il faut entre 0 et 1 exclus");
            if (couleurDuContour.a < 1) fautes.Add("couleurDuContour : alpha " + couleurDuContour.a + ", le contour est opaque");
            if (couleurDeLEclair.a < 1) fautes.Add("couleurDeLEclair : alpha " + couleurDeLEclair.a + ", l'éclair est opaque");
            if (!(partDeLEclair > 0 && partDeLEclair <= 1)) fautes.Add("partDeLEclair : " + partDeLEclair + ", il faut au-dessus de 0 et jusqu'à 1");
            return fautes;
        }
    }
}
