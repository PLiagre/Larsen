using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le combat reste lisible dans chaque ambiance : la zone du danger tranche sur le sol éclairé, au creux comme au sommet
    // du battement, d'un rapport de contraste au moins égal à `contrasteMinimalDuDanger`.
    //   - Le rapport est celui des luminances relatives (WCAG) : (la plus claire + 0,05) ÷ (la plus sombre + 0,05), sur les
    //     couleurs linéaires bornées à 1, en espace de couleur linéaire comme le projet.
    //   - Le sol est la matière que porte le sol de la première scène, en Lit opaque non métallique, et celle du sol de
    //     l'enclos de la salle du départ : sa couleur la plus claire (sa couleur de base fois le texel le plus clair de sa
    //     texture, lu dans son fichier) fois la somme de l'éclairage ambiant uni et de la lumière principale (sa couleur
    //     fois son intensité fois le cosinus de son angle au sol, lu sur la lumière que l'ambiance de la scène fait
    //     battre). Le reflet spéculaire est négligé. Près des feux de la salle du départ, c'est le sol de l'enclos.
    //   - La zone est la matière du danger, en Unlit transparente : sa couleur, posée à son alpha sur le sol éclairé. La
    //     lumière ne la change donc pas ; le sol, si.
    //   - L'éclairage est celui que l'ambiance applique : au creux, le repos ; au sommet, l'intensité et l'éclairage ambiant
    //     montés du plafond du battement. Au boss, chaque teinte de section est jugée.
    // Une matière que ce calcul ne sait pas lire (un danger qui ne serait plus Unlit transparent, un sol qui ne serait plus
    // Lit opaque) fait échouer le test plutôt que de rendre un chiffre faux. Une ambiance forgée qui éclaire le sol de la
    // couleur du danger est vue, et une neige forgée trop claire aussi : c'est ce contraste qui borne la clarté du sol.
    public class ContrasteDuDangerTests
    {
        const string CHEMIN_DU_DANGER = "Assets/Larsen/Rendu/Danger.mat";
        const string SHADER_DU_DANGER = "Universal Render Pipeline/Unlit";
        const string SHADER_DU_SOL = "Universal Render Pipeline/Lit";
        const string NOM_DU_SOL = "Sol";

        // Ce que le calcul lit de la scène : la matière du sol et le cosinus de l'angle de la lumière principale au sol.
        internal struct Scene
        {
            public Material sol;
            public float cosinus;
        }

        // Une lumière appliquée : sa couleur, son intensité, l'éclairage ambiant.
        public struct Eclairage
        {
            public Color lumiere;
            public float intensite;
            public Color ambiante;
        }

        static float Luminance(Color lineaire) =>
            0.2126f * Mathf.Clamp01(lineaire.r) + 0.7152f * Mathf.Clamp01(lineaire.g) + 0.0722f * Mathf.Clamp01(lineaire.b);

        public static float Rapport(float a, float b) => (Mathf.Max(a, b) + 0.05f) / (Mathf.Min(a, b) + 0.05f);

        // Le sol éclairé, en couleur linéaire : l'albédo `albedo` fois l'éclairage ambiant plus la lumière principale.
        public static Color SolEclaire(Color albedo, Eclairage e, float cosinus)
        {
            var recu = e.ambiante.linear + e.lumiere.linear * (e.intensite * Mathf.Max(0, cosinus));
            return new Color(albedo.r * recu.r, albedo.g * recu.g, albedo.b * recu.b, 1);
        }

        // Le sol de matière `sol` éclairé, à sa couleur la plus claire.
        public static Color SolEclaire(Material sol, Eclairage e, float cosinus) => SolEclaire(AlbedoLePlusClair(sol), e, cosinus);

        // La couleur linéaire la plus claire que prend le sol de matière `sol` : sa couleur de base fois le texel le plus
        // clair de sa texture (`_BaseMap`) ; sa couleur de base seule sans texture.
        public static Color AlbedoLePlusClair(Material sol) => AlbedosExtremes(sol)[0];

        // Les couleurs linéaires extrêmes que prend le sol de matière `sol` : sa couleur de base fois le texel le plus clair,
        // puis fois le plus sombre de sa texture ; sa couleur de base seule sans texture. Le contraste du danger se juge sur
        // chacune : la plus claire est le pire cas d'une zone plus claire que le sol, la plus sombre celui d'une zone plus
        // sombre que lui.
        public static Color[] AlbedosExtremes(Material sol)
        {
            var albedo = sol.GetColor("_BaseColor").linear;
            var texture = sol.HasProperty("_BaseMap") ? sol.GetTexture("_BaseMap") as Texture2D : null;
            if (texture == null) return new[] { albedo };
            var (clair, sombre) = TexelsExtremes(texture);
            return new[]
            {
                new Color(albedo.r * clair.r, albedo.g * clair.g, albedo.b * clair.b, 1),
                new Color(albedo.r * sombre.r, albedo.g * sombre.g, albedo.b * sombre.b, 1),
            };
        }

        // Le texel de plus forte luminance de `texture`, en couleur linéaire.
        public static Color TexelLePlusClair(Texture2D texture) => TexelsExtremes(texture).clair;

        // Les texels de plus forte et de plus faible luminance de `texture`, en couleur linéaire, lus dans son fichier (une
        // texture importée n'est pas lisible par le code).
        public static (Color clair, Color sombre) TexelsExtremes(Texture2D texture)
        {
            string chemin = AssetDatabase.GetAssetPath(texture);
            Assert.That(chemin, Is.Not.Empty, "la texture « " + texture.name + " » n'a pas de fichier : ses texels ne se lisent pas");
            var lue = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            try
            {
                Assert.That(lue.LoadImage(File.ReadAllBytes(chemin)), Is.True, "la texture " + chemin + " ne se lit pas");
                Color clair = Color.black, sombre = Color.white;
                float plusClaire = -1, plusSombre = float.PositiveInfinity;
                foreach (var pixel in new HashSet<Color32>(lue.GetPixels32()))
                {
                    var lineaire = ((Color)pixel).linear;
                    float l = Luminance(lineaire);
                    if (l > plusClaire)
                    {
                        plusClaire = l;
                        clair = lineaire;
                    }
                    if (l < plusSombre)
                    {
                        plusSombre = l;
                        sombre = lineaire;
                    }
                }
                return (clair, sombre);
            }
            finally
            {
                Object.DestroyImmediate(lue);
            }
        }

        // La matière du sol de l'enclos de la salle du départ, livrée.
        internal static Material SolDeLEnclos()
        {
            var decor = DecorDesSallesTests.DecorLivre();
            var enclos = decor.EnclosDe(decor.salleDuDepart);
            Assert.That(enclos, Is.Not.Null, "la salle du départ n'a pas d'enclos");
            var sol = enclos.matiereDuSol;
            Assert.That(sol, Is.Not.Null, "l'enclos de la salle du départ n'a pas de matière du sol");
            VerifierUnSol(sol);
            return sol;
        }

        // Le calcul ne sait lire qu'un sol Lit, opaque, non métallique.
        static void VerifierUnSol(Material sol)
        {
            Assert.That(sol.shader.name, Is.EqualTo(SHADER_DU_SOL), "le calcul du contraste ne sait lire qu'un sol Lit : " + sol.name);
            Assert.That(sol.GetFloat("_Surface"), Is.EqualTo(0), "le calcul du contraste ne sait lire qu'un sol opaque : " + sol.name);
            Assert.That(sol.GetFloat("_Metallic"), Is.EqualTo(0), "le calcul du contraste ne sait lire qu'un sol non métallique : " + sol.name);
        }

        // La zone du danger posée sur le sol éclairé, en couleur linéaire.
        public static Color ZoneSurLeSol(Material danger, Color sol)
        {
            var couleur = danger.GetColor("_BaseColor");
            var lineaire = couleur.linear;
            float a = couleur.a;
            return new Color(lineaire.r * a + sol.r * (1 - a), lineaire.g * a + sol.g * (1 - a), lineaire.b * a + sol.b * (1 - a), 1);
        }

        public static float Contraste(Material sol, Material danger, Eclairage e, float cosinus) => Contraste(sol, danger, e, cosinus, Color.black);

        // Le contraste sur un sol qui reçoit en plus l'éclairement `ajout` (linéaire), celui des feux : le plus faible sur
        // les couleurs extrêmes du sol (`AlbedosExtremes`).
        public static float Contraste(Material sol, Material danger, Eclairage e, float cosinus, Color ajout) =>
            AlbedosExtremes(sol).Min(albedo => Contraste(albedo, danger, e, cosinus, ajout));

        // Le contraste sur un sol d'albédo `albedo`, éclairé, qui reçoit en plus l'éclairement `ajout`.
        public static float Contraste(Color albedo, Material danger, Eclairage e, float cosinus, Color ajout)
        {
            var eclaire = SolEclaire(albedo, e, cosinus);
            eclaire = new Color(eclaire.r + albedo.r * ajout.r, eclaire.g + albedo.g * ajout.g, eclaire.b + albedo.b * ajout.b, 1);
            return Rapport(Luminance(ZoneSurLeSol(danger, eclaire)), Luminance(eclaire));
        }
        // La lumière d'un feu posé : sa place, sa portée, son intensité.
        public struct Feu
        {
            public Vector3 place;
            public float portee;
            public float intensite;
        }

        // L'éclairement que les feux de couleur `couleur` apportent en `point` d'un sol plat, normale vers le haut, en couleur
        // linéaire, comme le pipeline universel le calcule pour une lumière ponctuelle : intensité ÷ d², fois la fenêtre de
        // portée (1 − (d² ÷ r²)²)², bornée à [0, 1] avant le carré, fois le cosinus de l'angle au sol, borné à [0, 1].
        public static Color EclairementDesFeux(IEnumerable<Feu> feux, Color couleur, Vector3 point)
        {
            float part = 0;
            foreach (var feu in feux)
            {
                var vers = feu.place - point;
                float d2 = Mathf.Max(vers.sqrMagnitude, 1e-4f);
                float rapport = feu.portee > 0 ? d2 / (feu.portee * feu.portee) : float.PositiveInfinity;
                float fenetre = Mathf.Clamp01(1 - rapport * rapport);
                fenetre *= fenetre;
                float cosinus = Mathf.Clamp01(vers.y / Mathf.Sqrt(d2));
                part += feu.intensite * fenetre * cosinus / d2;
            }
            var lineaire = couleur.linear;
            return new Color(lineaire.r * part, lineaire.g * part, lineaire.b * part, 1);
        }

        // Les ambiances d'une salle du décor : la halte, le boss à chaque teinte de section, ou la salle.
        static List<(string nom, AmbianceEnScene ambiance, Color lumiere)> AmbiancesDe(ReglagesDeLAmbiance r, string salle)
        {
            if (salle == DecorDesSalles.HALTE) return new List<(string, AmbianceEnScene, Color)> { ("halte", r.halte, r.halte.couleurDeLaLumiere) };
            if (salle == DecorDesSalles.BOSS)
                return r.teintesDesSections.Select((t, i) => ("boss, teinte " + i, r.boss, t)).ToList();
            return new List<(string, AmbianceEnScene, Color)> { ("salle", r.salle, r.salle.couleurDeLaLumiere) };
        }

        // Chaque cas jugé près des feux de la salle `salle` : pour chaque feu, au point du sol jouable `solJouable` le plus
        // proche de lui, l'éclairement de tous les feux de la salle, de la lueur de son ambiance montée du plafond du
        // battement, s'ajoute au sol éclairé au sommet du battement, dans chaque ambiance de la salle.
        internal static List<(string ou, float contraste)> CasDesFeux(ReglagesDeLAmbiance r, string salle, IReadOnlyList<Feu> feux, Bounds solJouable, Material sol, Material danger, float cosinus)
        {
            var cas = new List<(string ou, float contraste)>();
            float sommet = 1 + r.amplitudeMaximale;
            foreach (var (nom, ambiance, lumiere) in AmbiancesDe(r, salle))
            {
                var lueur = new Color(ambiance.lueurDuDecor.r * sommet, ambiance.lueurDuDecor.g * sommet, ambiance.lueurDuDecor.b * sommet, 1);
                for (int i = 0; i < feux.Count; i++)
                {
                    var point = new Vector3(Mathf.Clamp(feux[i].place.x, solJouable.min.x, solJouable.max.x), solJouable.max.y, Mathf.Clamp(feux[i].place.z, solJouable.min.z, solJouable.max.z));
                    var ajout = EclairementDesFeux(feux, lueur, point);
                    cas.Add((salle + ", " + nom + ", près du feu " + (i + 1) + " en " + point.ToString("F1") + ", au sommet",
                        Contraste(sol, danger, EclairageDe(r, ambiance, lumiere, r.amplitudeMaximale), cosinus, ajout)));
                }
            }
            return cas;
        }

        internal static List<string> FautesDesFeux(ReglagesDeLAmbiance r, IReadOnlyDictionary<string, List<Feu>> feuxParSalle, Bounds solJouable, Material sol, Material danger, float cosinus) =>
            FautesDesFeux(r, feuxParSalle, solJouable, _ => sol, danger, cosinus);

        // Les fautes près des feux, le sol de chaque salle donné par `solDe` (celui de son enclos, ou celui de la scène).
        internal static List<string> FautesDesFeux(ReglagesDeLAmbiance r, IReadOnlyDictionary<string, List<Feu>> feuxParSalle, Bounds solJouable, Func<string, Material> solDe, Material danger, float cosinus)
        {
            var cas = feuxParSalle.SelectMany(s => CasDesFeux(r, s.Key, s.Value, solJouable, solDe(s.Key), danger, cosinus)).ToList();
            if (cas.Count == 0) return new List<string> { "aucun feu jugé : le contrôle ne prouve rien" };
            return cas.Where(c => !(c.contraste >= r.contrasteMinimalDuDanger))
                .Select(c => c.ou + " : contraste " + c.contraste.ToString("0.00") + " sous " + r.contrasteMinimalDuDanger).ToList();
        }

        // Les lumières des feux que le poseur de la première scène pose pour chaque salle de son décor, et celle du feu de
        // l'étal de la halte (le dernier de la halte), et les bornes du sol jouable. Le feu de l'étal est où le marchand le
        // pose : `PlaceDuFeu` depuis la place du héros de la scène, la lumière relevée de `hauteurDeLaLumiereDUnFeu`, à la
        // portée d'un feu du décor et à l'intensité `intensiteDuFeuDeLaVeilleuse` des réglages de la run. La scène est refermée sans rien garder ; une scène que l'éditeur tient
        // ouverte n'est pas touchée.
        internal static (Dictionary<string, List<Feu>> feux, Bounds sol) LireLesFeux()
        {
            var chemin = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).First();
            if (SceneManager.GetSceneByPath(chemin).isLoaded) Assert.Inconclusive("la scène " + chemin + " est ouverte dans l'éditeur : le test y poserait le décor");
            var scene = EditorSceneManager.OpenScene(chemin, OpenSceneMode.Additive);
            try
            {
                var tout = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Transform>(true)).ToList();
                var poseurs = tout.Select(t => t.GetComponent<PoseurDuDecor>()).Where(p => p != null).ToList();
                Assert.That(poseurs, Has.Count.EqualTo(1), "la scène n'a pas un poseur du décor");
                var sols = tout.Where(t => t.name == NOM_DU_SOL).Select(t => t.GetComponent<Renderer>()).Where(rendu => rendu != null).ToList();
                Assert.That(sols, Has.Count.EqualTo(1), "la scène n'a pas un sol rendu");
                var poseur = poseurs[0];
                var feux = new Dictionary<string, List<Feu>>();
                foreach (var decor in poseur.decor.salles)
                {
                    Assert.That(poseur.Poser(decor.salle), Is.True, "le décor de « " + decor.salle + " » ne se pose pas");
                    feux[decor.salle] = poseur.LumieresDesFeux.Select(l => new Feu { place = l.transform.position, portee = l.range, intensite = l.intensity }).ToList();
                }

                var marchands = tout.Select(t => t.GetComponent<MarchandDeLaHalte>()).Where(m => m != null).ToList();
                Assert.That(marchands, Has.Count.EqualTo(1), "la scène n'a pas un marchand de la halte");
                var herosDeLaScene = tout.Select(t => t.GetComponent<ControleDuHeros>()).Where(h => h != null).ToList();
                Assert.That(herosDeLaScene, Has.Count.EqualTo(1), "la scène n'a pas un héros");
                Assert.That(feux, Does.ContainKey(DecorDesSalles.HALTE), "le décor n'a pas de halte : le feu de l'étal n'est pas jugé");
                var marchand = marchands[0];
                var depart = herosDeLaScene[0].transform.position;
                var placeDuFeu = VeilleuseDeLaHalte.PlaceDuFeu(marchand.reglages, depart, MarchandDeLaHalte.MilieuDesPortes(marchand.salle, depart), MarchandDeLaHalte.SolDe(marchand.salle));
                feux[DecorDesSalles.HALTE].Add(new Feu
                {
                    place = placeDuFeu + Vector3.up * poseur.decor.hauteurDeLaLumiereDUnFeu,
                    portee = poseur.decor.porteeDUnFeu,
                    intensite = marchand.reglages.intensiteDuFeuDeLaVeilleuse,
                });
                return (feux, sols[0].bounds);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        // Près de chaque feu de chaque salle, au sommet du battement, la zone du danger tranche encore sur le sol que le feu
        // éclaire : ceux du décor de la halte, et celui que le marchand pose avec l'étal, dont un cas porte sur le point du
        // sol, à moins d'un mètre à plat de sa place.
        [Test]
        public void PresDeChaqueFeuLaZoneDuDangerTrancheSurLeSol()
        {
            var scene = LireLaScene();
            var danger = LeDanger();
            var r = ReglagesDeLAmbianceTests.ReglagesLivres();
            var (feux, sol) = LireLesFeux();
            Assert.That(feux.Values.Sum(f => f.Count), Is.GreaterThan(0), "aucun feu posé : le contrôle ne prouve rien");
            var decor = DecorDesSallesTests.DecorLivre();
            string depart = decor.salleDuDepart;
            Assert.That(feux[depart], Is.Not.Empty, "la salle du départ n'a pas de feu : le contrôle ne la juge pas");
            // Le sol de chaque salle : celui de son enclos s'il en a un, sinon celui de la scène.
            Material SolDe(string salle) => decor.EnclosDe(salle)?.matiereDuSol ?? scene.sol;
            Assert.That(SolDe(depart), Is.SameAs(SolDeLEnclos()), "la salle du départ n'est pas jugée sur le sol de son enclos");

            var cas = feux.SelectMany(s => CasDesFeux(r, s.Key, s.Value, sol, SolDe(s.Key), danger, scene.cosinus)).ToList();
            TestContext.WriteLine(string.Join("\n", cas.Select(c => c.ou + " : " + c.contraste.ToString("0.00"))));
            var fautes = FautesDesFeux(r, feux, sol, SolDe, danger, scene.cosinus);
            Assert.That(fautes, Is.Empty, "un feu fait tomber le contraste du danger :\n" + string.Join("\n", fautes));

            // Le feu éclaire le sol : près de lui, le contraste est plus dur à tenir que sans lui.
            var sansFeu = Contraste(SolDe(depart), danger, EclairageDe(r, r.salle, r.salle.couleurDeLaLumiere, r.amplitudeMaximale), scene.cosinus);
            var auDepart = cas.Where(c => c.ou.StartsWith(depart + ",")).Select(c => c.contraste).ToList();
            Assert.That(auDepart.Min(), Is.LessThan(sansFeu), "les feux de la salle du départ n'éclairent pas le sol : le contrôle ne les juge pas");

            // Le feu de l'étal est le dernier de la halte : un cas de la halte porte sur le point du sol qui lui est le plus
            // proche, et ce point est à moins d'un mètre, à plat, de sa place.
            var deLEtal = feux[DecorDesSalles.HALTE].Last();
            var point = new Vector3(Mathf.Clamp(deLEtal.place.x, sol.min.x, sol.max.x), sol.max.y, Mathf.Clamp(deLEtal.place.z, sol.min.z, sol.max.z));
            var aPlat = point - deLEtal.place;
            aPlat.y = 0;
            Assert.That(aPlat.magnitude, Is.LessThan(1f), "le feu de l'étal est à " + aPlat.magnitude.ToString("0.00") + " m, à plat, du sol jouable : le point jugé n'est pas près de lui");
            string numero = "près du feu " + feux[DecorDesSalles.HALTE].Count + " en " + point.ToString("F1") + ",";
            var deLaHalte = cas.Where(c => c.ou.StartsWith(DecorDesSalles.HALTE + ",") && c.ou.Contains(numero)).ToList();
            Assert.That(deLaHalte, Has.Count.EqualTo(1), "aucun cas de la halte ne juge le feu de l'étal (« " + numero + " ») :\n" + string.Join("\n", cas.Select(c => c.ou)));
            Assert.That(deLaHalte[0].contraste, Is.GreaterThanOrEqualTo(r.contrasteMinimalDuDanger), "près du feu de l'étal, le contraste du danger est sous le minimum");
        }

        // Un feu forgé, trop fort, juste au-delà du bord du sol et près de lui, fait tomber le contraste : c'est vu.
        [Test]
        public void UnFeuForgeTropFortPresDuSolEstVu()
        {
            var scene = LireLaScene();
            var danger = LeDanger();
            var r = ReglagesDeLAmbianceTests.ReglagesLivres();
            var (_, sol) = LireLesFeux();
            var forge = new Feu { place = new Vector3(sol.max.x + 1, sol.max.y + 0.5f, sol.center.z), portee = 6, intensite = 30 };
            var feux = new Dictionary<string, List<Feu>> { { "serie-1-salle-1", new List<Feu> { forge } } };
            var fautes = FautesDesFeux(r, feux, sol, scene.sol, danger, scene.cosinus);
            Assert.That(fautes, Has.Count.EqualTo(1), "un feu forgé trop fort près du sol n'est pas vu :\n" + string.Join("\n", fautes));
            Assert.That(FautesDesFeux(r, new Dictionary<string, List<Feu>>(), sol, scene.sol, danger, scene.cosinus), Has.Some.Contains("aucun feu"), "un relevé sans feu passe");
        }

        // L'éclairage que l'ambiance applique à `lieu` (au boss, avec la teinte `section`), le battement valant `battement`.
        static Eclairage EclairageDe(ReglagesDeLAmbiance r, AmbianceEnScene ambiance, Color lumiere, float battement) => new Eclairage
        {
            lumiere = lumiere,
            intensite = ambiance.intensiteDeLaLumiere * (1 + battement),
            ambiante = ambiance.couleurAmbiante * (1 + battement),
        };

        // Chaque cas jugé : le lieu (et la teinte au boss), au creux et au sommet, avec son contraste.
        internal static List<(string ou, float contraste)> Cas(ReglagesDeLAmbiance r, Material sol, Material danger, float cosinus)
        {
            var lieux = new List<(string nom, AmbianceEnScene ambiance, Color lumiere)>
            {
                ("salle", r.salle, r.salle.couleurDeLaLumiere),
                ("halte", r.halte, r.halte.couleurDeLaLumiere),
            };
            for (int i = 0; i < r.teintesDesSections.Length; i++) lieux.Add(("boss, teinte " + i, r.boss, r.teintesDesSections[i]));
            var cas = new List<(string ou, float contraste)>();
            foreach (var (nom, ambiance, lumiere) in lieux)
            {
                cas.Add((nom + ", au creux", Contraste(sol, danger, EclairageDe(r, ambiance, lumiere, 0), cosinus)));
                cas.Add((nom + ", au sommet", Contraste(sol, danger, EclairageDe(r, ambiance, lumiere, r.amplitudeMaximale), cosinus)));
            }
            return cas;
        }

        internal static List<string> Fautes(ReglagesDeLAmbiance r, Material sol, Material danger, float cosinus)
        {
            var cas = Cas(r, sol, danger, cosinus);
            if (cas.Count == 0) return new List<string> { "aucun cas jugé : le contrôle ne prouve rien" };
            return cas.Where(c => !(c.contraste >= r.contrasteMinimalDuDanger))
                .Select(c => c.ou + " : contraste " + c.contraste.ToString("0.00") + " sous " + r.contrasteMinimalDuDanger).ToList();
        }

        internal static Material LeDanger()
        {
            var danger = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DANGER);
            Assert.That(danger, Is.Not.Null, "la matière du danger n'est pas à " + CHEMIN_DU_DANGER);
            Assert.That(danger.shader.name, Is.EqualTo(SHADER_DU_DANGER), "le calcul du contraste ne sait lire qu'un danger Unlit");
            Assert.That(danger.GetFloat("_Surface"), Is.EqualTo(1), "le calcul du contraste ne sait lire qu'un danger transparent");
            Assert.That(danger.GetFloat("_Blend"), Is.EqualTo(0), "le calcul du contraste ne sait lire qu'un danger posé à son alpha");
            return danger;
        }

        // Le sol de la première scène et la lumière que son ambiance fait battre.
        internal static Scene LireLaScene()
        {
            var chemins = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(chemins, Is.Not.Empty, "aucune scène au build");
            bool dejaOuverte = SceneManager.GetSceneByPath(chemins[0]).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(chemins[0]) : EditorSceneManager.OpenScene(chemins[0], OpenSceneMode.Additive);
            try
            {
                var tout = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Transform>(true)).ToList();
                var ambiances = tout.Select(t => t.GetComponent<AmbianceDeLArene>()).Where(a => a != null).ToList();
                Assert.That(ambiances, Has.Count.EqualTo(1), "la scène n'a pas une ambiance");
                var lumiere = ambiances[0].lumiere;
                Assert.That(lumiere, Is.Not.Null, "l'ambiance de la scène ne fait battre aucune lumière");
                Assert.That(lumiere.type, Is.EqualTo(LightType.Directional), "la lumière de l'ambiance n'est pas directionnelle : le calcul ne sait pas la lire");
                var sols = tout.Where(t => t.name == NOM_DU_SOL).Select(t => t.GetComponent<Renderer>()).Where(r => r != null).ToList();
                Assert.That(sols, Has.Count.EqualTo(1), "la scène n'a pas un sol rendu");
                var sol = sols[0].sharedMaterial;
                Assert.That(sol, Is.Not.Null);
                VerifierUnSol(sol);
                Assert.That(sols[0].transform.up.y, Is.EqualTo(1).Within(1e-4), "le sol n'est pas à plat");
                return new Scene { sol = sol, cosinus = Vector3.Dot(Vector3.up, -lumiere.transform.forward) };
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void DansChaqueAmbianceLaZoneDuDangerTrancheSurLeSol()
        {
            var scene = LireLaScene();
            var danger = LeDanger();
            var r = ReglagesDeLAmbianceTests.ReglagesLivres();
            Assert.That(scene.cosinus, Is.GreaterThan(0), "la lumière de l'ambiance n'éclaire pas le sol : le contrôle ne prouve rien");

            var cas = Cas(r, scene.sol, danger, scene.cosinus);
            TestContext.WriteLine(string.Join("\n", cas.Select(c => c.ou + " : " + c.contraste.ToString("0.00"))));
            Assert.That(cas, Has.Count.EqualTo(2 * (2 + r.teintesDesSections.Length)), "tous les lieux et toutes les teintes ne sont pas jugés");
            var fautes = Fautes(r, scene.sol, danger, scene.cosinus);
            Assert.That(fautes, Is.Empty, "la zone du danger ne tranche plus assez sur le sol :\n" + string.Join("\n", fautes));

            // Le battement éclaire le sol : au sommet, le contraste est plus dur à tenir qu'au creux.
            var salle = cas.Where(c => c.ou.StartsWith("salle")).Select(c => c.contraste).ToList();
            Assert.That(salle[1], Is.LessThan(salle[0]), "le sommet du battement ne change pas le contraste : il n'est pas jugé");
        }

        // Une salle forgée dont la lumière et l'éclairage ambiant ont la couleur du danger, assez forts pour que le sol s'en
        // approche : le contrôle la refuse, et ne refuse qu'elle.
        [Test]
        public void UneAmbianceForgeeTropProcheDuDangerEchoue()
        {
            var scene = LireLaScene();
            var danger = LeDanger();
            var r = Object.Instantiate(ReglagesDeLAmbianceTests.ReglagesLivres());
            try
            {
                var couleur = danger.GetColor("_BaseColor");
                couleur.a = 1;
                r.salle.couleurDeLaLumiere = couleur;
                r.salle.intensiteDeLaLumiere = 30;
                r.salle.couleurAmbiante = couleur;
                var fautes = Fautes(r, scene.sol, danger, scene.cosinus);
                Assert.That(fautes, Has.Count.EqualTo(2), "la salle forgée n'est pas refusée au creux et au sommet :\n" + string.Join("\n", fautes));
                Assert.That(fautes, Has.All.StartsWith("salle"), "une autre ambiance que la salle forgée est refusée");
            }
            finally
            {
                Object.DestroyImmediate(r);
            }
        }

        // Le contraste borne la clarté de la neige : un sol blanc forgé, sous les ambiances livrées, ne laisse plus la zone
        // trancher. Le contrôle refuse au moins la salle, au creux et au sommet.
        [Test]
        public void UneNeigeForgeeTropClaireEstRefusee()
        {
            var scene = LireLaScene();
            var danger = LeDanger();
            var r = ReglagesDeLAmbianceTests.ReglagesLivres();
            Assert.That(Fautes(r, scene.sol, danger, scene.cosinus), Is.Empty, "la neige livrée est déjà refusée : l'essai ne prouve rien");
            var blanche = Object.Instantiate(scene.sol);
            try
            {
                blanche.SetColor("_BaseColor", Color.white);
                var fautes = Fautes(r, blanche, danger, scene.cosinus);
                Assert.That(fautes, Has.Some.StartsWith("salle, au creux").And.Some.StartsWith("salle, au sommet"),
                    "une neige blanche n'est pas refusée en salle, au creux et au sommet :\n" + string.Join("\n", fautes));
            }
            finally
            {
                Object.DestroyImmediate(blanche);
            }
        }

        // Rouge d'abord : dans chaque ambiance, au creux comme au sommet, la zone du danger tranche aussi sur le sol de
        // l'enclos de la salle du départ, jugé à son texel le plus clair. Ce sol est plus sombre que la neige du champ.
        [Test]
        public void DansChaqueAmbianceLaZoneDuDangerTrancheSurLeSolDeLEnclos()
        {
            var scene = LireLaScene();
            var danger = LeDanger();
            var r = ReglagesDeLAmbianceTests.ReglagesLivres();
            var enclos = SolDeLEnclos();
            Assert.That(enclos.GetTexture("_BaseMap"), Is.Not.Null, "le sol de l'enclos n'a pas sa texture : le texel le plus clair n'est pas jugé");
            Assert.That(Luminance(AlbedoLePlusClair(enclos)), Is.LessThan(Luminance(AlbedoLePlusClair(scene.sol))), "le sol de l'enclos n'est pas plus sombre que le champ");

            var cas = Cas(r, enclos, danger, scene.cosinus);
            TestContext.WriteLine(string.Join("\n", cas.Select(c => "enclos, " + c.ou + " : " + c.contraste.ToString("0.00"))));
            Assert.That(cas, Has.Count.EqualTo(2 * (2 + r.teintesDesSections.Length)), "tous les lieux et toutes les teintes ne sont pas jugés");
            var fautes = Fautes(r, enclos, danger, scene.cosinus);
            Assert.That(fautes, Is.Empty, "la zone du danger ne tranche plus assez sur le sol de l'enclos :\n" + string.Join("\n", fautes));
        }

        // Le contraste d'un sol texturé est le plus faible de ses deux couleurs extrêmes : avec la zone livrée, plus claire
        // que le sol, le pire cas est le texel le plus clair ; avec une zone forgée noire, plus sombre que lui, c'est le
        // texel le plus sombre, et c'est lui qui est jugé.
        [Test]
        public void LeContrasteDUnSolTextureSeJugeASesDeuxExtremes()
        {
            var scene = LireLaScene();
            var danger = LeDanger();
            var r = ReglagesDeLAmbianceTests.ReglagesLivres();
            var enclos = SolDeLEnclos();
            var extremes = AlbedosExtremes(enclos);
            Assert.That(extremes, Has.Length.EqualTo(2), "le sol de l'enclos n'a pas ses deux couleurs extrêmes : sa texture n'est pas lue");
            Assert.That(Luminance(extremes[1]), Is.LessThan(Luminance(extremes[0])), "le texel le plus sombre n'est pas plus sombre que le plus clair");
            var e = EclairageDe(r, r.salle, r.salle.couleurDeLaLumiere, r.amplitudeMaximale);

            float surLeClair = Contraste(extremes[0], danger, e, scene.cosinus, Color.black);
            float surLeSombre = Contraste(extremes[1], danger, e, scene.cosinus, Color.black);
            Assert.That(surLeClair, Is.LessThan(surLeSombre), "la zone livrée ne tranche pas moins sur le texel clair : l'essai ne prouve rien");
            Assert.That(Contraste(enclos, danger, e, scene.cosinus), Is.EqualTo(surLeClair).Within(1e-6), "le sol n'est pas jugé sur son texel le plus clair");

            var noire = Object.Instantiate(danger);
            try
            {
                noire.SetColor("_BaseColor", new Color(0, 0, 0, danger.GetColor("_BaseColor").a));
                float noireSurLeClair = Contraste(extremes[0], noire, e, scene.cosinus, Color.black);
                float noireSurLeSombre = Contraste(extremes[1], noire, e, scene.cosinus, Color.black);
                Assert.That(noireSurLeSombre, Is.LessThan(noireSurLeClair), "une zone noire ne tranche pas moins sur le texel sombre : l'essai ne prouve rien");
                Assert.That(Contraste(enclos, noire, e, scene.cosinus), Is.EqualTo(noireSurLeSombre).Within(1e-6), "le sol n'est pas jugé sur son texel le plus sombre");
            }
            finally
            {
                Object.DestroyImmediate(noire);
            }
        }

        // Un sol d'enclos forgé blanc est refusé, au moins en salle, au creux et au sommet : d'abord sa texture gardée et sa
        // couleur de base portant son texel le plus clair au blanc (le texel le plus clair compte), puis sa texture retirée et
        // sa couleur de base blanche.
        [Test]
        public void UnSolDEnclosForgeBlancEstRefuse()
        {
            var scene = LireLaScene();
            var danger = LeDanger();
            var r = ReglagesDeLAmbianceTests.ReglagesLivres();
            var blanc = Object.Instantiate(SolDeLEnclos());
            try
            {
                Assert.That(Fautes(r, blanc, danger, scene.cosinus), Is.Empty, "le sol de l'enclos livré est déjà refusé : l'essai ne prouve rien");
                var clair = TexelLePlusClair((Texture2D)blanc.GetTexture("_BaseMap")).gamma;
                blanc.SetColor("_BaseColor", new Color(1 / Mathf.Max(clair.r, 1e-3f), 1 / Mathf.Max(clair.g, 1e-3f), 1 / Mathf.Max(clair.b, 1e-3f), 1));
                var fautes = Fautes(r, blanc, danger, scene.cosinus);
                Assert.That(fautes, Has.Some.StartsWith("salle, au creux").And.Some.StartsWith("salle, au sommet"),
                    "un sol d'enclos dont le texel le plus clair est porté au blanc n'est pas refusé :\n" + string.Join("\n", fautes));

                blanc.SetTexture("_BaseMap", null);
                blanc.SetColor("_BaseColor", Color.white);
                fautes = Fautes(r, blanc, danger, scene.cosinus);
                Assert.That(fautes, Has.Some.StartsWith("salle, au creux").And.Some.StartsWith("salle, au sommet"),
                    "un sol d'enclos blanc n'est pas refusé :\n" + string.Join("\n", fautes));
            }
            finally
            {
                Object.DestroyImmediate(blanc);
            }
        }

        // Le rapport suit la définition : deux luminances égales valent 1, le blanc sur le noir 21.
        [Test]
        public void LeRapportEstCeluiDesLuminancesRelatives()
        {
            Assert.That(Rapport(0.3f, 0.3f), Is.EqualTo(1).Within(1e-6));
            Assert.That(Rapport(Luminance(Color.white), Luminance(Color.black)), Is.EqualTo(21).Within(1e-4));
            Assert.That(Rapport(0.1f, 0.4f), Is.EqualTo(Rapport(0.4f, 0.1f)));
        }
    }
}
