using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Larsen.Coeur.Releve
{
    /// <summary>
    /// Le relevé d'une suite de runs : un fichier de run et un fichier d'objets lus, puis dix runs jouées de suite par
    /// le joueur simulé du cœur, qui peut tomber ; chaque run part de l'état que la précédente laisse (répertoire des
    /// objets connus, objets gardés). Pour chaque run, le relevé imprime sa graine, son répertoire, ce qu'elle porte au
    /// départ, ses victoires, ses contraintes et ses poids, son récit tel que le cœur l'écrit, ce qu'elle rencontre, sa fin
    /// et ce qu'elle garde ; puis le bilan de la suite. Quand le fichier de run nomme ses lieux, chaque run dit son
    /// lieu en tête de son récit et le bilan compte les runs par lieu ; une suite où un lieu n'a porté aucune run
    /// échoue, par l'épreuve de la suite. Quand le fichier de run déclare des contraintes, une suite où aucune
    /// run n'en a porté ne prouve rien et échoue. Deux lancers de la même graine impriment la même suite. Le relevé ne calcule rien : l'en-tête reprend le
    /// plan et le butin, les récits viennent du cœur, et les fautes sont celles de l'épreuve de la suite.
    ///
    /// Usage : dotnet run --project coeur/Larsen.Coeur.Releve -- suite [run [objets [graine]]]
    ///   run      un fichier de run ; par défaut runs/essai.txt du dossier coeur/
    ///   objets   un fichier d'objets ; par défaut objets/essai.txt du dossier coeur/
    ///   graine   un entier sans signe sur 64 bits, la graine de la suite ; par défaut 1
    ///
    /// Codes de sortie :
    ///   0  la suite est jouée et l'épreuve ne relève aucune faute
    ///   1  l'épreuve relève au moins une faute (elles sont listées), aucune run n'a été jouée, ou aucune run n'a porté
    ///      de contrainte alors que le fichier de run en déclare
    ///   2  un fichier est refusé, un argument est illisible ou de trop, ou le dossier coeur/ est introuvable
    /// </summary>
    public static class ReleveDeLaSuite
    {
        public const string Commande = "suite";

        private const string RunParDefaut = "runs/essai.txt";
        private const string ObjetsParDefaut = "objets/essai.txt";
        private const ulong GraineParDefaut = 1;

        public const string Usage =
            "usage : dotnet run --project coeur/Larsen.Coeur.Releve -- suite [run [objets [graine]]]\n" +
            "  run      fichier de run (par défaut " + RunParDefaut + " du dossier coeur/)\n" +
            "  objets   fichier d'objets (par défaut " + ObjetsParDefaut + " du dossier coeur/)\n" +
            "  graine   entier sans signe sur 64 bits, graine de la suite (par défaut 1)";

        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        /// <summary>Imprime le relevé de la suite que désignent <paramref name="args"/> (sans le mot « suite ») ; <paramref name="dossierDuCoeur"/> donne les fichiers par défaut.</summary>
        public static int Executer(IReadOnlyList<string> args, string? dossierDuCoeur, TextWriter sortie, TextWriter erreurs)
        {
            if (args.Count > 3)
            {
                return Refuser(erreurs, $"trop d'arguments : {args.Count} donnés, trois au plus");
            }

            ulong graine = GraineParDefaut;
            if (args.Count > 2 && !ulong.TryParse(args[2], NumberStyles.None, Invariante, out graine))
            {
                return Refuser(erreurs, $"graine illisible : « {args[2]} » n'est pas un entier sans signe sur 64 bits");
            }

            if (args.Count < 2 && dossierDuCoeur == null)
            {
                erreurs.WriteLine("fichier par défaut introuvable : le dossier coeur/ n'a pas été retrouvé");
                return 2;
            }
            string cheminDeLaRun = args.Count > 0 ? args[0] : Path.Combine(dossierDuCoeur!, RunParDefaut);
            string cheminDesObjets = args.Count > 1 ? args[1] : Path.Combine(dossierDuCoeur!, ObjetsParDefaut);

            PlanDeRun plan;
            Butin butin;
            try
            {
                plan = PlanDeRun.LireFichier(cheminDeLaRun);
                butin = Butin.LireFichier(cheminDesObjets);
            }
            catch (RunRefusee refus)
            {
                erreurs.WriteLine(refus.Message);
                return 2;
            }
            catch (ButinRefuse refus)
            {
                erreurs.WriteLine(refus.Message);
                return 2;
            }

            SuiteDeRuns suite = SuiteDeRuns.Jouer(plan, butin, graine, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);

            ImprimerLEnTete(sortie, cheminDeLaRun, cheminDesObjets, graine, plan, butin, suite);
            sortie.WriteLine();
            foreach (RunDeLaSuite run in suite.Runs)
            {
                ImprimerLaRun(sortie, run, butin);
                sortie.WriteLine();
            }

            sortie.WriteLine($"connus à la fin : {suite.EtatFinal.Repertoire.Count.ToString(Invariante)} sur {butin.Objets.Count.ToString(Invariante)}");
            sortie.WriteLine($"répertoire complet à la run : {suite.RunDuRepertoireComplet.ToString(Invariante)}");
            sortie.WriteLine($"victoires à la fin : {suite.EtatFinal.Victoires.ToString(Invariante)}");
            sortie.WriteLine($"runs sous contrainte : {suite.RunsSousContrainte.ToString(Invariante)} sur {suite.Runs.Count.ToString(Invariante)}");
            if (plan.ALieux)
            {
                sortie.WriteLine("runs par lieu : " + string.Join(", ", plan.Lieux.Select(l => $"{l.Nom} {suite.RunsDuLieu(l.Nom).ToString(Invariante)}")));
            }
            sortie.WriteLine();
            bool sansContrainte = plan.Contraintes.Count > 0 && suite.RunsSousContrainte == 0;
            if (suite.Accepte && !sansContrainte)
            {
                sortie.WriteLine("aucune faute");
                return 0;
            }
            if (suite.Accepte)
            {
                sortie.WriteLine($"aucune run n'a porté de contrainte, alors que le fichier en déclare {plan.Contraintes.Count.ToString(Invariante)} : la suite ne prouve rien");
                return 1;
            }
            if (suite.Fautes.Count == 0)
            {
                sortie.WriteLine("aucune run jouée : la suite ne prouve rien");
                return 1;
            }
            sortie.WriteLine($"{suite.Fautes.Count.ToString(Invariante)} faute(s) :");
            foreach (string faute in suite.Fautes)
            {
                sortie.WriteLine(faute);
            }
            return 1;
        }

        private static int Refuser(TextWriter erreurs, string message)
        {
            erreurs.WriteLine(message);
            erreurs.WriteLine(Usage);
            return 2;
        }

        private static void ImprimerLEnTete(TextWriter sortie, string cheminDeLaRun, string cheminDesObjets, ulong graine, PlanDeRun plan, Butin butin, SuiteDeRuns suite)
        {
            sortie.WriteLine($"suite : {cheminDeLaRun}");
            sortie.WriteLine($"objets : {cheminDesObjets}");
            sortie.WriteLine($"graine de la suite : {graine.ToString(Invariante)}");
            sortie.WriteLine($"runs : {suite.Runs.Count.ToString(Invariante)}");
            sortie.WriteLine($"chute du joueur simulé : une fois sur {SuiteDeRuns.ChuteParDefaut.ToString(Invariante)} par salle et face au boss");
            sortie.WriteLine($"objets gardés à la fin d'une run : {plan.Garde.ToString(Invariante)}");
            sortie.WriteLine($"connus au départ : {butin.Depart.Count.ToString(Invariante)} sur {butin.Objets.Count.ToString(Invariante)}");
        }

        private static void ImprimerLaRun(TextWriter sortie, RunDeLaSuite run, Butin butin)
        {
            RecitDeRun recit = run.Recit;
            int connus = recit.Repertoire == null ? butin.Objets.Count : recit.Repertoire.Count;
            sortie.WriteLine($"run {run.Numero.ToString(Invariante)} (graine {run.Graine.ToString(Invariante)})");
            // Une seule ligne pour le départ : le récit qui suit redit l'objet gardé quand il y en a un.
            sortie.WriteLine($"  répertoire : {connus.ToString(Invariante)} sur {butin.Objets.Count.ToString(Invariante)} ; porté au départ : {Noms(recit.GardesAuDepart)}");
            IReadOnlyList<int> poids = recit.Poids ?? new[] { butin.Poids(Rarete.Commun), butin.Poids(Rarete.Rare), butin.Poids(Rarete.Legendaire) };
            string contraintes = recit.Contraintes.Count == 0 ? "aucune" : string.Join(", ", recit.Contraintes);
            sortie.WriteLine($"  victoires : {recit.VictoiresAuDepart.ToString(Invariante)} ; contraintes : {contraintes} ; poids : {string.Join(" / ", poids)}");
            foreach (string ligne in recit.Lignes())
            {
                sortie.WriteLine("  " + ligne);
            }
            sortie.WriteLine($"  rencontrés : {Noms(recit.Rencontres)}");
            sortie.WriteLine($"  fin : {Fin(recit)}");
            sortie.WriteLine($"  gardé : {Noms(recit.Gardes)}");
        }

        private static string Fin(RecitDeRun recit)
        {
            if (recit.Fin == FinDeRun.Finie)
            {
                return recit.Boss != null ? "boss vaincu" : "run finie";
            }
            if (recit.Fin == FinDeRun.Morte)
            {
                // La salle où le héros tombe suit les salles nettoyées du récit.
                return recit.SalleDeLaMort != null
                    ? $"tombé en salle {(recit.Salles.Count + 1).ToString(Invariante)}, {recit.SalleDeLaMort}"
                    : $"tombé face au boss {recit.Boss}";
            }
            return recit.Boss != null ? "au boss" : "en cours";
        }

        private static string Noms(IReadOnlyList<Objet> objets) =>
            objets.Count == 0 ? "rien" : string.Join(", ", objets.Select(o => o.Nom));
    }
}
