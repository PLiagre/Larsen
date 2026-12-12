using System;
using System.Collections.Generic;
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
    //   - Le sol est la matière que porte le sol de la première scène, en Lit opaque non métallique : sa couleur fois la
    //     somme de l'éclairage ambiant uni et de la lumière principale (sa couleur fois son intensité fois le cosinus de son
    //     angle au sol, lu sur la lumière que l'ambiance de la scène fait battre). Le reflet spéculaire est négligé.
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

        // Le sol éclairé, en couleur linéaire.
        public static Color SolEclaire(Material sol, Eclairage e, float cosinus)
        {
            var albedo = sol.GetColor("_BaseColor").linear;
            var recu = e.ambiante.linear + e.lumiere.linear * (e.intensite * Mathf.Max(0, cosinus));
            return new Color(albedo.r * recu.r, albedo.g * recu.g, albedo.b * recu.b, 1);
        }

        // La zone du danger posée sur le sol éclairé, en couleur linéaire.
        public static Color ZoneSurLeSol(Material danger, Color sol)
        {
            var couleur = danger.GetColor("_BaseColor");
            var lineaire = couleur.linear;
            float a = couleur.a;
            return new Color(lineaire.r * a + sol.r * (1 - a), lineaire.g * a + sol.g * (1 - a), lineaire.b * a + sol.b * (1 - a), 1);
        }

        public static float Contraste(Material sol, Material danger, Eclairage e, float cosinus)
        {
            var eclaire = SolEclaire(sol, e, cosinus);
            return Rapport(Luminance(ZoneSurLeSol(danger, eclaire)), Luminance(eclaire));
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
                Assert.That(sol.shader.name, Is.EqualTo(SHADER_DU_SOL), "le calcul du contraste ne sait lire qu'un sol Lit");
                Assert.That(sol.GetFloat("_Surface"), Is.EqualTo(0), "le calcul du contraste ne sait lire qu'un sol opaque");
                Assert.That(sol.GetFloat("_Metallic"), Is.EqualTo(0), "le calcul du contraste ne sait lire qu'un sol non métallique");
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
