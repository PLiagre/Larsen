using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Larsen
{
    // La photo d'une scène, prise sans écran sur le PC :
    //   Unity -batchmode -projectPath unity -executeMethod Larsen.Capture.Photographier -larsenCaptures <dossier>
    //         [-larsenScenario G]
    // Sans `-quit` : la capture entre en Play, et c'est elle qui rend la main. Sans `-nographics` : une caméra
    // doit rendre.
    // La première scène du build s'ouvre et entre en Play. Après quelques images, la caméra de la scène est
    // photographiée telle quelle (le plan fixe, `<scène>.png`), puis chaque scénario du groupe G
    // (`ScenarioDeCaptureAttribute`) est joué, une photo chacun (`<scène>--<nom>.png`), avec à côté la part des
    // pixels qui ont changé depuis le plan fixe (`.ecart.txt`). La capture sort alors du Play et ferme l'éditeur :
    // 0 si tout est photographié, 1 si une photo ou un scénario a échoué, 2 si elle n'a pas pu commencer.
    // Une photo se pose avant de se prendre : la caméra rend quelques images dans sa cible, et les écrans
    // d'interface lui sont confiés pendant ce temps (`Poser`). Ce qu'un scénario a posé dans la scène y reste
    // pour sa photo, et pour les scénarios suivants du groupe.
    [InitializeOnLoad]
    public static class Capture
    {
        const string Actif = "Larsen.Capture.Actif";
        const string Dossier = "Larsen.Capture.Dossier";
        const string Scene = "Larsen.Capture.Scene";
        const string Groupe = "Larsen.Capture.Scenario";
        const string Sortie = "Larsen.Capture.Sortie";

        public const int LARGEUR = 1600, HAUTEUR = 900;
        const int IMAGES_D_ATTENTE = 90;
        const int IMAGES_DE_POSE = 3;
        const int DELAI_SCENARIO_S = 60;
        const int SEUIL_PIXEL = 24; // sur 255 : au-delà du bruit d'une ombre qui frémit
        const float ECART_DE_PLAN = 0.05f;
        const int CODE_REFUS = 2;

        // Le dossier de -larsenCaptures, où un scénario peut écrire aussi son relevé.
        public static string DossierDesCaptures => SessionState.GetString(Dossier, ".");

        static int images, derniere = -1;

        // Les scénarios du groupe, joués après le plan fixe : un à la fois, un pas par image.
        static MethodInfo[] scenarios;
        static int scenario = -1;
        static IEnumerator enCours;
        static double debutScenario;
        static Camera cameraScene;
        static string dossierScenarios, nomScene;
        static Color32[] pixelsDuPlan;

        // La photo en train de se poser : ce qu'elle a déplacé pour se prendre, et ce qui suit une fois prise.
        sealed class Pose
        {
            public Camera camera;
            public string quoi, chemin;
            public Action<Color32[]> suite;
            public RenderTexture cible, cibleDAvant;
            public Canvas[] toiles;
            public int images;
        }
        static Pose pose;

        static Capture()
        {
            EditorApplication.update += Tick;
        }

        static string Argument(string nom)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, nom);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        public static void Photographier()
        {
            string dossier = Argument("-larsenCaptures") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../../captures"));
            string scene = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).FirstOrDefault();
            if (scene == null)
            {
                Debug.LogError("CAPTURE : aucune scène au build");
                EditorApplication.Exit(CODE_REFUS);
                return;
            }
            Directory.CreateDirectory(dossier);
            SessionState.SetString(Dossier, dossier);
            SessionState.SetString(Scene, scene);
            SessionState.SetString(Groupe, Argument("-larsenScenario") ?? "");
            SessionState.EraseInt(Sortie);
            SessionState.SetBool(Actif, true);
            images = 0;
            EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        // Quitter l'éditeur en plein Play peut le laisser pendre : la capture sort d'abord du Play, et `Tick`
        // ferme l'éditeur une fois revenu en édition. Le code attend dans SessionState : sortir du Play recharge
        // le domaine.
        static void Terminer(int code)
        {
            SessionState.SetBool(Actif, false);
            scenarios = null;
            pose = null;
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.Exit(code);
                return;
            }
            SessionState.SetInt(Sortie, code);
            EditorApplication.ExitPlaymode();
        }

        // Prépare la photo de ce que voit la caméra, en LARGEUR × HAUTEUR : `Tick` la prend IMAGES_DE_POSE images
        // plus tard, l'écrit en PNG à `chemin`, et donne ses pixels à `suite`.
        // La caméra rend d'ici là dans la cible de la photo : son tout premier rendu peut prêter à une matière la
        // couleur d'une autre, et la taille d'écran que lisent les toiles est celle de la cible de leur caméra.
        // Une toile posée par-dessus l'écran n'appartient à aucune caméra, et une caméra rendue hors de l'écran
        // ne la montrerait pas : chaque toile de ce genre est confiée à la caméra, juste devant son plan proche.
        // Elle ne se redessine qu'à l'image suivante, d'où la pose.
        static void Poser(Camera camera, string quoi, string chemin, Action<Color32[]> suite)
        {
            var cible = new RenderTexture(LARGEUR, HAUTEUR, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cible.Create();
            pose = new Pose
            {
                camera = camera, quoi = quoi, chemin = chemin, suite = suite, cible = cible, cibleDAvant = camera.targetTexture,
                toiles = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                    .Where(t => t.isRootCanvas && t.renderMode == RenderMode.ScreenSpaceOverlay).ToArray(),
                images = IMAGES_DE_POSE,
            };
            camera.targetTexture = cible;
            foreach (var toile in pose.toiles)
            {
                toile.renderMode = RenderMode.ScreenSpaceCamera;
                toile.worldCamera = camera;
                toile.planeDistance = camera.nearClipPlane + ECART_DE_PLAN;
            }
        }

        // Prend la photo posée, rend la caméra et les toiles à l'écran, et rend les pixels de la photo.
        static Color32[] Declencher(Pose p)
        {
            var actifDAvant = RenderTexture.active;
            Texture2D image = null;
            try
            {
                if (p.camera == null) throw new InvalidOperationException("la caméra à photographier n'existe plus");
                RenderPipeline.SubmitRenderRequest(p.camera, new UniversalRenderPipeline.SingleCameraRequest { destination = p.cible });
                RenderTexture.active = p.cible;
                image = new Texture2D(LARGEUR, HAUTEUR, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, LARGEUR, HAUTEUR), 0, 0);
                image.Apply();
                File.WriteAllBytes(p.chemin, image.EncodeToPNG());
                return image.GetPixels32();
            }
            finally
            {
                foreach (var toile in p.toiles)
                {
                    if (toile == null) continue;
                    toile.renderMode = RenderMode.ScreenSpaceOverlay;
                    toile.worldCamera = null;
                }
                if (p.camera != null) p.camera.targetTexture = p.cibleDAvant;
                RenderTexture.active = actifDAvant;
                if (image != null) UnityEngine.Object.DestroyImmediate(image);
                p.cible.Release();
                UnityEngine.Object.DestroyImmediate(p.cible);
            }
        }

        // Tous les scénarios du projet, triés par groupe puis par nom, chacun avec ce qui l'empêche d'être joué
        // (null : il est bien formé).
        public static (MethodInfo methode, ScenarioDeCaptureAttribute marque, string defaut)[] Scenarios()
        {
            var tous = TypeCache.GetMethodsWithAttribute<ScenarioDeCaptureAttribute>()
                .Select(m => (methode: m, marque: m.GetCustomAttribute<ScenarioDeCaptureAttribute>()))
                .OrderBy(x => x.marque.Groupe ?? "", StringComparer.Ordinal).ThenBy(x => x.marque.Nom ?? "", StringComparer.Ordinal)
                .ToArray();
            var vus = new HashSet<string>();
            return tous.Select(x =>
            {
                string defaut = x.marque.Defaut();
                var p = x.methode.GetParameters();
                if (defaut == null && (!x.methode.IsStatic || x.methode.ReturnType != typeof(IEnumerator) || p.Length != 1 || p[0].ParameterType != typeof(Camera)))
                    defaut = "attendu : static IEnumerator " + x.methode.Name + "(Camera camera)";
                if (defaut == null && !vus.Add(x.marque.Groupe + "/" + x.marque.Nom))
                    defaut = "un autre scénario du groupe « " + x.marque.Groupe + " » porte déjà le nom « " + x.marque.Nom + " »";
                return (x.methode, x.marque, defaut);
            }).ToArray();
        }

        // Les scénarios du groupe, dans l'ordre de leur nom ; un scénario mal formé est une erreur, pas un oubli.
        public static MethodInfo[] ScenariosDuGroupe(string groupe)
        {
            if (string.IsNullOrEmpty(groupe)) return new MethodInfo[0];
            var duGroupe = Scenarios().Where(x => x.marque.Groupe == groupe).ToArray();
            foreach (var (methode, _, defaut) in duGroupe)
                if (defaut != null)
                    throw new InvalidOperationException("scénario " + methode.DeclaringType + "." + methode.Name + " : " + defaut);
            return duGroupe.Select(x => x.methode).ToArray();
        }

        // La part des pixels dont une composante a bougé de plus de SEUIL_PIXEL depuis le plan fixe ; 1 si les
        // deux images n'ont pas la même taille, ou si l'une est vide.
        public static double Ecart(Color32[] plan, Color32[] photo)
        {
            if (plan == null || photo == null || plan.Length != photo.Length || plan.Length == 0) return 1;
            int changes = 0;
            for (int i = 0; i < plan.Length; i++)
            {
                Color32 a = plan[i], b = photo[i];
                if (Math.Abs(a.r - b.r) > SEUIL_PIXEL || Math.Abs(a.g - b.g) > SEUIL_PIXEL || Math.Abs(a.b - b.b) > SEUIL_PIXEL)
                    changes++;
            }
            return (double)changes / plan.Length;
        }

        // Un pas par image : le scénario courant avance jusqu'à son prochain `yield return` ; fini, sa caméra est
        // photographiée, et le suivant commence. Le dernier fini, la capture rend la main.
        static void AvancerScenario()
        {
            var m = scenarios[scenario];
            string nom = m.GetCustomAttribute<ScenarioDeCaptureAttribute>().Nom;
            try
            {
                if (enCours == null)
                {
                    enCours = (IEnumerator)m.Invoke(null, new object[] { cameraScene });
                    debutScenario = Time.realtimeSinceStartupAsDouble;
                    if (enCours == null) throw new InvalidOperationException("il a rendu null");
                }
                if (Time.realtimeSinceStartupAsDouble - debutScenario > DELAI_SCENARIO_S)
                    throw new TimeoutException("pas fini en " + DELAI_SCENARIO_S + " s");
                if (enCours.MoveNext())
                {
                    // Un scénario qui change de scène rend la caméra à photographier : celle d'avant n'existe plus.
                    if (enCours.Current is Camera nouvelle && nouvelle != null) cameraScene = nouvelle;
                    return;
                }
                if (cameraScene == null) throw new InvalidOperationException("la caméra à photographier n'existe plus");
                string chemin = Path.Combine(dossierScenarios, nomScene + "--" + nom + ".png");
                Poser(cameraScene, "le scénario « " + nom + " »", chemin, pixels =>
                {
                    // Deux photos de suite ne sont jamais identiques à l'octet (ombres, rendu) : la chaîne lit la
                    // part des pixels qui ont vraiment changé depuis le plan fixe.
                    double ecart = Ecart(pixelsDuPlan, pixels);
                    File.WriteAllText(Path.ChangeExtension(chemin, ".ecart.txt"), ecart.ToString("R", CultureInfo.InvariantCulture));
                    Debug.Log("CAPTURE_SCENARIO_OK " + chemin + " écart " + ecart.ToString("P1", CultureInfo.InvariantCulture));
                    enCours = null;
                    if (++scenario >= scenarios.Length) Terminer(0);
                });
            }
            catch (Exception e)
            {
                Debug.LogError("CAPTURE : le scénario « " + nom + " » a échoué : " + (e is TargetInvocationException t ? t.InnerException : e));
                Terminer(1);
            }
        }

        static void Tick()
        {
            int code = SessionState.GetInt(Sortie, -1);
            if (code >= 0)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                SessionState.EraseInt(Sortie);
                EditorApplication.Exit(code);
                return;
            }
            if (!Application.isPlaying || derniere == Time.frameCount) return;
            if (pose != null)
            {
                derniere = Time.frameCount;
                if (--pose.images > 0) return;
                var prise = pose;
                pose = null;
                try
                {
                    prise.suite(Declencher(prise));
                }
                catch (Exception e)
                {
                    Debug.LogError("CAPTURE : " + prise.quoi + " a échoué : " + e);
                    Terminer(1);
                }
                return;
            }
            if (scenarios != null)
            {
                derniere = Time.frameCount;
                AvancerScenario();
                return;
            }
            if (!SessionState.GetBool(Actif, false)) return;
            derniere = Time.frameCount;
            if (++images < IMAGES_D_ATTENTE) return;
            SessionState.SetBool(Actif, false);
            try
            {
                var camera = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
                if (camera == null)
                {
                    Debug.LogError("CAPTURE : aucune caméra dans la scène");
                    Terminer(1);
                    return;
                }
                string nom = Path.GetFileNameWithoutExtension(SessionState.GetString(Scene, "scene"));
                string dossier = SessionState.GetString(Dossier, ".");
                string chemin = Path.Combine(dossier, nom + ".png");
                Poser(camera, "le plan fixe", chemin, pixels =>
                {
                    pixelsDuPlan = pixels;
                    Debug.Log("CAPTURE_OK " + chemin);
                    string groupe = SessionState.GetString(Groupe, "");
                    var duGroupe = ScenariosDuGroupe(groupe);
                    if (duGroupe.Length == 0)
                    {
                        if (groupe != "") Debug.Log("CAPTURE_SANS_SCENARIO " + groupe);
                        Terminer(0);
                        return;
                    }
                    Debug.Log("CAPTURE_SCENARIOS " + groupe + " : " + duGroupe.Length);
                    cameraScene = camera;
                    dossierScenarios = dossier;
                    nomScene = nom;
                    enCours = null;
                    scenario = 0;
                    scenarios = duGroupe;
                });
            }
            catch (Exception e)
            {
                Debug.LogError("CAPTURE : " + e);
                Terminer(1);
            }
        }
    }
}
