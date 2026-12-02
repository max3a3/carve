using Carve.ConvertTool;

var parsed = ConvertOptions.Parse(args);
if (!parsed.Succeeded)
{
    Console.Error.WriteLine(parsed.Error);
    return 2;
}
if (parsed.Help)
{
    Console.WriteLine(ConvertOptions.UsageText);
    Console.WriteLine("--overwrite: replace an existing output file");
    Console.WriteLine("--allow-unweighted: bind unweighted skinned vertices to the first root bone");
    Console.WriteLine("--limits <path>: a game-limits JSON file or folder containing carve-limits.json");
    Console.WriteLine("--write-limits: create or fill the game-limits file");
    return 0;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

try
{
    var result = CarveConverter.Convert(parsed.Options!, cancellation.Token);
    if (result.Stdout is not null)
        Console.WriteLine(result.Stdout);
    if (result.Stderr is not null)
        Console.Error.WriteLine(result.Stderr);
    return result.ExitCode;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Carve.Convert: cancelled export. Nothing was written.");
    return 1;
}
