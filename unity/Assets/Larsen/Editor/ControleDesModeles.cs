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
    // Le dossier que `ReglagesDesModeles.heros` nomme porte en plus les gestes d'un héros (`CalageDesGestes.HEROS`), et
    // chaque dossier que `ReglagesDesModeles.ennemis` nomme pour un type, ceux d'un ennemi (`CalageDesGestes.ENNEMI`). Un
    // tel dossier est refusé :
    //   - s'il lui manque un des gestes de son jeu, chacun nommé ;
    //   - sans calage (`calage.txt`), ou si le calage ne dit pas ce que son jeu exige (`CalageDesGestes.FautesDuCalage`) ;
    //   - si une boucle saute au-delà de `margeDuSautDePose`, ou si une animation est immobile ;
    //   - si, au repère du coup (le début du coup d'un héros, l'instant du coup de l'annonce d'un ennemi), la pointe de
    //     l'arme que tient sa main droite n'est pas devant le corps : du côté de l'avant du modèle, au-delà du plan qui
    //     passe par son bassin ;
    //   - pour le héros, si au début du coup de l'attaque et de la spéciale la lame ne pointe pas dans la part de disque
    //     que le coup touche (les demi-angles de `ReglagesDuHeros.asset`) ; l'ultime touche tout autour, et le verdict
    //     dit que la règle y est sans objet ;
    //   - pour le héros, si l'élan d'un coup, joué de son départ au début du coup avec les durées de `ReglagesDuHeros.asset`,
    //     va à plus de `vitesseMaximaleDeLElan` fois la vitesse de l'animation (`CalageDesGestes.FautesDeLElan`) ;
    //   - pour un ennemi, si la montée de son annonce, jouée de son départ (« depuis », ou le début de l'animation) à
    //     l'instant de son coup en `tempsDAnnonce` temps de chaque type qui porte le dossier (le catalogue des ennemis
    //     livré ; un dossier pas encore nommé se juge pour le type qu'on lui donne), au tempo le plus rapide des morceaux où il se bat (`TempoDesCombats`), va à plus de
    //     `vitesseMaximaleDeLAnnonce` fois la vitesse de l'animation (`FautesDeLAnnonceDuDossier`) ;
    //   - pour un ennemi, si sa marche, jouée à la vitesse d'approche de chaque type qui porte le dossier (ou de celui qu'on
    //     lui donne), va à plus de `vitesseMaximaleDeLElan` fois la vitesse de son animation, lue à ses mètres par cycle
    //     et à sa durée (`FautesDeLaMarcheDuDossier`) ;
    //   - pour le héros, si son dash ou son coup reçu, pour un ennemi, si son coup reçu, joue sa portion (« portion » du
    //     calage, ou l'animation entière) en sa durée de jeu (`dureeDuDash`, `dureeDuCoupRecu`, `dureeDuCoupRecuDUnEnnemi`)
    //     à plus de `vitesseMaximaleDUnGeste` fois sa vitesse (`CalageDesGestes.FautesDeLaVitesseDUnGeste`) ;
    //   - pour le héros, si le plafond de la longueur de l'arme tenue dépasse la portée du premier coup de la suite ;
    //   - pour le héros, si un geste facultatif qu'il porte (`attaque-2`, `attaque-3`, `coup-de-dash`) est fautif : sa ligne
    //     de calage, son mouvement, l'élan de son coup, l'arme devant le corps et la lame dans la part de disque de son coup
    //     (`FautesDUnGesteFacultatif`), chaque faute le nommant. Un geste facultatif absent n'est pas une faute.
    // Un héros qui ne tient rien dans sa main droite se juge avec la pièce que le jeu lui pose (`ArmeAPoser`) : le modèle du
    // catalogue du Studio sous `arme:lame-de-brandr`, ou la lame d'essai (`LameDEssai.prefab`). Un ennemi de même, quand
    // les réglages nomment une arme pour le type qui porte son dossier (`ArmeAPoserDUnEnnemi`), tenue comme ils le disent.
    // Le dossier que `ReglagesDesModeles.veilleuse` nomme porte le jeu de la veilleuse (`CalageDesGestes.VEILLEUSE`) : son
    // repos, qui boucle sans saut de pose, et son calage ; son jeu est exclusif, et tout autre geste est refusé, nommé.
    // Chaque contrôle est une fonction pure de ce qu'on lui donne (un texte, des noms, un modèle et sa description) : un
    // squelette privé d'un os se juge sans fabriquer de fichier.
    //   Unity -batchmode -projectPath unity -executeMethod Larsen.ControleDesModeles.Controler -larsenReleve <fichier>
    // écrit une ligne par dossier de `Modeles/` (et ses notes), une ligne de refus pour chaque dossier nommé qui manque
    // (celui du héros, ceux des ennemis, celui de la veilleuse), la ligne de la veilleuse (son dossier, son squelette
    // humanoïde, son repos en boucle), puis celle du modèle actuel du héros passé par le contrôle d'un corps, puis une ligne
    // par faute des réglages des modèles (`FautesDesReglages` : leurs chiffres, et le ton d'éclaircissement de chaque type
    // jugé hors de la famille du danger), et sort 0 si tous les dossiers sont acceptés, que chaque dossier nommé est là et
    // que les réglages sont sans faute, 1 sinon, 2 s'il n'a pas pu écrire.
    public static class ControleDesModeles
    {
        public const string FICHIER_DE_PROVENANCE = "provenance.txt";
        public const string CHEMIN_DES_REGLAGES = ImportDesModeles.DOSSIER + "/ReglagesDesModeles.asset";
        public const string CHEMIN_DES_REGLAGES_DU_HEROS = "Assets/Larsen/Heros/ReglagesDuHeros.asset";
        public const string CHEMIN_DU_CATALOGUE_DES_ENNEMIS = "Assets/Larsen/Ennemis/CatalogueDesEnnemis.asset";
        public const string CHEMIN_DES_REGLAGES_DU_TEMPS = "Assets/Larsen/Musique/ReglagesDuTemps.asset";
        public const string CHEMIN_DU_MORCEAU_DES_ORGUES = "Assets/Larsen/Musique/MorceauDesOrgues.asset";
        public const string HEROS_ACTUEL = "Assets/Larsen/Assets/3d/heros/heros-guerrier.fbx";
        public const string AUCUN_SQUELETTE = "aucun squelette";
        // La lame que le Studio livre au héros, et celle d'essai qui la remplace d'ici là (`LameDEssai`).
        public const string SLOT_DE_LA_LAME = HabilleurStudio.CLE_LAME_DU_HEROS;
        public const string CHEMIN_DE_LA_LAME_D_ESSAI = ImportDesModeles.DOSSIER + "/LameDEssai.prefab";
        // La matière des zones du danger : sa couleur définit la famille qu'aucun ton d'éclaircissement ne prend.
        public const string CHEMIN_DE_LA_MATIERE_DU_DANGER = "Assets/Larsen/Rendu/Danger.mat";
        static readonly string[] CLES_DE_PROVENANCE = { "outil", "formule", "date" };
        static readonly Regex LIGNE_DE_PROVENANCE = new Regex(@"^\s*([^:#]+?)\s*:\s*(.*?)\s*$");
        static readonly Regex NOM_DE_GESTE = new Regex(@"^[a-z0-9][a-z0-9_-]*$");

        public sealed class Verdict
        {
            public string nom;
            public List<string> raisons = new List<string>();
            // Ce que le contrôle dit sans refuser : une règle sans objet.
            public List<string> notes = new List<string>();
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
        public static List<string> FautesDesGestes(string nom, IEnumerable<string> fichiers) => FautesDesGestes(nom, fichiers, CalageDesGestes.HEROS);

        // Les gestes du jeu `jeu` qui n'ont pas leur fichier `<nom>@<geste>.fbx` parmi `fichiers`, nommés dans une seule faute.
        public static List<string> FautesDesGestes(string nom, IEnumerable<string> fichiers, CalageDesGestes.JeuDeGestes jeu)
        {
            var presents = new HashSet<string>(fichiers, StringComparer.OrdinalIgnoreCase);
            var manquants = jeu.gestes.Where(g => !presents.Contains(nom + "@" + g + ".fbx")).ToList();
            var fautes = manquants.Count == 0 ? new List<string>() : new List<string> { "il manque les gestes " + jeu.qui + " : " + string.Join(", ", manquants) };
            if (!jeu.exclusif) return fautes;
            var enTrop = presents
                .Where(f => f.StartsWith(nom + "@", StringComparison.OrdinalIgnoreCase) && f.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                .Select(f => Path.GetFileNameWithoutExtension(f).Substring(nom.Length + 1))
                .Where(g => !jeu.gestes.Contains(g, StringComparer.OrdinalIgnoreCase))
                .OrderBy(g => g, StringComparer.Ordinal).ToList();
            if (enTrop.Count > 0) fautes.Add("des gestes ne sont pas " + jeu.qui + ", qui n'a que " + string.Join(", ", jeu.gestes) + " : " + string.Join(", ", enTrop));
            return fautes;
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
        // marge, et aucune animation n'est immobile. `modele` est le corps qui joue les animations ; `jeu` dit lesquelles
        // bouclent (celui du héros s'il est nul).
        public static List<string> FautesDuMouvement(GameObject modele, IDictionary<string, AnimationClip> clips, ReglagesDesModeles reglages, CalageDesGestes.JeuDeGestes jeu = null)
        {
            jeu = jeu ?? CalageDesGestes.HEROS;
            var fautes = new List<string>();
            if (modele == null || clips == null || clips.Count == 0) return fautes;
            var corps = UnityEngine.Object.Instantiate(modele);
            try
            {
                var animateur = corps.GetComponent<Animator>();
                if (animateur == null) return new List<string> { "le corps n'a pas d'Animator : ses gestes ne se jouent pas" };
                foreach (var paire in clips.OrderBy(p => Array.IndexOf(jeu.gestes, p.Key)))
                {
                    bool boucle = jeu.Boucle(paire.Key);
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

        // La pointe de l'arme que tient l'os `main` du corps `corps`, rendue dans le repère de l'os : elle suit donc l'os dans
        // chaque pose. D'abord celle de la pièce que l'os tient (`ArmeTenue.Pointe`) ; à défaut, parmi les sommets des rendus
        // pesés surtout sur cet os, celui qui est le plus loin de l'os à la pose de liaison. Faux si l'os ne tient aucune
        // pièce et qu'aucun sommet n'y est pesé : le corps ne tient rien dans cette main.
        public static bool PointeDeLArme(GameObject corps, Transform main, out Vector3 pointe)
        {
            pointe = Vector3.zero;
            if (corps == null || main == null) return false;
            if (ArmeTenue.Pointe(main, out pointe)) return true;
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

        // Vrai si le corps `modele` tient une arme dans sa main droite : le plus loin de ses sommets pesés sur cette main
        // dépasse de la main plus loin que son avant-bras n'est long. La main elle-même, pesée sur son os, n'est pas une
        // arme : elle est plus courte que l'avant-bras ; une lame est plus longue.
        public static bool TientUneArme(GameObject modele)
        {
            if (modele == null) return false;
            var corps = UnityEngine.Object.Instantiate(modele);
            try
            {
                corps.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var animateur = corps.GetComponent<Animator>();
                var main = ArmeTenue.MainDroite(corps);
                var avantBras = animateur != null && animateur.isHuman ? animateur.GetBoneTransform(HumanBodyBones.RightLowerArm) : null;
                if (main == null || avantBras == null || !PointeDeLArme(corps, main, out var pointe)) return false;
                return Vector3.Distance(main.TransformPoint(pointe), main.position) > Vector3.Distance(avantBras.position, main.position);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(corps);
            }
        }

        // La pièce que le jeu pose dans la main droite d'un héros qui n'y tient rien : le modèle que le catalogue du Studio
        // range sous `SLOT_DE_LA_LAME` s'il y en a un, la lame d'essai sinon ; nulle si l'une et l'autre manquent.
        public static GameObject PieceDuHeros()
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.CHEMIN_ASSET);
            var duStudio = catalogue != null ? catalogue.ModeleObjet(SLOT_DE_LA_LAME) : null;
            return duStudio != null ? duStudio : AssetDatabase.LoadAssetAtPath<GameObject>(CHEMIN_DE_LA_LAME_D_ESSAI);
        }

        // La pièce à poser dans la main droite du corps `modele` d'un héros : nulle s'il y tient déjà son arme,
        // `PieceDuHeros` sinon.
        public static GameObject ArmeAPoser(GameObject modele) => modele == null || TientUneArme(modele) ? null : PieceDuHeros();

        // La pièce que le jeu fait tenir à un type d'ennemi dont les réglages `duType` nomment une arme : le modèle que le
        // catalogue du Studio range sous cette clé s'il y en a un, la lame d'essai sinon ; nulle si l'une et l'autre
        // manquent.
        public static GameObject PieceDUnEnnemi(ReglagesDesModeles.DossierDUnType duType)
        {
            if (duType == null || !duType.NommeUneArme) return null;
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.CHEMIN_ASSET);
            var duStudio = catalogue != null ? catalogue.ModeleObjet(duType.arme) : null;
            return duStudio != null ? duStudio : AssetDatabase.LoadAssetAtPath<GameObject>(CHEMIN_DE_LA_LAME_D_ESSAI);
        }

        // La pièce à poser dans la main droite du corps `modele` d'un ennemi réglé par `duType` : nulle s'il y tient déjà son
        // arme ou si son type ne nomme aucune arme, `PieceDUnEnnemi` sinon.
        public static GameObject ArmeAPoserDUnEnnemi(GameObject modele, ReglagesDesModeles.DossierDUnType duType) =>
            modele == null || duType == null || !duType.NommeUneArme || TientUneArme(modele) ? null : PieceDUnEnnemi(duType);

        // Ce qui manque à la main droite du corps `modele` d'un héros qui reçoit la pièce `arme` (nulle : aucune) : un corps
        // qui ne tient rien et ne reçoit rien est une faute.
        public static List<string> FautesDeLaMain(GameObject modele, GameObject arme)
        {
            if (modele == null || arme != null || TientUneArme(modele)) return new List<string>();
            return new List<string> { "le corps ne tient aucune arme dans sa main droite, et aucune pièce ne lui est posée (ni « " + SLOT_DE_LA_LAME + " » au catalogue du Studio, ni " + CHEMIN_DE_LA_LAME_D_ESSAI + ")" };
        }

        // Ce que la longueur de l'arme tenue a de faux face aux coups du héros réglé par `heros` : son plafond ne dépasse pas
        // la portée du premier coup de la suite, sans quoi la lame passerait là où le coup ne touche pas.
        public static List<string> FautesDeLaLongueurDeLArme(ReglagesDesModeles modeles, ReglagesDuHeros heros)
        {
            var fautes = new List<string>();
            if (modeles == null || heros == null || AttaqueDuHeros.CoupsDeLaSuite(heros) == 0) return fautes;
            float portee = AttaqueDuHeros.DeLaSuite(heros, 0).portee;
            if (modeles.longueurMaximaleDeLArme > portee)
                fautes.Add("longueurMaximaleDeLArme : " + Metres(modeles.longueurMaximaleDeLArme) + ", au-delà de la portée du premier coup de la suite (" + Metres(portee) + ") : la lame passerait où le coup ne touche pas");
            return fautes;
        }

        static string Metres(float m) => m.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',') + " m";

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

        // La couleur de la matière du danger livrée ; faux si la matière manque.
        public static bool CouleurDuDanger(out Color danger)
        {
            var matiere = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DE_LA_MATIERE_DU_DANGER);
            danger = matiere != null && matiere.HasProperty("_BaseColor") ? matiere.GetColor("_BaseColor") : default;
            return matiere != null && matiere.HasProperty("_BaseColor");
        }

        // Le ton d'éclaircissement de chaque type que les réglages nomment, jugé contre la couleur du danger `danger` : un ton
        // qui se lit comme le danger (`LisibiliteDuLieu.DansLaFamilleDuDanger`) est une faute, son type nommé. Une fonction
        // pure.
        public static List<string> FautesDesTonsDEclaircissement(ReglagesDesModeles reglages, Color danger)
        {
            var fautes = new List<string>();
            foreach (var e in reglages?.ennemis ?? new List<ReglagesDesModeles.DossierDUnType>())
                if (e != null && LisibiliteDuLieu.DansLaFamilleDuDanger(e.tonDEclaircissement, danger))
                    fautes.Add("ennemis : le type « " + e.type + " » : tonDEclaircissement : " + e.tonDEclaircissement + ", de la famille de la couleur du danger " + danger);
            return fautes;
        }

        // Les fautes des réglages des modèles `reglages` : leurs chiffres (`ReglagesDesModeles.Fautes`) et les tons
        // d'éclaircissement jugés contre la matière du danger livrée ; sans réglages ou sans cette matière, une faute le dit.
        public static List<string> FautesDesReglages(ReglagesDesModeles reglages)
        {
            if (reglages == null) return new List<string> { "aucun réglage des modèles (" + CHEMIN_DES_REGLAGES + ")" };
            var fautes = reglages.Fautes();
            if (CouleurDuDanger(out var danger)) fautes.AddRange(FautesDesTonsDEclaircissement(reglages, danger));
            else fautes.Add("la matière du danger (" + CHEMIN_DE_LA_MATIERE_DU_DANGER + ") manque : les tons d'éclaircissement ne se jugent pas");
            return fautes;
        }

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

        // Le jeu de gestes que les réglages exigent du dossier `nom` : celui du héros, celui d'un ennemi, celui de la
        // veilleuse, ou aucun (nul).
        public static CalageDesGestes.JeuDeGestes JeuExige(ReglagesDesModeles reglages, string nom)
        {
            if (reglages == null || string.IsNullOrWhiteSpace(nom)) return null;
            if (nom == reglages.heros) return CalageDesGestes.HEROS;
            if (reglages.EstLeDossierDUnEnnemi(nom)) return CalageDesGestes.ENNEMI;
            return nom == reglages.veilleuse ? CalageDesGestes.VEILLEUSE : null;
        }

        // Le verdict du dossier `dossier` (un chemin d'asset, « Assets/Larsen/Modeles/<nom> ») ; celui que les réglages
        // nomment pour le héros, ou pour un type d'ennemi, porte en plus les gestes de son jeu.
        public static Verdict ControlerLeDossier(string dossier) =>
            ControlerLeDossier(dossier, JeuExige(Reglages(), Path.GetFileName(dossier.TrimEnd('/'))));

        // Le verdict du dossier `dossier` ; `porteLesGestesDuHeros` y exige les gestes d'un héros et leur calage.
        public static Verdict ControlerLeDossier(string dossier, bool porteLesGestesDuHeros) =>
            ControlerLeDossier(dossier, porteLesGestesDuHeros ? CalageDesGestes.HEROS : null);

        // Le verdict du dossier `dossier` ; `jeu` (nul : aucun) y exige ses gestes, leur calage, leur mouvement et l'arme
        // devant le corps au repère du coup. Une raison qui tient à un fichier commence par son nom. Pour un ennemi, `type`
        // dit le type d'ennemi dont l'annonce se juge sur ce dossier (nul : ceux que les réglages des modèles lui donnent) :
        // un dossier que les réglages ne nomment pas encore s'y juge pour le type qu'il portera.
        public static Verdict ControlerLeDossier(string dossier, CalageDesGestes.JeuDeGestes jeu, string type = null)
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
            if (jeu != null) verdict.raisons.AddRange(FautesDesGestesDuJeu(dossier, nom, fichiers, jeu, verdict.notes, type));
            return verdict;
        }

        // Les gestes du jeu `jeu` dans le dossier `dossier` : leurs fichiers, leur calage, leur mouvement, et l'arme au
        // repère du coup ; ce qui est sans objet va dans `notes`. L'annonce d'un ennemi se juge pour le type `type` (nul :
        // ceux des réglages des modèles).
        static List<string> FautesDesGestesDuJeu(string dossier, string nom, List<string> fichiers, CalageDesGestes.JeuDeGestes jeu, List<string> notes, string type)
        {
            var fautes = FautesDesGestes(nom, fichiers, jeu);
            var clips = new Dictionary<string, AnimationClip>();
            var durees = new Dictionary<string, float>();
            foreach (var geste in jeu.gestes)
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
            var calage = File.Exists(chemin) ? CalageDesGestes.LireLeCalage(File.ReadAllText(chemin)) : null;
            fautes.AddRange(CalageDesGestes.FautesDuCalage(calage, durees, jeu));

            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(dossier + "/" + nom + ".fbx");
            var reglages = Reglages();
            // La montée de l'annonce et la marche de chaque type qui porte ce dossier tiennent sous leur plafond, au tempo des
            // combats et à la vitesse d'approche du type. Un dossier qu'aucun type ne porte, ni nommé ni donné, le dit dans
            // ses notes : son annonce n'a aucune durée, sa marche aucune vitesse.
            if (jeu == CalageDesGestes.ENNEMI && calage != null && reglages != null && reglages.Fautes().Count == 0)
            {
                if (TypesDuDossier(nom, reglages, type).Count == 0)
                    notes.Add("la montée de « " + CalageDesGestes.GESTE_A_INSTANT + " » et la vitesse de « " + CalageDesGestes.GESTE_A_CYCLE_D_UN_ENNEMI
                        + " » : aucun type d'ennemi ne porte ce dossier, elles ne se lisent pas");
                else
                {
                    var catalogue = CatalogueDesEnnemisLivre();
                    fautes.AddRange(FautesDeLAnnonceDuDossier(nom, calage, reglages, catalogue, TempoDesCombats(), type));
                    durees.TryGetValue(CalageDesGestes.GESTE_A_CYCLE_D_UN_ENNEMI, out float marche);
                    fautes.AddRange(FautesDeLaMarcheDuDossier(nom, calage, marche, reglages, catalogue, type));
                }
            }
            if (reglages == null || reglages.Fautes().Count > 0)
                fautes.Add("les réglages des modèles (" + CHEMIN_DES_REGLAGES + ") manquent ou sont faux : le mouvement des gestes ne se mesure pas");
            else
                fautes.AddRange(FautesDuMouvement(corps, clips, reglages, jeu));

            var heros = jeu == CalageDesGestes.HEROS ? AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(CHEMIN_DES_REGLAGES_DU_HEROS) : null;
            if (jeu == CalageDesGestes.HEROS && heros == null)
                fautes.Add("les réglages du héros (" + CHEMIN_DES_REGLAGES_DU_HEROS + ") manquent : la part de disque des coups ne se lit pas");
            // L'élan de chaque coup, joué de son départ au début du coup avec les durées du héros, tient sous son plafond.
            if (heros != null && calage != null && reglages != null && reglages.Fautes().Count == 0)
                fautes.AddRange(CalageDesGestes.FautesDeLElan(calage, heros, reglages.vitesseMaximaleDeLElan));
            // Chaque geste joué d'un seul tenant (le dash et le coup reçu du héros, le coup reçu d'un ennemi) joue sa portion
            // en sa durée de jeu sous son plafond.
            if (calage != null && reglages != null && reglages.Fautes().Count == 0 && (heros != null || jeu == CalageDesGestes.ENNEMI))
            {
                var dureesDeJeu = jeu == CalageDesGestes.HEROS ? CalageDesGestes.DureesDeJeuDuHeros(heros, reglages) : CalageDesGestes.DureesDeJeuDUnEnnemi(reglages);
                fautes.AddRange(CalageDesGestes.FautesDeLaVitesseDUnGeste(calage, durees, dureesDeJeu, reglages.vitesseMaximaleDUnGeste));
            }
            // Un héros qui ne tient rien dans sa main droite reçoit la pièce que le jeu lui pose, et se juge avec elle ; un
            // ennemi de même, la pièce que les réglages nomment pour le type qui porte le dossier, tenue comme ils le disent.
            GameObject arme = null;
            ArmeTenue.Tenue? tenue = null;
            if (jeu == CalageDesGestes.HEROS)
            {
                arme = ArmeAPoser(corps);
                fautes.AddRange(FautesDeLaLongueurDeLArme(reglages, heros));
            }
            else if (jeu == CalageDesGestes.ENNEMI && reglages != null)
            {
                var duType = reglages.DuType(TypesDuDossier(nom, reglages, type).FirstOrDefault());
                arme = ArmeAPoserDUnEnnemi(corps, duType);
                if (arme != null) tenue = duType.Tenue;
            }
            fautes.AddRange(FautesDeLArme(corps, clips, calage, jeu, heros, notes, arme, reglages, tenue));
            // Chaque geste facultatif présent se juge seul : fautif, il fait refuser le dossier, chaque faute le nomme.
            if (jeu == CalageDesGestes.HEROS)
                foreach (var paire in FautesDesGestesFacultatifs(dossier, nom, fichiers, calage, corps, reglages, heros, arme))
                    fautes.AddRange(paire.Value);
            return fautes;
        }

        // Les fautes de chaque geste facultatif du héros dont le fichier `<nom>@<geste>.fbx` est dans le dossier `dossier`
        // (« Assets/Larsen/Modeles/<nom> »), dans l'ordre des facultatifs ; une liste vide pour un geste sans faute. Le
        // corps, le calage, les réglages et la pièce posée dans la main droite sont lus du dossier et du projet.
        public static Dictionary<string, List<string>> FautesDesGestesFacultatifs(string dossier)
        {
            string nom = Path.GetFileName(dossier.TrimEnd('/'));
            var fichiers = Directory.Exists(dossier)
                ? Directory.GetFiles(dossier).Select(Path.GetFileName).Where(f => f.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)).ToList()
                : new List<string>();
            string chemin = Path.Combine(dossier, CalageDesGestes.FICHIER_DE_CALAGE);
            var calage = File.Exists(chemin) ? CalageDesGestes.LireLeCalage(File.ReadAllText(chemin)) : null;
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(dossier + "/" + nom + ".fbx");
            var heros = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(CHEMIN_DES_REGLAGES_DU_HEROS);
            return FautesDesGestesFacultatifs(dossier, nom, fichiers, calage, corps, Reglages(), heros, ArmeAPoser(corps));
        }

        // Les fautes de chaque geste facultatif présent parmi `fichiers`, sur le corps `corps` qui tient `arme` (nulle : la
        // sienne).
        static Dictionary<string, List<string>> FautesDesGestesFacultatifs(string dossier, string nom, IEnumerable<string> fichiers, CalageDesGestes.Calage calage,
            GameObject corps, ReglagesDesModeles modeles, ReglagesDuHeros heros, GameObject arme)
        {
            var resultat = new Dictionary<string, List<string>>();
            var liste = fichiers.ToList();
            foreach (var geste in CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS)
            {
                string fichier = liste.FirstOrDefault(f => string.Equals(f, nom + "@" + geste + ".fbx", StringComparison.OrdinalIgnoreCase));
                if (fichier == null) continue;
                var clip = AnimationDe(dossier + "/" + fichier);
                resultat[geste] = clip == null
                    ? new List<string> { fichier + " : aucune animation" }
                    : FautesDUnGesteFacultatif(corps, geste, clip, calage, modeles, heros, arme);
            }
            return resultat;
        }

        // Ce que le geste facultatif `geste`, d'animation `clip`, a de faux sur le corps `corps` d'un héros : sa ligne de
        // calage (`CalageDesGestes.FautesDUnGeste`), son mouvement (il n'est pas immobile), l'élan de son coup sous
        // `vitesseMaximaleDeLElan` avec la durée de l'élan du coup qu'il joue, et, au début de son coup, l'arme devant le
        // corps et la lame dans la part de disque de ce coup. Chaque faute nomme le geste. Un calage faux, ou des réglages qui
        // manquent, arrêtent le jugement : le reste ne se lirait pas.
        public static List<string> FautesDUnGesteFacultatif(GameObject corps, string geste, AnimationClip clip, CalageDesGestes.Calage calage,
            ReglagesDesModeles modeles, ReglagesDuHeros heros, GameObject arme)
        {
            var durees = new Dictionary<string, float> { [geste] = clip.length };
            var fautes = CalageDesGestes.FautesDUnGeste(calage, durees, CalageDesGestes.HEROS, geste);
            if (fautes.Count > 0) return fautes;
            if (modeles == null || modeles.Fautes().Count > 0)
                return new List<string> { "« " + geste + " » : les réglages des modèles (" + CHEMIN_DES_REGLAGES + ") manquent ou sont faux : son mouvement ne se mesure pas" };
            if (heros == null)
                return new List<string> { "« " + geste + " » : les réglages du héros (" + CHEMIN_DES_REGLAGES_DU_HEROS + ") manquent : son coup ne se lit pas" };
            if (CalageDesGestes.CoupDuGeste(heros, geste) == null)
                return new List<string> { "« " + geste + " » : la suite des réglages du héros n'a pas le coup qu'il joue" };
            var clips = new Dictionary<string, AnimationClip> { [geste] = clip };
            fautes.AddRange(FautesDuMouvement(corps, clips, modeles, CalageDesGestes.HEROS));
            fautes.AddRange(CalageDesGestes.FautesDeLElan(calage, heros, modeles.vitesseMaximaleDeLElan, new[] { geste })
                .Where(f => f.StartsWith("« " + geste + " »", StringComparison.Ordinal)));
            fautes.AddRange(FautesDeLArme(corps, clips, calage, CalageDesGestes.HEROS, heros, null, arme, modeles));
            return fautes;
        }

        // Le catalogue des ennemis livré ; nul s'il manque.
        public static CatalogueDesEnnemis CatalogueDesEnnemisLivre() => AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_DU_CATALOGUE_DES_ENNEMIS);

        // Le tempo le plus rapide des morceaux où les ennemis des salles se battent : celui des salles
        // (`ReglagesDuTemps.asset`) et celui des Orgues ; NaN si l'un manque, l'annonce ne se juge alors pas.
        public static double TempoDesCombats()
        {
            var salles = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(CHEMIN_DES_REGLAGES_DU_TEMPS);
            var orgues = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(CHEMIN_DU_MORCEAU_DES_ORGUES);
            if (salles == null || orgues == null) return double.NaN;
            return Math.Max(salles.tempo, orgues.tempo);
        }

        // Les types d'ennemi qui portent le dossier `nom` : `type` s'il est donné, ceux que les réglages `reglages` lui
        // donnent sinon, chacun une fois.
        public static List<string> TypesDuDossier(string nom, ReglagesDesModeles reglages, string type = null)
        {
            if (!string.IsNullOrWhiteSpace(type)) return new List<string> { type };
            return (reglages?.ennemis ?? new List<ReglagesDesModeles.DossierDUnType>())
                .Where(e => e != null && e.dossier == nom && !string.IsNullOrWhiteSpace(e.type)).Select(e => e.type).Distinct().ToList();
        }

        // Ce que l'annonce du dossier `nom` a de faux pour chaque type d'ennemi qui le porte (`TypesDuDossier` : `type`, ou
        // ceux que les réglages `reglages` lui donnent) : sa montée, de son départ à l'instant de son coup, en
        // `tempsDAnnonce` temps du type (lu dans `catalogue`) au tempo `tempo`, ne va jamais à plus de
        // `vitesseMaximaleDeLAnnonce` fois la vitesse de l'animation (`CalageDesGestes.FautesDeLAnnonce`). Chaque faute
        // commence par le type ; un type que le catalogue ne connaît pas est une faute.
        public static List<string> FautesDeLAnnonceDuDossier(string nom, CalageDesGestes.Calage calage, ReglagesDesModeles reglages, CatalogueDesEnnemis catalogue, double tempo, string type = null)
        {
            var fautes = new List<string>();
            if (reglages == null) return fautes;
            foreach (var t in TypesDuDossier(nom, reglages, type))
            {
                var r = catalogue != null ? catalogue.Trouver(t) : null;
                if (r == null)
                {
                    fautes.Add(t + " : le catalogue des ennemis (" + CHEMIN_DU_CATALOGUE_DES_ENNEMIS + ") ne connaît pas ce type : son annonce ne se juge pas");
                    continue;
                }
                fautes.AddRange(CalageDesGestes.FautesDeLAnnonce(calage, r.tempsDAnnonce, tempo, reglages.vitesseMaximaleDeLAnnonce, r.avanceDuDepart).Select(f => t + " : " + f));
            }
            return fautes;
        }

        // Ce que la marche du dossier `nom` (son animation de `duree` secondes) a de faux pour chaque type d'ennemi qui le
        // porte (`TypesDuDossier`) : jouée à la vitesse d'approche du type (lue dans `catalogue`), elle ne va jamais à plus
        // de `vitesseMaximaleDeLElan` fois la vitesse de son animation (`CalageDesGestes.FautesDeLaMarche`). Chaque faute
        // commence par le type ; un type que le catalogue ne connaît pas est une faute.
        public static List<string> FautesDeLaMarcheDuDossier(string nom, CalageDesGestes.Calage calage, float duree, ReglagesDesModeles reglages, CatalogueDesEnnemis catalogue, string type = null)
        {
            var fautes = new List<string>();
            if (reglages == null) return fautes;
            foreach (var t in TypesDuDossier(nom, reglages, type))
            {
                var r = catalogue != null ? catalogue.Trouver(t) : null;
                if (r == null)
                {
                    fautes.Add(t + " : le catalogue des ennemis (" + CHEMIN_DU_CATALOGUE_DES_ENNEMIS + ") ne connaît pas ce type : sa marche ne se juge pas");
                    continue;
                }
                fautes.AddRange(CalageDesGestes.FautesDeLaMarche(calage, duree, r.vitesseDApproche, reglages.vitesseMaximaleDeLElan).Select(f => t + " : " + f));
            }
            return fautes;
        }

        // Le demi-angle de la part de disque que touche le coup du geste `geste` du héros, lu dans `r` ; nul pour l'ultime,
        // qui touche tout autour, et pour tout autre geste. Le geste d'attaque peut jouer chaque coup de la suite et le coup
        // de dash : sa lame doit tenir dans la part de chacun, la plus étroite. Un geste facultatif ne joue que son coup
        // (`CalageDesGestes.CoupDuGeste`) : sa lame tient dans la part de ce coup.
        public static float? DemiAngleDuCoup(ReglagesDuHeros r, string geste)
        {
            if (r == null) return null;
            if (geste == CalageDesGestes.ATTAQUE) return DemiAngleDeLAttaque(r);
            if (geste == "speciale") return r.demiAngleDeLaSpeciale;
            return CalageDesGestes.CoupDuGeste(r, geste)?.demiAngle;
        }

        // Le plus petit demi-angle des coups de la suite et du coup de dash de `r`.
        static float DemiAngleDeLAttaque(ReglagesDuHeros r)
        {
            float angle = AttaqueDuHeros.DuDash(r).demiAngle;
            for (int i = 0; i < AttaqueDuHeros.CoupsDeLaSuite(r); i++) angle = Mathf.Min(angle, AttaqueDuHeros.DeLaSuite(r, i).demiAngle);
            return angle;
        }

        // Ce que l'arme a de faux au repère du coup de chaque geste du jeu `jeu` qui en a un : sa pointe (`PointeDeLArme`,
        // dans la main droite) est devant le corps, au-delà du plan qui passe par le bassin, sur l'avant du modèle. Avec
        // `heros`, la lame du héros pointe aussi, au début du coup, dans la part de disque du coup (`DemiAngleDuCoup`) ; un
        // geste à coup sans part de disque (l'ultime) le dit dans `notes`. Un repère que le calage ne dit pas, ou une
        // animation absente, est déjà une faute ailleurs : il n'est pas jugé ici. Avec `arme`, le corps tient cette pièce
        // dans sa main droite (`ArmeTenue.Tenir`), tenue selon `tenue`, ou comme l'arme du héros selon `modeles`, et c'est
        // elle qui est jugée.
        public static List<string> FautesDeLArme(GameObject modele, IDictionary<string, AnimationClip> clips, CalageDesGestes.Calage calage,
            CalageDesGestes.JeuDeGestes jeu, ReglagesDuHeros heros, List<string> notes = null, GameObject arme = null, ReglagesDesModeles modeles = null,
            ArmeTenue.Tenue? tenue = null)
        {
            var fautes = new List<string>();
            if (modele == null || clips == null || calage == null || jeu == null) return fautes;
            var aJuger = jeu.GestesAuRepereDuCoup.Concat(jeu.facultatifs)
                .Where(g => clips.ContainsKey(g) && calage.gestes.TryGetValue(g, out var c) && c.repere == CalageDesGestes.COUP)
                .ToList();
            if (aJuger.Count == 0) return fautes;
            var corps = UnityEngine.Object.Instantiate(modele);
            try
            {
                corps.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var animateur = corps.GetComponent<Animator>();
                if (animateur == null) return new List<string> { "le corps n'a pas d'Animator : l'arme au repère du coup ne se juge pas" };
                if (arme != null && tenue != null) ArmeTenue.Tenir(corps, arme, tenue.Value);
                else if (arme != null && modeles != null) ArmeTenue.Tenir(corps, arme, modeles);
                var main = animateur.GetBoneTransform(HumanBodyBones.RightHand);
                var bassin = animateur.GetBoneTransform(HumanBodyBones.Hips);
                if (main == null || bassin == null || !PointeDeLArme(corps, main, out var pointe))
                    return new List<string> { "le corps ne tient aucune arme dans sa main droite : l'arme au repère du coup ne se juge pas" };
                var avant = corps.transform.forward;
                foreach (var geste in aJuger)
                {
                    float instant = calage.gestes[geste].debut;
                    Vector3 bout;
                    using (var lecteur = new LecteurDuModele(animateur, clips[geste], jeu.Boucle(geste)))
                    {
                        lecteur.Poser(instant);
                        bout = main.TransformPoint(pointe);
                    }
                    float devant = Vector3.Dot(bout - bassin.position, avant);
                    string ou = "« " + geste + " » : au repère du coup (" + CalageDesGestes.Secondes(instant) + "), ";
                    if (!(devant > 0))
                        fautes.Add(ou + "l'arme est derrière le corps (sa pointe à " + (-devant).ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',') + " m derrière le bassin)");
                    if (heros == null) continue;
                    float? demiAngle = DemiAngleDuCoup(heros, geste);
                    if (demiAngle == null)
                    {
                        notes?.Add("« " + geste + " » touche tout autour du héros : la direction de la lame au début de son coup est sans objet");
                        continue;
                    }
                    float angle = AngleAuSol(bout - main.position, avant);
                    if (float.IsNaN(angle) || !(angle <= demiAngle.Value))
                        fautes.Add(ou + "la lame pointe à " + (float.IsNaN(angle) ? "un angle illisible" : angle.ToString("0", CultureInfo.InvariantCulture) + "°")
                            + " du regard, le coup touche à " + demiAngle.Value.ToString("0.#", CultureInfo.InvariantCulture) + "° de part et d'autre");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(corps);
            }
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

        // Une ligne de refus pour chaque dossier que les réglages nomment et qui n'est pas parmi `presents` (des noms de
        // dossier) : celui du héros (ou des réglages qui ne le nomment pas), puis celui de chaque type d'ennemi, dans
        // l'ordre des réglages, puis celui de la veilleuse (ou des réglages qui ne le nomment pas). Vide quand tout dossier
        // nommé est là.
        public static List<string> RefusDesDossiersNommes(ReglagesDesModeles reglages, ICollection<string> presents)
        {
            var lignes = new List<string>();
            string heros = reglages?.heros;
            if (string.IsNullOrWhiteSpace(heros))
                lignes.Add("heros : refusé, les réglages des modèles (" + CHEMIN_DES_REGLAGES + ") ne nomment pas son dossier");
            else if (!presents.Contains(heros))
                lignes.Add(heros + " : refusé, aucun dossier");
            foreach (var e in reglages?.ennemis ?? new List<ReglagesDesModeles.DossierDUnType>())
                if (e != null && !string.IsNullOrWhiteSpace(e.dossier) && !presents.Contains(e.dossier) && !lignes.Contains(e.dossier + " : refusé, aucun dossier"))
                    lignes.Add(e.dossier + " : refusé, aucun dossier");
            string veilleuse = reglages?.veilleuse;
            if (string.IsNullOrWhiteSpace(veilleuse))
                lignes.Add("veilleuse : refusé, les réglages des modèles (" + CHEMIN_DES_REGLAGES + ") ne nomment pas son dossier");
            else if (!presents.Contains(veilleuse) && !lignes.Contains(veilleuse + " : refusé, aucun dossier"))
                lignes.Add(veilleuse + " : refusé, aucun dossier");
            return lignes;
        }

        // La ligne du relevé qui dit la veilleuse : le dossier `nom` que les réglages lui donnent et ce que son verdict
        // `verdict` prouve (son squelette humanoïde, son seul geste, le repos, qui boucle sans saut de pose) ; nulle sans
        // dossier nommé, ou sans verdict (le dossier manque : sa ligne de refus le dit déjà).
        public static string LigneDeLaVeilleuse(string nom, Verdict verdict)
        {
            if (string.IsNullOrWhiteSpace(nom) || verdict == null) return null;
            if (!verdict.Accepte) return "veilleuse : « " + nom + " » refusée, voir sa ligne";
            return "veilleuse : « " + nom + " », squelette humanoïde, un seul geste, « " + CalageDesGestes.REPOS + " », qui boucle sans saut de pose";
        }

        // La commande : le relevé écrit dans le fichier de `-larsenReleve`, et redit au journal.
        public static void Controler()
        {
            var arguments = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(arguments, "-larsenReleve");
            string chemin = i >= 0 && i + 1 < arguments.Length ? arguments[i + 1] : null;
            var dossiers = DossiersDeModeles();
            var verdicts = dossiers.Select(ControlerLeDossier).ToList();
            var lignes = new List<string>();
            foreach (var verdict in verdicts)
            {
                lignes.Add(verdict.Ligne);
                lignes.AddRange(verdict.notes.Select(n => verdict.nom + ", sans objet : " + n));
            }
            // Chaque dossier nommé doit être là : sans lui, rien ne prouve les gestes qu'il porterait.
            var reglages = Reglages();
            var absents = RefusDesDossiersNommes(reglages, dossiers.Select(d => Path.GetFileName(d)).ToList());
            lignes.AddRange(absents);
            string veilleuse = reglages?.veilleuse;
            string ligneDeLaVeilleuse = LigneDeLaVeilleuse(veilleuse, verdicts.FirstOrDefault(v => v.nom == veilleuse));
            if (ligneDeLaVeilleuse != null) lignes.Add(ligneDeLaVeilleuse);
            lignes.Add(ControlerLeCorps(HEROS_ACTUEL).Ligne);
            var fautesDesReglages = FautesDesReglages(reglages);
            lignes.AddRange(fautesDesReglages.Select(f => "réglages des modèles : refusés, " + f));
            foreach (var ligne in lignes) Debug.Log("MODELES : " + ligne);
            int code = dossiers.Count > 0 && absents.Count == 0 && verdicts.All(v => v.Accepte) && fautesDesReglages.Count == 0 ? 0 : 1;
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
