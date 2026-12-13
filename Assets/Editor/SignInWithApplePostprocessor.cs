#if UNITY_IOS
using AppleAuth.Editor;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace GalacticTactics.EditorTools
{
    /// <summary>
    /// Après une compilation iOS : ajoute la capacité « Sign in with Apple » au projet Xcode
    /// (fichier d'autorisations + AuthenticationServices.framework) et déclare le français comme langue de l'app.
    /// </summary>
    public static class SignInWithApplePostprocessor
    {
        [PostProcessBuild(1)]
        public static void OnPostProcessBuild(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS) return;
            var projectPath = PBXProject.GetPBXProjectPath(path);
            var project = new PBXProject();
            project.ReadFromString(System.IO.File.ReadAllText(projectPath));
            var manager = new ProjectCapabilityManager(projectPath, "Entitlements.entitlements", null, project.GetUnityMainTargetGuid());
            manager.AddSignInWithAppleWithCompatibility();
            manager.WriteToFile();

            // Langue de l'app : français, pour que le bouton natif affiche « Se connecter avec Apple ».
            var plistPath = System.IO.Path.Combine(path, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            plist.root.SetString("CFBundleDevelopmentRegion", "fr");
            var langs = plist.root.CreateArray("CFBundleLocalizations");
            langs.AddString("fr");
            plist.WriteToFile(plistPath);
        }
    }
}
#endif
