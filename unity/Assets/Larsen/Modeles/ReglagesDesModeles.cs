using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Les réglages du chemin des modèles : la marge du saut de pose d'une boucle, la cadence à laquelle une animation
    // est lue pour la mesurer, et le nom du dossier de Modeles/ que le héros porte. Aucun n'a de valeur dans le code :
    // ils vivent dans `ReglagesDesModeles.asset`.
    [CreateAssetMenu(menuName = "Larsen/Réglages des modèles", fileName = "ReglagesDesModeles")]
    public sealed class ReglagesDesModeles : ScriptableObject
    {
        [Tooltip("fois : entre la dernière et la première image d'une boucle, le plus grand écart d'un os ne dépasse pas cette marge fois le plus grand écart entre deux images voisines, au moins 1")]
        public float margeDuSautDePose;
        [Tooltip("images par seconde : la cadence à laquelle une animation est lue pour mesurer son saut de pose, au-dessus de 0")]
        public int imagesParSecondeDeLaMesure;
        [Tooltip("le nom du dossier de Modeles/ que le héros portera : ce dossier doit porter les neuf gestes d'un héros et leur calage")]
        public string heros;

        // Ce qui rend ces réglages faux, une ligne par champ fautif ; vide s'ils sont bons.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            if (!(margeDuSautDePose >= 1)) fautes.Add("margeDuSautDePose : " + margeDuSautDePose + ", il faut au moins 1");
            if (imagesParSecondeDeLaMesure <= 0) fautes.Add("imagesParSecondeDeLaMesure : " + imagesParSecondeDeLaMesure + ", il faut plus de 0");
            if (string.IsNullOrWhiteSpace(heros)) fautes.Add("heros : « " + heros + " », il faut le nom d'un dossier de Modeles/");
            return fautes;
        }
    }
}
