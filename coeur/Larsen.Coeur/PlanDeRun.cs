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
    /// Un lieu de la run : son nom, ses séries dans l'ordre où on les joue, son boss facultatif, sa première salle
    /// facultative, et la ligne du texte qui le nomme, comptée à partir de 1. Un fichier sans ligne <c>lieu</c> a un
    /// seul lieu, sans nom, à la ligne -1.
    /// </summary>
    public sealed class LieuDeRun
    {
        private readonly SerieDeRun[] _series;

        /// <summary>Le nom du lieu ; <c>null</c> pour le seul lieu d'un fichier sans ligne <c>lieu</c>.</summary>
        public string? Nom { get; }

        public IReadOnlyList<SerieDeRun> Series => _series;

        /// <summary>Le boss que la run de ce lieu affronte après sa dernière halte ; <c>null</c> sans ligne <c>boss</c>.</summary>
        public string? Boss { get; }

        /// <summary>
        /// La salle qui ouvre toute run de ce lieu, l'une de sa première série ; <c>null</c> sans ligne <c>premiere</c> :
        /// la première salle se tire comme les autres.
        /// </summary>
        public string? PremiereSalle { get; }

        /// <summary>Les salles jouées dans une run de ce lieu.</summary>
        public int NombreDeSalles { get; }

        /// <summary>Les haltes d'une run de ce lieu : une entre deux séries, et une avant le boss quand il y en a un.</summary>
        public int Haltes => _series.Length - 1 + (Boss == null ? 0 : 1);

        public int Ligne { get; }

        internal LieuDeRun(string? nom, SerieDeRun[] series, string? boss, string? premiereSalle, int ligne)
        {
            Nom = nom;
            _series = series;
            Boss = boss;
            PremiereSalle = premiereSalle;
            Ligne = ligne;
            int salles = 0;
            foreach (SerieDeRun serie in series)
            {
                salles += serie.SallesJouees;
            }
            NombreDeSalles = salles;
        }
    }

    /// <summary>
    /// Une ligne du meilleur butin : le nombre de contraintes prises qu'elle paie, compté à partir de 1, les poids des
    /// raretés qu'elle donne à la run, et la ligne du texte qui la décrit, comptée à partir de 1.
    /// </summary>
    public sealed class LigneDuButin
    {
        private readonly int[] _poids;

        public int Contraintes { get; }

        /// <summary>Les poids des raretés, rangés par <see cref="Rarete"/> ; positifs ou nuls, de somme non nulle.</summary>
        public IReadOnlyList<int> Poids => _poids;

        public int Ligne { get; }

        internal LigneDuButin(int contraintes, int[] poids, int ligne)
        {
            Contraintes = contraintes;
            _poids = poids;
            Ligne = ligne;
        }
    }

    /// <summary>
    /// Le plan d'une run, tel que le fichier de run le donne : ses séries dans l'ordre où on les joue (une halte
    /// entre deux séries), puis, facultatifs, une dernière halte et le boss ; le cuivre gagné par salle nettoyée et
    /// derrière une porte « cuivre », le prix de chaque rareté à l'étal et, facultatif, le nombre d'objets que le héros
    /// garde à la fin d'une run ; facultatives, ses contraintes, et les lignes du meilleur butin qu'elles paient. Un plan lu est valide : tout ce qui le rendrait faux est refusé à la lecture, avec
    /// sa raison et sa ligne.
    /// </summary>
    /// <remarks>
    /// Les séries, le boss et la première salle appartiennent à un lieu (<see cref="Lieux"/>) : chaque ligne <c>lieu</c> ouvre le sien, et une
    /// run se joue dans un seul. Les gains, les prix, la garde, les contraintes et le butin sont communs à tous les lieux.
    /// Un fichier sans ligne <c>lieu</c> a un seul lieu, sans nom. <see cref="Series"/>, <see cref="Boss"/>,
    /// <see cref="Haltes"/> et <see cref="NombreDeSalles"/> sont ceux du premier lieu.
    /// </remarks>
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
        public const string CleContrainte = "contrainte";
        public const string CleButin = "butin";
        public const string CleLieu = "lieu";
        public const string ClePremiere = "premiere";
        public const string MotSalle = "salle";
        public const string MotCuivre = "cuivre";
        public const char Separateur = ':';

        private static readonly Rarete[] Raretes = { Rarete.Commun, Rarete.Rare, Rarete.Legendaire };

        // Des chiffres, un signe moins facultatif lu pour dire « négatif » plutôt que « illisible ».
        private static readonly Regex Entier = new Regex(@"^-?[0-9]+$", RegexOptions.CultureInvariant);

        // Un facteur : des chiffres, un point et des chiffres facultatifs, un signe moins lu pour dire « hors bornes ».
        private static readonly Regex Facteur = new Regex(@"^-?[0-9]+(\.[0-9]+)?$", RegexOptions.CultureInvariant);

        private readonly LieuDeRun[] _lieux;
        private readonly int[] _prix;
        private readonly Contrainte[] _contraintes;
        private readonly LigneDuButin[] _lignesDuButin;

        /// <summary>Les lieux, dans l'ordre du fichier, au moins un ; un seul, sans nom, pour un fichier sans ligne <c>lieu</c>.</summary>
        public IReadOnlyList<LieuDeRun> Lieux => _lieux;

        /// <summary>Vrai quand le fichier nomme ses lieux par des lignes <c>lieu</c>.</summary>
        public bool ALieux => _lieux[0].Nom != null;

        /// <summary>Les séries du premier lieu.</summary>
        public IReadOnlyList<SerieDeRun> Series => _lieux[0].Series;

        /// <summary>Les haltes du premier lieu : une entre deux séries, et une avant le boss quand il y en a un.</summary>
        public int Haltes => _lieux[0].Haltes;

        /// <summary>
        /// Le boss du premier lieu, que la run affronte après sa dernière halte ; <c>null</c> sans ligne <c>boss</c> : la
        /// run finit après sa dernière série.
        /// </summary>
        public string? Boss => _lieux[0].Boss;

        /// <summary>La salle qui ouvre toute run du premier lieu ; <c>null</c> sans ligne <c>premiere</c>.</summary>
        public string? PremiereSalle => _lieux[0].PremiereSalle;

        /// <summary>Les salles jouées dans toute une run du premier lieu.</summary>
        public int NombreDeSalles => _lieux[0].NombreDeSalles;

        /// <summary>Le cuivre gagné par salle nettoyée, positif ou nul.</summary>
        public int GainParSalle { get; }

        /// <summary>Le cuivre gagné en plus derrière une porte « cuivre », positif ou nul.</summary>
        public int GainDuCuivre { get; }

        /// <summary>Le nombre d'objets que le héros garde à la fin d'une run, positif ou nul ; 0 sans ligne <c>garde</c>.</summary>
        public int Garde { get; }

        /// <summary>Les contraintes que le joueur peut prendre, dans l'ordre du fichier ; aucune sans ligne <c>contrainte</c>.</summary>
        public IReadOnlyList<Contrainte> Contraintes => _contraintes;

        /// <summary>
        /// Les lignes du meilleur butin, la première pour une contrainte prise, puis une de plus par ligne ; la dernière
        /// fait plafond. Aucune sans ligne <c>butin</c>.
        /// </summary>
        public IReadOnlyList<LigneDuButin> LignesDuButin => _lignesDuButin;

        private PlanDeRun(LieuDeRun[] lieux, int gainParSalle, int gainDuCuivre, int[] prix, int garde, Contrainte[] contraintes, LigneDuButin[] lignesDuButin)
        {
            _lieux = lieux;
            _contraintes = contraintes;
            _lignesDuButin = lignesDuButin;
            GainParSalle = gainParSalle;
            GainDuCuivre = gainDuCuivre;
            _prix = prix;
            Garde = garde;
        }

        /// <summary>
        /// Le lieu de ce nom ; <c>null</c> donne le premier lieu. Rend <c>null</c> pour un nom que le fichier ne déclare
        /// pas, et pour tout nom quand le fichier n'a pas de ligne <c>lieu</c>.
        /// </summary>
        public LieuDeRun? TrouverLeLieu(string? nom)
        {
            if (nom == null)
            {
                return _lieux[0];
            }
            foreach (LieuDeRun lieu in _lieux)
            {
                if (lieu.Nom == nom)
                {
                    return lieu;
                }
            }
            return null;
        }

        /// <summary>
        /// Le même plan réduit au lieu <paramref name="lieu"/>, l'un des siens : ses séries et son boss, avec les réglages
        /// communs. L'épreuve juge une run contre lui.
        /// </summary>
        internal PlanDeRun DuLieu(LieuDeRun lieu)
        {
            if (lieu == null)
            {
                throw new ArgumentNullException(nameof(lieu));
            }
            if (Array.IndexOf(_lieux, lieu) < 0)
            {
                throw new ArgumentException($"le lieu {lieu.Nom} n'est pas un lieu de ce plan", nameof(lieu));
            }
            return _lieux.Length == 1 ? this : new PlanDeRun(new[] { lieu }, GainParSalle, GainDuCuivre, _prix, Garde, _contraintes, _lignesDuButin);
        }

        /// <summary>Le prix à l'étal d'un objet de cette rareté, positif ou nul.</summary>
        public int Prix(Rarete rarete) => _prix[(int)rarete];

        /// <summary>La contrainte de ce nom ; <c>null</c> si le fichier ne la déclare pas.</summary>
        public Contrainte? Trouver(string nom)
        {
            foreach (Contrainte contrainte in _contraintes)
            {
                if (contrainte.Nom == nom)
                {
                    return contrainte;
                }
            }
            return null;
        }

        /// <summary>
        /// Les poids des raretés d'une run qui a pris <paramref name="prises"/> contraintes, rangés par
        /// <see cref="Rarete"/> : sans contrainte, ceux du fichier d'objets <paramref name="butin"/> ; sinon la ligne de
        /// ce nombre, ou la dernière au-delà, qui fait plafond. Sans ligne de butin, ceux du fichier d'objets.
        /// </summary>
        public IReadOnlyList<int> PoidsDuButin(int prises, Butin butin)
        {
            if (butin == null)
            {
                throw new ArgumentNullException(nameof(butin));
            }
            if (prises < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(prises), prises, "un nombre de contraintes prises est positif ou nul");
            }
            if (prises == 0 || _lignesDuButin.Length == 0)
            {
                return PoidsDuFichierDObjets(butin);
            }
            return _lignesDuButin[Math.Min(prises, _lignesDuButin.Length) - 1].Poids;
        }

        /// <summary>
        /// Refuse, avec sa ligne, une première ligne de butin qui n'est pas meilleure que les poids du fichier d'objets
        /// <paramref name="butin"/> : la lecture du fichier de run ne les connaît pas. Ne fait rien sans ligne de butin.
        /// </summary>
        public void VerifierLeButin(Butin butin)
        {
            if (butin == null)
            {
                throw new ArgumentNullException(nameof(butin));
            }
            if (_lignesDuButin.Length == 0)
            {
                return;
            }
            LigneDuButin premiere = _lignesDuButin[0];
            int[] fichier = PoidsDuFichierDObjets(butin);
            string? faute = PasMeilleure(fichier, premiere.Poids);
            if (faute != null)
            {
                throw new RunRefusee($"la ligne {CleButin} 1 n'est pas meilleure que les poids du fichier d'objets ({Lister(fichier)}) : {faute}", premiere.Ligne);
            }
        }

        private static int[] PoidsDuFichierDObjets(Butin butin)
        {
            var poids = new int[Raretes.Length];
            foreach (Rarete rarete in Raretes)
            {
                poids[(int)rarete] = butin.Poids(rarete);
            }
            return poids;
        }

        // Une ligne est meilleure que celle d'avant quand la part du commun y baisse strictement et que celle du légendaire
        // ne baisse pas. Les parts se comparent en produits croisés d'entiers, sans arrondi : a/sa < b/sb ⇔ a·sb < b·sa.
        // Rend la raison du refus, ou null.
        private static string? PasMeilleure(IReadOnlyList<int> avant, IReadOnlyList<int> apres)
        {
            long sommeAvant = Somme(avant);
            long sommeApres = Somme(apres);
            int commun = (int)Rarete.Commun;
            int legendaire = (int)Rarete.Legendaire;
            if ((long)apres[commun] * sommeAvant >= (long)avant[commun] * sommeApres)
            {
                return $"le commun y pèse {apres[commun]} sur {sommeApres}, contre {avant[commun]} sur {sommeAvant} avant : sa part doit baisser";
            }
            if ((long)apres[legendaire] * sommeAvant < (long)avant[legendaire] * sommeApres)
            {
                return $"le légendaire y pèse {apres[legendaire]} sur {sommeApres}, contre {avant[legendaire]} sur {sommeAvant} avant : sa part ne baisse pas";
            }
            return null;
        }

        private static long Somme(IReadOnlyList<int> poids)
        {
            long somme = 0;
            foreach (int p in poids)
            {
                somme += p;
            }
            return somme;
        }

        private static string Lister(IReadOnlyList<int> poids) => $"{poids[0]} / {poids[1]} / {poids[2]}";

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
            // Avant la première ligne `lieu`, les séries et le boss vont au lieu sans nom ; un fichier qui a des lieux le
            // refuse dès qu'il a une ligne.
            var sansNom = new LieuEnLecture(null, -1);
            var lieux = new List<LieuEnLecture>();
            LieuEnLecture enCours = sansNom;
            var lignesDesSalles = new Dictionary<string, int>();
            var lignesDesReglages = new Dictionary<string, int>();
            int gainParSalle = -1;
            int gainDuCuivre = -1;
            var prix = new[] { -1, -1, -1 };
            int garde = 0;
            var contraintes = new List<Contrainte>();
            var lignesDuButin = new List<LigneDuButin>();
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
                    case CleLieu:
                    {
                        if (lieux.Count == 0 && sansNom.PremiereLigne > 0)
                        {
                            throw new RunRefusee($"{sansNom.PremiereChose} vient avant le premier lieu, ligne {numero} : dans un fichier qui a des lieux, chaque {CleSerie}, chaque {CleBoss} et chaque {ClePremiere} suivent la ligne {CleLieu} de leur lieu", sansNom.PremiereLigne);
                        }
                        string[] mots = Mots(ligne);
                        if (mots.Length != 2)
                        {
                            throw new RunRefusee($"{CleLieu} attend un seul nom : « {CleLieu} <nom> »", numero);
                        }
                        if (!EstUnNom(mots[1]))
                        {
                            throw new RunRefusee($"le lieu « {mots[1]} » est mal écrit : des lettres, des chiffres, des tirets et des tirets bas", numero);
                        }
                        foreach (LieuEnLecture autre in lieux)
                        {
                            if (autre.Nom == mots[1])
                            {
                                throw new RunRefusee($"le lieu « {mots[1]} » est nommé deux fois, déjà à la ligne {autre.Ligne}", numero);
                            }
                        }
                        if (lieux.Count > 0)
                        {
                            SansSerie(enCours);
                        }
                        enCours = new LieuEnLecture(mots[1], numero);
                        lieux.Add(enCours);
                        break;
                    }
                    case CleSerie:
                    {
                        SerieDeRun serie = LireSerie(ligne, numero, enCours.Series.Count + 1, lignesDesSalles, sallesConnues);
                        enCours.Noter(numero, $"la série de la ligne {numero}");
                        enCours.Series.Add(serie);
                        break;
                    }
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
                        if (enCours.Nom == null && enCours.Boss != null)
                        {
                            // Le second boss du lieu sans nom n'est refusé qu'à la fin d'un fichier sans lieu : si une
                            // ligne `lieu` suit, la faute est d'avoir mis un boss avant elle.
                            if (enCours.SecondBoss == 0)
                            {
                                enCours.SecondBoss = numero;
                            }
                            break;
                        }
                        if (enCours.Nom != null && enCours.Boss != null)
                        {
                            throw new RunRefusee($"le lieu « {enCours.Nom} » a deux boss, déjà « {enCours.Boss} » à la ligne {enCours.LigneDuBoss} : un lieu mène à un seul boss", numero);
                        }
                        if (bossConnus != null && !Contient(bossConnus, mots[1]))
                        {
                            throw new RunRefusee($"le boss « {mots[1]} » est inconnu : le jeu connaît {string.Join(", ", bossConnus)}", numero);
                        }
                        enCours.Noter(numero, $"le boss « {mots[1]} »");
                        enCours.Boss = mots[1];
                        enCours.LigneDuBoss = numero;
                        break;
                    }
                    case ClePremiere:
                    {
                        string[] mots = Mots(ligne);
                        if (mots.Length != 2)
                        {
                            throw new RunRefusee($"{ClePremiere} attend un seul nom de salle : « {ClePremiere} <salle> »", numero);
                        }
                        if (!EstUnNom(mots[1]))
                        {
                            throw new RunRefusee($"la première salle « {mots[1]} » est mal écrite : des lettres, des chiffres, des tirets et des tirets bas", numero);
                        }
                        if (enCours.Premiere != null)
                        {
                            throw new RunRefusee($"la première salle est déclarée deux fois, déjà « {enCours.Premiere} » à la ligne {enCours.LigneDeLaPremiere} : une run s'ouvre sur une seule salle", numero);
                        }
                        enCours.Noter(numero, $"la première salle « {mots[1]} »");
                        enCours.Premiere = mots[1];
                        enCours.LigneDeLaPremiere = numero;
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
                    case CleContrainte:
                        contraintes.Add(LireContrainte(ligne, numero, contraintes));
                        break;
                    case CleButin:
                    {
                        LigneDuButin lue = LireLigneDuButin(ligne, numero, lignesDuButin.Count + 1);
                        if (lignesDuButin.Count > 0)
                        {
                            LigneDuButin precedente = lignesDuButin[lignesDuButin.Count - 1];
                            string? faute = PasMeilleure(precedente.Poids, lue.Poids);
                            if (faute != null)
                            {
                                throw new RunRefusee($"la ligne {CleButin} {lue.Contraintes} n'est pas meilleure que la ligne {CleButin} {precedente.Contraintes} ({Lister(precedente.Poids)}) : {faute}", numero);
                            }
                        }
                        lignesDuButin.Add(lue);
                        break;
                    }
                    default:
                        throw new RunRefusee($"la clé « {gauche[0]} » est inconnue : un fichier de run n'a que des lignes {CleLieu}, {CleSerie}, {ClePremiere}, {CleGain}, {ClePrix}, {CleBoss}, {CleGarde}, {CleContrainte} et {CleButin}", numero);
                }
            }

            if (!lu)
            {
                throw new RunRefusee("le fichier de run est vide : ni série ni réglage");
            }
            if (lieux.Count > 0)
            {
                SansSerie(enCours);
            }
            else if (sansNom.SecondBoss > 0)
            {
                throw new RunRefusee($"{CleBoss} est donné deux fois, déjà à la ligne {sansNom.LigneDuBoss}", sansNom.SecondBoss);
            }
            else if (sansNom.Series.Count == 0)
            {
                throw new RunRefusee($"aucune série : une run joue au moins une ligne {CleSerie}");
            }
            List<LieuEnLecture> enLecture = lieux.Count > 0 ? lieux : new List<LieuEnLecture> { sansNom };
            foreach (LieuEnLecture lieu in enLecture)
            {
                PremiereDeLaPremiereSerie(lieu);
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
            if (lignesDuButin.Count > 0 && contraintes.Count == 0)
            {
                throw new RunRefusee($"des lignes {CleButin} sans contrainte : le meilleur butin paie des contraintes prises, et le fichier n'en déclare aucune", lignesDuButin[0].Ligne);
            }
            var lus = new List<LieuDeRun>();
            foreach (LieuEnLecture lieu in enLecture)
            {
                lus.Add(new LieuDeRun(lieu.Nom, lieu.Series.ToArray(), lieu.Boss, lieu.Premiere, lieu.Ligne));
            }
            return new PlanDeRun(lus.ToArray(), gainParSalle, gainDuCuivre, prix, garde, contraintes.ToArray(), lignesDuButin.ToArray());
        }

        // Un lieu pendant la lecture : ses séries, son boss et sa ligne, et la première de ses lignes, que le lieu sans nom
        // donne au refus d'un fichier qui a des lieux.
        private sealed class LieuEnLecture
        {
            public string? Nom { get; }

            public int Ligne { get; }

            public List<SerieDeRun> Series { get; } = new List<SerieDeRun>();

            public string? Boss { get; set; }

            public int LigneDuBoss { get; set; }

            public string? Premiere { get; set; }

            public int LigneDeLaPremiere { get; set; }

            // La ligne d'un second boss du lieu sans nom ; 0 sans elle.
            public int SecondBoss { get; set; }

            public int PremiereLigne { get; private set; }

            public string PremiereChose { get; private set; } = "";

            public LieuEnLecture(string? nom, int ligne)
            {
                Nom = nom;
                Ligne = ligne;
            }

            public void Noter(int numero, string chose)
            {
                if (PremiereLigne == 0)
                {
                    PremiereLigne = numero;
                    PremiereChose = chose;
                }
            }
        }

        // Un lieu nommé joue au moins une série : le refus donne la ligne du lieu.
        private static void SansSerie(LieuEnLecture lieu)
        {
            if (lieu.Series.Count == 0)
            {
                throw new RunRefusee($"le lieu « {lieu.Nom} » n'a aucune série : un lieu joue au moins une ligne {CleSerie}", lieu.Ligne);
            }
        }

        // La première salle déclarée d'un lieu est l'une de sa première série, où qu'elle soit déclarée dans le lieu : le
        // refus donne la ligne de la déclaration.
        private static void PremiereDeLaPremiereSerie(LieuEnLecture lieu)
        {
            if (lieu.Premiere == null || lieu.Series.Count == 0)
            {
                return;
            }
            IReadOnlyList<string> salles = lieu.Series[0].Salles;
            if (!Contient(salles, lieu.Premiere))
            {
                string ou = lieu.Nom == null ? "" : $" du lieu « {lieu.Nom} »";
                throw new RunRefusee($"la première salle « {lieu.Premiere} » n'est pas de la première série{ou} ({string.Join(", ", salles)}) : une run s'ouvre dans sa première série", lieu.LigneDeLaPremiere);
            }
        }

        // « contrainte <nom> : <effet> <valeur> » : un nom qui ne revient pas, un seul effet, que nulle autre contrainte ne
        // porte, et une valeur qui change quelque chose sans sortir de ses bornes.
        private static Contrainte LireContrainte(string ligne, int numero, List<Contrainte> deja)
        {
            const string Forme = "« " + CleContrainte + " <nom> : <effet> <valeur> »";
            int deuxPoints = ligne.IndexOf(Separateur);
            if (deuxPoints < 0)
            {
                throw new RunRefusee($"la contrainte n'a pas de « {Separateur} » entre son nom et son effet : {Forme}", numero);
            }
            string[] gauche = Mots(ligne.Substring(0, deuxPoints));
            if (gauche.Length != 2)
            {
                throw new RunRefusee($"une contrainte a un seul nom avant « {Separateur} » : {Forme}", numero);
            }
            string nom = gauche[1];
            if (!EstUnNom(nom))
            {
                throw new RunRefusee($"la contrainte « {nom} » est mal écrite : des lettres, des chiffres, des tirets et des tirets bas", numero);
            }
            foreach (Contrainte autre in deja)
            {
                if (autre.Nom == nom)
                {
                    throw new RunRefusee($"la contrainte « {nom} » est déclarée deux fois, déjà à la ligne {autre.Ligne}", numero);
                }
            }
            string[] droite = Mots(ligne.Substring(deuxPoints + 1));
            if (droite.Length != 2)
            {
                throw new RunRefusee($"la contrainte « {nom} » a un seul effet chiffré : {Forme}", numero);
            }
            if (!Contrainte.LireLEffet(droite[0], out EffetDeContrainte effet))
            {
                throw new RunRefusee($"l'effet « {droite[0]} » de la contrainte « {nom} » est inconnu : {string.Join(", ", Contrainte.Effets)}", numero);
            }
            string dequoi = $"la valeur de la contrainte « {nom} »";
            decimal valeur = Contrainte.EstUnFacteur(effet) ? LireFacteur(droite[1], dequoi, numero) : LireEntier(droite[1], dequoi, numero);
            // Une valeur sans effet laisse la run telle quelle ; une valeur hors bornes la rendrait plus facile ou absurde.
            bool sansEffet;
            string? bornes;
            switch (effet)
            {
                case EffetDeContrainte.VieDesEnnemis:
                    sansEffet = valeur == 1m;
                    bornes = valeur < 1m ? "un facteur plus grand que 1" : null;
                    break;
                case EffetDeContrainte.DegatsRecus:
                    sansEffet = valeur == 0m;
                    bornes = valeur < 0m ? "des points entiers, au moins 1" : null;
                    break;
                case EffetDeContrainte.SoinDeLaHalte:
                    sansEffet = false;
                    bornes = valeur < 0m ? "des points entiers, positif ou nul" : null;
                    break;
                default:
                    sansEffet = valeur == 1m;
                    bornes = valeur <= 0m || valeur > 1m ? "un facteur entre 0 et 1, exclus" : null;
                    break;
            }
            if (sansEffet)
            {
                throw new RunRefusee($"la contrainte « {nom} » ne change rien : {Contrainte.NomDeLEffet(effet)} {droite[1]} laisse la run telle quelle", numero);
            }
            if (bornes != null)
            {
                throw new RunRefusee($"{dequoi} vaut {droite[1]} : {Contrainte.NomDeLEffet(effet)} attend {bornes}", numero);
            }
            foreach (Contrainte autre in deja)
            {
                if (autre.Effet == effet)
                {
                    throw new RunRefusee($"l'effet {Contrainte.NomDeLEffet(effet)} de la contrainte « {nom} » est déjà porté par « {autre.Nom} », ligne {autre.Ligne} : un effet n'a qu'une contrainte", numero);
                }
            }
            return new Contrainte(nom, effet, valeur, numero);
        }

        // « butin <n> : <rareté> <poids> … » : n est le rang de la ligne parmi les lignes de butin, et chaque rareté a son
        // poids, une seule fois, dans l'ordre qu'on veut.
        private static LigneDuButin LireLigneDuButin(string ligne, int numero, int attendu)
        {
            const string Forme = "« " + CleButin + " <contraintes> : commun <poids> rare <poids> legendaire <poids> »";
            int deuxPoints = ligne.IndexOf(Separateur);
            if (deuxPoints < 0)
            {
                throw new RunRefusee($"la ligne {CleButin} n'a pas de « {Separateur} » entre son nombre de contraintes et ses poids : {Forme}", numero);
            }
            string[] gauche = Mots(ligne.Substring(0, deuxPoints));
            if (gauche.Length != 2)
            {
                throw new RunRefusee($"la ligne {CleButin} attend un seul nombre avant « {Separateur} », celui des contraintes prises : {Forme}", numero);
            }
            int contraintes = LireEntier(gauche[1], $"le nombre de contraintes de la ligne {CleButin}", numero);
            if (contraintes != attendu)
            {
                throw new RunRefusee($"la ligne {CleButin} {contraintes} vient où la ligne {CleButin} {attendu} est attendue : les lignes du butin se suivent depuis 1", numero);
            }
            string[] droite = Mots(ligne.Substring(deuxPoints + 1));
            if (droite.Length % 2 != 0)
            {
                throw new RunRefusee($"la ligne {CleButin} {contraintes} donne une rareté et son poids par paire : {Forme}", numero);
            }
            var poids = new[] { -1, -1, -1 };
            for (int i = 0; i < droite.Length; i += 2)
            {
                int rarete = IndiceDeLaRarete(droite[i]);
                if (rarete < 0)
                {
                    throw new RunRefusee($"la rareté « {droite[i]} » de la ligne {CleButin} {contraintes} est inconnue : {NomsDesRaretes()}", numero);
                }
                if (poids[rarete] >= 0)
                {
                    throw new RunRefusee($"la ligne {CleButin} {contraintes} donne le poids {droite[i]} deux fois", numero);
                }
                poids[rarete] = LirePositifOuNul(droite[i + 1], $"le poids {droite[i]} de la ligne {CleButin} {contraintes}", numero);
            }
            foreach (Rarete rarete in Raretes)
            {
                if (poids[(int)rarete] < 0)
                {
                    throw new RunRefusee($"le poids {Butin.Nom(rarete)} de la ligne {CleButin} {contraintes} manque : chaque rareté a le sien", numero);
                }
            }
            if (Somme(poids) == 0)
            {
                throw new RunRefusee($"les poids de la ligne {CleButin} {contraintes} sont tous nuls : aucun objet ne pourrait être tiré", numero);
            }
            return new LigneDuButin(contraintes, poids, numero);
        }

        // Un facteur décimal écrit avec un point, signe moins compris : le domaine se juge ensuite.
        private static decimal LireFacteur(string mot, string dequoi, int numero)
        {
            if (!Facteur.IsMatch(mot) || !decimal.TryParse(mot, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal valeur))
            {
                throw new RunRefusee($"{dequoi} : « {mot} » n'est pas un nombre, écrit avec un point comme 1.5", numero);
            }
            return valeur;
        }

        // « serie <salles jouées> : <salle> … », de rang `rang` dans son lieu ; une salle n'est nommée qu'une fois dans tout
        // le fichier, lieux confondus.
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

        // Un nom du fichier de run (un lieu, une salle, le boss, une contrainte) : des lettres, des chiffres, des tirets et des
        // tirets bas, au moins un. L'état du joueur juge les noms de contrainte par la même règle.
        internal static bool EstUnNom(string mot)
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
