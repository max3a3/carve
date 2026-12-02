namespace Carve.ConvertTool;

public sealed record ConvertParseResult(ConvertOptions? Options, bool Help, string? Error)
{
    public bool Succeeded => Options is not null || Help;
}

public sealed class ConvertOptions
{
    public const string UsageText =
        "Usage: Carve.Convert <input.carve> <output.glb> [--overwrite] [--allow-unweighted] [--limits <path>] [--write-limits]";

    private ConvertOptions(
        string? inputPath,
        string? outputPath,
        bool overwrite,
        bool allowUnweighted,
        string? limitsPath,
        bool writeLimits,
        string workingDirectory)
    {
        InputPath = inputPath;
        OutputPath = outputPath;
        Overwrite = overwrite;
        AllowUnweighted = allowUnweighted;
        LimitsPath = limitsPath;
        WriteLimits = writeLimits;
        WorkingDirectory = workingDirectory;
    }

    public string? InputPath { get; }
    public string? OutputPath { get; }
    public bool Overwrite { get; }
    public bool AllowUnweighted { get; }
    public string? LimitsPath { get; }
    public bool WriteLimits { get; }
    public string WorkingDirectory { get; }

    public static ConvertParseResult Parse(IReadOnlyList<string> args) =>
        Parse(args, Environment.CurrentDirectory);

    public static ConvertParseResult Parse(IReadOnlyList<string> args, string workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);

        if (args.Contains("--help", StringComparer.OrdinalIgnoreCase))
            return new(null, true, null);

        var positionals = new List<string>();
        var overwrite = false;
        var allowUnweighted = false;
        var writeLimits = false;
        string? limits = null;
        var overwriteSeen = false;
        var allowSeen = false;
        var limitsSeen = false;
        var writeSeen = false;

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--overwrite":
                    if (overwriteSeen) return Duplicate("--overwrite");
                    overwriteSeen = overwrite = true;
                    break;
                case "--allow-unweighted":
                    if (allowSeen) return Duplicate("--allow-unweighted");
                    allowSeen = allowUnweighted = true;
                    break;
                case "--write-limits":
                    if (writeSeen) return Duplicate("--write-limits");
                    writeSeen = writeLimits = true;
                    break;
                case "--limits":
                    if (limitsSeen) return Duplicate("--limits");
                    if (++i >= args.Count)
                        return MissingValue("--limits");
                    if (args[i].StartsWith("--", StringComparison.Ordinal))
                        return MissingValue("--limits");
                    limitsSeen = true;
                    limits = args[i];
                    break;
                default:
                    if (arg.StartsWith("--", StringComparison.Ordinal))
                        return new(null, false, $"unknown switch '{arg}'. {UsageText}");
                    positionals.Add(arg);
                    break;
            }
        }

        if (positionals.Count != 2)
            return new(null, false,
                positionals.Count == 0
                    ? $"missing input and output paths. {UsageText}"
                    : $"expected two positional paths, got {positionals.Count}. {UsageText}");

        return new(new ConvertOptions(
            positionals[0],
            positionals[1],
            overwrite,
            allowUnweighted,
            limits,
            writeLimits,
            Path.GetFullPath(workingDirectory)), false, null);

        static ConvertParseResult Duplicate(string name) =>
            new(null, false, $"duplicate switch '{name}'. {UsageText}");
        static ConvertParseResult MissingValue(string name) =>
            new(null, false, $"missing value for '{name}'. {UsageText}");
    }
}
