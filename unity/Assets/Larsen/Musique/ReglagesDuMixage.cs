using System;
using UnityEngine;

namespace Larsen
{
    // Les chiffres du mixage : le niveau de chaque famille de sons, en part de la pleine échelle, que prend le volume de
    // chacune de ses sources (`SourceDuMixage`) ; la crête que le morceau qui joue ne dépasse pas, toutes couches
    // ouvertes, au niveau de la musique ; la marge, en décibels, dont chaque son de coup, au volume de sa ligne, dépasse le
    // niveau moyen de la mesure la plus forte du morceau ; l'écart, en décibels, dont un sifflement et l'ennemi touché
    // sonnent sous le claquement de leur coup ; et la durée du début d'un son sur laquelle se mesure son niveau.
    // Aucun n'a de valeur dans le code : ils vivent dans `Musique/Resources/ReglagesDuMixage.asset`, lu dans `Resources`
    // par chaque source qui se range.
    [CreateAssetMenu(menuName = "Larsen/Réglages du mixage", fileName = "ReglagesDuMixage")]
    public sealed class ReglagesDuMixage : ScriptableObject
    {
        public const string NOM_RESSOURCE = "ReglagesDuMixage";

        [Header("Les familles")]
        [Tooltip("le volume de chaque source du morceau, en part de la pleine échelle")]
        public float niveauDeLaMusique;
        [Tooltip("le volume de chaque source des coups (impacts, parade, dash, coup reçu, ultime, geste juste, annonces des ennemis et du boss)")]
        public float niveauDesCoups;
        [Tooltip("le volume de chaque source de l'interface (le clic, les notes du butin, de la bourse, des pierres et de la borne)")]
        public float niveauDeLInterface;

        [Header("Ce que le mixage tient")]
        [Tooltip("la crête que le morceau qui joue ne dépasse pas, toutes couches ouvertes, en part de la pleine échelle")]
        public float creteMaximaleDeLaMusique;
        [Tooltip("dB : la marge dont chaque son de coup dépasse le niveau moyen de la mesure la plus forte du morceau")]
        public float margeDesCoupsSurLaMusique;
        [Tooltip("dB : un sifflement et l'ennemi touché sonnent au moins de tant sous le claquement de leur coup, pour que le claquement reste ce qu'on entend le mieux")]
        public float ecartSousLeClaquement;
        [Tooltip("s : le début d'un son sur lequel se mesure son niveau, sa valeur efficace")]
        public float dureeDuNiveau;

        // La donnée livrée ; nulle si elle manque.
        public static ReglagesDuMixage Livres() => Resources.Load<ReglagesDuMixage>(NOM_RESSOURCE);

        // Le niveau de la famille `famille`.
        public float Niveau(FamilleDuSon famille)
        {
            switch (famille)
            {
                case FamilleDuSon.Musique: return niveauDeLaMusique;
                case FamilleDuSon.Coups: return niveauDesCoups;
                case FamilleDuSon.Interface: return niveauDeLInterface;
                default: throw new ArgumentOutOfRangeException(nameof(famille), famille, "une famille du mixage");
            }
        }
    }
}
