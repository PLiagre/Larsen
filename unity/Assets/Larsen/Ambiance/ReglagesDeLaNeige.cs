using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Les chiffres de la neige qui tombe sur l'arène : sa densité, la taille et l'opacité d'un flocon, chacune sous son
    // plafond, sa vitesse de chute, sa couleur, et le volume d'où elle tombe. Aucun n'a de valeur dans le code : ils vivent
    // dans `ReglagesDeLaNeige.asset`. Un nombre à 0 veut dire « non réglé » ; une couleur d'alpha 0 aussi. L'opacité est à
    // part de la couleur, dont l'alpha vaut 1.
    [CreateAssetMenu(menuName = "Larsen/Réglages de la neige", fileName = "ReglagesDeLaNeige")]
    public sealed class ReglagesDeLaNeige : ScriptableObject
    {
        [Header("Les flocons")]
        [Tooltip("flocons par seconde, sur tout le volume")]
        public float densite;
        [Tooltip("flocons par seconde : le plafond de la densité, jamais dépassé")]
        public float densiteMaximale;
        [Tooltip("m : le côté d'un flocon")]
        public float taille;
        [Tooltip("m : le plafond de la taille d'un flocon, jamais dépassé")]
        public float tailleMaximale;
        [Tooltip("part, de 0 à 1 : l'opacité d'un flocon")]
        public float opacite;
        [Tooltip("part, au plus 1 : le plafond de l'opacité d'un flocon, sous celle de la zone du danger")]
        public float opaciteMaximale;
        [Tooltip("m/s : la vitesse de chute d'un flocon")]
        public float vitesseDeChute;
        [Tooltip("la couleur d'un flocon, opaque (l'opacité est à part) : froide, jamais celle du danger")]
        public Color couleur;

        [Header("Le volume")]
        [Tooltip("m : le côté du carré d'où la neige tombe, centré sur la neige de la scène ; il couvre la salle et le bord du champ")]
        public float coteDuVolume;
        [Tooltip("m : la hauteur d'où un flocon tombe jusqu'au sol, sous la caméra")]
        public float hauteurDeChute;

        // Le temps qu'un flocon met à tomber jusqu'au sol, en secondes ; 0 si la chute n'est pas réglée.
        public float DureeDeChute => vitesseDeChute > 0 && hauteurDeChute > 0 ? hauteurDeChute / vitesseDeChute : 0;

        static void Positif(string champ, float valeur, List<string> fautes)
        {
            if (!(valeur > 0)) fautes.Add(champ + " (" + valeur + ") n'est pas réglé : il doit être au-dessus de 0");
        }

        static void SousLePlafond(string champ, float valeur, string plafond, float maximum, List<string> fautes)
        {
            Positif(champ, valeur, fautes);
            Positif(plafond, maximum, fautes);
            if (valeur > 0 && maximum > 0 && valeur > maximum) fautes.Add(champ + " (" + valeur + ") dépasse son plafond " + plafond + " (" + maximum + ")");
        }

        // Ce qui manque à la neige pour tomber ; une phrase par faute, qui nomme le champ. Vide si tout est réglé.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            SousLePlafond("densite", densite, "densiteMaximale", densiteMaximale, fautes);
            SousLePlafond("taille", taille, "tailleMaximale", tailleMaximale, fautes);
            SousLePlafond("opacite", opacite, "opaciteMaximale", opaciteMaximale, fautes);
            if (opaciteMaximale > 1) fautes.Add("opaciteMaximale (" + opaciteMaximale + ") dépasse 1 : une opacité est une part");
            Positif("vitesseDeChute", vitesseDeChute, fautes);
            if (!(couleur.a > 0)) fautes.Add("couleur n'est pas réglée (alpha 0)");
            Positif("coteDuVolume", coteDuVolume, fautes);
            Positif("hauteurDeChute", hauteurDeChute, fautes);
            return fautes;
        }
    }
}
