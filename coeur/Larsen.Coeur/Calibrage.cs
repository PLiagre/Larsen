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

            var ecarts = new double[tapes.Count];
            for (int i = 0; i < tapes.Count; i++)
            {
                ecarts[i] = horloge.EcartAuTempsLePlusProche(tapes[i]);
            }
            Array.Sort(ecarts);
            int milieu = ecarts.Length / 2;
            return ecarts.Length % 2 == 1 ? ecarts[milieu] : (ecarts[milieu - 1] + ecarts[milieu]) / 2.0;
        }
    }
}
