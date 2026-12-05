using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Les chiffres du rendu à contours, communs à tout modèle passé par `Modeles/` : l'épaisseur et la couleur du contour,
    // le seuil où la lumière passe à l'ombre et la part du ton que garde l'ombre. Aucun n'a de valeur dans le code : ils
    // vivent dans `ReglagesDuRendu.asset`, que `RenduAContours` pose en variables globales du shader « Larsen/AContours ».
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

        // Ce qui rend ces réglages faux, une ligne par champ fautif ; vide s'ils sont bons.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            if (!(epaisseurDuContour > 0)) fautes.Add("epaisseurDuContour : " + epaisseurDuContour + " m, il faut plus de 0");
            if (!(seuilDeLOmbre > 0 && seuilDeLOmbre < 1)) fautes.Add("seuilDeLOmbre : " + seuilDeLOmbre + ", il faut entre 0 et 1 exclus");
            if (!(partDeLOmbre > 0 && partDeLOmbre < 1)) fautes.Add("partDeLOmbre : " + partDeLOmbre + ", il faut entre 0 et 1 exclus");
            if (couleurDuContour.a < 1) fautes.Add("couleurDuContour : alpha " + couleurDuContour.a + ", le contour est opaque");
            return fautes;
        }
    }
}
