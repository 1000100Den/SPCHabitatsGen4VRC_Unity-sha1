using Colony;
using Newtonsoft.Json.Linq;

public class ValidationTests
{
    static Counts Limits() => new() {
        triangles = 150000, renderers = 64, materialSlots = 16,
        materials = 8, colliderTriangles = 20000
    };

    [Theory]
    [InlineData("triangles")]
    [InlineData("renderers")]
    [InlineData("materialSlots")]
    [InlineData("materials")]
    [InlineData("colliderTriangles")]
    public void BudgetsAreInclusive(string key)
    {
        var counts = Limits();
        var atLimit = new Report();
        atLimit.Budget(counts);
        Assert.True(atLimit.passed);
        var field = typeof(Counts).GetField(key)!;
        field.SetValue(counts, (long)field.GetValue(counts)! + 1);
        var above = new Report();
        above.Budget(counts);
        Assert.False(above.passed);
        Assert.StartsWith(key, Assert.Single(above.checks, c => !c.ok).name);
    }

    [Theory]
    [InlineData(99000, true)]
    [InlineData(101000, true)]
    [InlineData(98999, false)]
    [InlineData(101001, false)]
    public void TriangleTolerance(long count, bool pass)
    {
        var actual = Limits();
        actual.triangles = count;
        var expected = Limits();
        expected.triangles = 100000;
        var r = new Report();
        r.Budget(actual, expected);
        Assert.Equal(pass, r.passed);
    }

    [Theory]
    [InlineData(399.98, true)]
    [InlineData(400.02, true)]
    [InlineData(399.979, false)]
    [InlineData(400.021, false)]
    public void BoundsReport(double value, bool pass)
    {
        var r = new Report();
        r.Bounds("max.x", 400, value);
        var json = JObject.Parse(r.Json());
        Assert.Equal(pass, (bool)json["passed"]!);
        var row = json["checks"]![0]!;
        Assert.Equal(400, (double)row["expected"]!);
        Assert.Equal(value, (double)row["actual"]!);
    }

    [Theory]
    [InlineData(-5, false)]
    [InlineData(-5.01, true)]
    [InlineData(-4.99, false)]
    public void RespawnIsStrict(double y, bool pass)
    {
        var r = new Report();
        r.Respawn(0, y);
        Assert.Equal(pass, r.passed);
    }

    [Theory]
    [InlineData("0.1.0", true, false)]
    [InlineData("0.1.1", true, false)]
    [InlineData("0.2.0", true, false)]
    [InlineData("0.3.0", true, true)]
    [InlineData("0.10.0-alpha.1+build", true, true)]
    [InlineData("1.0.0", false, false)]
    [InlineData("0.01.0", false, false)]
    [InlineData("0.1", false, false)]
    public void VersionPolicy(string version, bool pass, bool warning)
    {
        var r = new Report();
        Sidecar.Version(version, r);
        Assert.Equal(pass, r.passed);
        Assert.Equal(warning, r.checks.Any(c => c.warning));
    }

    [Fact]
    public void MissingFieldsFail()
    {
        var r = new Report();
        Assert.Null(Sidecar.Parse("{}", r));
        Assert.False(r.passed);
    }

    [Theory]
    [InlineData("unlit", "{}", false)]
    [InlineData("lit", "{}", true)]
    [InlineData("unlit", "{'shader':'lit'}", true)]
    [InlineData("lit", "{'shader':'unlit'}", false)]
    [InlineData("unlit", "{'lit':true}", true)]
    [InlineData("lit", "{'lit':false}", false)]
    [InlineData("unlit", "{'shader':'lit','lit':false}", true)]
    public void MaterialLighting(string shader, string overrides, bool expected)
    {
        var root = Standard();
        var material = root["materials"]![0]!;
        material["shader"] = shader;
        material["overrides"] = JObject.Parse(overrides);
        var parsed = Sidecar.Parse(root.ToString(), new Report());
        Assert.NotNull(parsed);
        Assert.Equal(expected, Sidecar.IsLit(parsed["materials"]![0]!));
    }

    [Theory]
    [InlineData("shader", "invalid-value")]
    [InlineData("overrides.shader", "invalid-value")]
    [InlineData("overrides.lit", "type-mismatch")]
    public void RejectInvalidLighting(string path, string code)
    {
        var root = Standard();
        var material = root["materials"]![0]!;
        material["overrides"] = new JObject();
        if (path == "shader") material["shader"] = "?";
        else material["overrides"]![path.Split('.')[1]] = "?";
        Reject(root.ToString(), code, "$.materials[0]." + path);
    }

    [Fact]
    public void UnknownTopLevelFieldIsIgnored()
    {
        var root = Standard();
        root["extension"] = true;
        Assert.NotNull(Sidecar.Parse(root.ToString(), new Report()));
    }

    static string PathOf(string file) => Path.Combine(AppContext.BaseDirectory, "fixtures", file);
    static JObject Standard() => JObject.Parse(File.ReadAllText(PathOf("valid/valid-01-torus-standard.json")));

    [Fact]
    public void LegacySidecarKeepsThirtyDegreeSectors()
    {
        var parsed = Sidecar.Parse(Standard().ToString(), new Report());
        Assert.NotNull(parsed);
        Assert.Null(parsed["habitat"]);
        Assert.Equal(30f, Sidecar.SectorWidthDegrees(parsed));
    }

    [Theory]
    [InlineData(30, 15, 6)]
    [InlineData(20, 10, 9)]
    [InlineData(45, 22.5f, 4)]
    public void HabitatWidthControlsCrossingAndWrap(int degrees, float boundary, int halfCount)
    {
        var root = Standard();
        root["schemaVersion"] = "0.3.0";
        root["generation"]!["parameters"]!["sectorWidthDegrees"] = 30;
        root["habitat"] = new JObject { ["sectorWidthDegrees"] = degrees };
        var parsed = Sidecar.Parse(root.ToString(), new Report());
        Assert.NotNull(parsed);
        float width = Sidecar.SectorWidthDegrees(parsed);
        Assert.Equal((float)degrees, width);
        foreach (int sign in new[] { -1, 1 })
        {
            Assert.Equal(0, SectorMath.Crossing(sign * boundary, 0, 0, width));
            int direction = SectorMath.Crossing(sign * (boundary + .01f), 0, 0, width);
            Assert.Equal(sign, direction);
            int start = sign > 0 ? halfCount - 1 : -halfCount;
            int next = SectorMath.Advance(start, direction, width);
            Assert.Equal(sign > 0 ? -halfCount : halfCount - 1, next);
            SectorMath.Rotate(0, -1, 0, direction, out var x, out var y, width);
            Assert.Equal(-sign * degrees, SectorMath.Angle(x, y, 0), 4);
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-30")]
    [InlineData("17")]
    [InlineData("40")]
    [InlineData("360")]
    [InlineData("30.0000001")]
    [InlineData("0.00000011920928955078125")]
    public void InvalidHabitatWidthFailsBeforeSceneCreation(string number)
    {
        var root = Standard();
        root["habitat"] = new JObject { ["sectorWidthDegrees"] = JToken.Parse(number) };
        Reject(root.ToString(), "invalid-sector-width", "$.habitat.sectorWidthDegrees");
    }

    [Theory]
    [InlineData("[]", "type-mismatch", "$.habitat")]
    [InlineData("{}", "missing-required", "$.habitat.sectorWidthDegrees")]
    [InlineData("{ 'sectorWidthDegrees':'20' }", "type-mismatch", "$.habitat.sectorWidthDegrees")]
    [InlineData("{ 'sectorWidthDegrees':null }", "type-mismatch", "$.habitat.sectorWidthDegrees")]
    public void MalformedHabitatFailsWithPath(string habitat, string code, string path)
    {
        var root = Standard();
        root["habitat"] = JToken.Parse(habitat);
        Reject(root.ToString(), code, path);
    }

    [Fact]
    public void MissingShapePreservesTorusRadiusAndStaticFloor()
    {
        var root = Standard();
        Assert.Null(root["generation"]!["parameters"]!["shape"]);
        root["generation"]!["parameters"]!["radius"] = 250;
        var parsed = Sidecar.Parse(root.ToString(), new Report());
        Assert.NotNull(parsed);
        Assert.False(Sidecar.IsKalpana(parsed));
        Assert.Equal(650f - 47.45f, Sidecar.SectorRadius(parsed));
        Assert.False(SectorParts.IsBuilding("COL_FLOOR_00", false));
    }

    [Fact]
    public void KalpanaUsesExplicitRadiusAndKeepsRespawnBelowBounds()
    {
        var root = Standard();
        root["generation"]!["parameters"] = JObject.Parse(
            "{ 'shape':'kalpana', 'radius':250, 'sectorWidthDegrees':30 }");
        var parsed = Sidecar.Parse(root.ToString(), new Report());
        Assert.NotNull(parsed);
        Assert.True(Sidecar.IsKalpana(parsed));
        // Torus fixture bounds distinguish explicit radius from the fallback.
        Assert.Equal(250f, Sidecar.SectorRadius(parsed));
        parsed["bounds"] = JObject.Parse("{ 'min':[-251,-1,-227.5], 'max':[251,501,227.5] }");
        Assert.Equal(-11d, Sidecar.RespawnHeight(parsed));
        var report = new Report();
        report.Respawn(-1, Sidecar.RespawnHeight(parsed));
        Assert.True(report.passed);
    }

    [Theory]
    [InlineData("{ 'shape':'unknown' }", "unsupported-shape", "shape")]
    [InlineData("{ 'shape':'kalpana' }", "missing-required", "radius")]
    [InlineData("{ 'shape':'kalpana', 'radius':0 }", "value-out-of-range", "radius")]
    [InlineData("{ 'shape':'kalpana', 'radius':250, 'sectorWidthDegrees':45 }", "sector-width-mismatch", "sectorWidthDegrees")]
    [InlineData("{ 'sectorWidthDegrees':45 }", "sector-width-mismatch", "sectorWidthDegrees")]
    public void InvalidSectorParameters(string json, string code, string field)
    {
        var root = Standard();
        root["generation"]!["parameters"] = JObject.Parse(json);
        Reject(root.ToString(), code, "$.generation.parameters." + field);
    }

    [Theory]
    [InlineData("MOD_BLOCK_00", true, false)]
    [InlineData("COL_BLOCK_00", true, false)]
    [InlineData("COL_TERRAIN_00", true, false)]
    [InlineData("MOD_GROUND_00", true, false)]
    [InlineData("MOD_WATER_00", true, false)]
    [InlineData("MOD_BARRIER_00", true, false)]
    [InlineData("COL_FLOOR_00", true, false)]
    [InlineData("INT_CAP_00", false, true)]
    [InlineData("EXT_HULL_00", false, true)]
    [InlineData("MOD_AXIS_00", false, true)]
    [InlineData("COL_CAP_00", false, false)]
    public void KalpanaPivots(string name, bool building, bool center)
    {
        Assert.Equal(building, SectorParts.IsBuilding(name, true));
        Assert.Equal(center, SectorParts.IsCenterStructure(name, true));
    }

    [Theory]
    [InlineData("colliders[0].type", "invalid-enum")]
    [InlineData("colliders[0].id", "invalid-id-format")]
    [InlineData("modules[0].id", "invalid-id-format")]
    [InlineData("spawns[0].id", "invalid-id-format")]
    public void InvalidField(string path, string code)
    {
        var root = Standard();
        root.SelectToken(path)!.Replace("?");
        Reject(root.ToString(), code, "$." + path);
    }

    static void Reject(string json, string code, string path)
    {
        var r = new Report();
        Assert.Null(Sidecar.Parse(json, r));
        Assert.False(r.passed);
        var error = Assert.Single(r.checks, c => !c.ok && !c.warning);
        Assert.Equal(code, error.code);
        Assert.Equal(path, error.path);
        Assert.NotNull(error.expected);
        if (code != "missing-required") Assert.NotNull(error.actual);
    }

    [Theory]
    [InlineData("valid-01-torus-standard.json", -57.45)]
    [InlineData("valid-02-torus-outer400.json", -39.2)]
    [InlineData("valid-03-torus-outer900.json", -75.7)]
    public void DescriptorDefaults(string file, double expected)
    {
        var r = new Report();
        var data = Sidecar.Parse(File.ReadAllText(PathOf("valid/" + file)), r);
        Assert.NotNull(data);
        Assert.Equal(expected, Sidecar.RespawnHeight(data), 6);
        Assert.Equal("Sequential", r.measurements["spawnOrder"]);
    }

    [Theory]
    [InlineData(0, 0, 0, true)]
    [InlineData(0, .5, 0, true)]
    [InlineData(0, .501, 0, false)]
    [InlineData(0, -.001, 0, false)]
    [InlineData(651, .1, 0, false)]
    [InlineData(0, .1, 48, false)]
    public void BottomDeck(double x, double y, double z, bool valid)
    {
        var source = Standard();
        source["spawns"]![0]!["position"] = new JArray(x, y, z);
        if (valid) Assert.NotNull(Sidecar.Parse(source.ToString(), new Report()));
        else Reject(source.ToString(), "spawn-outside-walkable", "$.spawns[0].position");
    }

    [Fact]
    public void SpawnRotationUsesXyzw()
    {
        var source = Standard();
        source["spawns"]![0]!["rotation"] = new JArray(.1, -.2, .3, Math.Sqrt(.86));
        var data = Sidecar.Parse(source.ToString(), new Report());
        Assert.NotNull(data);
        Assert.Equal((.1f, -.2f, .3f, (float)Math.Sqrt(.86)), Sidecar.Rotation(data["spawns"]![0]!));
    }

    [Theory]
    [InlineData("[0,0,0]", "type-mismatch")]
    [InlineData("[0,0,0,0]", "invalid-value")]
    public void InvalidRotation(string json, string code)
    {
        var source = Standard();
        source["spawns"]![0]!["rotation"] = JArray.Parse(json);
        Reject(source.ToString(), code, "$.spawns[0].rotation");
    }

    public static IEnumerable<object[]> Manifest()
    {
        var rows = File.ReadAllLines(PathOf("invalid/manifest.md")).Where(s => s.StartsWith("| invalid-")).ToArray();
        Assert.Equal(18, rows.Length);
        foreach (var row in rows)
            yield return row.Split('|').Skip(1).Take(3).Select(s => s.Trim(' ', '`')).ToArray();
    }

    [Theory]
    [MemberData(nameof(Manifest))]
    public void InvalidFixture(string file, string code, string path) =>
        Reject(File.ReadAllText(PathOf("invalid/" + file)), code, path);

    [Theory]
    [InlineData("valid-01-torus-standard.json")]
    [InlineData("valid-02-torus-outer400.json")]
    [InlineData("valid-03-torus-outer900.json")]
    [InlineData("golden.colony.json")]
    public void ValidFixture(string file)
    {
        var r = new Report();
        var root = Sidecar.Parse(File.ReadAllText(PathOf("valid/" + file)), r);
        Assert.True(r.passed, r.Json());
        Assert.NotNull(root);
        Assert.Equal("0.2.0", (string?)root["schemaVersion"]);
        Assert.DoesNotContain(r.checks, c => c.warning);
        var expected = root["expected"]!;
        var counts = expected.ToObject<Counts>()!;
        Assert.Equal((long)expected["triangles"]!, counts.triangles);
        Assert.Equal((long)expected["slots"]!, counts.materialSlots);
        Assert.Equal((long)expected["renderers"]!, counts.renderers);
    }
}

public class MeasurementTests
{
    [Theory]
    [InlineData(.5, true, true)]
    [InlineData(.501, true, false)]
    [InlineData(null, true, false)]
    [InlineData(.1, false, false)]
    public void SpawnRequiresFloorAndClearance(double? distance, bool clear, bool expected)
    {
        var r = new Report();
        r.Spawn("spawn-main", distance, clear);
        Assert.Equal(expected, r.passed);
    }

    [Theory]
    [InlineData(0, .5, .75, true)]
    [InlineData(0, .5, -.75, false)]
    [InlineData(0, -.75, .5, false)]
    public void GoldenOffAxisPoint(double x, double y, double z, bool pass)
    {
        var r = new Report();
        Golden.Compare(r, "MARK_FIN", Golden.Points["MARK_FIN"], new[] { x, y, z });
        Assert.Equal(pass, r.passed);
    }

    [Theory]
    [InlineData("MARK_X", 2, 0, 0)]
    [InlineData("MARK_Y", 0, 3, 0)]
    [InlineData("MARK_Z", 0, 0, 4)]
    [InlineData("MARK_FIN", 0, .5, .75)]
    public void GoldenAxes(string marker, double x, double y, double z) =>
        Assert.Equal(new[] { x, y, z }, Golden.Points[marker]);
}
