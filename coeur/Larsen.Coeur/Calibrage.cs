using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>
    /// Le calibrage du décalage audio : le joueur tape sur les temps qu'il entend, et l'écart de ses tapes
    /// au temps le plus proche, lu sans décalage, dit le retard de son matériel. Le décalage mesuré est la
    /// médiane de ces écarts : une tape ratée ne le déplace pas.
    /// </summary>
    public static class Calibrage
    {
        /// <summary>
        /// Le décalage, en millisecondes, mesuré sur les tapes faites après autant d'échantillons joués.
        /// Une liste vide, ou plus courte que <paramref name="tapesDemandees"/>, ne mesure rien : elle est refusée.
        /// </summary>
        public static double Mesurer(Horloge horloge, IReadOnlyList<long> tapes, int tapesDemandees)
        {
            if (horloge == null)
            {
                throw new ArgumentNullException(nameof(horloge));
            }
            if (tapes == null)
            {
                throw new ArgumentNullException(nameof(tapes));
            }
            if (tapesDemandees <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tapesDemandees), tapesDemandees, "un calibrage demande au moins une tape");
            }
            if (tapes.Count == 0)
            {
                throw new ArgumentException("aucune tape : le calibrage ne mesure rien", nameof(tapes));
            }
            if (tapes.Count < tapesDemandees)
            {
                throw new ArgumentException($"{tapes.Count} tapes sur les {tapesDemandees} demandées : le calibrage n'est pas fini", nameof(tapes));
            }

            return Mediane(Ecarts(horloge, tapes));
        }

        /// <summary>
        /// La dispersion des tapes, en millisecondes : l'écart médian de leurs écarts à leur médiane. Des tapes
        /// régulières la gardent petite ; des tapes au hasard, ou un retard proche d'un demi-temps (dont les écarts se
        /// replient d'un temps sur l'autre), la rendent grande, et le décalage mesuré n'a alors pas de sens.
        /// Une liste vide est refusée.
        /// </summary>
        public static double Dispersion(Horloge horloge, IReadOnlyList<long> tapes)
        {
            if (horloge == null)
            {
                throw new ArgumentNullException(nameof(horloge));
            }
            if (tapes == null || tapes.Count == 0)
            {
                throw new ArgumentException("aucune tape : la dispersion ne mesure rien", nameof(tapes));
            }
            double[] ecarts = Ecarts(horloge, tapes);
            double mediane = Mediane((double[])ecarts.Clone());
            for (int i = 0; i < ecarts.Length; i++)
            {
                ecarts[i] = Math.Abs(ecarts[i] - mediane);
            }
            return Mediane(ecarts);
        }

        // Les écarts des tapes au temps le plus proche, lus sans décalage, en millisecondes.
        private static double[] Ecarts(Horloge horloge, IReadOnlyList<long> tapes)
        {
            var ecarts = new double[tapes.Count];
            for (int i = 0; i < tapes.Count; i++)
            {
                ecarts[i] = horloge.EcartAuTempsLePlusProche(tapes[i]);
            }
            return ecarts;
        }

        // La médiane ; le tableau est trié en place.
        private static double Mediane(double[] valeurs)
        {
            Array.Sort(valeurs);
            int milieu = valeurs.Length / 2;
            return valeurs.Length % 2 == 1 ? valeurs[milieu] : (valeurs[milieu - 1] + valeurs[milieu]) / 2.0;
        }
    }
}
