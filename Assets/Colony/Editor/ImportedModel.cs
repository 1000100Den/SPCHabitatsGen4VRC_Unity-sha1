using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UdonSharpEditor;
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
        static Quaternion Rotation(JToken item)
        {
            var q = Sidecar.Rotation(item);
            return new Quaternion(q.x, q.y, q.z, q.w);
        }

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
            var colony = One("COLONY_ROOT");
            Identity(colony);
            // Count FBX nodes before creating JSON boxes or descriptor objects.
            if (colony && data != null)
                report.Equal("objects", (int)data["expected"]["objects"],
                    colony.GetComponentsInChildren<Transform>(true).Length);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (!t.localScale.Equals(Vector3.one))
                    report.Check(t.name + " local scale", Values(Vector3.one), Values(t.localScale), false);

            var visible = root.GetComponentsInChildren<Renderer>(true).Where(r => !Proxy(r)).ToArray();
            if (visible.Length == 0) throw new InvalidOperationException("Missing render geometry");
            var bounds = visible[0].bounds;
            foreach (var r in visible) bounds.Encapsulate(r.bounds);
            if (data != null)
            {
                foreach (var marker in data["markers"])
                {
                    var t = One((string)marker["id"]);
                    if (t) Golden.Compare(report, "sidecar " + t.name, marker["position"].ToObject<double[]>(), Values(t.position));
                }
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
                        Golden.Compare(report, pair.Key + " size", pair.Key == "MOD_CUBE"
                            ? new double[] { 1, 1, 1 } : new double[] { .1, .4, .5 }, Values(mesh.bounds.size));
                    }
                    else Golden.Compare(report, pair.Key, pair.Value, Values(t.position));
                }
                return;
            }
            foreach (var key in new[] { "modules", "zones", "spawns" })
            foreach (var item in data[key])
            {
                var t = One((string)item["id"]);
                if (t) Golden.Compare(report, t.name, item["position"].ToObject<double[]>(), Values(t.position));
            }
        }

        public void Configure(SunAngle angle, bool overrideDistance)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = 0;
                t.gameObject.isStatic = true;
            }
            var expectedProxies = new HashSet<string>(data["colliders"]
                .Where(c => (string)c["type"] == "mesh").Select(c => (string)c["id"]));
            foreach (var group in nodes)
                if (group.Key.StartsWith("COL_", StringComparison.Ordinal) && !expectedProxies.Contains(group.Key))
                    report.Check("Orphan proxy", "declared mesh", group.Key, false);
            foreach (var c in data["colliders"]) AddCollider(c);
            AddSectorTeleport();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (Proxy(r)) report.Check("Visible collider proxy", "none", r.name, false);

            var spawns = data["spawns"].Select(s => {
                var t = nodes[(string)s["id"]].Single();
                t.SetPositionAndRotation(V(s["position"]), Rotation(s));
                return t;
            }).ToArray();
            Physics.SyncTransforms();
            AuditPhysics(spawns);
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            AuditSurfaces(renderers);
            if (!report.passed) return;
            SetDescriptor(spawns);
            if (!report.passed) return;
            MapSurfaces(renderers, angle, overrideDistance);
        }

        Transform Child(string name)
        {
            if (nodes.Contains(name)) throw new InvalidOperationException("Duplicate node: " + name);
            var child = new GameObject(name);
            child.transform.SetParent(root.transform, false);
            child.isStatic = true;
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
            var surfaces = data["materials"].ToDictionary(m => (string)m["id"]);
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
            long largestProxy = 0;
            foreach (var m in root.GetComponentsInChildren<MeshCollider>(true))
            {
                var n = Triangles(m.sharedMesh);
                counts.colliderTriangles += n;
                largestProxy = Math.Max(largestProxy, n);
                report.Check(m.name + " proxy triangles ≤", Limits.ProxyTriangles, n, n <= Limits.ProxyTriangles);
            }
            report.Equal("largestProxy", (long)data["expected"]["largestProxy"], largestProxy);
            report.Budget(counts, data["expected"].ToObject<Counts>());
            report.measurements["drawCallsEstimate"] = counts.renderers * counts.materialSlots;
            foreach (string name in surfaces.Keys)
                report.Equal(name + " referenced", true, used.Contains(name));
        }

        void MapSurfaces(Renderer[] renderers, SunAngle angle, bool overrideDistance)
        {
            var surfaces = data["materials"].ToDictionary(m => (string)m["id"]);
            var sky = ColonySceneBuilder.Load<Material>("Stars.mat");
            if (!sky.shader || !sky.shader.isSupported || !sky.shader.name.StartsWith("Skybox/"))
                throw new InvalidOperationException("Stars.mat must use a supported skybox shader");
            var litNames = new HashSet<string>(surfaces.Keys.Where(key => Sidecar.IsLit(surfaces[key])));
            var mapped = new Dictionary<string, Material>();
            var textures = new HashSet<Texture>();
            foreach (var path in data["textures"])
            {
                var texture = ColonySceneBuilder.Load<Texture2D>((string)path);
                if (texture.width > 2048 || texture.height > 2048)
                    throw new InvalidOperationException("Texture exceeds PC limit: " + path);
                textures.Add(texture);
            }
            foreach (string name in surfaces.Keys)
            {
                var spec = surfaces[name];
                var color = spec["color"];
                bool twoSided = (bool)spec["doubleSided"];
                // Built-in Standard hardcodes back-face culling. Standard Surface exposes _Cull.
                string shaderName = !litNames.Contains(name) ? "Particles/Standard Unlit"
                    : twoSided ? "Particles/Standard Surface" : "Standard";
                var experimental = Sidecar.FindExperimentalShader<Shader>(spec, requested =>
                {
                    var candidate = Shader.Find(requested);
                    return candidate && candidate.isSupported ? candidate : null;
                }, message => Debug.LogWarning(message));
                var shader = experimental ?? Shader.Find(shaderName);
                if (!shader || !shader.isSupported)
                    throw new InvalidOperationException("Missing or unsupported shader: " + shaderName);
                var mat = new Material(shader) { name = name };
                float alpha = Sidecar.Alpha(spec);
                var tint = new Color((float)color[0], (float)color[1], (float)color[2], 1f).gamma;
                tint.a = alpha;
                if (!experimental) mat.color = tint;
                else if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
                if (experimental && experimental.name == Sidecar.RadialShaderName)
                    mat.SetFloat("_Radius", Sidecar.SectorRadius(data));
                if (alpha < 1f)
                {
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                    if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
                    if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    mat.EnableKeyword("_ALPHABLEND_ON");
                    if (mat.HasProperty("_Mode")) mat.SetFloat("_Mode", 3f);
                    mat.SetOverrideTag("RenderType", "Transparent");
                }
                if (mat.HasProperty("_Cull"))
                    mat.SetInt("_Cull", (int)(twoSided ? CullMode.Off : CullMode.Back));
                if (shaderName == "Particles/Standard Surface")
                    mat.SetShaderPassEnabled("GrabPass", false);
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
            {
                var slots = r.sharedMaterials;
                r.sharedMaterials = slots.Select(m => mapped[m.name]).ToArray();
                if (slots.All(m => Sidecar.Alpha(surfaces[m.name]) < 1f))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    continue;
                }
                if (!slots.Any(m => litNames.Contains(m.name) && Sidecar.Alpha(surfaces[m.name]) >= 1f)) continue;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }
            if (litNames.Count > 0)
            {
                var sun = new GameObject("Directional Light").AddComponent<Light>();
                Undo.RegisterCreatedObjectUndo(sun.gameObject, "Create colony sun");
                sun.type = LightType.Directional;
                sun.lightmapBakeType = LightmapBakeType.Realtime;
                sun.shadows = LightShadows.Soft;
                sun.shadowBias = SunSettings.Bias;
                sun.shadowNormalBias = SunSettings.NormalBias;
                sun.shadowNearPlane = SunSettings.NearPlane;
                sun.shadowStrength = SunSettings.Strength;
                sun.shadowResolution = LightShadowResolution.FromQualitySettings;
                var e = SunSettings.Euler(angle);
                sun.transform.rotation = Quaternion.Euler(e.x, e.y, e.z);
                RenderSettings.sun = sun;
                if (!sectorTeleport) throw new InvalidOperationException("Missing SectorTeleport for light rotation");
                sectorTeleport.lightPivot = sun.transform;
                UdonSharpEditorUtility.CopyProxyToUdon(sectorTeleport);
                if (overrideDistance)
                {
                    var distance = sun.gameObject.AddUdonSharpComponent<ColonyShadowDistance>();
                    distance.low = SunSettings.Low;
                    distance.medium = SunSettings.Medium;
                    distance.high = SunSettings.High;
                    distance.mobile = SunSettings.Mobile;
                    UdonSharpEditorUtility.CopyProxyToUdon(distance);
                }
                CheckSun(angle, overrideDistance);
            }
            RenderSettings.skybox = sky;
            foreach (string key in RenderSettings.skybox.GetTexturePropertyNames())
                if (RenderSettings.skybox.GetTexture(key)) textures.Add(RenderSettings.skybox.GetTexture(key));
            report.measurements["textureBytesEstimate"] = textures.Sum(t => Profiler.GetRuntimeMemorySizeLong(t));
        }

        void CheckSun(SunAngle angle, bool overrideDistance)
        {
            var sun = RenderSettings.sun;
            var e = SunSettings.Euler(angle);
            report.Equal("Sun pivot", true, sectorTeleport.lightPivot == sun.transform);
            report.Equal("Sun rotation " + angle, true, sun.transform.rotation == Quaternion.Euler(e.x, e.y, e.z));
            report.Equal("Sun bias", SunSettings.Bias, sun.shadowBias);
            report.Equal("Sun normal bias", SunSettings.NormalBias, sun.shadowNormalBias);
            report.Equal("Sun near plane", SunSettings.NearPlane, sun.shadowNearPlane);
            report.Equal("Sun strength", SunSettings.Strength, sun.shadowStrength);
            report.Equal("Sun resolution", LightShadowResolution.FromQualitySettings, sun.shadowResolution);
            var distance = sun.GetComponent<ColonyShadowDistance>();
            var backing = distance ? UdonSharpEditorUtility.GetBackingUdonBehaviour(distance) : null;
            report.Equal("Shadow distance override", overrideDistance, distance != null);
            if (!overrideDistance) return;
            report.Equal("Shadow distance Udon", true, backing && backing.programSource &&
                backing.isActiveAndEnabled && backing.gameObject == sun.gameObject);
            if (!distance) return;
            report.Equal("Shadow distance low", SunSettings.Low, distance.low);
            report.Equal("Shadow distance medium", SunSettings.Medium, distance.medium);
            report.Equal("Shadow distance high", SunSettings.High, distance.high);
            report.Equal("Shadow distance mobile", SunSettings.Mobile, distance.mobile);
        }
    }
}
