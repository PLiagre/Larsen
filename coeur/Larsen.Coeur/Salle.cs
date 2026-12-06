using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Larsen.Coeur
{
    /// <summary>
    /// Un ennemi d'une vague : son type, et l'entrée de la salle par laquelle il arrive. Sans entrée
    /// nommée (<c>null</c>), le jeu choisit.
    /// </summary>
    public readonly struct EnnemiDeVague
    {
        public string Type { get; }

        public string? Entree { get; }

        public EnnemiDeVague(string type, string? entree)
        {
            Type = type;
            Entree = entree;
        }

        public override string ToString() => Entree == null ? Type : Type + Salle.MarqueDeLEntree + Entree;
    }

    /// <summary>
    /// Une vague : ses ennemis, et ce qui la fait partir. Elle part la première des deux fois où
    /// <see cref="TempsApres"/> temps sont passés depuis le départ de la vague précédente (depuis
    /// l'ouverture de la salle pour la première), ou où il reste au plus
    /// <see cref="EnnemisRestants"/> ennemis. Un déclencheur absent vaut -1 ; une vague en a au moins un.
    /// </summary>
    public sealed class Vague
    {
        public IReadOnlyList<EnnemiDeVague> Ennemis { get; }

        /// <summary>Les temps du morceau après le départ de la vague précédente ; -1 sans ce déclencheur.</summary>
        public int TempsApres { get; }

        /// <summary>Le nombre d'ennemis restants, au plus, qui fait partir la vague ; -1 sans ce déclencheur.</summary>
        public int EnnemisRestants { get; }

        /// <summary>La ligne du texte qui décrit la vague, comptée à partir de 1.</summary>
        public int Ligne { get; }

        internal Vague(IReadOnlyList<EnnemiDeVague> ennemis, int tempsApres, int ennemisRestants, int ligne)
        {
            Ennemis = ennemis;
            TempsApres = tempsApres;
            EnnemisRestants = ennemisRestants;
            Ligne = ligne;
        }
    }

    /// <summary>
    /// Une salle : la suite de ses vagues, dans l'ordre où elles partent. Une salle lue est valide :
    /// tout ce qui la rendrait fausse est refusé à la lecture, avec sa raison et sa ligne.
    /// </summary>
    /// <remarks>
    /// Le format, un texte UTF-8 d'une vague par ligne, est écrit dans docs/REGLES.md, section
    /// « Les salles ».
    /// </remarks>
    public sealed class Salle
    {
        public const string CleVague = "vague";
        public const string DeclencheurApres = "apres";
        public const string DeclencheurRestants = "restants";
        public const char Separateur = ':';
        public const char MarqueDeLEntree = '@';

        private readonly Vague[] _vagues;

        public IReadOnlyList<Vague> Vagues => _vagues;

        /// <summary>Le nombre d'ennemis de toutes les vagues.</summary>
        public int NombreDEnnemis { get; }

        private Salle(Vague[] vagues)
        {
            _vagues = vagues;
            int ennemis = 0;
            foreach (Vague vague in vagues)
            {
                ennemis += vague.Ennemis.Count;
            }
            NombreDEnnemis = ennemis;
        }

        /// <summary>Lit un fichier de salle, en UTF-8 ; un fichier absent est refusé.</summary>
        public static Salle LireFichier(string chemin, IReadOnlyCollection<string>? typesConnus = null, IReadOnlyCollection<string>? entreesConnues = null)
        {
            if (!File.Exists(chemin))
            {
                throw new SalleRefusee($"le fichier {chemin} est introuvable");
            }
            return Lire(File.ReadAllText(chemin, Encoding.UTF8), typesConnus, entreesConnues);
        }

        /// <summary>
        /// Lit le texte d'une salle, ou la refuse avec sa raison et sa ligne. Avec
        /// <paramref name="typesConnus"/>, un type d'ennemi hors de la liste est refusé ; avec
        /// <paramref name="entreesConnues"/>, une entrée hors de la liste aussi. Sans liste, les noms ne
        /// sont pas jugés.
        /// </summary>
        public static Salle Lire(string texte, IReadOnlyCollection<string>? typesConnus = null, IReadOnlyCollection<string>? entreesConnues = null)
        {
            if (texte == null)
            {
                throw new ArgumentNullException(nameof(texte));
            }
            var vagues = new List<Vague>();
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
                vagues.Add(LireVague(ligne, numero, vagues.Count + 1, typesConnus, entreesConnues));
            }
            if (vagues.Count == 0)
            {
                throw new SalleRefusee("la salle est vide : aucune vague");
            }
            return new Salle(vagues.ToArray());
        }

        /// <summary>
        /// Le temps où chaque vague part si aucun ennemi ne tombe jamais, compté depuis l'ouverture de la
        /// salle : c'est le plus tard qu'elle puisse partir. -1 pour une vague qui n'attend que des
        /// ennemis tombés, et pour celles qui la suivent : sans ennemi tombé, elles ne partent pas.
        /// </summary>
        public IReadOnlyList<long> DepartsAuPlusTard() => DepartsAuPlusTard(1m);

        /// <summary>
        /// Le même relevé quand le délai de chaque vague sauf la première est pressé par
        /// <paramref name="facteurDeDelai"/> (plus grand que 0, au plus 1) : multiplié, arrondi au temps
        /// supérieur, jamais sous 1. La première vague garde son délai.
        /// </summary>
        public IReadOnlyList<long> DepartsAuPlusTard(decimal facteurDeDelai)
        {
            // Le calcul lève lui-même sur un facteur hors de ]0, 1], même pour une salle sans délai.
            ChiffresDesContraintes.DelaiPresse(0, facteurDeDelai);
            var temps = new long[_vagues.Length];
            long precedent = 0;
            int entres = 0;
            bool bloquee = false;
            for (int i = 0; i < _vagues.Length; i++)
            {
                Vague vague = _vagues[i];
                if (!bloquee && vague.EnnemisRestants >= 0 && entres <= vague.EnnemisRestants)
                {
                    temps[i] = precedent;
                }
                else if (!bloquee && vague.TempsApres >= 0)
                {
                    temps[i] = precedent + (i == 0 ? vague.TempsApres : ChiffresDesContraintes.DelaiPresse(vague.TempsApres, facteurDeDelai));
                }
                else
                {
                    bloquee = true;
                    temps[i] = -1;
                    continue;
                }
                precedent = temps[i];
                entres += vague.Ennemis.Count;
            }
            return temps;
        }

        // Une ligne de vague : « vague [apres N] [restants N] : type[@entrée] … ».
        private static Vague LireVague(string ligne, int numero, int rang, IReadOnlyCollection<string>? typesConnus, IReadOnlyCollection<string>? entreesConnues)
        {
            int deuxPoints = ligne.IndexOf(Separateur);
            string gauche = deuxPoints >= 0 ? ligne.Substring(0, deuxPoints) : ligne;
            string[] mots = gauche.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (mots[0] != CleVague)
            {
                throw new SalleRefusee($"la clé « {mots[0]} » est inconnue : une salle n'a que des lignes {CleVague}", numero);
            }
            if (deuxPoints < 0)
            {
                throw new SalleRefusee($"la vague {rang} n'a pas de « {Separateur} » entre ses déclencheurs et ses ennemis", numero);
            }

            int tempsApres = -1;
            int ennemisRestants = -1;
            for (int m = 1; m < mots.Length; m += 2)
            {
                string declencheur = mots[m];
                if (declencheur != DeclencheurApres && declencheur != DeclencheurRestants)
                {
                    throw new SalleRefusee($"le déclencheur « {declencheur} » de la vague {rang} est inconnu : une vague part {DeclencheurApres} un nombre de temps, ou quand il reste ({DeclencheurRestants}) un nombre d'ennemis", numero);
                }
                bool apres = declencheur == DeclencheurApres;
                if ((apres ? tempsApres : ennemisRestants) >= 0)
                {
                    throw new SalleRefusee($"le déclencheur {declencheur} de la vague {rang} est donné deux fois", numero);
                }
                if (m + 1 >= mots.Length)
                {
                    throw new SalleRefusee($"le déclencheur {declencheur} de la vague {rang} est sans valeur", numero);
                }
                int valeur = EntierPositifOuNul(mots[m + 1], declencheur, rang, numero);
                if (apres)
                {
                    tempsApres = valeur;
                }
                else
                {
                    ennemisRestants = valeur;
                }
            }
            if (tempsApres < 0 && ennemisRestants < 0)
            {
                throw new SalleRefusee($"la vague {rang} ne peut jamais partir : elle n'a ni {DeclencheurApres} (un nombre de temps) ni {DeclencheurRestants} (un nombre d'ennemis)", numero);
            }

            string[] noms = ligne.Substring(deuxPoints + 1).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (noms.Length == 0)
            {
                throw new SalleRefusee($"la vague {rang} n'a aucun ennemi", numero);
            }
            var ennemis = new EnnemiDeVague[noms.Length];
            for (int n = 0; n < noms.Length; n++)
            {
                ennemis[n] = LireEnnemi(noms[n], rang, numero, typesConnus, entreesConnues);
            }
            return new Vague(ennemis, tempsApres, ennemisRestants, numero);
        }

        private static int EntierPositifOuNul(string mot, string declencheur, int rang, int numero)
        {
            bool chiffres = mot.Length > 0;
            foreach (char c in mot)
            {
                chiffres &= c >= '0' && c <= '9';
            }
            if (!chiffres || !int.TryParse(mot, NumberStyles.None, CultureInfo.InvariantCulture, out int valeur))
            {
                throw new SalleRefusee($"la valeur « {mot} » du déclencheur {declencheur} de la vague {rang} n'est pas un entier positif ou nul", numero);
            }
            return valeur;
        }

        // « type » ou « type@entrée » : des lettres, des chiffres, des tirets et des tirets bas.
        private static EnnemiDeVague LireEnnemi(string mot, int rang, int numero, IReadOnlyCollection<string>? typesConnus, IReadOnlyCollection<string>? entreesConnues)
        {
            int marque = mot.IndexOf(MarqueDeLEntree);
            string type = marque >= 0 ? mot.Substring(0, marque) : mot;
            string? entree = marque >= 0 ? mot.Substring(marque + 1) : null;
            if (!EstUnNom(type) || (entree != null && !EstUnNom(entree)))
            {
                throw new SalleRefusee($"l'ennemi « {mot} » de la vague {rang} est mal écrit : un type, ou un type et son entrée (type{MarqueDeLEntree}entrée), en lettres, chiffres et tirets", numero);
            }
            if (typesConnus != null && !Contient(typesConnus, type))
            {
                throw new SalleRefusee($"le type d'ennemi « {type} » de la vague {rang} est inconnu : le jeu connaît {string.Join(", ", typesConnus)}", numero);
            }
            if (entree != null && entreesConnues != null && !Contient(entreesConnues, entree))
            {
                throw new SalleRefusee($"l'entrée « {entree} » de la vague {rang} est inconnue : la salle a {string.Join(", ", entreesConnues)}", numero);
            }
            return new EnnemiDeVague(type, entree);
        }

        private static bool EstUnNom(string mot)
        {
            if (mot.Length == 0)
            {
                return false;
            }
            foreach (char c in mot)
            {
                if (!char.IsLetterOrDigit(c) && c != '-' && c != '_')
                {
                    return false;
                }
            }
            return true;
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
