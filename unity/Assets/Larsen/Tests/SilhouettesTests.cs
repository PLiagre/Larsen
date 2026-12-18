using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Six silhouettes qu'on ne confond pas, même en ombre : les cinq types d'ennemis et le boss. Chacun est fabriqué
    // par le catalogue, puis sa silhouette est dessinée en noir et blanc sur une grille, vue de face, de côté et d'en haut
    // (l'ombre d'un soleil haut) : chaque triangle de ses formes est projeté à plat et rempli. Deux silhouettes se
    // recouvrent de la part de leur surface commune dans leur surface réunie. Aucune paire ne se recouvre au-delà du
    // seuil, sous aucune des trois vues. Le contrôle sait échouer : une silhouette se recouvre elle-même en entier, un
    // tireur à qui l'on donne les formes du contact est vu confondu avec lui, et un boss aux formes du lourd aussi.
    public class SilhouettesTests
    {
        // La part de recouvrement au-delà de laquelle deux silhouettes se confondent.
        public const float SEUIL_DE_RECOUVREMENT = 0.6f;
        // La grille : son côté en cases, et la demi-largeur du carré de sol et de ciel qu'elle couvre, en mètres. Elle
        // contient le boss, deux fois plus large que le lourd, avec des cases de 5 cm, comme avant lui.
        const int CASES = 144;
        const float DEMI_ETENDUE_M = 3.6f;
        const string BOSS = "boss";
        // Les silhouettes comparées : les cinq types du catalogue et le boss ; et leurs paires.
        const int SILHOUETTES = 6;
        const int PAIRES = SILHOUETTES * (SILHOUETTES - 1) / 2;
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);

        // Les trois vues : les deux axes du monde que la vue garde, à plat.
        public static readonly (string nom, Vector3 droite, Vector3 haut)[] VUES =
        {
            ("de face", Vector3.right, Vector3.up),
            ("de côté", Vector3.forward, Vector3.up),
            ("d'en haut", Vector3.right, Vector3.forward),
        };

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        // Fabrique un ennemi des réglages `r`, sans héros ni morceau : seule sa silhouette compte.
        ControleDeLEnnemi Fabriquer(ReglagesDeLEnnemi r)
        {
            var ennemi = TroisEnnemisTests.CatalogueLivre().Fabriquer(r, AILLEURS, null, null);
            aDetruire.Add(ennemi.gameObject);
            aDetruire.Add(ennemi.Zone.gameObject);
            return ennemi;
        }

        // Fabrique le corps du boss des réglages `r`.
        CorpsDuBoss Fabriquer(ReglagesDuBoss r)
        {
            var boss = TroisEnnemisTests.CatalogueLivre().FabriquerLeBoss(r, AILLEURS);
            aDetruire.Add(boss.gameObject);
            return boss;
        }

        // Les silhouettes du catalogue livré, par nom : ses types, puis le boss.
        Dictionary<string, Component> LesSilhouettesDuCatalogue()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            Assert.That(catalogue.boss, Is.Not.Null, "le catalogue livré n'a pas de boss");
            var corps = TroisEnnemisTests.TYPES.ToDictionary(type => type, type => (Component)Fabriquer(catalogue.Trouver(type)));
            corps.Add(BOSS, Fabriquer(catalogue.boss));
            return corps;
        }

        // La silhouette d'un corps sous une vue : vrai pour chaque case de la grille que l'une de ses formes couvre. Le
        // milieu de la grille est le milieu de son corps.
        public static bool[,] Silhouette(Component ennemi, Vector3 droite, Vector3 haut)
        {
            var origine = ennemi.transform.position;
            var formes = ennemi.GetComponentsInChildren<MeshFilter>().Select(filtre =>
                (sommets: filtre.sharedMesh.vertices.Select(v => filtre.transform.TransformPoint(v) - origine).ToArray(),
                    triangles: filtre.sharedMesh.triangles));
            return Projeter(formes, droite, haut);
        }

        // La silhouette de formes données par leurs sommets, pris depuis le milieu du corps dans le monde, et leurs
        // triangles : les deux sortes de corps, formes simples et corps à squelette, passent par ce remplissage.
        static bool[,] Projeter(IEnumerable<(Vector3[] sommets, int[] triangles)> formes, Vector3 droite, Vector3 haut)
        {
            var grille = new bool[CASES, CASES];
            foreach (var (sommetsDuMonde, triangles) in formes)
            {
                var sommets = sommetsDuMonde.Select(v => new Vector2(Vector3.Dot(v, droite), Vector3.Dot(v, haut))).ToArray();
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                    Remplir(grille, sommets[triangles[t]], sommets[triangles[t + 1]], sommets[triangles[t + 2]]);
            }
            return grille;
        }

        static float Case(float metres) => (metres + DEMI_ETENDUE_M) / (2 * DEMI_ETENDUE_M) * CASES;

        // Coche les cases dont le centre tombe dans le triangle.
        static void Remplir(bool[,] grille, Vector2 a, Vector2 b, Vector2 c)
        {
            int x0 = Mathf.Clamp(Mathf.FloorToInt(Case(Mathf.Min(a.x, b.x, c.x))), 0, CASES - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(Case(Mathf.Max(a.x, b.x, c.x))), 0, CASES - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(Case(Mathf.Min(a.y, b.y, c.y))), 0, CASES - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(Case(Mathf.Max(a.y, b.y, c.y))), 0, CASES - 1);
            for (int x = x0; x <= x1; x++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    var p = new Vector2((x + 0.5f) / CASES * 2 * DEMI_ETENDUE_M - DEMI_ETENDUE_M, (y + 0.5f) / CASES * 2 * DEMI_ETENDUE_M - DEMI_ETENDUE_M);
                    float d1 = Cote(p, a, b), d2 = Cote(p, b, c), d3 = Cote(p, c, a);
                    bool negatif = d1 < 0 || d2 < 0 || d3 < 0;
                    bool positif = d1 > 0 || d2 > 0 || d3 > 0;
                    if (!(negatif && positif)) grille[x, y] = true;
                }
            }
        }

        static float Cote(Vector2 p, Vector2 a, Vector2 b) => (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);

        public static int Surface(bool[,] grille) => grille.Cast<bool>().Count(c => c);

        // La part de la surface réunie des deux silhouettes qu'elles ont en commun : 1 quand elles sont la même, 0 quand
        // elles ne se touchent pas. Deux silhouettes vides ne prouvent rien : c'est une erreur.
        public static float Recouvrement(bool[,] une, bool[,] autre)
        {
            int commune = 0, reunie = 0;
            for (int x = 0; x < CASES; x++)
            {
                for (int y = 0; y < CASES; y++)
                {
                    if (une[x, y] && autre[x, y]) commune++;
                    if (une[x, y] || autre[x, y]) reunie++;
                }
            }
            if (reunie == 0) throw new InvalidOperationException("deux silhouettes vides : la comparaison ne prouve rien");
            return (float)commune / reunie;
        }

        public static bool SortDeLaGrille(bool[,] grille)
        {
            for (int i = 0; i < CASES; i++)
                if (grille[i, 0] || grille[i, CASES - 1] || grille[0, i] || grille[CASES - 1, i]) return true;
            return false;
        }

        [Test]
        public void AucuneDesSixSilhouettesNeRecouvreUneAutreAuDelaDuSeuil()
        {
            var ennemis = LesSilhouettesDuCatalogue();
            var noms = ennemis.Keys.ToArray();
            Assert.That(noms, Has.Length.EqualTo(SILHOUETTES), "les six silhouettes ne sont pas toutes fabriquées");
            var releve = new List<string>();
            foreach (var (nom, droite, haut) in VUES)
            {
                var silhouettes = ennemis.ToDictionary(e => e.Key, e => Silhouette(e.Value, droite, haut));
                foreach (var s in silhouettes)
                {
                    Assert.That(Surface(s.Value), Is.GreaterThan(CASES), "la silhouette du " + s.Key + " " + nom + " est vide ou presque : la comparaison ne prouve rien");
                    Assert.That(SortDeLaGrille(s.Value), Is.False, "la silhouette du " + s.Key + " " + nom + " sort de la grille : elle est coupée");
                }
                for (int i = 0; i < noms.Length; i++)
                {
                    for (int j = i + 1; j < noms.Length; j++)
                    {
                        string un = noms[i], autre = noms[j];
                        float part = Recouvrement(silhouettes[un], silhouettes[autre]);
                        releve.Add(un + " et " + autre + ", " + nom + " : " + part.ToString("P0", CultureInfo.InvariantCulture));
                        Assert.That(part, Is.LessThanOrEqualTo(SEUIL_DE_RECOUVREMENT),
                            "vues " + nom + ", les silhouettes du " + un + " et du " + autre + " se recouvrent à " + part.ToString("P0", CultureInfo.InvariantCulture) + " : on les confond");
                    }
                }
            }
            Assert.That(releve, Has.Count.EqualTo(VUES.Length * PAIRES), "toutes les paires n'ont pas été comparées sous toutes les vues");
            TestContext.WriteLine(string.Join("\n", releve));
        }

        [Test]
        public void UneSilhouetteSeRecouvreElleMemeEnEntier()
        {
            var ennemi = Fabriquer(TroisEnnemisTests.CatalogueLivre().Trouver("lourd"));
            foreach (var (nom, droite, haut) in VUES)
            {
                var silhouette = Silhouette(ennemi, droite, haut);
                Assert.That(Recouvrement(silhouette, silhouette), Is.EqualTo(1f), nom);
            }
        }

        // Un tireur à qui l'on donne les formes du contact se confond avec lui : le contrôle le voit.
        [Test]
        public void UnTireurAuxFormesDuContactEstVuConfondu()
        {
            var contact = TroisEnnemisTests.CatalogueLivre().Trouver("contact");
            var faux = TroisEnnemisTests.ReglageLivre("tireur");
            aDetruire.Add(faux);
            faux.silhouette = contact.silhouette;
            var vrai = Fabriquer(contact);
            var copie = Fabriquer(faux);
            foreach (var (nom, droite, haut) in VUES)
                Assert.That(Recouvrement(Silhouette(vrai, droite, haut), Silhouette(copie, droite, haut)), Is.GreaterThan(SEUIL_DE_RECOUVREMENT),
                    "vues " + nom + ", deux silhouettes faites des mêmes formes ne sont pas vues confondues");
        }

        // Un boss à qui l'on donne les formes du lourd se confond avec lui : le contrôle voit le boss comme les autres.
        [Test]
        public void UnBossAuxFormesDuLourdEstVuConfondu()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var lourd = catalogue.Trouver("lourd");
            var faux = Object.Instantiate(catalogue.boss);
            aDetruire.Add(faux);
            faux.silhouette = lourd.silhouette;
            var vrai = Fabriquer(lourd);
            var copie = Fabriquer(faux);
            foreach (var (nom, droite, haut) in VUES)
                Assert.That(Recouvrement(Silhouette(vrai, droite, haut), Silhouette(copie, droite, haut)), Is.GreaterThan(SEUIL_DE_RECOUVREMENT),
                    "vues " + nom + ", un boss fait des formes du lourd n'est pas vu confondu avec lui");
        }

        [Test]
        public void DeuxSilhouettesVidesNeProuventRien()
        {
            Assert.That(() => Recouvrement(new bool[CASES, CASES], new bool[CASES, CASES]), Throws.InvalidOperationException);
        }

        // La silhouette tient dans le corps que les bords arrêtent, à peu près : ses formes ne dépassent pas de plus d'un
        // rayon de corps la largeur qu'on lui touche, sauf vers l'avant, où le tireur porte son arme.
        [Test]
        public void LeCorpsDeChaqueTypeEstASaTaille()
        {
            foreach (string type in TroisEnnemisTests.TYPES)
            {
                var r = TroisEnnemisTests.CatalogueLivre().Trouver(type);
                Assert.That(r.hauteurDuCorps, Is.GreaterThanOrEqualTo(2 * r.rayonDuCorps), type + " : son corps est plus large que haut, la physique le ramènerait");
                var ennemi = Fabriquer(r);
                var haut = ennemi.GetComponentsInChildren<Renderer>().Max(x => x.bounds.max.y) - ennemi.transform.position.y;
                Assert.That(haut, Is.GreaterThanOrEqualTo(r.hauteurDuCorps / 2 - 0.01f), type + " : sa silhouette est plus basse que son corps");
            }
        }

        // Le corps du boss est deux fois plus large que celui du lourd, et sa silhouette ne finit pas sous son corps.
        [Test]
        public void LeCorpsDuBossEstDeuxFoisPlusLargeQueLeLourd()
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var b = catalogue.boss;
            Assert.That(b, Is.Not.Null, "le catalogue livré n'a pas de boss");
            Assert.That(b.rayonDuCorps, Is.EqualTo(2 * catalogue.Trouver("lourd").rayonDuCorps).Within(1e-4f), "le boss n'est pas deux fois plus large que le lourd");
            Assert.That(b.hauteurDuCorps, Is.GreaterThanOrEqualTo(2 * b.rayonDuCorps), "son corps est plus large que haut, la physique le ramènerait");
            var boss = Fabriquer(b);
            var haut = boss.GetComponentsInChildren<Renderer>().Max(x => x.bounds.max.y) - boss.transform.position.y;
            Assert.That(haut, Is.GreaterThanOrEqualTo(b.hauteurDuCorps / 2 - 0.01f), "sa silhouette est plus basse que son corps");
        }

        // ---- Les trois corps à squelette : un pillard, un archer et un porte-bouclier, au repos ----

        // Les types qui ont un corps à squelette, et leurs paires.
        static readonly string[] TROIS_TYPES = { "contact", "tireur", "lourd" };
        const int PAIRES_DES_TROIS = 3;
        // L'écart de hauteur toléré entre un corps et le `hauteurDuCorps` de son type, en mètres.
        const float TOLERANCE_DE_HAUTEUR_M = 0.05f;
        // L'écart de ton, par composante, sous lequel deux matières ont le même ton.
        const float TOLERANCE_DE_TON = 0.01f;
        // Le nombre de cases sous lequel la silhouette d'un corps à squelette est vide ou presque, donc ne prouve rien. Un corps
        // maigre ou étroit couvre moins qu'une forme simple, surtout vu d'en haut : le plancher est le quart de celui des
        // formes du catalogue.
        const int SURFACE_MINIMALE_D_UN_CORPS = CASES / 4;

        static string CorpsDuDossier(string dossier) => ImportDesModeles.DOSSIER + "/" + dossier + "/" + dossier + ".fbx";

        static string ReposDuDossier(string dossier) => ImportDesModeles.DOSSIER + "/" + dossier + "/" + dossier + "@repos.fbx";

        // Le dossier que les réglages nomment pour `type` ; un type sans dossier est une erreur, jamais un corps absent.
        static string DossierNomme(ReglagesDesModeles reglages, string type)
        {
            string dossier = reglages.DossierDuType(type);
            Assert.That(dossier, Is.Not.Null.And.Not.Empty, "le type " + type + " ne nomme aucun dossier de modèles : sa silhouette ne se tire pas");
            return dossier;
        }

        // Le maillage que le rendu pesé porte dans sa pose du moment : ses sommets, dans le monde, pris depuis `origine`, et ses
        // triangles. Le maillage cuit avec l'échelle la porte déjà : il ne reste que la position et la rotation du rendu.
        static (Vector3[] sommets, int[] triangles) Cuire(SkinnedMeshRenderer rendu, Vector3 origine)
        {
            var cuit = new Mesh();
            try
            {
                rendu.BakeMesh(cuit, true);
                var t = rendu.transform;
                return (cuit.vertices.Select(v => t.position + t.rotation * v - origine).ToArray(), cuit.triangles);
            }
            finally
            {
                Object.DestroyImmediate(cuit);
            }
        }

        // Les formes du corps à squelette du type `type` au repos, telles que ses réglages le nomment : le corps est posé loin
        // de l'origine, sans rotation, sur la première image de son geste de repos (la pose de liaison est un T, pas un
        // repos), puis cuit en maillage. Ses sommets sont pris depuis sa racine, dans le monde. Tout ce qui est posé est
        // détruit avant le retour.
        static List<(Vector3[] sommets, int[] triangles)> FormesAuRepos(ReglagesDesModeles reglages, string type)
        {
            string dossier = DossierNomme(reglages, type);
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(CorpsDuDossier(dossier));
            Assert.That(modele, Is.Not.Null, CorpsDuDossier(dossier) + " ne se charge pas");
            var repos = ControleDesModeles.AnimationDe(ReposDuDossier(dossier));
            Assert.That(repos, Is.Not.Null, ReposDuDossier(dossier) + " n'a pas d'animation");
            var corps = Object.Instantiate(modele);
            LecteurDuModele lecteur = null;
            try
            {
                corps.transform.SetPositionAndRotation(AILLEURS, Quaternion.identity);
                var animateur = corps.GetComponent<Animator>();
                Assert.That(animateur, Is.Not.Null, type + " : le corps n'a pas d'animateur");
                lecteur = new LecteurDuModele(animateur, repos, true);
                lecteur.Poser(0);
                var rendus = corps.GetComponentsInChildren<SkinnedMeshRenderer>();
                Assert.That(rendus, Is.Not.Empty, type + " : le corps n'a aucun rendu pesé");
                return rendus.Select(rendu => Cuire(rendu, corps.transform.position)).ToList();
            }
            finally
            {
                lecteur?.Dispose();
                Object.DestroyImmediate(corps);
            }
        }

        // Les silhouettes des trois types, par type, sous la vue donnée, d'après les dossiers que `reglages` nomme.
        static Dictionary<string, bool[,]> SilhouettesDesTrois(ReglagesDesModeles reglages, Vector3 droite, Vector3 haut) =>
            TROIS_TYPES.ToDictionary(type => type, type => Projeter(FormesAuRepos(reglages, type), droite, haut));

        [Test]
        public void AucuneDesTroisSilhouettesAsqueletteNeRecouvreUneAutreAuDelaDuSeuil()
        {
            var reglages = ControleDesModeles.Reglages();
            Assert.That(reglages, Is.Not.Null, "les réglages des modèles manquent");
            var releve = new List<string>();
            foreach (var (nom, droite, haut) in VUES)
            {
                var silhouettes = SilhouettesDesTrois(reglages, droite, haut);
                foreach (var s in silhouettes)
                {
                    Assert.That(Surface(s.Value), Is.GreaterThan(SURFACE_MINIMALE_D_UN_CORPS), "la silhouette du " + s.Key + " " + nom + " est vide ou presque : la comparaison ne prouve rien");
                    Assert.That(SortDeLaGrille(s.Value), Is.False, "la silhouette du " + s.Key + " " + nom + " sort de la grille : elle est coupée");
                }
                for (int i = 0; i < TROIS_TYPES.Length; i++)
                {
                    for (int j = i + 1; j < TROIS_TYPES.Length; j++)
                    {
                        string un = TROIS_TYPES[i], autre = TROIS_TYPES[j];
                        float part = Recouvrement(silhouettes[un], silhouettes[autre]);
                        releve.Add(un + " et " + autre + ", " + nom + " : " + part.ToString("P0", CultureInfo.InvariantCulture));
                        Assert.That(part, Is.LessThanOrEqualTo(SEUIL_DE_RECOUVREMENT),
                            "vues " + nom + ", les silhouettes du " + un + " et du " + autre + " se recouvrent à " + part.ToString("P0", CultureInfo.InvariantCulture) + " : on les confond");
                    }
                }
            }
            Assert.That(releve, Has.Count.EqualTo(VUES.Length * PAIRES_DES_TROIS), "toutes les paires n'ont pas été comparées sous toutes les vues");
            TestContext.WriteLine(string.Join("\n", releve));
        }

        // Un pillard à qui les réglages donnent le corps de l'archer est vu confondu avec lui : le contrôle voit deux corps
        // confondus, et la silhouette suit les réglages.
        [Test]
        public void UnPillardAuxFormesDeLArcherEstVuConfondu()
        {
            var livres = ControleDesModeles.Reglages();
            Assert.That(livres, Is.Not.Null, "les réglages des modèles manquent");
            var faux = Object.Instantiate(livres);
            aDetruire.Add(faux);
            var contact = faux.ennemis.FirstOrDefault(e => e != null && e.type == "contact");
            Assert.That(contact, Is.Not.Null, "les réglages ne nomment pas le contact");
            contact.dossier = DossierNomme(livres, "tireur");
            foreach (var (nom, droite, haut) in VUES)
            {
                var silhouettes = SilhouettesDesTrois(faux, droite, haut);
                Assert.That(Recouvrement(silhouettes["contact"], silhouettes["tireur"]), Is.GreaterThan(SEUIL_DE_RECOUVREMENT),
                    "vues " + nom + ", deux corps faits du même modèle ne sont pas vus confondus");
            }
        }

        // Un type que les réglages ne nomment pas ne se passe pas sous silence : sa silhouette ne se tire pas.
        [Test]
        public void UnTypeSansDossierNeDonneAucuneSilhouette()
        {
            var livres = ControleDesModeles.Reglages();
            Assert.That(livres, Is.Not.Null, "les réglages des modèles manquent");
            var faux = Object.Instantiate(livres);
            aDetruire.Add(faux);
            faux.ennemis.RemoveAll(e => e != null && e.type == "lourd");
            Assert.That(() => FormesAuRepos(faux, "lourd"), Throws.InstanceOf<AssertionException>().With.Message.Contain("lourd"));
            foreach (string type in TROIS_TYPES)
                Assert.That(DossierNomme(livres, type), Is.Not.Empty);
        }

        // Chaque corps à squelette, à sa pose de liaison, a la hauteur que le catalogue donne à son type.
        [Test]
        public void LeCorpsDeChaqueTypeASqueletteEstASaTaille()
        {
            var reglages = ControleDesModeles.Reglages();
            Assert.That(reglages, Is.Not.Null, "les réglages des modèles manquent");
            var hauteurs = new List<string>();
            foreach (string type in TROIS_TYPES)
            {
                string dossier = DossierNomme(reglages, type);
                var modele = AssetDatabase.LoadAssetAtPath<GameObject>(CorpsDuDossier(dossier));
                Assert.That(modele, Is.Not.Null, CorpsDuDossier(dossier) + " ne se charge pas");
                var corps = Object.Instantiate(modele);
                aDetruire.Add(corps);
                corps.transform.SetPositionAndRotation(AILLEURS, Quaternion.identity);
                Assert.That(HabilleurStudio.Bornes(corps, out var bornes), Is.True, type + " : le corps n'a aucun rendu");
                // La hauteur est celle des sommets du corps à sa pose de liaison, non celle des bornes de ses rendus : les bornes
                // d'un rendu pesé gardent une marge sous les pieds et dépassent la hauteur du corps. Le relevé les note à part.
                var sommets = corps.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r => Cuire(r, AILLEURS).sommets).ToArray();
                Assert.That(sommets, Is.Not.Empty, type + " : le corps n'a aucun sommet");
                float hauteur = sommets.Max(v => v.y) - sommets.Min(v => v.y);
                float voulue = TroisEnnemisTests.CatalogueLivre().Trouver(type).hauteurDuCorps;
                hauteurs.Add(type + " (" + dossier + ") : " + hauteur.ToString("0.000", CultureInfo.InvariantCulture) + " m pour " + voulue.ToString("0.00", CultureInfo.InvariantCulture)
                    + " m ; bornes du rendu " + bornes.size.y.ToString("0.000", CultureInfo.InvariantCulture) + " m");
                Assert.That(hauteur, Is.EqualTo(voulue).Within(TOLERANCE_DE_HAUTEUR_M),
                    type + " : le corps " + dossier + " mesure " + hauteur + " m, le catalogue lui en donne " + voulue);
            }
            TestContext.WriteLine(string.Join("\n", hauteurs));
        }

        static Color TonDe(Material matiere) => matiere.GetColor("_BaseColor");

        static bool MemeTon(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) <= TOLERANCE_DE_TON && Mathf.Abs(a.g - b.g) <= TOLERANCE_DE_TON
            && Mathf.Abs(a.b - b.b) <= TOLERANCE_DE_TON && Mathf.Abs(a.a - b.a) <= TOLERANCE_DE_TON;

        // Ce que les matières d'un corps ont de faux : l'une de la famille du danger (son ton, ou le ton qu'elle peint avec sa
        // texture), ou la même que l'une de celles du héros. Deux matières ont le même ton quand elles peignent le même ton
        // (`TonPeint`) à `TOLERANCE_DE_TON` près : le `_BaseColor` d'une matière à texture est blanc, il ne dit rien de ce qui se
        // voit. Le nom ne compte pas, les matières importées d'un même outil portant toutes le même.
        static List<string> FautesDesMatieres(IEnumerable<Material> matieres, Color danger, IReadOnlyCollection<Material> duHeros)
        {
            var fautes = new List<string>();
            var peintsDuHeros = duHeros.Select(h => TonPeint(h)).ToList();
            foreach (var matiere in matieres)
            {
                var ton = TonDe(matiere);
                var peint = TonPeint(matiere);
                if (CouleurDuDangerTests.DansLaFamilleDuDanger(ton, danger) || CouleurDuDangerTests.DansLaFamilleDuDanger(peint, danger))
                    fautes.Add("la matière « " + matiere.name + " » (ton " + ton + ", peint " + peint + ") est de la famille du danger " + danger);
                var pareil = peintsDuHeros.Where(h => MemeTon(peint, h)).Cast<Color?>().FirstOrDefault();
                if (pareil != null)
                    fautes.Add("la matière « " + matiere.name + " » (ton " + ton + ", peint " + peint + ") peint le ton d'une matière du héros (peint " + pareil + ")");
            }
            return fautes;
        }

        // Le ton moyen qu'un corps peint : la moyenne des tons peints de ses matières.
        static Color TonMoyenPeint(IReadOnlyCollection<Material> matieres)
        {
            var peints = matieres.Select(TonPeint).ToList();
            Assert.That(peints, Is.Not.Empty, "un corps sans matière n'a pas de ton moyen");
            return new Color(peints.Average(c => c.r), peints.Average(c => c.g), peints.Average(c => c.b), peints.Average(c => c.a));
        }

        static List<Material> MatieresDe(string chemin)
        {
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(chemin);
            Assert.That(corps, Is.Not.Null, chemin + " ne se charge pas");
            var matieres = corps.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Distinct().ToList();
            Assert.That(matieres, Is.Not.Empty, chemin + " n'a aucune matière");
            Assert.That(matieres, Has.None.Null, chemin + " a un rendu sans matière");
            return matieres;
        }

        // Les matières du héros livré : celles de son corps (`CorpsDuHeros.asset`) et celles de l'arme qu'il tient comme une
        // pièce à part, s'il en tient une.
        static List<Material> MatieresDuHeros()
        {
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDuHeros>(CorpsDuHerosAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, CorpsDuHerosAuBuild.CHEMIN + " ne se charge pas");
            var matieres = MatieresDe(AssetDatabase.GetAssetPath(corps.corps));
            if (corps.arme != null)
                matieres.AddRange(corps.arme.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null && !matieres.Contains(m)));
            return matieres;
        }

        // La moyenne des pixels de la texture `texture`, lue dans son fichier : une texture importée sans lecture permise ne
        // se lit pas pixel par pixel.
        static Color MoyenneDe(Texture texture)
        {
            string chemin = AssetDatabase.GetAssetPath(texture);
            Assert.That(chemin, Is.Not.Empty, "la texture « " + texture.name + " » n'a pas de fichier");
            var lue = new Texture2D(2, 2);
            try
            {
                Assert.That(lue.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath, "..", chemin))), Is.True, chemin + " ne se lit pas comme une image");
                var pixels = lue.GetPixels32();
                Assert.That(pixels, Is.Not.Empty, chemin + " n'a aucun pixel");
                double r = 0, g = 0, b = 0;
                foreach (var p in pixels)
                {
                    r += p.r;
                    g += p.g;
                    b += p.b;
                }
                double n = pixels.Length * 255.0;
                return new Color((float)(r / n), (float)(g / n), (float)(b / n), 1);
            }
            finally
            {
                Object.DestroyImmediate(lue);
            }
        }

        // Le ton qu'une matière peint : son ton, multiplié par la moyenne de sa texture si elle en a une.
        static Color TonPeint(Material matiere)
        {
            var ton = TonDe(matiere);
            var texture = matiere.HasProperty("_BaseMap") ? matiere.GetTexture("_BaseMap") : null;
            if (texture == null) return ton;
            var moyenne = MoyenneDe(texture);
            return new Color(ton.r * moyenne.r, ton.g * moyenne.g, ton.b * moyenne.b, ton.a);
        }

        // Chaque matière dont le ton, ou le ton qu'elle peint avec sa texture, est de la famille du danger.
        static List<string> FautesDuDanger(IEnumerable<Material> matieres, Color danger)
        {
            var fautes = new List<string>();
            foreach (var matiere in matieres)
            {
                var ton = TonDe(matiere);
                var peint = TonPeint(matiere);
                if (CouleurDuDangerTests.DansLaFamilleDuDanger(ton, danger) || CouleurDuDangerTests.DansLaFamilleDuDanger(peint, danger))
                    fautes.Add("la matière « " + matiere.name + " » (ton " + ton + ", peint " + peint + ") est de la famille du danger " + danger);
            }
            return fautes;
        }

        // Aucune matière du héros livré ni de sa lame n'est de la famille du danger : ni son ton, ni le ton moyen que sa
        // texture peint. Une matière au ton du danger est vue.
        [Test]
        public void LesMatieresDuHerosEtDeSaLameNeSontPasDeLaFamilleDuDanger()
        {
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            var matieres = MatieresDuHeros();
            foreach (var m in matieres)
                TestContext.WriteLine("« " + m.name + " » : ton " + TonDe(m) + ", peint " + TonPeint(m));
            var fautes = FautesDuDanger(matieres, danger);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

            var duDanger = Object.Instantiate(matieres[0]);
            aDetruire.Add(duDanger);
            duDanger.SetTexture("_BaseMap", null);
            duDanger.SetColor("_BaseColor", danger);
            Assert.That(FautesDuDanger(new[] { duDanger }, danger), Has.Count.EqualTo(1), "une matière au ton du danger passe");
        }

        // Aucune matière d'un corps à squelette n'a la couleur du danger, ni un ton (le sien ou celui que sa texture peint) qui
        // soit celui d'une matière du héros livré. Le nom ne compte pas : les matières de Meshy s'appellent toutes « Material_0 ».
        [Test]
        public void LesMatieresDesTroisCorpsNeSontNiLeDangerNiCellesDuHeros()
        {
            var reglages = ControleDesModeles.Reglages();
            Assert.That(reglages, Is.Not.Null, "les réglages des modèles manquent");
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            var duHeros = MatieresDuHeros();
            Assert.That(duHeros, Is.Not.Empty, "le héros livré n'a aucune matière");
            foreach (string type in TROIS_TYPES)
            {
                string dossier = DossierNomme(reglages, type);
                var matieres = MatieresDe(CorpsDuDossier(dossier));
                foreach (var m in matieres)
                    TestContext.WriteLine(type + " (" + dossier + ") « " + m.name + " » : ton " + TonDe(m) + ", peint " + TonPeint(m));
                var fautes = FautesDesMatieres(matieres, danger, duHeros);
                Assert.That(fautes, Is.Empty, type + " (" + dossier + ") : " + string.Join("\n", fautes));
            }
        }

        // Le ton moyen que peint le pillard n'est pas celui que peint Brandr : les deux ne se confondent pas à la couleur.
        [Test]
        public void LeTonMoyenDuPillardNEstPasCeluiDeBrandr()
        {
            var reglages = ControleDesModeles.Reglages();
            Assert.That(reglages, Is.Not.Null, "les réglages des modèles manquent");
            var pillard = TonMoyenPeint(MatieresDe(CorpsDuDossier(DossierNomme(reglages, "contact"))));
            var brandr = TonMoyenPeint(MatieresDuHeros());
            TestContext.WriteLine("ton moyen peint du pillard : " + pillard + "\nton moyen peint de Brandr : " + brandr);
            Assert.That(MemeTon(pillard, brandr), Is.False, "le pillard " + pillard + " peint le même ton moyen que Brandr " + brandr);
        }

        // Le contrôle voit la couleur du danger, une matière du héros reprise au même ton, un pillard peint au ton de Brandr, et
        // ne reproche pas à une matière le nom d'une matière du héros.
        [Test]
        public void LeControleDesMatieresVoitLeDangerEtLesMatieresDuHeros()
        {
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            Assert.That(CouleurDuDangerTests.DansLaFamilleDuDanger(danger, danger), Is.True);
            var duHeros = MatieresDuHeros();
            Assert.That(duHeros, Is.Not.Empty, "le héros livré n'a aucune matière");
            var os = MatieresDe(CorpsDuDossier(ControleDesModeles.Reglages().DossierDuType("contact"))).First();
            Assert.That(FautesDesMatieres(new[] { os }, danger, duHeros), Is.Empty, "la matière du pillard prise pour modèle est déjà fautive");

            var duDanger = Object.Instantiate(os);
            aDetruire.Add(duDanger);
            duDanger.SetTexture("_BaseMap", null);
            duDanger.SetColor("_BaseColor", danger);
            Assert.That(FautesDesMatieres(new[] { duDanger }, danger, duHeros), Has.Count.EqualTo(1).And.Some.Contains("danger"));

            var memeTon = Object.Instantiate(os);
            aDetruire.Add(memeTon);
            memeTon.SetTexture("_BaseMap", null);
            memeTon.SetColor("_BaseColor", TonPeint(duHeros[0]) + new Color(0.005f, -0.005f, 0, 0));
            Assert.That(FautesDesMatieres(new[] { memeTon }, danger, duHeros), Has.Count.EqualTo(1).And.Some.Contains("du héros"));

            // Un pillard sans texture, posé au ton que peint une matière de Brandr dont la texture change le ton.
            var texturee = duHeros.FirstOrDefault(h => !MemeTon(TonDe(h), TonPeint(h)));
            Assert.That(texturee, Is.Not.Null, "aucune matière du héros n'a de texture qui change son ton : l'essai ne prouve rien");
            var peintAuTonDeBrandr = Object.Instantiate(os);
            aDetruire.Add(peintAuTonDeBrandr);
            peintAuTonDeBrandr.SetTexture("_BaseMap", null);
            peintAuTonDeBrandr.SetColor("_BaseColor", TonPeint(texturee));
            Assert.That(MemeTon(TonDe(peintAuTonDeBrandr), TonDe(texturee)), Is.False, "le ton posé est déjà celui de la matière : l'essai ne prouve rien");
            Assert.That(FautesDesMatieres(new[] { peintAuTonDeBrandr }, danger, duHeros), Has.Count.EqualTo(1).And.Some.Contains("du héros"));

            // Le nom ne compte plus : une matière qui porte le nom d'une matière du héros, d'un autre ton, n'est pas une faute.
            var memeNom = Object.Instantiate(os);
            aDetruire.Add(memeNom);
            memeNom.name = duHeros[0].name;
            Assert.That(FautesDesMatieres(new[] { memeNom }, danger, duHeros), Is.Empty);
        }
    }
}
