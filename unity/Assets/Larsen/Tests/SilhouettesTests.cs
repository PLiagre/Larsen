using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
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
            var grille = new bool[CASES, CASES];
            var origine = ennemi.transform.position;
            foreach (var filtre in ennemi.GetComponentsInChildren<MeshFilter>())
            {
                var maillage = filtre.sharedMesh;
                var sommets = maillage.vertices.Select(v => filtre.transform.TransformPoint(v) - origine)
                    .Select(v => new Vector2(Vector3.Dot(v, droite), Vector3.Dot(v, haut))).ToArray();
                var triangles = maillage.triangles;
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
    }
}
