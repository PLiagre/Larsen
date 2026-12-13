using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // La forme de la zone qu'un coup frappe : un disque au sol, ou un couloir droit qui part de l'ennemi.
    public enum FormeDeLaZone { Disque, Couloir }

    // Une partie de la silhouette d'un ennemi : une forme simple, posée et tournée par rapport au milieu de son corps.
    [Serializable]
    public struct PartieDeSilhouette
    {
        [Tooltip("la forme simple de la partie")]
        public PrimitiveType forme;
        [Tooltip("m : sa place, depuis le milieu du corps ; z est devant l'ennemi")]
        public Vector3 position;
        [Tooltip("ses trois échelles")]
        public Vector3 taille;
        [Tooltip("degrés : sa rotation autour des trois axes")]
        public Vector3 rotation;
    }

    // Les chiffres d'un type d'ennemi : son nom, son approche, le motif de ses coups, la zone qu'il dessine au sol, sa
    // vie, la façon dont il encaisse les coups, sa silhouette et son son. Aucun n'a de valeur dans le code : chaque type a
    // son asset, et un champ à 0 veut dire « non réglé », donc sans objet pour ce type (un couloir n'a pas de rayon, un
    // coup de mêlée ne part pas en avance, un ennemi sans recul n'a pas de distance de recul).
    // Tout ce qui se compte en temps du morceau est lu sur l'horloge audio ; les distances sont en mètres, les vitesses en
    // mètres par seconde de jeu, les dégâts et la vie en points.
    [CreateAssetMenu(menuName = "Larsen/Réglages de l'ennemi", fileName = "ReglagesDeLEnnemi")]
    public sealed class ReglagesDeLEnnemi : ScriptableObject
    {
        [Header("Le type")]
        [Tooltip("le nom par lequel une salle demande cet ennemi : contact, tireur, lourd")]
        public string type;
        [Tooltip("le nom que l'écran de mort lui donne, avec son article : « l'archer de tertre »")]
        public string nomALEcran;

        [Header("Attente")]
        [Tooltip("m, de centre à centre : tant que le héros reste plus loin, l'ennemi attend à sa place ; un coup reçu l'éveille aussi")]
        public float porteeDEveil;

        [Header("La sortie de la neige")]
        [Tooltip("temps : à son entrée, sa marque se voit au sol ce nombre de temps avant qu'il sorte ; 0 et sans objet pour un type qui apparaît d'un coup")]
        public int tempsDeLaMarque;
        [Tooltip("temps : puis il sort du sol en ce nombre de temps, sans marcher, frapper ni se laisser toucher ; 0 et sans objet pour un type qui apparaît d'un coup")]
        public int tempsDeLaSortie;
        [Tooltip("m : le rayon de la marque au sol, froide, jamais la couleur du danger ; 0 et sans objet pour un type qui apparaît d'un coup")]
        public float rayonDeLaMarque;

        [Header("Approche")]
        [Tooltip("m/s : l'ennemi marche droit sur le héros")]
        public float vitesseDApproche;
        [Tooltip("m, de centre à centre : à cette distance du héros, l'ennemi s'arrête et annonce son coup")]
        public float porteeDeDeclenchement;

        [Header("À plusieurs")]
        [Tooltip("m, de centre à centre : les ennemis de ce type, dans une salle, visent chacun une place autour du héros, à leur portée de déclenchement, écartées d'au moins ceci ; 0 et sans objet pour un type qui va seul droit sur le héros")]
        public float ecartAutourDuHeros;
        [Tooltip("ennemis : au plus ce nombre d'ennemis de ce type annoncent leur coup en même temps dans une salle ; 0 et sans objet pour un type qui va seul droit sur le héros")]
        public int annoncesEnsemble;
        [Tooltip("m/s : un ennemi à sa place qui ne peut pas annoncer passe à la place libre suivante autour du héros à cette vitesse ; 0 et sans objet pour un type qui va seul droit sur le héros")]
        public float vitesseEnTournant;

        [Header("Le coup")]
        [Tooltip("temps : l'annonce commence sur un temps et le coup frappe ce nombre de temps plus loin")]
        public int tempsDAnnonce;
        [Tooltip("temps : la longueur du cycle de son motif ; le coup ne frappe que sur les temps du motif")]
        public int periodeDuMotif;
        [Tooltip("les temps du cycle où le coup peut frapper, de 0 à la période exclue ; un motif vide ne frappe jamais")]
        public int[] tempsDuMotif;
        [Tooltip("part d'un temps : le coup part de l'ennemi (le tir se voit et s'entend) cette part de temps avant de frapper ; 0 : il part en frappant")]
        public float avanceDuDepart;
        [Tooltip("la forme de la zone frappée : un disque, ou un couloir droit vers le héros")]
        public FormeDeLaZone formeDeLaZone;
        [Tooltip("m : le rayon de la zone, pour un disque")]
        public float rayonDeLaZone;
        [Tooltip("m : la zone commence (couloir) ou a son centre (disque) à cette distance devant l'ennemi, vers le héros, quand l'annonce est décidée")]
        public float avanceeDeLaZone;
        [Tooltip("m : la longueur de la zone, pour un couloir")]
        public float longueurDeLaZone;
        [Tooltip("m : la largeur de la zone, pour un couloir")]
        public float largeurDeLaZone;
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

        [Header("Encaisser les coups")]
        [Tooltip("vrai : un coup (l'attaque) ne le déplace pas ; une valeur réglée, pas un oubli")]
        public bool sansRecul;
        [Tooltip("m : un coup le repousse de cette distance, du héros vers lui ; 0 et sans objet s'il est sans recul")]
        public float distanceDuRecul;
        [Tooltip("s de jeu : le recul dure ce temps ; 0 et sans objet s'il est sans recul")]
        public float dureeDuRecul;
        [Tooltip("vrai : un coup fort le fait reculer sans le mettre à terre, et il garde son annonce ; faux : il est projeté à terre et perd son annonce")]
        public bool resteDeboutAuCoupFort;
        [Tooltip("m : un coup fort le projette (ou le fait reculer, s'il reste debout) de cette distance")]
        public float distanceDuCoupFort;
        [Tooltip("s de jeu : le coup fort le déplace pendant ce temps")]
        public float dureeDuCoupFort;
        [Tooltip("temps du morceau : projeté, il se relève ce nombre de temps après le dernier temps atteint ; 0 et sans objet s'il reste debout")]
        public int tempsATerre;
        [Tooltip("temps du morceau : tué, son corps reste à terre ce nombre de temps avant d'être retiré")]
        public int tempsDuCorpsATerre;
        [Tooltip("s de jeu : après un coup qui le repousse, il ne marche ni ne décide d'attaque ce temps ; jamais plus que la durée maximale ; 0 et sans objet s'il est sans recul")]
        public float dureeDeLaPerteDElan;
        [Tooltip("s de jeu : le plafond de la perte d'élan ; une durée réglée au-delà est ramenée ici ; 0 et sans objet s'il est sans recul")]
        public float dureeMaximaleDeLaPerteDElan;

        [Header("L'éclatement")]
        [Tooltip("vrai : abattu, à la fin de sa glissade, son corps s'efface et éclate ; faux : il reste couché son temps à terre ; une valeur réglée, pas un oubli")]
        public bool eclateEnTombant;
        [Tooltip("éclats qui partent dans le sens du coup quand il éclate ; jamais plus que le maximum ; 0 et sans objet s'il n'éclate pas")]
        public int eclatsDeLEclatement;
        [Tooltip("le plafond des éclats d'un éclatement ; 0 et sans objet s'il n'éclate pas")]
        public int eclatsMaximauxDeLEclatement;
        [Tooltip("s de l'image : un éclat de l'éclatement s'éteint en ce temps ; 0 et sans objet s'il n'éclate pas")]
        public float dureeDesEclatsDeLEclatement;
        [Tooltip("m/s : la vitesse d'un éclat de l'éclatement ; 0 et sans objet s'il n'éclate pas")]
        public float vitesseDesEclatsDeLEclatement;
        [Tooltip("degrés : de part et d'autre du sens du coup, le cône où partent les éclats ; 0 et sans objet s'il n'éclate pas")]
        public float ouvertureDesEclatsDeLEclatement;
        [Tooltip("m : le côté d'un éclat de l'éclatement, sous la taille maximale d'un éclat du héros ; 0 et sans objet s'il n'éclate pas")]
        public float tailleDesEclatsDeLEclatement;
        [Tooltip("couleur des éclats de l'éclatement : froide, jamais celle du danger ; transparente s'il n'éclate pas")]
        public Color couleurDesEclatsDeLEclatement;

        [Header("La zone au sol")]
        [Tooltip("m : au-dessus du sol, pour ne pas s'y confondre")]
        public float hauteurDeLaZone;
        [Tooltip("m : la largeur du contour de la zone")]
        public float epaisseurDuContour;
        [Tooltip("segments : en combien de pans un cercle de la zone est découpé")]
        public int segmentsDeLaZone;
        [Tooltip("m : le rayon du trait qui court le long d'un couloir, du départ du tir à sa frappe")]
        public float rayonDuTrait;

        [Header("La silhouette")]
        [Tooltip("m : le rayon du corps, celui que le coup du héros touche et que les bords arrêtent")]
        public float rayonDuCorps;
        [Tooltip("m : la hauteur du corps, au moins deux fois son rayon")]
        public float hauteurDuCorps;
        [Tooltip("les formes simples qui dessinent l'ennemi ; chaque type a une silhouette qu'on ne confond pas avec une autre")]
        public PartieDeSilhouette[] silhouette;

        [Header("Le son")]
        [Tooltip("Hz : la note que l'ennemi fait entendre quand son annonce commence, et quand son tir part")]
        public float frequenceDuSon;
        [Tooltip("le partiel sonne à la fréquence multipliée par ce rapport")]
        public float rapportDuPartielDuSon;
        [Tooltip("s")]
        public float dureeDuSon;
        [Tooltip("part de la pleine échelle")]
        public float volumeDuSon;

        // La perte d'élan, ramenée sous son plafond.
        public float DureeDeLaPerteDElan => Mathf.Min(dureeDeLaPerteDElan, dureeMaximaleDeLaPerteDElan);
        // Les éclats d'un éclatement, ramenés sous leur plafond ; aucun pour un type qui n'éclate pas.
        public int EclatsDeLEclatement => eclateEnTombant ? Mathf.Min(eclatsDeLEclatement, eclatsMaximauxDeLEclatement) : 0;

        // La recette que le cœur fabrique en son.
        public RecetteDuSonDeReussite RecetteDuSon() => new RecetteDuSonDeReussite
        {
            Frequence = frequenceDuSon,
            RapportDuPartiel = rapportDuPartielDuSon,
            Duree = dureeDuSon,
            Volume = volumeDuSon,
        };
    }
}
