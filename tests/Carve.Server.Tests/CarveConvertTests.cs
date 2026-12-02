using Carve.ConvertTool;

namespace Carve.Server.Tests;

[Trait("Tier", "unit")]
public sealed class CarveConvertTests
{
    [Fact]
    public void Arm_converts_without_a_server_or_graphics_device()
    {
        var folder = Path.Combine(Path.GetTempPath(), "carve-convert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var input = Path.Combine(Paths.RepoRoot, "samples", "arm.carve");
            var output = Path.Combine(folder, "arm.glb");
            var parsed = ConvertOptions.Parse([input, output, "--overwrite"], folder);
            var options = Assert.IsType<ConvertOptions>(parsed.Options);

            var result = CarveConverter.Convert(options, TestContext.Current.CancellationToken);

            Assert.Equal(ConvertExitKind.Success, result.ExitKind);
            Assert.Null(result.Stderr);
            Assert.StartsWith("exported arm.glb to ", result.Stdout);
            Assert.Equal("glTF", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(output), 0, 4));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Existing_output_is_preserved()
    {
        var folder = Path.Combine(Path.GetTempPath(), "carve-convert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var input = Path.Combine(Paths.RepoRoot, "samples", "arm.carve");
            var output = Path.Combine(folder, "arm.glb");
            var before = new byte[] { 1, 2, 3, 4 };
            File.WriteAllBytes(output, before);
            var parsed = ConvertOptions.Parse([input, output], folder);

            var result = CarveConverter.Convert(Assert.IsType<ConvertOptions>(parsed.Options), TestContext.Current.CancellationToken);

            Assert.Equal(ConvertExitKind.Validation, result.ExitKind);
            Assert.Contains("already exists", result.Stderr);
            Assert.Equal(before, File.ReadAllBytes(output));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Invalid_source_writes_nothing()
    {
        var folder = Path.Combine(Path.GetTempPath(), "carve-convert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var input = Path.Combine(folder, "bad.carve");
            var output = Path.Combine(folder, "bad.glb");
            File.WriteAllText(input, "{}");
            var parsed = ConvertOptions.Parse([input, output], folder);

            var result = CarveConverter.Convert(Assert.IsType<ConvertOptions>(parsed.Options), TestContext.Current.CancellationToken);

            Assert.Equal(ConvertExitKind.Validation, result.ExitKind);
            Assert.Contains("could not read", result.Stderr);
            Assert.False(File.Exists(output));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
