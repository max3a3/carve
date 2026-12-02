using System.Globalization;
using System.Numerics;
using Carve.Core;
using static Carve.Server.MeshToolSupport;

namespace Carve.Server;

internal enum ModelExportFailureKind
{
    Validation,
    Unexpected,
}

internal sealed record ModelExportRequest(
    string OutputPath,
    bool Overwrite = false,
    bool AllowUnweighted = false,
    string? LimitsPath = null,
    bool WriteLimits = false,
    string? BaseDirectory = null,
    string Mode = "model",
    IReadOnlyList<string>? PieceMeshes = null,
    Verbosity Level = Verbosity.Summary);

internal sealed record ModelExportResult(
    bool Succeeded,
    string? Summary = null,
    string? Error = null,
    string? WrittenPath = null,
    ModelExportFailureKind FailureKind = ModelExportFailureKind.Validation);

internal static class ModelExporter
{
    public static ModelExportResult Export(Model model, ModelExportRequest request, GraphBakes bakes, CancellationToken cancellationToken)
    {
        var kind = request.Mode;
        var clips = kind == "clips";
        if (model.Combined is null && !clips)
            return Fail("export: " + NoMesh);

        var baked = new List<GraphBakes.Baked>();
        string? copies = null;
        IReadOnlyList<(string Copy, string Material, string Mesh)> made = [];
        if (!clips && model.Materials.Any(m => m.HasGraph))
        {
            try
            {
                var drawn = bakes.Resolve(model, cancellationToken);
                baked.AddRange(drawn.Baked);
                model = drawn.Model;
                made = drawn.Copies;
            }
            catch (GraphSlotProblemException e)
            {
                return Fail(e.Message);
            }
            if (kind != "piece")
                (model, copies) = Copies(model, made);
        }

        var mesh = model.Combined;
        var target = ToolPaths.Resolve("export", request.OutputPath, ExportTool.Extension, out var pathError, request.BaseDirectory);
        if (target is null)
            return Fail(pathError!);

        var source = LimitsSource.Find("export", request.LimitsPath, request.WriteLimits, target.FullPath, out var limitsError, request.BaseDirectory);
        if (source is null)
            return Fail(limitsError!);

        cancellationToken.ThrowIfCancellationRequested();
        ModelExportResult written;
        if (clips)
            written = Clips(model, target, request.Overwrite, source);
        else if (kind == "piece")
            written = Piece(model, made, request.PieceMeshes?.ToList() ?? [], target, request.AllowUnweighted, request.Overwrite, source, request.Level);
        else if (model.Skeleton is not null)
            written = Skinned(model, target, request.AllowUnweighted, request.Overwrite, source, copies: copies, level: request.Level);
        else
            written = Static(model, mesh!, target, request.Overwrite, source, copies, request.Level);

        if (!written.Succeeded)
            return written;
        var summary = written.Summary!;
        var bakedText = GraphBakes.Text(baked);
        if (!source.NeedsWrite)
            return written with { Summary = summary + bakedText };

        if (!source.Write("export", out var writeLimitsError))
            return Fail($"{writeLimitsError} The .glb was written: {summary}", ModelExportFailureKind.Unexpected);
        return written with
        {
            Summary = summary.Replace(source.Describe(written: false), source.Describe(written: true), StringComparison.Ordinal) + bakedText,
        };
    }

    private static ModelExportResult Fail(string error, ModelExportFailureKind kind = ModelExportFailureKind.Validation) =>
        new(false, Error: error, FailureKind: kind);

    private static ModelExportResult Success(string summary, ToolPath target) =>
        new(true, Summary: summary, WrittenPath: target.FullPath);

    private static ModelExportResult Static(Model model, PolygonMesh mesh, ToolPath target, bool overwrite, LimitsSource source, string? copies, Verbosity level)
    {
        if (GlbParts.HasMoving(model))
            return Tree(model, mesh, target, overwrite, source, copies, level);
        var triangles = Shading.Triangles(mesh);
        var bytes = GlbExport.Write(mesh, triangles, target.Stem, model.Materials);
        if (!ToolPaths.Write("export", target, bytes, out var replaced, out var writeError, overwrite))
            return Fail(writeError!, writeError!.StartsWith("export:", StringComparison.Ordinal) && writeError.Contains("already exists", StringComparison.Ordinal)
                ? ModelExportFailureKind.Validation
                : ModelExportFailureKind.Unexpected);

        var warnings = source.Limits.Warnings(model, triangles.Count, GlbExport.MaterialNames(mesh, model.Materials).Length);
        var summary = Summary(mesh, GlbExport.MaterialNames(mesh, model.Materials), target, replaced, triangles.Count,
            TargetsPart(model) + source.Describe(written: false), warnings,
            [.. GlbExport.UvWarnings(model), .. GlbExport.MaterialUvWarnings(model), .. Copy(copies)], level);
        return Success(summary, target);
    }

    private static ModelExportResult Tree(Model model, PolygonMesh mesh, ToolPath target, bool overwrite, LimitsSource source, string? copies, Verbosity level)
    {
        if (GlbParts.Plan(model, target.Stem, out var refusal) is not { } layout)
            return Fail($"export: {refusal}. Nothing was written.");
        var bytes = GlbParts.Write(model, layout);
        if (!ToolPaths.Write("export", target, bytes, out var replaced, out var writeError, overwrite))
            return Fail(writeError!, writeError!.Contains("already exists", StringComparison.Ordinal)
                ? ModelExportFailureKind.Validation
                : ModelExportFailureKind.Unexpected);

        var triangles = Shading.Triangles(mesh).Count;
        var names = GlbExport.MaterialNames(mesh, model.Materials);
        var warnings = source.Limits.Warnings(model, triangles, names.Length);
        List<string> more = [.. GlbExport.UvWarnings(model), .. GlbExport.MaterialUvWarnings(model), .. Copy(copies)];
        if (model.TargetNames.Count > 0)
            more.Add("the file has morph targets and moving parts: a split load (ModelParseOptions SplitParts) refuses a file with morph targets, so a game reads this one with the merged load");
        var summary = Summary(mesh, names, target, replaced, triangles,
            GlbParts.Describe(layout) + TargetsPart(model) + source.Describe(written: false), warnings, more, level);
        return Success(summary, target);
    }

    private static ModelExportResult Clips(Model model, ToolPath target, bool overwrite, LimitsSource source)
    {
        if (ClipsExport.Refusal(model) is { } refusal)
            return Fail($"export: mode clips: {refusal}. Nothing was written.");
        var bytes = ClipsExport.Write(model, target.Stem);
        if (!ToolPaths.Write("export", target, bytes, out var replaced, out var writeError, overwrite))
            return Fail(writeError!, writeError!.Contains("already exists", StringComparison.Ordinal)
                ? ModelExportFailureKind.Validation
                : ModelExportFailureKind.Unexpected);

        var skeleton = model.Skeleton!;
        static string N(int x) => x.ToString(CultureInfo.InvariantCulture);
        var warnings = ClipChecks.Check(model);
        var summary = $"exported {target.Written(replaced)} as clips, with no mesh: "
            + $"{N(skeleton.Bones.Count)} bone(s) {NameList.Quoted(skeleton.Names)}, {N(model.Clips.Count)} clip(s) {NameList.Quoted(model.Clips.Select(c => c.Name))}"
            + source.Describe(written: false)
            + WarningsSuffix(warnings);
        return Success(summary, target);
    }

    private static ModelExportResult Piece(Model model, IReadOnlyList<(string Copy, string Material, string Mesh)> made,
        List<string> meshes, ToolPath target, bool allowUnweighted, bool overwrite, LimitsSource source, Verbosity level)
    {
        if (PieceExport.Refusal(model, meshes) is { } refusal)
            return Fail($"export: mode piece: {refusal}. Nothing was written.");
        var (piece, copies) = Copies(PieceExport.Select(model, meshes), made);
        return Skinned(piece, target, allowUnweighted, overwrite, source, asPiece: true, copies: copies, level: level);
    }

    private static ModelExportResult Skinned(Model model, ToolPath target, bool allowUnweighted, bool overwrite, LimitsSource source,
        bool asPiece = false, string? copies = null, Verbosity level = Verbosity.Summary)
    {
        static string N(int x) => x.ToString(CultureInfo.InvariantCulture);
        var movesWarning = SkinnedExport.MovesWarning(model);
        model = SkinnedExport.Baked(model);
        var unweighted = SkinnedExport.Unweighted(model);
        if (unweighted.Count > 0 && !allowUnweighted)
        {
            return Fail($"export: {N(unweighted.Sum(u => u.Vertices.Count))} vertices have no weight, and a skinned export needs every vertex weighted: "
                + string.Join("; ", unweighted.Select(u => $"mesh '{u.Mesh}' vertices {string.Join(", ", u.Vertices.Select(N))}"))
                + ". Weight them with set_weights, or pass allow_unweighted: true to bind them to the first root bone for now. Nothing was written.");
        }

        var glb = SkinnedExport.Write(model, target.Stem);
        if (!ToolPaths.Write("export", target, glb.Bytes, out var replaced, out var writeError, overwrite))
            return Fail(writeError!, writeError!.Contains("already exists", StringComparison.Ordinal)
                ? ModelExportFailureKind.Validation
                : ModelExportFailureKind.Unexpected);

        var skeleton = model.Skeleton!;
        var all = model.Meshes.SelectMany(m => m.Mesh.LiveVertices.Select(v => m.Mesh.Vertices[v])).ToList();
        var min = all.Aggregate(Vector3.Min);
        var max = all.Aggregate(Vector3.Max);
        static string F(float x) => x.ToString(CultureInfo.InvariantCulture);
        static string Size(float lo, float hi) => F((float)((double)hi - lo));
        static string Point(Vector3 v) => $"({F(v.X)}, {F(v.Y)}, {F(v.Z)})";

        var summary = $"exported {target.Written(replaced)} {(asPiece ? "as a piece" : "skinned")}: "
            + $"{N(glb.Pieces.Count)} piece(s) {NameList.Quoted(glb.Pieces)}, {N(glb.Materials.Count)} material(s) {NameList.Quoted(glb.Materials)}, "
            + $"{N(skeleton.Bones.Count)} bone(s) {NameList.Quoted(skeleton.Names)}, {N(model.Clips.Count)} clip(s)"
            + (model.Clips.Count > 0 ? " " + NameList.Quoted(model.Clips.Select(c => c.Name)) : "")
            + $", {N(glb.Triangles)} triangles, size {Size(min.X, max.X)} x {Size(min.Y, max.Y)} x {Size(min.Z, max.Z)} m, bounds {Point(min)} to {Point(max)}";
        if (glb.BoundToRoot > 0)
            summary += $"; allow_unweighted: {N(glb.BoundToRoot)} vertices with no weight were bound to the first root bone '{skeleton.Bones[0].Name}'";

        summary += TargetsPart(model) + source.Describe(written: false);
        var warnings = source.Limits.Warnings(model, glb.Triangles, glb.Primitives, wholeBody: !asPiece).ToList();
        warnings.AddRange(GlbExport.UvWarnings(model));
        warnings.AddRange(GlbExport.MaterialUvWarnings(model));
        warnings.AddRange(Copy(copies));
        warnings.AddRange(ClipChecks.Check(model));
        if (movesWarning is not null)
            warnings.Add(movesWarning);
        foreach (var piece in model.Meshes)
            warnings.AddRange(WarningLines(MeshReport.Create(piece.Mesh).Warnings, level).Select(w => $"mesh '{piece.Name}': " + w.ReplaceLineEndings(" ")));
        summary += WarningsSuffix(warnings);
        return Success(summary, target);
    }

    private static string[] Copy(string? copies) => copies is null ? [] : [copies];

    private static (Model Model, string? Warning) Copies(Model model,
        IReadOnlyList<(string Copy, string Material, string Mesh)> made)
    {
        var users = made.Where(c => model.Find(c.Mesh) is { } mesh && Model.MaterialsUsedBy(mesh).Contains(c.Copy))
            .Select(c => (Base: c.Material, c.Copy, c.Mesh)).ToList();
        var several = new List<string>();
        foreach (var g in users.GroupBy(u => u.Base))
        {
            if (g.Select(u => u.Mesh).Distinct().Count() > 1)
            {
                several.Add($"material '{g.Key}' reads the mesh and is used by several meshes, so it is written once per mesh as {NameList.Quoted(g.Select(u => u.Copy).Distinct())}");
                continue;
            }
            var (plain, copy, name) = g.First();
            model = model.WithMaterial(model.Materials.First(m => m.Name == copy) with { Name = plain });
            var mesh = model.Find(name)!;
            var style = mesh.Style!.WithMaterial(mesh.Style.Materials.Where(p => p.Value == copy).Select(p => p.Key), plain);
            model = model.With(name, mesh.WithStyle(style));
        }
        return (model, several.Count == 0 ? null : string.Join("; ", several));
    }

    private static string TargetsPart(Model model)
    {
        var names = model.TargetNames;
        return names.Count == 0 ? "" : $", {names.Count.ToString(CultureInfo.InvariantCulture)} morph target(s) {NameList.Quoted(names)} in glTF target order";
    }

    private static string Materials(string[] names) =>
        names.Length == 1
            ? $"1 material '{names[0]}'"
            : $"{names.Length.ToString(CultureInfo.InvariantCulture)} materials {NameList.Quoted(names)}";

    private static string Summary(PolygonMesh mesh, string[] materialNames, ToolPath target, bool replaced, int triangles,
        string limits, IReadOnlyList<string> limitWarnings, IReadOnlyList<string> uvWarnings, Verbosity level)
    {
        var report = MeshReport.Create(mesh);
        var (min, max) = (report.BoundsMin, report.BoundsMax);
        static string N(float x) => x.ToString(CultureInfo.InvariantCulture);
        static string Size(float lo, float hi) => N((float)((double)hi - lo));
        static string Point(Vector3 v) => $"({N(v.X)}, {N(v.Y)}, {N(v.Z)})";

        var line = $"exported {target.Written(replaced)}: "
            + $"{triangles.ToString(CultureInfo.InvariantCulture)} triangles, {Materials(materialNames)}, "
            + $"size {Size(min.X, max.X)} x {Size(min.Y, max.Y)} x {Size(min.Z, max.Z)} m, bounds {Point(min)} to {Point(max)}"
            + limits;
        var warnings = limitWarnings.Concat(WarningLines(report.Warnings, level)).Select(w => w.ReplaceLineEndings(" ")).Concat(uvWarnings).ToList();
        return line + WarningsSuffix(warnings);
    }
}
