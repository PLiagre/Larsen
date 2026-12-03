using System;
using System.Collections.Generic;
using System.Text;

namespace Larsen.Coeur
{
    /// <summary>
    /// L'état d'un joueur entre deux runs : son répertoire, les objets que le seuil peut lui donner, et les
    /// objets qu'il garde, que la run suivante part en portant. Les gardés font partie du répertoire, au plus un
    /// par emplacement. Les deux listes suivent l'ordre des objets du butin, et l'état s'écrit et se relit comme
    /// un texte, sans rien corriger en silence.
    /// </summary>
    /// <remarks>
    /// Le format est écrit dans docs/REGLES.md, section « Le butin », sous-section « Le répertoire ».
    /// </remarks>
    public sealed class EtatDuJoueur
    {
        public const string CleConnu = "connu";
        public const string CleGarde = "garde";

        private readonly Objet[] _repertoire;
        private readonly Objet[] _gardes;

        public Butin Butin { get; }

        /// <summary>Les objets connus, dans l'ordre du butin, jamais vide ; les objets gardés en font partie.</summary>
        public IReadOnlyList<Objet> Repertoire => _repertoire;

        /// <summary>Les objets gardés, dans l'ordre du butin, au plus un par emplacement, chacun connu.</summary>
        public IReadOnlyList<Objet> Gardes => _gardes;

        /// <summary>
        /// Un état du butin donné. Ce qui est faux est une faute de l'appelant : un objet nul ou d'un autre butin,
        /// un répertoire vide, un objet donné deux fois, un gardé hors du répertoire, deux gardés du même emplacement.
        /// </summary>
        public EtatDuJoueur(Butin butin, IEnumerable<Objet> repertoire, IEnumerable<Objet> gardes)
        {
            Butin = butin ?? throw new ArgumentNullException(nameof(butin));
            if (repertoire == null)
            {
                throw new ArgumentNullException(nameof(repertoire));
            }
            if (gardes == null)
            {
                throw new ArgumentNullException(nameof(gardes));
            }
            var connus = new List<Objet>();
            foreach (Objet objet in repertoire)
            {
                VerifierUnObjet(butin, objet, connus, nameof(repertoire), "le répertoire");
                connus.Add(objet);
            }
            if (connus.Count == 0)
            {
                throw new ArgumentException("le répertoire est vide : un joueur connaît au moins un objet", nameof(repertoire));
            }
            var gardesRecus = new List<Objet>();
            var emplacements = new Objet?[butin.Emplacements.Count];
            foreach (Objet objet in gardes)
            {
                VerifierUnObjet(butin, objet, gardesRecus, nameof(gardes), "les gardés");
                if (!Contient(connus, objet))
                {
                    throw new ArgumentException($"l'objet gardé {objet.Nom} n'est pas dans le répertoire : on ne garde que ce qu'on connaît", nameof(gardes));
                }
                Objet? deja = emplacements[objet.IndiceDeLEmplacement];
                if (deja != null)
                {
                    throw new ArgumentException($"deux objets gardés pour l'emplacement {objet.Emplacement} : {deja.Nom} et {objet.Nom}", nameof(gardes));
                }
                emplacements[objet.IndiceDeLEmplacement] = objet;
                gardesRecus.Add(objet);
            }
            _repertoire = DansLOrdreDuButin(butin, connus);
            _gardes = DansLOrdreDuButin(butin, gardesRecus);
        }

        /// <summary>L'état de la première run : le répertoire est le départ du butin, rien n'est gardé.</summary>
        public static EtatDuJoueur Depart(Butin butin)
        {
            if (butin == null)
            {
                throw new ArgumentNullException(nameof(butin));
            }
            return new EtatDuJoueur(butin, butin.Depart, new Objet[0]);
        }

        /// <summary>Vrai si l'objet est dans le répertoire ; la recherche se fait par identité.</summary>
        public bool Connait(Objet objet) => Contient(_repertoire, objet);

        /// <summary>
        /// Écrit l'état : une ligne par objet connu, dans l'ordre du butin, <c>garde &lt;nom&gt;</c> pour un objet
        /// gardé et <c>connu &lt;nom&gt;</c> pour un autre, chacune finie par un saut de ligne.
        /// </summary>
        public string Ecrire()
        {
            var texte = new StringBuilder();
            foreach (Objet objet in _repertoire)
            {
                texte.Append(Contient(_gardes, objet) ? CleGarde : CleConnu).Append(' ').Append(objet.Nom).Append('\n');
            }
            return texte.ToString();
        }

        /// <summary>Relit un état écrit par <see cref="Ecrire"/> pour ce butin, ou le refuse avec sa raison et sa ligne.</summary>
        public static EtatDuJoueur Lire(string texte, Butin butin)
        {
            if (texte == null)
            {
                throw new ArgumentNullException(nameof(texte));
            }
            if (butin == null)
            {
                throw new ArgumentNullException(nameof(butin));
            }
            var connus = new List<Objet>();
            var gardes = new List<Objet>();
            var lignesDesNoms = new Dictionary<string, int>();
            var gardesParEmplacement = new Objet?[butin.Emplacements.Count];
            var lignesDesGardes = new int[butin.Emplacements.Count];
            bool utile = false;
            string[] lignes = texte.TrimStart('﻿').Split('\n');
            for (int i = 0; i < lignes.Length; i++)
            {
                int numero = i + 1;
                string ligne = lignes[i].Trim();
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
                utile = true;
                string cle = mots[0];
                if (cle != CleConnu && cle != CleGarde)
                {
                    throw new EtatRefuse($"la clé « {cle} » est inconnue : un état n'a que des lignes {CleConnu} et {CleGarde}", numero);
                }
                if (mots.Length < 2)
                {
                    throw new EtatRefuse($"la ligne {cle} n'a pas de nom : « {cle} <nom> »", numero);
                }
                if (mots.Length > 2)
                {
                    throw new EtatRefuse($"la ligne {cle} nomme {mots.Length - 1} objets : un seul nom par ligne", numero);
                }
                string nom = mots[1];
                Objet? objet = butin.Trouver(nom);
                if (objet == null)
                {
                    throw new EtatRefuse($"l'objet « {nom} » est inconnu : le butin ne le porte pas", numero);
                }
                if (lignesDesNoms.TryGetValue(nom, out int premiere))
                {
                    throw new EtatRefuse($"l'objet « {nom} » est nommé deux fois, déjà à la ligne {premiere}", numero);
                }
                lignesDesNoms.Add(nom, numero);
                if (cle == CleGarde)
                {
                    Objet? deja = gardesParEmplacement[objet.IndiceDeLEmplacement];
                    if (deja != null)
                    {
                        throw new EtatRefuse($"deux objets gardés pour l'emplacement {objet.Emplacement} : {deja.Nom} (ligne {lignesDesGardes[objet.IndiceDeLEmplacement]}) et {nom}", numero);
                    }
                    gardesParEmplacement[objet.IndiceDeLEmplacement] = objet;
                    lignesDesGardes[objet.IndiceDeLEmplacement] = numero;
                    gardes.Add(objet);
                }
                connus.Add(objet);
            }
            if (!utile)
            {
                throw new EtatRefuse("l'état est vide : ni objet connu ni objet gardé");
            }
            return new EtatDuJoueur(butin, connus, gardes);
        }

        // Un objet reçu doit exister, venir de ce butin et n'être pas déjà dans la liste en cours.
        private static void VerifierUnObjet(Butin butin, Objet objet, List<Objet> deja, string parametre, string liste)
        {
            if (objet == null)
            {
                throw new ArgumentNullException(parametre, $"{liste} contient un objet nul");
            }
            if (!Contient(butin.Objets, objet))
            {
                throw new ArgumentException($"l'objet {objet.Nom} de {liste} ne vient pas du butin de cet état", parametre);
            }
            if (Contient(deja, objet))
            {
                throw new ArgumentException($"l'objet {objet.Nom} est donné deux fois dans {liste}", parametre);
            }
        }

        // Les objets de la liste, dans l'ordre des objets du butin.
        private static Objet[] DansLOrdreDuButin(Butin butin, List<Objet> objets)
        {
            var rangees = new List<Objet>();
            foreach (Objet objet in butin.Objets)
            {
                if (Contient(objets, objet))
                {
                    rangees.Add(objet);
                }
            }
            return rangees.ToArray();
        }

        private static bool Contient(IReadOnlyList<Objet> objets, Objet objet)
        {
            foreach (Objet autre in objets)
            {
                if (ReferenceEquals(autre, objet))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
