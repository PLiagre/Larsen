using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Les réglages du chemin des modèles : la marge du saut de pose d'une boucle, la cadence à laquelle une animation
    // est lue pour la mesurer, le nom du dossier de Modeles/ que le héros porte, et les fondus du héros sur son squelette
    // avec la marge de leur saut de pose. Aucun n'a de valeur dans le code : ils vivent dans `ReglagesDesModeles.asset`.
    [CreateAssetMenu(menuName = "Larsen/Réglages des modèles", fileName = "ReglagesDesModeles")]
    public sealed class ReglagesDesModeles : ScriptableObject
    {
        [Tooltip("fois : entre la dernière et la première image d'une boucle, le plus grand écart d'un os ne dépasse pas cette marge fois le plus grand écart entre deux images voisines, au moins 1")]
        public float margeDuSautDePose;
        [Tooltip("images par seconde : la cadence à laquelle une animation est lue pour mesurer son saut de pose, au-dessus de 0")]
        public int imagesParSecondeDeLaMesure;
        [Tooltip("le nom du dossier de Modeles/ que le héros porte : ce dossier doit porter les neuf gestes d'un héros et leur calage")]
        public string heros;
        [Tooltip("secondes de jeu : le fondu d'un geste vers une action (l'attaque, la spéciale, l'ultime, le dash, la parade, le coup reçu, la chute), au-dessus de 0")]
        public float fonduVersUnGeste;
        [Tooltip("secondes de jeu : le fondu d'un geste vers le repos ou la course, au-dessus de 0")]
        public float fonduVersLeRepos;
        [Tooltip("fois : pendant un fondu, aucun os ne tourne en une image de plus que cette marge fois le plus grand écart entre deux images voisines des deux animations, au moins 1")]
        public float margeDuFondu;

        // Ce qui rend ces réglages faux, une ligne par champ fautif ; vide s'ils sont bons.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            if (!(margeDuSautDePose >= 1)) fautes.Add("margeDuSautDePose : " + margeDuSautDePose + ", il faut au moins 1");
            if (imagesParSecondeDeLaMesure <= 0) fautes.Add("imagesParSecondeDeLaMesure : " + imagesParSecondeDeLaMesure + ", il faut plus de 0");
            if (string.IsNullOrWhiteSpace(heros)) fautes.Add("heros : « " + heros + " », il faut le nom d'un dossier de Modeles/");
            if (!(fonduVersUnGeste > 0)) fautes.Add("fonduVersUnGeste : " + fonduVersUnGeste + " s, il faut plus de 0");
            if (!(fonduVersLeRepos > 0)) fautes.Add("fonduVersLeRepos : " + fonduVersLeRepos + " s, il faut plus de 0");
            if (!(margeDuFondu >= 1)) fautes.Add("margeDuFondu : " + margeDuFondu + ", il faut au moins 1");
            return fautes;
        }
    }
}
