using System;
using UnityEngine;

namespace Larsen
{
    // Les coups qui rendent un impact au héros : les trois qu'il porte, et ceux qu'il bloque, renvoie ou reçoit.
    public enum CoupRendu { Attaque, Speciale, Ultime, Bloque, Renvoye, Recu }

    // Où l'éclat d'un impact se pose : au bord de la cible que le coup du héros touche, au bord du héros du côté de
    // l'ennemi, au bord de l'ennemi du côté du héros ; ou nulle part, une valeur réglée comme une autre.
    public enum PlaceDeLEclat { SurLaCible, SurLeHeros, SurLEnnemi, Aucun }

    // Ce que le coup fait à la place de l'ennemi qu'il touche : un coup le repousse, un coup fort le projette. Les coups
    // que le héros ne porte pas (bloqué, renvoyé, reçu) se déclarent sans force ; la valeur 0 veut dire « non réglée ».
    public enum ForceDuCoup { NonReglee, SansForce, Coup, CoupFort }

    // La ligne d'impact d'un coup : son arrêt sur image, sa secousse, son éclat, son son et son repli, sa force et sa part du recul. « Aucun arrêt »,
    // « aucun éclat » et « sans force » se déclarent (`sansArret`, `PlaceDeLEclat.Aucun`, `ForceDuCoup.SansForce`) : un
    // chiffre à 0 veut toujours dire « non réglé ». Les plafonds de l'arrêt, de la secousse et de l'éclat sont ceux des
    // réglages du héros, qui bornent la ligne à l'usage.
    [Serializable]
    public struct ImpactDUnCoup
    {
        [Tooltip("vrai : ce coup n'arrête pas l'image ; une valeur réglée, pas un oubli")]
        public bool sansArret;
        [Tooltip("s : l'image s'arrête ; jamais plus que l'arrêt maximal des réglages")]
        public float arret;
        [Tooltip("m : le plus grand écart de la caméra ; jamais plus que l'amplitude maximale des réglages")]
        public float amplitudeDeLaSecousse;
        [Tooltip("s : la secousse s'éteint")]
        public float dureeDeLaSecousse;
        [Tooltip("où l'éclat se pose ; Aucun : ce coup n'allume pas d'éclat")]
        public PlaceDeLEclat eclat;
        [Tooltip("m : la taille de l'éclat ; jamais plus que la taille maximale des effets")]
        public float tailleDeLEclat;
        [Tooltip("s")]
        public float dureeDeLEclat;
        [Tooltip("la banque de sons du Studio dont une variation part à l'image du coup")]
        public string banque;
        [Tooltip("part de la pleine échelle")]
        public float volume;
        [Tooltip("1 : la hauteur enregistrée ; plus bas, plus grave")]
        public float hauteur;
        [Tooltip("la banque jouée tant que la sienne n'a aucun clip ; vide : le coup est muet tant que sa banque est vide")]
        public string repli;
        [Tooltip("la hauteur du repli, au volume de la ligne ; sans objet (0) sans repli")]
        public float hauteurDuRepli;
        [Tooltip("ce que le coup fait à l'ennemi touché : Coup le repousse, CoupFort le projette ; SansForce pour un coup que le héros ne porte pas")]
        public ForceDuCoup force;
        [Tooltip("part du recul du type touché qu'un coup (force Coup) lui donne ; jamais plus que la part maximale des réglages ; 0 et sans objet pour une autre force")]
        public float partDuRecul;

        public bool AUnEclat => eclat != PlaceDeLEclat.Aucun;

        // Le son de la ligne : sa banque, son volume, sa hauteur et son repli.
        public LigneDeSon Son => new LigneDeSon { banque = banque, volume = volume, hauteur = hauteur, repli = repli, hauteurDuRepli = hauteurDuRepli };

        // Vrai si chaque chiffre que la ligne sert est réglé : l'arrêt sauf s'il est déclaré absent, la secousse, l'éclat
        // sauf s'il est déclaré absent, son son (la banque, le volume, la hauteur, et la hauteur du repli s'il est nommé) et
        // la force ; et, pour un coup qui repousse, sa part du recul.
        public bool EstReglee =>
            (sansArret || arret > 0)
            && amplitudeDeLaSecousse > 0 && dureeDeLaSecousse > 0
            && (!AUnEclat || (tailleDeLEclat > 0 && dureeDeLEclat > 0))
            && Son.EstReglee
            && force != ForceDuCoup.NonReglee
            && (force != ForceDuCoup.Coup || partDuRecul > 0);
    }
}
