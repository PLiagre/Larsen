using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Larsen.Coeur.Releve
{
    /// <summary>
    /// Le relevé des armes : les genres d'arme d'un fichier d'objets, leur coup entier, leur rythme à chaque tempo et
    /// ce que la mesure des armes en dit (deux armes au même rythme, un rythme qui change, une arme qui en domine une
    /// autre). Les rythmes et les fautes viennent de la mesure du cœur ; le relevé ne calcule rien lui-même, il met
    /// des mots sur ce que la mesure rend.
    ///
    /// Usage : dotnet run --project coeur/Larsen.Coeur.Releve -- armes [objets [tempo …]]
    ///   objets  un fichier d'objets ; par défaut objets/essai.txt du dossier coeur/
    ///   tempo   des battements par minute, un nombre positif, autant qu'on veut ; par défaut 120 et 150, les tempos
    ///           des salles et du boss
    /// Les nombres s'écrivent avec un point décimal en entrée ; la sortie les écrit avec une virgule décimale, quelle
    /// que soit la langue de la machine.
    ///
    /// Codes de sortie :
    ///   0  la mesure est acceptée : aucun rythme n'est partagé, aucun ne change, aucune arme n'en domine une autre
    ///   1  le relevé est vide (le fichier n'a aucun genre), ou la mesure échoue (les fautes sont dites)
    ///   2  le fichier est refusé, un argument est illisible, ou la mesure ne peut pas se faire (un tempo donné deux fois)
    /// </summary>
    public static class ReleveDesArmes
    {
        public const string Commande = "armes";

        /// <summary>Les tempos mesurés quand aucun n'est donné : celui des salles et celui du boss.</summary>
        public static readonly IReadOnlyList<decimal> TemposParDefaut = new[] { 120m, 150m };

        private const string ObjetsParDefaut = "objets/essai.txt";

        public const string Usage =
            "usage : dotnet run --project coeur/Larsen.Coeur.Releve -- armes [objets [tempo …]]\n" +
            "  objets  fichier d'objets (par défaut " + ObjetsParDefaut + " du dossier coeur/)\n" +
            "  tempo   battements par minute, nombre positif écrit avec un point décimal (par défaut 120 et 150)";

        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        // Des chiffres, puis un point et des chiffres : ni signe, ni espace, ni exposant, ni virgule.
        private static readonly Regex NombreDecimal = new Regex(@"^[0-9]+(\.[0-9]+)?\z", RegexOptions.CultureInvariant);

        private static readonly string[] NombresEnLettres =
            { "zéro", "un", "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf", "dix" };

        /// <summary>Imprime le relevé des armes que désignent <paramref name="args"/> (sans le mot « armes ») ; <paramref name="dossierDuCoeur"/> donne le fichier par défaut.</summary>
        public static int Executer(IReadOnlyList<string> args, string? dossierDuCoeur, TextWriter sortie, TextWriter erreurs)
        {
            var tempos = new List<decimal>();
            for (int i = 1; i < args.Count; i++)
            {
                if (!TempoLisible(args[i], out decimal tempo))
                {
                    return Refuser(erreurs, $"tempo illisible : « {args[i]} » n'est pas un nombre positif, écrit avec un point décimal");
                }
                tempos.Add(tempo);
            }
            IReadOnlyList<decimal> lesTempos = tempos.Count == 0 ? TemposParDefaut : tempos;

            if (args.Count < 1 && dossierDuCoeur == null)
            {
                erreurs.WriteLine("fichier par défaut introuvable : le dossier coeur/ n'a pas été retrouvé");
                return 2;
            }
            string chemin = args.Count > 0 ? args[0] : Path.Combine(dossierDuCoeur!, ObjetsParDefaut);

            Butin butin;
            try
            {
                butin = Butin.LireFichier(chemin);
            }
            catch (ButinRefuse refus)
            {
                erreurs.WriteLine(refus.Message);
                return 2;
            }

            MesureDesArmes mesure;
            try
            {
                mesure = MesureDesArmes.Mesurer(butin.Genres, lesTempos);
            }
            catch (ArgumentException e)
            {
                erreurs.WriteLine($"relevé impossible : {SansLeParametre(e)}");
                return 2;
            }

            sortie.WriteLine($"objets : {chemin}");
            sortie.WriteLine($"tempos : {string.Join(", ", lesTempos.Select(Nombre))}");
            sortie.WriteLine();
            foreach (GenreDArme genre in mesure.Genres)
            {
                sortie.WriteLine(LigneDuGenre(mesure, genre));
            }
            sortie.WriteLine();
            return Verdict(sortie, mesure);
        }

        private static int Refuser(TextWriter erreurs, string message)
        {
            erreurs.WriteLine(message);
            erreurs.WriteLine(Usage);
            return 2;
        }

        private static bool TempoLisible(string texte, out decimal tempo)
        {
            tempo = 0m;
            return NombreDecimal.IsMatch(texte)
                && decimal.TryParse(texte, NumberStyles.AllowDecimalPoint, Invariante, out tempo)
                && tempo > 0m;
        }

        // Le message d'une ArgumentException finit par « (Parameter 'nom') » : le nom du paramètre du cœur ne dit rien ici.
        private static string SansLeParametre(ArgumentException e)
        {
            if (e.ParamName == null)
            {
                return e.Message;
            }
            int suffixe = e.Message.LastIndexOf(" (", StringComparison.Ordinal);
            return suffixe < 0 ? e.Message : e.Message.Substring(0, suffixe);
        }

        // Un nombre avec une virgule décimale, sans zéro inutile, quelle que soit la langue de la machine.
        private static string Nombre(decimal valeur) =>
            valeur.ToString("0.######", Invariante).Replace('.', ',');

        // La durée garde au moins deux décimales : « 0,40 s ».
        private static string Duree(decimal secondes) =>
            secondes.ToString("0.00####", Invariante).Replace('.', ',');

        private static string LigneDuGenre(MesureDesArmes mesure, GenreDArme genre)
        {
            string degats = $"{Nombre(genre.Degats)} {(genre.Degats < 2m ? "point" : "points")}";
            return $"{genre.Nom} : {Duree(genre.Duree)} s, {Rythmes(mesure, genre)}, {degats}, {Nombre(genre.Portee)} m, {Nombre(genre.DemiAngle)}°";
        }

        // « un temps à 120 et à 150 » si le rythme est le même à tous les tempos, « une croche à 120, un temps à 150 » sinon.
        private static string Rythmes(MesureDesArmes mesure, GenreDArme genre)
        {
            List<int> rythmes = mesure.Tempos.Select(t => mesure.Rythme(genre, t)).ToList();
            if (rythmes.All(r => r == rythmes[0]))
            {
                string[] tempos = mesure.Tempos.Select(t => "à " + Nombre(t)).ToArray();
                string liste = tempos.Length == 1
                    ? tempos[0]
                    : string.Join(", ", tempos.Take(tempos.Length - 1)) + " et " + tempos[tempos.Length - 1];
                return $"{NomDuRythme(rythmes[0])} {liste}";
            }
            return string.Join(", ", mesure.Tempos.Select((t, i) => $"{NomDuRythme(rythmes[i])} à {Nombre(t)}"));
        }

        // 1 une croche, 2 un temps, 4 deux temps ; au-delà, un nombre impair de croches se dit en croches, un nombre pair en temps.
        private static string NomDuRythme(int croches)
        {
            switch (croches)
            {
                case 1:
                    return "une croche";
                case 2:
                    return "un temps";
                case 4:
                    return "deux temps";
                default:
                    return croches % 2 == 0
                        ? $"{(croches / 2).ToString(Invariante)} temps"
                        : $"{croches.ToString(Invariante)} croches";
            }
        }

        private static string EnLettres(int n) =>
            n >= 0 && n < NombresEnLettres.Length ? NombresEnLettres[n] : n.ToString(Invariante);

        private static int Verdict(TextWriter sortie, MesureDesArmes mesure)
        {
            if (mesure.Vide)
            {
                sortie.WriteLine("aucun genre d'arme : un relevé vide ne prouve rien");
                return 1;
            }
            if (mesure.Accepte)
            {
                sortie.WriteLine(mesure.Genres.Count == 1
                    ? "un seul genre, aucune arme ne domine"
                    : $"{EnLettres(mesure.Genres.Count)} rythmes différents, aucune arme ne domine");
                return 0;
            }
            foreach (MemeRythme meme in mesure.MemesRythmes)
            {
                sortie.WriteLine($"deux armes au même rythme : {meme.Premier.Nom} et {meme.Second.Nom}, {NomDuRythme(meme.Croches)} à {Nombre(meme.Tempo)}");
            }
            foreach (GenreDArme genre in mesure.RythmesChangeants)
            {
                sortie.WriteLine($"le rythme de {genre.Nom} change d'un tempo à l'autre");
            }
            foreach (Domination domination in mesure.Dominations)
            {
                sortie.WriteLine($"{domination.Dominant.Nom} domine {domination.Domine.Nom}");
            }
            return 1;
        }
    }
}
