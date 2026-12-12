using UnityEngine;

namespace Larsen
{
    // Les chiffres d'une salle en scène : le cercle de départ qui la lance, les repères de ses entrées, l'écart entre deux
    // ennemis qui entrent par la même, le répit que la salle livrée doit laisser au joueur (et celui, plus court, de la
    // première salle de la run), et le temps que sa porte met à
    // s'effacer. Aucun n'a de valeur dans le code : ils vivent dans `ReglagesDeLaSalle.asset`, et un champ à 0 veut dire
    // « non réglé ». Ce que la salle joue (ses
    // vagues, leurs ennemis, leurs instants) vit dans son fichier, lu par le cœur. Les distances sont en mètres, les
    // durées en temps du morceau.
    [CreateAssetMenu(menuName = "Larsen/Réglages de la salle", fileName = "ReglagesDeLaSalle")]
    public sealed class ReglagesDeLaSalle : ScriptableObject
    {
        [Header("Le cercle de départ")]
        [Tooltip("m : le héros qui entre à cette distance du centre du cercle lance la salle")]
        public float rayonDuDepart;
        [Tooltip("m : la largeur du trait du cercle")]
        public float epaisseurDuCercle;
        [Tooltip("segments : en combien de pans le cercle est découpé")]
        public int segmentsDuCercle;
        [Tooltip("m : au-dessus du sol, pour ne pas s'y confondre")]
        public float hauteurDuCercle;

        [Header("Les entrées")]
        [Tooltip("m : le rayon du repère au sol de chaque entrée")]
        public float rayonDUneEntree;
        [Tooltip("m : l'épaisseur du repère d'une entrée")]
        public float epaisseurDUneEntree;
        [Tooltip("m : quand plusieurs ennemis d'une vague entrent par la même entrée, l'écart entre deux d'entre eux")]
        public float ecartALEntree;
        [Tooltip("temps : les entrées d'une vague due par ses temps s'allument pendant ses derniers temps, ceux-ci")]
        public int tempsDAllumageDesEntrees;

        [Header("Les repères au bord de l'écran")]
        [Tooltip("px : la longueur d'un repère, de la pointe à la queue")]
        public float tailleDUnRepereAuBord;
        [Tooltip("px : l'épaisseur d'un repère, en travers")]
        public float largeurDUnRepereAuBord;
        [Tooltip("px : entre le bord de l'écran et le repère le plus près")]
        public float margeDesReperesAuBord;
        [Tooltip("la couleur des repères : froide, jamais celle du danger")]
        public Color couleurDesReperesAuBord;

        [Header("Le répit")]
        [Tooltip("temps : de l'ouverture de la salle livrée au premier coup possible sur un héros immobile dans le cercle, au moins")]
        public int tempsAvantLePremierCoup;
        [Tooltip("temps : de l'ouverture de la première salle de la run, celle que le fichier de run déclare, au premier coup possible sur un héros immobile, au moins ; les autres salles gardent le répit ci-dessus")]
        public int tempsAvantLePremierCoupDeLaPremiereSalle;

        [Header("La porte")]
        [Tooltip("temps : la porte nettoyée s'efface en s'enfonçant pendant ces temps du morceau ; son corps, lui, s'ouvre tout de suite")]
        public int tempsDOuvertureDeLaPorte;
    }
}
