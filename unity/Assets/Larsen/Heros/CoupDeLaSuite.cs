using System;
using UnityEngine;

namespace Larsen
{
    // Un coup de la suite de l'attaque, ou le coup de dash, tel que les réglages du héros le déclarent : ses trois durées,
    // sa portée, son demi-angle, ses dégâts, son avancée et sa ligne d'impact, qui porte sa force (un coup repousse, un
    // coup fort projette). Un chiffre à 0 veut dire « non réglé ».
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
        [Tooltip("la ligne d'impact du coup qui touche : son arrêt, sa secousse, son éclat, son son et sa force")]
        public ImpactDUnCoup impact;

        // Vrai si chaque chiffre du coup est réglé, et sa ligne d'impact aussi, avec la force d'un coup que le héros porte.
        public bool EstRegle =>
            elan > 0 && coup > 0 && recuperation > 0 && portee > 0 && demiAngle > 0 && degats > 0 && avancee > 0
            && impact.EstReglee && (impact.force == ForceDuCoup.Coup || impact.force == ForceDuCoup.CoupFort);
    }
}
