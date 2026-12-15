using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Colony
{
    public static class ColonySceneBuilder
    {
        const string Folder = ColonyImportPostprocessor.Folder;

        [MenuItem("Colony/Validate golden")]
        public static void Golden() => Run(true);

        [MenuItem("Colony/Build scene")]
        public static void Build() => Run(false);

        internal static void BuildWithLighting(SunAngle angle, bool overrideDistance) =>
            Run(false, angle, overrideDistance);

        static void Run(bool golden, SunAngle angle = SunSettings.DefaultAngle,
            bool overrideDistance = SunSettings.OverrideDistance)
        {
            var report = new Report();
            GameObject root = null;
            Material previousSky = RenderSettings.skybox;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            try
            {
                string stem = Folder + (golden ? "golden" : "colony");
                if (golden)
                {
                    string selected = AssetDatabase.GetAssetPath(Selection.activeObject);
                    if (new[] { "A", "B", "C", "D" }.Any(c => selected == stem + "-" + c + ".fbx"))
                        stem = Path.ChangeExtension(selected, null);
                }
                string fbx = stem + ".fbx";
                string json = stem + ".colony.json";
                JObject data = null;
                if (!golden)
                {
                    data = Sidecar.Parse(File.ReadAllText(json), report);
                    if (data == null) return;
                    report.Equal("scene model", "colony.fbx", (string)data["modelFile"]);
                    if (!report.passed) return;
                    JObject validation = JObject.Parse(File.ReadAllText(Folder + "validation-a.json"));
                    report.measurements["validation-a"] = validation;
                }
                else if (File.Exists(json))
                {
                    data = Sidecar.Parse(File.ReadAllText(json), report);
                    if (data == null) return;
                    report.Equal("golden model", "golden.fbx", (string)data["modelFile"]);
                }

                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(fbx))
                {
                    string hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                    report.measurements["sha256"] = hash;
                    report.measurements["file"] = fbx;
                    if (data != null)
                    {
                        report.Equal("modelFile", (string)data["modelFile"], Path.GetFileName(fbx));
                        report.Equal("SHA256", (string)data["modelSha256"], hash);
                        report.measurements["exporter"] = data["generation"]?["exporter"];
                    }
                }
                if (!report.passed && !golden) return;

                if (!golden && Application.isBatchMode)
                {
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    previousSky = RenderSettings.skybox;
                }
                var scene = SceneManager.GetActiveScene();
                if (!golden && (SceneManager.sceneCount != 1 ||
                    scene.GetRootGameObjects().Any(o => o.GetComponentsInChildren<Transform>(true)
                        .Any(t => t.name == "COLONY_ROOT"))))
                    throw new InvalidOperationException("Use a single scene without a previous generated colony.");

                var importer = AssetImporter.GetAtPath(fbx) as ModelImporter;
                if (!importer) throw new FileNotFoundException(fbx);
                report.measurements["unity"] = Application.unityVersion;
                report.measurements["globalScale"] = importer.globalScale;
                report.measurements["useFileScale"] = importer.useFileScale;
                report.measurements["bakeAxisConversion"] = importer.bakeAxisConversion;
                report.measurements["tangents"] = importer.importTangents.ToString();
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                if (!asset) throw new FileNotFoundException(fbx);
                root = Object.Instantiate(asset);
                root.name = asset.name;
                Undo.RegisterCreatedObjectUndo(root, "Build colony");
                var build = new ImportedModel(root, data, report);
                build.Measure(golden);
                if (golden || !report.passed) return;
                build.Configure(angle, overrideDistance);
                if (!report.passed) return;
                EditorSceneManager.MarkSceneDirty(scene);
                if (Application.isBatchMode)
                {
                    string path = AssetDatabase.GenerateUniqueAssetPath("Assets/Colony/Colony.unity");
                    if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException(path);
                    Debug.Log("Saved " + path);
                }
            }
            catch (Exception ex)
            {
                report.Check("Build", "success", ex.ToString(), false);
            }
            finally
            {
                if (golden || !report.passed)
                {
                    Undo.RevertAllDownToGroup(group);
                    if (root) Object.DestroyImmediate(root);
                    if (RenderSettings.skybox != previousSky) RenderSettings.skybox = previousSky;
                }
                else Undo.CollapseUndoOperations(group);
                ColonyValidationWindow.Publish(report);
                if (Application.isBatchMode) EditorApplication.Exit(report.passed ? 0 : 1);
            }
        }

        internal static T Load<T>(string relative) where T : Object
        {
            if (string.IsNullOrWhiteSpace(relative) || relative.Contains("..") ||
                relative.Contains("\\") || Path.IsPathRooted(relative)) throw new IOException(relative);
            var asset = AssetDatabase.LoadAssetAtPath<T>(Folder + relative);
            if (!asset) throw new FileNotFoundException(relative);
            return asset;
        }
    }
}
