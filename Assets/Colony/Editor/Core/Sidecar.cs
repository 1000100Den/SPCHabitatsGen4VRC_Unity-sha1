using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Colony
{
    public static class SectorParts
    {
        public static bool IsBuilding(string name, bool kalpana) =>
            name.StartsWith("MOD_BLOCK", StringComparison.Ordinal) ||
            name.StartsWith("COL_BLOCK", StringComparison.Ordinal) ||
            name.StartsWith("MOD_TERRAIN", StringComparison.Ordinal) ||
            name.StartsWith("COL_TERRAIN", StringComparison.Ordinal) ||
            name.StartsWith("MOD_TREE_", StringComparison.Ordinal) ||
            name.StartsWith("COL_TREE_", StringComparison.Ordinal) ||
            (kalpana && (name.StartsWith("MOD_GROUND_", StringComparison.Ordinal) ||
                         name.StartsWith("MOD_WATER_", StringComparison.Ordinal) ||
                         name.StartsWith("MOD_BARRIER_", StringComparison.Ordinal) ||
                         name.StartsWith("COL_FLOOR_", StringComparison.Ordinal)));

        public static bool IsCenterStructure(string name, bool kalpana) =>
            (kalpana && (name.StartsWith("INT_CAP_", StringComparison.Ordinal) ||
                         name.StartsWith("EXT_HULL_", StringComparison.Ordinal) ||
                         name.StartsWith("MOD_AXIS_", StringComparison.Ordinal))) ||
            name == "MOD_HUB" || name == "MOD_REFLECTOR" || name == "MOD_SOLAR_FURNACE" ||
            name == "MOD_SUPPORT" || name.StartsWith("MOD_SPOKE_", StringComparison.Ordinal) ||
            name.StartsWith("MOD_SOLAR_PANEL_", StringComparison.Ordinal);
    }

    public static class Sidecar
    {
        public const string SpawnOrder = "Sequential";
        public static double RespawnHeight(JToken root) => (double)root["bounds"]["min"][1] - 10;

        public static bool IsKalpana(JToken root) =>
            (string)(root["habitat"]?["shape"] ?? root["generation"]["parameters"]["shape"]) == "kalpana";

        public static float SectorRadius(JToken root) => IsKalpana(root)
            ? (float)(root["habitat"]?["radius"] ?? root["generation"]["parameters"]["radius"])
            : SectorMath.Radius((float)root["bounds"]["min"][1], (float)root["bounds"]["max"][0]);

        public static float SectorWidthDegrees(JToken root) =>
            (float?)root["habitat"]?["sectorWidthDegrees"] ?? SectorMath.Step;

        public static float Alpha(JToken material) =>
            (float?)material["overrides"]?["alpha"] ?? (material["color"] is JArray c && c.Count > 3 ? (float)c[3] : 1f);

        public const string RadialShaderName = "Colony/RadialLit";

        static string ExperimentalShaderName(string value) => value switch
        {
            "radial" => RadialShaderName,
            "liltoon" => "lilToon",
            "nontoon" => "nontoon",
            _ => null
        };

        // A null result keeps the built-in material path, including glass blending.
        public static T FindExperimentalShader<T>(JToken material, Func<string, T> find,
            Action<string> warn) where T : class
        {
            var name = ExperimentalShaderName((string)material["overrides"]?["shader"]);
            if (name == null || (string)material["id"] == "MAT_GLASS") return null;
            if (name == RadialShaderName && Alpha(material) < 1f)
            {
                warn(material["id"] + ": " + name + " requires opaque alpha, using default material.");
                return null;
            }
            var shader = find(name);
            if (shader == null)
                warn(material["id"] + ": missing or unsupported shader " + name + ", using default material.");
            return shader;
        }

        public static bool IsLit(JToken material)
        {
            var overrides = material["overrides"] as JObject;
            if (overrides?["shader"] != null) return (string)overrides["shader"] == "lit" || ExperimentalShaderName((string)overrides["shader"]) != null;
            return (bool?)overrides?["lit"] ?? ((string)material["shader"] == "lit");
        }

        public static (float x, float y, float z, float w) Rotation(JToken item)
        {
            var q = item["rotation"];
            return ((float)q[0], (float)q[1], (float)q[2], (float)q[3]);
        }

        public static void Version(string value, Report report)
        {
            const string number = "(0|[1-9][0-9]*)";
            const string pre = "(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)";
            var m = Regex.Match(value ?? "", "^" + number + "[.]" + number + "[.]" + number +
                "(?:-" + pre + "(?:[.]" + pre + ")*)?(?:[+][0-9A-Za-z-]+(?:[.][0-9A-Za-z-]+)*)?\\z");
            bool valid = m.Success && m.Groups[1].Value == "0";
            if (!valid) report.Error("unsupported-version", "$.schemaVersion", "0.x.y", value);
            else report.Check("schemaVersion", "0.x.y", value, true);
            if (valid && m.Groups[2].Value != "0" && m.Groups[2].Value != "1" && m.Groups[2].Value != "2" && m.Groups[2].Value != "3")
                report.Check("new minor", "0.3.0", value, false, true);
        }

        public static JObject Parse(string json, Report report)
        {
            try
            {
                using var reader = new JsonTextReader(new System.IO.StringReader(json)) {
                    DateParseHandling = DateParseHandling.None };
                var root = JObject.Load(reader, new JsonLoadSettings {
                    DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new JsonException("Trailing data");
                var check = new Validator(report);
                check.Validate(root);
                return report.passed ? root : null;
            }
            catch (InvalidField) { return null; }
            catch (JsonException e)
            {
                report.Error("invalid-format", "$", "JSON object", e.Message);
                return null;
            }
        }

        sealed class InvalidField : Exception { }

        // Stop at the first structural error so dependent checks cannot cascade.
        sealed class Validator
        {
            readonly Report report;
            public Validator(Report report) => this.report = report;

            void Require(bool valid, string code, JToken token, object expected, object actual = null)
            {
                if (valid) return;
                report.Error(code, "$." + token.Path, expected, actual ?? token);
                throw new InvalidField();
            }

            JToken Field(JToken parent, string key, JTokenType type)
            {
                var value = parent[key];
                if (value == null)
                {
                    report.Error("missing-required", "$." + (parent.Path == "" ? "" : parent.Path + ".") + key,
                        type.ToString(), null);
                    throw new InvalidField();
                }
                Require(value.Type == type || (type == JTokenType.Float && value.Type == JTokenType.Integer),
                    "type-mismatch", value, type.ToString());
                return value;
            }

            void ValidateShader(JToken material, bool isOverride = false)
            {
                var shader = Text(material, "shader");
                if (isOverride && ExperimentalShaderName(shader) != null) return;
                Require(shader == "unlit" || shader == "lit", "invalid-value", material["shader"],
                    isOverride ? "unlit, lit, liltoon, nontoon or radial" : "unlit or lit");
            }

            string Text(JToken o, string key) => (string)Field(o, key, JTokenType.String);
            JToken Obj(JToken o, string key) => Field(o, key, JTokenType.Object);
            JArray Array(JToken o, string key) => (JArray)Field(o, key, JTokenType.Array);
            bool Flag(JToken o, string key) => (bool)Field(o, key, JTokenType.Boolean);

            void Fixed(JToken o, string key, string value, string code = "invalid-value") =>
                Require(Text(o, key) == value, code, o[key], value);

            void Keys(JToken token, params string[] keys)
            {
                var allowed = new HashSet<string>(keys);
                foreach (var p in ((JObject)token).Properties())
                    Require(allowed.Contains(p.Name), "unknown-key", p.Value, keys);
            }

            double Numeric(JToken token, bool positive = false, bool unit = false)
            {
                Require(token.Type == JTokenType.Integer || token.Type == JTokenType.Float,
                    "type-mismatch", token, "number");
                double n = (double)token;
                Require(Math.Abs(n) <= float.MaxValue && (!positive || n > 0) && (!unit || (n >= 0 && n <= 1)),
                    "value-out-of-range", token, unit ? "[0,1]" : positive ? ">0" : "finite");
                return n;
            }

            void Vector(JToken o, string key, int size = 3, bool positive = false, bool unit = false)
            {
                var a = Array(o, key);
                Require(a.Count == size, "type-mismatch", a, size, a.Count);
                foreach (var v in a) Numeric(v, positive, unit);
            }

            void Bounds(JToken box)
            {
                Keys(box, "min", "max");
                Vector(box, "min");
                Vector(box, "max");
                for (int i = 0; i < 3; i++)
                    Require((double)box["min"][i] < (double)box["max"][i], "bounds-inverted",
                        box["min"][i], "< " + box["max"][i]);
            }

            readonly HashSet<string> ids = new HashSet<string>();

            IEnumerable<JToken> Items(JToken root, string key, string prefix, params string[] keys)
            {
                foreach (var item in Array(root, key))
                {
                    Require(item.Type == JTokenType.Object, "type-mismatch", item, "object");
                    if (keys.Length > 0) Keys(item, keys);
                    var id = Text(item, "id");
                    string pattern = "^" + prefix + "_[A-Z0-9_]+\\z";
                    Require(Regex.IsMatch(id, pattern), "invalid-id-format", item["id"], pattern);
                    Require(ids.Add(id), "duplicate-id", item["id"], "unique id");
                    yield return item;
                }
            }

            void Quaternion(JToken item)
            {
                Vector(item, "rotation", 4);
                var q = Rotation(item);
                float norm = q.x*q.x + q.y*q.y + q.z*q.z + q.w*q.w;
                Require(Math.Abs(norm - 1) <= 1e-5f, "invalid-value", item["rotation"], "unit quaternion xyzw");
            }

            void Budget(JToken token, long limit)
            {
                double n = token.Type == JTokenType.Array ? ((JArray)token).Count : Numeric(token);
                Require(n >= 0, "value-out-of-range", token, "≥0");
                Require(n <= limit, "budget-exceeded", token, limit, n);
            }

            public void Validate(JObject root)
            {
                Fixed(root, "schema", "space-colony-boundary");
                Version(Text(root, "schemaVersion"), report);
                if (!report.passed) return;
                Fixed(root, "root", "COLONY_ROOT");
                Fixed(root, "gravityMode", "unity-down", "invalid-enum");
                var file = Text(root, "modelFile");
                bool golden = file == "golden.fbx";
                Require(golden || file == "colony.fbx", "invalid-value", root["modelFile"], "colony.fbx or golden.fbx");
                Require(Regex.IsMatch(Text(root, "modelSha256"), "^[0-9a-f]{64}\\z"),
                    "invalid-format", root["modelSha256"], "64 lowercase hex characters");
                var generation = Obj(root, "generation");
                Keys(generation, "generator", "version", "blenderVersion", "seed", "parameters", "exporter");
                foreach (string key in new[] { "generator", "version", "blenderVersion" })
                    Require(Text(generation, key).Length > 0, "invalid-format", generation[key], "nonempty string");
                Field(generation, "seed", JTokenType.Integer);
                var parameters = Obj(generation, "parameters");
                if (parameters["shape"] != null)
                {
                    var shape = Text(parameters, "shape");
                    Require(shape == "kalpana" || shape == "torus", "unsupported-shape",
                        parameters["shape"], "torus or kalpana");
                    if (shape == "kalpana")
                    {
                        var radius = Field(parameters, "radius", JTokenType.Float);
                        Require((float)Numeric(radius, positive: true) > 0, "value-out-of-range", radius, "positive float");
                    }
                }
                if (root["habitat"] != null)
                {
                    var width = Field(Obj(root, "habitat"), "sectorWidthDegrees", JTokenType.Float);
                    Require(SectorMath.IsValidWidth(Numeric(width)), "invalid-sector-width", width,
                        "360 degrees divided into an even number of sectors");
                }
                else if (parameters["sectorWidthDegrees"] is JToken legacyWidth)
                {
                    // Preserve the 0.2 contract, including rejection of mismatched metadata.
                    Require(Numeric(legacyWidth) == SectorMath.Step, "sector-width-mismatch", legacyWidth, SectorMath.Step);
                }
                Obj(generation, "exporter");
                var bounds = Obj(root, "bounds");
                Bounds(bounds);
                var expected = Obj(root, "expected");
                Keys(expected, "objects", "triangles", "renderers", "slots", "materials", "colliderTriangles", "largestProxy");
                void Count(string key, long limit) => Budget(Field(expected, key, JTokenType.Integer), limit);
                Count("objects", long.MaxValue);
                Count("triangles", Limits.Triangles);
                Count("renderers", Limits.Renderers);
                Count("slots", Limits.Slots);
                Count("materials", Limits.Materials);
                Count("colliderTriangles", Limits.ColliderTriangles);
                Count("largestProxy", Limits.ProxyTriangles);

                foreach (var tex in Array(root, "textures"))
                    Require(tex.Type == JTokenType.String && ((string)tex).EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                        && !((string)tex).Contains("..") && !((string)tex).StartsWith("/") && !((string)tex).Contains("\\"),
                        "invalid-format", tex, "relative PNG path");
                Budget(Array(root, "materials"), Limits.Materials);
                var materials = new HashSet<string>();
                foreach (var m in Items(root, "materials", "MAT", "id", "color", "shader", "vertexColor", "doubleSided", "overrides"))
                {
                    materials.Add((string)m["id"]);
                    Vector(m, "color", unit: true);
                    ValidateShader(m);
                    if (m["overrides"] is JObject overrides)
                    {
                        if (overrides["shader"] != null) ValidateShader(overrides, isOverride: true);
                        if (overrides["lit"] != null) Flag(overrides, "lit");
                    }
                    Fixed(m, "vertexColor", "AO");
                    Flag(m, "doubleSided");
                }
                Require(Array(root, "modules").Count > 0, "invalid-value", root["modules"], "nonempty");
                foreach (var m in Items(root, "modules", "(MOD|EXT|INT)", "id", "position", "material", "triangles"))
                {
                    Vector(m, "position");
                    Require(materials.Contains(Text(m, "material")), "dangling-reference", m["material"], "existing material id");
                    Budget(Field(m, "triangles", JTokenType.Integer), Limits.Triangles);
                }
                foreach (var z in Items(root, "zones", "ZONE", "id", "position")) Vector(z, "position");
                foreach (var m in Items(root, "markers", "MARK", "id", "position")) Vector(m, "position");
                bool floor = false;
                foreach (var c in Items(root, "colliders", "COL"))
                {
                    var type = Text(c, "type");
                    if (type == "mesh")
                    {
                        Keys(c, "id", "type", "position", "walkable", "triangles");
                        Vector(c, "position");
                        floor |= Flag(c, "walkable");
                        Budget(Field(c, "triangles", JTokenType.Integer), Limits.ProxyTriangles);
                    }
                    else
                    {
                        Require(type == "box", "invalid-enum", c["type"], "mesh/box");
                        Keys(c, "id", "type", "center", "size", "rotation");
                        Vector(c, "center");
                        Vector(c, "size", positive: true);
                        Quaternion(c);
                    }
                }
                var spawns = Array(root, "spawns");
                if (!golden)
                {
                    Require(floor, "invalid-value", root["colliders"], "walkable mesh");
                    Require(Array(root, "zones").Count > 0, "invalid-value", root["zones"], "nonempty");
                    Require(spawns.Count >= 2, "spawn-count", spawns, "≥2", spawns.Count);
                    double y = RespawnHeight(root);
                    report.measurements["respawnHeightY"] = y;
                    report.measurements["spawnOrder"] = SpawnOrder;
                    Require(y < -5, "respawn-too-high", bounds["min"][1], "respawnHeightY < -5", y);
                }
                else Require(Array(root, "markers").Count >= 5, "invalid-value", root["markers"], "≥5 markers");

                foreach (var s in Items(root, "spawns", "SPAWN", "id", "position", "rotation"))
                {
                    Vector(s, "position");
                    Quaternion(s);
                    var p = s["position"];
                    bool inside = (double)p[1] >= 0 && (double)p[1] <= Limits.SpawnReach;
                    for (int i = 0; i < 3; i++)
                        inside &= (double)p[i] >= (double)bounds["min"][i] && (double)p[i] <= (double)bounds["max"][i];
                    Require(inside, "spawn-outside-walkable", p, "within bounds and 0–0.5 m above bottom deck");
                }
            }
        }
    }
}
