using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Colony
{
    public static class Limits
    {
        public const int Triangles = 150000, Renderers = 64, Slots = 16, Materials = 8;
        public const int ColliderTriangles = 20000, ProxyTriangles = 2000;
        public const float SpawnReach = .5f, Radius = .35f, Height = 1.7f;
    }

    public sealed class Report
    {
        public readonly List<Entry> checks = new List<Entry>();
        public readonly Dictionary<string, object> measurements = new Dictionary<string, object>();
        public bool passed => checks.Count > 0 && checks.All(c => c.ok || c.warning);

        public sealed class Entry
        {
            public string name, code, path;
            public object expected, actual;
            public bool ok, warning;
        }

        public void Check(string name, object expected, object actual, bool ok, bool warning = false)
        {
            checks.Add(new Entry { name = name, expected = expected, actual = actual, ok = ok, warning = warning });
        }

        public void Error(string code, string path, object expected, object actual)
        {
            checks.Add(new Entry { name = code + " " + path, code = code, path = path,
                expected = expected, actual = actual });
        }

        public void Equal(string name, object expected, object actual) =>
            Check(name, expected, actual, Equals(expected, actual));

        public void Bounds(string name, double expected, double actual) =>
            Check(name + " (±0.02 m)", expected, actual, Math.Abs((decimal)actual - (decimal)expected) <= 0.02m);

        public void Spawn(string id, double? floorDistance, bool clear)
        {
            Check(id + " walkable floor distance ≤", Limits.SpawnReach, floorDistance,
                floorDistance >= 0 && floorDistance <= Limits.SpawnReach);
            Equal(id + " capsule clear", true, clear);
        }

        public void Respawn(double lowestFloor, double y) =>
            Check("respawnHeightY <", lowestFloor - 5, y, y < lowestFloor - 5);

        public void Budget(Counts actual, Counts expected = null)
        {
            void Count(string name, long limit, long value, long? target, bool relative = false)
            {
                Check(name + " budget ≤", limit, value, value >= 0 && value <= limit);
                if (target.HasValue)
                    Check(name + (relative ? " ±1%" : ""), target.Value, value,
                        Math.Abs((decimal)value - target.Value) <= (relative ? target.Value / 100m : 0));
            }
            Count("triangles", Limits.Triangles, actual.triangles, expected?.triangles, true);
            Count("renderers", Limits.Renderers, actual.renderers, expected?.renderers);
            Count("materialSlots", Limits.Slots, actual.materialSlots, expected?.materialSlots);
            Count("materials", Limits.Materials, actual.materials ?? -1, expected?.materials);
            Count("colliderTriangles", Limits.ColliderTriangles, actual.colliderTriangles, expected?.colliderTriangles);
        }

        public string Json() => JsonConvert.SerializeObject(this, Formatting.Indented);
    }

    public sealed class Counts
    {
        [JsonProperty("triangleCount")] public long triangles;
        [JsonProperty("rendererCount")] public long renderers;
        public long materialSlots, colliderTriangles;
        public long? materials;
    }
}
