using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>La mesure la plus forte d'un morceau : son rang depuis la première mesure de la carte, et sa valeur efficace.</summary>
    public readonly struct MesureLaPlusForte
    {
        public int Indice { get; }
        public double Efficace { get; }

        public MesureLaPlusForte(int indice, double efficace)
        {
            Indice = indice;
            Efficace = efficace;
        }
    }

    /// <summary>
    /// Les niveaux du mixage, calculés sur des échantillons en part de la pleine échelle, entrelacés canal par canal.
    /// Le niveau d'un son est la valeur efficace de ses premières secondes ; la crête d'un morceau, celle de la somme de
    /// ses pistes ; sa mesure la plus forte se coupe aux débuts de mesure de sa carte des temps ; la marge d'un coup sur
    /// la musique est l'écart de leurs niveaux en décibels, chacun porté par son gain. Un son vide ou muet est à -inf dB ;
    /// une crête ou une mesure sans échantillon est refusée : un échantillon vide ne passe jamais pour une mesure.
    /// </summary>
    public static class NiveauxDuSon
    {
        /// <summary>Les décibels d'un rapport d'amplitudes de dix.</summary>
        public const double DecibelsParDecade = 20;

        private const double Base = 10;

        /// <summary>
        /// La valeur efficace des <paramref name="duree"/> premières secondes d'un son de <paramref name="canaux"/> canaux
        /// entrelacés à <paramref name="frequence"/> trames par seconde : la racine de la moyenne des carrés de tous ses
        /// échantillons, tous canaux confondus. Un son plus court se mesure entier ; un son vide vaut 0.
        /// </summary>
        public static double Efficace(float[] echantillons, int canaux, int frequence, double duree)
        {
            if (echantillons == null) throw new ArgumentNullException(nameof(echantillons));
            VerifierLeFormat(echantillons, canaux, frequence);
            if (!(duree > 0) || double.IsInfinity(duree)) throw new ArgumentOutOfRangeException(nameof(duree), duree, "une durée de mesure est positive et finie");
            long trames = Math.Min(echantillons.Length / canaux, (long)Math.Round(duree * frequence));
            return Efficace(echantillons, 0, trames * canaux);
        }

        /// <summary>
        /// La crête de la somme des pistes, multipliée par <paramref name="gain"/> : la plus grande valeur absolue que
        /// prend leur mélange. Les pistes ont la même longueur ; aucune piste, ou des pistes vides, sont refusées.
        /// </summary>
        public static double Crete(IReadOnlyList<float[]> pistes, double gain)
        {
            VerifierLeGain(gain, nameof(gain));
            var somme = Somme(pistes);
            double crete = 0;
            foreach (float e in somme) crete = Math.Max(crete, Math.Abs((double)e));
            return crete * gain;
        }

        /// <summary>
        /// La mesure dont la somme des pistes a la plus grande valeur efficace. La mesure m va du temps
        /// m × <paramref name="tempsParMesure"/> de la carte au premier temps de la mesure suivante ; sa première trame est
        /// la première dont l'instant atteint son premier temps, comme l'horloge le compte. Ce qui joue avant le premier
        /// temps ne compte pas, ni une mesure que la fin des pistes ou de la carte coupe. Un morceau sans mesure entière, ou
        /// muet, est refusé : il donnerait une marge infinie à tout coup.
        /// </summary>
        public static MesureLaPlusForte LaMesureLaPlusForte(IReadOnlyList<float[]> pistes, int canaux, int frequence, CarteDesTemps carte, int tempsParMesure)
        {
            if (carte == null) throw new ArgumentNullException(nameof(carte));
            if (tempsParMesure <= 0) throw new ArgumentOutOfRangeException(nameof(tempsParMesure), tempsParMesure, "une mesure a au moins un temps");
            var somme = Somme(pistes);
            VerifierLeFormat(somme, canaux, frequence);
            var horloge = new Horloge(carte, frequence);
            long trames = somme.Length / canaux;

            int meilleure = -1;
            double plusForte = 0;
            for (int m = 0; ; m++)
            {
                long premierTemps = (long)m * tempsParMesure;
                long tempsSuivant = premierTemps + tempsParMesure;
                if (carte.NombreDeTemps >= 0 && tempsSuivant >= carte.NombreDeTemps) break;
                long debut = PremiereTrame(horloge, premierTemps);
                long fin = PremiereTrame(horloge, tempsSuivant);
                if (fin > trames) break;
                double efficace = Efficace(somme, debut * canaux, fin * canaux);
                if (meilleure < 0 || efficace > plusForte)
                {
                    meilleure = m;
                    plusForte = efficace;
                }
            }
            if (meilleure < 0) throw new ArgumentException("le morceau ne tient aucune mesure entière de " + tempsParMesure + " temps", nameof(pistes));
            if (!(plusForte > 0)) throw new ArgumentException("le morceau est muet sur toutes ses mesures", nameof(pistes));
            return new MesureLaPlusForte(meilleure, plusForte);
        }

        /// <summary>Le niveau en décibels d'une amplitude relative à la pleine échelle ; -inf pour 0.</summary>
        public static double Decibels(double amplitude) => DecibelsParDecade * Math.Log10(amplitude);

        /// <summary>Le rapport d'amplitudes que font <paramref name="decibels"/> décibels.</summary>
        public static double Rapport(double decibels) => Math.Pow(Base, decibels / DecibelsParDecade);

        /// <summary>
        /// La marge d'un coup sur la musique, en décibels : le niveau du coup porté par son gain (le volume de sa ligne fois
        /// le niveau de sa famille), moins celui de la musique porté par le sien. Un coup muet n'a aucune marge (-inf) ; une
        /// musique muette est refusée, comme un gain négatif.
        /// </summary>
        public static double Marge(double efficaceDuCoup, double gainDuCoup, double efficaceDeLaMusique, double gainDeLaMusique)
        {
            VerifierLeGain(efficaceDuCoup, nameof(efficaceDuCoup));
            VerifierLeGain(gainDuCoup, nameof(gainDuCoup));
            if (!(efficaceDeLaMusique > 0) || double.IsInfinity(efficaceDeLaMusique))
                throw new ArgumentOutOfRangeException(nameof(efficaceDeLaMusique), efficaceDeLaMusique, "la musique mesurée n'est pas muette");
            if (!(gainDeLaMusique > 0) || double.IsInfinity(gainDeLaMusique))
                throw new ArgumentOutOfRangeException(nameof(gainDeLaMusique), gainDeLaMusique, "le niveau de la musique est positif");
            return Decibels(efficaceDuCoup * gainDuCoup) - Decibels(efficaceDeLaMusique * gainDeLaMusique);
        }

        // La valeur efficace des échantillons de `debut` (compris) à `fin` (exclu) ; 0 sans échantillon.
        private static double Efficace(float[] echantillons, long debut, long fin)
        {
            if (fin <= debut) return 0;
            double carres = 0;
            for (long i = debut; i < fin; i++)
            {
                double e = echantillons[i];
                carres += e * e;
            }
            return Math.Sqrt(carres / (fin - debut));
        }

        // La première trame dont l'instant atteint le temps `indice` de la carte de l'horloge.
        private static long PremiereTrame(Horloge horloge, long indice)
        {
            double instant = horloge.Carte.InstantDuTemps(indice);
            long trame = Math.Max(0, (long)Math.Ceiling(instant * horloge.Frequence));
            while (trame > 0 && horloge.Instant(trame - 1) >= instant) trame--;
            while (horloge.Instant(trame) < instant) trame++;
            return trame;
        }

        // La somme échantillon par échantillon des pistes, toutes de même longueur et non vides.
        private static float[] Somme(IReadOnlyList<float[]> pistes)
        {
            if (pistes == null) throw new ArgumentNullException(nameof(pistes));
            if (pistes.Count == 0) throw new ArgumentException("aucune piste à mesurer", nameof(pistes));
            int longueur = pistes[0]?.Length ?? 0;
            if (longueur == 0) throw new ArgumentException("une piste vide ne se mesure pas", nameof(pistes));
            var somme = new float[longueur];
            foreach (var piste in pistes)
            {
                if (piste == null || piste.Length != longueur)
                    throw new ArgumentException("les pistes n'ont pas toutes " + longueur + " échantillons", nameof(pistes));
                for (int i = 0; i < longueur; i++) somme[i] += piste[i];
            }
            return somme;
        }

        private static void VerifierLeFormat(float[] echantillons, int canaux, int frequence)
        {
            if (canaux <= 0) throw new ArgumentOutOfRangeException(nameof(canaux), canaux, "un son a au moins un canal");
            if (frequence <= 0) throw new ArgumentOutOfRangeException(nameof(frequence), frequence, "une fréquence d'échantillonnage est positive");
            if (echantillons.Length % canaux != 0)
                throw new ArgumentException(echantillons.Length + " échantillons ne font pas des trames entières de " + canaux + " canaux", nameof(echantillons));
        }

        private static void VerifierLeGain(double gain, string nom)
        {
            if (!(gain >= 0) || double.IsInfinity(gain)) throw new ArgumentOutOfRangeException(nom, gain, "un niveau ou un gain est positif ou nul, et fini");
        }
    }
}
