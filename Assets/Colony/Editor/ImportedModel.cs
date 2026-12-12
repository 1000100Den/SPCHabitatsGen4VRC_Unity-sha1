using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Colony
{
    internal sealed partial class ImportedModel
    {
        readonly GameObject root;
        readonly JObject data;
        readonly Report report;
        readonly ILookup<string, Transform> nodes;
        readonly HashSet<Collider> floors = new HashSet<Collider>();

        public ImportedModel(GameObject root, JObject data, Report report)
        {
            this.root = root;
            this.data = data;
            this.report = report;
            nodes = root.GetComponentsInChildren<Transform>(true).ToLookup(t => t.name);
        }

        static Vector3 V(JToken a) => new Vector3((float)a[0], (float)a[1], (float)a[2]);
        static double[] Values(Vector3 v) => new double[] { v.x, v.y, v.z };

        Transform One(string name)
        {
            var matches = nodes[name];
            report.Equal(name + " occurrences", 1, matches.Count());
            return matches.FirstOrDefault();
        }

        void Identity(Transform t)
        {
            if (!t) return;
            for (int i = 0; i < 3; i++)
            {
                report.Equal(t.name + " rotation." + "xyz"[i], 0f, t.eulerAngles[i]);
                report.Equal(t.name + " scale." + "xyz"[i], 1f, t.lossyScale[i]);
                report.Equal(t.name + " origin." + "xyz"[i], 0f, t.position[i]);
            }
        }

        static bool Proxy(Renderer r) => r.GetComponentsInParent<Transform>(true)
            .Any(t => t.name.StartsWith("COL_", StringComparison.Ordinal));

        public void Measure(bool golden)
        {
            Identity(root.transform);
            Identity(One("COLONY_ROOT"));
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (!t.localScale.Equals(Vector3.one))
                    report.Check(t.name + " local scale", Values(Vector3.one), Values(t.localScale), false);

            var visible = root.GetComponentsInChildren<Renderer>(true).Where(r => !Proxy(r)).ToArray();
            if (visible.Length == 0) throw new InvalidOperationException("Missing render geometry");
            var bounds = visible[0].bounds;
            foreach (var r in visible) bounds.Encapsulate(r.bounds);
            if (data != null)
            {
                Golden.Compare(report, "bounds.min", data["bounds"]["min"].ToObject<double[]>(), Values(bounds.min));
                Golden.Compare(report, "bounds.max", data["bounds"]["max"].ToObject<double[]>(), Values(bounds.max));
            }
            if (golden)
            {
                Golden.Compare(report, "golden min", Golden.Min, Values(bounds.min));
                Golden.Compare(report, "golden max", Golden.Max, Values(bounds.max));
                foreach (var pair in Golden.Points)
                {
                    var t = One(pair.Key);
                    if (!t) continue;
                    if (pair.Key.StartsWith("MOD_"))
                    {
                        var mesh = t.GetComponent<Renderer>();
                        if (!mesh) throw new InvalidOperationException(pair.Key);
                        Golden.Compare(report, pair.Key, pair.Value, Values(mesh.bounds.center));
                        Golden.Compare(report, pair.Key + " size", pair.Key == "MOD_golden-cube"
                            ? new double[] { 1, 1, 1 } : new double[] { .2, .5, 1 }, Values(mesh.bounds.size));
                    }
                    else Golden.Compare(report, pair.Key, pair.Value, Values(t.position));
                }
                return;
            }
            foreach (var m in data["modules"])
            {
                var t = One((string)m["objectName"]);
                if (t) Golden.Compare(report, t.name, m["pivot"].ToObject<double[]>(), Values(t.position));
            }
            foreach (var z in data["zones"]) One("ZONE_" + z["id"]);
            foreach (var s in data["spawns"])
            {
                var t = One((string)s["emptyName"]);
                if (t) Golden.Compare(report, t.name, s["position"].ToObject<double[]>(), Values(t.position));
            }
        }

        public void Configure()
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = 0;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic |
                    StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            }
            var expectedProxies = new HashSet<string>(data["colliders"]
                .Where(c => (string)c["kind"] == "mesh").Select(c => (string)c["objectName"]));
            foreach (var group in nodes)
                if (group.Key.StartsWith("COL_", StringComparison.Ordinal) && !expectedProxies.Contains(group.Key))
                    report.Check("Orphan proxy", "declared mesh", group.Key, false);
            foreach (var c in data["colliders"]) AddCollider(c);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (Proxy(r)) report.Check("Visible collider proxy", "none", r.name, false);

            var spawns = data["spawns"].Select(s => {
                var t = nodes[(string)s["emptyName"]].Single();
                t.SetPositionAndRotation(V(s["position"]), Quaternion.Euler(0, (float)s["yawDeg"], 0));
                return t;
            }).ToArray();
            foreach (var l in data["lights"])
            {
                // Retain the semantic point for lookup without enabling lighting.
                var point = Child("LIGHT_" + l["id"]);
                point.position = V(l["position"]);
            }
            Physics.SyncTransforms();
            AuditPhysics(spawns);
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            AuditSurfaces(renderers);
            if (!report.passed) return;
            SetDescriptor(spawns);
            if (!report.passed) return;
            MapSurfaces(renderers);
        }

        Transform Child(string name)
        {
            if (nodes.Contains(name)) throw new InvalidOperationException("Duplicate node: " + name);
            var child = new GameObject(name);
            child.transform.SetParent(root.transform, false);
            GameObjectUtility.SetStaticEditorFlags(child, StaticEditorFlags.BatchingStatic);
            return child.transform;
        }

        static long Triangles(Mesh mesh)
        {
            long count = 0;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                if (mesh.GetTopology(i) != MeshTopology.Triangles) throw new InvalidOperationException(mesh.name);
                count += mesh.GetIndexCount(i) / 3;
            }
            return count;
        }

        void AuditSurfaces(Renderer[] renderers)
        {
            var counts = new Counts { renderers = renderers.Length };
            var surfaces = data["materials"].ToDictionary(m => (string)m["name"]);
            var used = new HashSet<string>();
            foreach (var r in renderers)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                counts.triangles += Triangles(mesh);
                counts.materialSlots += r.sharedMaterials.Length;
                report.Equal(r.name + " slots", mesh.subMeshCount, r.sharedMaterials.Length);
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !surfaces.ContainsKey(m.name))
                        report.Check(r.name, "known material", m ? m.name : "missing", false);
                    else used.Add(m.name);
                }
            }
            counts.materials = used.Count;
            foreach (var m in root.GetComponentsInChildren<MeshCollider>(true))
            {
                var n = Triangles(m.sharedMesh);
                counts.colliderTriangles += n;
                report.Check(m.name + " proxy triangles ≤", Limits.ProxyTriangles, n, n <= Limits.ProxyTriangles);
            }
            report.Budget(counts, data["expected"].ToObject<Counts>());
            report.measurements["drawCallsEstimate"] = counts.renderers * counts.materialSlots;
            foreach (string name in surfaces.Keys)
                report.Equal(name + " referenced", true, used.Contains(name));
        }

        void MapSurfaces(Renderer[] renderers)
        {
            var surfaces = data["materials"].ToDictionary(m => (string)m["name"]);
            var sky = ColonySceneBuilder.Load<Material>("Stars.mat");
            if (!sky.shader || !sky.shader.isSupported || !sky.shader.name.StartsWith("Skybox/"))
                throw new InvalidOperationException("Stars.mat must use a supported skybox shader");
            var shader = Shader.Find("Particles/Standard Unlit");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Missing Standard Unlit shader");
            var mapped = new Dictionary<string, Material>();
            var textures = new HashSet<Texture>();
            foreach (string name in surfaces.Keys)
            {
                var spec = surfaces[name];
                var color = spec["baseColor"];
                var mat = new Material(shader) { name = name };
                mat.color = new Color((float)color[0], (float)color[1], (float)color[2], (float)color[3]).gamma;
                mat.SetInt("_Cull", (int)((bool)spec["doubleSided"] ? CullMode.Off : CullMode.Back));
                foreach (var entry in spec["textures"])
                {
                    string path = entry.Type == JTokenType.String ? (string)entry : (string)entry["file"];
                    if (mat.mainTexture != null || path == null || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Expected one external base colour PNG: " + name);
                    mat.mainTexture = ColonySceneBuilder.Load<Texture2D>(path);
                    textures.Add(mat.mainTexture);
                }
                if (mat.mainTexture && (mat.mainTexture.width > 2048 || mat.mainTexture.height > 2048))
                    throw new InvalidOperationException("Texture exceeds PC limit: " + name);
                mapped.Add(name, mat);
            }
            if (!AssetDatabase.IsValidFolder("Assets/Colony/Generated"))
                AssetDatabase.CreateFolder("Assets/Colony", "Generated");
            foreach (var mat in mapped.Values)
            {
                string path = AssetDatabase.GenerateUniqueAssetPath("Assets/Colony/Generated/" + mat.name + ".mat");
                AssetDatabase.CreateAsset(mat, path);
                if (!AssetDatabase.Contains(mat)) throw new InvalidOperationException("Material creation failed: " + path);
            }
            foreach (var r in renderers)
                r.sharedMaterials = r.sharedMaterials.Select(m => mapped[m.name]).ToArray();
            RenderSettings.skybox = sky;
            foreach (string key in RenderSettings.skybox.GetTexturePropertyNames())
                if (RenderSettings.skybox.GetTexture(key)) textures.Add(RenderSettings.skybox.GetTexture(key));
            report.measurements["textureBytesEstimate"] = textures.Sum(t => Profiler.GetRuntimeMemorySizeLong(t));
        }
    }
}
