using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Larsen.Coeur.Releve
{
    /// <summary>
    /// Le relevé du boss : un fichier de boss, le combat joué de bout en bout par le joueur simulé du cœur, puis son
    /// récit imprimé tel que le cœur l'écrit (phases entrées, annonces, frappes, renvois, pauses, parts vidées,
    /// sections demandées, chute). Deux lancers du même fichier impriment le même combat. Le relevé ne calcule rien :
    /// l'en-tête reprend le plan, le récit vient du cœur, et les fautes du combat sont celles de l'épreuve du cœur.
    ///
    /// Usage : dotnet run --project coeur/Larsen.Coeur.Releve -- boss [boss [temps par mesure]]
    ///   boss             un fichier de boss ; par défaut boss/essai.txt du dossier coeur/
    ///   temps par mesure un entier d'au moins 1 ; par défaut 4
    ///
    /// Codes de sortie :
    ///   0  le combat est joué et l'épreuve ne relève aucune faute
    ///   1  l'épreuve relève au moins une faute (elles sont listées)
    ///   2  le fichier est refusé, un argument est illisible ou de trop, le boss ne tombe pas, ou le dossier coeur/ est introuvable
    /// </summary>
    public static class ReleveDuBoss
    {
        public const string Commande = "boss";

        private const string BossParDefaut = "boss/essai.txt";
        private const int TempsParMesureParDefaut = 4;

        public const string Usage =
            "usage : dotnet run --project coeur/Larsen.Coeur.Releve -- boss [boss [temps par mesure]]\n" +
            "  boss             fichier de boss (par défaut " + BossParDefaut + " du dossier coeur/)\n" +
            "  temps par mesure entier d'au moins 1 (par défaut 4)";

        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        /// <summary>Imprime le relevé du boss que désignent <paramref name="args"/> (sans le mot « boss ») ; <paramref name="dossierDuCoeur"/> donne le fichier par défaut.</summary>
        public static int Executer(IReadOnlyList<string> args, string? dossierDuCoeur, TextWriter sortie, TextWriter erreurs)
        {
            if (args.Count > 2)
            {
                return Refuser(erreurs, $"trop d'arguments : {args.Count} donnés, deux au plus");
            }

            int tempsParMesure = TempsParMesureParDefaut;
            if (args.Count > 1 &&
                (!int.TryParse(args[1], NumberStyles.None, Invariante, out tempsParMesure) || tempsParMesure < 1))
            {
                return Refuser(erreurs, $"temps par mesure illisible : « {args[1]} » n'est pas un entier d'au moins 1");
            }

            if (args.Count < 1 && dossierDuCoeur == null)
            {
                erreurs.WriteLine("fichier par défaut introuvable : le dossier coeur/ n'a pas été retrouvé");
                return 2;
            }
            string cheminDuBoss = args.Count > 0 ? args[0] : Path.Combine(dossierDuCoeur!, BossParDefaut);

            PlanDuBoss plan;
            RecitDuBoss recit;
            try
            {
                plan = PlanDuBoss.LireFichier(cheminDuBoss);
                recit = JoueurDuBoss.Jouer(plan, tempsParMesure);
            }
            catch (BossRefuse refus)
            {
                erreurs.WriteLine(refus.Message);
                return 2;
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
            {
                erreurs.WriteLine($"combat impossible : {e.Message}");
                return 2;
            }

            IReadOnlyList<string> fautes = EpreuveDuBoss.Verifier(plan, recit);

            ImprimerLEnTete(sortie, cheminDuBoss, tempsParMesure, plan);
            sortie.WriteLine();
            foreach (string ligne in recit.Lignes())
            {
                sortie.WriteLine(ligne);
            }
            sortie.WriteLine();
            if (fautes.Count == 0)
            {
                sortie.WriteLine("aucune faute");
                return 0;
            }
            sortie.WriteLine($"{fautes.Count.ToString(Invariante)} faute(s) :");
            foreach (string faute in fautes)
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

        private static void ImprimerLEnTete(TextWriter sortie, string cheminDuBoss, int tempsParMesure, PlanDuBoss plan)
        {
            sortie.WriteLine($"boss : {cheminDuBoss}");
            sortie.WriteLine($"temps par mesure : {tempsParMesure.ToString(Invariante)}");
            foreach (AttaqueDuBoss attaque in plan.Attaques)
            {
                sortie.WriteLine($"attaque {attaque.Nom} : annoncée {attaque.Annonce.ToString(Invariante)} temps avant sa frappe");
            }
            sortie.WriteLine($"renvoi : {plan.Renvoi.ToString(Invariante)} points");
            sortie.WriteLine($"étourdissement : {plan.Etourdissement.ToString(Invariante)} temps");
            for (int i = 0; i < plan.Phases.Count; i++)
            {
                PhaseDuBoss phase = plan.Phases[i];
                sortie.WriteLine(
                    $"phase {(i + 1).ToString(Invariante)}, {phase.Section} : {phase.Vie.ToString(Invariante)} points, " +
                    $"cycle de {phase.Cycle.ToString(Invariante)} temps, " +
                    string.Join(" ", phase.Coups.Select(c => c.ToString())));
            }
            sortie.WriteLine($"vie totale : {plan.VieTotale.ToString(Invariante)} points");
        }
    }
}
