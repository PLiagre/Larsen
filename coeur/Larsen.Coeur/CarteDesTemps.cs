using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Larsen.Coeur
{
    /// <summary>
    /// La carte des temps d'un morceau : son tempo, son décalage de départ, et la liste de ses temps
    /// quand le tempo n'est pas constant. Les instants sont en secondes depuis le premier échantillon
    /// du morceau. Une carte lue est valide : tout ce qui la rendrait fausse est refusé à la lecture.
    /// </summary>
    /// <remarks>
    /// Le format, un texte UTF-8 d'une clé et de ses valeurs par ligne, est écrit dans
    /// docs/REGLES.md, section « L'horloge du morceau ».
    /// </remarks>
    public sealed class CarteDesTemps
    {
        private const string CleTempo = "tempo";
        private const string CleDecalage = "decalage";
        private const string CleTemps = "temps";

        // Les instants absolus des temps listés ; null à tempo constant.
        private readonly double[]? _instants;

        /// <summary>Le tempo, en battements par minute ; à tempo variable, le tempo de référence du morceau.</summary>
        public double Tempo { get; }

        /// <summary>L'origine des temps, en secondes : l'instant du premier temps à tempo constant, ce qui s'ajoute à chaque temps listé sinon.</summary>
        public double Decalage { get; }

        /// <summary>Vrai quand les temps se calculent depuis le tempo, faux quand la carte les liste.</summary>
        public bool EstConstante => _instants == null;

        /// <summary>Le nombre de temps listés, ou -1 quand la carte est à tempo constant, donc sans fin.</summary>
        public long NombreDeTemps => _instants == null ? -1 : _instants.Length;

        private CarteDesTemps(double tempo, double decalage, double[]? instants)
        {
            Tempo = tempo;
            Decalage = decalage;
            _instants = instants;
        }

        /// <summary>Lit un fichier de carte, en UTF-8 ; un fichier absent est refusé.</summary>
        public static CarteDesTemps LireFichier(string chemin)
        {
            if (!File.Exists(chemin))
            {
                throw new CarteRefusee($"le fichier {chemin} est introuvable");
            }
            return Lire(File.ReadAllText(chemin, Encoding.UTF8));
        }

        /// <summary>Lit le texte d'une carte, ou la refuse avec sa raison et sa ligne.</summary>
        public static CarteDesTemps Lire(string texte)
        {
            double? tempo = null;
            double? decalage = null;
            int ligneDuTempo = 0;
            int ligneDuDecalage = 0;
            var temps = new List<double>();
            var lignesDesTemps = new List<int>();
            bool rienDeLu = true;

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
                string[] mots = ligne.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (mots.Length == 0)
                {
                    continue;
                }
                rienDeLu = false;

                string cle = mots[0];
                switch (cle)
                {
                    case CleTempo:
                        if (tempo.HasValue)
                        {
                            throw new CarteRefusee($"la clé {CleTempo} est déjà donnée ligne {ligneDuTempo}", numero);
                        }
                        tempo = UneSeuleValeur(mots, numero);
                        ligneDuTempo = numero;
                        VerifierTempo(tempo.Value, numero);
                        break;
                    case CleDecalage:
                        if (decalage.HasValue)
                        {
                            throw new CarteRefusee($"la clé {CleDecalage} est déjà donnée ligne {ligneDuDecalage}", numero);
                        }
                        decalage = UneSeuleValeur(mots, numero);
                        ligneDuDecalage = numero;
                        VerifierDecalage(decalage.Value, numero);
                        break;
                    case CleTemps:
                        if (mots.Length == 1)
                        {
                            throw new CarteRefusee($"la ligne {CleTemps} ne donne aucun temps", numero);
                        }
                        for (int m = 1; m < mots.Length; m++)
                        {
                            temps.Add(Nombre(mots[m], numero));
                            lignesDesTemps.Add(numero);
                        }
                        break;
                    default:
                        throw new CarteRefusee($"la clé « {cle} » est inconnue : une carte n'a que {CleTempo}, {CleDecalage} et {CleTemps}", numero);
                }
            }

            if (rienDeLu)
            {
                throw new CarteRefusee("la carte est vide");
            }
            if (!tempo.HasValue)
            {
                throw new CarteRefusee($"il manque la clé {CleTempo}, en battements par minute");
            }
            if (!decalage.HasValue)
            {
                throw new CarteRefusee($"il manque la clé {CleDecalage}, l'instant du premier temps en secondes");
            }
            if (temps.Count == 0)
            {
                return new CarteDesTemps(tempo.Value, decalage.Value, null);
            }
            return new CarteDesTemps(tempo.Value, decalage.Value, Instants(decalage.Value, temps, lignesDesTemps));
        }

        /// <summary>Une carte à tempo constant ; refusée comme le serait son texte, sans ligne en cause.</summary>
        public static CarteDesTemps ATempoConstant(double tempo, double decalage)
        {
            VerifierTempo(tempo, -1);
            VerifierDecalage(decalage, -1);
            return new CarteDesTemps(tempo, decalage, null);
        }

        /// <summary>Une carte qui liste ses temps ; refusée comme le serait son texte, sans ligne en cause.</summary>
        public static CarteDesTemps ATempoVariable(double tempo, double decalage, IReadOnlyList<double> temps)
        {
            VerifierTempo(tempo, -1);
            VerifierDecalage(decalage, -1);
            if (temps.Count == 0)
            {
                throw new CarteRefusee("la liste des temps ne donne aucun temps");
            }
            var lignes = new int[temps.Count];
            for (int k = 0; k < temps.Count; k++)
            {
                VerifierFini(temps[k], -1);
                lignes[k] = -1;
            }
            return new CarteDesTemps(tempo, decalage, Instants(decalage, temps, lignes));
        }

        /// <summary>
        /// L'instant du temps <paramref name="indice"/>, en secondes. À tempo constant, il se calcule
        /// depuis l'indice seul, sans additionner de durées : l'erreur ne grandit pas au fil du morceau.
        /// </summary>
        public double InstantDuTemps(long indice)
        {
            if (indice < 0 || (_instants != null && indice >= _instants.Length))
            {
                throw new ArgumentOutOfRangeException(nameof(indice), indice,
                    _instants == null ? "un temps a un indice positif ou nul" : $"la carte liste {_instants.Length} temps");
            }
            if (_instants != null)
            {
                return _instants[indice];
            }
            return Decalage + indice * 60.0 / Tempo;
        }

        /// <summary>
        /// L'indice du dernier temps dont l'instant est atteint à <paramref name="instant"/> secondes,
        /// ou -1 avant le premier. Un instant pile sur un temps a atteint ce temps. Après le dernier
        /// temps d'une liste, c'est le dernier.
        /// </summary>
        public long DernierTempsAtteint(double instant)
        {
            if (double.IsNaN(instant) || double.IsInfinity(instant))
            {
                throw new ArgumentOutOfRangeException(nameof(instant), instant, "un instant est un nombre fini");
            }
            return _instants == null ? DernierTempsCalcule(instant) : DernierTempsListe(instant);
        }

        // La formule donne l'indice à un arrondi près : on le corrige en comparant aux instants
        // calculés par InstantDuTemps, qui font foi.
        private long DernierTempsCalcule(double instant)
        {
            if (instant < Decalage)
            {
                return -1;
            }
            double estime = Math.Floor((instant - Decalage) * Tempo / 60.0);
            if (estime >= long.MaxValue / 2)
            {
                throw new ArgumentOutOfRangeException(nameof(instant), instant, "l'instant est trop loin pour compter ses temps");
            }
            long k = (long)estime;
            while (k > 0 && InstantDuTemps(k) > instant)
            {
                k--;
            }
            while (InstantDuTemps(k + 1) <= instant)
            {
                k++;
            }
            return k;
        }

        // Recherche dichotomique du dernier instant listé inférieur ou égal à l'instant donné.
        private long DernierTempsListe(double instant)
        {
            double[] instants = _instants!;
            int bas = 0;
            int haut = instants.Length - 1;
            long trouve = -1;
            while (bas <= haut)
            {
                int milieu = bas + (haut - bas) / 2;
                if (instants[milieu] <= instant)
                {
                    trouve = milieu;
                    bas = milieu + 1;
                }
                else
                {
                    haut = milieu - 1;
                }
            }
            return trouve;
        }

        // Les temps listés deviennent des instants absolus, d'une seule addition chacun ;
        // ils doivent rester positifs et strictement croissants une fois le décalage ajouté.
        private static double[] Instants(double decalage, IReadOnlyList<double> temps, IReadOnlyList<int> lignes)
        {
            var instants = new double[temps.Count];
            for (int k = 0; k < temps.Count; k++)
            {
                if (temps[k] < 0)
                {
                    throw new CarteRefusee($"le temps {temps[k].ToString(CultureInfo.InvariantCulture)} est négatif", lignes[k]);
                }
                instants[k] = decalage + temps[k];
                if (k > 0 && instants[k] <= instants[k - 1])
                {
                    throw new CarteRefusee(
                        $"la liste des temps n'est pas strictement croissante : {temps[k].ToString(CultureInfo.InvariantCulture)} " +
                        $"vient après {temps[k - 1].ToString(CultureInfo.InvariantCulture)}", lignes[k]);
                }
            }
            return instants;
        }

        private static double UneSeuleValeur(string[] mots, int ligne)
        {
            if (mots.Length != 2)
            {
                throw new CarteRefusee($"la clé {mots[0]} attend une seule valeur, elle en a {mots.Length - 1}", ligne);
            }
            return Nombre(mots[1], ligne);
        }

        // Le point est le seul séparateur décimal, quelle que soit la langue de la machine.
        private static double Nombre(string mot, int ligne)
        {
            if (!double.TryParse(mot, NumberStyles.Float, CultureInfo.InvariantCulture, out double valeur))
            {
                throw new CarteRefusee($"le nombre « {mot} » est illisible : un nombre s'écrit avec un point, comme 0.5", ligne);
            }
            VerifierFini(valeur, ligne);
            return valeur;
        }

        private static void VerifierFini(double valeur, int ligne)
        {
            if (double.IsNaN(valeur) || double.IsInfinity(valeur))
            {
                throw new CarteRefusee("un nombre de la carte doit être fini", ligne);
            }
        }

        private static void VerifierTempo(double tempo, int ligne)
        {
            VerifierFini(tempo, ligne);
            if (tempo <= 0)
            {
                throw new CarteRefusee($"le tempo doit être positif, il vaut {tempo.ToString(CultureInfo.InvariantCulture)}", ligne);
            }
        }

        private static void VerifierDecalage(double decalage, int ligne)
        {
            VerifierFini(decalage, ligne);
            if (decalage < 0)
            {
                throw new CarteRefusee($"le décalage ne peut pas être négatif, il vaut {decalage.ToString(CultureInfo.InvariantCulture)}", ligne);
            }
        }
    }
}
