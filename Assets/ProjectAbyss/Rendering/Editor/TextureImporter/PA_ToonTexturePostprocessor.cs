using UnityEditor;
using UnityEngine;

namespace ProjectAbyss.Rendering.Editor
{
    /// <summary>
    /// Enforces Linear data import rules ONLY inside designated TA_Masks and Shared LUT folders.
    /// Never modifies arbitrary project textures outside these paths.
    /// </summary>
    public sealed class PA_ToonTexturePostprocessor : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            string path = assetPath.Replace('\\', '/');
            var importer = (TextureImporter)assetImporter;

            bool isSharedLut = path.Contains("/ProjectAbyss/Rendering/Textures/Shared/") &&
                               (path.EndsWith("Ramp.png") || path.Contains("Ramp"));
            bool isTaMask = path.Contains("/TA_Masks/") && path.EndsWith(".png");

            if (!isSharedLut && !isTaMask)
                return;

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaIsTransparency = false;
            importer.npotScale = TextureImporterNPOTScale.None;

            if (isSharedLut)
            {
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }

            // TA Masks (Region, Face RGBA, Hair Bangs, AnisoShift, AngelRing, StrandWidth)
            bool isRgba = path.Contains("_RGBA");
            bool isAnisoOrRing = path.Contains("AnisoShift") || path.Contains("AngelRing");

            importer.alphaSource = isRgba ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.wrapModeU = isAnisoOrRing ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.wrapModeV = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
            // Keep masks uncompressed during initial verification to preserve exact RGBA channel precision
            importer.textureCompression = TextureImporterCompression.Uncompressed;
        }
    }
}
