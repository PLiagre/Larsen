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
    //   - si une animation ne porte pas l'avatar de son corps ;
    //   - si un rendu ne porte pas la matière à contours.
    // Le dossier que `ReglagesDesModeles.heros` nomme porte en plus les gestes d'un héros ; il est refusé :
    //   - s'il lui manque un des neuf gestes (`CalageDesGestes.GESTES_DU_HEROS`), chacun nommé ;
    //   - sans calage (`calage.txt`), si le calage ne dit pas chaque geste, si `repos` et `course` n'y bouclent pas (et
    //     eux seuls), si `course` n'a pas ses mètres par cycle, si `attaque`, `speciale` et `ultime` n'ont pas leur coup
    //     ou `parade` sa garde (et eux seuls), si un repère sort de son animation, ou si une fin ne vient pas après son
    //     début ;
    //   - si une boucle saute au-delà de `margeDuSautDePose`, ou si une animation est immobile.
    // Chaque contrôle est une fonction pure de ce qu'on lui donne (un texte, des noms, un modèle et sa description) : un
    // squelette privé d'un os se juge sans fabriquer de fichier.
    //   Unity -batchmode -projectPath unity -executeMethod Larsen.ControleDesModeles.Controler -larsenReleve <fichier>
    // écrit une ligne par dossier de `Modeles/`, une ligne de refus si le dossier du héros manque, puis celle du modèle
    // actuel du héros passé par le contrôle d'un corps, et sort 0 si tous les dossiers sont acceptés et que celui du
    // héros est là, 1 sinon, 2 s'il n'a pas pu écrire.
    public static class ControleDesModeles
    {
        public const string FICHIER_DE_PROVENANCE = "provenance.txt";
        public const string CHEMIN_DES_REGLAGES = ImportDesModeles.DOSSIER + "/ReglagesDesModeles.asset";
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

        // Les gestes du héros qui n'ont pas leur fichier `<nom>@<geste>.fbx` parmi `fichiers`, nommés dans une seule faute.
        public static List<string> FautesDesGestes(string nom, IEnumerable<string> fichiers)
        {
            var presents = new HashSet<string>(fichiers, StringComparer.OrdinalIgnoreCase);
            var manquants = CalageDesGestes.GESTES_DU_HEROS.Where(g => !presents.Contains(nom + "@" + g + ".fbx")).ToList();
            return manquants.Count == 0 ? new List<string>() : new List<string> { "il manque les gestes du héros : " + string.Join(", ", manquants) };
        }

        // Les poses d'une animation lue à `imagesParSeconde` sur `animateur`, de son début jusqu'avant sa fin pour une boucle
        // (sa fin est son début), jusqu'à sa fin comprise sinon.
        public static List<Quaternion[]> PosesDe(Animator animateur, AnimationClip clip, bool boucle, int imagesParSeconde)
        {
            var poses = new List<Quaternion[]>();
            using (var lecteur = new LecteurDuModele(animateur, clip, boucle))
            {
                double duree = lecteur.Duree;
                for (int k = 0; ; k++)
                {
                    double t = k / (double)imagesParSeconde;
                    if (boucle ? t >= duree - 1e-9 : t > duree + 1e-9) break;
                    lecteur.Poser(t);
                    poses.Add(SautDePose.LirePose(animateur));
                }
            }
            return poses;
        }

        // Ce que le mouvement des gestes a de faux, chaque faute précédée du geste : une boucle ne saute pas au-delà de sa
        // marge, et aucune animation n'est immobile. `modele` est le corps qui joue les animations.
        public static List<string> FautesDuMouvement(GameObject modele, IDictionary<string, AnimationClip> clips, ReglagesDesModeles reglages)
        {
            var fautes = new List<string>();
            if (modele == null || clips == null || clips.Count == 0) return fautes;
            var corps = UnityEngine.Object.Instantiate(modele);
            try
            {
                var animateur = corps.GetComponent<Animator>();
                if (animateur == null) return new List<string> { "le corps n'a pas d'Animator : ses gestes ne se jouent pas" };
                foreach (var paire in clips.OrderBy(p => Array.IndexOf(CalageDesGestes.GESTES_DU_HEROS, p.Key)))
                {
                    bool boucle = CalageDesGestes.GESTES_EN_BOUCLE.Contains(paire.Key);
                    var poses = PosesDe(animateur, paire.Value, boucle, reglages.imagesParSecondeDeLaMesure);
                    var mesure = boucle ? SautDePose.Mesurer(poses, reglages.margeDuSautDePose) : SautDePose.MesurerLeMouvement(poses);
                    fautes.AddRange(mesure.fautes.Select(f => "« " + paire.Key + " » : " + f));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(corps);
            }
            return fautes;
        }

        // La pointe de l'arme que tient l'os `main` du corps `corps` : parmi les sommets des rendus pesés surtout sur cet os,
        // celui qui est le plus loin de l'os à la pose de liaison, rendu dans le repère de l'os. Elle suit donc l'os dans
        // chaque pose. Faux si aucun sommet n'est pesé sur l'os : le corps ne tient rien dans cette main.
        public static bool PointeDeLArme(GameObject corps, Transform main, out Vector3 pointe)
        {
            pointe = Vector3.zero;
            if (corps == null || main == null) return false;
            float loin = -1;
            foreach (var rendu in corps.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                int os = Array.IndexOf(rendu.bones, main);
                var maillage = rendu.sharedMesh;
                if (os < 0 || maillage == null || os >= maillage.bindposes.Length) continue;
                var liaison = maillage.bindposes[os];
                var sommets = maillage.vertices;
                var poids = maillage.boneWeights;
                for (int i = 0; i < sommets.Length && i < poids.Length; i++)
                {
                    if (poids[i].boneIndex0 != os || poids[i].weight0 < 0.5f) continue;
                    var p = liaison.MultiplyPoint3x4(sommets[i]);
                    if (p.sqrMagnitude > loin)
                    {
                        loin = p.sqrMagnitude;
                        pointe = p;
                    }
                }
            }
            return loin > 0;
        }

        // L'angle, en degrés, que fait au sol la direction `arme` avec le regard `avant` (0 à 180) ; NaN si l'une ou l'autre
        // est verticale : son angle au sol ne se lit pas.
        public static float AngleAuSol(Vector3 arme, Vector3 avant)
        {
            var a = Vector3.ProjectOnPlane(arme, Vector3.up);
            var b = Vector3.ProjectOnPlane(avant, Vector3.up);
            if (a.sqrMagnitude < 1e-6f || b.sqrMagnitude < 1e-6f) return float.NaN;
            return Vector3.Angle(a, b);
        }

        // Les réglages des modèles livrés ; nuls s'ils manquent.
        public static ReglagesDesModeles Reglages() => AssetDatabase.LoadAssetAtPath<ReglagesDesModeles>(CHEMIN_DES_REGLAGES);

        // Le nom du dossier que le héros portera ; nul si les réglages manquent.
        public static string NomDuHeros() => Reglages()?.heros;

        // L'animation que porte le fichier d'un geste ; nulle s'il n'en a pas.
        public static AnimationClip AnimationDe(string chemin) =>
            AssetDatabase.LoadAllAssetsAtPath(chemin).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));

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

        // Ce que l'avatar d'une animation a de faux : il doit être celui du corps `<nom>.fbx`, sans quoi l'animation rejouée
        // sur le corps ne pose pas ce qu'elle a été écrite pour poser.
        public static List<string> FautesDeLAvatarDUneAnimation(Avatar avatarDeLAnimation, Avatar avatarDuCorps, string nom)
        {
            if (avatarDuCorps == null || avatarDeLAnimation == avatarDuCorps) return new List<string>();
            return new List<string> { "son avatar n'est pas celui du corps (" + nom + ".fbx)" };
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
            // Une animation qui reprend l'avatar de son corps se juge sur cet avatar et ce qu'il relie.
            var avatar = ImportDesModeles.AvatarDe(chemin);
            var description = importeur == null ? new HumanDescription()
                : importeur.avatarSetup == ModelImporterAvatarSetup.CopyFromOther && avatar != null ? avatar.humanDescription
                : importeur.humanDescription;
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

        // Le verdict du dossier `dossier` (un chemin d'asset, « Assets/Larsen/Modeles/<nom> ») ; celui que les réglages
        // nomment pour le héros porte en plus ses gestes.
        public static Verdict ControlerLeDossier(string dossier)
        {
            string nom = Path.GetFileName(dossier.TrimEnd('/'));
            return ControlerLeDossier(dossier, nom == NomDuHeros());
        }

        // Le verdict du dossier `dossier` ; `porteLesGestesDuHeros` y exige les gestes d'un héros et leur calage. Une raison
        // qui tient à un fichier commence par son nom.
        public static Verdict ControlerLeDossier(string dossier, bool porteLesGestesDuHeros)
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
                if (!estLeCorps && fichiers.Any(f => string.Equals(f, nom + ".fbx", StringComparison.OrdinalIgnoreCase)))
                    foreach (var faute in FautesDeLAvatarDUneAnimation(ImportDesModeles.AvatarDe(dossier + "/" + fichier), ImportDesModeles.AvatarDe(dossier + "/" + nom + ".fbx"), nom))
                        verdict.raisons.Add(fichier + " : " + faute);
            }
            if (porteLesGestesDuHeros) verdict.raisons.AddRange(FautesDesGestesDuHeros(dossier, nom, fichiers));
            return verdict;
        }

        // Les gestes du héros dans le dossier `dossier` : leurs fichiers, leur calage, leur mouvement.
        static List<string> FautesDesGestesDuHeros(string dossier, string nom, List<string> fichiers)
        {
            var fautes = FautesDesGestes(nom, fichiers);
            var clips = new Dictionary<string, AnimationClip>();
            var durees = new Dictionary<string, float>();
            foreach (var geste in CalageDesGestes.GESTES_DU_HEROS)
            {
                string fichier = fichiers.FirstOrDefault(f => string.Equals(f, nom + "@" + geste + ".fbx", StringComparison.OrdinalIgnoreCase));
                if (fichier == null) continue;
                var clip = AnimationDe(dossier + "/" + fichier);
                if (clip == null)
                {
                    fautes.Add(fichier + " : aucune animation");
                    continue;
                }
                clips[geste] = clip;
                durees[geste] = clip.length;
            }

            string chemin = Path.Combine(dossier, CalageDesGestes.FICHIER_DE_CALAGE);
            fautes.AddRange(CalageDesGestes.FautesDuCalage(File.Exists(chemin) ? CalageDesGestes.LireLeCalage(File.ReadAllText(chemin)) : null, durees));

            var reglages = Reglages();
            if (reglages == null || reglages.Fautes().Count > 0)
                fautes.Add("les réglages des modèles (" + CHEMIN_DES_REGLAGES + ") manquent ou sont faux : le mouvement des gestes ne se mesure pas");
            else
                fautes.AddRange(FautesDuMouvement(AssetDatabase.LoadAssetAtPath<GameObject>(dossier + "/" + nom + ".fbx"), clips, reglages));
            return fautes;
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
            // Le dossier du héros doit être là : sans lui, aucun dossier ne prouve les gestes d'un héros.
            string heros = NomDuHeros();
            bool herosLa = !string.IsNullOrWhiteSpace(heros) && dossiers.Contains(ImportDesModeles.DOSSIER + "/" + heros);
            if (!herosLa)
                lignes.Add(string.IsNullOrWhiteSpace(heros)
                    ? "heros : refusé, les réglages des modèles (" + CHEMIN_DES_REGLAGES + ") ne nomment pas son dossier"
                    : heros + " : refusé, aucun dossier");
            lignes.Add(ControlerLeCorps(HEROS_ACTUEL).Ligne);
            foreach (var ligne in lignes) Debug.Log("MODELES : " + ligne);
            int code = dossiers.Count > 0 && herosLa && verdicts.All(v => v.Accepte) ? 0 : 1;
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
