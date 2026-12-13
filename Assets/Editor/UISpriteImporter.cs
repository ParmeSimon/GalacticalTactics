using System.IO;
using UnityEditor;
using UnityEngine;

namespace GalacticTactics.EditorTools
{
    /// <summary>
    /// Réglages d'import automatiques des visuels d'interface (Assets/Resources/UI) :
    /// sprites sans compression ni mipmaps, avec les bordures de découpe en 9.
    /// </summary>
    public class UISpriteImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Resources/UI/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.spritePixelsPerUnit = 100;

            string name = Path.GetFileNameWithoutExtension(assetPath);
            // Bordures (gauche, bas, droite, haut) en pixels.
            if (name.StartsWith("btn_")) ti.spriteBorder = new Vector4(44, 40, 44, 40);
            else if (name.StartsWith("panel")) ti.spriteBorder = new Vector4(64, 64, 64, 64);
            else ti.spriteBorder = Vector4.zero;
        }
    }
}
