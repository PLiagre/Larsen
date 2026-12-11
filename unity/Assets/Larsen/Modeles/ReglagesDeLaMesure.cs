using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Les réglages de la mesure du calage (`MesureDuCalage`) : ce qui, dans les animations d'un personnage qui ne disent pas
    // leurs repères, fait le coup, la garde et le pas posé. Aucun n'a de valeur dans le code : ils vivent dans
    // `ReglagesDeLaMesure.asset`. La cadence de lecture est celle des réglages des modèles (`imagesParSecondeDeLaMesure`).
    [CreateAssetMenu(menuName = "Larsen/Réglages de la mesure du calage", fileName = "ReglagesDeLaMesure")]
    public sealed class ReglagesDeLaMesure : ScriptableObject
    {
        [Tooltip("part du pic, entre 0 et 1 exclus : le coup dure, autour de l'image où la pointe de l'arme va le plus vite, tant qu'elle va au moins à cette part de ce pic")]
        public float partDuPicDuCoup;
        [Tooltip("part de la course, entre 0 et 1 exclus : la garde est levée tant que la main la plus haute dépasse cette part de sa course au-dessus du bassin, de sa place la plus basse à la plus haute")]
        public float partDeLaGarde;
        [Tooltip("mètres, au-dessus de 0 : un pied est posé quand il est à moins de cette hauteur de sa place la plus basse dans le cycle")]
        public float hauteurDuPiedPose;

        // Ce qui rend ces réglages faux, une ligne par champ fautif ; vide s'ils sont bons.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            if (!(partDuPicDuCoup > 0 && partDuPicDuCoup < 1)) fautes.Add("partDuPicDuCoup : " + partDuPicDuCoup + ", il faut entre 0 et 1 exclus");
            if (!(partDeLaGarde > 0 && partDeLaGarde < 1)) fautes.Add("partDeLaGarde : " + partDeLaGarde + ", il faut entre 0 et 1 exclus");
            if (!(hauteurDuPiedPose > 0)) fautes.Add("hauteurDuPiedPose : " + hauteurDuPiedPose + " m, il faut plus de 0");
            return fautes;
        }
    }
}
