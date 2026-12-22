// Import settings for the CC0 models under Assets/ThirdParty (ADR-0015). TownDressing merges them
// into one mesh per colour near the camera (TownDressing.Models.cs), so the meshes must stay readable in a player build. Set here,
// on every import, rather than trusted to hand-written .meta files.
using UnityEditor;

namespace DriveSim.EditorTools
{
    sealed class ThirdPartyModelImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/ThirdParty/")) return;
            var importer = (ModelImporter)assetImporter;
            importer.isReadable = true;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        }
    }
}
