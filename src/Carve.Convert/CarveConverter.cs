using Carve.Core;
using Carve.Server;

namespace Carve.ConvertTool;

public enum ConvertExitKind
{
    Success = 0,
    Unexpected = 1,
    Validation = 2,
}

public sealed record ConvertResult(ConvertExitKind ExitKind, string? Stdout = null, string? Stderr = null)
{
    public int ExitCode => (int)ExitKind;
}

public static class CarveConverter
{
    public static ConvertResult Convert(ConvertOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        string inputFull;
        string outputFull;
        try
        {
            inputFull = Path.GetFullPath(options.InputPath!, options.WorkingDirectory);
            outputFull = Path.GetFullPath(options.OutputPath!, options.WorkingDirectory);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Validation(e.Message);
        }

        if (!inputFull.EndsWith(".carve", StringComparison.OrdinalIgnoreCase))
            return Validation($"input must end in .carve: {inputFull}");
        if (!outputFull.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
            return Validation($"output must end in .glb: {outputFull}");
        if (Directory.Exists(inputFull))
            return Validation($"input is a folder: {inputFull}");
        if (!File.Exists(inputFull))
            return Validation($"input file not found: {inputFull}");

        string text;
        try
        {
            text = File.ReadAllText(inputFull);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return Validation($"could not read {inputFull}: {e.Message}");
        }

        var read = CarveFile.Read(text, Path.GetDirectoryName(inputFull));
        if (!read.Succeeded)
        {
            var reasons = read.Errors.Count == 0
                ? "the .carve file could not be read"
                : string.Join("; ", read.Errors.Select(e => e.ToString()));
            return Validation($"could not read {inputFull}: {reasons}");
        }

        try
        {
            var bakes = new GraphBakes();
            var request = new ModelExportRequest(
                outputFull,
                options.Overwrite,
                options.AllowUnweighted,
                options.LimitsPath,
                options.WriteLimits,
                options.WorkingDirectory,
                "model",
                [],
                MeshToolSupport.Verbosity.Summary);
            var exported = ModelExporter.Export(read.Model!, request, bakes, cancellationToken);
            if (!exported.Succeeded)
            {
                var kind = exported.FailureKind == ModelExportFailureKind.Unexpected
                    ? ConvertExitKind.Unexpected
                    : ConvertExitKind.Validation;
                return new(kind, Stderr: "Carve.Convert: " + OneLine(exported.Error!));
            }

            return new(ConvertExitKind.Success, Stdout: OneLine(exported.Summary!));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            return new(ConvertExitKind.Unexpected, Stderr: "Carve.Convert: unexpected conversion failure: " + e.Message);
        }
    }

    private static ConvertResult Validation(string error) =>
        new(ConvertExitKind.Validation, Stderr: "Carve.Convert: " + OneLine(error));

    private static string OneLine(string text) => text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
}
