using UnityEngine;

namespace Larsen
{
    // Les chiffres du héros : ses durées, ses distances, et la ligne d'impact de chaque coup qu'il porte, bloque, renvoie
    // ou reçoit, sous ses plafonds. Aucun n'a de valeur dans le code : ils vivent dans `ReglagesDuHeros.asset`, et un
    // champ à 0 veut dire « non réglé ».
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

        [Header("La spéciale")]
        [Tooltip("s : de la pression au coup, le héros reste planté ; plus long que celui de l'attaque, il se lit")]
        public float dureeDeLElanDeLaSpeciale;
        [Tooltip("s : la fenêtre où la spéciale touche")]
        public float dureeDuCoupDeLaSpeciale;
        [Tooltip("s : après le coup, le héros reste planté ; l'attaque, le dash, la parade et l'ultime en sortent")]
        public float dureeDeLaRecuperationDeLaSpeciale;
        [Tooltip("m : jusqu'où la spéciale touche, devant le héros")]
        public float porteeDeLaSpeciale;
        [Tooltip("degrés : de part et d'autre du regard du héros ; plus large que l'attaque")]
        public float demiAngleDeLaSpeciale;
        [Tooltip("points de dégâts de la spéciale ; sur le temps, le bonus des réglages du temps s'y ajoute")]
        public float degatsDeLaSpeciale;

        [Header("L'ultime")]
        [Tooltip("crans : la charge qu'il faut pour que l'ultime parte ; il se vide en partant")]
        public int chargeMaximaleDeLUltime;
        [Tooltip("crans que chaque geste sur le temps ajoute à la charge ; un geste hors du temps n'ajoute rien")]
        public int chargeParGesteJuste;
        [Tooltip("s : de la pression au coup ; le dash et la parade le coupent, rien d'autre ne part")]
        public float dureeDeLElanDeLUltime;
        [Tooltip("s : la fenêtre où l'ultime touche")]
        public float dureeDuCoupDeLUltime;
        [Tooltip("s : après le coup ; un mouvement l'abrège")]
        public float dureeDeLaRecuperationDeLUltime;
        [Tooltip("m : l'ultime touche tout ce qui est à cette distance du héros, tout autour de lui")]
        public float rayonDeLUltime;
        [Tooltip("points de dégâts de l'ultime ; sur le temps, le bonus des réglages du temps s'y ajoute")]
        public float degatsDeLUltime;
        [Tooltip("Hz : la note de l'ultime qui part")]
        public float frequenceDeLUltime;
        [Tooltip("le partiel sonne à la fréquence multipliée par ce rapport")]
        public float rapportDuPartielDeLUltime;
        [Tooltip("s")]
        public float dureeDuSonDeLUltime;
        [Tooltip("part de la pleine échelle")]
        public float volumeDeLUltime;

        [Header("Les effets du héros")]
        [Tooltip("m : aucun effet du héros (l'éventail de la spéciale, l'onde de l'ultime) ne se dessine au-delà de ce rayon")]
        public float tailleMaximaleDesEffets;
        [Tooltip("de 0 à 1 : aucun effet du héros n'est plus opaque ; ils restent atténués, pour ne jamais masquer une attaque ennemie")]
        public float opaciteMaximaleDesEffets;
        [Tooltip("m : au-dessus des pieds du héros ; plus bas que les zones du danger, qui se dessinent par-dessus")]
        public float hauteurDesEffets;
        [Tooltip("segments : en combien de pans l'onde de l'ultime est découpée ; l'éventail de la spéciale en prend sa part")]
        public int segmentsDesEffets;
        [Tooltip("m : la largeur de l'anneau de l'onde de l'ultime, son bord extérieur au rayon de l'ultime ; un anneau, pour ne pas couvrir le sol")]
        public float epaisseurDeLOnde;
        [Tooltip("couleur des effets du héros : froide, jamais rouge, le rouge est celui du danger ; son opacité est bornée par le plafond")]
        public Color couleurDesEffets;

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
        [Tooltip("s : le héros tombé, l'écran de mort ne lit le geste qui relance la run qu'après ce délai")]
        public float delaiAvantLaRelance;

        [Header("Les impacts")]
        [Tooltip("s : aucun coup n'arrête l'image plus longtemps ; une ligne réglée au-delà est ramenée ici")]
        public float arretSurImageMaximal;
        [Tooltip("m : aucune secousse n'écarte la caméra plus loin ; une ligne réglée au-delà est ramenée ici")]
        public float amplitudeMaximaleDuTremblement;
        [Tooltip("tours par seconde, pour toutes les secousses")]
        public float frequenceDuTremblement;
        [Tooltip("le coup de l'attaque qui touche")]
        public ImpactDUnCoup impactDeLAttaque;
        [Tooltip("le coup de la spéciale qui touche")]
        public ImpactDUnCoup impactDeLaSpeciale;
        [Tooltip("le coup de l'ultime qui touche")]
        public ImpactDUnCoup impactDeLUltime;
        [Tooltip("un coup ennemi que la parade bloque, hors du temps")]
        public ImpactDUnCoup impactDuCoupBloque;
        [Tooltip("un coup ennemi que la parade renvoie, sur le temps")]
        public ImpactDUnCoup impactDuCoupRenvoye;
        [Tooltip("un coup ennemi que le héros reçoit")]
        public ImpactDUnCoup impactDuCoupRecu;
        [Tooltip("s : le mannequin touché s'éclaire")]
        public float dureeDeLEclairDuMannequin;

        [Header("Le mannequin")]
        [Tooltip("points : la taille du texte qui reste écrit au-dessus du mannequin")]
        public int tailleDuTexteDuMannequin;
        [Tooltip("m : au-dessus du milieu du mannequin, là où le texte se place")]
        public float hauteurDuTexteDuMannequin;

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

        [Header("La jauge de l'ultime")]
        [Tooltip("points : la taille du mot « Ultime » posé devant les crans")]
        public int tailleDuMotUltime;
        [Tooltip("pixels de référence de la toile : la largeur réservée au mot « Ultime », de la marge aux crans")]
        public float largeurDuMotUltime;
        [Tooltip("pixels : le côté d'un cran de la jauge de l'ultime")]
        public float tailleDUnCran;
        [Tooltip("pixels : l'espace entre deux crans")]
        public float ecartEntreLesCrans;
        [Tooltip("pixels : l'espace entre la jauge de vie et celle de l'ultime, posée dessous")]
        public float ecartDeLaJaugeDeLUltime;
        [Tooltip("couleur d'un cran chargé : froide, jamais rouge")]
        public Color couleurDUnCranCharge;
        [Tooltip("couleur d'un cran vide : froide et sombre")]
        public Color couleurDUnCranVide;
        [Tooltip("couleur de tous les crans quand l'ultime est prêt : claire et froide, pour qu'il se voie d'un coup d'œil")]
        public Color couleurDeLUltimePret;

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
        [Tooltip("rangées de texte que la phrase de l'ultime se réserve")]
        public int rangeesDeLaPhraseDeLUltime;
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

        // La ligne d'impact du coup `coup`.
        public ImpactDUnCoup ImpactDe(CoupRendu coup)
        {
            switch (coup)
            {
                case CoupRendu.Attaque: return impactDeLAttaque;
                case CoupRendu.Speciale: return impactDeLaSpeciale;
                case CoupRendu.Ultime: return impactDeLUltime;
                case CoupRendu.Bloque: return impactDuCoupBloque;
                case CoupRendu.Renvoye: return impactDuCoupRenvoye;
                default: return impactDuCoupRecu;
            }
        }
    }
}
