using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Larsen
{
    // Le contrôle d'un dossier de modèle (`Assets/Larsen/Modeles/<nom>/`) : il rend le nom du dossier, son verdict et ses
    // raisons, chacune nommée. Un dossier est refusé :
    //   - sans `provenance.txt`, ou si la provenance ne dit pas l'outil, la formule ou la date (AAAA-MM-JJ) : les droits
    //     d'un modèle tiennent à la formule sous laquelle il a été créé ;
    //   - sans son corps `<nom>.fbx`, ou si un autre fichier FBX ne suit pas `<nom>@<geste>.fbx` ;
    //   - si un fichier n'a aucun squelette (ni rendu pesé sur des os, ni os dans sa description), s'il lui manque un os
    //     qu'Unity exige d'un humanoïde (chaque os manquant est nommé), ou si son avatar n'est pas un humanoïde valide ;
    //   - si un rendu ne porte pas la matière à contours.
    // Chaque contrôle est une fonction pure de ce qu'on lui donne (un texte, des noms, un modèle et sa description) : un
    // squelette privé d'un os se juge sans fabriquer de fichier.
    //   Unity -batchmode -projectPath unity -executeMethod Larsen.ControleDesModeles.Controler -larsenReleve <fichier>
    // écrit une ligne par dossier de `Modeles/`, puis celle du modèle actuel du héros passé par le contrôle d'un corps, et
    // sort 0 si tous les dossiers sont acceptés, 1 sinon, 2 s'il n'a pas pu écrire.
    public static class ControleDesModeles
    {
        public const string FICHIER_DE_PROVENANCE = "provenance.txt";
        public const string HEROS_ACTUEL = "Assets/Larsen/Assets/3d/heros/heros-guerrier.fbx";
        public const string AUCUN_SQUELETTE = "aucun squelette";
        static readonly string[] CLES_DE_PROVENANCE = { "outil", "formule", "date" };
        static readonly Regex LIGNE_DE_PROVENANCE = new Regex(@"^\s*([^:#]+?)\s*:\s*(.*?)\s*$");
        static readonly Regex NOM_DE_GESTE = new Regex(@"^[a-z0-9][a-z0-9_-]*$");

        public sealed class Verdict
        {
            public string nom;
            public List<string> raisons = new List<string>();
            public bool Accepte => raisons.Count == 0;
            public string Ligne => nom + " : " + (Accepte ? "accepté" : "refusé, " + string.Join(" ; ", raisons));
        }

        // Ce que la provenance ne dit pas ; `texte` nul veut dire que le fichier manque.
        public static List<string> FautesDeLaProvenance(string texte)
        {
            if (texte == null) return new List<string> { "aucune provenance (" + FICHIER_DE_PROVENANCE + ") : l'outil, la formule et la date de création manquent" };
            var valeurs = new Dictionary<string, string>();
            foreach (var brute in texte.Split('\n'))
            {
                string ligne = brute.Trim();
                if (ligne.Length == 0 || ligne.StartsWith("#")) continue;
                var m = LIGNE_DE_PROVENANCE.Match(ligne);
                if (m.Success) valeurs[m.Groups[1].Value.ToLowerInvariant()] = m.Groups[2].Value;
            }
            var fautes = new List<string>();
            foreach (var cle in CLES_DE_PROVENANCE)
                if (!valeurs.TryGetValue(cle, out string valeur) || valeur.Length == 0)
                    fautes.Add("la provenance ne dit pas « " + cle + " »");
            if (valeurs.TryGetValue("date", out string date) && date.Length > 0
                && !DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                fautes.Add("la date de la provenance, « " + date + " », ne s'écrit pas AAAA-MM-JJ");
            return fautes;
        }

        // Ce que les fichiers FBX du dossier `nom` ont de faux : le corps qui manque, et chaque nom qui ne suit pas la règle.
        public static List<string> FautesDesFichiers(string nom, IEnumerable<string> fichiers)
        {
            var fautes = new List<string>();
            var liste = fichiers.ToList();
            if (!liste.Any(f => string.Equals(f, nom + ".fbx", StringComparison.OrdinalIgnoreCase)))
                fautes.Add("aucun corps (" + nom + ".fbx)");
            foreach (var fichier in liste)
            {
                if (string.Equals(fichier, nom + ".fbx", StringComparison.OrdinalIgnoreCase)) continue;
                string sans = Path.GetFileNameWithoutExtension(fichier);
                bool suit = sans.StartsWith(nom + "@", StringComparison.Ordinal) && NOM_DE_GESTE.IsMatch(sans.Substring(nom.Length + 1));
                if (!suit) fautes.Add("« " + fichier + " » ne suit pas " + nom + "@<geste>.fbx");
            }
            return fautes;
        }

        // Ce que le squelette d'un modèle a de faux : `modele` est le fichier chargé, `description` ce que son import relie,
        // `avatar` l'avatar que l'import en a tiré (nul s'il n'y en a pas).
        public static List<string> FautesDuSquelette(GameObject modele, HumanDescription description, Avatar avatar)
        {
            var os = new HashSet<string>();
            if (modele != null)
                foreach (var rendu in modele.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    foreach (var unOs in rendu.bones)
                        if (unOs != null) os.Add(unOs.name);
            string racine = modele != null ? modele.name : null;
            foreach (var unOs in description.skeleton ?? new SkeletonBone[0])
                if (!string.IsNullOrEmpty(unOs.name) && unOs.name != racine) os.Add(unOs.name);
            if (os.Count == 0) return new List<string> { AUCUN_SQUELETTE };

            var transforms = modele != null ? new HashSet<string>(modele.GetComponentsInChildren<Transform>(true).Select(t => t.name)) : new HashSet<string>();
            var relies = new Dictionary<string, string>();
            foreach (var h in description.human ?? new HumanBone[0])
                if (!string.IsNullOrEmpty(h.boneName)) relies[h.humanName] = h.boneName;

            var fautes = new List<string>();
            var manquants = new List<string>();
            for (int i = 0; i < HumanTrait.BoneCount; i++)
            {
                if (!HumanTrait.RequiredBone(i)) continue;
                string humain = HumanTrait.BoneName[i];
                if (!relies.TryGetValue(humain, out string nom) || !transforms.Contains(nom)) manquants.Add(humain);
            }
            if (manquants.Count > 0) fautes.Add("il manque les os exigés d'un humanoïde : " + string.Join(", ", manquants));
            if (avatar == null) fautes.Add("aucun avatar : le fichier n'est pas importé en humanoïde");
            else if (!avatar.isValid || !avatar.isHuman) fautes.Add("l'avatar « " + avatar.name + " » n'est pas un humanoïde valide");
            return fautes;
        }

        // Chaque rendu du modèle qui ne porte pas la matière à contours, nommé avec sa matière.
        public static List<string> FautesDuRendu(GameObject modele)
        {
            var fautes = new List<string>();
            if (modele == null) return fautes;
            foreach (var rendu in modele.GetComponentsInChildren<Renderer>(true))
            {
                var hors = rendu.sharedMaterials
                    .Where(m => m == null || m.shader == null || m.shader.name != RenduAContours.NOM_DU_SHADER)
                    .Select(m => m == null ? "une case vide" : "« " + m.name + " » (" + (m.shader != null ? m.shader.name : "sans shader") + ")")
                    .ToList();
                if (hors.Count > 0)
                    fautes.Add("le rendu « " + rendu.name + " » ne porte pas la matière à contours : " + string.Join(", ", hors));
            }
            return fautes;
        }

        // Ce qu'un fichier FBX importé a de faux ; `estLeCorps` exige en plus au moins un rendu pesé sur des os. Sans
        // squelette, rien d'autre n'est jugé : le modèle n'entre pas.
        static List<string> FautesDuFichier(string chemin, bool estLeCorps)
        {
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(chemin);
            if (modele == null) return new List<string> { "ne se charge pas" };
            var importeur = AssetImporter.GetAtPath(chemin) as ModelImporter;
            var description = importeur != null ? importeur.humanDescription : new HumanDescription();
            var avatar = AssetDatabase.LoadAllAssetsAtPath(chemin).OfType<Avatar>().FirstOrDefault();
            var fautes = FautesDuSquelette(modele, description, avatar);
            if (fautes.Contains(AUCUN_SQUELETTE)) return fautes;
            if (estLeCorps && !modele.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.bones.Length > 0))
                fautes.Add("le corps n'a aucun rendu pesé sur son squelette");
            fautes.AddRange(FautesDuRendu(modele));
            return fautes;
        }

        // Le verdict d'un fichier seul, contrôlé comme le corps d'un personnage : son nom est celui du fichier.
        public static Verdict ControlerLeCorps(string chemin)
        {
            var verdict = new Verdict { nom = Path.GetFileNameWithoutExtension(chemin) };
            verdict.raisons.AddRange(FautesDuFichier(chemin, true));
            return verdict;
        }

        // Le verdict du dossier `dossier` (un chemin d'asset, « Assets/Larsen/Modeles/<nom> »). Une raison qui tient à un
        // fichier commence par son nom.
        public static Verdict ControlerLeDossier(string dossier)
        {
            string nom = Path.GetFileName(dossier.TrimEnd('/'));
            var verdict = new Verdict { nom = nom };
            string provenance = Path.Combine(dossier, FICHIER_DE_PROVENANCE);
            verdict.raisons.AddRange(FautesDeLaProvenance(File.Exists(provenance) ? File.ReadAllText(provenance) : null));

            var fichiers = Directory.Exists(dossier)
                ? Directory.GetFiles(dossier).Select(Path.GetFileName).Where(f => f.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal).ToList()
                : new List<string>();
            verdict.raisons.AddRange(FautesDesFichiers(nom, fichiers));
            foreach (var fichier in fichiers)
            {
                bool estLeCorps = string.Equals(fichier, nom + ".fbx", StringComparison.OrdinalIgnoreCase);
                foreach (var faute in FautesDuFichier(dossier + "/" + fichier, estLeCorps))
                    verdict.raisons.Add(fichier + " : " + faute);
            }
            return verdict;
        }

        // Les dossiers de personnage de `Modeles/`, en chemins d'asset, dans l'ordre de leur nom.
        public static List<string> DossiersDeModeles()
        {
            if (!Directory.Exists(ImportDesModeles.DOSSIER)) return new List<string>();
            return Directory.GetDirectories(ImportDesModeles.DOSSIER)
                .Select(d => ImportDesModeles.DOSSIER + "/" + Path.GetFileName(d))
                .OrderBy(d => d, StringComparer.Ordinal)
                .ToList();
        }

        // La commande : le relevé écrit dans le fichier de `-larsenReleve`, et redit au journal.
        public static void Controler()
        {
            var arguments = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(arguments, "-larsenReleve");
            string chemin = i >= 0 && i + 1 < arguments.Length ? arguments[i + 1] : null;
            var dossiers = DossiersDeModeles();
            var verdicts = dossiers.Select(ControlerLeDossier).ToList();
            var lignes = verdicts.Select(v => v.Ligne).ToList();
            lignes.Add(ControlerLeCorps(HEROS_ACTUEL).Ligne);
            foreach (var ligne in lignes) Debug.Log("MODELES : " + ligne);
            int code = dossiers.Count > 0 && verdicts.All(v => v.Accepte) ? 0 : 1;
            if (dossiers.Count == 0) Debug.LogError("MODELES : aucun dossier dans " + ImportDesModeles.DOSSIER + " : le contrôle ne prouve rien");
            try
            {
                if (chemin != null) File.WriteAllLines(chemin, lignes, new System.Text.UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Debug.LogError("MODELES : le relevé ne s'écrit pas à " + chemin + " : " + e.Message);
                code = 2;
            }
            EditorApplication.Exit(code);
        }
    }
}
