using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Colony
{
    public static class Sidecar
    {
        public static void Version(string value, Report report)
        {
            const string number = "(0|[1-9][0-9]*)";
            const string pre = "(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)";
            var m = Regex.Match(value ?? "", "^" + number + "[.]" + number + "[.]" + number +
                "(?:-" + pre + "(?:[.]" + pre + ")*)?(?:[+][0-9A-Za-z-]+(?:[.][0-9A-Za-z-]+)*)?\\z");
            bool valid = m.Success && m.Groups[1].Value == "0";
            if (!valid) report.Error("unsupported-version", "$.schemaVersion", "0.x.y", value);
            else report.Check("schemaVersion", "0.x.y", value, true);
            if (valid && m.Groups[2].Value != "0" && m.Groups[2].Value != "1")
                report.Check("new minor", "0.1.0", value, false, true);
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

            double Number(JToken o, string key, bool positive = false, bool unit = false) =>
                Numeric(Field(o, key, JTokenType.Float), positive, unit);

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

            IEnumerable<JToken> Items(JToken root, string key, string idKey = "id")
            {
                var seen = new HashSet<string>();
                foreach (var item in Array(root, key))
                {
                    Require(item.Type == JTokenType.Object, "type-mismatch", item, "object");
                    switch (key)
                    {
                        case "materials": Keys(item, "name", "baseColor", "metallic", "roughness", "doubleSided", "textures"); break;
                        case "lights": Keys(item, "id", "type", "position", "color", "intensity", "rangeM", "mode"); break;
                        case "modules": Keys(item, "id", "objectName", "zone", "pivot", "triangles", "static", "openShell"); break;
                        case "spawns": Keys(item, "id", "position", "yawDeg", "emptyName"); break;
                        case "zones": Keys(item, "id", "bounds", "up", "gravityMode", "audio", "lights"); break;
                        case "colliders": Keys(item, "id", "kind", "objectName", "walkable", "convex", "center", "size", "rotationEulerDeg", "radius", "height", "axis"); break;
                    }
                    var id = Text(item, idKey);
                    string pattern = idKey == "id" ? "^[a-z0-9]+(-[a-z0-9]+)*\\z" : "^MAT_[a-z0-9]+(-[a-z0-9]+)*\\z";
                    Require(Regex.IsMatch(id, pattern), "invalid-id-format", item[idKey], pattern);
                    Require(seen.Add(id), "duplicate-id", item[idKey], "unique in " + key);
                    yield return item;
                }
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
                var generation = Obj(root, "generation");
                Keys(generation, "id", "generator", "generatorVersion", "blenderVersion", "seed", "parameters", "exporter", "modelFile", "modelSha256");
                foreach (string key in new[] { "id", "generator", "generatorVersion", "blenderVersion", "modelFile" })
                    Require(Text(generation, key).Length > 0, "invalid-format", generation[key], "nonempty string");
                Field(generation, "seed", JTokenType.Integer);
                Obj(generation, "parameters");
                var exporter = Obj(generation, "exporter");
                Keys(exporter, "format", "kwargs");
                Fixed(exporter, "format", "fbx");
                Obj(exporter, "kwargs");
                Require(Regex.IsMatch(Text(generation, "modelSha256"), "^[0-9a-f]{64}\\z"),
                    "invalid-format", generation["modelSha256"], "64 lowercase hex characters");

                var frame = (JObject)Obj(root, "frame");
                Keys(frame, "units", "up", "forward", "handedness", "origin");
                Fixed(frame, "units", "metre");
                Fixed(frame, "up", "+Y");
                Fixed(frame, "forward", "+Z");
                Fixed(frame, "handedness", "left");
                Fixed(frame, "origin", "colony centre axis at main deck floor");
                var scale = Obj(root, "scaleReference");
                Keys(scale, "humanHeightM", "doorHeightM");
                Number(scale, "humanHeightM", true);
                Number(scale, "doorHeightM", true);
                Bounds(Obj(root, "bounds"));
                var expected = Obj(root, "expected");
                Keys(expected, "triangleCount", "rendererCount", "materialSlots", "colliderTriangles");
                Budget(Field(expected, "triangleCount", JTokenType.Integer), Limits.Triangles);
                Budget(Field(expected, "rendererCount", JTokenType.Integer), Limits.Renderers);
                Budget(Field(expected, "materialSlots", JTokenType.Integer), Limits.Slots);
                Budget(Field(expected, "colliderTriangles", JTokenType.Integer), Limits.ColliderTriangles);
                Budget(Array(root, "materials"), Limits.Materials);
                foreach (var m in Items(root, "materials", "name"))
                {
                    Vector(m, "baseColor", 4, unit: true);
                    Number(m, "metallic", unit: true);
                    Number(m, "roughness", unit: true);
                    Flag(m, "doubleSided");
                    foreach (var tex in Array(m, "textures"))
                    {
                        string file = tex.Type == JTokenType.Object ? Text(tex, "file") :
                            tex.Type == JTokenType.String ? (string)tex : "";
                        Require(file.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                            && !file.Contains("..") && !file.StartsWith("/") && !file.Contains("\\"),
                            "invalid-format", tex, "relative PNG path");
                    }
                }

                var lights = new HashSet<string>();
                foreach (var l in Items(root, "lights"))
                {
                    lights.Add((string)l["id"]);
                    Text(l, "type");
                    Text(l, "mode");
                    Vector(l, "position");
                    Vector(l, "color", unit: true);
                    Number(l, "intensity");
                    Number(l, "rangeM", true);
                }
                var zones = new HashSet<string>();
                foreach (var z in Items(root, "zones"))
                {
                    zones.Add((string)z["id"]);
                    Bounds(Obj(z, "bounds"));
                    Vector(z, "up");
                    Fixed(z, "gravityMode", "unity-down", "invalid-enum");
                    foreach (var id in Array(z, "lights"))
                        Require(id.Type == JTokenType.String && lights.Contains((string)id),
                            "dangling-reference", id, "existing light id");
                }
                foreach (var m in Items(root, "modules"))
                {
                    var name = Text(m, "objectName");
                    Require(Regex.IsMatch(name, "^(MOD|EXT|INT)_" + (string)m["id"] + "\\z"),
                        "name-mismatch", m["objectName"], "MOD_/EXT_/INT_ + " + m["id"]);
                    Require(zones.Contains(Text(m, "zone")), "dangling-reference", m["zone"], "existing zone id");
                    Vector(m, "pivot");
                    Budget(Field(m, "triangles", JTokenType.Integer), Limits.Triangles);
                    Require(Flag(m, "static"), "invalid-value", m["static"], true);
                }
                foreach (var c in Items(root, "colliders")) Collider(c);
                var spawns = Array(root, "spawns");
                Require(spawns.Count >= 2, "spawn-count", spawns, "≥2", spawns.Count);
                foreach (var s in Items(root, "spawns"))
                {
                    Fixed(s, "emptyName", "SPAWN_" + s["id"], "name-mismatch");
                    Vector(s, "position");
                    Number(s, "yawDeg");
                    bool inside = false;
                    foreach (var z in root["zones"])
                    {
                        bool contained = true;
                        for (int i = 0; i < 3; i++)
                        {
                            double x = (double)s["position"][i];
                            contained &= x >= (double)z["bounds"]["min"][i] && x <= (double)z["bounds"]["max"][i];
                        }
                        inside |= contained;
                    }
                    Require(inside, "spawn-outside-walkable", s["position"], "inside zone bounds");
                }
                var hints = Obj(root, "worldHints");
                Keys(hints, "respawnHeightY", "spawnOrder", "mirrors", "portals");
                double limit = (double)root["bounds"]["min"][1] - 5;
                Require(Number(hints, "respawnHeightY") < limit, "respawn-too-high",
                    hints["respawnHeightY"], "< " + limit);
                Text(hints, "spawnOrder");
                Array(hints, "mirrors");
                Array(hints, "portals");
            }

            void Collider(JToken c)
            {
                Flag(c, "walkable");
                var kind = Text(c, "kind");
                if (kind == "mesh")
                {
                    Fixed(c, "objectName", "COL_" + c["id"], "name-mismatch");
                    Flag(c, "convex");
                    return;
                }
                Require(kind == "box" || kind == "sphere" || kind == "capsule", "invalid-enum",
                    c["kind"], "mesh/box/sphere/capsule");
                Vector(c, "center");
                if (kind == "box" || c["rotationEulerDeg"] != null) Vector(c, "rotationEulerDeg");
                if (kind == "box") Vector(c, "size", positive: true);
                else
                {
                    var radius = Number(c, "radius", true);
                    if (kind == "capsule")
                    {
                        Require(Number(c, "height", true) >= 2 * radius, "value-out-of-range", c["height"], 2 * radius);
                        Require(Regex.IsMatch(Text(c, "axis"), "^[XYZxyz]\\z"), "invalid-enum", c["axis"], "X/Y/Z");
                    }
                }
            }
        }
    }
}
