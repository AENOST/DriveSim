// Import settings for the people under Assets/ThirdParty/Mint/.../People. ThirdPartyModelImport sets every third-party
// model up as a still object; these have a skeleton, which PedestrianFigure moves joint by joint in code. So the skin and
// the joints must come through as they are: a generic rig, no avatar, and the joints left in the scene.
using UnityEditor;

namespace DriveSim.EditorTools
{
    sealed class PeopleModelImport : AssetPostprocessor
    {
        public override int GetPostprocessOrder() { return 10; }   // after ThirdPartyModelImport

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/ThirdParty/") || !assetPath.Contains("/People/")) return;
            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            importer.optimizeGameObjects = false;
            importer.importAnimation = false;
            importer.isReadable = false;
            importer.importBlendShapes = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;   // PedestrianFigure makes them, one per set of clothes
        }
    }
}
