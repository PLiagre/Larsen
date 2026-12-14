using System;
using UnityEngine;

namespace Larsen
{
    // Un coup de la suite de l'attaque, ou le coup de dash, tel que les réglages du héros le déclarent : ses trois durées,
    // sa portée, son demi-angle, ses dégâts, son avancée et sa ligne d'impact, qui porte sa force (un coup repousse, un
    // coup fort projette) ; le sifflement de sa lame ; les éclats qu'il fait partir de chaque cible, et sa traînée de lame : la pointe va d'un angle
    // et d'un rayon de départ à un angle et un rayon d'arrivée, pendant la fenêtre du coup ; le style du chiffre de ses
    // dégâts, son échelle et son or, que `ReglagesDuHeros.FautesDesChiffres` déclare s'il manque. Un chiffre à 0 veut dire
    // « non réglé ».
    [Serializable]
    public struct CoupDeLaSuite
    {
        [Tooltip("s : de la pression au coup ; le héros y avance de l'avancée")]
        public float elan;
        [Tooltip("s : la fenêtre où le coup touche ; le héros y est planté")]
        public float coup;
        [Tooltip("s : après le coup ; le coup suivant de la suite y part, un mouvement l'abrège")]
        public float recuperation;
        [Tooltip("m : jusqu'où le coup touche, devant le héros")]
        public float portee;
        [Tooltip("degrés : de part et d'autre du regard du héros")]
        public float demiAngle;
        [Tooltip("points de dégâts du coup ; sur le temps, le bonus des réglages du temps s'y ajoute")]
        public float degats;
        [Tooltip("m : ce que le héros avance pendant l'élan, arrêté par le corps d'une cible et par les bords ; jamais plus que l'avancée maximale")]
        public float avancee;
        [Tooltip("la ligne d'impact du coup qui touche : son arrêt, sa secousse, son éclat, son son, sa force et sa part du recul")]
        public ImpactDUnCoup impact;
        [Tooltip("le sifflement de la lame : il part à l'image où le coup part, qu'il touche ou non ; son réglage se lit par `ReglagesDuHeros.FautesDesSons`, il ne bloque pas le coup")]
        public LigneDeSon sifflement;
        [Tooltip("éclats qui partent de chaque cible touchée, dans le sens du coup ; le coup entier ne dépasse jamais le maximum d'éclats par coup")]
        public int eclatsParCible;
        [Tooltip("degrés, de 0 (à droite du héros) à 180 (à sa gauche), 90 devant lui : d'où la pointe de la traînée de lame part au début du coup")]
        public float angleDeDepartDeLaLame;
        [Tooltip("degrés, de 0 (à droite du héros) à 180 (à sa gauche), 90 devant lui : où la pointe de la traînée de lame arrive à la fin du coup")]
        public float angleDArriveeDeLaLame;
        [Tooltip("m : la distance de la pointe au héros au début du coup ; jamais plus que la taille maximale des effets")]
        public float rayonDeDepartDeLaLame;
        [Tooltip("m : la distance de la pointe au héros à la fin du coup ; jamais plus que la taille maximale des effets")]
        public float rayonDArriveeDeLaLame;
        [Tooltip("le chiffre de ses dégâts, en part de la taille d'un chiffre ; jamais plus que l'échelle maximale")]
        public float echelleDuChiffre;
        [Tooltip("vrai : le chiffre de ses dégâts prend l'or ; faux : le blanc chaud")]
        public bool chiffreDore;

        // Un demi-tour, en degrés : l'angle de la traînée va de la droite du héros (0) à sa gauche.
        static readonly float DEMI_TOUR = Mathf.PI * Mathf.Rad2Deg;

        // Vrai si chaque chiffre du coup est réglé, sa ligne d'impact aussi, avec la force d'un coup que le héros porte, et sa
        // traînée de lame : deux angles d'un demi-tour au plus et deux rayons.
        public bool EstRegle =>
            elan > 0 && coup > 0 && recuperation > 0 && portee > 0 && demiAngle > 0 && degats > 0 && avancee > 0
            && impact.EstReglee && (impact.force == ForceDuCoup.Coup || impact.force == ForceDuCoup.CoupFort)
            && eclatsParCible > 0
            && angleDeDepartDeLaLame > 0 && angleDeDepartDeLaLame <= DEMI_TOUR
            && angleDArriveeDeLaLame > 0 && angleDArriveeDeLaLame <= DEMI_TOUR
            && rayonDeDepartDeLaLame > 0 && rayonDArriveeDeLaLame > 0;
    }
}
