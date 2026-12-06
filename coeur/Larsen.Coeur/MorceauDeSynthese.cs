using System;
using System.Collections.Generic;
using System.Globalization;

namespace Larsen.Coeur
{
    /// <summary>
    /// La recette du morceau de synthèse : son tempo, la longueur de sa boucle, et le son de chaque
    /// instrument. Aucun chiffre n'a de valeur ici : ils viennent des réglages du jeu. Les durées sont en
    /// secondes, les fréquences en hertz, les volumes en part de la pleine échelle.
    /// </summary>
    public sealed class RecetteDuMorceau
    {
        /// <summary>Le tempo, en battements par minute ; le premier temps tombe au premier échantillon.</summary>
        public double Tempo { get; set; }

        /// <summary>La longueur de la boucle, en temps : un nombre pair, la caisse claire tombant un temps sur deux.</summary>
        public int NombreDeTemps { get; set; }

        /// <summary>La graine du bruit de la caisse claire et du charleston, non nulle : le morceau est le même à chaque fabrication.</summary>
        public uint Graine { get; set; }

        public double DureeDeLaGrosseCaisse { get; set; }

        /// <summary>La grosse caisse part de cette fréquence…</summary>
        public double FrequenceDeDepartDeLaGrosseCaisse { get; set; }

        /// <summary>… et descend vers celle-ci au fil de sa durée.</summary>
        public double FrequenceDArriveeDeLaGrosseCaisse { get; set; }

        public double VolumeDeLaGrosseCaisse { get; set; }

        public double DureeDeLaCaisseClaire { get; set; }

        public double VolumeDeLaCaisseClaire { get; set; }

        public double DureeDuCharleston { get; set; }

        public double VolumeDuCharleston { get; set; }

        /// <summary>La carte des temps du morceau : son tempo, le premier temps au premier échantillon.</summary>
        public CarteDesTemps Carte() => CarteDesTemps.ATempoConstant(Tempo, 0);
    }

    /// <summary>La recette du son de réussite : un tintement, une note et un partiel qui s'éteignent ensemble.</summary>
    public sealed class RecetteDuSonDeReussite
    {
        public double Frequence { get; set; }

        /// <summary>Le partiel sonne à la fréquence multipliée par ce rapport.</summary>
        public double RapportDuPartiel { get; set; }

        public double Duree { get; set; }

        public double Volume { get; set; }
    }

    public enum Instrument { GrosseCaisse, CaisseClaire, Charleston }

    /// <summary>Le premier échantillon d'un coup d'instrument dans la boucle.</summary>
    public readonly struct Attaque
    {
        public Instrument Instrument { get; }

        public long Echantillon { get; }

        public Attaque(Instrument instrument, long echantillon)
        {
            Instrument = instrument;
            Echantillon = echantillon;
        }

        public override string ToString() => $"{Instrument} à l'échantillon {Echantillon}";
    }

    /// <summary>
    /// Le morceau de synthèse au tempo parfait : une boucle mono, à la fréquence de la sortie audio, qui
    /// fait un nombre entier de temps. La grosse caisse frappe chaque temps, la caisse claire les temps 2
    /// et 4 (un temps sur deux), le charleston chaque contretemps. Chaque coup commence sur un échantillon
    /// entier et dure au plus un temps : rien ne se chevauche, et la somme des volumes, au plus 1, borne le
    /// signal. Ce qui dépasse la fin de la boucle reprend à son début : elle tourne sans couture.
    /// </summary>
    public sealed class MorceauDeSynthese
    {
        public float[] Echantillons { get; }

        public int Frequence { get; }

        public long EchantillonsParTemps { get; }

        public IReadOnlyList<Attaque> Attaques { get; }

        public CarteDesTemps Carte { get; }

        private MorceauDeSynthese(float[] echantillons, int frequence, long parTemps, IReadOnlyList<Attaque> attaques, CarteDesTemps carte)
        {
            Echantillons = echantillons;
            Frequence = frequence;
            EchantillonsParTemps = parTemps;
            Attaques = attaques;
            Carte = carte;
        }

        /// <summary>
        /// Fabrique la boucle à <paramref name="frequence"/> échantillons par seconde. Une recette dont le
        /// temps ne fait pas un nombre entier d'échantillons à cette fréquence est refusée : la boucle ne
        /// retomberait pas juste, et les temps entendus dériveraient de ceux de l'horloge.
        /// </summary>
        public static MorceauDeSynthese Fabriquer(RecetteDuMorceau recette, int frequence)
        {
            if (recette == null)
            {
                throw new ArgumentNullException(nameof(recette));
            }
            if (frequence <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frequence), frequence, "une fréquence d'échantillonnage est positive");
            }
            CarteDesTemps carte = recette.Carte();
            decimal parTempsExact = frequence * 60m / (decimal)recette.Tempo;
            if (parTempsExact != decimal.Truncate(parTempsExact))
            {
                throw new ArgumentException(
                    $"à {recette.Tempo.ToString(CultureInfo.InvariantCulture)} battements par minute et {frequence} échantillons par seconde, " +
                    $"un temps fait {parTempsExact.ToString(CultureInfo.InvariantCulture)} échantillons : la boucle ne retomberait pas juste", nameof(recette));
            }
            long parTemps = (long)parTempsExact;
            if (recette.NombreDeTemps <= 0 || recette.NombreDeTemps % 2 != 0)
            {
                throw new ArgumentException($"la boucle fait {recette.NombreDeTemps} temps : il en faut un nombre pair, la caisse claire tombant un temps sur deux", nameof(recette));
            }
            if (recette.Graine == 0)
            {
                throw new ArgumentException("la graine du bruit est nulle : le bruit serait muet", nameof(recette));
            }
            double nyquist = frequence / 2.0;
            Verifier(recette.DureeDeLaGrosseCaisse, recette.VolumeDeLaGrosseCaisse, "la grosse caisse", parTemps, frequence);
            Verifier(recette.DureeDeLaCaisseClaire, recette.VolumeDeLaCaisseClaire, "la caisse claire", parTemps, frequence);
            Verifier(recette.DureeDuCharleston, recette.VolumeDuCharleston, "le charleston", parTemps, frequence);
            VerifierFrequence(recette.FrequenceDeDepartDeLaGrosseCaisse, nyquist, "la grosse caisse, au départ");
            VerifierFrequence(recette.FrequenceDArriveeDeLaGrosseCaisse, nyquist, "la grosse caisse, à l'arrivée");
            double volumes = recette.VolumeDeLaGrosseCaisse + recette.VolumeDeLaCaisseClaire + recette.VolumeDuCharleston;
            if (volumes > 1.0)
            {
                throw new ArgumentException($"les volumes font {volumes.ToString(CultureInfo.InvariantCulture)} ensemble : au-delà de 1, le son sature", nameof(recette));
            }

            long longueur = parTemps * recette.NombreDeTemps;
            if (longueur > int.MaxValue)
            {
                throw new ArgumentException("la boucle est trop longue pour un tableau d'échantillons", nameof(recette));
            }
            var son = new double[longueur];
            var attaques = new List<Attaque>();
            var bruit = new Bruit(recette.Graine);
            for (long k = 0; k < recette.NombreDeTemps; k++)
            {
                long temps = k * parTemps;
                attaques.Add(new Attaque(Instrument.GrosseCaisse, temps));
                GrosseCaisse(son, temps, recette.DureeDeLaGrosseCaisse, recette.FrequenceDeDepartDeLaGrosseCaisse,
                    recette.FrequenceDArriveeDeLaGrosseCaisse, recette.VolumeDeLaGrosseCaisse, frequence);
                if (k % 2 == 1)
                {
                    attaques.Add(new Attaque(Instrument.CaisseClaire, temps));
                    Bruite(son, temps, recette.DureeDeLaCaisseClaire, recette.VolumeDeLaCaisseClaire, frequence, bruit, false);
                }
                long contretemps = temps + parTemps / 2;
                attaques.Add(new Attaque(Instrument.Charleston, contretemps));
                Bruite(son, contretemps, recette.DureeDuCharleston, recette.VolumeDuCharleston, frequence, bruit, true);
            }

            var echantillons = new float[longueur];
            for (long i = 0; i < longueur; i++)
            {
                echantillons[i] = (float)son[i];
            }
            return new MorceauDeSynthese(echantillons, frequence, parTemps, attaques, carte);
        }

        // Le nombre d'échantillons d'un son de cette durée, au moins un.
        internal static long Longueur(double duree, int frequence) => Math.Max(1, (long)Math.Round(duree * frequence));

        // L'enveloppe d'un coup : pleine à l'attaque, nulle à la fin, en carré de ce qui reste du son.
        private static double Enveloppe(long n, long longueur)
        {
            double reste = 1.0 - (double)n / longueur;
            return reste * reste;
        }

        // Une sinusoïde dont la fréquence glisse du départ vers l'arrivée, à l'allure de l'enveloppe. Ce qui dépasse la
        // fin du son reprend à son début.
        internal static void GrosseCaisse(double[] son, long debut, double duree, double depart, double arrivee, double volume, int frequence)
        {
            long longueur = Longueur(duree, frequence);
            double phase = 0;
            for (long n = 0; n < longueur; n++)
            {
                double enveloppe = Enveloppe(n, longueur);
                son[(debut + n) % son.Length] += volume * enveloppe * Math.Sin(phase);
                double f = arrivee + (depart - arrivee) * enveloppe;
                phase += 2.0 * Math.PI * f / frequence;
            }
        }

        // Un coup de bruit. Le charleston en garde l'aigu : la demi-différence de deux tirages successifs,
        // qui reste entre -1 et 1. Ce qui dépasse la fin du son reprend à son début.
        internal static void Bruite(double[] son, long debut, double duree, double volume, int frequence, Bruit bruit, bool aigu)
        {
            long longueur = Longueur(duree, frequence);
            double avant = bruit.Tirer();
            for (long n = 0; n < longueur; n++)
            {
                double tirage = bruit.Tirer();
                double valeur = aigu ? (tirage - avant) / 2.0 : tirage;
                avant = tirage;
                son[(debut + n) % son.Length] += volume * Enveloppe(n, longueur) * valeur;
            }
        }

        private static void Verifier(double duree, double volume, string quoi, long parTemps, int frequence)
        {
            if (double.IsNaN(duree) || double.IsInfinity(duree) || duree <= 0)
            {
                throw new ArgumentException($"la durée de {quoi} doit être positive", "recette");
            }
            if (Longueur(duree, frequence) > parTemps)
            {
                throw new ArgumentException($"{quoi} dure plus d'un temps : deux de ses coups se chevaucheraient", "recette");
            }
            if (double.IsNaN(volume) || double.IsInfinity(volume) || volume < 0)
            {
                throw new ArgumentException($"le volume de {quoi} est un nombre fini, positif ou nul", "recette");
            }
        }

        internal static void VerifierFrequence(double f, double nyquist, string quoi)
        {
            if (double.IsNaN(f) || f <= 0 || f >= nyquist)
            {
                throw new ArgumentException($"la fréquence de {quoi} doit être positive et sous la moitié de la fréquence de sortie", "recette");
            }
        }

        // Un bruit blanc déterministe (xorshift sur 32 bits), entre -1 et 1.
        internal sealed class Bruit
        {
            private uint _etat;

            public Bruit(uint graine)
            {
                _etat = graine;
            }

            public double Tirer()
            {
                _etat ^= _etat << 13;
                _etat ^= _etat >> 17;
                _etat ^= _etat << 5;
                return _etat / (double)uint.MaxValue * 2.0 - 1.0;
            }
        }
    }

    /// <summary>
    /// Le son de réussite d'un geste sur le temps : une note et son partiel, mêlés à parts égales, qui
    /// s'éteignent ensemble sur la durée de la recette.
    /// </summary>
    public static class SonDeReussite
    {
        public static float[] Fabriquer(RecetteDuSonDeReussite recette, int frequence)
        {
            if (recette == null)
            {
                throw new ArgumentNullException(nameof(recette));
            }
            if (frequence <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frequence), frequence, "une fréquence d'échantillonnage est positive");
            }
            if (double.IsNaN(recette.Duree) || double.IsInfinity(recette.Duree) || recette.Duree <= 0)
            {
                throw new ArgumentException("la durée du son de réussite doit être positive", nameof(recette));
            }
            if (double.IsNaN(recette.Volume) || recette.Volume <= 0 || recette.Volume > 1.0)
            {
                throw new ArgumentException("le volume du son de réussite est entre 0 et 1", nameof(recette));
            }
            if (double.IsNaN(recette.RapportDuPartiel) || recette.RapportDuPartiel <= 0)
            {
                throw new ArgumentException("le rapport du partiel doit être positif", nameof(recette));
            }
            double nyquist = frequence / 2.0;
            MorceauDeSynthese.VerifierFrequence(recette.Frequence, nyquist, "la note de réussite");
            MorceauDeSynthese.VerifierFrequence(recette.Frequence * recette.RapportDuPartiel, nyquist, "son partiel");

            long longueur = MorceauDeSynthese.Longueur(recette.Duree, frequence);
            var son = new float[longueur];
            for (long n = 0; n < longueur; n++)
            {
                double t = (double)n / frequence;
                double reste = 1.0 - (double)n / longueur;
                double note = Math.Sin(2.0 * Math.PI * recette.Frequence * t);
                double partiel = Math.Sin(2.0 * Math.PI * recette.Frequence * recette.RapportDuPartiel * t);
                son[n] = (float)(recette.Volume * reste * reste * (note + partiel) / 2.0);
            }
            return son;
        }
    }
}
