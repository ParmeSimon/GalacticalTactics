using UnityEditor;
using UnityEngine;

namespace GalacticTactics.EditorTools
{
    /// <summary>Build Windows de test (pour vérifier le rendu sans iPhone). Chemin passé par -buildPath.</summary>
    public static class TestBuild
    {
        public static void Windows()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-buildPath");
            string path = i >= 0 ? args[i + 1] : "Builds/Windows/GalacticalTactics.exe";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = path,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            });
            Debug.Log("[TestBuild] " + report.summary.result);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        /// <summary>
        /// Exporte le projet Xcode (iPhone) dans -buildPath. Possible depuis Windows ; la compilation finale
        /// et l'envoi sur l'App Store se font ensuite sur un Mac (ou un service de build en ligne).
        /// </summary>
        public static void IOS()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-buildPath");
            string path = i >= 0 ? args[i + 1] : "Builds/iOS";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = path,
                target = BuildTarget.iOS,
                options = BuildOptions.None,
            });
            Debug.Log("[TestBuild] iOS " + report.summary.result);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
