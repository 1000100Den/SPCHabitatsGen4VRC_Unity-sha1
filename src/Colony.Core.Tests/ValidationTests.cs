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
    [InlineData("0.2.0", true, true)]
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

    [Fact]
    public void UnknownTopLevelFieldIsIgnored()
    {
        var root = Standard();
        root["extension"] = true;
        Assert.NotNull(Sidecar.Parse(root.ToString(), new Report()));
    }

    static string PathOf(string file) => Path.Combine(AppContext.BaseDirectory, "fixtures", file);
    static JObject Standard() => JObject.Parse(File.ReadAllText(PathOf("valid/valid-01-torus-standard.json")));

    [Theory]
    [InlineData("colliders[0].kind", "invalid-enum")]
    [InlineData("colliders[0].objectName", "name-mismatch")]
    [InlineData("modules[0].objectName", "name-mismatch")]
    [InlineData("spawns[0].emptyName", "name-mismatch")]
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
    public void ValidFixture(string file)
    {
        var r = new Report();
        var root = Sidecar.Parse(File.ReadAllText(PathOf("valid/" + file)), r);
        Assert.True(r.passed, r.Json());
        Assert.NotNull(root);
        Assert.Equal((long)root["expected"]!["triangleCount"]!, root["expected"]!.ToObject<Counts>()!.triangles);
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
    [InlineData(1.5, 2.5, -3.5, true)]
    [InlineData(1.5, 2.5, 3.5, false)]
    [InlineData(1.5, -3.5, 2.5, false)]
    public void GoldenOffAxisPoint(double x, double y, double z, bool pass)
    {
        var r = new Report();
        Golden.Compare(r, "MARK_P", Golden.Points["MARK_P"], new[] { x, y, z });
        Assert.Equal(pass, r.passed);
    }

    [Theory]
    [InlineData("MARK_X", 2, 0, 0)]
    [InlineData("MARK_Y", 0, 3, 0)]
    [InlineData("MARK_Z", 0, 0, 4)]
    [InlineData("MARK_FIN", 0, .5, 1.5)]
    public void GoldenAxes(string marker, double x, double y, double z) =>
        Assert.Equal(new[] { x, y, z }, Golden.Points[marker]);
}
