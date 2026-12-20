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
    //   - Un geste facultatif du héros (`attaque-2`, `attaque-3`, `coup-de-dash`) se mesure sur la lame tenue : son coup
    //     commence à la première image de la fenêtre autour du pic où la lame (du poignet à la pointe) entre dans la part
    //     de disque du coup qu'il joue, et finit avec la fenêtre ; son élan part de la pose la plus armée (la lame la plus
    //     loin du regard), la plus tardive à égalité, parmi celles d'où l'élan joue l'animation sous
    //     `vitesseMaximaleDeLElan` fois sa vitesse.
    //   - Un geste joué d'un seul tenant (le dash et le coup reçu du héros, le coup reçu d'un ennemi) reçoit la portion de son
    //     animation que sa durée de jeu permet sous `vitesseMaximaleDUnGeste` : le dash, la fenêtre où le bassin parcourt
    //     le plus de chemin ; le coup reçu, la fenêtre centrée sur l'image où le bassin recule le plus vite. Une animation
    //     qui tient entière sous le plafond n'en reçoit pas.
    //   - Un calage déjà là n'est jamais réécrit : il reçoit seulement, en fin de fichier, la ligne mesurée de chaque geste
    //     facultatif présent qui n'en a pas.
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

        // Ce que la lecture d'une animation donne à la mesure : le regard du corps, et à chaque image, la place du bassin, des
        // pieds, des mains et de la pointe de l'arme (la main droite sans arme).
        public sealed class Lecture
        {
            public float duree;
            public int ips;
            public Vector3 avant = Vector3.forward;
            public List<Vector3> bassin = new List<Vector3>();
            public List<Vector3> piedGauche = new List<Vector3>();
            public List<Vector3> piedDroit = new List<Vector3>();
            public List<Vector3> mainGauche = new List<Vector3>();
            public List<Vector3> mainDroite = new List<Vector3>();
            public List<Vector3> pointe = new List<Vector3>();
        }

        // L'écart de temps que la mesure de l'élan garde sous son plafond : l'arrondi des repères écrits au millième.
        const float MARGE_DE_L_ELAN_S = 1e-3f;

        static float Secondes(int image, Lecture lecture) => Mathf.Min(lecture.duree, image / (float)lecture.ips);

        // À chaque image, l'angle au sol de la lame (du poignet à la pointe) avec le regard, en degrés ; NaN quand elle ne se
        // lit pas au sol (dressée, ou sans arme).
        public static List<float> AnglesDeLaLame(Lecture lecture)
        {
            var angles = new List<float>();
            for (int i = 0; i < lecture.pointe.Count && i < lecture.mainDroite.Count; i++)
                angles.Add(ControleDesModeles.AngleAuSol(lecture.pointe[i] - lecture.mainDroite[i], lecture.avant));
            return angles;
        }

        // Le calage d'un geste facultatif du héros d'après sa lecture : il ne boucle pas ; son coup commence à la première
        // image de la fenêtre autour du pic de vitesse de la pointe où la lame entre dans la part de disque de
        // `demiAngle` degrés (le début de la fenêtre si elle n'y entre pas), et finit avec la fenêtre, au moins une image
        // après ; son élan, de `elan` secondes de jeu, part de la pose la plus armée (la lame la plus loin du regard), la
        // plus tardive à égalité, parmi les images d'où il joue l'animation jusqu'au début du coup à `vitesseMaximale` fois
        // sa vitesse au plus.
        public static CalageDesGestes.CalageDUnGeste MesurerUnGesteFacultatif(string geste, Lecture lecture, ReglagesDeLaMesure reglages, float demiAngle,
            float elan, float vitesseMaximale)
        {
            var calage = new CalageDesGestes.CalageDUnGeste { geste = geste, boucle = false, repere = CalageDesGestes.COUP };
            var vitesses = Vitesses(lecture.pointe, lecture.ips);
            var (debut, fin) = FenetreAutourDuPic(vitesses, reglages.partDuPicDuCoup);
            var angles = AnglesDeLaLame(lecture);
            int entree = debut;
            for (int i = Math.Max(0, debut); debut >= 0 && i <= fin && i < angles.Count; i++)
                if (angles[i] <= demiAngle)
                {
                    entree = i;
                    break;
                }
            Borner(calage, entree, Math.Max(fin, entree), lecture);

            // L'élan : au plus tôt, de là où il jouerait l'animation à sa vitesse maximale, la marge gardée sous le plafond.
            double auPlusTot = Math.Max(0, calage.debut - vitesseMaximale * Math.Max(0, elan) + MARGE_DE_L_ELAN_S);
            int dernier = Mathf.RoundToInt(calage.debut * lecture.ips);
            int meilleure = -1;
            for (int k = (int)Math.Ceiling(auPlusTot * lecture.ips - 1e-6); k < dernier && k < angles.Count; k++)
            {
                float a = float.IsNaN(angles[k]) ? -1 : angles[k];
                float b = meilleure < 0 || float.IsNaN(angles[meilleure]) ? -1 : angles[meilleure];
                if (meilleure < 0 || a >= b) meilleure = k;
            }
            double depuis = meilleure >= 0 ? meilleure / (double)lecture.ips : auPlusTot;
            // Écrit au millième supérieur, le départ ne recule jamais au-delà de ce que le plafond permet.
            depuis = Math.Ceiling(depuis * 1000 - 1e-6) / 1000;
            if (depuis < calage.debut - 1e-4)
            {
                calage.depart = true;
                calage.depuis = (float)depuis;
            }
            return calage;
        }

        // Le nombre d'intervalles entre images, lus à `ips` images par seconde, d'une portion de clip jouée en `dureeDeJeu`
        // secondes à `vitesseMaximale` fois sa vitesse au plus ; 0 sans durée, sans plafond ou sans cadence.
        public static int ImagesDeLaPortion(double dureeDeJeu, float vitesseMaximale, int ips)
        {
            if (!(dureeDeJeu > 0) || !(vitesseMaximale > 0) || ips <= 0) return 0;
            return Math.Max(0, (int)Math.Floor(vitesseMaximale * dureeDeJeu * ips + 1e-4));
        }

        // La première image de la fenêtre de `images` intervalles où le bassin parcourt le plus de chemin, la plus tôt à
        // égalité ; -1 si la suite n'est pas plus longue que la fenêtre.
        public static int FenetreLaPlusVive(IList<Vector3> bassin, int images)
        {
            int n = bassin?.Count ?? 0;
            if (images <= 0 || n - 1 <= images) return -1;
            var pas = new float[n];
            for (int i = 1; i < n; i++) pas[i] = (bassin[i] - bassin[i - 1]).magnitude;
            float chemin = 0;
            for (int i = 1; i <= images; i++) chemin += pas[i];
            int meilleure = 0;
            float plus = chemin;
            for (int k = 1; k + images < n; k++)
            {
                chemin += pas[k + images] - pas[k];
                if (chemin > plus + 1e-6f)
                {
                    plus = chemin;
                    meilleure = k;
                }
            }
            return meilleure;
        }

        // La première image de la fenêtre de `images` intervalles centrée sur l'image où le bassin recule le plus vite (contre
        // le regard `avant`, au sol), bornée à la suite ; sur l'image où il va le plus vite s'il ne recule jamais. -1 si la
        // suite n'est pas plus longue que la fenêtre.
        public static int FenetreDuRecul(IList<Vector3> bassin, Vector3 avant, int images)
        {
            int n = bassin?.Count ?? 0;
            if (images <= 0 || n - 1 <= images) return -1;
            var arriere = new Vector3(-avant.x, 0, -avant.z);
            arriere = arriere.sqrMagnitude > 0 ? arriere.normalized : Vector3.back;
            var recul = new List<float> { 0 };
            var vitesse = new List<float> { 0 };
            for (int i = 1; i < n; i++)
            {
                var d = bassin[i] - bassin[i - 1];
                recul.Add(Math.Max(0, Vector3.Dot(d, arriere)));
                vitesse.Add(d.magnitude);
            }
            int pic = Pic(recul);
            if (pic < 0) pic = Pic(vitesse);
            if (pic < 0) pic = 0;
            return Math.Max(0, Math.Min(n - 1 - images, pic - images / 2));
        }

        // Pose sur `geste` la portion de `images` intervalles qui commence à l'image `debut` de la lecture, écrite au
        // millième : le début au millième supérieur, la fin au millième inférieur et dans l'animation, de sorte qu'elle ne
        // dure jamais plus que la fenêtre lue.
        public static void PoserLaPortion(CalageDesGestes.CalageDUnGeste geste, Lecture lecture, int debut, int images)
        {
            double d = Math.Ceiling(debut / (double)lecture.ips * 1000 - 1e-6) / 1000;
            double f = Math.Floor(Math.Min((debut + images) / (double)lecture.ips, lecture.duree) * 1000 + 1e-6) / 1000;
            geste.portion = true;
            geste.debutDeLaPortion = (float)d;
            geste.finDeLaPortion = (float)Math.Max(f, d + 1e-3);
        }

        // Pose sur le geste d'un seul tenant `geste` la portion que la mesure lit dans son animation, jouée en `dureeDeJeu`
        // secondes à `vitesseMaximale` fois sa vitesse au plus : le dash, la plus vive (`FenetreLaPlusVive`) ; le coup reçu,
        // celle de son recul (`FenetreDuRecul`). Une animation qui tient entière sous le plafond n'en reçoit pas : elle se
        // joue entière. Rend vrai si une portion a été posée.
        public static bool MesurerLaPortion(CalageDesGestes.CalageDUnGeste geste, Lecture lecture, double dureeDeJeu, float vitesseMaximale)
        {
            if (geste == null || lecture == null) return false;
            int images = ImagesDeLaPortion(dureeDeJeu, vitesseMaximale, lecture.ips);
            if (images <= 0 || lecture.duree <= vitesseMaximale * dureeDeJeu * (1 + 1e-4)) return false;
            int debut = geste.geste == CalageDesGestes.COUP_RECU ? FenetreDuRecul(lecture.bassin, lecture.avant, images) : FenetreLaPlusVive(lecture.bassin, images);
            if (debut < 0) return false;
            PoserLaPortion(geste, lecture, debut, images);
            return true;
        }

        // Pose sur `annonce` (le coup d'un seul instant d'un ennemi, son repère déjà dit) le départ de sa montée d'après la
        // lecture de son animation : seulement si, jouée de son début en `montee` secondes, elle irait au-delà de
        // `vitesseMaximale` fois sa vitesse. Le départ est alors, parmi les images d'où elle joue jusqu'au repère sous ce
        // plafond, celle où la pointe de l'arme de la main droite est la plus haute, la plus tardive à égalité : une pose où
        // l'arme est déjà levée. Écrit au millième supérieur, il ne recule jamais au-delà de ce que le plafond permet. Rend
        // vrai si un départ a été posé.
        public static bool PoserLeDepartDeLAnnonce(CalageDesGestes.CalageDUnGeste annonce, Lecture lecture, double montee, float vitesseMaximale)
        {
            if (annonce == null || annonce.repere != CalageDesGestes.COUP || !annonce.instant || lecture == null || double.IsNaN(montee)) return false;
            double auPlusTot = annonce.debut - vitesseMaximale * Math.Max(0, montee) + MARGE_DE_L_ELAN_S;
            if (auPlusTot <= MARGE_DE_L_ELAN_S) return false;
            int dernier = Mathf.RoundToInt(annonce.debut * lecture.ips);
            int meilleure = -1;
            for (int k = (int)Math.Ceiling(auPlusTot * lecture.ips - 1e-6); k < dernier && k < lecture.pointe.Count; k++)
                if (meilleure < 0 || lecture.pointe[k].y >= lecture.pointe[meilleure].y) meilleure = k;
            double depuis = meilleure >= 0 ? meilleure / (double)lecture.ips : auPlusTot;
            depuis = Math.Ceiling(depuis * 1000 - 1e-6) / 1000;
            if (!(depuis < annonce.debut - 1e-4)) return false;
            annonce.depart = true;
            annonce.depuis = (float)depuis;
            return true;
        }

        // La plus courte montée de l'annonce, en secondes, parmi les types d'ennemi `types` (lus dans le catalogue livré), au
        // tempo des combats ; NaN, la raison dans `faute`, si aucun type n'est donné, ou qu'un type, le catalogue ou le tempo
        // manque.
        public static double MonteeDesTypes(IEnumerable<string> types, out string faute)
        {
            faute = null;
            var liste = (types ?? Enumerable.Empty<string>()).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToList();
            if (liste.Count == 0)
            {
                faute = "aucun type d'ennemi ne porte ce dossier (ReglagesDesModeles.ennemis, ou -larsenType <type>) : la durée de son annonce ne se lit pas";
                return double.NaN;
            }
            var catalogue = ControleDesModeles.CatalogueDesEnnemisLivre();
            double tempo = ControleDesModeles.TempoDesCombats();
            if (catalogue == null || double.IsNaN(tempo))
            {
                faute = "le catalogue des ennemis ou le tempo des combats manquent : la durée de l'annonce ne se lit pas";
                return double.NaN;
            }
            double montee = double.PositiveInfinity;
            foreach (var type in liste)
            {
                var r = catalogue.Trouver(type);
                if (r == null)
                {
                    faute = "le catalogue des ennemis ne connaît pas le type « " + type + " »";
                    return double.NaN;
                }
                montee = Math.Min(montee, CalageDesGestes.DureeDeLaMontee(r.tempsDAnnonce, tempo, r.avanceDuDepart));
            }
            return montee;
        }

        // Les types d'ennemi qui portent le dossier `nom` : `type` s'il est donné, ceux que les réglages des modèles lui
        // donnent sinon.
        static List<string> TypesDuDossier(string nom, string type) => ControleDesModeles.TypesDuDossier(nom, ControleDesModeles.Reglages(), type);

        // Pose dans la main droite du corps `corps` (une copie de `modele`, du dossier `nom`) la pièce que les réglages
        // `modeles` font tenir au premier type qui porte le dossier (`type` ; nul : ceux des réglages), tenue comme ils le
        // disent : la pointe de l'arme se lit alors sur elle, comme le jeu la montre.
        static void TenirLaPieceDUnEnnemi(GameObject corps, GameObject modele, string nom, string type, ReglagesDesModeles modeles)
        {
            var duType = modeles?.DuType(TypesDuDossier(nom, type).FirstOrDefault());
            var piece = ControleDesModeles.ArmeAPoserDUnEnnemi(modele, duType);
            if (piece != null) ArmeTenue.Tenir(corps, piece, duType.Tenue);
        }

        // La lecture du geste `geste` du dossier `dossier` (« Assets/Larsen/Modeles/<nom> ») sur son corps posé à l'origine, à
        // la cadence de la mesure, tenant la pièce que les réglages font tenir au type qui le porte (`type` ; nul : celui des
        // réglages des modèles) ; nulle, la raison dans `faute`, si le corps, l'animation ou les réglages manquent.
        public static Lecture LireLeGeste(string dossier, string geste, out string faute, string type = null)
        {
            faute = null;
            string nom = Path.GetFileName(dossier.TrimEnd('/'));
            var modeles = ControleDesModeles.Reglages();
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(dossier + "/" + nom + ".fbx");
            var clip = ControleDesModeles.AnimationDe(dossier + "/" + nom + "@" + geste + ".fbx");
            if (modeles == null || modeles.imagesParSecondeDeLaMesure <= 0) faute = "les réglages des modèles manquent ou sont faux";
            else if (modele == null) faute = "aucun corps (" + nom + ".fbx)";
            else if (clip == null) faute = nom + "@" + geste + ".fbx : aucune animation";
            if (faute != null) return null;
            var corps = Object.Instantiate(modele);
            try
            {
                corps.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                TenirLaPieceDUnEnnemi(corps, modele, nom, type, modeles);
                return Lire(corps, clip, CalageDesGestes.ENNEMI.Boucle(geste), modeles.imagesParSecondeDeLaMesure);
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

        // Le calage de l'annonce du dossier d'ennemi `dossier`, son repère lu dans `calage`, avec le départ que la mesure lui
        // pose pour les types `type` (nul : ceux des réglages des modèles) ; nul, la raison dans `faute`, si le calage ne dit
        // pas le coup de l'annonce ou que la lecture ou la durée de l'annonce manquent.
        public static CalageDesGestes.CalageDUnGeste MesurerLeDepartDeLAnnonce(string dossier, CalageDesGestes.Calage calage, string type, out string faute)
        {
            faute = null;
            string nom = Path.GetFileName(dossier.TrimEnd('/'));
            if (calage == null || !calage.gestes.TryGetValue(CalageDesGestes.GESTE_A_INSTANT, out var lu) || lu.repere != CalageDesGestes.COUP || !lu.instant)
            {
                faute = "le calage ne dit pas l'instant du coup de « " + CalageDesGestes.GESTE_A_INSTANT + " »";
                return null;
            }
            double montee = MonteeDesTypes(TypesDuDossier(nom, type), out faute);
            if (double.IsNaN(montee)) return null;
            var lecture = LireLeGeste(dossier, CalageDesGestes.GESTE_A_INSTANT, out faute, type);
            if (lecture == null) return null;
            var annonce = new CalageDesGestes.CalageDUnGeste { geste = lu.geste, boucle = lu.boucle, repere = lu.repere, debut = lu.debut, instant = true };
            PoserLeDepartDeLAnnonce(annonce, lecture, montee, ControleDesModeles.Reglages().vitesseMaximaleDeLAnnonce);
            return annonce;
        }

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

        // La ligne du calage du geste `g`, comme `CalageDesGestes` la lit.
        public static string Ligne(CalageDesGestes.CalageDUnGeste g) => Ligne(g.geste, g);

        // La ligne du calage `g` sous le nom de geste `nom`.
        static string Ligne(string nom, CalageDesGestes.CalageDUnGeste g)
        {
            var parties = new List<string> { g.boucle ? "boucle" : "une fois" };
            if (g.cycle > 0) parties.Add("cycle " + Nombre(g.cycle) + " m");
            if (g.repere != null)
                parties.Add(g.instant ? g.repere + " " + Nombre(g.debut) : g.repere + " " + Nombre(g.debut) + " " + Nombre(g.fin));
            if (g.depart) parties.Add(CalageDesGestes.DEPUIS + " " + Nombre(g.depuis));
            if (g.portion) parties.Add(CalageDesGestes.PORTION + " " + Nombre(g.debutDeLaPortion) + " " + Nombre(g.finDeLaPortion));
            return nom + " : " + string.Join(" ; ", parties);
        }

        // Le texte du calage des gestes `gestes` du jeu `jeu`, dans l'ordre du jeu puis de ses gestes facultatifs, comme
        // `CalageDesGestes` le lit.
        public static string Texte(CalageDesGestes.JeuDeGestes jeu, IDictionary<string, CalageDesGestes.CalageDUnGeste> gestes)
        {
            var lignes = new List<string>
            {
                "# Le calage des gestes : une ligne « geste : valeur » par geste ; « # » ouvre un commentaire.",
                "# « boucle » ou « une fois » ; puis, séparés par « ; », « cycle <m> m » (les mètres parcourus en un cycle),",
                "# « coup <début> <fin> », « coup <instant> » ou « garde <levée> <relâchée> », en secondes de l'animation ;",
                "# un coup par son début et sa fin peut dire d'où part son élan, « depuis <instant> » ;",
                "# un geste joué d'un seul tenant (le dash, le coup reçu) peut dire la portion qu'il joue, « portion <début> <fin> ».",
                MARQUE,
            };
            foreach (var nom in jeu.gestes.Concat(jeu.facultatifs))
                if (gestes.TryGetValue(nom, out var g)) lignes.Add(Ligne(nom, g));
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
            var lecture = new Lecture { duree = clip.length, ips = ips, avant = corps.transform.forward };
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
        // Un héros y mesure aussi chaque geste facultatif présent ; un ennemi, le départ de son annonce, pour les types `type`
        // (nul : ceux que les réglages des modèles donnent au dossier).
        public static string MesurerLeDossier(string dossier, out string faute, string type = null)
        {
            var gestes = MesurerLesGestes(dossier, null, out var jeu, out faute, type);
            return gestes != null ? Texte(jeu, gestes) : null;
        }

        // Le nom de chaque geste facultatif du héros dont le fichier est dans le dossier nommé `nom`, parmi `fichiers`.
        static List<string> FacultatifsPresents(string nom, IEnumerable<string> fichiers)
        {
            var presents = new HashSet<string>(fichiers, StringComparer.OrdinalIgnoreCase);
            return CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS.Where(g => presents.Contains(nom + "@" + g + ".fbx")).ToList();
        }

        // Le calage mesuré des gestes `aMesurer` du dossier `dossier` (nul : chaque geste de son jeu, et pour un héros chaque
        // geste facultatif présent) ; `jeu` est le jeu que le dossier porte. Nul, la raison dans `faute`, si le dossier ne
        // porte pas tous les gestes d'un héros ou d'un ennemi, ou si son corps, ses animations ou les réglages manquent.
        static Dictionary<string, CalageDesGestes.CalageDUnGeste> MesurerLesGestes(string dossier, IList<string> aMesurer, out CalageDesGestes.JeuDeGestes jeu, out string faute, string type = null)
        {
            faute = null;
            string nom = Path.GetFileName(dossier.TrimEnd('/'));
            var fichiers = Directory.Exists(dossier) ? Directory.GetFiles(dossier, "*.fbx").Select(Path.GetFileName).ToList() : new List<string>();
            jeu = JeuPorte(nom, fichiers);
            if (jeu == null)
            {
                faute = "le dossier ne porte ni les gestes d'un héros ni ceux d'un ennemi : aucun calage à mesurer";
                return null;
            }
            var facultatifs = jeu == CalageDesGestes.HEROS ? FacultatifsPresents(nom, fichiers) : new List<string>();
            var liste = aMesurer ?? jeu.gestes.Concat(facultatifs).ToList();
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLaMesure>(CHEMIN_DES_REGLAGES);
            var modeles = ControleDesModeles.Reglages();
            if (reglages == null || reglages.Fautes().Count > 0 || modeles == null || modeles.imagesParSecondeDeLaMesure <= 0)
            {
                faute = "les réglages de la mesure (" + CHEMIN_DES_REGLAGES + ") ou des modèles manquent ou sont faux";
                return null;
            }
            var heros = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(ControleDesModeles.CHEMIN_DES_REGLAGES_DU_HEROS);
            var porte = jeu;
            if (heros == null && liste.Any(g => porte.EstFacultatif(g) || (porte == CalageDesGestes.HEROS && g == CalageDesGestes.DASH)))
            {
                faute = "les réglages du héros (" + ControleDesModeles.CHEMIN_DES_REGLAGES_DU_HEROS + ") manquent : le coup des gestes facultatifs et la durée du dash ne se lisent pas";
                return null;
            }
            // La durée de jeu de chaque geste d'un seul tenant : sa portion se mesure sous `vitesseMaximaleDUnGeste`.
            var dureesDeJeu = jeu == CalageDesGestes.HEROS ? CalageDesGestes.DureesDeJeuDuHeros(heros, modeles) : CalageDesGestes.DureesDeJeuDUnEnnemi(modeles);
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
                else if (jeu == CalageDesGestes.ENNEMI) TenirLaPieceDUnEnnemi(corps, modele, nom, type, modeles);
                var gestes = new Dictionary<string, CalageDesGestes.CalageDUnGeste>();
                foreach (var geste in liste)
                {
                    var clip = ControleDesModeles.AnimationDe(dossier + "/" + nom + "@" + geste + ".fbx");
                    if (clip == null)
                    {
                        faute = nom + "@" + geste + ".fbx : aucune animation";
                        return null;
                    }
                    var lecture = Lire(corps, clip, jeu.Boucle(geste), modeles.imagesParSecondeDeLaMesure);
                    if (jeu.EstFacultatif(geste))
                    {
                        var coup = CalageDesGestes.CoupDuGeste(heros, geste);
                        if (coup == null)
                        {
                            faute = "la suite des réglages du héros n'a pas le coup que joue « " + geste + " »";
                            return null;
                        }
                        gestes[geste] = MesurerUnGesteFacultatif(geste, lecture, reglages, coup.Value.demiAngle, coup.Value.elan, modeles.vitesseMaximaleDeLElan);
                    }
                    else gestes[geste] = MesurerUnGeste(geste, lecture, jeu, reglages);
                    if (jeu.PeutDireSaPortion(geste) && dureesDeJeu.TryGetValue(geste, out float dureeDeJeu))
                        MesurerLaPortion(gestes[geste], lecture, dureeDeJeu, modeles.vitesseMaximaleDUnGeste);
                    // L'annonce d'un ennemi part d'une pose armée quand sa durée la jouerait au-delà de son plafond.
                    if (jeu == CalageDesGestes.ENNEMI && geste == CalageDesGestes.GESTE_A_INSTANT)
                    {
                        double montee = MonteeDesTypes(TypesDuDossier(nom, type), out _);
                        if (!double.IsNaN(montee)) PoserLeDepartDeLAnnonce(gestes[geste], lecture, montee, modeles.vitesseMaximaleDeLAnnonce);
                    }
                }
                return gestes;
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

        // Écrit le calage mesuré du dossier s'il n'en a pas, et l'importe. Un calage déjà là n'est jamais réécrit : celui d'un
        // héros reçoit seulement, en fin de fichier, la ligne mesurée de chaque geste facultatif présent qui n'en a pas ;
        // celui d'un ennemi, seulement le départ de son annonce sur sa ligne, s'il lui en faut un et qu'elle n'en dit pas
        // (`type` : le type d'ennemi qui porte le dossier ; nul : ceux des réglages des modèles). Rejoué, rien ne s'écrit.
        // Rend ce qui a été fait, en une phrase.
        public static string EcrireLeCalage(string dossier, string type = null)
        {
            string chemin = dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE;
            if (File.Exists(chemin)) return CompleterLeCalage(dossier, chemin, type);
            string texte = MesurerLeDossier(dossier, out string faute, type);
            if (texte == null) return "aucun calage mesuré : " + faute;
            File.WriteAllText(chemin, texte, new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(chemin, ImportAssetOptions.ForceSynchronousImport);
            return "calage mesuré et écrit (" + CalageDesGestes.FICHIER_DE_CALAGE + ")";
        }

        // Complète le calage déjà là `chemin` : pour un héros, la ligne mesurée de chaque geste facultatif présent qui n'en a
        // pas, sans toucher à une ligne déjà là ; pour un ennemi, le départ de son annonce, ajouté à sa seule ligne.
        static string CompleterLeCalage(string dossier, string chemin, string type)
        {
            const string GARDE = "calage déjà là, gardé";
            string nom = Path.GetFileName(dossier.TrimEnd('/'));
            var fichiers = Directory.Exists(dossier) ? Directory.GetFiles(dossier, "*.fbx").Select(Path.GetFileName).ToList() : new List<string>();
            var porte = JeuPorte(nom, fichiers);
            string texte = File.ReadAllText(chemin);
            var calage = CalageDesGestes.LireLeCalage(texte);
            if (porte == CalageDesGestes.ENNEMI) return CompleterLAnnonce(dossier, chemin, texte, calage, type);
            if (porte != CalageDesGestes.HEROS) return GARDE;
            var manquants = FacultatifsPresents(nom, fichiers).Where(g => !calage.gestes.ContainsKey(g)).ToList();
            if (manquants.Count == 0) return GARDE;
            var mesures = MesurerLesGestes(dossier, manquants, out _, out string faute);
            if (mesures == null) return GARDE + " ; aucune ligne mesurée pour " + string.Join(", ", manquants) + " : " + faute;
            var ajout = new System.Text.StringBuilder();
            if (texte.Length > 0 && !texte.EndsWith("\n")) ajout.Append('\n');
            foreach (var geste in manquants) ajout.Append(Ligne(mesures[geste])).Append('\n');
            File.AppendAllText(chemin, ajout.ToString(), new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(chemin, ImportAssetOptions.ForceSynchronousImport);
            return GARDE + " ; mesuré et ajouté : " + string.Join(", ", manquants);
        }

        // Ajoute à la ligne de l'annonce du calage d'ennemi déjà là `chemin` (de texte `texte`, lu en `calage`) le départ que
        // la mesure lui pose, si elle n'en dit pas et qu'il lui en faut un ; toute autre ligne reste telle quelle.
        static string CompleterLAnnonce(string dossier, string chemin, string texte, CalageDesGestes.Calage calage, string type)
        {
            const string GARDE = "calage déjà là, gardé";
            if (calage.gestes.TryGetValue(CalageDesGestes.GESTE_A_INSTANT, out var lu) && lu.depart) return GARDE;
            var annonce = MesurerLeDepartDeLAnnonce(dossier, calage, type, out string faute);
            if (annonce == null) return GARDE + " ; aucun départ mesuré pour « " + CalageDesGestes.GESTE_A_INSTANT + " » : " + faute;
            if (!annonce.depart) return GARDE + " ; « " + CalageDesGestes.GESTE_A_INSTANT + " » tient sous son plafond sans départ";
            string remplace = RemplacerLaLigne(texte, CalageDesGestes.GESTE_A_INSTANT, Ligne(annonce));
            if (remplace == null) return GARDE + " ; la ligne de « " + CalageDesGestes.GESTE_A_INSTANT + " » ne se retrouve pas dans le fichier";
            File.WriteAllText(chemin, remplace, new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(chemin, ImportAssetOptions.ForceSynchronousImport);
            return GARDE + " ; départ de « " + CalageDesGestes.GESTE_A_INSTANT + " » mesuré et ajouté : " + Ligne(annonce);
        }

        // Le texte de calage `texte` où la seule ligne du geste `geste` devient `nouvelle`, sa fin de ligne gardée ; nul si
        // le geste n'y a pas exactement une ligne. Les commentaires et les autres lignes restent tels quels.
        public static string RemplacerLaLigne(string texte, string geste, string nouvelle)
        {
            var lignes = texte.Split('\n');
            int remplacees = 0;
            for (int i = 0; i < lignes.Length; i++)
            {
                string ligne = lignes[i].TrimEnd('\r').Trim();
                if (ligne.StartsWith("#") || ligne.IndexOf(':') < 0 || ligne.Substring(0, ligne.IndexOf(':')).Trim() != geste) continue;
                lignes[i] = nouvelle + (lignes[i].EndsWith("\r") ? "\r" : "");
                remplacees++;
            }
            return remplacees == 1 ? string.Join("\n", lignes) : null;
        }

        // Remesure les gestes `gestes` du calage déjà là du dossier `dossier` : la ligne de chacun devient celle que la mesure
        // rend sur son animation, toute autre ligne restant telle quelle (`type` : le type d'ennemi qui porte le dossier ; nul :
        // ceux des réglages des modèles). Sert quand l'animation d'un geste est remplacée. Rend ce qui a été fait, en une
        // phrase ; rien ne s'écrit si une mesure ou une ligne manque.
        public static string RemesurerLesGestes(string dossier, IList<string> gestes, string type = null)
        {
            string chemin = dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE;
            if (!File.Exists(chemin)) return "aucun calage à remesurer (" + CalageDesGestes.FICHIER_DE_CALAGE + ")";
            if (gestes == null || gestes.Count == 0) return "aucun geste à remesurer";
            var mesures = MesurerLesGestes(dossier, gestes, out _, out string faute, type);
            if (mesures == null) return "rien de remesuré : " + faute;
            string texte = File.ReadAllText(chemin);
            foreach (var geste in gestes)
            {
                texte = RemplacerLaLigne(texte, geste, Ligne(mesures[geste]));
                if (texte == null) return "rien de remesuré : la ligne de « " + geste + " » ne se retrouve pas dans le calage";
            }
            File.WriteAllText(chemin, texte, new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(chemin, ImportAssetOptions.ForceSynchronousImport);
            return "remesuré : " + string.Join(" ; ", gestes.Select(g => Ligne(mesures[g])));
        }

        // La commande : `-executeMethod Larsen.MesureDuCalage.Mesurer -larsenModele <nom> [-larsenType <type>]
        // [-larsenRemesurer <geste>[,<geste>…]]` écrit le calage mesuré du dossier `Modeles/<nom>/` s'il n'en a pas, ou le
        // complète (`EcrireLeCalage`) ; avec `-larsenRemesurer`, remesure ces gestes dans le calage déjà là
        // (`RemesurerLesGestes`). Elle le dit au journal, et sort 0 si le calage est là ensuite et que la remesure a tout
        // écrit, 1 sinon. `-larsenType` dit le type d'ennemi que le dossier portera, quand les réglages des modèles ne le
        // nomment pas encore.
        public static void Mesurer()
        {
            var arguments = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(arguments, "-larsenModele");
            string nom = i >= 0 && i + 1 < arguments.Length ? arguments[i + 1] : null;
            int j = Array.IndexOf(arguments, "-larsenType");
            string type = j >= 0 && j + 1 < arguments.Length ? arguments[j + 1] : null;
            int k = Array.IndexOf(arguments, "-larsenRemesurer");
            var aRemesurer = k >= 0 && k + 1 < arguments.Length
                ? arguments[k + 1].Split(',').Select(g => g.Trim()).Where(g => g.Length > 0).ToList() : null;
            if (string.IsNullOrWhiteSpace(nom))
            {
                Debug.LogError("CALAGE : -larsenModele <nom> manque");
                EditorApplication.Exit(1);
                return;
            }
            string dossier = ImportDesModeles.DOSSIER + "/" + nom;
            if (aRemesurer != null)
            {
                string remesure = RemesurerLesGestes(dossier, aRemesurer, type);
                bool ecrit = remesure.StartsWith("remesuré");
                if (ecrit) Debug.Log("CALAGE : " + nom + " : " + remesure);
                else Debug.LogError("CALAGE : " + nom + " : " + remesure);
                EditorApplication.Exit(ecrit ? 0 : 1);
                return;
            }
            string fait = EcrireLeCalage(dossier, type);
            bool la = File.Exists(dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE);
            if (la) Debug.Log("CALAGE : " + nom + " : " + fait);
            else Debug.LogError("CALAGE : " + nom + " : " + fait);
            EditorApplication.Exit(la ? 0 : 1);
        }
    }
}
