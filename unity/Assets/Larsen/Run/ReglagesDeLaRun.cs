using UnityEngine;

namespace Larsen
{
    // Les chiffres de la run à l'écran : le compteur de la bourse à droite des cases de l'équipement, la note qui sonne
    // quand la bourse gagne, les mots qui se lisent au-dessus des portes, l'étal de la halte avec le feu et la veilleuse qui
    // le tiennent, les pierres des contraintes devant le cercle, la borne des lieux et le voile du passage d'une porte. Aucun
    // n'a de valeur dans le code : ils vivent dans `ReglagesDeLaRun.asset`, et un champ à 0 veut dire « non réglé ». Ce que
    // gagne la bourse vit dans le fichier de run, lu par le cœur. Les distances sont en mètres, les tailles d'écran en pixels,
    // les tailles de texte en points, la note en hertz, les durées du voile en temps de combat, le regard de la veilleuse en
    // degrés par seconde de l'horloge audio.
    [CreateAssetMenu(menuName = "Larsen/Réglages de la run", fileName = "ReglagesDeLaRun")]
    public sealed class ReglagesDeLaRun : ScriptableObject
    {
        [Header("Le compteur de la bourse")]
        [Tooltip("px : entre la droite de la dernière case de l'équipement et le compteur")]
        public float ecartALaDroiteDesCases;
        [Tooltip("px : la largeur du compteur")]
        public float largeurDuCompteur;
        [Tooltip("points : la taille du texte du compteur")]
        public int tailleDuTexteDuCompteur;
        [Tooltip("la couleur du texte du compteur : froide, jamais celle du danger")]
        public Color couleurDuCompteur;

        [Header("La note de la bourse")]
        [Tooltip("Hz : la note qui sonne quand la bourse gagne du cuivre ; distincte de celles des raretés")]
        public float frequenceDeLaNote;
        [Tooltip("× la note : la fréquence du second partiel, joué avec la note")]
        public float rapportDuPartielDeLaNote;
        [Tooltip("s : la durée de la note")]
        public float dureeDeLaNote;
        [Tooltip("part de la pleine échelle : le volume de la note")]
        public float volumeDeLaNote;

        [Header("Les mots des portes")]
        [Tooltip("points : la taille du texte des mots au-dessus des portes")]
        public int tailleDuTexteDesMots;
        [Tooltip("m : la hauteur des mots au-dessus du centre de la porte")]
        public float hauteurDesMots;
        [Tooltip("px : entre un mot et le bord de son fond")]
        public float rembourrageDesMots;
        [Tooltip("px : la largeur du fond d'un mot, jamais mesurée sur le texte")]
        public float largeurDUnMot;
        [Tooltip("px : la hauteur du fond d'un mot, jamais mesurée sur le texte")]
        public float hauteurDUnMot;
        [Tooltip("px : l'écart gardé entre un mot et l'interface ou le bord de l'écran")]
        public float margeDesMots;
        [Tooltip("la couleur du texte des mots : froide, jamais celle du danger")]
        public Color couleurDesMots;
        [Tooltip("la couleur du fond des mots : froide et sombre, jamais celle du danger")]
        public Color couleurDuFondDesMots;

        [Header("L'étal de la halte")]
        [Tooltip("m : de la place de départ du héros au milieu de l'étal, vers les portes")]
        public float distanceDeLEtal;
        [Tooltip("m : de centre à centre, entre deux objets de l'étal")]
        public float ecartEntreLesObjetsDeLEtal;
        [Tooltip("m : l'épaisseur du plateau posé au sol sous les objets")]
        public float epaisseurDuPlateau;
        [Tooltip("m : ce que le plateau dépasse autour des objets")]
        public float debordDuPlateau;
        [Tooltip("la couleur du plateau : froide et sombre, jamais celle du danger")]
        public Color couleurDuPlateau;
        [Tooltip("m : du milieu de l'étal au feu de la veilleuse, vers les portes")]
        public float reculDuFeu;
        [Tooltip("m : du feu à la veilleuse, à gauche pour qui regarde les portes")]
        public float ecartDeLaVeilleuse;
        [Tooltip("l'intensité de la lumière du feu de la veilleuse : posé sur le sol jouable, il éclaire moins qu'un feu du décor, pour que la zone du danger tranche encore sous lui")]
        public float intensiteDuFeuDeLaVeilleuse;
        [Tooltip("degrés par seconde de l'horloge audio : la vitesse à laquelle la veilleuse se tourne")]
        public float vitesseDuRegard;
        [Tooltip("m : à plat, en deçà de cette distance du héros, la veilleuse le regarde ; au-delà, elle regarde son feu")]
        public float distanceDuRegard;

        [Header("Les pierres des contraintes")]
        [Tooltip("m : de la place de départ du héros au milieu du rang des pierres, à l'opposé des portes")]
        public float distanceDesPierres;
        [Tooltip("m : de centre à centre, entre deux pierres du rang")]
        public float ecartEntreLesPierres;
        [Tooltip("m : la largeur d'une pierre, le long du rang")]
        public float largeurDUnePierre;
        [Tooltip("m : la hauteur d'une pierre, posée au sol")]
        public float hauteurDUnePierre;
        [Tooltip("m : l'épaisseur d'une pierre, en travers du rang")]
        public float epaisseurDUnePierre;
        [Tooltip("la couleur d'une pierre laissée : froide et sombre, jamais celle du danger")]
        public Color couleurDUnePierreEteinte;
        [Tooltip("la couleur d'une pierre prise : froide et claire, jamais celle du danger")]
        public Color couleurDUnePierreAllumee;
        [Tooltip("Hz : la note qui sonne quand une contrainte est prise ; distincte de celles des raretés et de la bourse")]
        public float frequenceDeLaNotePrise;
        [Tooltip("Hz : la note qui sonne quand une contrainte est laissée ; distincte des autres")]
        public float frequenceDeLaNoteLaissee;
        [Tooltip("× la note : la fréquence du second partiel des notes des pierres")]
        public float rapportDuPartielDesPierres;
        [Tooltip("s : la durée d'une note des pierres")]
        public float dureeDeLaNoteDesPierres;
        [Tooltip("part de la pleine échelle : le volume d'une note des pierres")]
        public float volumeDeLaNoteDesPierres;

        [Header("La borne des lieux")]
        [Tooltip("m : de la place de départ du héros à la borne, vers les portes")]
        public float distanceDeLaBorne;
        [Tooltip("m : de la place de départ du héros à la borne, à droite pour qui regarde les portes")]
        public float decalageDeLaBorne;
        [Tooltip("m : la largeur du fût de la borne, de chaque côté")]
        public float largeurDeLaBorne;
        [Tooltip("m : la hauteur du fût de la borne, posé au sol")]
        public float hauteurDeLaBorne;
        [Tooltip("m : la largeur de la tête de la borne, de chaque côté, posée sur le fût")]
        public float largeurDeLaTete;
        [Tooltip("m : la hauteur de la tête de la borne")]
        public float hauteurDeLaTete;
        [Tooltip("la couleur du fût de la borne : froide et sombre, jamais celle du danger")]
        public Color couleurDeLaBorne;
        [Tooltip("la couleur de la tête de la borne : froide et claire, jamais celle du danger")]
        public Color couleurDeLaTete;
        [Tooltip("Hz : la note qui sonne quand le lieu change ; distincte des autres notes")]
        public float frequenceDeLaNoteDeLaBorne;
        [Tooltip("× la note : la fréquence du second partiel de la note de la borne")]
        public float rapportDuPartielDeLaBorne;
        [Tooltip("s : la durée de la note de la borne")]
        public float dureeDeLaNoteDeLaBorne;
        [Tooltip("part de la pleine échelle : le volume de la note de la borne")]
        public float volumeDeLaNoteDeLaBorne;

        [Header("Le voile du passage")]
        [Tooltip("temps de combat : de la porte franchie au plus noir, où la salle change")]
        public float tempsDeFermeture;
        [Tooltip("temps de combat : du plus noir au voile levé")]
        public float tempsDOuverture;
        [Tooltip("la couleur du voile au plus noir : froide et sombre, opaque, jamais celle du danger")]
        public Color couleurDuVoile;
    }
}
