using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Un geste jugé : le temps auquel il se rapporte, son écart à ce temps tel que l'horloge le lit,
    /// le même écart corrigé du décalage calibré, et le verdict.
    /// </summary>
    public readonly struct GesteJuge
    {
        /// <summary>L'indice du temps le plus proche de l'instant corrigé.</summary>
        public long Indice { get; }

        /// <summary>L'écart signé de l'instant lu à ce temps, en millisecondes : positif en retard.</summary>
        public double EcartBrutMs { get; }

        /// <summary>L'écart brut moins le décalage calibré, en millisecondes : c'est lui que la fenêtre juge.</summary>
        public double EcartCorrigeMs { get; }

        public bool SurLeTemps { get; }

        public GesteJuge(long indice, double ecartBrutMs, double ecartCorrigeMs, bool surLeTemps)
        {
            Indice = indice;
            EcartBrutMs = ecartBrutMs;
            EcartCorrigeMs = ecartCorrigeMs;
            SurLeTemps = surLeTemps;
        }

        public override string ToString() =>
            $"temps {Indice} : écart {EcartBrutMs:R} ms, corrigé {EcartCorrigeMs:R} ms, {(SurLeTemps ? "sur le temps" : "hors du temps")}";
    }

    /// <summary>
    /// Le jugement d'un geste sur l'horloge du morceau. Le décalage calibré (positif quand les gestes du
    /// joueur arrivent en retard, par la latence de son matériel) se retire de l'instant du geste ; le
    /// temps le plus proche de cet instant corrigé est son temps. Le geste est sur le temps quand son
    /// écart corrigé tient dans la demi-fenêtre, bornes comprises. Juger ne change rien au geste : un
    /// geste hors du temps part quand même, avec son effet entier.
    /// </summary>
    public sealed class JugeDuTemps
    {
        // Les instants sont des flottants : un geste pile sur la borne peut en sortir d'un arrondi
        // (quelques 1e-13 ms sur cinq minutes de morceau). Un millionième de milliseconde reste très
        // loin sous un échantillon (0,02 ms à 48 kHz) : la borne est comprise, l'échantillon d'après
        // ne l'est pas.
        private const double ArrondiMs = 1e-6;

        public Horloge Horloge { get; }

        public JugeDuTemps(Horloge horloge)
        {
            Horloge = horloge ?? throw new ArgumentNullException(nameof(horloge));
        }

        /// <summary>
        /// Juge le geste fait après <paramref name="echantillons"/> échantillons joués, avec la
        /// demi-fenêtre et le décalage calibré du joueur, en millisecondes.
        /// </summary>
        public GesteJuge Juger(long echantillons, double demiFenetreMs, double decalageMs)
        {
            if (double.IsNaN(demiFenetreMs) || double.IsInfinity(demiFenetreMs) || demiFenetreMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(demiFenetreMs), demiFenetreMs, "une demi-fenêtre est un nombre fini, positif ou nul");
            }
            if (double.IsNaN(decalageMs) || double.IsInfinity(decalageMs))
            {
                throw new ArgumentOutOfRangeException(nameof(decalageMs), decalageMs, "un décalage est un nombre fini");
            }
            double instant = Horloge.Instant(echantillons);
            TempsDuMorceau temps = Horloge.TempsLePlusProcheDeLInstant(instant - decalageMs / 1000.0);
            double brut = (instant - temps.Instant) * 1000.0;
            double corrige = brut - decalageMs;
            return new GesteJuge(temps.Indice, brut, corrige, Math.Abs(corrige) <= demiFenetreMs + ArrondiMs);
        }
    }

    /// <summary>
    /// Ce qu'un geste sur le temps gagne. Le tempo récompense et ne punit jamais : hors du temps, la
    /// valeur de base revient telle quelle ; un bonus négatif, qui serait un malus, est refusé.
    /// </summary>
    public static class Recompense
    {
        /// <summary>
        /// Les dégâts d'un coup : <paramref name="base"/> hors du temps, base × (1 + bonus) sur le temps.
        /// Le bonus est une part de la base (0,5 pour +50 %), fixe : le gain est plafonné par lui.
        /// </summary>
        public static double Degats(double @base, bool surLeTemps, double bonus)
        {
            if (double.IsNaN(@base) || double.IsInfinity(@base) || @base < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(@base), @base, "des dégâts sont un nombre fini, positif ou nul");
            }
            if (double.IsNaN(bonus) || double.IsInfinity(bonus) || bonus < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(bonus), bonus, "un bonus est fini et jamais négatif : le hors-temps n'est pas puni");
            }
            return surLeTemps ? @base * (1.0 + bonus) : @base;
        }
    }
}
