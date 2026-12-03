using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Larsen.Coeur.Releve
{
    /// <summary>
    /// Le relevé d'une run : un fichier de run et un fichier d'objets lus, la run jouée de bout en bout par le
    /// joueur simulé du cœur sur la graine de la run, puis son récit imprimé tel que le cœur l'écrit (séries, salles,
    /// promesses, ce qui est donné, cuivre, bourse, portes, haltes et leur étal, achats, reprises, la halte d'avant
    /// le boss quand le fichier de run en a un, le boss et son issue, fin). Le joueur simulé bat toujours le boss.
    /// Quand le fichier de run nomme ses lieux, la run se joue dans celui qu'on choisit, l'en-tête le nomme et ses
    /// séries, ses haltes et son boss sont ceux de ce lieu.
    /// Deux lancers de la même graine impriment la même run. Le relevé ne calcule rien : l'en-tête reprend le plan,
    /// le récit vient du cœur, et les fautes de la run sont celles de l'épreuve du cœur.
    ///
    /// Usage : dotnet run --project coeur/Larsen.Coeur.Releve -- run [run [objets [graine [lieu]]]]
    ///   run      un fichier de run ; par défaut runs/essai.txt du dossier coeur/
    ///   objets   un fichier d'objets ; par défaut objets/essai.txt du dossier coeur/
    ///   graine   un entier sans signe sur 64 bits ; par défaut 1
    ///   lieu     un lieu du fichier de run ; par défaut le premier
    ///
    /// Codes de sortie :
    ///   0  la run est jouée et l'épreuve ne relève aucune faute
    ///   1  l'épreuve relève au moins une faute (elles sont listées)
    ///   2  un fichier est refusé, un argument est illisible ou de trop, le lieu n'est pas déclaré par le fichier de
    ///      run, ou le dossier coeur/ est introuvable
    /// </summary>
    public static class ReleveDeLaRun
    {
        public const string Commande = "run";

        private const string RunParDefaut = "runs/essai.txt";
        private const string ObjetsParDefaut = "objets/essai.txt";
        private const ulong GraineParDefaut = 1;

        public const string Usage =
            "usage : dotnet run --project coeur/Larsen.Coeur.Releve -- run [run [objets [graine [lieu]]]]\n" +
            "  run      fichier de run (par défaut " + RunParDefaut + " du dossier coeur/)\n" +
            "  objets   fichier d'objets (par défaut " + ObjetsParDefaut + " du dossier coeur/)\n" +
            "  graine   entier sans signe sur 64 bits (par défaut 1)\n" +
            "  lieu     un lieu du fichier de run (par défaut le premier)";

        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        private static readonly Rarete[] Raretes = { Rarete.Commun, Rarete.Rare, Rarete.Legendaire };

        /// <summary>Imprime le relevé de la run que désignent <paramref name="args"/> (sans le mot « run ») ; <paramref name="dossierDuCoeur"/> donne les fichiers par défaut.</summary>
        public static int Executer(IReadOnlyList<string> args, string? dossierDuCoeur, TextWriter sortie, TextWriter erreurs)
        {
            if (args.Count > 4)
            {
                return Refuser(erreurs, $"trop d'arguments : {args.Count} donnés, quatre au plus");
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

            string? lieu = args.Count > 3 ? args[3] : null;
            if (lieu != null && plan.TrouverLeLieu(lieu) == null)
            {
                string declares = plan.ALieux
                    ? "le fichier de run déclare " + string.Join(", ", plan.Lieux.Select(l => l.Nom))
                    : "le fichier de run ne déclare aucun lieu";
                return Refuser(erreurs, $"lieu inconnu : « {lieu} » ; {declares}");
            }

            RecitDeRun recit = JoueurDeRun.Jouer(plan, butin, graine, EtatDuJoueur.Depart(butin).ChoisirLeLieu(lieu));
            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(plan, butin, recit);

            ImprimerLEnTete(sortie, cheminDeLaRun, cheminDesObjets, graine, plan, lieu);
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

        private static void ImprimerLEnTete(TextWriter sortie, string cheminDeLaRun, string cheminDesObjets, ulong graine, PlanDeRun plan, string? nomDuLieu)
        {
            sortie.WriteLine($"run : {cheminDeLaRun}");
            sortie.WriteLine($"objets : {cheminDesObjets}");
            sortie.WriteLine($"graine : {graine.ToString(Invariante)}");
            LieuDeRun lieu = plan.TrouverLeLieu(nomDuLieu)!;
            if (plan.ALieux)
            {
                sortie.WriteLine($"lieu : {lieu.Nom}");
            }
            for (int i = 0; i < lieu.Series.Count; i++)
            {
                SerieDeRun serie = lieu.Series[i];
                sortie.WriteLine(
                    $"série {(i + 1).ToString(Invariante)} : {serie.SallesJouees.ToString(Invariante)} salle(s) jouée(s) " +
                    $"sur {serie.Salles.Count.ToString(Invariante)} listée(s)");
            }
            sortie.WriteLine($"haltes : {lieu.Haltes.ToString(Invariante)}");
            sortie.WriteLine($"boss : {lieu.Boss ?? "aucun"}");
            sortie.WriteLine($"gain par salle : {plan.GainParSalle.ToString(Invariante)}");
            sortie.WriteLine($"gain du cuivre : {plan.GainDuCuivre.ToString(Invariante)}");
            sortie.WriteLine("prix : " + string.Join(", ", Raretes.Select(r => $"{Butin.Nom(r)} {plan.Prix(r).ToString(Invariante)}")));
        }
    }
}
