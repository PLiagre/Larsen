using System;
using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Les chiffres du héros : ses durées, ses distances, les coups de la suite de son attaque et son coup de dash, et la
    // ligne d'impact de chaque coup qu'il porte, bloque, renvoie ou reçoit, sous ses plafonds, et les lignes de son des coups
    // (`SonBorne`, `SifflementQuiJoue`, `FautesDesSons`). Aucun n'a de valeur dans le
    // code : ils vivent dans `ReglagesDuHeros.asset`, et un champ à 0 veut dire « non réglé ». Chaque chiffre qui a un
    // plafond se lit ramené sous lui (`FenetreDeLAppuiGarde`, `AngleDAimantation`, `DureeDeLaMontee`, `DureeDeLArret`,
    // `AvanceeBornee`, `PartDuReculBornee`, `TailleDUnEclatBornee`, `DureeDuChiffre`, `MonteeDuChiffre`, `TailleDuChiffre`,
    // `EchelleDuChiffreBornee`, `DureeDeLAllumage`).
    // Les durées sont en secondes de jeu, les distances en mètres, les angles en degrés, les dégâts et la vie en points.
    [CreateAssetMenu(menuName = "Larsen/Réglages du héros", fileName = "ReglagesDuHeros")]
    public sealed class ReglagesDuHeros : ScriptableObject
    {
        [Header("Déplacement")]
        [Tooltip("m/s, stick poussé à fond")]
        public float vitesseDeMarche;
        [Tooltip("s : de l'arrêt à la pleine vitesse du stick ; jamais plus que la durée maximale")]
        public float dureeDeLaMontee;
        [Tooltip("s : de la pleine vitesse à l'arrêt, stick lâché ; jamais plus que la durée maximale")]
        public float dureeDeLArret;
        [Tooltip("s : le plafond de la montée et de l'arrêt de la course ; une durée réglée au-delà est ramenée ici")]
        public float dureeMaximaleDeLaMonteeEtDeLArret;

        [Header("La suite de l'attaque")]
        [Tooltip("les coups de la suite, dans l'ordre : le premier part d'une attaque fraîche, chacun des suivants de la récupération du précédent ou du délai qui la suit ; après le dernier, la suite repart du premier")]
        public CoupDeLaSuite[] suiteDeLAttaque;
        [Tooltip("s : après la récupération d'un coup de la suite, le temps où une attaque lance encore le coup suivant ; au-delà, la suite repart du premier")]
        public float delaiDeLaSuite;
        [Tooltip("le coup de dash : l'attaque pressée pendant le dash ou dans la fenêtre qui suit sa fin ; la suite repart ensuite du premier coup")]
        public CoupDeLaSuite coupDeDash;
        [Tooltip("s : après la fin du dash, le temps où une attaque devient encore le coup de dash")]
        public float fenetreDuCoupDeDash;
        [Tooltip("m : le plafond de l'avancée de chaque coup ; une avancée réglée au-delà est ramenée ici")]
        public float avanceeMaximale;

        [Header("L'appui gardé")]
        [Tooltip("s réelles : une pression refusée par l'état du héros est gardée ce temps, et part à la première image où elle le peut ; au-delà, elle est perdue")]
        public float fenetreDeLAppuiGarde;
        [Tooltip("s : le plafond de la fenêtre de l'appui gardé ; une fenêtre réglée au-delà est ramenée ici")]
        public float fenetreMaximaleDeLAppuiGarde;

        [Header("L'aimantation")]
        [Tooltip("m : sans visée à la souris, le coup tourne vers la cible touchable la plus proche à cette distance au plus")]
        public float porteeDeLAimantation;
        [Tooltip("degrés : de part et d'autre de l'axe du stick (ou du regard), le cône où une cible attire le coup ; hors du cône, rien ne tourne")]
        public float demiAngleDuConeDAimantation;
        [Tooltip("degrés : le coup tourne vers la cible de cet angle au plus ; jamais plus que l'angle maximal")]
        public float angleDAimantation;
        [Tooltip("degrés : le plafond de l'angle d'aimantation ; un angle réglé au-delà est ramené ici")]
        public float angleMaximalDAimantation;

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
        [Tooltip("couleur des effets du héros : froide, jamais celle du danger ; son opacité est bornée par le plafond")]
        public Color couleurDesEffets;

        [Header("Dash")]
        [Tooltip("s")]
        public float dureeDuDash;
        [Tooltip("m parcourus en un dash")]
        public float distanceDuDash;
        [Tooltip("s : la traînée du dash s'éteint en ce temps après sa fin ; un effet du héros, froid et plafonné")]
        public float dureeDeLaTraineeDuDash;
        [Tooltip("m : la largeur de la bande de la traînée du dash, du départ du dash au héros ; elle ne dépasse jamais le plafond d'opacité des effets")]
        public float largeurDeLaTraineeDuDash;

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
        [Tooltip("aucune ligne ne donne une plus grande part du recul du type touché ; une part réglée au-delà est ramenée ici")]
        public float partMaximaleDuRecul;
        [Tooltip("le coup de la spéciale qui touche ; chaque coup de la suite et le coup de dash portent leur propre ligne")]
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

        [Header("Les sons des coups")]
        [Tooltip("le sifflement de la spéciale, à l'image où elle part ; chaque coup de la suite et le coup de dash portent le leur")]
        public LigneDeSon sifflementDeLaSpeciale;
        [Tooltip("un ennemi touché sans tomber, une fois par coup quel que soit le nombre de cibles ; ni le mannequin ni le boss")]
        public LigneDeSon sonDeLEnnemiTouche;
        [Tooltip("un ennemi abattu, une fois par image : à l'image de son éclatement pour un type qui éclate, à l'image du coup sinon")]
        public LigneDeSon sonDeLEnnemiTombe;
        [Tooltip("vrai : un sifflement dont la banque est vide reste muet au lieu de jouer son repli")]
        public bool sifflementsDEmpruntMuets;
        [Tooltip("part de la pleine échelle : aucun son de coup ne part plus fort ; une ligne réglée au-delà est ramenée ici")]
        public float volumeMaximalDUnSon;
        [Tooltip("aucun son de coup ne part plus grave ; une hauteur réglée en deçà est ramenée ici")]
        public float hauteurMinimaleDUnSon;
        [Tooltip("aucun son de coup ne part plus aigu ; une hauteur réglée au-delà est ramenée ici")]
        public float hauteurMaximaleDUnSon;

        [Header("La traînée de lame et les éclats")]
        [Tooltip("s de l'image : la traînée de lame s'éteint en ce temps après la fin de la fenêtre du coup, ou quand le coup est coupé")]
        public float dureeDeLaTraineeDeLame;
        [Tooltip("m : au-dessus des pieds du héros, la hauteur de la traînée de lame")]
        public float hauteurDeLaLame;
        [Tooltip("m : la largeur du ruban de la traînée de lame")]
        public float largeurDeLaTraineeDeLame;
        [Tooltip("couleur de la traînée de lame : l'or du héros, jamais celle du danger ; son opacité est bornée par le plafond des traces")]
        public Color couleurDeLaLame;
        [Tooltip("couleur des éclats d'un coup porté : la braise du héros, jamais celle du danger ; son opacité est bornée par le plafond des traces")]
        public Color couleurDesEclats;
        [Tooltip("m/s : la vitesse d'un éclat d'un coup porté")]
        public float vitesseDesEclats;
        [Tooltip("degrés : de part et d'autre du sens du coup, le cône où partent les éclats")]
        public float ouvertureDesEclats;
        [Tooltip("m : le côté d'un éclat d'un coup porté ; jamais plus que la taille maximale d'un éclat")]
        public float tailleDUnEclat;
        [Tooltip("m : aucun éclat, d'un coup porté ou d'un ennemi qui éclate, ne se dessine plus grand ; une taille réglée au-delà est ramenée ici")]
        public float tailleMaximaleDUnEclat;
        [Tooltip("s de l'image : un éclat d'un coup porté s'éteint en ce temps")]
        public float dureeDesEclats;
        [Tooltip("éclats : un coup, toutes cibles comprises, n'en fait jamais partir plus")]
        public int eclatsMaximauxParCoup;
        [Tooltip("éclats : jamais plus d'éclats vivants ensemble, coups portés et ennemis qui éclatent compris ; au-delà, le plus vieux laisse sa place")]
        public int eclatsVivantsMaximaux;
        [Tooltip("de 0 à 1 : ni la traînée de lame ni un éclat n'est plus opaque ; ils ne masquent jamais une attaque ennemie")]
        public float opaciteMaximaleDesTraces;
        [Tooltip("la matière de la traînée de lame et des éclats : transparente, à la couleur de ses sommets, dessinée avant celle du danger")]
        public Material matiereDesTraces;

        [Header("Le mannequin")]
        [Tooltip("points : la taille du texte qui reste écrit au-dessus du mannequin")]
        public int tailleDuTexteDuMannequin;
        [Tooltip("m : au-dessus du milieu du mannequin, là où le texte se place")]
        public float hauteurDuTexteDuMannequin;

        [Header("Les chiffres des dégâts")]
        [Tooltip("m : au-dessus de la tête de la cible touchée, ou du héros, là où un chiffre part")]
        public float hauteurDuChiffre;
        [Tooltip("m : ce qu'un chiffre monte pendant sa durée ; jamais plus que la montée maximale")]
        public float monteeDuChiffre;
        [Tooltip("m : le plafond de la montée d'un chiffre ; une montée réglée au-delà est ramenée ici")]
        public float monteeMaximaleDuChiffre;
        [Tooltip("s de jeu : un chiffre monte puis s'efface sur la seconde moitié de ce temps ; jamais plus que la durée maximale")]
        public float dureeDuChiffre;
        [Tooltip("s : le plafond de la durée d'un chiffre ; une durée réglée au-delà est ramenée ici")]
        public float dureeMaximaleDuChiffre;
        [Tooltip("points : la taille d'un chiffre d'échelle 1 ; jamais plus que la taille maximale")]
        public float tailleDuChiffre;
        [Tooltip("points : le plafond de la taille d'un chiffre d'échelle 1 ; une taille réglée au-delà est ramenée ici")]
        public float tailleMaximaleDuChiffre;
        [Tooltip("le plafond de l'échelle d'un chiffre, coups de la suite, coup de dash, spéciale et ultime compris")]
        public float echelleMaximaleDuChiffre;
        [Tooltip("le chiffre de la spéciale, en part de la taille d'un chiffre")]
        public float echelleDuChiffreDeLaSpeciale;
        [Tooltip("vrai : le chiffre de la spéciale prend l'or ; faux : le blanc chaud")]
        public bool chiffreDeLaSpecialeDore;
        [Tooltip("le chiffre de l'ultime, en part de la taille d'un chiffre")]
        public float echelleDuChiffreDeLUltime;
        [Tooltip("vrai : le chiffre de l'ultime prend l'or ; faux : le blanc chaud")]
        public bool chiffreDeLUltimeDore;
        [Tooltip("chiffres : jamais plus à l'écran ensemble ; au-delà, le plus ancien laisse sa place")]
        public int chiffresMaximaux;
        [Tooltip("pixels : un chiffre qui couperait une zone ou l'interface va à la place libre la plus proche, à cette distance au plus ; sinon il ne s'écrit pas")]
        public float deplacementMaximalDuChiffre;
        [Tooltip("pixels : deux chiffres de suite sur la même cible s'écartent de côté de ce pas, sans hasard")]
        public float decalageDeCoteDuChiffre;
        [Tooltip("pixels : l'épaisseur du contour sombre d'un chiffre")]
        public float epaisseurDuContourDuChiffre;
        [Tooltip("points de dégâts qu'un point de vie du héros vaut à l'écran : un coup reçu écrit les points perdus fois ce chiffre")]
        public int valeurDUnPointDeVie;
        [Tooltip("couleur d'un chiffre porté : un blanc chaud, jamais celle du danger")]
        public Color couleurDuChiffre;
        [Tooltip("couleur d'un chiffre porté qui prend l'or : jamais celle du danger")]
        public Color couleurDuChiffreDore;
        [Tooltip("couleur d'un chiffre reçu par le héros : un rouge clair, jamais celle du danger")]
        public Color couleurDuChiffreRecu;
        [Tooltip("couleur du contour d'un chiffre : sombre, pour qu'il se lise sur la neige comme sur la terre")]
        public Color couleurDuContourDuChiffre;

        [Header("La jauge de vie")]
        [Tooltip("pixels de référence de la toile : le côté d'une marque de vie")]
        public float tailleDUneMarque;
        [Tooltip("pixels : l'espace entre deux marques de vie")]
        public float ecartEntreLesMarques;
        [Tooltip("pixels : la distance de la jauge au coin haut gauche de l'écran")]
        public float margeDeLaJauge;
        [Tooltip("couleur d'une marque pour un point de vie restant : froide, jamais celle du danger")]
        public Color couleurDUnPointDeVie;
        [Tooltip("couleur d'une marque pour un point de vie perdu : froide et sombre, jamais rouge")]
        public Color couleurDUnPointPerdu;
        [Tooltip("points : la taille du mot « Vie » posé devant les marques")]
        public int tailleDuMotVie;
        [Tooltip("pixels de référence de la toile : la largeur réservée au mot « Vie », de la marge aux marques")]
        public float largeurDuMotVie;
        [Tooltip("pixels : l'espace entre le mot « Vie » et la première marque")]
        public float ecartDuMotVie;
        [Tooltip("couleur du mot « Vie » : froide, jamais celle du danger")]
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
        [Tooltip("pixels : l'espace entre le bord du panneau et ses icônes, sur les quatre côtés")]
        public float rembourrageDuPanneau;
        [Tooltip("points : la taille la plus grande d'un signe posé sur un bouton (une lettre, le nom d'une touche) ; un signe plus long se resserre")]
        public int tailleDuTexteDuPanneau;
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
        [Tooltip("couleur du fond du panneau : opaque, froide et sombre, jamais celle du danger")]
        public Color couleurDuFondDuPanneau;
        [Tooltip("couleur du texte du panneau : froide, jamais rouge")]
        public Color couleurDuTexteDuPanneau;
        [Tooltip("pixels : le côté d'une icône du panneau entier, bouton ou pictogramme ; une rangée d'icônes a cette hauteur")]
        public float tailleDUneIcone;
        [Tooltip("pixels : le côté d'une icône du panneau replié")]
        public float tailleDUneIconeRepliee;
        [Tooltip("pixels : l'espace entre le bord du panneau replié et ses icônes, sur les quatre côtés")]
        public float rembourrageDuPanneauReplie;
        [Tooltip("pixels : l'espace entre deux icônes d'une rangée")]
        public float ecartEntreLesIcones;
        [Tooltip("pixels : l'espace entre deux rangées d'icônes du panneau entier")]
        public float espaceEntreLesRangeesDIcones;
        [Tooltip("pixels : la hauteur que le panneau entier ne dépasse jamais")]
        public float hauteurMaximaleDuPanneau;
        [Tooltip("pixels : la hauteur que le panneau replié ne dépasse jamais")]
        public float hauteurMaximaleDuPanneauReplie;
        [Tooltip("s de jeu : l'icône du coup que le héros lance s'allume ce temps ; jamais plus que la durée maximale")]
        public float dureeDeLAllumage;
        [Tooltip("s : le plafond de l'allumage d'une icône ; une durée réglée au-delà est ramenée ici")]
        public float dureeMaximaleDeLAllumage;
        [Tooltip("couleur des pictogrammes des coups : froide, jamais celle du danger")]
        public Color couleurDesPictogrammes;
        [Tooltip("couleur de l'icône du coup qui vient de partir : l'or du héros, jamais celle du danger")]
        public Color couleurDeLAllumage;
        [Tooltip("couleur d'un bouton de la manette, d'une touche ou de la souris : froide et sombre")]
        public Color couleurDesBoutons;
        [Tooltip("couleur du bouton qu'on presse, dans le losange ou sur la souris : claire et froide")]
        public Color couleurDuBoutonAllume;
        [Tooltip("couleur des signes posés sur les boutons : lettres, formes, noms des touches ; sur le bouton allumé, ils prennent la couleur du fond du panneau")]
        public Color couleurDesSignes;
        [Tooltip("pixels : le côté d'une texture d'icône, que le jeu trace une fois au démarrage")]
        public int resolutionDesIcones;
        [Tooltip("les dessins des icônes : boutons, touche, souris, formes PlayStation et pictogrammes des coups, en formes simples (`DessinDesIcones`)")]
        public TextAsset dessinsDesIcones;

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

        // La fenêtre de l'appui gardé, ramenée sous son plafond.
        public float FenetreDeLAppuiGarde => Mathf.Min(fenetreDeLAppuiGarde, fenetreMaximaleDeLAppuiGarde);
        // L'angle dont l'aimantation tourne le coup au plus, ramené sous son plafond.
        public float AngleDAimantation => Mathf.Min(angleDAimantation, angleMaximalDAimantation);
        // La montée et l'arrêt de la course, ramenés sous leur plafond.
        public float DureeDeLaMontee => Mathf.Min(dureeDeLaMontee, dureeMaximaleDeLaMonteeEtDeLArret);
        public float DureeDeLArret => Mathf.Min(dureeDeLArret, dureeMaximaleDeLaMonteeEtDeLArret);
        // Une avancée de coup ramenée sous son plafond.
        public float AvanceeBornee(float avancee) => Mathf.Min(avancee, avanceeMaximale);
        // La part du recul d'une ligne d'impact, ramenée sous son plafond.
        public float PartDuReculBornee(ImpactDUnCoup ligne) => Mathf.Min(ligne.partDuRecul, partMaximaleDuRecul);
        // La taille d'un éclat, ramenée sous son plafond.
        public float TailleDUnEclatBornee(float taille) => Mathf.Min(taille, tailleMaximaleDUnEclat);
        // La durée, la montée et la taille d'un chiffre des dégâts, ramenées sous leur plafond.
        public float DureeDuChiffre => Mathf.Min(dureeDuChiffre, dureeMaximaleDuChiffre);
        public float MonteeDuChiffre => Mathf.Min(monteeDuChiffre, monteeMaximaleDuChiffre);
        public float TailleDuChiffre => Mathf.Min(tailleDuChiffre, tailleMaximaleDuChiffre);
        // L'échelle d'un chiffre, ramenée sous son plafond.
        public float EchelleDuChiffreBornee(float echelle) => Mathf.Min(echelle, echelleMaximaleDuChiffre);
        // L'allumage de l'icône du coup lancé, ramené sous son plafond.
        public float DureeDeLAllumage => Mathf.Min(dureeDeLAllumage, dureeMaximaleDeLAllumage);

        // Ce qui empêche ces réglages de jouer l'attaque : une suite vide, un coup de la suite ou le coup de dash dont un
        // chiffre ou la ligne d'impact n'est pas réglé. Vide si l'attaque peut jouer.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            if (suiteDeLAttaque == null || suiteDeLAttaque.Length == 0) fautes.Add("la suite de l'attaque est vide");
            else
                for (int i = 0; i < suiteDeLAttaque.Length; i++)
                    if (!suiteDeLAttaque[i].EstRegle) fautes.Add("le coup " + (i + 1) + " de la suite n'est pas réglé");
            if (!coupDeDash.EstRegle) fautes.Add("le coup de dash n'est pas réglé");
            return fautes;
        }

        // Ce qui empêche ces réglages d'écrire le chiffre d'un coup : un coup de la suite, le coup de dash, la spéciale ou
        // l'ultime sans échelle de chiffre. Un style manquant se déclare, il ne se devine pas. Vide si chaque coup a le sien.
        public List<string> FautesDesChiffres()
        {
            var fautes = new List<string>();
            if (suiteDeLAttaque != null)
                for (int i = 0; i < suiteDeLAttaque.Length; i++)
                    if (!(suiteDeLAttaque[i].echelleDuChiffre > 0)) fautes.Add("le coup " + (i + 1) + " de la suite n'a pas d'échelle de chiffre");
            if (!(coupDeDash.echelleDuChiffre > 0)) fautes.Add("le coup de dash n'a pas d'échelle de chiffre");
            if (!(echelleDuChiffreDeLaSpeciale > 0)) fautes.Add("la spéciale n'a pas d'échelle de chiffre");
            if (!(echelleDuChiffreDeLUltime > 0)) fautes.Add("l'ultime n'a pas d'échelle de chiffre");
            return fautes;
        }

        // Ce qui empêche une ligne de son de jouer : le sifflement d'un coup de la suite, du coup de dash ou de la spéciale,
        // le son de l'ennemi touché ou de l'ennemi qui tombe, non réglé (`LigneDeSon.EstReglee`). Une ligne non réglée reste
        // muette ; le coup, lui, joue. Vide si chaque ligne est réglée.
        public List<string> FautesDesSons()
        {
            var fautes = new List<string>();
            if (suiteDeLAttaque != null)
                for (int i = 0; i < suiteDeLAttaque.Length; i++)
                    if (!suiteDeLAttaque[i].sifflement.EstReglee) fautes.Add("le sifflement du coup " + (i + 1) + " de la suite n'est pas réglé");
            if (!coupDeDash.sifflement.EstReglee) fautes.Add("le sifflement du coup de dash n'est pas réglé");
            if (!sifflementDeLaSpeciale.EstReglee) fautes.Add("le sifflement de la spéciale n'est pas réglé");
            if (!sonDeLEnnemiTouche.EstReglee) fautes.Add("le son de l'ennemi touché n'est pas réglé");
            if (!sonDeLEnnemiTombe.EstReglee) fautes.Add("le son de l'ennemi qui tombe n'est pas réglé");
            return fautes;
        }

        // `ligne`, son volume ramené sous `volumeMaximalDUnSon`, sa hauteur et celle de son repli entre
        // `hauteurMinimaleDUnSon` et `hauteurMaximaleDUnSon`.
        public LigneDeSon SonBorne(LigneDeSon ligne)
        {
            ligne.volume = Mathf.Min(ligne.volume, volumeMaximalDUnSon);
            ligne.hauteur = Mathf.Clamp(ligne.hauteur, hauteurMinimaleDUnSon, hauteurMaximaleDUnSon);
            if (ligne.ARepli) ligne.hauteurDuRepli = Mathf.Clamp(ligne.hauteurDuRepli, hauteurMinimaleDUnSon, hauteurMaximaleDUnSon);
            return ligne;
        }

        // Le sifflement `ligne` tel qu'il joue : sans repli quand les sifflements d'emprunt sont muets, tel quel sinon.
        public LigneDeSon SifflementQuiJoue(LigneDeSon ligne)
        {
            if (!sifflementsDEmpruntMuets) return ligne;
            ligne.repli = null;
            ligne.hauteurDuRepli = 0;
            return ligne;
        }

        // La ligne d'impact du coup `coup`. Celle de l'attaque n'est pas ici : chaque coup de la suite et le coup de dash
        // portent la leur (`CoupDeLaSuite.impact`).
        public ImpactDUnCoup ImpactDe(CoupRendu coup)
        {
            switch (coup)
            {
                case CoupRendu.Attaque: throw new ArgumentException("la ligne d'un coup de l'attaque est celle de ce coup, dans la suite ou le coup de dash", nameof(coup));
                case CoupRendu.Speciale: return impactDeLaSpeciale;
                case CoupRendu.Ultime: return impactDeLUltime;
                case CoupRendu.Bloque: return impactDuCoupBloque;
                case CoupRendu.Renvoye: return impactDuCoupRenvoye;
                default: return impactDuCoupRecu;
            }
        }
    }
}
