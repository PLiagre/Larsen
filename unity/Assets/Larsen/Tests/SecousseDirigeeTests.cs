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
    // La secousse dirigée (« Un coup porté ») : la caméra cogne dans le sens du coup. Le montage reprend la caméra de
    // l'arène (son angle, son champ et son écart au héros, lus dans la première scène du build) sur un héros d'essai qui
    // frappe un pillard posé autour de lui, dans quatre sens.
    //   - Le premier écart de la caméra après le coup, mesuré à l'écran (`WorldToScreenPoint`), va dans le sens du coup
    //     projeté à l'écran : leur produit scalaire est positif.
    //   - L'écart ne dépasse jamais l'amplitude de la ligne et revient à zéro.
    //   - À coup égal, la secousse est la même.
    //   - Le contrôle sait échouer : un tremblement sans sens n'est pas dirigé, et un tremblement de sens inversé est vu.
    public class SecousseDirigeeTests
    {
        static readonly Vector3 AILLEURS = new Vector3(500, 0, -500);
        const float IMAGE = 1f / 60;
        const int IMAGES_MAX = 2000;
        // m : l'arrondi d'une position en flottants loin de l'origine (le montage est à 700 m d'elle, où un flottant a un pas de
        // l'ordre de 6e-5 m) ; sous le dixième de millimètre, un écart n'est pas une secousse.
        const float ARRONDI_M = 1e-4f;
        // La photo du jeu : la taille de l'écran que la caméra rend.
        const int LARGEUR = 1600;
        const int HAUTEUR = 900;
        // Les quatre sens du coup, en degrés autour du héros depuis +z.
        static readonly float[] SENS = { 0, 90, 180, 270 };

        readonly List<Object> aDetruire = new List<Object>();
        ReglagesDuHeros r;
        ReglagesDeLEnnemi pillard;
        ControleDuHeros heros;
        ControleDeLEnnemi ennemi;
        Camera camera;
        CameraDuHeros suiveuse;

        // La caméra de l'arène, lue une fois : sa rotation, son champ et son écart au héros.
        static bool arenaLue;
        static Quaternion rotationDeLArene;
        static float champDeLArene;
        static bool orthographiqueDeLArene;
        static float tailleOrthographiqueDeLArene;
        static Vector3 ecartDeLArene;

        [SetUp]
        public void Preparer()
        {
            LireLaCameraDeLArene();
            r = HerosTests.ReglageLivre();
            pillard = EnnemiTests.ReglageLivre();
            aDetruire.Add(r);
            aDetruire.Add(pillard);
        }

        [TearDown]
        public void Ranger()
        {
            if (camera != null) camera.targetTexture = null;
            for (int i = aDetruire.Count - 1; i >= 0; i--)
                if (aDetruire[i] != null) Object.DestroyImmediate(aDetruire[i]);
            aDetruire.Clear();
        }

        static void LireLaCameraDeLArene()
        {
            if (arenaLue) return;
            string chemin = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).FirstOrDefault();
            Assert.That(chemin, Is.Not.Null, "aucune scène au build");
            bool dejaOuverte = SceneManager.GetSceneByPath(chemin).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(chemin) : EditorSceneManager.OpenScene(chemin, OpenSceneMode.Additive);
            try
            {
                var suiveuses = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<CameraDuHeros>(true)).ToArray();
                Assert.That(suiveuses, Has.Length.EqualTo(1), "l'arène n'a pas une seule caméra qui suit le héros");
                var s = suiveuses[0];
                Assert.That(s.heros, Is.Not.Null, "la caméra de l'arène ne suit aucun héros");
                var c = s.GetComponent<Camera>();
                rotationDeLArene = s.transform.rotation;
                champDeLArene = c.fieldOfView;
                orthographiqueDeLArene = c.orthographic;
                tailleOrthographiqueDeLArene = c.orthographicSize;
                ecartDeLArene = s.transform.position - s.heros.transform.position;
                arenaLue = true;
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        // Le héros d'essai, la caméra de l'arène qui le suit, et un pillard sans morceau à `angle` degrés autour de lui, à
        // portée du premier coup : sans horloge, il ne décide jamais d'attaque.
        void Poser(float angle)
        {
            var objet = new GameObject("Héros d'essai");
            aDetruire.Add(objet);
            heros = objet.AddComponent<ControleDuHeros>();
            heros.reglages = r;
            heros.Placer(AILLEURS + Vector3.up);

            var vue = new GameObject("Caméra d'essai", typeof(Camera));
            aDetruire.Add(vue);
            camera = vue.GetComponent<Camera>();
            camera.fieldOfView = champDeLArene;
            camera.orthographic = orthographiqueDeLArene;
            camera.orthographicSize = tailleOrthographiqueDeLArene;
            var cible = new RenderTexture(LARGEUR, HAUTEUR, 16);
            aDetruire.Add(cible);
            camera.targetTexture = cible;
            vue.transform.SetPositionAndRotation(heros.transform.position + ecartDeLArene, rotationDeLArene);
            suiveuse = vue.AddComponent<CameraDuHeros>();
            suiveuse.heros = heros;
            heros.vue = camera;
            suiveuse.Suivre(0);

            var corps = new GameObject("Pillard d'essai");
            aDetruire.Add(corps);
            corps.AddComponent<MeshFilter>();
            corps.AddComponent<MeshRenderer>();
            ennemi = corps.AddComponent<ControleDeLEnnemi>();
            ennemi.reglages = pillard;
            ennemi.heros = heros;
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = heros.transform.position + AuMonde(SensAuSol(angle)) * (r.suiteDeLAttaque[0].portee * 0.7f);
            ennemi.CorpsDeLEnnemi.enabled = true;
            Physics.SyncTransforms();
        }

        static Vector2 SensAuSol(float angle) => new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad));

        static Vector3 AuMonde(Vector2 auSol) => new Vector3(auSol.x, 0, auSol.y);

        // Une image du jeu : le héros, le pillard, puis la caméra.
        void Image()
        {
            heros.Avancer(IMAGE);
            ennemi.Avancer(IMAGE);
            suiveuse.Suivre(IMAGE);
        }

        // Où la caméra se poserait sans secousse.
        Vector3 Repos => heros.transform.position + suiveuse.Ecart;

        // L'écart de la caméra à son repos, vu à l'écran : de combien un point fixe du monde (le héros) glisse à l'écran,
        // changé de signe. Un écart vers la droite de l'écran fait glisser l'image vers la gauche.
        Vector2 EcartALEcran()
        {
            var point = heros.transform.position;
            var secouee = camera.transform.position;
            Vector2 vu = camera.WorldToScreenPoint(point);
            camera.transform.position = Repos;
            Vector2 auRepos = camera.WorldToScreenPoint(point);
            camera.transform.position = secouee;
            return auRepos - vu;
        }

        // Le sens au sol `auSol`, vu à l'écran par la caméra au repos : du héros au point un mètre plus loin.
        Vector2 SensALEcran(Vector2 auSol)
        {
            var secouee = camera.transform.position;
            camera.transform.position = Repos;
            var depart = heros.transform.position;
            Vector2 vers = camera.WorldToScreenPoint(depart + AuMonde(auSol)) - camera.WorldToScreenPoint(depart);
            camera.transform.position = secouee;
            return vers.normalized;
        }

        // Frappe le pillard posé à `angle` du premier coup de la suite, joue les images jusqu'à celle qui le touche, caméra
        // comprise, et rend le premier écart à l'écran et le sens du coup à l'écran.
        (Vector2 ecart, Vector2 sens) Frapper(float angle)
        {
            Poser(angle);
            Assert.That(heros.Commander(ActionDuHeros.Attaque, SensAuSol(angle)), Is.True, "l'attaque est refusée");
            for (int i = 0; i < IMAGES_MAX && heros.CoupsPortes == 0; i++) Image();
            Assert.That(heros.CoupsPortes, Is.GreaterThan(0), "le coup vers " + angle + "° ne touche pas le pillard : le test ne prouve rien");
            Assert.That(heros.Tremblement.Dirige, Is.True, "le coup porté ne dirige pas sa secousse");
            return (EcartALEcran(), SensALEcran(SensAuSol(angle)));
        }

        // Les fautes de premiers écarts face aux sens du coup à l'écran : un écart qui ne va pas dans le sens du coup (produit
        // scalaire nul ou négatif), ou nul. Un relevé vide est une faute.
        public static List<string> FautesDeLaSecousse(IList<(Vector2 ecart, Vector2 sens)> releve)
        {
            var fautes = new List<string>();
            if (releve.Count == 0) fautes.Add("aucun coup relevé : le contrôle ne prouve rien");
            foreach (var (ecart, sens) in releve)
            {
                if (ecart == Vector2.zero) fautes.Add("la caméra ne bouge pas à l'image du coup vers " + sens);
                else if (!(Vector2.Dot(ecart, sens) > 0)) fautes.Add("le premier écart " + ecart + " ne va pas dans le sens du coup " + sens);
            }
            return fautes;
        }

        // Pour chacun des quatre sens, le premier écart de la caméra va dans le sens du coup vu à l'écran, de l'amplitude de
        // la ligne.
        [Test]
        public void LePremierEcartDeLaCameraVaDansLeSensDuCoup()
        {
            var releve = new List<(Vector2 ecart, Vector2 sens)>();
            float amplitude = Mathf.Min(r.suiteDeLAttaque[0].impact.amplitudeDeLaSecousse, r.amplitudeMaximaleDuTremblement);
            foreach (float angle in SENS)
            {
                releve.Add(Frapper(angle));
                Assert.That(Vector3.Distance(camera.transform.position, Repos), Is.EqualTo(amplitude).Within(ARRONDI_M), "le premier écart vers " + angle + "° n'est pas l'amplitude de la ligne");
                Ranger();
                Preparer();
            }
            var fautes = FautesDeLaSecousse(releve);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // L'écart ne dépasse jamais l'amplitude de la ligne, puis revient à zéro.
        [Test]
        public void LEcartResteSousLAmplitudeEtRevientAZero()
        {
            Frapper(SENS[1]);
            float amplitude = Mathf.Min(r.suiteDeLAttaque[0].impact.amplitudeDeLaSecousse, r.amplitudeMaximaleDuTremblement);
            int images = 0;
            for (int i = 0; i < IMAGES_MAX && heros.Tremblement.EnCours; i++)
            {
                Assert.That(Vector3.Distance(camera.transform.position, Repos), Is.LessThanOrEqualTo(amplitude + ARRONDI_M), "la caméra s'écarte au-delà de l'amplitude de la ligne, image " + i);
                Image();
                images++;
            }
            Assert.That(images, Is.GreaterThan(1), "la secousse ne dure qu'une image : le test ne prouve rien");
            Image();
            Assert.That(Vector3.Distance(camera.transform.position, Repos), Is.LessThan(ARRONDI_M), "la caméra ne revient pas à son repos après la secousse");
        }

        // À coup égal, la secousse est la même, image par image.
        [Test]
        public void ACoupEgalLaSecousseEstLaMeme()
        {
            var series = new List<List<Vector3>>();
            for (int fois = 0; fois < 2; fois++)
            {
                Frapper(SENS[2]);
                var serie = new List<Vector3> { camera.transform.position - Repos };
                for (int i = 0; i < IMAGES_MAX && heros.Tremblement.EnCours; i++)
                {
                    Image();
                    serie.Add(camera.transform.position - Repos);
                }
                series.Add(serie);
                Ranger();
                Preparer();
            }
            Assert.That(series[0].Count, Is.GreaterThan(1), "la secousse ne dure qu'une image : le test ne prouve rien");
            Assert.That(series[1].Count, Is.EqualTo(series[0].Count), "deux coups égaux ne secouent pas aussi longtemps");
            for (int i = 0; i < series[0].Count; i++)
                Assert.That(Vector3.Distance(series[0][i], series[1][i]), Is.LessThan(1e-5f), "deux coups égaux ne secouent pas pareil, image " + i);
        }

        // Rouge d'abord pour le contrôle : un tremblement sans sens (celui d'un coup reçu) n'est pas dirigé, et ne passe pas
        // le contrôle dans les quatre sens ; un tremblement de sens inversé est vu dans chacun.
        [Test]
        public void UnTremblementSansSensOuDeSensInverseEstVu()
        {
            var sansSens = new List<(Vector2 ecart, Vector2 sens)>();
            var inverse = new List<(Vector2 ecart, Vector2 sens)>();
            foreach (float angle in SENS)
            {
                var (_, sens) = Frapper(angle);
                var t = heros.Tremblement;
                float amplitude = t.Amplitude, duree = t.Duree, frequence = t.Frequence;
                var sensDuCoup = t.Sens;

                t.Declencher(amplitude, duree, frequence);
                Assert.That(t.Dirige, Is.False, "un tremblement déclenché sans sens est dirigé");
                suiveuse.Suivre(IMAGE);
                sansSens.Add((EcartALEcran(), sens));

                t.Declencher(amplitude, duree, frequence, -sensDuCoup);
                suiveuse.Suivre(IMAGE);
                inverse.Add((EcartALEcran(), sens));
                Ranger();
                Preparer();
            }
            Assert.That(FautesDeLaSecousse(sansSens), Is.Not.Empty, "un tremblement sans sens passe pour dirigé dans les quatre sens");
            Assert.That(FautesDeLaSecousse(inverse), Has.Count.EqualTo(SENS.Length), "un tremblement de sens inversé n'est pas vu dans chaque sens");
            Assert.That(FautesDeLaSecousse(new List<(Vector2, Vector2)>()), Has.Some.Contain("ne prouve rien"), "un relevé vide passe");

            Poser(0);
            heros.Recevoir(1);
            Assert.That(heros.Tremblement.EnCours, Is.True, "le coup reçu ne secoue pas : le test ne prouve rien");
            Assert.That(heros.Tremblement.Dirige, Is.False, "le coup reçu dirige sa secousse");
        }
    }
}
