using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Larsen.Coeur
{
    /// <summary>
    /// Une attaque du boss : son nom, que le jeu dessine, et le nombre de temps entiers dont elle s'annonce avant de
    /// frapper, au moins 1.
    /// </summary>
    public sealed class AttaqueDuBoss
    {
        public string Nom { get; }

        public int Annonce { get; }

        public int Ligne { get; }

        internal AttaqueDuBoss(string nom, int annonce, int ligne)
        {
            Nom = nom;
            Annonce = annonce;
            Ligne = ligne;
        }
    }

    /// <summary>Un coup de la partition d'une phase : l'attaque, et le temps du cycle où elle frappe (de 0 au cycle exclu).</summary>
    public readonly struct CoupDuBoss : IEquatable<CoupDuBoss>
    {
        public string Attaque { get; }

        public int Temps { get; }

        public CoupDuBoss(string attaque, int temps)
        {
            Attaque = attaque;
            Temps = temps;
        }

        public bool Equals(CoupDuBoss autre) => Attaque == autre.Attaque && Temps == autre.Temps;

        public override bool Equals(object? autre) => autre is CoupDuBoss c && Equals(c);

        public override int GetHashCode() => HashCode.Combine(Attaque, Temps);

        public override string ToString() => $"{Attaque}{PlanDuBoss.Arobase}{Temps.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// Une phase du boss : la section du morceau qui la fait entendre, la part de vie qu'elle porte, son cycle en
    /// temps, et sa partition, les coups dans l'ordre du fichier ; la ligne du texte qui la décrit, comptée à partir
    /// de 1.
    /// </summary>
    public sealed class PhaseDuBoss
    {
        public string Section { get; }

        /// <summary>Les points de sa part de vie, au moins 1.</summary>
        public int Vie { get; }

        /// <summary>La longueur du cycle, en temps, au moins 1 ; il se compte depuis le premier temps de la mesure où la section commence.</summary>
        public int Cycle { get; }

        public IReadOnlyList<CoupDuBoss> Coups { get; }

        public int Ligne { get; }

        internal PhaseDuBoss(string section, int vie, int cycle, IReadOnlyList<CoupDuBoss> coups, int ligne)
        {
            Section = section;
            Vie = vie;
            Cycle = cycle;
            Coups = coups;
            Ligne = ligne;
        }
    }

    /// <summary>
    /// Le plan du boss, tel que le fichier de boss le donne : ses attaques et leur annonce, ses phases dans l'ordre
    /// où elles se jouent (la dernière est le final), les points qu'un coup renvoyé lui retire et les temps dont il
    /// l'étourdit. Un plan lu est valide : tout ce qui le rendrait faux est refusé à la lecture, avec sa raison et sa
    /// ligne.
    /// </summary>
    /// <remarks>
    /// Le format, un texte UTF-8 d'une attaque, d'une phase ou d'un réglage par ligne, est écrit dans docs/REGLES.md,
    /// section « Le boss ».
    /// </remarks>
    public sealed class PlanDuBoss
    {
        public const string CleAttaque = "attaque";
        public const string ClePhase = "phase";
        public const string CleRenvoi = "renvoi";
        public const string CleEtourdissement = "etourdissement";
        public const string MotAnnonce = "annonce";
        public const string MotVie = "vie";
        public const string MotCycle = "cycle";
        public const char Separateur = ':';
        public const char Arobase = '@';

        // Des chiffres, un signe moins facultatif lu pour dire « négatif » plutôt que « illisible ».
        private static readonly Regex Entier = new Regex(@"^-?[0-9]+$", RegexOptions.CultureInvariant);

        private readonly AttaqueDuBoss[] _attaques;
        private readonly PhaseDuBoss[] _phases;

        /// <summary>Les attaques, dans l'ordre du fichier.</summary>
        public IReadOnlyList<AttaqueDuBoss> Attaques => _attaques;

        /// <summary>Les phases, dans l'ordre où elles se jouent ; la dernière est le final.</summary>
        public IReadOnlyList<PhaseDuBoss> Phases => _phases;

        /// <summary>Les points qu'un coup renvoyé retire au boss, positif ou nul.</summary>
        public int Renvoi { get; }

        /// <summary>Les temps pendant lesquels un coup renvoyé étourdit le boss, positif ou nul.</summary>
        public int Etourdissement { get; }

        /// <summary>La vie de toutes les phases réunies.</summary>
        public int VieTotale { get; }

        private PlanDuBoss(AttaqueDuBoss[] attaques, PhaseDuBoss[] phases, int renvoi, int etourdissement)
        {
            _attaques = attaques;
            _phases = phases;
            Renvoi = renvoi;
            Etourdissement = etourdissement;
            int vie = 0;
            foreach (PhaseDuBoss phase in phases)
            {
                vie += phase.Vie;
            }
            VieTotale = vie;
        }

        /// <summary>L'attaque de ce nom ; une attaque que le plan n'a pas est une erreur.</summary>
        public AttaqueDuBoss Attaque(string nom)
        {
            foreach (AttaqueDuBoss attaque in _attaques)
            {
                if (attaque.Nom == nom)
                {
                    return attaque;
                }
            }
            throw new ArgumentException($"le boss n'a pas d'attaque « {nom} »", nameof(nom));
        }

        /// <summary>Lit un fichier de boss, en UTF-8 ; un fichier absent est refusé.</summary>
        public static PlanDuBoss LireFichier(
            string chemin, IReadOnlyCollection<string>? sectionsConnues = null, IReadOnlyCollection<string>? attaquesConnues = null)
        {
            if (!File.Exists(chemin))
            {
                throw new BossRefuse($"le fichier {chemin} est introuvable");
            }
            return Lire(File.ReadAllText(chemin, Encoding.UTF8), sectionsConnues, attaquesConnues);
        }

        /// <summary>
        /// Lit le texte d'un fichier de boss, ou le refuse avec sa raison et sa ligne. Avec
        /// <paramref name="sectionsConnues"/> (les sections du morceau), une phase sur une autre section est refusée ;
        /// avec <paramref name="attaquesConnues"/> (les attaques que le jeu sait dessiner), une autre attaque est
        /// refusée. Sans liste, les noms ne sont pas jugés.
        /// </summary>
        public static PlanDuBoss Lire(
            string texte, IReadOnlyCollection<string>? sectionsConnues = null, IReadOnlyCollection<string>? attaquesConnues = null)
        {
            if (texte == null)
            {
                throw new ArgumentNullException(nameof(texte));
            }
            var attaques = new List<AttaqueDuBoss>();
            var phases = new List<PhaseDuBoss>();
            var lignesDesReglages = new Dictionary<string, int>();
            // Chaque coup avec sa ligne : une attaque peut être déclarée après la phase qui la joue.
            var coupsLus = new List<(CoupDuBoss coup, string section, int ligne)>();
            int renvoi = -1;
            int etourdissement = -1;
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
                    throw new BossRefuse($"la ligne commence par « {Separateur} » : il manque sa clé", numero);
                }
                switch (gauche[0])
                {
                    case CleAttaque:
                        attaques.Add(LireAttaque(Mots(ligne), numero, attaques, attaquesConnues));
                        break;
                    case ClePhase:
                        phases.Add(LirePhase(ligne, numero, phases, coupsLus, sectionsConnues));
                        break;
                    case CleRenvoi:
                        PasDeuxFois(lignesDesReglages, CleRenvoi, numero);
                        renvoi = LireReglage(Mots(ligne), numero);
                        break;
                    case CleEtourdissement:
                        PasDeuxFois(lignesDesReglages, CleEtourdissement, numero);
                        etourdissement = LireReglage(Mots(ligne), numero);
                        break;
                    default:
                        throw new BossRefuse(
                            $"la clé « {gauche[0]} » est inconnue : un fichier de boss n'a que des lignes {CleAttaque}, {ClePhase}, {CleRenvoi} et {CleEtourdissement}",
                            numero);
                }
            }

            if (!lu)
            {
                throw new BossRefuse("le fichier de boss est vide : ni attaque, ni phase, ni réglage");
            }
            if (phases.Count == 0)
            {
                throw new BossRefuse($"aucune phase : un boss a au moins une ligne {ClePhase}");
            }
            foreach ((CoupDuBoss coup, string section, int ligne) in coupsLus)
            {
                if (!attaques.Exists(a => a.Nom == coup.Attaque))
                {
                    throw new BossRefuse(
                        $"l'attaque « {coup.Attaque} » de la phase {section} est inconnue : aucune ligne « {CleAttaque} {coup.Attaque} {MotAnnonce} <n> » ne la déclare",
                        ligne);
                }
            }
            if (renvoi < 0)
            {
                throw new BossRefuse($"le réglage {CleRenvoi} manque : les points qu'un coup renvoyé retire au boss");
            }
            if (etourdissement < 0)
            {
                throw new BossRefuse($"le réglage {CleEtourdissement} manque : les temps dont un coup renvoyé étourdit le boss");
            }
            return new PlanDuBoss(attaques.ToArray(), phases.ToArray(), renvoi, etourdissement);
        }

        // « attaque <nom> annonce <temps> » ; une attaque n'est déclarée qu'une fois.
        private static AttaqueDuBoss LireAttaque(string[] mots, int numero, List<AttaqueDuBoss> attaques, IReadOnlyCollection<string>? attaquesConnues)
        {
            if (mots.Length != 4 || mots[2] != MotAnnonce)
            {
                throw new BossRefuse($"une attaque s'écrit « {CleAttaque} <nom> {MotAnnonce} <temps> »", numero);
            }
            string nom = mots[1];
            if (!EstUnNom(nom))
            {
                throw new BossRefuse($"l'attaque « {nom} » est mal écrite : des lettres, des chiffres, des tirets et des tirets bas", numero);
            }
            AttaqueDuBoss? deja = attaques.Find(a => a.Nom == nom);
            if (deja != null)
            {
                throw new BossRefuse($"l'attaque « {nom} » est déclarée deux fois, déjà à la ligne {deja.Ligne}", numero);
            }
            if (attaquesConnues != null && !Contient(attaquesConnues, nom))
            {
                throw new BossRefuse($"l'attaque « {nom} » est inconnue du jeu, qui sait dessiner {string.Join(", ", attaquesConnues)}", numero);
            }
            int annonce = LireEntier(mots[3], $"l'annonce de l'attaque {nom}", numero);
            if (annonce < 1)
            {
                throw new BossRefuse($"l'attaque {nom} s'annonce {annonce} temps : au moins 1, pour qu'on la voie venir", numero);
            }
            return new AttaqueDuBoss(nom, annonce, numero);
        }

        // « phase <section> vie <points> cycle <temps> : <attaque>@<temps du cycle> … » ; une section n'est nommée
        // qu'une fois, et chaque phase a au moins un coup, jamais deux fois le même.
        private static PhaseDuBoss LirePhase(
            string ligne, int numero, List<PhaseDuBoss> phases, List<(CoupDuBoss, string, int)> coupsLus, IReadOnlyCollection<string>? sectionsConnues)
        {
            int rang = phases.Count + 1;
            int deuxPoints = ligne.IndexOf(Separateur);
            if (deuxPoints < 0)
            {
                throw new BossRefuse($"la phase {rang} n'a pas de « {Separateur} » entre sa vie, son cycle et ses coups", numero);
            }
            string[] gauche = Mots(ligne.Substring(0, deuxPoints));
            if (gauche.Length < 2)
            {
                throw new BossRefuse($"la phase {rang} ne nomme pas sa section : « {ClePhase} <section> {MotVie} <points> {MotCycle} <temps> : … »", numero);
            }
            string section = gauche[1];
            if (!EstUnNom(section))
            {
                throw new BossRefuse($"la section « {section} » est mal écrite : des lettres, des chiffres, des tirets et des tirets bas", numero);
            }
            PhaseDuBoss? deja = phases.Find(p => p.Section == section);
            if (deja != null)
            {
                throw new BossRefuse($"la phase {section} est nommée deux fois, déjà à la ligne {deja.Ligne} : une section ne porte qu'une phase", numero);
            }
            if (sectionsConnues != null && !Contient(sectionsConnues, section))
            {
                throw new BossRefuse($"la section « {section} » n'est pas dans le morceau, qui a {string.Join(", ", sectionsConnues)}", numero);
            }

            int vie = -1;
            int cycle = -1;
            for (int m = 2; m < gauche.Length; m += 2)
            {
                string cle = gauche[m];
                if (cle != MotVie && cle != MotCycle)
                {
                    throw new BossRefuse($"la phase {section} a un mot inconnu « {cle} » : avant « {Separateur} », seulement {MotVie} <points> et {MotCycle} <temps>", numero);
                }
                if ((cle == MotVie ? vie : cycle) >= 0)
                {
                    throw new BossRefuse($"la phase {section} donne son {cle} deux fois", numero);
                }
                if (m + 1 >= gauche.Length)
                {
                    throw new BossRefuse($"la phase {section} ne donne pas la valeur de son {cle}", numero);
                }
                int valeur = LireEntier(gauche[m + 1], $"le {cle} de la phase {section}", numero);
                if (cle == MotVie)
                {
                    if (valeur < 1)
                    {
                        throw new BossRefuse($"la phase {section} a {valeur} point(s) de vie : au moins 1, sinon elle ne se joue pas", numero);
                    }
                    vie = valeur;
                }
                else
                {
                    if (valeur < 1)
                    {
                        throw new BossRefuse($"le cycle de la phase {section} dure {valeur} temps : au moins 1", numero);
                    }
                    cycle = valeur;
                }
            }
            if (vie < 0)
            {
                throw new BossRefuse($"la phase {section} ne donne pas sa vie : « {MotVie} <points> »", numero);
            }
            if (cycle < 0)
            {
                throw new BossRefuse($"la phase {section} ne donne pas son cycle : « {MotCycle} <temps> »", numero);
            }

            string[] mots = Mots(ligne.Substring(deuxPoints + 1));
            if (mots.Length == 0)
            {
                throw new BossRefuse($"la phase {section} n'a aucun coup après « {Separateur} » : sa partition ne frapperait jamais", numero);
            }
            var coups = new List<CoupDuBoss>();
            foreach (string mot in mots)
            {
                int arobase = mot.IndexOf(Arobase);
                if (arobase <= 0 || arobase != mot.LastIndexOf(Arobase) || arobase == mot.Length - 1 || !EstUnNom(mot.Substring(0, arobase)))
                {
                    throw new BossRefuse($"le coup « {mot} » de la phase {section} est mal écrit : « <attaque>{Arobase}<temps du cycle> »", numero);
                }
                string attaque = mot.Substring(0, arobase);
                int temps = LireEntier(mot.Substring(arobase + 1), $"le temps du coup « {mot} » de la phase {section}", numero);
                if (temps < 0 || temps >= cycle)
                {
                    throw new BossRefuse($"le coup « {mot} » de la phase {section} tombe hors du cycle : de 0 à {cycle - 1}", numero);
                }
                var coup = new CoupDuBoss(attaque, temps);
                if (coups.Contains(coup))
                {
                    throw new BossRefuse($"le coup « {mot} » de la phase {section} est écrit deux fois", numero);
                }
                coups.Add(coup);
                coupsLus.Add((coup, section, numero));
            }
            return new PhaseDuBoss(section, vie, cycle, coups, numero);
        }

        // « renvoi <points> » ou « etourdissement <temps> » : un seul entier, positif ou nul.
        private static int LireReglage(string[] mots, int numero)
        {
            string nom = mots[0];
            if (mots.Length != 2)
            {
                throw new BossRefuse($"{nom} attend un seul nombre : « {nom} <n> »", numero);
            }
            int valeur = LireEntier(mots[1], nom, numero);
            if (valeur < 0)
            {
                throw new BossRefuse($"{nom} vaut {valeur} : il est positif ou nul, jamais négatif", numero);
            }
            return valeur;
        }

        // Un nombre entier, signe moins compris : le domaine se juge ensuite, pour que le refus dise « négatif ».
        private static int LireEntier(string mot, string dequoi, int numero)
        {
            if (!Entier.IsMatch(mot) || !int.TryParse(mot, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int valeur))
            {
                throw new BossRefuse($"{dequoi} : « {mot} » n'est pas un nombre entier", numero);
            }
            return valeur;
        }

        private static void PasDeuxFois(Dictionary<string, int> lignes, string nom, int numero)
        {
            if (lignes.TryGetValue(nom, out int premiere))
            {
                throw new BossRefuse($"{nom} est donné deux fois, déjà à la ligne {premiere}", numero);
            }
            lignes.Add(nom, numero);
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
