using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Larsen.Coeur
{
    /// <summary>
    /// Une section d'un morceau en sections : son nom, ses tambours et ses fondamentales. Chaque tambour suit un motif
    /// d'une mesure, écrit en croches (<c>x</c> une frappe, <c>.</c> un silence), repris à chaque mesure de la section.
    /// Les fondamentales, une par mesure, sont reprises en boucle sur la section.
    /// </summary>
    public sealed class RecetteDUneSection
    {
        public string? Nom { get; set; }

        public string? GrosseCaisse { get; set; }

        public string? CaisseClaire { get; set; }

        public string? Charleston { get; set; }

        public IReadOnlyList<double>? Fondamentales { get; set; }
    }

    /// <summary>
    /// La recette d'un morceau en sections : le tempo, la grille (les temps d'une mesure, les mesures d'une section),
    /// le timbre des trois tambours et des quatre instruments, partagé par toutes les sections, et les sections. Aucun
    /// chiffre n'a de valeur ici : ils viennent des réglages du jeu. Les durées sont en secondes, les fréquences en
    /// hertz, les volumes en part de la pleine échelle ; une fréquence jouée par un instrument est la fondamentale de
    /// la mesure multipliée par un rapport.
    /// </summary>
    public sealed class RecetteDuMorceauEnSections
    {
        /// <summary>Le tempo, en battements par minute ; le premier temps tombe au premier échantillon.</summary>
        public double Tempo { get; set; }

        public int TempsParMesure { get; set; }

        /// <summary>La longueur de chaque section, en mesures : chacune est une boucle de cette longueur.</summary>
        public int MesuresParSection { get; set; }

        /// <summary>La graine du bruit de la caisse claire et du charleston, non nulle : le morceau est le même à chaque fabrication.</summary>
        public uint Graine { get; set; }

        public double DureeDeLaGrosseCaisse { get; set; }

        public double FrequenceDeDepartDeLaGrosseCaisse { get; set; }

        public double FrequenceDArriveeDeLaGrosseCaisse { get; set; }

        public double VolumeDeLaGrosseCaisse { get; set; }

        public double DureeDeLaCaisseClaire { get; set; }

        public double VolumeDeLaCaisseClaire { get; set; }

        public double DureeDuCharleston { get; set; }

        public double VolumeDuCharleston { get; set; }

        public double RapportDuChant { get; set; }

        public double DureeDuChant { get; set; }

        public double VolumeDuChant { get; set; }

        public double RapportDeLaBasse { get; set; }

        public double DureeDeLaBasse { get; set; }

        public double VolumeDeLaBasse { get; set; }

        public double RapportDesGuitares { get; set; }

        public IReadOnlyList<double>? RapportsDeLAccord { get; set; }

        public double DureeDesGuitares { get; set; }

        public double SaturationDesGuitares { get; set; }

        public double VolumeDesGuitares { get; set; }

        public IReadOnlyList<double>? RapportsDesChoeurs { get; set; }

        public double DureeDesChoeurs { get; set; }

        public double VolumeDesChoeurs { get; set; }

        /// <summary>Les sections, dans l'ordre où le jeu les nomme par leur rang.</summary>
        public IReadOnlyList<RecetteDUneSection>? Sections { get; set; }

        // Le son des quatre instruments, au format des couches de synthèse.
        internal RecetteDesCouches Instruments() => new RecetteDesCouches
        {
            TempsParMesure = TempsParMesure,
            RapportDuChant = RapportDuChant,
            DureeDuChant = DureeDuChant,
            VolumeDuChant = VolumeDuChant,
            RapportDeLaBasse = RapportDeLaBasse,
            DureeDeLaBasse = DureeDeLaBasse,
            VolumeDeLaBasse = VolumeDeLaBasse,
            RapportDesGuitares = RapportDesGuitares,
            RapportsDeLAccord = RapportsDeLAccord,
            DureeDesGuitares = DureeDesGuitares,
            SaturationDesGuitares = SaturationDesGuitares,
            VolumeDesGuitares = VolumeDesGuitares,
            RapportsDesChoeurs = RapportsDesChoeurs,
            DureeDesChoeurs = DureeDesChoeurs,
            VolumeDesChoeurs = VolumeDesChoeurs,
        };
    }

    /// <summary>Une section fabriquée : son nom, ses quatre pistes, et le premier échantillon de chaque coup de tambour, dans l'ordre.</summary>
    public sealed class SectionDuMorceau
    {
        public string Nom { get; }

        public PistesDuMorceau Pistes { get; }

        public IReadOnlyList<Attaque> Attaques { get; }

        internal SectionDuMorceau(string nom, PistesDuMorceau pistes, IReadOnlyList<Attaque> attaques)
        {
            Nom = nom;
            Pistes = pistes;
            Attaques = attaques;
        }
    }

    /// <summary>
    /// Un morceau de synthèse en sections, au tempo parfait. Toutes les sections ont la même longueur, un nombre entier
    /// de mesures, et la même carte des temps ; chacune tourne en boucle sur ses quatre pistes, au format des couches
    /// (<see cref="PistesDuMorceau"/>).
    ///   - Percussions : les coups des trois tambours aux croches de leurs motifs, plus le chant sur le premier temps
    ///     de chaque mesure.
    ///   - Basse, guitares, chœurs : comme dans <see cref="CouchesDeSynthese"/>, sur la fondamentale de la mesure.
    /// Chaque coup et chaque note commence sur un échantillon entier. Un coup de tambour tient avant la frappe
    /// suivante du même tambour, celle de la boucle suivante comprise : ce qui dépasse la fin de la section reprend à
    /// son début, et la boucle tourne sans couture. La somme des volumes, au plus 1, borne la crête du mélange. Deux
    /// sections n'ont jamais les mêmes tambours : une section se reconnaît à ses tambours seuls.
    /// </summary>
    public sealed class MorceauEnSections
    {
        /// <summary>La lettre d'une frappe dans un motif.</summary>
        public const char Frappe = 'x';

        /// <summary>La lettre d'un silence dans un motif.</summary>
        public const char Silence = '.';

        public CarteDesTemps Carte { get; }

        public int Frequence { get; }

        public long EchantillonsParTemps { get; }

        public int TempsParMesure { get; }

        public int MesuresParSection { get; }

        /// <summary>Le nombre d'échantillons de chaque piste de chaque section.</summary>
        public long LongueurDUneSection { get; }

        public IReadOnlyList<SectionDuMorceau> Sections { get; }

        private MorceauEnSections(CarteDesTemps carte, int frequence, long parTemps, int tempsParMesure, int mesuresParSection, long longueur,
            IReadOnlyList<SectionDuMorceau> sections)
        {
            Carte = carte;
            Frequence = frequence;
            EchantillonsParTemps = parTemps;
            TempsParMesure = tempsParMesure;
            MesuresParSection = mesuresParSection;
            LongueurDUneSection = longueur;
            Sections = sections;
        }

        /// <summary>
        /// Fabrique chaque section à <paramref name="frequence"/> échantillons par seconde. Une recette dont la grille ne
        /// tombe pas sur des échantillons entiers, dont un coup ou une note ne tient pas dans sa place, dont le mélange
        /// saturerait, qui n'a aucune section ou dont deux sections ont les mêmes tambours, est refusée avec sa raison.
        /// </summary>
        public static MorceauEnSections Fabriquer(RecetteDuMorceauEnSections recette, int frequence)
        {
            if (recette == null)
            {
                throw new ArgumentNullException(nameof(recette));
            }
            if (frequence <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frequence), frequence, "une fréquence d'échantillonnage est positive");
            }
            double tempo = recette.Tempo;
            if (double.IsNaN(tempo) || double.IsInfinity(tempo) || tempo <= 0 || tempo > frequence * 60.0)
            {
                throw new ArgumentException($"le tempo est un nombre fini et positif, qui fait au moins un échantillon par temps : {Texte(tempo)} demandé", nameof(recette));
            }
            decimal parTempsExact = frequence * 60m / (decimal)tempo;
            if (parTempsExact != decimal.Truncate(parTempsExact))
            {
                throw new ArgumentException(
                    $"à {Texte(tempo)} battements par minute et {frequence} échantillons par seconde, " +
                    $"un temps fait {parTempsExact.ToString(CultureInfo.InvariantCulture)} échantillons : la boucle ne retomberait pas juste", nameof(recette));
            }
            long parTemps = (long)parTempsExact;
            if (parTemps % 2 != 0)
            {
                throw new ArgumentException($"un temps fait {parTemps} échantillons, un nombre impair : la croche ne tomberait pas sur un échantillon entier", nameof(recette));
            }
            int tempsParMesure = recette.TempsParMesure;
            if (tempsParMesure <= 0)
            {
                throw new ArgumentException($"une mesure compte au moins un temps : {tempsParMesure} demandés", nameof(recette));
            }
            int mesures = recette.MesuresParSection;
            if (mesures <= 0)
            {
                throw new ArgumentException($"une section compte au moins une mesure : {mesures} demandées", nameof(recette));
            }
            long croche = parTemps / 2;
            long mesure = parTemps * tempsParMesure;
            long longueur = mesure * mesures;
            if (longueur > int.MaxValue)
            {
                throw new ArgumentException("une section est trop longue pour un tableau d'échantillons", nameof(recette));
            }
            if (recette.Graine == 0)
            {
                throw new ArgumentException("la graine du bruit est nulle : le bruit serait muet", nameof(recette));
            }
            double nyquist = frequence / 2.0;
            VerifierTambour(recette.DureeDeLaGrosseCaisse, recette.VolumeDeLaGrosseCaisse, "la grosse caisse");
            VerifierTambour(recette.DureeDeLaCaisseClaire, recette.VolumeDeLaCaisseClaire, "la caisse claire");
            VerifierTambour(recette.DureeDuCharleston, recette.VolumeDuCharleston, "le charleston");
            MorceauDeSynthese.VerifierFrequence(recette.FrequenceDeDepartDeLaGrosseCaisse, nyquist, "la grosse caisse, au départ");
            MorceauDeSynthese.VerifierFrequence(recette.FrequenceDArriveeDeLaGrosseCaisse, nyquist, "la grosse caisse, à l'arrivée");

            IReadOnlyList<RecetteDUneSection>? sections = recette.Sections;
            if (sections == null || sections.Count == 0)
            {
                throw new ArgumentException("le morceau n'a aucune section : il en faut au moins une", nameof(recette));
            }
            RecetteDesCouches instruments = recette.Instruments();
            int croches = 2 * tempsParMesure;
            var noms = new HashSet<string>();
            var tambours = new List<string>();
            foreach (RecetteDUneSection? section in sections)
            {
                if (section == null)
                {
                    throw new ArgumentException("une section est absente", nameof(recette));
                }
                string nom = section.Nom ?? "";
                if (nom.Trim().Length == 0)
                {
                    throw new ArgumentException("une section n'a pas de nom", nameof(recette));
                }
                if (!noms.Add(nom))
                {
                    throw new ArgumentException($"deux sections se nomment « {nom} »", nameof(recette));
                }
                VerifierMotif(section.GrosseCaisse, croches, croche, recette.DureeDeLaGrosseCaisse, frequence, nom, "la grosse caisse");
                VerifierMotif(section.CaisseClaire, croches, croche, recette.DureeDeLaCaisseClaire, frequence, nom, "la caisse claire");
                VerifierMotif(section.Charleston, croches, croche, recette.DureeDuCharleston, frequence, nom, "le charleston");
                string empreinte = section.GrosseCaisse + "|" + section.CaisseClaire + "|" + section.Charleston;
                int pareille = tambours.IndexOf(empreinte);
                if (pareille >= 0)
                {
                    throw new ArgumentException($"les sections « {sections[pareille]!.Nom} » et « {nom} » ont les mêmes tambours : aux tambours seuls, on les confondrait", nameof(recette));
                }
                tambours.Add(empreinte);

                IReadOnlyList<double> fondamentales = CouchesDeSynthese.VerifierListe(section.Fondamentales, $"les fondamentales de la section « {nom} »");
                if (mesures % fondamentales.Count != 0)
                {
                    throw new ArgumentException($"les {fondamentales.Count} fondamentales de la section « {nom} » ne divisent pas ses {mesures} mesures : la boucle couperait la grille", nameof(recette));
                }
                CouchesDeSynthese.VerifierLesInstruments(instruments, fondamentales, parTemps, tempsParMesure, frequence);
            }
            double volumes = recette.VolumeDeLaGrosseCaisse + recette.VolumeDeLaCaisseClaire + recette.VolumeDuCharleston
                + recette.VolumeDuChant + recette.VolumeDeLaBasse + recette.VolumeDesGuitares + recette.VolumeDesChoeurs;
            if (volumes > 1.0)
            {
                throw new ArgumentException($"les volumes des tambours et des instruments font {Texte(volumes)} ensemble : au-delà de 1, le son sature", nameof(recette));
            }

            CarteDesTemps carte = CarteDesTemps.ATempoConstant(tempo, 0);
            var fabriquees = new List<SectionDuMorceau>();
            foreach (RecetteDUneSection? section in sections)
            {
                fabriquees.Add(FabriquerLaSection(recette, section!, instruments, carte, frequence, parTemps, longueur));
            }
            return new MorceauEnSections(carte, frequence, parTemps, tempsParMesure, mesures, longueur, fabriquees.AsReadOnly());
        }

        private static SectionDuMorceau FabriquerLaSection(RecetteDuMorceauEnSections recette, RecetteDUneSection section, RecetteDesCouches instruments,
            CarteDesTemps carte, int frequence, long parTemps, long longueur)
        {
            int tempsParMesure = recette.TempsParMesure;
            long croche = parTemps / 2;
            long mesure = parTemps * tempsParMesure;
            string grosseCaisse = section.GrosseCaisse!;
            string caisseClaire = section.CaisseClaire!;
            string charleston = section.Charleston!;
            IReadOnlyList<double> fondamentales = section.Fondamentales!;

            var percussions = new double[longueur];
            var basse = new double[longueur];
            var guitares = new double[longueur];
            var voix = new double[longueur];
            var attaques = new List<Attaque>();
            // Chaque section tire son bruit depuis la graine : elle ne dépend pas de celles qui la précèdent.
            var bruit = new MorceauDeSynthese.Bruit(recette.Graine);
            for (int m = 0; m < recette.MesuresParSection; m++)
            {
                for (int c = 0; c < grosseCaisse.Length; c++)
                {
                    long debut = m * mesure + c * croche;
                    if (grosseCaisse[c] == Frappe)
                    {
                        attaques.Add(new Attaque(Instrument.GrosseCaisse, debut));
                        MorceauDeSynthese.GrosseCaisse(percussions, debut, recette.DureeDeLaGrosseCaisse, recette.FrequenceDeDepartDeLaGrosseCaisse,
                            recette.FrequenceDArriveeDeLaGrosseCaisse, recette.VolumeDeLaGrosseCaisse, frequence);
                    }
                    if (caisseClaire[c] == Frappe)
                    {
                        attaques.Add(new Attaque(Instrument.CaisseClaire, debut));
                        MorceauDeSynthese.Bruite(percussions, debut, recette.DureeDeLaCaisseClaire, recette.VolumeDeLaCaisseClaire, frequence, bruit, false);
                    }
                    if (charleston[c] == Frappe)
                    {
                        attaques.Add(new Attaque(Instrument.Charleston, debut));
                        MorceauDeSynthese.Bruite(percussions, debut, recette.DureeDuCharleston, recette.VolumeDuCharleston, frequence, bruit, true);
                    }
                }
            }
            for (int m = 0; m < recette.MesuresParSection; m++)
            {
                CouchesDeSynthese.Habiller(percussions, basse, guitares, voix, m * mesure, parTemps, tempsParMesure, fondamentales[m % fondamentales.Count],
                    instruments, frequence);
            }
            var pistes = new PistesDuMorceau(carte, frequence, new[]
            {
                CouchesDeSynthese.EnFlottants(percussions), CouchesDeSynthese.EnFlottants(basse),
                CouchesDeSynthese.EnFlottants(guitares), CouchesDeSynthese.EnFlottants(voix),
            });
            return new SectionDuMorceau(section.Nom!, pistes, attaques.AsReadOnly());
        }

        private static void VerifierTambour(double duree, double volume, string quoi)
        {
            if (double.IsNaN(duree) || double.IsInfinity(duree) || duree <= 0)
            {
                throw new ArgumentException($"la durée de {quoi} doit être finie et positive", "recette");
            }
            if (double.IsNaN(volume) || double.IsInfinity(volume) || volume < 0)
            {
                throw new ArgumentException($"le volume de {quoi} est un nombre fini, positif ou nul", "recette");
            }
        }

        // Un motif d'une mesure en croches, fait de frappes et de silences, avec au moins une frappe ; chaque coup tient
        // avant la frappe suivante du même tambour, celle de la mesure suivante comprise (le motif se reprend, et la
        // dernière mesure de la section enchaîne sur la première).
        private static void VerifierMotif(string? motif, int croches, long croche, double duree, int frequence, string section, string quoi)
        {
            if (motif == null || motif.Length != croches)
            {
                throw new ArgumentException($"le motif de {quoi} de la section « {section} » fait {motif?.Length ?? 0} croches : une mesure en compte {croches}", "recette");
            }
            var frappes = new List<int>();
            for (int c = 0; c < motif.Length; c++)
            {
                if (motif[c] == Frappe)
                {
                    frappes.Add(c);
                }
                else if (motif[c] != Silence)
                {
                    throw new ArgumentException($"le motif de {quoi} de la section « {section} » contient « {motif[c]} » : seuls « {Frappe} » (une frappe) et « {Silence} » (un silence) s'y lisent", "recette");
                }
            }
            if (frappes.Count == 0)
            {
                throw new ArgumentException($"le motif de {quoi} de la section « {section} » n'a aucune frappe", "recette");
            }
            int ecart = croches;
            for (int i = 0; i < frappes.Count; i++)
            {
                int suivante = i + 1 < frappes.Count ? frappes[i + 1] : frappes[0] + croches;
                ecart = Math.Min(ecart, suivante - frappes[i]);
            }
            if (MorceauDeSynthese.Longueur(duree, frequence) > ecart * croche)
            {
                throw new ArgumentException($"{quoi} de la section « {section} » dure plus que {ecart} croche(s), l'écart le plus court entre deux de ses frappes : deux de ses coups se chevaucheraient", "recette");
            }
        }

        private static string Texte(double valeur) => valeur.ToString(CultureInfo.InvariantCulture);
    }
}
