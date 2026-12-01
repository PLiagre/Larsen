using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Les chiffres du combo et des couches du morceau : les seuils qui ouvrent les couches, la chute sur un coup reçu,
    // l'érosion, le plafond des couches disponibles, le combo le plus haut, la mesure et le passage d'un gain à l'autre, et les notes des
    // couches de synthèse. Aucun n'a de valeur dans le code : ils vivent dans `ReglagesDesCouches.asset`. Les durées sont
    // en secondes, les fondamentales en hertz, les rapports en multiples de la fondamentale, les volumes en part de la
    // pleine échelle. Les tambours et le tempo viennent des réglages du temps.
    [CreateAssetMenu(menuName = "Larsen/Réglages des couches", fileName = "ReglagesDesCouches")]
    public sealed class ReglagesDesCouches : ScriptableObject
    {
        [Header("Le combo")]
        [Tooltip("le combo qui ouvre chaque couche, dans l'ordre des couches : le premier vaut 0, chacun dépasse le précédent")]
        public int[] seuils;
        [Tooltip("ce qu'un coup reçu retire au combo")]
        public int chuteSurUnCoup;
        [Tooltip("temps : sans geste juste pendant autant de temps, le combo commence à s'éroder")]
        public int tempsAvantLErosion;
        [Tooltip("ce que chaque temps retire au combo une fois l'érosion commencée")]
        public int erosionParTemps;
        [Tooltip("couches : le plafond que le combo ne dépasse pas")]
        public int couchesDisponibles;
        [Tooltip("le combo le plus haut, au moins le seuil de la dernière couche disponible ; assez bas pour qu'un coup reçu à ce combo referme une couche")]
        public int comboMaximal;

        [Header("Le compteur")]
        [Tooltip("points : la taille du nombre du combo")]
        public int tailleDuCompteur;
        [Tooltip("m : au-dessus du pivot du héros, le point de l'épaule où le compteur se rapporte")]
        public float hauteurDuCompteur;
        [Tooltip("pixels de l'écran : de combien le nombre se pose à droite et au-dessus de ce point")]
        public Vector2 decalageDuCompteur;
        [Tooltip("la couleur du nombre : froide, jamais rouge (le rouge est celui du danger)")]
        public Color couleurDuCompteur;
        [Tooltip("points : la taille du mot « combo » posé après le nombre")]
        public int tailleDuMotCombo;
        [Tooltip("pixels de référence de la toile : l'espace entre le nombre et le mot « combo »")]
        public float ecartDuMotCombo;
        [Tooltip("la couleur du mot « combo » : froide, jamais rouge (le rouge est celui du danger)")]
        public Color couleurDuMotCombo;

        [Header("Le combo fixe")]
        [Tooltip("points : la taille de « Combo n », sur la rangée fixe sous la jauge de l'ultime")]
        public int tailleDuTexteDuCombo;
        [Tooltip("pixels : la largeur réservée à « Combo n », assez pour le combo le plus haut")]
        public float largeurDuTexteDuCombo;
        [Tooltip("pixels : la hauteur de la rangée fixe ; ses textes et ses marques y tiennent")]
        public float hauteurDeLaRangeeDuCombo;
        [Tooltip("pixels : entre le bas de la jauge de l'ultime et le haut de la rangée fixe")]
        public float ecartSousLUltime;
        [Tooltip("la couleur de « Combo n » : froide, jamais rouge (le rouge est celui du danger)")]
        public Color couleurDuTexteDuCombo;
        [Tooltip("pixels : le côté d'une marque du délai de l'érosion, une par temps du délai")]
        public float tailleDUneMarqueDuCombo;
        [Tooltip("pixels : entre deux marques du délai")]
        public float ecartEntreLesMarquesDuCombo;
        [Tooltip("une marque d'un temps qui reste avant l'érosion : froide, jamais rouge")]
        public Color couleurDUneMarqueAllumee;
        [Tooltip("une marque d'un temps passé sans geste juste : froide et sombre")]
        public Color couleurDUneMarqueEteinte;
        [Tooltip("points : la taille des mots du délai, « · retombe dans », « temps » et « · retombe : −n par temps »")]
        public int tailleDesMotsDuDelai;
        [Tooltip("la couleur des mots du délai : froide, jamais rouge (le rouge est celui du danger)")]
        public Color couleurDesMotsDuDelai;
        [Tooltip("pixels : la largeur réservée à « · retombe dans », après « Combo n »")]
        public float largeurDuMotRetombe;
        [Tooltip("pixels : la largeur réservée à « temps », après les marques")]
        public float largeurDuMotTemps;
        [Tooltip("pixels : la largeur réservée à « · retombe : −n par temps », qui prend la place des marques et de leurs mots quand elles sont toutes éteintes")]
        public float largeurDeLErosion;
        [Tooltip("pixels : entre un mot du délai et les marques")]
        public float ecartDesMotsDuDelai;
        [Tooltip("pixels : entre le bas de la ligne du combo et le haut de la phrase du prochain seuil, posée dessous")]
        public float ecartDuSeuil;
        [Tooltip("pixels : la largeur réservée à la phrase du prochain seuil, assez pour la plus longue")]
        public float largeurDuSeuil;
        [Tooltip("points : la taille de la phrase du prochain seuil")]
        public int tailleDuSeuil;
        [Tooltip("la couleur de la phrase du prochain seuil : froide, jamais rouge")]
        public Color couleurDuSeuil;

        [Header("Les couches")]
        [Tooltip("temps : une couche change d'état au premier échantillon d'une mesure")]
        public int tempsParMesure;
        [Tooltip("s : le passage du gain d'une couche à l'autre, depuis le premier échantillon de la mesure, pour que le son ne claque pas")]
        public float rampeDesCouches;
        [Tooltip("tampons de mixage : ce que le fil audio a pu mixer au-delà de l'échantillon que le jeu lit ; un changement se programme plus loin")]
        public int tamponsDAvance;

        [Header("Les notes")]
        [Tooltip("Hz : une fondamentale par mesure, reprises en boucle ; leur nombre divise celui des mesures de la boucle")]
        public float[] fondamentales;
        [Tooltip("le chant grave, sur le premier temps de chaque mesure : multiple de la fondamentale")]
        public float rapportDuChant;
        [Tooltip("s")]
        public float dureeDuChant;
        public float volumeDuChant;
        [Tooltip("la basse, sur chaque croche : multiple de la fondamentale")]
        public float rapportDeLaBasse;
        [Tooltip("s")]
        public float dureeDeLaBasse;
        public float volumeDeLaBasse;
        [Tooltip("les guitares, un accord sur chaque temps : multiple de la fondamentale")]
        public float rapportDesGuitares;
        [Tooltip("les notes de l'accord, en multiples de celle des guitares")]
        public float[] rapportsDeLAccord;
        [Tooltip("s")]
        public float dureeDesGuitares;
        [Tooltip("le gain de l'accord avant l'écrêtage, au moins 1")]
        public float saturationDesGuitares;
        public float volumeDesGuitares;
        [Tooltip("les chœurs, une nappe par mesure : multiples de la fondamentale")]
        public float[] rapportsDesChoeurs;
        [Tooltip("s : au plus une mesure")]
        public float dureeDesChoeurs;
        public float volumeDesChoeurs;

        // Les règles du combo que le cœur applique.
        public ReglesDuCombo Regles() => new ReglesDuCombo(seuils, chuteSurUnCoup, tempsAvantLErosion, erosionParTemps, couchesDisponibles, comboMaximal);

        // Les couches ouvertes quand le combo est nul : celles avec lesquelles le morceau part.
        public int CouchesAuDepart() => new Combo(Regles()).CouchesOuvertes;

        // La recette des quatre couches, sur les tambours et le tempo de `tambours`.
        public RecetteDesCouches Recette(RecetteDuMorceau tambours) => new RecetteDesCouches
        {
            Tambours = tambours,
            TempsParMesure = tempsParMesure,
            Fondamentales = EnDoubles(fondamentales),
            RapportDuChant = rapportDuChant,
            DureeDuChant = dureeDuChant,
            VolumeDuChant = volumeDuChant,
            RapportDeLaBasse = rapportDeLaBasse,
            DureeDeLaBasse = dureeDeLaBasse,
            VolumeDeLaBasse = volumeDeLaBasse,
            RapportDesGuitares = rapportDesGuitares,
            RapportsDeLAccord = EnDoubles(rapportsDeLAccord),
            DureeDesGuitares = dureeDesGuitares,
            SaturationDesGuitares = saturationDesGuitares,
            VolumeDesGuitares = volumeDesGuitares,
            RapportsDesChoeurs = EnDoubles(rapportsDesChoeurs),
            DureeDesChoeurs = dureeDesChoeurs,
            VolumeDesChoeurs = volumeDesChoeurs,
        };

        static double[] EnDoubles(float[] valeurs) => valeurs == null ? null : Array.ConvertAll(valeurs, v => (double)v);
    }
}
