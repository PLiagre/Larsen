using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Le fichier du joueur : son répertoire, l'objet qu'il garde, ses victoires, les contraintes qu'il a prises et le lieu
    // qu'il a choisi, le texte que le cœur écrit (`EtatDuJoueur.Ecrire`).
    //   - Dans le jeu construit, il vit à côté des préférences du temps, dans le dossier de données du joueur ; dans
    //     l'éditeur en jeu (la capture comprise), dans le dossier `Temp` du projet, que chaque lancement d'Unity vide : ni
    //     l'éditeur ni la capture ne touchent le fichier du joueur de la machine. Hors du jeu (les tests), il n'y en a pas,
    //     sauf un chemin donné.
    //   - Absent, vide ou abîmé, c'est un départ : le répertoire de départ du butin, rien de gardé, et le journal le dit
    //     (`SAUVEGARDE : …`). Une ligne qui nomme un objet que le butin ne connaît plus est ignorée, et dite ; un objet
    //     gardé de trop pour la run reste connu sans être gardé, et c'est dit aussi ; une contrainte ou un lieu que le
    //     fichier de run ne déclare plus est ignoré, et dit : sans lieu, c'est le premier. Le reste se juge par le cœur,
    //     avec le fichier de run, sans rien corriger en silence. Un fichier écrit avant les victoires, les contraintes et les
    //     lieux se lit tel quel : 0 victoire, aucune contrainte, le premier lieu.
    //   - L'écriture crée le dossier ; un fichier qui ne s'écrit pas est dit au journal, et le jeu continue.
    public sealed class FichierDuJoueur
    {
        public const string NOM_DU_FICHIER = "joueur.txt";
        public const string MARQUE_DU_JOURNAL = "SAUVEGARDE : ";

        static readonly UTF8Encoding SansMarque = new UTF8Encoding(false);

        // Où le jeu enregistre l'état du joueur ; nul hors du jeu.
        public static string CheminParDefaut
        {
            get
            {
                if (!Application.isPlaying) return null;
                if (Application.isEditor) return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", NOM_DU_FICHIER));
                return Path.Combine(Application.persistentDataPath, NOM_DU_FICHIER);
            }
        }

        public string Chemin { get; }

        // Un fichier à `chemin` ; nul : nulle part, rien ne se lit ni ne s'écrit.
        public FichierDuJoueur(string chemin)
        {
            Chemin = chemin;
        }

        // L'état enregistré pour `butin`, ou le départ du butin si le fichier manque ou ne se lit pas. Une run de `plan`
        // garde au plus `plan.Garde` objets : les gardés de trop restent connus ; elle ne porte que les contraintes que
        // `plan` déclare. Sans plan, rien ne se garde et les contraintes ne se jugent pas. `lu` dit si le fichier a été lu.
        public EtatDuJoueur Lire(Butin butin, PlanDeRun plan, out bool lu)
        {
            if (butin == null) throw new ArgumentNullException(nameof(butin));
            lu = false;
            if (Chemin == null) return EtatDuJoueur.Depart(butin);
            if (!File.Exists(Chemin))
            {
                Debug.Log(MARQUE_DU_JOURNAL + "aucun fichier à " + Chemin + " : la partie part des objets de départ, rien de gardé");
                return EtatDuJoueur.Depart(butin);
            }
            string texte;
            try
            {
                texte = File.ReadAllText(Chemin, SansMarque);
            }
            catch (Exception e)
            {
                Debug.LogWarning(MARQUE_DU_JOURNAL + Chemin + " ne se lit pas (" + e.Message + ") : la partie part des objets de départ, rien de gardé");
                return EtatDuJoueur.Depart(butin);
            }
            try
            {
                string nettoye = Nettoyer(texte, butin, plan);
                var etat = plan != null ? EtatDuJoueur.Lire(nettoye, butin, plan) : EtatDuJoueur.Lire(nettoye, butin);
                lu = true;
                return etat;
            }
            catch (EtatRefuse refus)
            {
                Debug.LogWarning(MARQUE_DU_JOURNAL + Chemin + " est abîmé : " + refus.Raison + (refus.Ligne > 0 ? " (ligne " + refus.Ligne + ")" : "")
                    + " ; la partie part des objets de départ, rien de gardé");
                return EtatDuJoueur.Depart(butin);
            }
        }

        // Le texte sans les lignes qui nomment un objet que le butin ne connaît pas ni celles qui nomment une contrainte ou un
        // lieu que `plan` ne déclare pas, et avec les gardés au-delà de ce que `plan` laisse garder changés en objets connus ; chaque
        // retouche est dite au journal. Une ligne que ce tri ne comprend pas reste telle quelle : le cœur la refusera, avec
        // sa raison.
        string Nettoyer(string texte, Butin butin, PlanDeRun plan)
        {
            int garde = plan != null ? plan.Garde : 0;
            var lignes = texte.TrimStart('﻿').Split('\n');
            var gardes = 0;
            var nettoye = new StringBuilder();
            for (int i = 0; i < lignes.Length; i++)
            {
                string ligne = lignes[i];
                string utile = ligne;
                int diese = utile.IndexOf('#');
                if (diese >= 0) utile = utile.Substring(0, diese);
                var mots = utile.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                // Une ligne utile est une clé suivie d'un nom.
                bool cleEtNom = mots.Length == 1 + 1;
                if (cleEtNom && mots[0] == EtatDuJoueur.CleContrainte && plan != null && plan.Trouver(mots[1]) == null)
                {
                    Debug.LogWarning(MARQUE_DU_JOURNAL + "la contrainte « " + mots[1] + " » (ligne " + (i + 1) + " de " + Chemin + ") n'est plus dans le fichier de run : elle est ignorée");
                    nettoye.Append('\n');
                    continue;
                }
                if (cleEtNom && mots[0] == EtatDuJoueur.CleLieu && plan != null && plan.TrouverLeLieu(mots[1]) == null)
                {
                    Debug.LogWarning(MARQUE_DU_JOURNAL + "le lieu « " + mots[1] + " » (ligne " + (i + 1) + " de " + Chemin + ") n'est plus dans le fichier de run : il est ignoré, la run part du premier lieu");
                    nettoye.Append('\n');
                    continue;
                }
                if (cleEtNom && (mots[0] == EtatDuJoueur.CleConnu || mots[0] == EtatDuJoueur.CleGarde))
                {
                    if (butin.Trouver(mots[1]) == null)
                    {
                        Debug.LogWarning(MARQUE_DU_JOURNAL + "l'objet « " + mots[1] + " » (ligne " + (i + 1) + " de " + Chemin + ") n'est plus dans le butin : il est ignoré");
                        nettoye.Append('\n');
                        continue;
                    }
                    if (mots[0] == EtatDuJoueur.CleGarde && ++gardes > garde)
                    {
                        Debug.LogWarning(MARQUE_DU_JOURNAL + "l'objet « " + mots[1] + " » (ligne " + (i + 1) + " de " + Chemin + ") est gardé de trop : la run n'en garde que "
                            + garde + " ; il reste connu");
                        nettoye.Append(EtatDuJoueur.CleConnu).Append(' ').Append(mots[1]).Append('\n');
                        continue;
                    }
                }
                nettoye.Append(ligne).Append('\n');
            }
            return nettoye.ToString();
        }

        // Enregistre `etat` ; rien sans chemin. Un fichier qui ne s'écrit pas est dit au journal.
        public void Enregistrer(EtatDuJoueur etat)
        {
            if (etat == null) throw new ArgumentNullException(nameof(etat));
            if (Chemin == null) return;
            try
            {
                string dossier = Path.GetDirectoryName(Chemin);
                if (!string.IsNullOrEmpty(dossier)) Directory.CreateDirectory(dossier);
                File.WriteAllText(Chemin, etat.Ecrire(), SansMarque);
            }
            catch (Exception e)
            {
                Debug.LogWarning(MARQUE_DU_JOURNAL + Chemin + " ne s'écrit pas : " + e.Message);
            }
        }

        // Les objets d'une liste, dans l'ordre du butin, sans doublon.
        public static List<Objet> DansLOrdreDuButin(Butin butin, IEnumerable<Objet> objets)
        {
            var voulus = new List<Objet>(objets);
            var ranges = new List<Objet>();
            foreach (var objet in butin.Objets)
                if (voulus.Exists(o => ReferenceEquals(o, objet))) ranges.Add(objet);
            return ranges;
        }
    }
}
