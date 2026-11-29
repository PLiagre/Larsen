using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Larsen.Tests
{
    // Ce que la capture et le build demandent au projet pour partir : une scène au build, une caméra dedans, et
    // le pipeline de rendu par lequel la capture photographie.
    public class ProjetTests
    {
        static string[] ScenesDuBuild() => EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();

        [Test]
        public void LeBuildAAuMoinsUneSceneEtChacuneExiste()
        {
            var scenes = ScenesDuBuild();
            Assert.That(scenes, Is.Not.Empty, "aucune scène au build : ni capture ni build ne partent");
            foreach (string chemin in scenes)
                Assert.That(File.Exists(chemin), Is.True, "la scène du build n'existe pas : " + chemin);
        }

        [Test]
        public void LaPremiereSceneDuBuildAUneCamera()
        {
            var scenes = ScenesDuBuild();
            Assert.That(scenes, Is.Not.Empty);
            // Une scène que l'éditeur tient déjà ouverte n'est ni rouverte ni refermée : le test ne touche pas au
            // travail en cours de celui qui le lance.
            bool dejaOuverte = SceneManager.GetSceneByPath(scenes[0]).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(scenes[0]) : EditorSceneManager.OpenScene(scenes[0], OpenSceneMode.Additive);
            try
            {
                var cameras = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Camera>(true)).ToArray();
                Assert.That(cameras, Is.Not.Empty, "aucune caméra dans " + scenes[0] + " : la capture n'a rien à photographier");
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void LeRenduPasseParLePipelineUniversel()
        {
            Assert.That(GraphicsSettings.defaultRenderPipeline, Is.InstanceOf<UniversalRenderPipelineAsset>(),
                "la capture photographie par une requête du pipeline universel");
        }

        [Test]
        public void LeJoueurSAppelleCommeLaChaineLAttend()
        {
            Assert.That(Path.GetFileNameWithoutExtension(Build.EXECUTABLE), Is.EqualTo(PlayerSettings.productName),
                "la chaîne cherche la fenêtre et le processus du jeu par ce nom");
        }
    }
}
