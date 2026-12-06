using System;
using System.Collections.Generic;
using System.Globalization;

namespace Larsen.Coeur
{
    /// <summary>Deux genres dont le coup entier tient le même nombre de croches à un tempo.</summary>
    public sealed class MemeRythme
    {
        public GenreDArme Premier { get; }

        public GenreDArme Second { get; }

        /// <summary>Le tempo, en battements par minute, où ils se confondent.</summary>
        public decimal Tempo { get; }

        /// <summary>Les croches que tient leur coup entier à ce tempo.</summary>
        public int Croches { get; }

        internal MemeRythme(GenreDArme premier, GenreDArme second, decimal tempo, int croches)
        {
            Premier = premier;
            Second = second;
            Tempo = tempo;
            Croches = croches;
        }
    }

    /// <summary>Un genre au moins aussi bon qu'un autre sur les quatre critères, et meilleur sur l'un.</summary>
    public sealed class Domination
    {
        public GenreDArme Dominant { get; }

        public GenreDArme Domine { get; }

        internal Domination(GenreDArme dominant, GenreDArme domine)
        {
            Dominant = dominant;
            Domine = domine;
        }
    }

    /// <summary>
    /// La mesure des armes : le rythme de chaque genre à chaque tempo donné, et ce qui ferait de deux armes une seule.
    /// Le rythme d'un genre à un tempo est le nombre de croches que tient son coup entier : le plus petit n tel que la
    /// durée ne dépasse pas n demi-temps, borne comprise, calculé en décimal exact. La mesure échoue si la liste de
    /// genres est vide, si deux genres ont le même rythme à un tempo, si le rythme d'un genre change d'un tempo à
    /// l'autre, ou si un genre en domine un autre. Les genres et les tempos viennent des données, jamais du code.
    /// </summary>
    public sealed class MesureDesArmes
    {
        /// <summary>Les secondes d'une minute : un demi-temps dure 30 / tempo secondes.</summary>
        private const decimal DemiMinute = 30m;

        private readonly GenreDArme[] _genres;
        private readonly decimal[] _tempos;
        private readonly int[,] _rythmes;

        public IReadOnlyList<GenreDArme> Genres => _genres;

        /// <summary>Les tempos mesurés, en battements par minute, dans l'ordre donné.</summary>
        public IReadOnlyList<decimal> Tempos => _tempos;

        /// <summary>Les paires de genres au même rythme, tempo par tempo.</summary>
        public IReadOnlyList<MemeRythme> MemesRythmes { get; }

        /// <summary>Les genres dont le rythme n'est pas le même à tous les tempos.</summary>
        public IReadOnlyList<GenreDArme> RythmesChangeants { get; }

        /// <summary>Les genres qui en dominent un autre, avec celui qu'ils dominent.</summary>
        public IReadOnlyList<Domination> Dominations { get; }

        private MesureDesArmes(GenreDArme[] genres, decimal[] tempos, int[,] rythmes, MemeRythme[] memes, GenreDArme[] changeants, Domination[] dominations)
        {
            _genres = genres;
            _tempos = tempos;
            _rythmes = rythmes;
            MemesRythmes = memes;
            RythmesChangeants = changeants;
            Dominations = dominations;
        }

        /// <summary>Vrai si la mesure n'a reçu aucun genre : elle ne prouve rien.</summary>
        public bool Vide => _genres.Length == 0;

        /// <summary>Vrai si la mesure a des genres, et qu'aucun ne partage un rythme, n'en change ni n'en domine un autre.</summary>
        public bool Accepte => !Vide && MemesRythmes.Count == 0 && RythmesChangeants.Count == 0 && Dominations.Count == 0;

        /// <summary>
        /// Mesure <paramref name="genres"/> aux <paramref name="tempos"/>, en battements par minute. Une liste de tempos
        /// vide, un tempo nul ou négatif, ou donné deux fois, est refusé.
        /// </summary>
        public static MesureDesArmes Mesurer(IReadOnlyList<GenreDArme> genres, IReadOnlyList<decimal> tempos)
        {
            if (genres == null)
            {
                throw new ArgumentNullException(nameof(genres));
            }
            if (tempos == null)
            {
                throw new ArgumentNullException(nameof(tempos));
            }
            if (tempos.Count == 0)
            {
                throw new ArgumentException("aucun tempo : le rythme d'un genre se mesure à un tempo au moins", nameof(tempos));
            }
            var lesTempos = new decimal[tempos.Count];
            for (int t = 0; t < tempos.Count; t++)
            {
                VerifierLeTempo(tempos[t]);
                if (Array.IndexOf(lesTempos, tempos[t], 0, t) >= 0)
                {
                    throw new ArgumentException($"le tempo {Ecrit(tempos[t])} est donné deux fois", nameof(tempos));
                }
                lesTempos[t] = tempos[t];
            }
            var lesGenres = new GenreDArme[genres.Count];
            for (int g = 0; g < genres.Count; g++)
            {
                lesGenres[g] = genres[g] ?? throw new ArgumentException("un genre de la liste est nul", nameof(genres));
            }

            var rythmes = new int[lesGenres.Length, lesTempos.Length];
            for (int g = 0; g < lesGenres.Length; g++)
            {
                for (int t = 0; t < lesTempos.Length; t++)
                {
                    rythmes[g, t] = Croches(lesGenres[g].Duree, lesTempos[t]);
                }
            }

            var memes = new List<MemeRythme>();
            for (int t = 0; t < lesTempos.Length; t++)
            {
                for (int a = 0; a < lesGenres.Length; a++)
                {
                    for (int b = a + 1; b < lesGenres.Length; b++)
                    {
                        if (rythmes[a, t] == rythmes[b, t])
                        {
                            memes.Add(new MemeRythme(lesGenres[a], lesGenres[b], lesTempos[t], rythmes[a, t]));
                        }
                    }
                }
            }

            var changeants = new List<GenreDArme>();
            for (int g = 0; g < lesGenres.Length; g++)
            {
                for (int t = 1; t < lesTempos.Length; t++)
                {
                    if (rythmes[g, t] != rythmes[g, 0])
                    {
                        changeants.Add(lesGenres[g]);
                        break;
                    }
                }
            }

            var dominations = new List<Domination>();
            foreach (GenreDArme a in lesGenres)
            {
                foreach (GenreDArme b in lesGenres)
                {
                    if (!ReferenceEquals(a, b) && Domine(a, b))
                    {
                        dominations.Add(new Domination(a, b));
                    }
                }
            }
            return new MesureDesArmes(lesGenres, lesTempos, rythmes, memes.ToArray(), changeants.ToArray(), dominations.ToArray());
        }

        /// <summary>Le rythme du genre <paramref name="genre"/> au tempo <paramref name="tempo"/>, tous deux mesurés.</summary>
        public int Rythme(GenreDArme genre, decimal tempo)
        {
            int g = Array.IndexOf(_genres, genre);
            if (g < 0)
            {
                throw new ArgumentException($"le genre {genre?.Nom} n'est pas mesuré", nameof(genre));
            }
            int t = Array.IndexOf(_tempos, tempo);
            if (t < 0)
            {
                throw new ArgumentException($"le tempo {Ecrit(tempo)} n'est pas mesuré", nameof(tempo));
            }
            return _rythmes[g, t];
        }

        /// <summary>
        /// Les croches que tient une durée de <paramref name="duree"/> secondes à <paramref name="tempo"/> battements par
        /// minute : le plus petit n, au moins 1, tel que 30 · n ≥ durée × tempo.
        /// </summary>
        public static int Croches(decimal duree, decimal tempo)
        {
            if (duree <= 0)
            {
                throw new ArgumentException($"la durée vaut {Ecrit(duree)} s : un coup dure plus que 0", nameof(duree));
            }
            VerifierLeTempo(tempo);
            decimal produit;
            decimal estime;
            try
            {
                // Le produit est exact ; la division par 30 peut s'arrondir au dernier chiffre : le plafond n'est
                // qu'une estimation, que la comparaison exacte au produit corrige d'une croche s'il le faut.
                produit = duree * tempo;
                estime = Math.Ceiling(produit / DemiMinute);
            }
            catch (OverflowException)
            {
                throw new ArgumentException($"{Ecrit(duree)} s à {Ecrit(tempo)} battements par minute : le rythme dépasse ce que le calcul tient", nameof(duree));
            }
            if (estime > int.MaxValue - 1)
            {
                throw new ArgumentException($"{Ecrit(duree)} s à {Ecrit(tempo)} battements par minute : le rythme dépasse ce que le calcul tient", nameof(duree));
            }
            int n = Math.Max(1, (int)estime);
            while (n > 1 && DemiMinute * (n - 1) >= produit)
            {
                n--;
            }
            while (DemiMinute * n < produit)
            {
                n++;
            }
            return n;
        }

        // Un nombre d'un message, écrit avec un point, quelle que soit la langue de la machine.
        private static string Ecrit(decimal valeur) => valeur.ToString(CultureInfo.InvariantCulture);

        private static void VerifierLeTempo(decimal tempo)
        {
            if (tempo <= 0)
            {
                throw new ArgumentException($"le tempo vaut {Ecrit(tempo)} : il vaut plus que 0 battement par minute", nameof(tempo));
            }
        }

        /// <summary>Le temps entre deux attaques au plus vite : l'élan et le coup s'il enchaîne, le coup entier sinon.</summary>
        public static decimal Cadence(GenreDArme genre)
        {
            if (genre == null)
            {
                throw new ArgumentNullException(nameof(genre));
            }
            return genre.Enchaine ? genre.Elan + genre.Coup : genre.Duree;
        }

        /// <summary>
        /// Vrai si <paramref name="a"/> fait au moins autant de dégâts par coup, a une cadence au plus aussi longue, une
        /// portée et un demi-angle au moins aussi grands que <paramref name="b"/>, et fait mieux sur l'un.
        /// </summary>
        public static bool Domine(GenreDArme a, GenreDArme b)
        {
            if (a == null)
            {
                throw new ArgumentNullException(nameof(a));
            }
            if (b == null)
            {
                throw new ArgumentNullException(nameof(b));
            }
            // Plus de coups par seconde, c'est une cadence plus courte : la comparaison reste exacte, sans division.
            decimal cadenceA = Cadence(a);
            decimal cadenceB = Cadence(b);
            bool auMoinsAussiBon = a.Degats >= b.Degats && cadenceA <= cadenceB && a.Portee >= b.Portee && a.DemiAngle >= b.DemiAngle;
            bool meilleurSurUn = a.Degats > b.Degats || cadenceA < cadenceB || a.Portee > b.Portee || a.DemiAngle > b.DemiAngle;
            return auMoinsAussiBon && meilleurSurUn;
        }
    }
}
