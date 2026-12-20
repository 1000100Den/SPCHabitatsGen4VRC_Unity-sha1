using Colony;
using Newtonsoft.Json.Linq;

public class ShaderTests
{
    static JToken Material(string? value = null)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "valid", "valid-01-torus-standard.json");
        var root = JObject.Parse(File.ReadAllText(path));
        if (value != null)
            root["materials"]![0]!["overrides"] = new JObject { ["shader"] = value };
        var parsed = Sidecar.Parse(root.ToString(), new Report());
        Assert.NotNull(parsed);
        return parsed["materials"]![0]!;
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("unlit", false)]
    [InlineData("lit", true)]
    public void BuiltInsSkipLookup(string? value, bool lit)
    {
        var material = Material(value);
        var before = material.ToString();
        Assert.Null(Sidecar.FindExperimentalShader<object>(material,
            _ => throw new Exception("Unexpected lookup"), message => throw new Exception(message)));
        Assert.Equal(lit, Sidecar.IsLit(material));
        Assert.Equal(before, material.ToString());
    }

    [Theory]
    [InlineData("liltoon", "lilToon")]
    [InlineData("nontoon", "nontoon")]
    public void ResolvesInstalledShaderOrWarnsAndFallsBack(string value, string expected)
    {
        var material = Material(value);
        var warnings = new List<string>();
        Assert.Equal(expected, Sidecar.FindExperimentalShader(material, name => name, warnings.Add));
        Assert.Empty(warnings);
        Assert.Null(Sidecar.FindExperimentalShader<object>(material, _ => null!, warnings.Add));
        Assert.Contains(expected, Assert.Single(warnings));
        Assert.True(Sidecar.IsLit(material));
    }

    [Fact]
    public void RadialIsLitAndWarnsWhenMissing()
    {
        var material = Material("radial");
        Assert.True(Sidecar.IsLit(material));
        var warnings = new List<string>();
        Assert.Equal("Colony/RadialLit", Sidecar.FindExperimentalShader(material, name => name, warnings.Add));
        Assert.Empty(warnings);
        Assert.Null(Sidecar.FindExperimentalShader<object>(material, _ => null!, warnings.Add));
        Assert.Contains("Colony/RadialLit", Assert.Single(warnings));
    }

    [Fact]
    public void TransparentRadialWarnsBeforeLookup()
    {
        var material = Material("radial");
        material["overrides"]!["alpha"] = 0.5f;
        var warnings = new List<string>();
        Assert.Null(Sidecar.FindExperimentalShader<object>(material,
            _ => throw new Exception("Unexpected lookup"), warnings.Add));
        Assert.Contains("alpha", Assert.Single(warnings));
    }

    [Theory]
    [InlineData("radial")]
    [InlineData("liltoon")]
    [InlineData("nontoon")]
    public void GlassKeepsBuiltInPath(string value)
    {
        var material = Material(value);
        material["id"] = "MAT_GLASS";
        Assert.Null(Sidecar.FindExperimentalShader<object>(material,
            _ => throw new Exception("Unexpected lookup"), message => throw new Exception(message)));
    }
}
