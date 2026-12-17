using UnityEditor;

namespace Wasteland.EditorTools
{
    /// <summary>
    /// Import settings for the Blender models in Assets/Resources/Models: Read/Write on, so ImportedModel can merge
    /// their parts at runtime (merging reads the meshes, which Unity only allows in play mode when this is on).
    /// </summary>
    public class ModelImportSettings : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Models/")) return;
            var importer = (ModelImporter)assetImporter;
            importer.isReadable = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
        }
    }
}
