using UnityEditor;
using UnityEngine;

namespace GalacticTactics.EditorTools
{
    /// <summary>
    /// Réglages d'import des modèles 3D exportés de Blender (Assets/Resources/Models) et des textures du terrain
    /// (Assets/Resources/Textures) pour la vue 3D des colonies.
    /// </summary>
    public class Model3DImporter : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Resources/Models/")) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.isReadable = true; // regroupement des décors à l'exécution
            mi.addCollider = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            mi.importNormals = ModelImporterNormals.Import;
            mi.meshCompression = ModelImporterMeshCompression.Off;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Resources/Textures/")) return;
            var ti = (TextureImporter)assetImporter;
            if (assetPath.StartsWith("Assets/Resources/Textures/Batiments/"))
            {
                // Textures cuites des bâtiments : pas de répétition, pleine résolution, données linéaires pour « _b ».
                ti.textureType = TextureImporterType.Default;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 4;
                ti.sRGBTexture = !assetPath.EndsWith("_b.png");
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = false;
                ti.maxTextureSize = 2048;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }
            ti.textureType = TextureImporterType.Default;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 4;
            ti.filterMode = FilterMode.Trilinear;
            ti.sRGBTexture = true;
            ti.maxTextureSize = 512;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
