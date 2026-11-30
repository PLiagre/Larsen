using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Les chiffres du temps : le morceau de synthèse, la fenêtre du jugement et ses bornes, le bonus d'un geste sur le
    // temps, le calibrage, le son de réussite et l'anneau. Aucun n'a de valeur dans le code : ils vivent dans
    // `ReglagesDuTemps.asset`. Un champ à 0 veut dire « non réglé », sauf le décalage de départ du joueur, où 0 est
    // une valeur (aucun retard du matériel). Les durées sont en secondes, les fenêtres et les décalages en
    // millisecondes, les fréquences en hertz, les volumes en part de la pleine échelle.
    [CreateAssetMenu(menuName = "Larsen/Réglages du temps", fileName = "ReglagesDuTemps")]
    public sealed class ReglagesDuTemps : ScriptableObject
    {
        [Header("Le morceau de synthèse")]
        [Tooltip("battements par minute ; le premier temps tombe au premier échantillon du morceau")]
        public float tempo;
        [Tooltip("temps : la longueur de la boucle, un nombre pair")]
        public int tempsDeLaBoucle;
        [Tooltip("la graine du bruit de la caisse claire et du charleston, positive")]
        public int graineDuBruit;
        [Tooltip("s : entre la décision de jouer et le premier échantillon, pour que le départ tombe à un instant connu de l'horloge audio")]
        public float delaiDuDepart;
        [Tooltip("s : au-delà de cet écart entre la musique entendue et l'horloge du morceau, l'horloge se recale sur la musique")]
        public float ecartDeRecalage;
        [Tooltip("s")]
        public float dureeDeLaGrosseCaisse;
        [Tooltip("Hz : la grosse caisse part de là…")]
        public float frequenceDeDepartDeLaGrosseCaisse;
        [Tooltip("Hz : … et descend jusque-là")]
        public float frequenceDArriveeDeLaGrosseCaisse;
        public float volumeDeLaGrosseCaisse;
        [Tooltip("s")]
        public float dureeDeLaCaisseClaire;
        public float volumeDeLaCaisseClaire;
        [Tooltip("s")]
        public float dureeDuCharleston;
        public float volumeDuCharleston;

        [Header("Le jugement")]
        [Tooltip("ms : de part et d'autre du temps, au départ")]
        public float demiFenetreDeDepart;
        [Tooltip("ms : la plus étroite que le joueur peut régler")]
        public float demiFenetreMin;
        [Tooltip("ms : la plus large que le joueur peut régler")]
        public float demiFenetreMax;
        [Tooltip("ms : de combien un cran de réglage change la fenêtre")]
        public float pasDeLaFenetre;
        [Tooltip("ms : le retard du matériel du joueur au départ ; 0 est une valeur")]
        public float decalageDeDepart;
        [Tooltip("ms : le calibrage ne mesure pas au-delà, en avance comme en retard")]
        public float decalageMax;
        [Tooltip("ms : de combien un cran de réglage à la main change le retard du son")]
        public float pasDuDecalage;
        [Tooltip("part des dégâts de base qu'un coup sur le temps ajoute : 0,5 pour +50 %")]
        public float bonusDeDegats;
        [Tooltip("tapes : combien le calibrage en demande")]
        public int tapesDuCalibrage;
        [Tooltip("ms : au-delà de cette dispersion des tapes (l'écart médian à leur médiane), le calibrage est refusé et se recommence")]
        public float dispersionMaxDuCalibrage;

        [Header("Le son de réussite")]
        [Tooltip("Hz")]
        public float frequenceDeLaReussite;
        [Tooltip("le partiel sonne à la fréquence multipliée par ce rapport")]
        public float rapportDuPartiel;
        [Tooltip("s")]
        public float dureeDeLaReussite;
        public float volumeDeLaReussite;

        [Header("L'anneau")]
        [Tooltip("m : le rayon de l'anneau au repos")]
        public float rayonDeLAnneau;
        [Tooltip("m : la largeur du trait")]
        public float epaisseurDeLAnneau;
        [Tooltip("segments : en combien de pans le maillage de l'anneau est découpé")]
        public int segmentsDeLAnneau;
        [Tooltip("m : au-dessus des pieds du héros, pour ne pas se confondre avec le sol")]
        public float hauteurDeLAnneau;
        [Tooltip("part du rayon dont l'anneau grandit sur chaque temps")]
        public float amplitudeDuBattement;
        [Tooltip("part d'un temps que dure le battement, puis l'anneau revient au repos")]
        public float dureeDuBattement;
        [Tooltip("part du rayon dont l'anneau grandit quand il éclate")]
        public float tailleDeLEclat;
        [Tooltip("s d'horloge audio : l'éclat d'un geste juste")]
        public float dureeDeLEclat;

        [Header("La pause")]
        [Tooltip("points de la toile : la taille du nom de chaque ligne de la pause")]
        public int tailleDuTexteDeLEcran;
        [Tooltip("le voile posé sur tout l'écran derrière le panneau : sombre et froid, jamais rouge (le rouge est celui du danger)")]
        public Color couleurDuFondDeLEcran;
        [Tooltip("part de la course du stick : au-delà, une poussée compte une pression dans la pause ; la suivante attend qu'il repasse sous ce seuil")]
        public float seuilDuStick;
        [Tooltip("le panneau sous le texte de la pause : opaque (alpha 1), sombre et froid")]
        public Color couleurDuPanneau;
        [Tooltip("le texte de la pause")]
        public Color couleurDuTexte;
        [Tooltip("le nom de la ligne choisie : froid, jamais rouge")]
        public Color couleurDuChoix;
        [Tooltip("les phrases qui disent ce qu'une ligne change, et la ligne des touches")]
        public Color couleurDesPhrases;
        [Tooltip("points de la toile : le titre « Pause »")]
        public int tailleDuTitre;
        [Tooltip("points de la toile : la phrase sous une ligne de réglage")]
        public int tailleDesPhrases;
        [Tooltip("points de la toile : les millisecondes, en petit derrière le nom d'une ligne")]
        public int tailleDesMillisecondes;
        [Tooltip("points de la toile : la ligne des touches, en bas du panneau")]
        public int tailleDeLAide;
        [Tooltip("unités de la toile : la largeur du panneau ; sa hauteur suit son texte")]
        public float largeurDuPanneau;
        [Tooltip("unités de la toile : entre le bord du panneau et son texte")]
        public float margeDuPanneau;
        [Tooltip("unités de la toile : entre deux lignes du panneau")]
        public float ecartEntreLesLignes;
        [Tooltip("unités de la toile : la largeur de la zone de chaque flèche ◄ ► d'une ligne de réglage")]
        public float largeurDesFleches;
        [Tooltip("une flèche ◄ ► arrivée au bout de sa plage : éteinte, froide et sombre")]
        public Color couleurDeLaFlecheEteinte;
        [Tooltip("le fond de la ligne que le pointeur survole : froid, à peine plus clair que le panneau")]
        public Color couleurDuSurvol;
        [Tooltip("unités de la toile : la hauteur d'une rangée de texte d'une phrase")]
        public float hauteurDUneRangeeDePhrase;
        [Tooltip("rangées que la phrase de la tolérance se réserve : la hauteur du panneau ne dépend pas de son texte")]
        public int rangeesDeLaPhraseDeLaTolerance;
        [Tooltip("rangées que la phrase du retard du son se réserve, quoi qu'elle dise (le réglage, la mesure en cours, son refus, sa réussite)")]
        public int rangeesDeLaPhraseDuRetard;
        [Tooltip("unités de la toile : le diamètre au repos du témoin du temps, le disque qui bat avec le morceau sur la ligne du retard")]
        public float tailleDuTemoin;
        [Tooltip("le témoin du temps entre deux temps : froid et sombre ; sur le temps, il prend la couleur du choix")]
        public Color couleurDuTemoinEteint;
        [Tooltip("rangées que la phrase du combat suspendu se réserve, sous le titre de la pause")]
        public int rangeesDeLaPhraseDuCombat;
        [Tooltip("unités de la toile : la largeur de la page « Commandes et règles » ; sa hauteur suit ses rangées")]
        public float largeurDeLaPage;
        [Tooltip("unités de la toile : entre le bord de la page et son texte")]
        public float margeDeLaPage;
        [Tooltip("unités de la toile : entre la colonne des commandes et celle des règles")]
        public float ecartEntreLesColonnes;
        [Tooltip("points de la toile : la taille des commandes et des règles de la page")]
        public int tailleDuTexteDeLaPage;
        [Tooltip("unités de la toile : la hauteur d'une rangée de texte de la page")]
        public float hauteurDUneRangeeDeLaPage;
        [Tooltip("unités de la toile : entre deux textes d'une colonne de la page")]
        public float ecartEntreLesTextesDeLaPage;
        [Tooltip("unités de la toile : la hauteur du titre de la page")]
        public float hauteurDuTitreDeLaPage;
        [Tooltip("rangées que la ligne du retour à la pause se réserve, en bas de la page")]
        public int rangeesDuRetourDeLaPage;
        [Tooltip("pixels : la largeur de l'écran pour laquelle la toile est dessinée ; elle suit la hauteur de l'écran")]
        public float largeurDeReference;
        [Tooltip("pixels : la hauteur de l'écran pour laquelle la toile est dessinée ; une unité de la toile vaut un pixel à cette hauteur")]
        public float hauteurDeReference;

        // La recette que le cœur fabrique en morceau.
        public RecetteDuMorceau Recette() => new RecetteDuMorceau
        {
            Tempo = tempo,
            NombreDeTemps = tempsDeLaBoucle,
            Graine = (uint)Mathf.Max(0, graineDuBruit),
            DureeDeLaGrosseCaisse = dureeDeLaGrosseCaisse,
            FrequenceDeDepartDeLaGrosseCaisse = frequenceDeDepartDeLaGrosseCaisse,
            FrequenceDArriveeDeLaGrosseCaisse = frequenceDArriveeDeLaGrosseCaisse,
            VolumeDeLaGrosseCaisse = volumeDeLaGrosseCaisse,
            DureeDeLaCaisseClaire = dureeDeLaCaisseClaire,
            VolumeDeLaCaisseClaire = volumeDeLaCaisseClaire,
            DureeDuCharleston = dureeDuCharleston,
            VolumeDuCharleston = volumeDuCharleston,
        };

        public RecetteDuSonDeReussite RecetteDeLaReussite() => new RecetteDuSonDeReussite
        {
            Frequence = frequenceDeLaReussite,
            RapportDuPartiel = rapportDuPartiel,
            Duree = dureeDeLaReussite,
            Volume = volumeDeLaReussite,
        };
    }
}
