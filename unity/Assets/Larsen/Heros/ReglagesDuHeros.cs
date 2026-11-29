using UnityEngine;

namespace Larsen
{
    // Les chiffres du héros : ses durées, ses distances et la force du retour de ses coups. Aucun n'a de valeur
    // dans le code : ils vivent dans `ReglagesDuHeros.asset`, et un champ à 0 veut dire « non réglé ».
    // Les durées sont en secondes de jeu, les distances en mètres, les angles en degrés, les dégâts et la vie en points.
    [CreateAssetMenu(menuName = "Larsen/Réglages du héros", fileName = "ReglagesDuHeros")]
    public sealed class ReglagesDuHeros : ScriptableObject
    {
        [Header("Déplacement")]
        [Tooltip("m/s, stick poussé à fond")]
        public float vitesseDeMarche;

        [Header("Attaque")]
        [Tooltip("s : de la pression au coup, le héros reste planté")]
        public float dureeDeLElan;
        [Tooltip("s : la fenêtre où le coup touche")]
        public float dureeDuCoup;
        [Tooltip("s : après le coup, avant que le héros soit libre ; un mouvement l'abrège")]
        public float dureeDeLaRecuperation;
        [Tooltip("m : jusqu'où le coup touche, devant le héros")]
        public float porteeDuCoup;
        [Tooltip("degrés : de part et d'autre du regard du héros")]
        public float demiAngleDuCoup;
        [Tooltip("points de dégâts d'un coup ; un coup sur le temps y ajoute le bonus des réglages du temps")]
        public float degatsDuCoup;

        [Header("Dash")]
        [Tooltip("s")]
        public float dureeDuDash;
        [Tooltip("m parcourus en un dash")]
        public float distanceDuDash;

        [Header("Parade")]
        [Tooltip("s : le héros reste planté et bloque")]
        public float dureeDeLaParade;
        [Tooltip("s : après la parade, le héros marche sans bloquer ; ni attaque ni nouvelle parade avant la fin, le dash seul l'abrège")]
        public float dureeDeLaRecuperationDeLaParade;

        [Header("Vie")]
        [Tooltip("points de vie au départ ; à zéro, le héros tombe")]
        public int pointsDeVie;
        [Tooltip("s : le héros touché s'éclaire en blanc")]
        public float dureeDeLEclairDuHeros;
        [Tooltip("s de jeu : le héros tombé reste à l'écran, le combat suspendu, avant que l'arène recommence")]
        public float dureeDeLaChute;

        [Header("Retour d'un coup porté")]
        [Tooltip("s : l'image s'arrête")]
        public float dureeDeLArretSurImage;
        [Tooltip("m : le plus grand écart de la caméra")]
        public float amplitudeDuTremblement;
        [Tooltip("s : le tremblement s'éteint")]
        public float dureeDuTremblement;
        [Tooltip("tours par seconde")]
        public float frequenceDuTremblement;
        [Tooltip("m : la taille de l'éclat d'impact")]
        public float tailleDeLEclat;
        [Tooltip("s")]
        public float dureeDeLEclat;
        [Tooltip("s : le mannequin touché s'éclaire")]
        public float dureeDeLEclairDuMannequin;

        [Header("La jauge de vie")]
        [Tooltip("pixels de référence de la toile : le côté d'une marque de vie")]
        public float tailleDUneMarque;
        [Tooltip("pixels : l'espace entre deux marques de vie")]
        public float ecartEntreLesMarques;
        [Tooltip("pixels : la distance de la jauge au coin haut gauche de l'écran")]
        public float margeDeLaJauge;
        [Tooltip("couleur d'une marque pour un point de vie restant : froide, jamais rouge, le rouge est celui du danger")]
        public Color couleurDUnPointDeVie;
        [Tooltip("couleur d'une marque pour un point de vie perdu : froide et sombre, jamais rouge")]
        public Color couleurDUnPointPerdu;
        [Tooltip("points : la taille du mot « Vie » posé devant les marques")]
        public int tailleDuMotVie;
        [Tooltip("pixels de référence de la toile : la largeur réservée au mot « Vie », de la marge aux marques")]
        public float largeurDuMotVie;
        [Tooltip("pixels : l'espace entre le mot « Vie » et la première marque")]
        public float ecartDuMotVie;
        [Tooltip("couleur du mot « Vie » : froide, jamais rouge, le rouge est celui du danger")]
        public Color couleurDuMotVie;

        [Header("Le panneau des commandes")]
        [Tooltip("pixels de référence de la toile : la distance du panneau au coin bas gauche de l'écran, sur les deux côtés")]
        public float margeDuPanneau;
        [Tooltip("pixels : la largeur du panneau ; assez étroit pour que le disque du danger autour du héros, vu par la caméra, reste hors de lui")]
        public float largeurDuPanneau;
        [Tooltip("pixels : l'espace entre le bord du panneau et son texte, sur les quatre côtés")]
        public float rembourrageDuPanneau;
        [Tooltip("points : la taille du texte du panneau")]
        public int tailleDuTexteDuPanneau;
        [Tooltip("pixels : la hauteur d'une rangée de texte")]
        public float hauteurDUneRangeeDuPanneau;
        [Tooltip("pixels : l'espace entre deux lignes du panneau")]
        public float espaceEntreLesLignesDuPanneau;
        [Tooltip("rangées de texte que la phrase de l'anneau se réserve")]
        public int rangeesDeLaPhraseDeLAnneau;
        [Tooltip("rangées de texte que la phrase de la zone de l'ennemi se réserve")]
        public int rangeesDeLaPhraseDeLaZone;
        [Tooltip("rangées de texte que la phrase du hors-temps se réserve")]
        public int rangeesDeLaPhraseHorsDuTemps;
        [Tooltip("rangées de texte que la phrase de la vie se réserve")]
        public int rangeesDeLaPhraseDeLaVie;
        [Tooltip("rangées de texte que la phrase du combo se réserve")]
        public int rangeesDeLaPhraseDuCombo;
        [Tooltip("couleur du fond du panneau : opaque, froide et sombre, jamais rouge, le rouge est celui du danger")]
        public Color couleurDuFondDuPanneau;
        [Tooltip("couleur du texte du panneau : froide, jamais rouge")]
        public Color couleurDuTexteDuPanneau;

        [Header("Le bandeau de l'arène")]
        [Tooltip("pixels de référence de la toile : la distance du bandeau au coin haut droit de l'écran, sur les deux côtés")]
        public float margeDuBandeau;
        [Tooltip("pixels : la largeur du bandeau ; assez étroit pour ne pas cacher l'ennemi qui attend, au milieu du haut de l'écran")]
        public float largeurDuBandeau;
        [Tooltip("pixels : l'espace entre le bord du bandeau et son texte, sur les quatre côtés")]
        public float rembourrageDuBandeau;
        [Tooltip("points : la taille du texte du bandeau ; son fond et sa couleur sont ceux du panneau des commandes")]
        public int tailleDuTexteDuBandeau;
        [Tooltip("pixels : la hauteur d'une rangée de texte du bandeau")]
        public float hauteurDUneRangeeDuBandeau;
        [Tooltip("rangées de texte que le bandeau se réserve")]
        public int rangeesDuBandeau;
    }
}
