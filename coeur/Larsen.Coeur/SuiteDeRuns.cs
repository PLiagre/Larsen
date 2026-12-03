using System;
using System.Collections.Generic;
using System.Globalization;

namespace Larsen.Coeur
{
    /// <summary>Une run d'une suite : son rang, compté à partir de 1, sa graine, et son récit.</summary>
    public sealed class RunDeLaSuite
    {
        public int Numero { get; }

        public ulong Graine { get; }

        public RecitDeRun Recit { get; }

        public RunDeLaSuite(int numero, ulong graine, RecitDeRun recit)
        {
            Numero = numero;
            Graine = graine;
            Recit = recit ?? throw new ArgumentNullException(nameof(recit));
        }
    }

    /// <summary>
    /// Une suite de runs jouées par un joueur simulé qui peut tomber : la première part de l'état de départ du butin,
    /// chacune garde sans choix et passe à la suivante l'état qu'elle laisse. Chaque run se joue sur une graine tirée
    /// de la graine de la suite, avec le joueur de graine complémentaire. L'épreuve de la suite compte les fautes de
    /// chaque run (<see cref="EpreuveDeLaRun"/>), puis celles de la suite : une première run qui ne part pas du départ
    /// du butin, un répertoire qui perd un objet, un objet dressé à un étal inconnu à la run suivante, un répertoire qui
    /// gagne un objet qu'aucun étal de la run d'avant n'a dressé, une run qui ne
    /// part pas avec ce que la précédente a gardé, une suite où aucun objet n'a été donné. Même graine, même suite.
    /// </summary>
    public sealed class SuiteDeRuns
    {
        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        /// <summary>Les runs d'une suite quand on ne dit pas combien.</summary>
        public const int RunsParDefaut = 10;

        /// <summary>
        /// La chute du joueur simulé quand on ne la dit pas : une fois sur huit par salle et face au boss. Une run sur cinq
        /// environ va au bout : dix runs comptent des chutes, des victoires et des haltes où l'étal fait rencontrer.
        /// </summary>
        public const int ChuteParDefaut = 8;

        public PlanDeRun Plan { get; }

        public Butin Butin { get; }

        public ulong Graine { get; }

        public IReadOnlyList<RunDeLaSuite> Runs { get; }

        /// <summary>Le rang de la première run qui finit en connaissant tout le butin ; -1 si aucune.</summary>
        public int RunDuRepertoireComplet { get; }

        /// <summary>L'état que la dernière run laisse.</summary>
        public EtatDuJoueur EtatFinal { get; }

        /// <summary>Les fautes de la suite, chacune précédée de sa run quand une run est en cause.</summary>
        public IReadOnlyList<string> Fautes { get; }

        /// <summary>Vrai si au moins une run a été jouée et qu'aucune faute n'est relevée.</summary>
        public bool Accepte => Runs.Count > 0 && Fautes.Count == 0;

        private SuiteDeRuns(PlanDeRun plan, Butin butin, ulong graine, IReadOnlyList<RunDeLaSuite> runs, EtatDuJoueur etatFinal)
        {
            Plan = plan;
            Butin = butin;
            Graine = graine;
            Runs = runs;
            EtatFinal = etatFinal;
            RunDuRepertoireComplet = RepertoireComplet(butin, runs);
            Fautes = Verifier(plan, butin, runs);
        }

        /// <summary>
        /// Joue <paramref name="runs"/> runs de suite à partir de la graine <paramref name="graine"/>, par un joueur qui
        /// tombe une fois sur <paramref name="chuteSur"/> dans chaque salle et face au boss (0 : jamais).
        /// </summary>
        public static SuiteDeRuns Jouer(PlanDeRun plan, Butin butin, ulong graine, int runs, int chuteSur)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }
            if (butin == null)
            {
                throw new ArgumentNullException(nameof(butin));
            }
            if (runs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(runs), runs, "un nombre de runs est positif ou nul");
            }
            var graines = new GenerateurAGraine(graine);
            EtatDuJoueur etat = EtatDuJoueur.Depart(butin);
            var jouees = new List<RunDeLaSuite>();
            for (int i = 1; i <= runs; i++)
            {
                ulong graineDeLaRun = graines.Suivant();
                var run = new Run(plan, butin, graineDeLaRun, etat);
                new JoueurDeRun(~graineDeLaRun, chuteSur).Jouer(run);
                jouees.Add(new RunDeLaSuite(i, graineDeLaRun, run.Recit));
                etat = run.EtatSuivant;
            }
            return new SuiteDeRuns(plan, butin, graine, jouees, etat);
        }

        /// <summary>Les fautes de la suite <paramref name="runs"/> contre le plan et le butin ; aucune pour une suite juste.</summary>
        public static IReadOnlyList<string> Verifier(PlanDeRun plan, Butin butin, IReadOnlyList<RunDeLaSuite> runs)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }
            if (butin == null)
            {
                throw new ArgumentNullException(nameof(butin));
            }
            if (runs == null)
            {
                throw new ArgumentNullException(nameof(runs));
            }
            var fautes = new List<string>();
            int donnes = 0;
            for (int k = 0; k < runs.Count; k++)
            {
                RecitDeRun recit = runs[k].Recit;
                string nom = $"run {runs[k].Numero.ToString(Invariante)}";
                foreach (string faute in EpreuveDeLaRun.Verifier(plan, butin, recit))
                {
                    fautes.Add($"{nom} : {faute}");
                }
                foreach (SalleJouee salle in recit.Salles)
                {
                    donnes += salle.Donne == null ? 0 : 1;
                }
                if (recit.Repertoire == null)
                {
                    fautes.Add($"{nom} : le récit ne dit pas le répertoire de son départ");
                    continue;
                }
                if (k == 0)
                {
                    if (!MemesNoms(recit.Repertoire, butin.Depart) || recit.GardesAuDepart.Count > 0)
                    {
                        fautes.Add($"{nom} : la première run ne part pas du départ du butin ({butin.Depart.Count.ToString(Invariante)} objets connus, rien de gardé)");
                    }
                    continue;
                }
                RecitDeRun avant = runs[k - 1].Recit;
                if (avant.Repertoire == null)
                {
                    continue;
                }
                HashSet<string> connus = NomsDe(recit.Repertoire);
                foreach (Objet objet in avant.Repertoire)
                {
                    if (!connus.Contains(objet.Nom))
                    {
                        fautes.Add($"{nom} : le répertoire perd {objet.Nom}, connu à la run d'avant");
                    }
                }
                // Le répertoire d'une run est exactement celui de la précédente plus ce que ses étals ont dressé.
                HashSet<string> attendus = NomsDe(avant.Repertoire);
                var dresses = new List<string>();
                foreach (HalteJouee halte in avant.Haltes)
                {
                    foreach (ObjetDEtal objet in halte.Etal)
                    {
                        attendus.Add(objet.Objet.Nom);
                        if (!connus.Contains(objet.Objet.Nom) && !dresses.Contains(objet.Objet.Nom))
                        {
                            dresses.Add(objet.Objet.Nom);
                            fautes.Add($"{nom} : {objet.Objet.Nom}, dressé à un étal de la run d'avant, n'est pas connu");
                        }
                    }
                }
                foreach (Objet objet in recit.Repertoire)
                {
                    if (!attendus.Contains(objet.Nom))
                    {
                        fautes.Add($"{nom} : le répertoire gagne {objet.Nom}, que la run d'avant ne connaissait pas et n'a dressé à aucun étal");
                    }
                }
                if (!MemesNoms(recit.GardesAuDepart, avant.Gardes))
                {
                    fautes.Add($"{nom} : elle part en portant {Lister(recit.GardesAuDepart)} ; la run d'avant a gardé {Lister(avant.Gardes)}");
                }
            }
            if (runs.Count > 0 && donnes == 0)
            {
                fautes.Add("aucun objet n'a été donné de toute la suite : elle ne prouve rien");
            }
            return fautes;
        }

        // La première run qui finit en connaissant tout le butin : son répertoire au départ plus ses rencontres.
        private static int RepertoireComplet(Butin butin, IReadOnlyList<RunDeLaSuite> runs)
        {
            foreach (RunDeLaSuite run in runs)
            {
                HashSet<string> connus = run.Recit.Repertoire == null ? NomsDe(butin.Objets) : NomsDe(run.Recit.Repertoire);
                foreach (Objet objet in run.Recit.Rencontres)
                {
                    connus.Add(objet.Nom);
                }
                bool complet = true;
                foreach (Objet objet in butin.Objets)
                {
                    complet &= connus.Contains(objet.Nom);
                }
                if (complet)
                {
                    return run.Numero;
                }
            }
            return -1;
        }

        // Les objets se comparent par leur nom, unique dans un butin : une suite peut venir d'une autre lecture du fichier.
        private static HashSet<string> NomsDe(IReadOnlyList<Objet> objets)
        {
            var noms = new HashSet<string>();
            foreach (Objet objet in objets)
            {
                noms.Add(objet.Nom);
            }
            return noms;
        }

        private static bool MemesNoms(IReadOnlyList<Objet> a, IReadOnlyList<Objet> b) => NomsDe(a).SetEquals(NomsDe(b)) && a.Count == b.Count;

        private static string Lister(IReadOnlyList<Objet> objets)
        {
            if (objets.Count == 0)
            {
                return "rien";
            }
            var noms = new string[objets.Count];
            for (int i = 0; i < objets.Count; i++)
            {
                noms[i] = objets[i].Nom;
            }
            return string.Join(", ", noms);
        }
    }
}
