using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Larsen.Coeur
{
    /// <summary>
    /// Les pistes d'un morceau en couches : quatre pistes mono de même longueur et de même fréquence, et la
    /// carte des temps qu'elles partagent. Les synthétiseurs de <see cref="CouchesDeSynthese"/> et un futur
    /// chargeur de dossier de morceau produisent ce même format.
    /// </summary>
    public sealed class PistesDuMorceau
    {
        /// <summary>
        /// Les noms de fichier des pistes, dans l'ordre des couches : la première couche est celle des tambours
        /// et des chants, la deuxième la basse, la troisième les guitares, la quatrième les chœurs.
        /// </summary>
        public static readonly IReadOnlyList<string> Noms = new[] { "percussions", "basse", "reste", "voix" };

        public CarteDesTemps Carte { get; }

        public int Frequence { get; }

        /// <summary>Les pistes, dans l'ordre de <see cref="Noms"/>.</summary>
        public IReadOnlyList<float[]> Couches { get; }

        /// <summary>Le nombre d'échantillons de chaque piste.</summary>
        public long Longueur { get; }

        public PistesDuMorceau(CarteDesTemps carte, int frequence, IReadOnlyList<float[]> couches)
        {
            if (carte == null)
            {
                throw new ArgumentNullException(nameof(carte));
            }
            if (frequence <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frequence), frequence, "une fréquence d'échantillonnage est positive");
            }
            if (couches == null)
            {
                throw new ArgumentNullException(nameof(couches));
            }
            if (couches.Count != Noms.Count)
            {
                throw new ArgumentException($"un morceau a {Noms.Count} pistes ({string.Join(", ", Noms)}) : {couches.Count} données", nameof(couches));
            }
            long longueur = -1;
            for (int c = 0; c < couches.Count; c++)
            {
                float[] piste = couches[c];
                if (piste == null || piste.Length == 0)
                {
                    throw new ArgumentException($"la piste {Noms[c]} est absente ou vide", nameof(couches));
                }
                if (longueur >= 0 && piste.Length != longueur)
                {
                    throw new ArgumentException($"la piste {Noms[c]} fait {piste.Length} échantillons, les précédentes {longueur} : les pistes ont toutes la même longueur", nameof(couches));
                }
                longueur = piste.Length;
            }
            Carte = carte;
            Frequence = frequence;
            Couches = Array.AsReadOnly(couches.ToArray());
            Longueur = longueur;
        }
    }

    /// <summary>
    /// La recette des quatre couches de synthèse : celle des tambours, et le son de chaque couche qui
    /// s'ajoute. Aucun chiffre n'a de valeur ici : ils viennent des réglages du jeu. Les durées sont en
    /// secondes, les fréquences en hertz, les volumes en part de la pleine échelle. Une fréquence jouée est
    /// la fondamentale de la mesure multipliée par un rapport.
    /// </summary>
    public sealed class RecetteDesCouches
    {
        /// <summary>Les tambours : le tempo, la longueur de la boucle en temps, et le son de chaque tambour.</summary>
        public RecetteDuMorceau? Tambours { get; set; }

        /// <summary>Le nombre de temps d'une mesure ; la boucle en compte un nombre entier de mesures.</summary>
        public int TempsParMesure { get; set; }

        /// <summary>Une fondamentale par mesure, reprises en boucle : la mesure m joue sur Fondamentales[m % Count]. Leur nombre divise celui des mesures de la boucle.</summary>
        public IReadOnlyList<double>? Fondamentales { get; set; }

        /// <summary>Le chant, sur le premier temps de chaque mesure, sonne à la fondamentale multipliée par ce rapport.</summary>
        public double RapportDuChant { get; set; }

        public double DureeDuChant { get; set; }

        public double VolumeDuChant { get; set; }

        /// <summary>La basse, sur chaque croche, sonne à la fondamentale multipliée par ce rapport.</summary>
        public double RapportDeLaBasse { get; set; }

        public double DureeDeLaBasse { get; set; }

        public double VolumeDeLaBasse { get; set; }

        /// <summary>Les guitares jouent un accord sur chaque temps : la fondamentale multipliée par ce rapport, puis par chacun des rapports de l'accord.</summary>
        public double RapportDesGuitares { get; set; }

        public IReadOnlyList<double>? RapportsDeLAccord { get; set; }

        public double DureeDesGuitares { get; set; }

        /// <summary>Le gain de l'accord avant l'écrêtage à la pleine échelle, au moins 1.</summary>
        public double SaturationDesGuitares { get; set; }

        public double VolumeDesGuitares { get; set; }

        /// <summary>Les chœurs tiennent une nappe par mesure : la fondamentale multipliée par chacun de ces rapports.</summary>
        public IReadOnlyList<double>? RapportsDesChoeurs { get; set; }

        public double DureeDesChoeurs { get; set; }

        public double VolumeDesChoeurs { get; set; }
    }

    /// <summary>
    /// Les quatre couches du morceau de synthèse, sur la grille des tambours.
    ///   - Percussions : les tambours de <see cref="MorceauDeSynthese"/>, inchangés, et un chant grave
    ///     (onde triangle) sur le premier temps de chaque mesure.
    ///   - Basse : une dent de scie sur chaque croche.
    ///   - Reste : un accord de dents de scie sur chaque temps, saturé puis écrêté.
    ///   - Voix : une nappe de sinusoïdes par mesure, dont l'enveloppe en arche s'éteint avant la fin.
    /// Chaque note commence sur un échantillon entier et tient dans sa place, la boucle des tambours, sa mesure,
    /// son temps ou sa croche : rien ne déborde sur la note suivante, et la boucle tourne sans couture. La somme
    /// des volumes, au plus 1, borne la crête du mélange des quatre couches.
    /// </summary>
    public static class CouchesDeSynthese
    {
        /// <summary>
        /// Fabrique les quatre pistes à <paramref name="frequence"/> échantillons par seconde. Une recette dont
        /// la grille ne tombe pas sur des échantillons entiers, ou dont une note ne tient pas dans sa place, ou
        /// dont le mélange saturerait, est refusée avec sa raison.
        /// </summary>
        public static PistesDuMorceau Fabriquer(RecetteDesCouches recette, int frequence)
        {
            if (recette == null)
            {
                throw new ArgumentNullException(nameof(recette));
            }
            RecetteDuMorceau? tambours = recette.Tambours;
            if (tambours == null)
            {
                throw new ArgumentException("la recette n'a pas de tambours", nameof(recette));
            }
            if (frequence <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frequence), frequence, "une fréquence d'échantillonnage est positive");
            }
            int tempsParMesure = recette.TempsParMesure;
            if (tempsParMesure <= 0)
            {
                throw new ArgumentException($"une mesure compte au moins un temps : {tempsParMesure} demandés", nameof(recette));
            }
            if (tambours.NombreDeTemps % tempsParMesure != 0)
            {
                throw new ArgumentException($"la boucle fait {tambours.NombreDeTemps} temps, ce n'est pas un nombre entier de mesures de {tempsParMesure} temps", nameof(recette));
            }

            MorceauDeSynthese morceau = MorceauDeSynthese.Fabriquer(tambours, frequence);
            long parTemps = morceau.EchantillonsParTemps;
            if (parTemps % 2 != 0)
            {
                throw new ArgumentException($"un temps fait {parTemps} échantillons, un nombre impair : la croche ne tomberait pas sur un échantillon entier", nameof(recette));
            }
            long mesure = parTemps * tempsParMesure;
            int mesures = tambours.NombreDeTemps / tempsParMesure;

            IReadOnlyList<double> fondamentales = VerifierListe(recette.Fondamentales, "les fondamentales");
            if (mesures % fondamentales.Count != 0)
            {
                throw new ArgumentException($"les {fondamentales.Count} fondamentales ne divisent pas les {mesures} mesures de la boucle : la boucle couperait la grille", nameof(recette));
            }
            VerifierLesInstruments(recette, fondamentales, parTemps, tempsParMesure, frequence);
            double volumes = tambours.VolumeDeLaGrosseCaisse + tambours.VolumeDeLaCaisseClaire + tambours.VolumeDuCharleston
                + recette.VolumeDuChant + recette.VolumeDeLaBasse + recette.VolumeDesGuitares + recette.VolumeDesChoeurs;
            if (volumes > 1.0)
            {
                throw new ArgumentException($"les volumes des quatre couches font {volumes.ToString(CultureInfo.InvariantCulture)} ensemble : au-delà de 1, le son sature", nameof(recette));
            }

            long longueur = morceau.Echantillons.LongLength;
            var percussions = new double[longueur];
            for (long i = 0; i < longueur; i++)
            {
                percussions[i] = morceau.Echantillons[i];
            }
            var basse = new double[longueur];
            var guitares = new double[longueur];
            var voix = new double[longueur];
            for (int m = 0; m < mesures; m++)
            {
                Habiller(percussions, basse, guitares, voix, m * mesure, parTemps, tempsParMesure, fondamentales[m % fondamentales.Count], recette, frequence);
            }

            return new PistesDuMorceau(morceau.Carte, frequence, new[]
            {
                EnFlottants(percussions), EnFlottants(basse), EnFlottants(guitares), EnFlottants(voix),
            });
        }

        /// <summary>
        /// Vérifie le son des quatre instruments de <paramref name="recette"/> (le chant, la basse, les guitares, les
        /// chœurs) sur ces fondamentales et cette grille : des rapports finis et positifs, des fréquences jouées sous la
        /// moitié de celle de la sortie, des notes qui tiennent dans leur place, des volumes positifs ou nuls, une
        /// saturation d'au moins 1. Ni les tambours ni la somme des volumes ne sont regardés ici.
        /// </summary>
        internal static void VerifierLesInstruments(RecetteDesCouches recette, IReadOnlyList<double> fondamentales, long parTemps, int tempsParMesure, int frequence)
        {
            long croche = parTemps / 2;
            long mesure = parTemps * tempsParMesure;
            VerifierRapport(recette.RapportDuChant, "le rapport du chant");
            VerifierRapport(recette.RapportDeLaBasse, "le rapport de la basse");
            VerifierRapport(recette.RapportDesGuitares, "le rapport des guitares");
            IReadOnlyList<double> accord = VerifierListe(recette.RapportsDeLAccord, "les rapports de l'accord");
            IReadOnlyList<double> choeurs = VerifierListe(recette.RapportsDesChoeurs, "les rapports des chœurs");

            double nyquist = frequence / 2.0;
            foreach (double fondamentale in fondamentales)
            {
                VerifierFrequence(fondamentale, new[] { recette.RapportDuChant }, nyquist, "le chant");
                VerifierFrequence(fondamentale, new[] { recette.RapportDeLaBasse }, nyquist, "la basse");
                VerifierFrequence(fondamentale, accord.Select(r => r * recette.RapportDesGuitares), nyquist, "les guitares");
                VerifierFrequence(fondamentale, choeurs, nyquist, "les chœurs");
            }

            VerifierDuree(recette.DureeDuChant, mesure, "le chant", "une mesure", frequence);
            VerifierDuree(recette.DureeDeLaBasse, croche, "la basse", "une croche", frequence);
            VerifierDuree(recette.DureeDesGuitares, parTemps, "les guitares", "un temps", frequence);
            VerifierDuree(recette.DureeDesChoeurs, mesure, "les chœurs", "une mesure", frequence);

            VerifierVolume(recette.VolumeDuChant, "le chant");
            VerifierVolume(recette.VolumeDeLaBasse, "la basse");
            VerifierVolume(recette.VolumeDesGuitares, "les guitares");
            VerifierVolume(recette.VolumeDesChoeurs, "les chœurs");
            double saturation = recette.SaturationDesGuitares;
            if (double.IsNaN(saturation) || double.IsInfinity(saturation) || saturation < 1.0)
            {
                throw new ArgumentException($"la saturation des guitares est un gain fini d'au moins 1 : {saturation.ToString(CultureInfo.InvariantCulture)} demandé", nameof(recette));
            }
        }

        /// <summary>
        /// Habille une mesure qui commence à l'échantillon <paramref name="debut"/>, sur la fondamentale
        /// <paramref name="fondamentale"/> : le chant sur son premier temps (ajouté aux percussions), la nappe des
        /// chœurs, un accord des guitares sur chaque temps, la basse sur chaque croche. Chaque note tient dans sa place :
        /// rien ne déborde sur la mesure suivante. La recette a passé <see cref="VerifierLesInstruments"/>.
        /// </summary>
        internal static void Habiller(double[] percussions, double[] basse, double[] guitares, double[] voix, long debut, long parTemps,
            int tempsParMesure, double fondamentale, RecetteDesCouches recette, int frequence)
        {
            long croche = parTemps / 2;
            Chante(percussions, debut, MorceauDeSynthese.Longueur(recette.DureeDuChant, frequence), fondamentale * recette.RapportDuChant,
                recette.VolumeDuChant, frequence);
            Nappe(voix, debut, MorceauDeSynthese.Longueur(recette.DureeDesChoeurs, frequence), recette.RapportsDesChoeurs!.Select(r => fondamentale * r).ToArray(),
                recette.VolumeDesChoeurs, frequence);
            long dureeDesGuitares = MorceauDeSynthese.Longueur(recette.DureeDesGuitares, frequence);
            double[] accord = recette.RapportsDeLAccord!.Select(r => fondamentale * recette.RapportDesGuitares * r).ToArray();
            for (long k = 0; k < tempsParMesure; k++)
            {
                Accorde(guitares, debut + k * parTemps, dureeDesGuitares, accord, recette.SaturationDesGuitares, recette.VolumeDesGuitares, frequence);
            }
            long dureeDeLaBasse = MorceauDeSynthese.Longueur(recette.DureeDeLaBasse, frequence);
            for (long c = 0; c < 2L * tempsParMesure; c++)
            {
                Gronde(basse, debut + c * croche, dureeDeLaBasse, fondamentale * recette.RapportDeLaBasse, recette.VolumeDeLaBasse, frequence);
            }
        }

        internal static float[] EnFlottants(double[] son)
        {
            var echantillons = new float[son.Length];
            for (int i = 0; i < son.Length; i++)
            {
                echantillons[i] = (float)son[i];
            }
            return echantillons;
        }

        // L'enveloppe d'une note : pleine à l'attaque, nulle à la fin, en carré de ce qui reste du son.
        private static double Enveloppe(long n, long longueur)
        {
            double reste = 1.0 - (double)n / longueur;
            return reste * reste;
        }

        // Le reste d'une phase en tours, entre 0 inclus et 1 exclu.
        private static double Tour(double phase) => phase - Math.Floor(phase);

        // Une onde triangle qui part de 0, monte à 1 au quart de tour, redescend à -1 aux trois quarts.
        private static double Triangle(double phase) => 1.0 - 4.0 * Math.Abs(Tour(phase + 0.25) - 0.5);

        // Une dent de scie qui part de 0, monte à 1 au demi-tour, retombe à -1 et remonte à 0.
        private static double DentDeScie(double phase) => 2.0 * Tour(phase + 0.5) - 1.0;

        private static void Chante(double[] son, long debut, long longueur, double f, double volume, int frequence)
        {
            for (long n = 0; n < longueur; n++)
            {
                son[debut + n] += volume * Enveloppe(n, longueur) * Triangle(f * n / frequence);
            }
        }

        private static void Gronde(double[] son, long debut, long longueur, double f, double volume, int frequence)
        {
            for (long n = 0; n < longueur; n++)
            {
                son[debut + n] += volume * Enveloppe(n, longueur) * DentDeScie(f * n / frequence);
            }
        }

        private static void Accorde(double[] son, long debut, long longueur, double[] notes, double saturation, double volume, int frequence)
        {
            for (long n = 0; n < longueur; n++)
            {
                double somme = 0;
                foreach (double f in notes)
                {
                    somme += DentDeScie(f * n / frequence);
                }
                double sature = Math.Max(-1.0, Math.Min(1.0, somme / notes.Length * saturation));
                son[debut + n] += volume * Enveloppe(n, longueur) * sature;
            }
        }

        // Une somme de sinusoïdes sous une arche : nulle au premier échantillon et à la fin de la note.
        private static void Nappe(double[] son, long debut, long longueur, double[] notes, double volume, int frequence)
        {
            for (long n = 0; n < longueur; n++)
            {
                double somme = 0;
                foreach (double f in notes)
                {
                    somme += Math.Sin(2.0 * Math.PI * f * n / frequence);
                }
                son[debut + n] += volume * Math.Sin(Math.PI * n / longueur) * somme / notes.Length;
            }
        }

        // Une liste présente et non vide, dont chaque valeur est finie et positive.
        internal static IReadOnlyList<double> VerifierListe(IReadOnlyList<double>? valeurs, string quoi)
        {
            if (valeurs == null || valeurs.Count == 0)
            {
                throw new ArgumentException($"il n'y a aucune valeur pour {quoi} : il en faut au moins une", "recette");
            }
            foreach (double v in valeurs)
            {
                VerifierRapport(v, quoi);
            }
            return valeurs;
        }

        private static void VerifierRapport(double valeur, string quoi)
        {
            if (double.IsNaN(valeur) || double.IsInfinity(valeur) || valeur <= 0)
            {
                throw new ArgumentException($"{quoi} : {valeur.ToString(CultureInfo.InvariantCulture)} n'est pas un nombre fini et positif", "recette");
            }
        }

        private static void VerifierFrequence(double fondamentale, IEnumerable<double> rapports, double nyquist, string quoi)
        {
            foreach (double rapport in rapports)
            {
                MorceauDeSynthese.VerifierFrequence(fondamentale * rapport, nyquist, quoi);
            }
        }

        private static void VerifierDuree(double duree, long place, string quoi, string dansQuoi, int frequence)
        {
            if (double.IsNaN(duree) || double.IsInfinity(duree) || duree <= 0)
            {
                throw new ArgumentException($"la durée de {quoi} doit être finie et positive", "recette");
            }
            if (MorceauDeSynthese.Longueur(duree, frequence) > place)
            {
                throw new ArgumentException($"{quoi} dure plus que {dansQuoi} : sa note déborderait sur la suivante", "recette");
            }
        }

        private static void VerifierVolume(double volume, string quoi)
        {
            if (double.IsNaN(volume) || double.IsInfinity(volume) || volume < 0)
            {
                throw new ArgumentException($"le volume de {quoi} est un nombre fini, positif ou nul", "recette");
            }
        }
    }
}
