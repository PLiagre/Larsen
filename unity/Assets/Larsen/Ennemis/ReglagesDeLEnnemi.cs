using UnityEngine;

namespace Larsen
{
    // Les chiffres de l'ennemi de contact : son approche, ses coups, sa vie et la zone qu'il dessine au sol. Aucun n'a
    // de valeur dans le code : ils vivent dans `ReglagesDeLEnnemi.asset`, et un champ à 0 veut dire « non réglé ».
    // Tout ce qui se compte en temps du morceau est un nombre entier de temps, lu sur l'horloge audio ; les distances
    // sont en mètres, les vitesses en mètres par seconde de jeu, les dégâts et la vie en points.
    [CreateAssetMenu(menuName = "Larsen/Réglages de l'ennemi", fileName = "ReglagesDeLEnnemi")]
    public sealed class ReglagesDeLEnnemi : ScriptableObject
    {
        [Header("Attente")]
        [Tooltip("m, de centre à centre : tant que le héros reste plus loin, l'ennemi attend à sa place ; un coup reçu l'éveille aussi")]
        public float porteeDEveil;

        [Header("Approche")]
        [Tooltip("m/s : l'ennemi marche droit sur le héros")]
        public float vitesseDApproche;
        [Tooltip("m, de centre à centre : à cette distance du héros, l'ennemi s'arrête et annonce son coup")]
        public float porteeDeDeclenchement;

        [Header("Le coup")]
        [Tooltip("temps : l'annonce commence sur un temps et le coup frappe ce nombre de temps plus loin")]
        public int tempsDAnnonce;
        [Tooltip("m : le rayon de la zone que le coup frappe")]
        public float rayonDeLaZone;
        [Tooltip("m : le centre de la zone est posé à cette distance devant l'ennemi, vers le héros, quand l'annonce est décidée")]
        public float avanceeDeLaZone;
        [Tooltip("points de vie que le héros perd s'il est touché")]
        public int degatsDuCoup;
        [Tooltip("temps : après la frappe, l'ennemi récupère jusqu'à ce temps-là avant de repartir")]
        public int tempsDeRecuperation;

        [Header("Vie")]
        [Tooltip("points de vie au départ et au retour")]
        public float pointsDeVie;
        [Tooltip("points de vie que l'ennemi perd quand son coup lui est renvoyé")]
        public float degatsDuRenvoi;
        [Tooltip("temps : un coup renvoyé étourdit l'ennemi ce nombre de temps")]
        public int tempsDEtourdissement;
        [Tooltip("temps : tombé, l'ennemi revient à sa place ce nombre de temps plus tard")]
        public int tempsAvantLeRetour;
        [Tooltip("s : l'ennemi touché s'éclaire en blanc")]
        public float dureeDeLEclair;

        [Header("La zone au sol")]
        [Tooltip("m : au-dessus du sol, pour ne pas s'y confondre")]
        public float hauteurDeLaZone;
        [Tooltip("m : la largeur du contour de la zone")]
        public float epaisseurDuContour;
        [Tooltip("segments : en combien de pans le cercle de la zone est découpé")]
        public int segmentsDeLaZone;
    }
}
