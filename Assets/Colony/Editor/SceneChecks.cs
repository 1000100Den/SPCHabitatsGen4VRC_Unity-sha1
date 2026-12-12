using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using static Colony.Limits;
using Object = UnityEngine.Object;

namespace Colony
{
    internal sealed partial class ImportedModel
    {
        void AddCollider(JToken spec)
        {
            string name = "COL_" + spec["id"];
            Collider collider;
            if ((string)spec["kind"] == "mesh")
            {
                var t = One(name);
                if (!t) return;
                var mesh = t.GetComponent<MeshFilter>();
                if (!mesh || !mesh.sharedMesh) throw new InvalidOperationException("Missing proxy mesh " + name);
                foreach (var renderer in t.GetComponentsInChildren<Renderer>(true))
                    Object.DestroyImmediate(renderer);
                var proxy = t.gameObject.AddComponent<MeshCollider>();
                proxy.convex = (bool)spec["convex"];
                proxy.sharedMesh = mesh.sharedMesh;
                collider = proxy;
            }
            else
            {
                var t = Child(name);
                t.position = V(spec["center"]);
                if (spec["rotationEulerDeg"] != null) t.eulerAngles = V(spec["rotationEulerDeg"]);
                switch ((string)spec["kind"])
                {
                    case "box":
                        var box = t.gameObject.AddComponent<BoxCollider>();
                        box.size = V(spec["size"]);
                        collider = box;
                        break;
                    case "sphere":
                        var sphere = t.gameObject.AddComponent<SphereCollider>();
                        sphere.radius = (float)spec["radius"];
                        collider = sphere;
                        break;
                    case "capsule":
                        var capsule = t.gameObject.AddComponent<CapsuleCollider>();
                        capsule.direction = "XYZ".IndexOf(((string)spec["axis"]).ToUpperInvariant(), StringComparison.Ordinal);
                        capsule.radius = (float)spec["radius"];
                        capsule.height = (float)spec["height"];
                        collider = capsule;
                        break;
                    default: throw new InvalidOperationException(name);
                }
            }
            if ((bool)spec["walkable"]) floors.Add(collider);
        }

        double? FloorDistance(Vector3 origin)
        {
            if (Physics.Raycast(origin, Vector3.down, out var hit, SpawnReach,
                Physics.AllLayers, QueryTriggerInteraction.Ignore) && floors.Contains(hit.collider))
                return hit.distance;
            return null;
        }

        void AuditPhysics(Transform[] spawns)
        {
            if (floors.Count == 0) throw new InvalidOperationException("No walkable collider");
            report.Respawn(floors.Min(c => c.bounds.min.y), (float)data["worldHints"]["respawnHeightY"]);
            foreach (var spawn in spawns)
            {
                var p = spawn.position;
                report.Spawn(spawn.name, FloorDistance(p), !Physics.CheckCapsule(
                    p + Vector3.up * Radius, p + Vector3.up * (Height - Radius),
                    Radius, Physics.AllLayers, QueryTriggerInteraction.Ignore));
            }
            foreach (var zone in data["zones"])
            {
                var min = V(zone["bounds"]["min"]);
                var max = V(zone["bounds"]["max"]);
                // Cover each declared floor rectangle at capsule-diameter resolution.
                int nx = Mathf.Max(1, Mathf.CeilToInt((max.x - min.x) / (2 * Radius)));
                int nz = Mathf.Max(1, Mathf.CeilToInt((max.z - min.z) / (2 * Radius)));
                long hits = 0;
                for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    var p = new Vector3(Mathf.Lerp(min.x, max.x, (i + .5f) / nx), min.y + .1f,
                        Mathf.Lerp(min.z, max.z, (j + .5f) / nz));
                    if (FloorDistance(p).HasValue) hits++;
                }
                long total = (long)nx * nz;
                report.Equal(zone["id"] + " walkable samples", total, hits);
                report.measurements[zone["id"] + " coverage %"] = 100d * hits / total;
            }
            foreach (var obj in root.scene.GetRootGameObjects())
            {
                foreach (var col in obj.GetComponentsInChildren<MeshCollider>(true))
                    if (!col.convex)
                        report.Equal(col.name + " static concave mesh", true,
                            col.gameObject.isStatic && !col.attachedRigidbody);
            }
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                int layer = t.gameObject.layer;
                if (layer != 0 && layer != LayerMask.NameToLayer("Environment") && (layer < 22 || layer > 30))
                    report.Check(t.name + " layer", "Default/Environment/22–30", layer, false);
            }
        }

        void SetDescriptor(Transform[] spawns)
        {
            var type = TypeCache.GetTypesDerivedFrom<MonoBehaviour>()
                .SingleOrDefault(t => t.FullName == "VRC.SDK3.Components.VRCSceneDescriptor" && !t.IsAbstract);
            if (type == null) throw new InvalidOperationException("VRChat Worlds SDK 3.10.x VRCSceneDescriptor missing");

            var descriptorBase = type;
            while (descriptorBase.BaseType != null && descriptorBase.Name != "VRC_SceneDescriptor"
                && descriptorBase.BaseType != typeof(MonoBehaviour))
                descriptorBase = descriptorBase.BaseType;
            if (descriptorBase.Name != "VRC_SceneDescriptor") descriptorBase = type;
            Component[] Find() => root.scene.GetRootGameObjects()
                .SelectMany(o => o.GetComponentsInChildren(descriptorBase, true)).ToArray();
            var existing = Find();
            if (existing.Length > 1)
            {
                report.Equal("SceneDescriptor count", 1, existing.Length);
                return;
            }
            Component descriptor;
            if (existing.Length == 0)
            {
                var go = new GameObject("VRCWorld");
                Undo.RegisterCreatedObjectUndo(go, "Add VRCWorld");
                descriptor = Undo.AddComponent(go, type);
            }
            else descriptor = existing[0];

            var serialized = new SerializedObject(descriptor);
            SerializedProperty Required(string field) => serialized.FindProperty(field)
                ?? throw new InvalidOperationException("SDK field unavailable: " + field);
            var points = Required("spawns");
            points.arraySize = spawns.Length;
            for (int i = 0; i < spawns.Length; i++)
                points.GetArrayElementAtIndex(i).objectReferenceValue = spawns[i];
            var order = Required("spawnOrder");
            var requested = (string)data["worldHints"]["spawnOrder"];
            int index = Array.FindIndex(order.enumNames, n => string.Equals(n, requested, StringComparison.OrdinalIgnoreCase));
            if (index < 0) throw new InvalidOperationException("Unsupported spawn order: " + requested);
            order.enumValueIndex = index;
            float y = (float)data["worldHints"]["respawnHeightY"];
            Required("RespawnHeightY").floatValue = y;
            serialized.ApplyModifiedProperties();
            serialized.Update();
            report.Equal("SceneDescriptor count", 1, Find().Length);
            report.Equal("active descriptor", true, descriptor.gameObject.activeInHierarchy);
            report.Equal("respawnHeightY", y, Required("RespawnHeightY").floatValue);
            report.Equal("spawn order", index, Required("spawnOrder").enumValueIndex);
            points = Required("spawns");
            report.Equal("assigned spawns", spawns.Length, points.arraySize);
            for (int i = 0; i < Math.Min(points.arraySize, spawns.Length); i++)
                report.Equal("spawn " + i, true, points.GetArrayElementAtIndex(i).objectReferenceValue == spawns[i]);
        }
    }
}
