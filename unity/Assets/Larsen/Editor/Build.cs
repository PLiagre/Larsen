using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Larsen
{
    // Le build Windows du jeu (.github/workflows/build-nuit.yml) :
    //   Unity -batchmode -quit -projectPath unity -executeMethod Larsen.Build.Construire -larsenSortie <dossier>
    // Les scènes sont celles de la liste du build, dans son ordre : la première s'ouvre au lancement. Le joueur
    // s'écrit sous `<dossier>/Larsen.exe`. 0 s'il est construit, 1 si le build échoue, 2 sans scène au build.
    public static class Build
    {
        public const string EXECUTABLE = "Larsen.exe";

        static string Argument(string nom)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, nom);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        public static void Construire()
        {
            string sortie = Argument("-larsenSortie") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../../builds/manuel"));
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
            {
                Debug.LogError("BUILD : aucune scène au build");
                EditorApplication.Exit(2);
                return;
            }
            Directory.CreateDirectory(sortie);
            var rapport = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(sortie, EXECUTABLE),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            var s = rapport.summary;
            Debug.Log($"BUILD : {s.result}, {s.totalErrors} erreur(s), {s.totalSize / (1024 * 1024)} Mo, {s.totalTime}");
            EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
