using System;
using UnityEngine;

namespace Larsen
{
    // Une ligne de son : la banque du Studio dont une variation part, son volume, sa hauteur, et son repli : la banque et la
    // hauteur jouées tant que la sienne n'a aucun clip. Une ligne sans repli (`repli` vide) dont la banque est vide est
    // muette. Le volume et la hauteur sont bornés à l'usage par les plafonds des réglages du héros
    // (`ReglagesDuHeros.SonBorne`). Un chiffre à 0 veut dire « non réglé ».
    [Serializable]
    public struct LigneDeSon
    {
        [Tooltip("la banque de sons du Studio dont une variation part")]
        public string banque;
        [Tooltip("part de la pleine échelle ; jamais plus que le volume maximal d'un son")]
        public float volume;
        [Tooltip("1 : la hauteur enregistrée ; plus bas, plus grave ; entre les hauteurs minimale et maximale d'un son")]
        public float hauteur;
        [Tooltip("la banque jouée tant que la sienne n'a aucun clip ; vide : la ligne est muette tant que sa banque est vide")]
        public string repli;
        [Tooltip("la hauteur du repli, au volume de la ligne ; sans objet (0) sans repli")]
        public float hauteurDuRepli;

        public bool ARepli => !string.IsNullOrEmpty(repli);

        // Vrai si la banque, le volume et la hauteur sont réglés, et, quand le repli est nommé, sa hauteur aussi.
        public bool EstReglee =>
            !string.IsNullOrEmpty(banque) && volume > 0 && hauteur > 0
            && (!ARepli || hauteurDuRepli > 0);
    }
}
