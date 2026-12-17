using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace GalacticTactics.EditorTools
{
    /// <summary>
    /// Avant chaque build, recopie le numéro de build iOS (Player Settings) dans Resources : le jeu ne peut pas le lire
    /// lui-même, et l'accueil l'affiche (UIKit.VersionText).
    /// </summary>
    public class BuildNumberStamp : IPreprocessBuildWithReport
    {
        const string FilePath = "Assets/Resources/build_number.txt";
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            string number = PlayerSettings.iOS.buildNumber;
            if (File.Exists(FilePath) && File.ReadAllText(FilePath) == number) return;
            File.WriteAllText(FilePath, number);
            AssetDatabase.ImportAsset(FilePath, ImportAssetOptions.ForceSynchronousImport);
        }
    }
}
