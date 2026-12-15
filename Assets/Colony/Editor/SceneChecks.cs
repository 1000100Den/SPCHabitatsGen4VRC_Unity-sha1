using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UdonSharpEditor;
using UnityEngine;
using static Colony.Limits;
using Object = UnityEngine.Object;

namespace Colony
{
    internal sealed partial class ImportedModel
    {
        SectorTeleport sectorTeleport;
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

        static bool IsCenterStructure(string name) =>
            name == "MOD_HUB" || name == "MOD_REFLECTOR" || name == "MOD_SOLAR_FURNACE" ||
            name == "MOD_SUPPORT" || name.StartsWith("MOD_SPOKE_", StringComparison.Ordinal) ||
            name.StartsWith("MOD_SOLAR_PANEL_", StringComparison.Ordinal);

        void AddSectorTeleport()
        {
            SectorMath.ValidateWidth(SectorMath.Step);
            float radius = SectorMath.Radius((float)data["bounds"]["min"][1],
                (float)data["bounds"]["max"][0]);
            if (!(radius > 0)) throw new InvalidOperationException("Invalid torus radius");

            var pivot = Child("CenterStructurePivot");
            pivot.gameObject.isStatic = false;
            pivot.position = new Vector3(0, radius, 0);
            var spokePivot = Child("SpokePivot");
            spokePivot.gameObject.isStatic = false;
            spokePivot.position = new Vector3(0, radius, 0);
            var buildingPivot = Child("BuildingPivot");
            buildingPivot.gameObject.isStatic = false;
            buildingPivot.position = new Vector3(0, radius, 0);
            foreach (var group in nodes.Where(g =>
                g.Key.StartsWith("MOD_BLOCK", StringComparison.Ordinal) ||
                g.Key.StartsWith("COL_BLOCK", StringComparison.Ordinal) ||
                g.Key.StartsWith("MOD_TERRAIN", StringComparison.Ordinal) ||
                g.Key.StartsWith("COL_TERRAIN", StringComparison.Ordinal)))
            foreach (var module in group)
            {
                module.SetParent(buildingPivot, true);
                foreach (var part in module.GetComponentsInChildren<Transform>(true))
                    part.gameObject.isStatic = false;
            }
            foreach (var group in nodes.Where(g => IsCenterStructure(g.Key)))
            foreach (var module in group)
            {
                if (module.GetComponentInChildren<Collider>(true))
                    throw new InvalidOperationException("Collider in moving structure " + module.name);
                module.SetParent(group.Key.StartsWith("MOD_SPOKE_", StringComparison.Ordinal) ? spokePivot : pivot, true);
                foreach (var part in module.GetComponentsInChildren<Transform>(true))
                    part.gameObject.isStatic = false;
            }

            // One angular trigger covers both boundaries, regardless of deck height.
            var boundary = Child("SectorBoundary");
            boundary.gameObject.isStatic = false;
            var teleport = boundary.gameObject.AddUdonSharpComponent<SectorTeleport>();
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(teleport);
            if (!backing || !backing.programSource)
                throw new InvalidOperationException("Missing SectorTeleport UdonSharp program. See README.");
            teleport.radius = radius;
            teleport.structurePivot = pivot;
            teleport.spokePivot = spokePivot;
            teleport.buildingPivot = buildingPivot;
            sectorTeleport = teleport;
            UdonSharpEditorUtility.CopyProxyToUdon(teleport);
            AddRemotePlayerStation(radius, teleport);
            report.measurements["walkableHalfAngleDeg"] = SectorMath.HalfAngle;
        }

        // RRP template: one PlayerObject per player, each with a station.
        void AddRemotePlayerStation(float radius, SectorTeleport teleport)
        {
            var template = Child("PlayerObjectTemplate");
            template.gameObject.isStatic = false;
            var playerObjectType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("VRC.SDK3.Components.VRCPlayerObject"))
                .FirstOrDefault(t => t != null);
            if (playerObjectType == null)
                throw new InvalidOperationException("VRCPlayerObject component not found in SDK.");
            template.gameObject.AddComponent(playerObjectType);

            var stationObject = new GameObject("Station");
            stationObject.transform.SetParent(template, false);
            var stationType = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return new Type[0]; } })
                .FirstOrDefault(t => t.Name == "VRCStation" && typeof(Component).IsAssignableFrom(t) && !t.IsAbstract);
            if (stationType == null)
                throw new InvalidOperationException("VRCStation component not found in SDK.");
            var station = stationObject.AddComponent(stationType);
            if (station == null)
                throw new InvalidOperationException("Failed to add VRCStation: " + stationType.FullName);
            // Set via SerializedObject so values persist into the scene.
            var serialized = new SerializedObject(station);
            var mobilityProp = serialized.FindProperty("playerMobility")
                ?? serialized.FindProperty("PlayerMobility");
            if (mobilityProp != null && mobilityProp.propertyType == SerializedPropertyType.Enum)
            {
                int mobileIndex = Array.IndexOf(mobilityProp.enumNames, "Mobile");
                if (mobileIndex >= 0) mobilityProp.enumValueIndex = mobileIndex;
            }
            var seatedProp = serialized.FindProperty("seated");
            if (seatedProp != null) seatedProp.boolValue = false;
            var disableExitProp = serialized.FindProperty("disableStationExit");
            if (disableExitProp != null) disableExitProp.boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var mobility = stationType.GetProperty("PlayerMobility");
            if (mobility != null && mobility.GetValue(station)?.ToString() != "Mobile")
                throw new InvalidOperationException(
                    "Station PlayerMobility is " + mobility.GetValue(station) + ", expected Mobile.");

            var remote = template.gameObject.AddUdonSharpComponent<RemotePlayerStation>();
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(remote);
            if (!backing || !backing.programSource)
                throw new InvalidOperationException("Missing RemotePlayerStation UdonSharp program. See README.");
            remote.radius = radius;
            remote.stationTransform = stationObject.transform;
            remote.sectorTeleport = teleport;
            UdonSharpEditorUtility.CopyProxyToUdon(remote);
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
                // Terrain slopes rotate with BuildingPivot, so they are not static.
                if (!col.convex && !col.name.StartsWith("COL_TERRAIN", StringComparison.Ordinal))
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
