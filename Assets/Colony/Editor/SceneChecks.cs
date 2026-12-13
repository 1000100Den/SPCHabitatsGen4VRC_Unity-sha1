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
            string name = (string)spec["id"];
            Collider collider;
            if ((string)spec["type"] == "mesh")
            {
                var t = One(name);
                if (!t) return;
                var mesh = t.GetComponent<MeshFilter>();
                if (!mesh || !mesh.sharedMesh) throw new InvalidOperationException("Missing proxy mesh " + name);
                foreach (var renderer in t.GetComponentsInChildren<Renderer>(true))
                    Object.DestroyImmediate(renderer);
                var proxy = t.gameObject.AddComponent<MeshCollider>();
                Golden.Compare(report, name, spec["position"].ToObject<double[]>(), Values(t.position));
                proxy.convex = false;
                proxy.sharedMesh = mesh.sharedMesh;
                collider = proxy;
            }
            else
            {
                var t = Child(name);
                t.SetPositionAndRotation(V(spec["center"]), Rotation(spec));
                var box = t.gameObject.AddComponent<BoxCollider>();
                box.size = V(spec["size"]);
                collider = box;
            }
            if ((bool?)spec["walkable"] == true) floors.Add(collider);
        }

        // Radial gravity is not implemented, so walking is limited to the
        // bottom sector. Invisible walls cross the deck at +/-15 degrees.
        void AddBarriers()
        {
            double tube = -(double)data["bounds"]["min"][1];
            double radius = (double)data["bounds"]["max"][0] - tube;
            foreach (double sign in new[] { -1d, 1d })
            {
                double angle = sign * 15 * Math.PI / 180;
                var deck = new Vector3((float)(radius * Math.Sin(angle)),
                    (float)(radius * (1 - Math.Cos(angle))), 0);
                var inward = new Vector3((float)-Math.Sin(angle), (float)Math.Cos(angle), 0);
                var t = Child(sign < 0 ? "COL_BARRIER_L" : "COL_BARRIER_R");
                t.SetPositionAndRotation(deck + inward * 5, Quaternion.Euler(0, 0, (float)(angle * 180 / Math.PI)));
                var box = t.gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(1, 10, (float)(2 * tube));
            }
            report.measurements["walkableHalfAngleDeg"] = 15;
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
            report.Respawn(floors.Min(c => c.bounds.min.y), (float)Sidecar.RespawnHeight(data));
            foreach (var spawn in spawns)
            {
                var p = spawn.position;
                report.Spawn(spawn.name, FloorDistance(p), !Physics.CheckCapsule(
                    p + Vector3.up * Radius, p + Vector3.up * (Height - Radius),
                    Radius, Physics.AllLayers, QueryTriggerInteraction.Ignore));
            }
            // Zone pivots describe the ring, not rectangular walkable areas.
            foreach (var col in root.GetComponentsInChildren<MeshCollider>(true))
                if (!col.convex)
                    report.Equal(col.name + " static concave mesh", true,
                        col.gameObject.isStatic && !col.attachedRigidbody);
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
            var requested = Sidecar.SpawnOrder;
            int index = Array.FindIndex(order.enumNames, n => string.Equals(n, requested, StringComparison.OrdinalIgnoreCase));
            if (index < 0) throw new InvalidOperationException("Unsupported spawn order: " + requested);
            order.enumValueIndex = index;
            report.measurements["spawnOrder"] = order.enumNames[index];
            float y = (float)Sidecar.RespawnHeight(data);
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
