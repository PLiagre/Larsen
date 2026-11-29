using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Larsen.Coeur.Releve
{
    /// <summary>
    /// Le relevé d'une salle : vague par vague, ce qui la fait partir, ses ennemis, et le temps du morceau
    /// où elle part au plus tard (si aucun ennemi ne tombe), avec son instant sur la carte des temps. La
    /// salle s'ouvre au premier temps de la carte. Il ne calcule rien d'autre que ce que le cœur dit.
    ///
    /// Usage : dotnet run --project coeur/Larsen.Coeur.Releve -- salle [salle [carte]]
    ///   salle  un fichier de salle ; par défaut salles/essai.txt du dossier coeur/
    ///   carte  un fichier de carte ; par défaut cartes/essai-120.txt du dossier coeur/
    ///
    /// Codes de sortie :
    ///   0  la salle est lue et son relevé imprimé
    ///   2  la salle ou la carte est refusée, ou un argument est de trop
    /// </summary>
    public static class ReleveDeLaSalle
    {
        public const string Commande = "salle";

        private const string SalleParDefaut = "salles/essai.txt";
        private const string CarteParDefaut = "cartes/essai-120.txt";

        public const string Usage =
            "usage : dotnet run --project coeur/Larsen.Coeur.Releve -- salle [salle [carte]]\n" +
            "  salle  fichier de salle (par défaut " + SalleParDefaut + " du dossier coeur/)\n" +
            "  carte  fichier de carte (par défaut " + CarteParDefaut + " du dossier coeur/)";

        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        /// <summary>Imprime le relevé de la salle que désignent <paramref name="args"/> (sans le mot « salle ») ; <paramref name="dossierDuCoeur"/> donne les fichiers par défaut.</summary>
        public static int Executer(IReadOnlyList<string> args, string? dossierDuCoeur, TextWriter sortie, TextWriter erreurs)
        {
            if (args.Count > 2)
            {
                erreurs.WriteLine($"trop d'arguments : {args.Count} donnés, deux au plus");
                erreurs.WriteLine(Usage);
                return 2;
            }
            if (args.Count < 2 && dossierDuCoeur == null)
            {
                erreurs.WriteLine("fichiers par défaut introuvables : le dossier coeur/ n'a pas été retrouvé");
                return 2;
            }
            string cheminDeLaSalle = args.Count > 0 ? args[0] : Path.Combine(dossierDuCoeur!, SalleParDefaut);
            string cheminDeLaCarte = args.Count > 1 ? args[1] : Path.Combine(dossierDuCoeur!, CarteParDefaut);

            Salle salle;
            CarteDesTemps carte;
            try
            {
                salle = Salle.LireFichier(cheminDeLaSalle);
                carte = CarteDesTemps.LireFichier(cheminDeLaCarte);
            }
            catch (Exception refus) when (refus is SalleRefusee || refus is CarteRefusee)
            {
                erreurs.WriteLine(refus.Message);
                return 2;
            }

            sortie.WriteLine($"salle : {cheminDeLaSalle}");
            sortie.WriteLine($"carte : {cheminDeLaCarte}");
            sortie.WriteLine($"vagues : {salle.Vagues.Count.ToString(Invariante)}, ennemis : {salle.NombreDEnnemis.ToString(Invariante)}");
            sortie.WriteLine();
            sortie.WriteLine($"{"vague",5}  {"au plus tard",14}  {"instant (s)",12}  ce qui la fait partir ; ses ennemis");
            IReadOnlyList<long> auPlusTard = salle.DepartsAuPlusTard();
            for (int i = 0; i < salle.Vagues.Count; i++)
            {
                Vague vague = salle.Vagues[i];
                sortie.WriteLine(
                    $"{(i + 1).ToString(Invariante),5}  " +
                    $"{Temps(auPlusTard[i]),14}  " +
                    $"{Instant(carte, auPlusTard[i]),12}  " +
                    $"{Declencheurs(vague, i)} ; {string.Join(", ", vague.Ennemis.Select(e => e.ToString()))}");
            }
            return 0;
        }

        private static string Temps(long temps) => temps < 0 ? "jamais seule" : "temps " + temps.ToString(Invariante);

        // L'instant du temps sur la carte ; rien quand la vague ne part pas seule, ou que la liste des temps finit avant.
        private static string Instant(CarteDesTemps carte, long temps)
        {
            if (temps < 0 || (carte.NombreDeTemps >= 0 && temps >= carte.NombreDeTemps))
            {
                return "—";
            }
            return carte.InstantDuTemps(temps).ToString("F3", Invariante);
        }

        private static string Declencheurs(Vague vague, int indice)
        {
            string depuis = indice == 0 ? "l'ouverture" : "la vague " + indice.ToString(Invariante);
            var parties = new List<string>();
            if (vague.TempsApres >= 0)
            {
                parties.Add($"{vague.TempsApres.ToString(Invariante)} temps après {depuis}");
            }
            if (vague.EnnemisRestants >= 0)
            {
                parties.Add($"dès qu'il reste {vague.EnnemisRestants.ToString(Invariante)} ennemi(s) au plus");
            }
            return string.Join(", ou ", parties);
        }
    }
}
