using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le calage mesuré d'un personnage dont les animations ne disent pas leurs repères (un personnage de Meshy, dont les
    // gestes viennent d'une bibliothèque) : le chemin des modèles exige un calage (`calage.txt`), et seul ce que les
    // animations font peut alors le dire. Chaque animation est lue sur le corps du dossier, à la cadence des réglages des
    // modèles (`imagesParSecondeDeLaMesure`), et les seuils viennent de `ReglagesDeLaMesure.asset`.
    //   - Boucler : ce que le jeu de gestes dit.
    //   - Le cycle (la course d'un héros, la marche d'un ennemi) : le chemin au sol du bassin d'un bout à l'autre de
    //     l'animation, plus ce que glisse un pied posé pendant sa durée. Une animation sur place glisse ses pieds sous un
    //     bassin immobile ; une animation qui avance garde ses pieds posés sous un bassin qui avance : les deux se mesurent.
    //   - Le coup, par son début et sa fin : autour de l'image où la pointe de l'arme de la main droite va le plus vite, les
    //     images où elle va au moins à `partDuPicDuCoup` de ce pic. Un héros qui ne tient rien reçoit d'abord la pièce que
    //     le jeu pose dans sa main droite (`ArmeTenue`), et la pointe se lit sur elle ; un corps sans arme ni pièce, sur la
    //     main elle-même. Le coup
    //     d'un seul instant (l'annonce d'un ennemi) : l'image du pic.
    //   - La garde, levée puis relâchée : la première et la dernière image où la main la plus haute dépasse `partDeLaGarde`
    //     de sa course au-dessus du bassin.
    // Un repère tient toujours dans son animation, et une fin vient au moins une image après son début. Les mesures sont des
    // fonctions pures de suites de valeurs lues à cadence fixe ; seules `MesurerLeDossier` et `EcrireLeCalage` lisent et
    // écrivent des fichiers.
    public static class MesureDuCalage
    {
        public const string CHEMIN_DES_REGLAGES = ImportDesModeles.DOSSIER + "/ReglagesDeLaMesure.asset";
        public const string MARQUE = "# Mesuré sur les animations du dossier (MesureDuCalage) : leurs fichiers ne disent pas leurs repères.";

        // L'image où la suite est la plus grande ; -1 si elle est vide ou nulle partout.
        public static int Pic(IList<float> valeurs)
        {
            int pic = -1;
            float plus = 0;
            for (int i = 0; i < (valeurs?.Count ?? 0); i++)
                if (valeurs[i] > plus)
                {
                    plus = valeurs[i];
                    pic = i;
                }
            return pic;
        }

        // Les images contiguës, autour du pic, où la suite vaut au moins `part` du pic : la première et la dernière ;
        // (-1, -1) sans pic.
        public static (int debut, int fin) FenetreAutourDuPic(IList<float> valeurs, float part)
        {
            int pic = Pic(valeurs);
            if (pic < 0) return (-1, -1);
            float seuil = valeurs[pic] * part;
            int debut = pic, fin = pic;
            while (debut > 0 && valeurs[debut - 1] >= seuil) debut--;
            while (fin < valeurs.Count - 1 && valeurs[fin + 1] >= seuil) fin++;
            return (debut, fin);
        }

        // La première et la dernière image où la suite dépasse sa plus basse valeur de `part` de sa course ; (-1, -1) si la
        // suite est vide ou plate.
        public static (int debut, int fin) FenetreAuDessus(IList<float> valeurs, float part)
        {
            if (valeurs == null || valeurs.Count == 0) return (-1, -1);
            float bas = valeurs.Min(), haut = valeurs.Max();
            if (!(haut - bas > 1e-5f)) return (-1, -1);
            float seuil = bas + part * (haut - bas);
            int debut = -1, fin = -1;
            for (int i = 0; i < valeurs.Count; i++)
                if (valeurs[i] >= seuil)
                {
                    if (debut < 0) debut = i;
                    fin = i;
                }
            return (debut, fin);
        }

        // La vitesse entre deux images voisines d'une suite de positions lue à `ips` images par seconde, en mètres par
        // seconde, rangée sur la seconde image (la première vaut 0) ; `auSol` ne compte que le chemin horizontal.
        public static List<float> Vitesses(IList<Vector3> positions, int ips, bool auSol = false)
        {
            var vitesses = new List<float>();
            for (int i = 0; i < (positions?.Count ?? 0); i++)
            {
                if (i == 0)
                {
                    vitesses.Add(0);
                    continue;
                }
                var d = positions[i] - positions[i - 1];
                if (auSol) d.y = 0;
                vitesses.Add(d.magnitude * ips);
            }
            return vitesses;
        }

        // Les mètres d'un cycle lu à `ips` images par seconde sur `duree` secondes : le chemin au sol du bassin de la première
        // à la dernière image, plus la vitesse au sol médiane d'un pied posé (à moins de `hauteurDuPiedPose` de sa place la
        // plus basse) fois la durée. -1 si les suites sont vides ou de longueurs différentes.
        public static float MetresParCycle(IList<Vector3> bassin, IList<Vector3> piedGauche, IList<Vector3> piedDroit, int ips, float duree, float hauteurDuPiedPose)
        {
            int n = bassin?.Count ?? 0;
            if (n < 2 || piedGauche == null || piedDroit == null || piedGauche.Count != n || piedDroit.Count != n) return -1;
            var chemin = bassin[n - 1] - bassin[0];
            chemin.y = 0;
            var glisses = new List<float>();
            foreach (var pied in new[] { piedGauche, piedDroit })
            {
                float sol = pied.Min(p => p.y);
                var vitesses = Vitesses(pied, ips, auSol: true);
                for (int i = 1; i < n; i++)
                    if (pied[i].y <= sol + hauteurDuPiedPose && pied[i - 1].y <= sol + hauteurDuPiedPose)
                        glisses.Add(vitesses[i]);
            }
            float glisse = 0;
            if (glisses.Count > 0)
            {
                glisses.Sort();
                glisse = glisses[glisses.Count / 2];
            }
            return chemin.magnitude + glisse * duree;
        }

        // Ce que la lecture d'une animation donne à la mesure : à chaque image, la place du bassin, des pieds, des mains et de
        // la pointe de l'arme (la main droite sans arme).
        public sealed class Lecture
        {
            public float duree;
            public int ips;
            public List<Vector3> bassin = new List<Vector3>();
            public List<Vector3> piedGauche = new List<Vector3>();
            public List<Vector3> piedDroit = new List<Vector3>();
            public List<Vector3> mainGauche = new List<Vector3>();
            public List<Vector3> mainDroite = new List<Vector3>();
            public List<Vector3> pointe = new List<Vector3>();
        }

        static float Secondes(int image, Lecture lecture) => Mathf.Min(lecture.duree, image / (float)lecture.ips);

        // Le calage d'un geste du jeu `jeu` d'après sa lecture ; une fin vient au moins une image après son début, et tout
        // repère tient dans l'animation.
        public static CalageDesGestes.CalageDUnGeste MesurerUnGeste(string geste, Lecture lecture, CalageDesGestes.JeuDeGestes jeu, ReglagesDeLaMesure reglages)
        {
            var calage = new CalageDesGestes.CalageDUnGeste { geste = geste, boucle = jeu.Boucle(geste) };
            if (geste == jeu.aCycle)
                calage.cycle = MetresParCycle(lecture.bassin, lecture.piedGauche, lecture.piedDroit, lecture.ips, lecture.duree, reglages.hauteurDuPiedPose);
            if (jeu.aCoup.Contains(geste) || jeu.aInstant.Contains(geste))
            {
                var vitesses = Vitesses(lecture.pointe, lecture.ips);
                calage.repere = CalageDesGestes.COUP;
                if (jeu.aInstant.Contains(geste))
                {
                    calage.instant = true;
                    calage.debut = Secondes(Math.Max(0, Pic(vitesses)), lecture);
                }
                else
                {
                    var (debut, fin) = FenetreAutourDuPic(vitesses, reglages.partDuPicDuCoup);
                    Borner(calage, debut, fin, lecture);
                }
            }
            else if (geste == jeu.aGarde)
            {
                var hauteurs = new List<float>();
                for (int i = 0; i < lecture.bassin.Count; i++)
                    hauteurs.Add(Mathf.Max(lecture.mainGauche[i].y, lecture.mainDroite[i].y) - lecture.bassin[i].y);
                var (debut, fin) = FenetreAuDessus(hauteurs, reglages.partDeLaGarde);
                calage.repere = CalageDesGestes.GARDE;
                Borner(calage, debut, fin, lecture);
            }
            return calage;
        }

        // Pose le début et la fin d'un repère lu entre les images `debut` et `fin` ; une fenêtre absente ou d'une seule image
        // dure une image, dans l'animation.
        static void Borner(CalageDesGestes.CalageDUnGeste calage, int debut, int fin, Lecture lecture)
        {
            int dernier = Math.Max(1, lecture.bassin.Count - 1);
            if (debut < 0) debut = fin = 0;
            if (fin <= debut) fin = debut + 1;
            if (fin > dernier)
            {
                fin = dernier;
                debut = Math.Max(0, Math.Min(debut, fin - 1));
            }
            calage.debut = Secondes(debut, lecture);
            calage.fin = Mathf.Max(Secondes(fin, lecture), calage.debut + 1e-3f);
        }

        static string Nombre(float x) => x.ToString("0.###", CultureInfo.InvariantCulture).Replace('.', ',');

        // Le texte du calage des gestes `gestes` du jeu `jeu`, dans l'ordre du jeu, comme `CalageDesGestes` le lit.
        public static string Texte(CalageDesGestes.JeuDeGestes jeu, IDictionary<string, CalageDesGestes.CalageDUnGeste> gestes)
        {
            var lignes = new List<string>
            {
                "# Le calage des gestes : une ligne « geste : valeur » par geste ; « # » ouvre un commentaire.",
                "# « boucle » ou « une fois » ; puis, séparés par « ; », « cycle <m> m » (les mètres parcourus en un cycle),",
                "# « coup <début> <fin> », « coup <instant> » ou « garde <levée> <relâchée> », en secondes de l'animation ;",
                "# un coup par son début et sa fin peut dire d'où part son élan, « depuis <instant> ».",
                MARQUE,
            };
            foreach (var nom in jeu.gestes)
            {
                if (!gestes.TryGetValue(nom, out var g)) continue;
                var parties = new List<string> { g.boucle ? "boucle" : "une fois" };
                if (g.cycle > 0) parties.Add("cycle " + Nombre(g.cycle) + " m");
                if (g.repere != null)
                    parties.Add(g.instant ? g.repere + " " + Nombre(g.debut) : g.repere + " " + Nombre(g.debut) + " " + Nombre(g.fin));
                if (g.depart) parties.Add(CalageDesGestes.DEPUIS + " " + Nombre(g.depuis));
                lignes.Add(nom + " : " + string.Join(" ; ", parties));
            }
            return string.Join("\n", lignes) + "\n";
        }

        // Le jeu de gestes que portent les fichiers d'un dossier nommé `nom` : celui du héros, ou à défaut celui d'un
        // ennemi, s'ils y sont tous ; nul sinon.
        public static CalageDesGestes.JeuDeGestes JeuPorte(string nom, IEnumerable<string> fichiers)
        {
            var presents = new HashSet<string>(fichiers, StringComparer.OrdinalIgnoreCase);
            foreach (var jeu in new[] { CalageDesGestes.HEROS, CalageDesGestes.ENNEMI })
                if (jeu.gestes.All(g => presents.Contains(nom + "@" + g + ".fbx"))) return jeu;
            return null;
        }

        // Lit l'animation `clip` sur le corps `corps` (déjà posé dans la scène), de son début à sa fin comprise.
        public static Lecture Lire(GameObject corps, AnimationClip clip, bool boucle, int ips)
        {
            var animateur = corps.GetComponent<Animator>();
            if (animateur == null || !animateur.isHuman) throw new InvalidOperationException("le corps n'a pas d'avatar humanoïde : ses gestes ne se mesurent pas");
            var bassin = animateur.GetBoneTransform(HumanBodyBones.Hips);
            var piedGauche = animateur.GetBoneTransform(HumanBodyBones.LeftFoot);
            var piedDroit = animateur.GetBoneTransform(HumanBodyBones.RightFoot);
            var mainGauche = animateur.GetBoneTransform(HumanBodyBones.LeftHand);
            var mainDroite = animateur.GetBoneTransform(HumanBodyBones.RightHand);
            bool arme = ControleDesModeles.PointeDeLArme(corps, mainDroite, out var pointe);
            var lecture = new Lecture { duree = clip.length, ips = ips };
            using (var lecteur = new LecteurDuModele(animateur, clip, boucle))
            {
                int images = Mathf.Max(1, Mathf.RoundToInt(clip.length * ips));
                for (int k = 0; k <= images; k++)
                {
                    // La dernière image d'une boucle se lit juste avant sa fin : à sa fin, elle reviendrait à son début.
                    double t = Math.Min(k / (double)ips, boucle ? clip.length - 1e-4 : clip.length);
                    lecteur.Poser(t);
                    lecture.bassin.Add(bassin.position);
                    lecture.piedGauche.Add(piedGauche.position);
                    lecture.piedDroit.Add(piedDroit.position);
                    lecture.mainGauche.Add(mainGauche.position);
                    lecture.mainDroite.Add(mainDroite.position);
                    lecture.pointe.Add(arme ? mainDroite.TransformPoint(pointe) : mainDroite.position);
                }
            }
            return lecture;
        }

        // Le calage mesuré du dossier `dossier` (« Assets/Larsen/Modeles/<nom> ») ; nul, la raison dans `faute`, si le dossier
        // ne porte pas tous les gestes d'un héros ou d'un ennemi, ou si son corps, ses animations ou les réglages manquent.
        public static string MesurerLeDossier(string dossier, out string faute)
        {
            faute = null;
            string nom = Path.GetFileName(dossier.TrimEnd('/'));
            var fichiers = Directory.Exists(dossier) ? Directory.GetFiles(dossier, "*.fbx").Select(Path.GetFileName).ToList() : new List<string>();
            var jeu = JeuPorte(nom, fichiers);
            if (jeu == null)
            {
                faute = "le dossier ne porte ni les gestes d'un héros ni ceux d'un ennemi : aucun calage à mesurer";
                return null;
            }
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLaMesure>(CHEMIN_DES_REGLAGES);
            var modeles = ControleDesModeles.Reglages();
            if (reglages == null || reglages.Fautes().Count > 0 || modeles == null || modeles.imagesParSecondeDeLaMesure <= 0)
            {
                faute = "les réglages de la mesure (" + CHEMIN_DES_REGLAGES + ") ou des modèles manquent ou sont faux";
                return null;
            }
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(dossier + "/" + nom + ".fbx");
            if (modele == null)
            {
                faute = "aucun corps (" + nom + ".fbx)";
                return null;
            }
            var corps = Object.Instantiate(modele);
            try
            {
                corps.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                // Le corps d'un héros qui ne tient rien dans sa main droite y reçoit la pièce que le jeu lui pose : la pointe
                // du coup se lit sur elle.
                if (jeu == CalageDesGestes.HEROS) ArmeTenue.Tenir(corps, ControleDesModeles.ArmeAPoser(modele), modeles);
                var gestes = new Dictionary<string, CalageDesGestes.CalageDUnGeste>();
                foreach (var geste in jeu.gestes)
                {
                    var clip = ControleDesModeles.AnimationDe(dossier + "/" + nom + "@" + geste + ".fbx");
                    if (clip == null)
                    {
                        faute = nom + "@" + geste + ".fbx : aucune animation";
                        return null;
                    }
                    var lecture = Lire(corps, clip, jeu.Boucle(geste), modeles.imagesParSecondeDeLaMesure);
                    gestes[geste] = MesurerUnGeste(geste, lecture, jeu, reglages);
                }
                return Texte(jeu, gestes);
            }
            catch (InvalidOperationException e)
            {
                faute = e.Message;
                return null;
            }
            finally
            {
                Object.DestroyImmediate(corps);
            }
        }

        // Écrit le calage mesuré du dossier s'il n'en a pas, et l'importe ; un calage déjà là n'est jamais réécrit. Rend ce
        // qui a été fait, en une phrase.
        public static string EcrireLeCalage(string dossier)
        {
            string chemin = dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE;
            if (File.Exists(chemin)) return "calage déjà là, gardé";
            string texte = MesurerLeDossier(dossier, out string faute);
            if (texte == null) return "aucun calage mesuré : " + faute;
            File.WriteAllText(chemin, texte, new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(chemin, ImportAssetOptions.ForceSynchronousImport);
            return "calage mesuré et écrit (" + CalageDesGestes.FICHIER_DE_CALAGE + ")";
        }

        // La commande : `-executeMethod Larsen.MesureDuCalage.Mesurer -larsenModele <nom>` écrit le calage mesuré du dossier
        // `Modeles/<nom>/` s'il n'en a pas, le dit au journal, et sort 0 s'il est là ensuite, 1 sinon.
        public static void Mesurer()
        {
            var arguments = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(arguments, "-larsenModele");
            string nom = i >= 0 && i + 1 < arguments.Length ? arguments[i + 1] : null;
            if (string.IsNullOrWhiteSpace(nom))
            {
                Debug.LogError("CALAGE : -larsenModele <nom> manque");
                EditorApplication.Exit(1);
                return;
            }
            string dossier = ImportDesModeles.DOSSIER + "/" + nom;
            string fait = EcrireLeCalage(dossier);
            bool la = File.Exists(dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE);
            if (la) Debug.Log("CALAGE : " + nom + " : " + fait);
            else Debug.LogError("CALAGE : " + nom + " : " + fait);
            EditorApplication.Exit(la ? 0 : 1);
        }
    }
}
