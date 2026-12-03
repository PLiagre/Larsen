using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Larsen.Coeur
{
    /// <summary>
    /// Une série de la run : les salles qu'elle liste, combien elle en joue (tirées sans remise dans la liste), et
    /// la ligne du texte qui la décrit, comptée à partir de 1.
    /// </summary>
    public sealed class SerieDeRun
    {
        public IReadOnlyList<string> Salles { get; }

        /// <summary>Les salles jouées, au moins 1 et au plus le nombre de salles listées.</summary>
        public int SallesJouees { get; }

        public int Ligne { get; }

        internal SerieDeRun(IReadOnlyList<string> salles, int sallesJouees, int ligne)
        {
            Salles = salles;
            SallesJouees = sallesJouees;
            Ligne = ligne;
        }
    }

    /// <summary>
    /// Le plan d'une run, tel que le fichier de run le donne : ses séries dans l'ordre où on les joue (une halte
    /// entre deux séries), puis, facultatifs, une dernière halte et le boss ; le cuivre gagné par salle nettoyée et
    /// derrière une porte « cuivre », le prix de chaque rareté à l'étal et, facultatif, le nombre d'objets que le héros
    /// garde à la fin d'une run. Un plan lu est valide : tout ce qui le rendrait faux est refusé à la lecture, avec
    /// sa raison et sa ligne.
    /// </summary>
    /// <remarks>
    /// Le format, un texte UTF-8 d'une série ou d'un réglage par ligne, est écrit dans docs/REGLES.md, section
    /// « La run ».
    /// </remarks>
    public sealed class PlanDeRun
    {
        public const string CleSerie = "serie";
        public const string CleGain = "gain";
        public const string ClePrix = "prix";
        public const string CleBoss = "boss";
        public const string CleGarde = "garde";
        public const string MotSalle = "salle";
        public const string MotCuivre = "cuivre";
        public const char Separateur = ':';

        private static readonly Rarete[] Raretes = { Rarete.Commun, Rarete.Rare, Rarete.Legendaire };

        // Des chiffres, un signe moins facultatif lu pour dire « négatif » plutôt que « illisible ».
        private static readonly Regex Entier = new Regex(@"^-?[0-9]+$", RegexOptions.CultureInvariant);

        private readonly SerieDeRun[] _series;
        private readonly int[] _prix;

        public IReadOnlyList<SerieDeRun> Series => _series;

        /// <summary>Les haltes : une entre deux séries, et une avant le boss quand il y en a un.</summary>
        public int Haltes => _series.Length - 1 + (Boss == null ? 0 : 1);

        /// <summary>
        /// Le boss que la run affronte après sa dernière halte ; <c>null</c> sans ligne <c>boss</c> : la run finit
        /// après sa dernière série.
        /// </summary>
        public string? Boss { get; }

        /// <summary>Les salles jouées dans toute la run.</summary>
        public int NombreDeSalles { get; }

        /// <summary>Le cuivre gagné par salle nettoyée, positif ou nul.</summary>
        public int GainParSalle { get; }

        /// <summary>Le cuivre gagné en plus derrière une porte « cuivre », positif ou nul.</summary>
        public int GainDuCuivre { get; }

        /// <summary>Le nombre d'objets que le héros garde à la fin d'une run, positif ou nul ; 0 sans ligne <c>garde</c>.</summary>
        public int Garde { get; }

        private PlanDeRun(SerieDeRun[] series, int gainParSalle, int gainDuCuivre, int[] prix, string? boss, int garde)
        {
            _series = series;
            Boss = boss;
            GainParSalle = gainParSalle;
            GainDuCuivre = gainDuCuivre;
            _prix = prix;
            Garde = garde;
            int salles = 0;
            foreach (SerieDeRun serie in series)
            {
                salles += serie.SallesJouees;
            }
            NombreDeSalles = salles;
        }

        /// <summary>Le prix à l'étal d'un objet de cette rareté, positif ou nul.</summary>
        public int Prix(Rarete rarete) => _prix[(int)rarete];

        /// <summary>Lit un fichier de run, en UTF-8 ; un fichier absent est refusé.</summary>
        public static PlanDeRun LireFichier(string chemin, IReadOnlyCollection<string>? sallesConnues = null, IReadOnlyCollection<string>? bossConnus = null)
        {
            if (!File.Exists(chemin))
            {
                throw new RunRefusee($"le fichier {chemin} est introuvable");
            }
            return Lire(File.ReadAllText(chemin, Encoding.UTF8), sallesConnues, bossConnus);
        }

        /// <summary>
        /// Lit le texte d'un fichier de run, ou le refuse avec sa raison et sa ligne. Avec
        /// <paramref name="sallesConnues"/>, une salle hors de la liste est refusée ; sans liste, les noms ne sont
        /// pas jugés. Avec <paramref name="bossConnus"/>, un boss hors de la liste est refusé ; sans liste, le nom
        /// n'est pas jugé.
        /// </summary>
        public static PlanDeRun Lire(string texte, IReadOnlyCollection<string>? sallesConnues = null, IReadOnlyCollection<string>? bossConnus = null)
        {
            if (texte == null)
            {
                throw new ArgumentNullException(nameof(texte));
            }
            var series = new List<SerieDeRun>();
            var lignesDesSalles = new Dictionary<string, int>();
            var lignesDesReglages = new Dictionary<string, int>();
            int gainParSalle = -1;
            int gainDuCuivre = -1;
            var prix = new[] { -1, -1, -1 };
            string? boss = null;
            int garde = 0;
            bool lu = false;

            string[] lignes = texte.TrimStart('﻿').Split('\n');
            for (int i = 0; i < lignes.Length; i++)
            {
                int numero = i + 1;
                string ligne = lignes[i];
                int diese = ligne.IndexOf('#');
                if (diese >= 0)
                {
                    ligne = ligne.Substring(0, diese);
                }
                if (ligne.Trim().Length == 0)
                {
                    continue;
                }
                lu = true;
                int deuxPoints = ligne.IndexOf(Separateur);
                string[] gauche = Mots(deuxPoints >= 0 ? ligne.Substring(0, deuxPoints) : ligne);
                if (gauche.Length == 0)
                {
                    throw new RunRefusee($"la ligne commence par « {Separateur} » : il manque sa clé", numero);
                }
                switch (gauche[0])
                {
                    case CleSerie:
                        series.Add(LireSerie(ligne, numero, series.Count + 1, lignesDesSalles, sallesConnues));
                        break;
                    case CleGain:
                    {
                        string[] mots = Mots(ligne);
                        if (mots.Length != 3)
                        {
                            throw new RunRefusee($"{CleGain} attend ce qu'il paie et un seul nombre : « {CleGain} {MotSalle} <n> » ou « {CleGain} {MotCuivre} <n> »", numero);
                        }
                        if (mots[1] != MotSalle && mots[1] != MotCuivre)
                        {
                            throw new RunRefusee($"le gain « {mots[1]} » est inconnu : une run a un {CleGain} {MotSalle} et un {CleGain} {MotCuivre}", numero);
                        }
                        string nom = CleGain + " " + mots[1];
                        PasDeuxFois(lignesDesReglages, nom, numero);
                        int valeur = LirePositifOuNul(mots[2], nom, numero);
                        if (mots[1] == MotSalle)
                        {
                            gainParSalle = valeur;
                        }
                        else
                        {
                            gainDuCuivre = valeur;
                        }
                        break;
                    }
                    case ClePrix:
                    {
                        string[] mots = Mots(ligne);
                        if (mots.Length != 3)
                        {
                            throw new RunRefusee($"{ClePrix} attend une rareté et un seul nombre : « {ClePrix} <rareté> <n> »", numero);
                        }
                        int rarete = IndiceDeLaRarete(mots[1]);
                        if (rarete < 0)
                        {
                            throw new RunRefusee($"la rareté « {mots[1]} » de la ligne {ClePrix} est inconnue : {NomsDesRaretes()}", numero);
                        }
                        string nom = ClePrix + " " + mots[1];
                        PasDeuxFois(lignesDesReglages, nom, numero);
                        prix[rarete] = LirePositifOuNul(mots[2], nom, numero);
                        break;
                    }
                    case CleBoss:
                    {
                        string[] mots = Mots(ligne);
                        if (mots.Length != 2)
                        {
                            throw new RunRefusee($"{CleBoss} attend un seul nom : « {CleBoss} <nom> »", numero);
                        }
                        if (!EstUnNom(mots[1]))
                        {
                            throw new RunRefusee($"le boss « {mots[1]} » est mal écrit : des lettres, des chiffres, des tirets et des tirets bas", numero);
                        }
                        PasDeuxFois(lignesDesReglages, CleBoss, numero);
                        if (bossConnus != null && !Contient(bossConnus, mots[1]))
                        {
                            throw new RunRefusee($"le boss « {mots[1]} » est inconnu : le jeu connaît {string.Join(", ", bossConnus)}", numero);
                        }
                        boss = mots[1];
                        break;
                    }
                    case CleGarde:
                    {
                        string[] mots = Mots(ligne);
                        if (mots.Length != 2)
                        {
                            throw new RunRefusee($"{CleGarde} attend un seul nombre : « {CleGarde} <n> »", numero);
                        }
                        PasDeuxFois(lignesDesReglages, CleGarde, numero);
                        garde = LirePositifOuNul(mots[1], CleGarde, numero);
                        break;
                    }
                    default:
                        throw new RunRefusee($"la clé « {gauche[0]} » est inconnue : un fichier de run n'a que des lignes {CleSerie}, {CleGain}, {ClePrix}, {CleBoss} et {CleGarde}", numero);
                }
            }

            if (!lu)
            {
                throw new RunRefusee("le fichier de run est vide : ni série ni réglage");
            }
            if (series.Count == 0)
            {
                throw new RunRefusee($"aucune série : une run joue au moins une ligne {CleSerie}");
            }
            if (gainParSalle < 0)
            {
                throw new RunRefusee($"le réglage {CleGain} {MotSalle} manque : le cuivre gagné par salle nettoyée");
            }
            if (gainDuCuivre < 0)
            {
                throw new RunRefusee($"le réglage {CleGain} {MotCuivre} manque : le cuivre gagné en plus derrière une porte « {MotCuivre} »");
            }
            foreach (Rarete rarete in Raretes)
            {
                if (prix[(int)rarete] < 0)
                {
                    throw new RunRefusee($"le réglage {ClePrix} {Butin.Nom(rarete)} manque : chaque rareté a son prix à l'étal");
                }
            }
            return new PlanDeRun(series.ToArray(), gainParSalle, gainDuCuivre, prix, boss, garde);
        }

        // « serie <salles jouées> : <salle> … » ; une salle n'est nommée qu'une fois dans tout le fichier.
        private static SerieDeRun LireSerie(string ligne, int numero, int rang, Dictionary<string, int> lignesDesSalles, IReadOnlyCollection<string>? sallesConnues)
        {
            int deuxPoints = ligne.IndexOf(Separateur);
            if (deuxPoints < 0)
            {
                throw new RunRefusee($"la série {rang} n'a pas de « {Separateur} » entre ses salles jouées et la liste de ses salles", numero);
            }
            string[] gauche = Mots(ligne.Substring(0, deuxPoints));
            if (gauche.Length < 2)
            {
                throw new RunRefusee($"la série {rang} ne dit pas combien de salles elle joue : « {CleSerie} <n> : <salle> … »", numero);
            }
            if (gauche.Length > 2)
            {
                throw new RunRefusee($"la série {rang} attend un seul nombre avant « {Separateur} » : les salles qu'elle joue", numero);
            }
            string[] salles = Mots(ligne.Substring(deuxPoints + 1));
            if (salles.Length == 0)
            {
                throw new RunRefusee($"la série {rang} est vide : aucune salle après « {Separateur} »", numero);
            }
            int jouees = LireEntier(gauche[1], $"les salles jouées de la série {rang}", numero);
            if (jouees < 1)
            {
                throw new RunRefusee($"la série {rang} joue {jouees} salle(s) : au moins 1", numero);
            }
            if (jouees > salles.Length)
            {
                throw new RunRefusee($"la série {rang} demande {jouees} salles et n'en liste que {salles.Length} : ses salles sont tirées sans remise", numero);
            }
            foreach (string salle in salles)
            {
                if (!EstUnNom(salle))
                {
                    throw new RunRefusee($"la salle « {salle} » de la série {rang} est mal écrite : des lettres, des chiffres, des tirets et des tirets bas", numero);
                }
                if (lignesDesSalles.TryGetValue(salle, out int premiere))
                {
                    throw new RunRefusee($"la salle « {salle} » est nommée deux fois, déjà à la ligne {premiere} : aucune salle ne revient dans une run", numero);
                }
                if (sallesConnues != null && !Contient(sallesConnues, salle))
                {
                    throw new RunRefusee($"la salle « {salle} » de la série {rang} est inconnue : le jeu connaît {string.Join(", ", sallesConnues)}", numero);
                }
                lignesDesSalles.Add(salle, numero);
            }
            return new SerieDeRun(salles, jouees, numero);
        }

        // Un nombre entier, signe moins compris : le domaine se juge ensuite, pour que le refus dise « négatif ».
        private static int LireEntier(string mot, string dequoi, int numero)
        {
            if (!Entier.IsMatch(mot) || !int.TryParse(mot, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int valeur))
            {
                throw new RunRefusee($"{dequoi} : « {mot} » n'est pas un nombre entier", numero);
            }
            return valeur;
        }

        private static int LirePositifOuNul(string mot, string nom, int numero)
        {
            int valeur = LireEntier(mot, nom, numero);
            if (valeur < 0)
            {
                throw new RunRefusee($"{nom} vaut {valeur} : il est positif ou nul, jamais négatif", numero);
            }
            return valeur;
        }

        private static void PasDeuxFois(Dictionary<string, int> lignes, string nom, int numero)
        {
            if (lignes.TryGetValue(nom, out int premiere))
            {
                throw new RunRefusee($"{nom} est donné deux fois, déjà à la ligne {premiere}", numero);
            }
            lignes.Add(nom, numero);
        }

        private static int IndiceDeLaRarete(string mot)
        {
            foreach (Rarete rarete in Raretes)
            {
                if (Butin.Nom(rarete) == mot)
                {
                    return (int)rarete;
                }
            }
            return -1;
        }

        private static string NomsDesRaretes()
        {
            var noms = new string[Raretes.Length];
            for (int r = 0; r < Raretes.Length; r++)
            {
                noms[r] = Butin.Nom(Raretes[r]);
            }
            return string.Join(", ", noms);
        }

        private static string[] Mots(string texte) => texte.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        private static bool EstUnNom(string mot)
        {
            foreach (char c in mot)
            {
                if (!char.IsLetterOrDigit(c) && c != '-' && c != '_')
                {
                    return false;
                }
            }
            return mot.Length > 0;
        }

        private static bool Contient(IReadOnlyCollection<string> noms, string nom)
        {
            foreach (string connu in noms)
            {
                if (connu == nom)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
