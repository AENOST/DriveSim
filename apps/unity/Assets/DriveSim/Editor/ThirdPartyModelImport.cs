// Import settings for the CC0 models under Assets/ThirdParty (ADR-0015). TownDressing merges them
// into one mesh per colour near the camera (TownDressing.Models.cs), so the meshes must stay readable in a player build. Set here,
// on every import, rather than trusted to hand-written .meta files.
using UnityEditor;
using UnityEngine;

namespace DriveSim.EditorTools
{
    sealed class ThirdPartyModelImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/ThirdParty/")) return;
            var importer = (ModelImporter)assetImporter;
            // Vehicles are drawn as they are, never merged: a readable copy of each would only take memory.
            importer.isReadable = !assetPath.Contains("/Vehicles/");
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        }

        /// <summary>The house pictures (SwedishHouse.cs): *_n files are normal maps, and all of them get mipmaps and
        /// smooth filtering, or tiled walls shimmer from a moving car.</summary>
        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/DriveSim/")) return;
            if (assetPath.Contains("/Ground/"))   // roads, paving, grass (ground_textures.py). In a relief the alpha is a number, not see-through
            {
                var g = (TextureImporter)assetImporter; bool relief = assetPath.EndsWith("_relief.png");
                g.mipmapEnabled = true; g.filterMode = FilterMode.Trilinear; g.anisoLevel = 8; g.maxTextureSize = 1024; g.alphaIsTransparency = false;
                g.sRGBTexture = !relief; g.alphaSource = relief ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                g.textureCompression = relief ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
                return;
            }
            if (!assetPath.Contains("/Houses/")) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureShape = TextureImporterShape.Texture2D;
            if (assetPath.EndsWith("_n.jpg")) importer.textureType = TextureImporterType.NormalMap;
            importer.mipmapEnabled = true;
            if (assetPath.EndsWith(".png"))   // cut-out leaves and bikes: keep as much of them in the small mipmaps, or trees go bald with distance
            {
                importer.alphaIsTransparency = false;   // the colour already runs on under the see-through part (tree_textures.py, street_textures.py)
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipMapsPreserveCoverage = true;
                importer.alphaTestReferenceValue = 0.4f;
            }
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.maxTextureSize = 1024;
        }
    }
}
