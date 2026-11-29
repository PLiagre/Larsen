using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>
    /// Un geste d'épreuve : il vise un temps du morceau et tombe à un écart connu de lui, compté en
    /// échantillons, donc exact.
    /// </summary>
    public readonly struct GesteDEpreuve
    {
        public long TempsVise { get; }

        /// <summary>L'écart voulu au temps visé, en échantillons : positif en retard.</summary>
        public long EcartEnEchantillons { get; }

        /// <summary>Le nombre d'échantillons joués quand le geste est fait.</summary>
        public long Echantillons { get; }

        public GesteDEpreuve(long tempsVise, long ecartEnEchantillons, long echantillons)
        {
            TempsVise = tempsVise;
            EcartEnEchantillons = ecartEnEchantillons;
            Echantillons = echantillons;
        }

        public override string ToString() => $"geste à {EcartEnEchantillons} échantillons du temps {TempsVise}";
    }

    /// <summary>Un geste que le juge ne classe pas comme la fenêtre le veut.</summary>
    public readonly struct GesteMalClasse
    {
        public GesteDEpreuve Geste { get; }

        /// <summary>Le verdict que la fenêtre veut, calculé depuis l'écart voulu, sans l'horloge.</summary>
        public bool Attendu { get; }

        public GesteJuge Juge { get; }

        public GesteMalClasse(GesteDEpreuve geste, bool attendu, GesteJuge juge)
        {
            Geste = geste;
            Attendu = attendu;
            Juge = juge;
        }

        public override string ToString() =>
            $"{Geste} : attendu {(Attendu ? "sur le temps" : "hors du temps")}, jugé {Juge}";
    }

    /// <summary>
    /// L'épreuve du jugement : des gestes placés à l'échantillon près autour d'un temps, jugés par le juge,
    /// comparés au verdict que la fenêtre veut. Ce verdict se calcule en décimal depuis l'écart voulu,
    /// sans passer par l'horloge : |écart − décalage| ≤ demi-fenêtre, bornes comprises.
    /// </summary>
    public static class EpreuveDuJugement
    {
        /// <summary>
        /// Le geste qui tombe à <paramref name="ecartEnEchantillons"/> du temps visé. Le temps doit tomber
        /// pile sur un échantillon, sinon l'écart du geste ne serait connu qu'à un arrondi près.
        /// </summary>
        public static GesteDEpreuve Placer(Horloge horloge, long tempsVise, long ecartEnEchantillons)
        {
            if (horloge == null)
            {
                throw new ArgumentNullException(nameof(horloge));
            }
            decimal position = (decimal)horloge.Carte.InstantDuTemps(tempsVise) * horloge.Frequence;
            if (position != decimal.Truncate(position))
            {
                throw new ArgumentException($"le temps {tempsVise} ne tombe pas sur un échantillon : l'écart d'un geste n'y serait pas exact", nameof(tempsVise));
            }
            long echantillons = (long)position + ecartEnEchantillons;
            if (echantillons < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(ecartEnEchantillons), ecartEnEchantillons, "le geste tomberait avant le premier échantillon");
            }
            return new GesteDEpreuve(tempsVise, ecartEnEchantillons, echantillons);
        }

        /// <summary>
        /// Les gestes que le juge classe autrement que la fenêtre le veut, ou qu'il rapporte à un autre
        /// temps que leur temps visé. Une épreuve sans geste ne prouve rien : elle lève.
        /// </summary>
        public static IReadOnlyList<GesteMalClasse> MalClasses(JugeDuTemps juge, IReadOnlyList<GesteDEpreuve> gestes,
            double demiFenetreMs, double decalageMs)
        {
            if (juge == null)
            {
                throw new ArgumentNullException(nameof(juge));
            }
            return MalClasses(gestes, juge.Horloge.Frequence, demiFenetreMs, decalageMs,
                echantillons => juge.Juger(echantillons, demiFenetreMs, decalageMs));
        }

        /// <summary>
        /// La même épreuve, pour un jugement donné en fonction des échantillons joués : celui de
        /// <see cref="JugeDuTemps"/>, ou un jugement fautif qui prouve que l'épreuve sait échouer.
        /// </summary>
        public static IReadOnlyList<GesteMalClasse> MalClasses(IReadOnlyList<GesteDEpreuve> gestes, int frequence,
            double demiFenetreMs, double decalageMs, Func<long, GesteJuge> juger)
        {
            if (juger == null)
            {
                throw new ArgumentNullException(nameof(juger));
            }
            if (gestes == null || gestes.Count == 0)
            {
                throw new InvalidOperationException("l'épreuve ne porte aucun geste : elle ne prouve rien");
            }
            var malClasses = new List<GesteMalClasse>();
            foreach (GesteDEpreuve geste in gestes)
            {
                GesteJuge verdict = juger(geste.Echantillons);
                bool attendu = Attendu(geste, frequence, demiFenetreMs, decalageMs);
                if (verdict.SurLeTemps != attendu || verdict.Indice != geste.TempsVise)
                {
                    malClasses.Add(new GesteMalClasse(geste, attendu, verdict));
                }
            }
            return malClasses;
        }

        private static bool Attendu(GesteDEpreuve geste, int frequence, double demiFenetreMs, double decalageMs)
        {
            decimal ecartMs = geste.EcartEnEchantillons * 1000m / frequence;
            return Math.Abs(ecartMs - (decimal)decalageMs) <= (decimal)demiFenetreMs;
        }
    }
}
