using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Larsen.Coeur.Releve
{
    /// <summary>
    /// La console du relevé des temps : elle lit une carte, fait mesurer par le cœur l'écart entre
    /// l'instant que l'horloge annonce et l'instant attendu pour chaque temps, et imprime le relevé.
    /// Elle ne calcule rien d'autre : la mesure est celle de la preuve de l'horloge.
    ///
    /// Usage : dotnet run --project coeur/Larsen.Coeur.Releve -- [carte [fréquence [durée en secondes]]]
    ///         dotnet run --project coeur/Larsen.Coeur.Releve -- salle [salle [carte]]   (le relevé d'une salle : `ReleveDeLaSalle`)
    ///         dotnet run --project coeur/Larsen.Coeur.Releve -- butin [objets [graine [tirages]]]   (le relevé du butin et de son tirage : `ReleveDuButin`)
    ///         dotnet run --project coeur/Larsen.Coeur.Releve -- run [run [objets [graine [lieu]]]]   (le relevé d'une run jouée de bout en bout : `ReleveDeLaRun`)
    ///         dotnet run --project coeur/Larsen.Coeur.Releve -- suite [run [objets [graine]]]   (dix runs de suite, le répertoire et l'objet gardé : `ReleveDeLaSuite`)
    ///         dotnet run --project coeur/Larsen.Coeur.Releve -- boss [boss [temps par mesure]]   (le relevé du boss, son combat joué de bout en bout : `ReleveDuBoss`)
    ///         dotnet run --project coeur/Larsen.Coeur.Releve -- armes [objets [tempo …]]   (le rythme de chaque genre d'arme à chaque tempo : `ReleveDesArmes`)
    ///         dotnet run --project coeur/Larsen.Coeur.Releve -- contraintes [run [objets [salle [boss [graine]]]]]   (ce que chaque contrainte change, et le butin qu'elle paie : `ReleveDesContraintes`)
    ///   carte      un fichier de carte, lu depuis le dossier courant ; par défaut cartes/essai-120.txt du dossier coeur/
    ///   fréquence  des échantillons par seconde, un entier positif ; par défaut 48000
    ///   durée      des secondes, un nombre positif ; par défaut 300
    /// Les nombres s'écrivent avec un point décimal, quelle que soit la langue de la machine.
    ///
    /// Codes de sortie :
    ///   0  l'écart maximal ne dépasse pas le seuil
    ///   1  l'écart maximal dépasse le seuil (les temps en cause sont listés), ou le relevé est vide
    ///   2  la carte est refusée, un argument est illisible, ou le relevé ne peut pas se faire
    /// </summary>
    public static class Program
    {
        /// <summary>Le seuil, en millisecondes, que la preuve de l'horloge exige : aucun temps ne s'écarte de plus.</summary>
        public const double SeuilMs = 1.0;

        private const string NomDeLaSolution = "Larsen.Coeur.sln";
        private const string CarteParDefaut = "cartes/essai-120.txt";
        private const int FrequenceParDefaut = 48000;
        private const double DureeParDefaut = 300.0;

        private const string Usage =
            "usage : dotnet run --project coeur/Larsen.Coeur.Releve -- [carte [fréquence [durée en secondes]]]\n" +
            "  carte      fichier de carte (par défaut " + CarteParDefaut + " du dossier coeur/)\n" +
            "  fréquence  échantillons par seconde, entier positif (par défaut 48000)\n" +
            "  durée      secondes, nombre positif (par défaut 300)";

        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        public static int Main(string[] args)
        {
            // « salle » en premier argument : le relevé d'une salle, au lieu de celui des temps.
            if (args.Length > 0 && args[0] == ReleveDeLaSalle.Commande)
            {
                string? carteParDefaut = CheminDeLaCarteParDefaut();
                string? dossierDuCoeur = carteParDefaut == null ? null : Path.GetDirectoryName(Path.GetDirectoryName(carteParDefaut));
                return ReleveDeLaSalle.Executer(new ArraySegment<string>(args, 1, args.Length - 1), dossierDuCoeur, Console.Out, Console.Error);
            }

            // « butin » en premier argument : le relevé du butin et de son tirage.
            if (args.Length > 0 && args[0] == ReleveDuButin.Commande)
            {
                string? carteParDefaut = CheminDeLaCarteParDefaut();
                string? dossierDuCoeur = carteParDefaut == null ? null : Path.GetDirectoryName(Path.GetDirectoryName(carteParDefaut));
                return ReleveDuButin.Executer(new ArraySegment<string>(args, 1, args.Length - 1), dossierDuCoeur, Console.Out, Console.Error);
            }

            // « run » en premier argument : le relevé d'une run jouée de bout en bout.
            if (args.Length > 0 && args[0] == ReleveDeLaRun.Commande)
            {
                string? carteParDefaut = CheminDeLaCarteParDefaut();
                string? dossierDuCoeur = carteParDefaut == null ? null : Path.GetDirectoryName(Path.GetDirectoryName(carteParDefaut));
                return ReleveDeLaRun.Executer(new ArraySegment<string>(args, 1, args.Length - 1), dossierDuCoeur, Console.Out, Console.Error);
            }

            // « suite » en premier argument : le relevé d'une suite de runs jouées l'une après l'autre.
            if (args.Length > 0 && args[0] == ReleveDeLaSuite.Commande)
            {
                string? carteParDefaut = CheminDeLaCarteParDefaut();
                string? dossierDuCoeur = carteParDefaut == null ? null : Path.GetDirectoryName(Path.GetDirectoryName(carteParDefaut));
                return ReleveDeLaSuite.Executer(new ArraySegment<string>(args, 1, args.Length - 1), dossierDuCoeur, Console.Out, Console.Error);
            }

            // « boss » en premier argument : le relevé du boss, son combat joué de bout en bout.
            if (args.Length > 0 && args[0] == ReleveDuBoss.Commande)
            {
                string? carteParDefaut = CheminDeLaCarteParDefaut();
                string? dossierDuCoeur = carteParDefaut == null ? null : Path.GetDirectoryName(Path.GetDirectoryName(carteParDefaut));
                return ReleveDuBoss.Executer(new ArraySegment<string>(args, 1, args.Length - 1), dossierDuCoeur, Console.Out, Console.Error);
            }

            // « contraintes » en premier argument : ce que chaque contrainte change, et le butin qu'elles paient.
            if (args.Length > 0 && args[0] == ReleveDesContraintes.Commande)
            {
                string? carteParDefaut = CheminDeLaCarteParDefaut();
                string? dossierDuCoeur = carteParDefaut == null ? null : Path.GetDirectoryName(Path.GetDirectoryName(carteParDefaut));
                return ReleveDesContraintes.Executer(new ArraySegment<string>(args, 1, args.Length - 1), dossierDuCoeur, Console.Out, Console.Error);
            }

            // « armes » en premier argument : le relevé des armes, leur rythme à chaque tempo.
            if (args.Length > 0 && args[0] == ReleveDesArmes.Commande)
            {
                string? carteParDefaut = CheminDeLaCarteParDefaut();
                string? dossierDuCoeur = carteParDefaut == null ? null : Path.GetDirectoryName(Path.GetDirectoryName(carteParDefaut));
                return ReleveDesArmes.Executer(new ArraySegment<string>(args, 1, args.Length - 1), dossierDuCoeur, Console.Out, Console.Error);
            }

            if (args.Length > 3)
            {
                return Refuser($"trop d'arguments : {args.Length} donnés, trois au plus");
            }

            int frequence = FrequenceParDefaut;
            if (args.Length > 1 &&
                (!int.TryParse(args[1], NumberStyles.Integer, Invariante, out frequence) || frequence <= 0))
            {
                return Refuser($"fréquence illisible : « {args[1]} » n'est pas un entier positif");
            }

            double duree = DureeParDefaut;
            if (args.Length > 2 &&
                (!double.TryParse(args[2], NumberStyles.Float, Invariante, out duree)
                    || double.IsNaN(duree) || double.IsInfinity(duree) || duree <= 0))
            {
                return Refuser($"durée illisible : « {args[2]} » n'est pas un nombre positif");
            }

            string? chemin = args.Length > 0 ? args[0] : CheminDeLaCarteParDefaut();
            if (chemin == null)
            {
                Console.Error.WriteLine($"carte par défaut introuvable : aucun {NomDeLaSolution} en remontant depuis {AppContext.BaseDirectory}");
                return 2;
            }

            CarteDesTemps carte;
            ReleveDesTemps releve;
            try
            {
                carte = CarteDesTemps.LireFichier(chemin);
                releve = ReleveDesTemps.Mesurer(carte, frequence, duree);
            }
            catch (CarteRefusee refus)
            {
                Console.Error.WriteLine(refus.Message);
                return 2;
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
            {
                Console.Error.WriteLine($"relevé impossible : {e.Message}");
                return 2;
            }

            ImprimerEnTete(chemin, carte, frequence, duree);
            ImprimerTemps(releve.Temps);

            Console.WriteLine($"temps relevés : {releve.Temps.Count.ToString(Invariante)}");
            if (releve.Temps.Count == 0)
            {
                Console.WriteLine("aucun temps dans la durée : un relevé vide ne prouve rien");
                return 1;
            }

            double max = releve.EcartMaxMs;
            Console.WriteLine($"écart maximal : {max.ToString("F6", Invariante)} ms (seuil {SeuilMs.ToString("F6", Invariante)} ms)");
            if (max <= SeuilMs)
            {
                return 0;
            }

            IReadOnlyList<TempsReleve> depassements = releve.Depassements(SeuilMs);
            Console.WriteLine($"{depassements.Count.ToString(Invariante)} temps dépassent le seuil :");
            ImprimerTemps(depassements);
            return 1;
        }

        private static int Refuser(string message)
        {
            Console.Error.WriteLine(message);
            Console.Error.WriteLine(Usage);
            return 2;
        }

        // Remonte depuis le dossier de l'exécutable jusqu'au dossier qui contient la solution du cœur,
        // pour que la carte par défaut se trouve quel que soit le dossier courant.
        private static string? CheminDeLaCarteParDefaut()
        {
            DirectoryInfo? dossier = new DirectoryInfo(AppContext.BaseDirectory);
            while (dossier != null)
            {
                if (File.Exists(Path.Combine(dossier.FullName, NomDeLaSolution)))
                {
                    return Path.Combine(dossier.FullName, CarteParDefaut);
                }
                dossier = dossier.Parent;
            }
            return null;
        }

        private static void ImprimerEnTete(string chemin, CarteDesTemps carte, int frequence, double duree)
        {
            Console.WriteLine($"carte : {chemin}");
            string tempo = carte.Tempo.ToString("0.######", Invariante);
            Console.WriteLine(carte.EstConstante
                ? $"tempo : {tempo} battements par minute"
                : $"tempo de référence : {tempo} battements par minute ({carte.NombreDeTemps.ToString(Invariante)} temps listés)");
            Console.WriteLine($"décalage : {carte.Decalage.ToString("0.######", Invariante)} s");
            Console.WriteLine($"fréquence : {frequence.ToString(Invariante)} Hz");
            Console.WriteLine($"durée : {duree.ToString("0.######", Invariante)} s");
            Console.WriteLine();
        }

        private static void ImprimerTemps(IReadOnlyList<TempsReleve> temps)
        {
            Console.WriteLine($"{"temps",8} {"calculé (s)",18} {"attendu (s)",18} {"écart (ms)",14}");
            foreach (TempsReleve t in temps)
            {
                Console.WriteLine(
                    $"{t.Indice.ToString(Invariante),8} " +
                    $"{t.InstantAnnonce.ToString("F9", Invariante),18} " +
                    $"{t.InstantAttendu.ToString("F9", Invariante),18} " +
                    $"{t.EcartMs.ToString("+0.000000;-0.000000;+0.000000", Invariante),14}");
            }
        }
    }
}
