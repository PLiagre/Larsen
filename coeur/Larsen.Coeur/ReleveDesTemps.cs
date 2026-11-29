using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>Un temps relevé : l'instant que l'horloge annonce, celui qu'on attend, et leur écart.</summary>
    public readonly struct TempsReleve
    {
        public long Indice { get; }

        /// <summary>L'instant du temps tel que l'horloge l'annonce, en secondes.</summary>
        public double InstantAnnonce { get; }

        /// <summary>L'instant du temps tel qu'on l'attend, recalculé sans l'horloge, en secondes.</summary>
        public double InstantAttendu { get; }

        /// <summary>L'écart signé, en millisecondes : positif quand l'horloge annonce le temps en retard.</summary>
        public double EcartMs => (InstantAnnonce - InstantAttendu) * 1000.0;

        public TempsReleve(long indice, double instantAnnonce, double instantAttendu)
        {
            Indice = indice;
            InstantAnnonce = instantAnnonce;
            InstantAttendu = instantAttendu;
        }

        public override string ToString() =>
            $"temps {Indice} : annoncé à {InstantAnnonce:R} s, attendu à {InstantAttendu:R} s, écart {EcartMs:R} ms";
    }

    /// <summary>
    /// Le relevé des temps d'un morceau : la mesure que la preuve de l'horloge et la commande de la
    /// démo partagent. Il fait avancer un compteur d'échantillons par tampons de tailles irrégulières,
    /// comme le fil audio les livre, et note pour chaque temps l'instant que l'horloge annonce au
    /// premier tampon qui le voit venir.
    /// </summary>
    public sealed class ReleveDesTemps
    {
        /// <summary>
        /// Des tailles de tampon telles qu'une sortie audio les livre, en échantillons, jouées en boucle.
        /// Elles sont irrégulières pour qu'aucun temps ne tombe toujours au même endroit d'un tampon.
        /// </summary>
        public static readonly IReadOnlyList<int> TamponsParDefaut = new[] { 512, 441, 1024, 256, 480, 2048, 333, 128 };

        private readonly TempsReleve[] _temps;

        public IReadOnlyList<TempsReleve> Temps => _temps;

        public ReleveDesTemps(IReadOnlyList<TempsReleve> temps)
        {
            _temps = new TempsReleve[temps.Count];
            for (int i = 0; i < temps.Count; i++)
            {
                _temps[i] = temps[i];
            }
        }

        /// <summary>Le plus grand écart du relevé, en valeur absolue et en millisecondes. Un relevé vide ne mesure rien : il lève.</summary>
        public double EcartMaxMs
        {
            get
            {
                if (_temps.Length == 0)
                {
                    throw new InvalidOperationException("le relevé ne porte aucun temps : il ne prouve rien");
                }
                double max = 0;
                foreach (TempsReleve t in _temps)
                {
                    max = Math.Max(max, Math.Abs(t.EcartMs));
                }
                return max;
            }
        }

        /// <summary>Les temps dont l'écart dépasse le seuil, en valeur absolue et en millisecondes.</summary>
        public IReadOnlyList<TempsReleve> Depassements(double seuilMs)
        {
            var depassements = new List<TempsReleve>();
            foreach (TempsReleve t in _temps)
            {
                if (Math.Abs(t.EcartMs) > seuilMs)
                {
                    depassements.Add(t);
                }
            }
            return depassements;
        }

        /// <summary>
        /// Relève chaque temps dont l'instant tombe avant la fin de la durée. Un temps sauté, quand un
        /// tampon dure plus qu'un temps, lève plutôt que de laisser un trou dans le relevé.
        /// </summary>
        public static ReleveDesTemps Mesurer(CarteDesTemps carte, int frequence, double dureeEnSecondes,
            IReadOnlyList<int>? taillesDesTampons = null)
        {
            if (double.IsNaN(dureeEnSecondes) || double.IsInfinity(dureeEnSecondes) || dureeEnSecondes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(dureeEnSecondes), dureeEnSecondes, "une durée est positive et finie");
            }
            IReadOnlyList<int> tailles = taillesDesTampons ?? TamponsParDefaut;
            if (tailles.Count == 0)
            {
                throw new ArgumentException("il faut au moins une taille de tampon", nameof(taillesDesTampons));
            }
            foreach (int taille in tailles)
            {
                if (taille <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(taillesDesTampons), taille, "un tampon a au moins un échantillon");
                }
            }

            var horloge = new Horloge(carte, frequence);
            long fin = (long)Math.Round(dureeEnSecondes * frequence);
            var releves = new List<TempsReleve>();
            long dernier = -1;
            long echantillons = 0;
            for (int tampon = 0; echantillons < fin; tampon++)
            {
                TempsDuMorceau prochain = horloge.ProchainTemps(echantillons);
                if (prochain.Existe && prochain.Indice > dernier && prochain.Instant < dureeEnSecondes)
                {
                    if (prochain.Indice != dernier + 1)
                    {
                        throw new InvalidOperationException(
                            $"le temps {dernier + 1} n'a été vu venir par aucun tampon : un tampon dure plus qu'un temps");
                    }
                    releves.Add(new TempsReleve(prochain.Indice, prochain.Instant, InstantAttendu(carte, prochain.Indice)));
                    dernier = prochain.Indice;
                }
                echantillons += tailles[tampon % tailles.Count];
            }
            return new ReleveDesTemps(releves);
        }

        // À tempo constant, l'instant attendu se recalcule en décimal depuis le tempo et le décalage
        // écrits dans la carte, sans le calcul flottant de l'horloge. Une liste donne ses instants.
        private static double InstantAttendu(CarteDesTemps carte, long indice)
        {
            if (!carte.EstConstante)
            {
                return carte.InstantDuTemps(indice);
            }
            return (double)((decimal)carte.Decalage + indice * 60m / (decimal)carte.Tempo);
        }
    }
}
