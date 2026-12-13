using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Larsen
{
    // Les chiffres du banc de réglage, sans scène ni écran : chaque ligne des réglages du banc, son champ dans sa donnée,
    // le chiffre livré noté à la création, et le chiffre que la donnée porte maintenant. Changer un chiffre l'écrit dans la
    // donnée même : le héros, l'ennemi et la salle le lisent dès leur geste suivant, et un coup déjà parti garde les siens,
    // figés à sa pression.
    //   - Un chiffre reste dans ses bornes : jamais sous le minimum de sa ligne, jamais au-dessus de son maximum, ni du
    //     plafond que sa donnée porte pour lui.
    //   - Un cran ajoute ou retire le pas de la ligne, compté en décimal : dix crans de 0,01 font 0,1, et le chiffre revenu
    //     au livré lui est égal.
    //   - `Texte` écrit une ligne « asset.champ = valeur » par chiffre qui diffère du livré, en culture invariante, la valeur
    //     telle qu'elle se relit à l'identique ; `Relire` applique un tel texte. Une ligne illisible, un champ que la liste
    //     ne montre pas ou une valeur hors des bornes est dite au journal (« BANC : … ») et ignorée.
    //   - `RendreLesLivres` remet chaque donnée telle qu'elle était à la création.
    // Une ligne mal réglée (`Fautes`) ne se change pas et ne se relit pas.
    public sealed class ChiffresDuBanc
    {
        public const string SEPARATEUR = " = ";
        const char EGAL = '=';

        readonly LigneDuBanc[] lignes;
        readonly ChampDuBanc[] champs;
        readonly ChampDuBanc[] plafonds;
        readonly float[] livres;
        readonly List<string> fautes = new List<string>();

        public ChiffresDuBanc(ReglagesDuBanc reglages)
        {
            lignes = reglages != null && reglages.lignes != null ? reglages.lignes : Array.Empty<LigneDuBanc>();
            champs = new ChampDuBanc[lignes.Length];
            plafonds = new ChampDuBanc[lignes.Length];
            livres = new float[lignes.Length];
            if (lignes.Length == 0) fautes.Add("la liste du banc est vide");
            var cles = new HashSet<string>();
            for (int i = 0; i < lignes.Length; i++)
            {
                var l = lignes[i];
                champs[i] = ChampDuBanc.Resoudre(l.asset, l.champ, out string faute);
                if (champs[i] == null)
                {
                    fautes.Add("ligne " + (i + 1) + " : " + faute);
                    continue;
                }
                livres[i] = champs[i].Lire();
                if (!cles.Add(Cle(i))) fautes.Add("ligne " + (i + 1) + " : « " + Cle(i) + " » est déjà dans la liste");
                if (!string.IsNullOrEmpty(l.plafond))
                {
                    plafonds[i] = ChampDuBanc.Resoudre(l.asset, l.plafond, out string fauteDuPlafond);
                    if (plafonds[i] == null) fautes.Add("ligne " + (i + 1) + " : plafond inconnu : " + fauteDuPlafond);
                }
                if (!(l.pas > 0)) fautes.Add("ligne " + (i + 1) + " : le pas de « " + Cle(i) + " » n'est pas plus que 0");
                if (!(l.minimum > 0)) fautes.Add("ligne " + (i + 1) + " : le minimum de « " + Cle(i) + " » n'est pas plus que 0");
                if (!(l.maximum >= l.minimum)) fautes.Add("ligne " + (i + 1) + " : le maximum de « " + Cle(i) + " » est sous son minimum");
                if (plafonds[i] != null && l.maximum > plafonds[i].Lire())
                    fautes.Add("ligne " + (i + 1) + " : le maximum de « " + Cle(i) + " » (" + Ecrire(l.maximum) + ") dépasse le plafond « " + l.plafond + " » (" + Ecrire(plafonds[i].Lire()) + ")");
                if (livres[i] < l.minimum || livres[i] > Maximum(i))
                    fautes.Add("ligne " + (i + 1) + " : le livré de « " + Cle(i) + " » (" + Ecrire(livres[i]) + ") est hors de ses bornes");
            }
        }

        public int Nombre => lignes.Length;
        public LigneDuBanc Ligne(int i) => lignes[i];
        // Vrai si la ligne `i` mène à un chiffre de sa donnée.
        public bool Resolue(int i) => champs[i] != null;
        // Le nom de la ligne `i` dans le fichier : le nom de la donnée, un point, le chemin du champ.
        public string Cle(int i) => (lignes[i].asset != null ? lignes[i].asset.name : "") + "." + lignes[i].champ;
        public float Livre(int i) => livres[i];
        // Le chiffre que la donnée porte maintenant ; le livré pour une ligne non résolue.
        public float Valeur(int i) => champs[i] != null ? champs[i].Lire() : livres[i];
        public bool Change(int i) => champs[i] != null && Valeur(i) != livres[i];
        // Le plus grand chiffre permis : le maximum de la ligne, ramené sous le plafond de sa donnée.
        public float Maximum(int i) => plafonds[i] != null ? Mathf.Min(lignes[i].maximum, plafonds[i].Lire()) : lignes[i].maximum;
        public float Minimum(int i) => lignes[i].minimum;

        // Ce qui empêche la liste de servir : une liste vide, un champ ou un plafond inconnu, un pas ou un minimum qui n'est pas
        // plus que 0, un maximum sous le minimum ou au-dessus du plafond, un livré hors de ses bornes, une ligne en double.
        public List<string> Fautes() => new List<string>(fautes);

        // Change le chiffre de la ligne `i` de `crans` pas, dans ses bornes. Faux si rien n'a changé.
        public bool Changer(int i, int crans)
        {
            if (i < 0 || i >= lignes.Length || champs[i] == null || crans == 0 || !(lignes[i].pas > 0)) return false;
            float avant = Valeur(i);
            float voulu = (float)((decimal)avant + crans * (decimal)lignes[i].pas);
            float apres = Mathf.Clamp(voulu, lignes[i].minimum, Mathf.Max(lignes[i].minimum, Maximum(i)));
            if (apres == avant) return false;
            champs[i].Ecrire(apres);
            return true;
        }

        // Une ligne « asset.champ = valeur » par chiffre qui diffère du livré, dans l'ordre de la liste ; vide si aucun.
        public string Texte()
        {
            var texte = new StringBuilder();
            for (int i = 0; i < lignes.Length; i++)
                if (Change(i)) texte.Append(Cle(i)).Append(SEPARATEUR).Append(Ecrire(Valeur(i))).Append('\n');
            return texte.ToString();
        }

        // Applique `texte` ligne par ligne ; rend le nombre de chiffres posés. Une ligne vide ne compte pas ; une ligne
        // illisible, un champ que la liste ne montre pas, une valeur hors des bornes est dite au journal et ignorée.
        public int Relire(string texte)
        {
            if (string.IsNullOrEmpty(texte)) return 0;
            int poses = 0;
            var rangees = texte.Split('\n');
            for (int n = 0; n < rangees.Length; n++)
            {
                string rangee = rangees[n].Trim();
                if (rangee.Length == 0) continue;
                int egal = rangee.IndexOf(EGAL);
                if (egal <= 0
                    || !float.TryParse(rangee.Substring(egal + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float valeur)
                    || float.IsNaN(valeur) || float.IsInfinity(valeur))
                {
                    Debug.LogWarning("BANC : ligne " + (n + 1) + " illisible, ignorée : « " + rangee + " »");
                    continue;
                }
                string cle = rangee.Substring(0, egal).Trim();
                int i = Trouver(cle);
                if (i < 0)
                {
                    Debug.LogWarning("BANC : ligne " + (n + 1) + " : champ inconnu du banc, ignoré : « " + cle + " »");
                    continue;
                }
                if (valeur < Minimum(i) || valeur > Maximum(i))
                {
                    Debug.LogWarning("BANC : ligne " + (n + 1) + " : « " + cle + " » vaut " + Ecrire(valeur) + ", hors de ses bornes ["
                        + Ecrire(Minimum(i)) + " ; " + Ecrire(Maximum(i)) + "], ignorée");
                    continue;
                }
                champs[i].Ecrire(valeur);
                poses++;
            }
            return poses;
        }

        // Écrit `Texte` dans le fichier `chemin`, à la place de ce qu'il portait.
        public void EcrireLeFichier(string chemin) => File.WriteAllText(chemin, Texte(), new UTF8Encoding(false));

        // Relit le fichier `chemin` et l'applique ; faux s'il n'existe pas : les chiffres restent ce qu'ils sont.
        public bool RelireLeFichier(string chemin)
        {
            if (string.IsNullOrEmpty(chemin) || !File.Exists(chemin)) return false;
            Relire(File.ReadAllText(chemin));
            return true;
        }

        // Remet chaque chiffre au livré.
        public void RendreLesLivres()
        {
            for (int i = 0; i < lignes.Length; i++)
                if (champs[i] != null) champs[i].Ecrire(livres[i]);
        }

        // La ligne dont la clé est `cle`, parmi celles qui sont résolues ; -1 sinon.
        int Trouver(string cle)
        {
            for (int i = 0; i < lignes.Length; i++)
                if (champs[i] != null && Cle(i) == cle) return i;
            return -1;
        }

        // Un chiffre tel qu'il se relit à l'identique, en culture invariante.
        public static string Ecrire(float valeur) => valeur.ToString("R", CultureInfo.InvariantCulture);
    }
}
