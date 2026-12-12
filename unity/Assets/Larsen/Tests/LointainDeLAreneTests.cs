using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Larsen.Tests
{
    // Le lointain de l'arène : au-delà des murets, un champ de neige continue la salle et se perd dans une brume froide, sur un
    // fond de caméra de la couleur de la brume. Rien de cela ne touche au jeu ni ne cache une attaque.
    //   - Le champ (« Champ de neige ») est une racine de la scène, ni le sol ni un bord : il porte la matière du sol, n'a aucun
    //     collisionneur, se tient un peu sous le sol et couvre tout ce que la caméra peut voir avant la fin de la brume, où
    //     que soit le héros sur le sol.
    //   - La brume est linéaire et commence au-delà de la plus grande profondeur, vue de la caméra, d'un point du sol ou des
    //     bords, le héros posé à n'importe quel coin du sol et la caméra à l'écart où la scène l'a posée : elle ne voile jamais
    //     une zone du danger. La profondeur est celle de la vue, le long de l'axe de la caméra, comme la brume la compte.
    //   - Le fond de la caméra est uni, de la couleur de la brume, et son plan lointain est au-delà de la fin de la brume : on ne
    //     voit jamais le bord du champ.
    // Les fonctions qui listent les fautes sont pures : une brume qui commence à 20 m, un champ de la taille du sol et un fond
    // d'une autre couleur sont vus.
    public class LointainDeLAreneTests
    {
        const string NOM_DU_CHAMP = "Champ de neige";
        const string NOM_DU_SOL = "Sol";
        const string NOM_DES_BORDS = "Bords";
        const string NOM_DE_LA_CAMERA = "Caméra";

        // Ce que le champ peut se tenir sous le sol, en mètres : assez pour que le sol le couvre, assez peu pour qu'il le
        // continue à l'œil.
        const float ECART_MAX_SOUS_LE_SOL = 0.2f;
        // Le format d'écran le plus large que le jeu vise (la photo et les écrans 16:9) : il donne l'ouverture horizontale de
        // la vue, et donc ce que le champ doit couvrir sur les côtés.
        const float FORMAT_LE_PLUS_LARGE = 16f / 9f;
        // L'écart toléré entre deux couleurs égales.
        const float TOLERANCE_DE_COULEUR = 1e-4f;

        // Ce que la scène dit du lointain.
        struct Lointain
        {
            public bool brumeAllumee;
            public FogMode mode;
            public float debut;
            public float fin;
            public Color couleurDeLaBrume;
            public Color fond;
            public CameraClearFlags effacement;
            public float planLointain;
            public float champDeVision;
            public Vector3 avant;
            public Vector3 ecart;
            public float hauteurDuHeros;
            public Bounds sol;
            public Bounds arene;
            public Bounds champ;
            public Material matiereDuSol;
            public Material matiereDuChamp;
            public int collisionneursDuChamp;
        }

        static Transform Racine(Scene scene, string nom) =>
            scene.GetRootGameObjects().Where(o => o.name == nom).Select(o => o.transform).SingleOrDefault();

        static Lointain LireLaScene()
        {
            var chemins = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(chemins, Is.Not.Empty, "aucune scène au build");
            bool dejaOuverte = SceneManager.GetSceneByPath(chemins[0]).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(chemins[0]) : EditorSceneManager.OpenScene(chemins[0], OpenSceneMode.Additive);
            var active = SceneManager.GetActiveScene();
            try
            {
                var sol = Racine(scene, NOM_DU_SOL);
                var bords = Racine(scene, NOM_DES_BORDS);
                var champ = Racine(scene, NOM_DU_CHAMP);
                var racineDeLaCamera = Racine(scene, NOM_DE_LA_CAMERA);
                Assert.That(sol, Is.Not.Null, "la scène n'a pas de « " + NOM_DU_SOL + " »");
                Assert.That(bords, Is.Not.Null, "la scène n'a pas de « " + NOM_DES_BORDS + " »");
                Assert.That(champ, Is.Not.Null, "la scène n'a pas de « " + NOM_DU_CHAMP + " » à sa racine");
                Assert.That(racineDeLaCamera, Is.Not.Null, "la scène n'a pas de « " + NOM_DE_LA_CAMERA + " »");

                var renduDuSol = sol.GetComponent<Renderer>();
                var renduDuChamp = champ.GetComponent<Renderer>();
                Assert.That(renduDuSol, Is.Not.Null, "le sol n'est pas rendu");
                Assert.That(renduDuChamp, Is.Not.Null, "le champ n'est pas rendu");
                var rendusDesBords = bords.GetComponentsInChildren<Renderer>(true);
                Assert.That(rendusDesBords, Is.Not.Empty, "les bords n'ont aucun rendu : le contrôle ne prouve rien");
                var arene = renduDuSol.bounds;
                foreach (var rendu in rendusDesBords) arene.Encapsulate(rendu.bounds);

                var camera = racineDeLaCamera.GetComponent<Camera>();
                var suivi = racineDeLaCamera.GetComponent<CameraDuHeros>();
                Assert.That(camera, Is.Not.Null, "« " + NOM_DE_LA_CAMERA + " » n'a pas de caméra");
                Assert.That(suivi, Is.Not.Null, "la caméra ne suit pas le héros : l'écart ne se lit pas");
                Assert.That(suivi.heros, Is.Not.Null, "la caméra ne suit aucun héros : l'écart ne se lit pas");

                SceneManager.SetActiveScene(scene);
                return new Lointain
                {
                    brumeAllumee = RenderSettings.fog,
                    mode = RenderSettings.fogMode,
                    debut = RenderSettings.fogStartDistance,
                    fin = RenderSettings.fogEndDistance,
                    couleurDeLaBrume = RenderSettings.fogColor,
                    fond = camera.backgroundColor,
                    effacement = camera.clearFlags,
                    planLointain = camera.farClipPlane,
                    champDeVision = camera.fieldOfView,
                    avant = camera.transform.forward,
                    ecart = camera.transform.position - suivi.heros.transform.position,
                    hauteurDuHeros = suivi.heros.transform.position.y,
                    sol = renduDuSol.bounds,
                    arene = arene,
                    champ = renduDuChamp.bounds,
                    matiereDuSol = renduDuSol.sharedMaterial,
                    matiereDuChamp = renduDuChamp.sharedMaterial,
                    collisionneursDuChamp = champ.GetComponentsInChildren<Collider>(true).Length,
                };
            }
            finally
            {
                if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active);
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        // Les places du héros jugées : les quatre coins du sol, à sa hauteur.
        static IEnumerable<Vector3> PlacesDuHeros(Bounds sol, float hauteur)
        {
            foreach (float x in new[] { sol.min.x, sol.max.x })
                foreach (float z in new[] { sol.min.z, sol.max.z })
                    yield return new Vector3(x, hauteur, z);
        }

        static IEnumerable<Vector3> Coins(Bounds b)
        {
            foreach (float x in new[] { b.min.x, b.max.x })
                foreach (float y in new[] { b.min.y, b.max.y })
                    foreach (float z in new[] { b.min.z, b.max.z })
                        yield return new Vector3(x, y, z);
        }

        // La plus grande profondeur de vue d'un point de l'arène, la caméra à `ecart` du héros, le héros à chaque coin du sol.
        // L'arène est une boîte : la profondeur est linéaire, son maximum est à un coin.
        public static float ProfondeurMaximale(Bounds arene, Bounds sol, float hauteurDuHeros, Vector3 ecart, Vector3 avant) =>
            PlacesDuHeros(sol, hauteurDuHeros).SelectMany(h => Coins(arene).Select(p => Vector3.Dot(p - (h + ecart), avant))).Max();

        public static List<string> FautesDeLaBrume(bool allumee, FogMode mode, float debut, float fin, float profondeurMaximale)
        {
            var fautes = new List<string>();
            if (!allumee) fautes.Add("la brume n'est pas allumée : le lointain ne se ferme pas");
            if (mode != FogMode.Linear) fautes.Add("la brume n'est pas linéaire (" + mode + ") : elle voilerait l'arène dès la caméra");
            if (!(debut > profondeurMaximale))
                fautes.Add("la brume commence à " + debut.ToString("0.0") + " m, en deçà de " + profondeurMaximale.ToString("0.0") + " m, la profondeur d'un point de l'arène : elle voilerait une zone");
            if (!(fin > debut)) fautes.Add("la brume finit à " + fin.ToString("0.0") + " m, avant son début à " + debut.ToString("0.0") + " m");
            return fautes;
        }

        // Ce que le champ doit couvrir, dans le plan (x, z) : tout point à portée de la fin de la brume d'une place de la caméra,
        // le héros à chaque coin du sol. Un point vu avant la fin de la brume est à une distance de la caméra au plus égale à
        // cette fin fois la diagonale de la vue (sa profondeur, et ses écarts horizontal et vertical à l'axe).
        public static Rect ARecouvrir(Bounds sol, float hauteurDuHeros, Vector3 ecart, float fin, float champDeVision, float format)
        {
            float tanV = Mathf.Tan(champDeVision * Mathf.Deg2Rad / 2);
            float tanH = tanV * format;
            float portee = fin * Mathf.Sqrt(1 + tanV * tanV + tanH * tanH);
            var places = PlacesDuHeros(sol, hauteurDuHeros).Select(h => h + ecart).ToList();
            return Rect.MinMaxRect(places.Min(c => c.x) - portee, places.Min(c => c.z) - portee, places.Max(c => c.x) + portee, places.Max(c => c.z) + portee);
        }

        public static List<string> FautesDuChamp(Bounds champ, Bounds sol, Rect aRecouvrir, int collisionneurs)
        {
            var fautes = new List<string>();
            if (collisionneurs != 0) fautes.Add("le champ a " + collisionneurs + " collisionneur(s) : il toucherait au jeu");
            float sous = sol.max.y - champ.max.y;
            if (!(sous > 0)) fautes.Add("le champ n'est pas sous le sol : il le couvrirait");
            else if (sous > ECART_MAX_SOUS_LE_SOL) fautes.Add("le champ est " + sous.ToString("0.00") + " m sous le sol : il ne le continue plus à l'œil");
            if (champ.min.x > aRecouvrir.xMin || champ.min.z > aRecouvrir.yMin || champ.max.x < aRecouvrir.xMax || champ.max.z < aRecouvrir.yMax)
                fautes.Add("le champ va de (" + champ.min.x.ToString("0") + ", " + champ.min.z.ToString("0") + ") à (" + champ.max.x.ToString("0") + ", " + champ.max.z.ToString("0")
                    + ") : il ne couvre pas ce que la caméra voit avant la fin de la brume, de (" + aRecouvrir.xMin.ToString("0") + ", " + aRecouvrir.yMin.ToString("0")
                    + ") à (" + aRecouvrir.xMax.ToString("0") + ", " + aRecouvrir.yMax.ToString("0") + ")");
            return fautes;
        }

        public static List<string> FautesDuFond(CameraClearFlags effacement, Color fond, Color brume, float planLointain, float fin)
        {
            var fautes = new List<string>();
            if (effacement != CameraClearFlags.SolidColor) fautes.Add("la caméra n'efface pas d'un fond uni (" + effacement + ")");
            if (Mathf.Abs(fond.r - brume.r) > TOLERANCE_DE_COULEUR || Mathf.Abs(fond.g - brume.g) > TOLERANCE_DE_COULEUR || Mathf.Abs(fond.b - brume.b) > TOLERANCE_DE_COULEUR)
                fautes.Add("le fond de la caméra " + fond + " n'est pas la couleur de la brume " + brume + " : le bord du lointain se verrait");
            if (!(planLointain > fin)) fautes.Add("le plan lointain de la caméra (" + planLointain + " m) n'est pas au-delà de la fin de la brume (" + fin + " m)");
            return fautes;
        }

        [Test]
        public void LaBrumeCommenceAuDelaDeLArene()
        {
            var l = LireLaScene();
            float profondeur = ProfondeurMaximale(l.arene, l.sol, l.hauteurDuHeros, l.ecart, l.avant);
            TestContext.WriteLine("profondeur maximale de l'arène : " + profondeur.ToString("0.00") + " m ; brume de " + l.debut + " à " + l.fin + " m");
            Assert.That(profondeur, Is.GreaterThan(0), "l'arène n'est pas devant la caméra : le contrôle ne prouve rien");
            var fautes = FautesDeLaBrume(l.brumeAllumee, l.mode, l.debut, l.fin, profondeur);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

            // Le contrôle sait échouer : une brume qui commence à 20 m voilerait l'arène.
            var forgee = FautesDeLaBrume(true, FogMode.Linear, 20, l.fin, profondeur);
            Assert.That(forgee, Has.Count.EqualTo(1).And.Some.Contains("voilerait une zone"), string.Join("\n", forgee));
            Assert.That(FautesDeLaBrume(false, FogMode.Exponential, l.debut, l.fin, profondeur), Has.Count.EqualTo(2), "une brume éteinte ou exponentielle n'est pas vue");
        }

        [Test]
        public void LeChampDeNeigeContinueLeSolSansToucherAuJeu()
        {
            // La lecture ne trouve le champ qu'à la racine de la scène, et son nom n'est pas celui d'un bord : il n'est lu ni comme
            // le sol ni comme un bord.
            var l = LireLaScene();
            Assert.That(NOM_DU_CHAMP.StartsWith("Bord"), Is.False);
            Assert.That(l.matiereDuChamp, Is.Not.Null.And.SameAs(l.matiereDuSol), "le champ ne porte pas la matière du sol : la neige ne se continuerait pas");
            var aRecouvrir = ARecouvrir(l.sol, l.hauteurDuHeros, l.ecart, l.fin, l.champDeVision, FORMAT_LE_PLUS_LARGE);
            var fautes = FautesDuChamp(l.champ, l.sol, aRecouvrir, l.collisionneursDuChamp);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

            // Le contrôle sait échouer : un champ de la taille du sol ne couvre pas le lointain, un champ qui a un collisionneur
            // toucherait au jeu, un champ posé sur le sol le couvrirait.
            var petit = new Bounds(new Vector3(l.sol.center.x, l.champ.center.y, l.sol.center.z), new Vector3(l.sol.size.x, 0, l.sol.size.z));
            Assert.That(FautesDuChamp(petit, l.sol, aRecouvrir, 0), Has.Count.EqualTo(1).And.Some.Contains("ne couvre pas"));
            Assert.That(FautesDuChamp(l.champ, l.sol, aRecouvrir, 1), Has.Count.EqualTo(1).And.Some.Contains("collisionneur"));
            var dessus = new Bounds(l.champ.center + Vector3.up, l.champ.size);
            Assert.That(FautesDuChamp(dessus, l.sol, aRecouvrir, 0), Has.Count.EqualTo(1).And.Some.Contains("pas sous le sol"));
        }

        [Test]
        public void LeFondDeLaCameraEstLaCouleurDeLaBrume()
        {
            var l = LireLaScene();
            var fautes = FautesDuFond(l.effacement, l.fond, l.couleurDeLaBrume, l.planLointain, l.fin);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

            // Le contrôle sait échouer : un fond noir, ou un plan lointain avant la fin de la brume, est vu.
            Assert.That(FautesDuFond(l.effacement, Color.black, l.couleurDeLaBrume, l.planLointain, l.fin), Has.Count.EqualTo(1));
            Assert.That(FautesDuFond(l.effacement, l.fond, l.couleurDeLaBrume, l.fin / 2, l.fin), Has.Count.EqualTo(1));
        }
    }
}
