using System;
using UnityEditor;

namespace Colony
{
    public sealed class ColonyImportPostprocessor : AssetPostprocessor
    {
        public const string Folder = "Assets/Colony/Imported/";

        public override uint GetVersion() => 1;

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder, StringComparison.Ordinal) ||
                !assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) return;

            var model = (ModelImporter)assetImporter;
            // Candidate only. Freeze with exporter kwargs after golden validation.
            model.globalScale = 1;
            model.useFileScale = true;
            model.bakeAxisConversion = !(assetPath.EndsWith("golden-B.fbx") || assetPath.EndsWith("golden-D.fbx"));
            model.preserveHierarchy = true;
            model.importNormals = ModelImporterNormals.Import;
            model.importTangents = ModelImporterTangents.None;
            model.importLights = model.importCameras = model.importAnimation = false;
            model.importBlendShapes = model.generateSecondaryUV = false;
            model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            model.materialLocation = ModelImporterMaterialLocation.InPrefab;
        }
    }
}
