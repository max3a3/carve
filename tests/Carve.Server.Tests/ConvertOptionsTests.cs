using Carve.ConvertTool;

namespace Carve.Server.Tests;

[Trait("Tier", "unit")]
public sealed class ConvertOptionsTests
{
    [Fact]
    public void Help_is_successful()
    {
        var parsed = ConvertOptions.Parse(["--help"]);
        Assert.True(parsed.Succeeded);
        Assert.True(parsed.Help);
        Assert.Null(parsed.Options);
    }

    [Fact]
    public void Required_paths_and_optional_flags_parse()
    {
        var parsed = ConvertOptions.Parse(
            ["in/model.carve", "out/model.glb", "--overwrite", "--allow-unweighted", "--limits", "game", "--write-limits"],
            "/repo");

        Assert.True(parsed.Succeeded);
        Assert.False(parsed.Help);
        var options = Assert.IsType<ConvertOptions>(parsed.Options);
        Assert.Equal("in/model.carve", options.InputPath);
        Assert.Equal("out/model.glb", options.OutputPath);
        Assert.True(options.Overwrite);
        Assert.True(options.AllowUnweighted);
        Assert.Equal("game", options.LimitsPath);
        Assert.True(options.WriteLimits);
    }

    [Theory]
    [InlineData("--unknown")]
    [InlineData("--overwrite", "--overwrite")]
    [InlineData("--limits")]
    [InlineData("one.carve")]
    [InlineData("one.carve", "one.glb", "extra")]
    public void Bad_arguments_are_refused(params string[] args)
    {
        var parsed = ConvertOptions.Parse(args, "/repo");
        Assert.False(parsed.Succeeded);
        Assert.False(parsed.Help);
        Assert.NotNull(parsed.Error);
    }
}
