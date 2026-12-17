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
            else if (name == "diplo_panneau") ti.spriteBorder = new Vector4(64, 64, 64, 64);
            else if (name.StartsWith("diplo_cadre_")) ti.spriteBorder = new Vector4(44, 40, 44, 40);
            else if (name == "diplo_pastille") ti.spriteBorder = new Vector4(21, 21, 21, 21);
            else if (name.StartsWith("diplo_jauge")) ti.spriteBorder = new Vector4(12, 12, 12, 12);
            else if (name.StartsWith("chargement_barre")) ti.spriteBorder = new Vector4(28, 24, 28, 24);
            else ti.spriteBorder = Vector4.zero;

            // Grandes images de la diplomatie : compression haute qualité (ASTC 4x4 sur iPhone), 4 fois moins de mémoire.
            if (name.StartsWith("portrait_") || name == "diplo_fond") ti.textureCompression = TextureImporterCompression.CompressedHQ;
            // Illustrations et cadres de la recherche (71 images) : même compression.
            if (name.StartsWith("tech_") || name.StartsWith("recherche_")) ti.textureCompression = TextureImporterCompression.CompressedHQ;
            // Fond de l'écran de chargement (2340 px de large) : même compression, sans être réduit à 2048.
            if (name == "chargement_fond")
            {
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.maxTextureSize = 4096;
                ti.alphaSource = TextureImporterAlphaSource.None;
            }
            if (name == "diplo_lignes") ti.wrapMode = TextureWrapMode.Repeat; // défile en boucle
        }
    }
}
