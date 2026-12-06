using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>
    /// La mesure du tirage : n tirages d'une graine sur un équipement vide, le compte de chaque rareté, sa part en
    /// points sur les n tirages demandés, et l'écart à la part de son poids dans le butin de référence (poids sur
    /// la somme des poids, fois 100). La référence se lit dans la donnée, jamais dans le code : des tirages faits
    /// avec d'autres poids s'y voient. Les tirages d'une run sous contrainte se mesurent avec les poids de la run, qui
    /// sont alors aussi la référence. Une part ou un écart non calculé vaut -1 ; un relevé vide n'est jamais accepté.
    /// </summary>
    public sealed class MesureDuTirage
    {
        /// <summary>L'écart, en points, que la preuve du tirage accepte entre la part d'une rareté et celle de son poids.</summary>
        public const double EcartTolere = 2.0;

        private const int NombreDeRaretes = (int)Rarete.Legendaire + 1;

        private readonly int[] _comptes;
        private readonly double[] _partsAttendues;

        /// <summary>Les tirages demandés.</summary>
        public int Tirages { get; }

        /// <summary>Les tirages qui n'ont rendu aucun objet.</summary>
        public int Absences { get; }

        private MesureDuTirage(int tirages, int[] comptes, int absences, double[] partsAttendues)
        {
            Tirages = tirages;
            _comptes = comptes;
            Absences = absences;
            _partsAttendues = partsAttendues;
        }

        /// <summary>Mesure <paramref name="tirages"/> tirages du butin, contre ses propres poids.</summary>
        public static MesureDuTirage Mesurer(Butin butin, ulong graine, int tirages) => Mesurer(butin, butin, graine, tirages);

        /// <summary>
        /// Mesure <paramref name="tirages"/> tirages du butin <paramref name="tire"/> à la graine
        /// <paramref name="graine"/>, contre les poids du butin <paramref name="reference"/>.
        /// </summary>
        public static MesureDuTirage Mesurer(Butin tire, Butin reference, ulong graine, int tirages)
        {
            if (tire == null)
            {
                throw new ArgumentNullException(nameof(tire));
            }
            if (reference == null)
            {
                throw new ArgumentNullException(nameof(reference));
            }
            if (tirages < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tirages), tirages, "un nombre de tirages est positif ou nul");
            }
            return Mesurer(new Tirage(tire, graine), PoidsDuFichier(reference), tirages);
        }

        /// <summary>
        /// Mesure <paramref name="tirages"/> tirages du butin <paramref name="tire"/> à la graine <paramref name="graine"/>,
        /// tirés selon <paramref name="poids"/> (ceux d'une run, rangés par <see cref="Rarete"/>) et jugés contre eux.
        /// </summary>
        public static MesureDuTirage Mesurer(Butin tire, IReadOnlyList<int> poids, ulong graine, int tirages)
        {
            if (tire == null)
            {
                throw new ArgumentNullException(nameof(tire));
            }
            if (tirages < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tirages), tirages, "un nombre de tirages est positif ou nul");
            }
            var tirage = new Tirage(tire, graine, true, poids);
            return Mesurer(tirage, new[] { tirage.Poids(Rarete.Commun), tirage.Poids(Rarete.Rare), tirage.Poids(Rarete.Legendaire) }, tirages);
        }

        private static int[] PoidsDuFichier(Butin butin) => new[] { butin.Poids(Rarete.Commun), butin.Poids(Rarete.Rare), butin.Poids(Rarete.Legendaire) };

        // Les tirages sur un équipement vide, comptés par rareté, puis la part attendue de chaque rareté d'après les poids
        // de référence.
        private static MesureDuTirage Mesurer(Tirage tirage, int[] reference, int tirages)
        {
            Butin tire = tirage.Butin;
            var equipement = new Equipement(tire);
            var comptes = new int[NombreDeRaretes];
            int absences = 0;
            for (int i = 0; i < tirages; i++)
            {
                Objet? objet = tirage.Tirer(equipement);
                if (objet == null)
                {
                    absences++;
                }
                else
                {
                    comptes[(int)objet.Rarete]++;
                }
            }

            double somme = 0;
            for (int r = 0; r < NombreDeRaretes; r++)
            {
                somme += reference[r];
            }
            var attendues = new double[NombreDeRaretes];
            for (int r = 0; r < NombreDeRaretes; r++)
            {
                attendues[r] = 100.0 * reference[r] / somme;
            }
            return new MesureDuTirage(tirages, comptes, absences, attendues);
        }

        /// <summary>Les tirages qui ont rendu un objet de la rareté <paramref name="rarete"/>.</summary>
        public int Compte(Rarete rarete) => _comptes[(int)rarete];

        /// <summary>La part de la rareté, en points sur les tirages demandés ; -1 sans tirage.</summary>
        public double Part(Rarete rarete) => Tirages == 0 ? -1 : 100.0 * _comptes[(int)rarete] / Tirages;

        /// <summary>La part du poids de la rareté dans le butin de référence, en points.</summary>
        public double PartAttendue(Rarete rarete) => _partsAttendues[(int)rarete];

        /// <summary>La part mesurée moins la part attendue, en points ; -1 sans tirage.</summary>
        public double Ecart(Rarete rarete) => Tirages == 0 ? -1 : Part(rarete) - PartAttendue(rarete);

        /// <summary>Le plus grand écart, en valeur absolue, sur les trois raretés ; -1 sans tirage.</summary>
        public double EcartMax
        {
            get
            {
                if (Tirages == 0)
                {
                    return -1;
                }
                double max = 0;
                for (int r = 0; r < NombreDeRaretes; r++)
                {
                    max = Math.Max(max, Math.Abs(Ecart((Rarete)r)));
                }
                return max;
            }
        }

        /// <summary>Vrai si le relevé n'est pas vide et qu'aucune part ne s'écarte de plus de <see cref="EcartTolere"/> points de son poids.</summary>
        public bool Accepte => Tirages > 0 && EcartMax <= EcartTolere;
    }
}
