using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Carve.Core;
using Carve.Graphs;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Patina.Graphs;
using Patina.Graphs.Evaluation;
using Patina.Graphs.Imaging;
using Patina.Graphs.Nodes;
using static Carve.Server.MeshToolSupport;

namespace Carve.Server;

/// <summary>T-223: displace, an edit that moves vertices along their normals by a Patina greyscale output or seeded noise.</summary>
public sealed class DisplaceTool(ModelStore store, ToolFolder toolFolder)
{
    public const string Example = """{"source":{"noise":{"seed":7,"scale":0.35,"octaves":5}},"amount":0.6}""";

    public const string Text =
        "Roughens a mesh in its geometry: moves each selected vertex along its vertex normal (its faces' normals weighted by area, taken before any vertex moves) by amount x (h - midlevel), where h is a height 0 to 1, as one edit that one undo takes back. "
        + "Meant for a mesh with vertices to spare (subdivide it first): a rock, a cliff, bark, a dented hull. "
        + "source is one of: {graph, output}, a Patina .texgraph file (absolute or relative to carve's working directory) and one of its greyscale outputs (default height), evaluated at the graph's own size and sampled bilinearly at the vertex's UVs, wrapping; a vertex on a UV seam takes the mean of its corners' samples, so the seam does not tear; the mesh needs UVs (project_uvs or unwrap). "
        + "Or {noise: {seed, scale, octaves}}: seeded 3D gradient noise summed over octaves (1 to 8, default 4; each twice the detail at half the strength) at the vertex's position in the mesh's own coordinates, scale the size in metres of the largest bumps (default 1), seed a whole number from -2147483648 to 2147483647 (default 0); it needs no UVs and has no seams, and the same arguments always give the same positions. "
        + "amount is in metres and may be negative (dents instead of bumps); midlevel (0 to 1, default 0.5) is the height that does not move; axis [x, y, z], when given, replaces every normal with that one direction (for terrain). "
        + "Give vertices, faces (every corner) or group (a face group from define_group) to displace part of the mesh, or none of them for every vertex. "
        + "pin_border (boolean, default false), with faces or group, leaves every vertex that is also a corner of a face outside them where it is, so the faces round a worn patch stay flat and unmoved and the patch's edge stays crisp; with vertices, or with no selection, it is an error (there is no border), and moved and largest count only the vertices that moved. "
        + "refine {tolerance, max_edge, min_edge} (metres; with faces or group) cuts those faces into triangles first, in the same edit, so the vertices go where the heights have detail: none longer than max_edge, split until the displaced surface is within tolerance of the heights, none split once min_edge or shorter; the border is shared with neighbours as tessellate does, then edges are flipped to run along ridges (no vertex added); e.g. {\"tolerance\":0.005,\"max_edge\":0.25,\"min_edge\":0.02}; feature_level (0 to 1, graph only) also puts the graph's contour at that height on mesh edges, for hard steps. "
        + "Ids, faces, UVs, groups, colours and weights are kept; without refine only positions change. A vertex with no normal (on no face, or its faces facing opposite ways) stays without axis, and a warning names it. "
        + "Returns JSON with moved (the vertices moved) and largest (the largest offset in metres) beside the usual edit fields; every error is a tool error that changes nothing. "
        + "Needs a mesh, from define_mesh or open, first; when the model has several meshes, mesh names the one to displace. "
        + PartSpaceText
        + "Worked example on define_mesh's unit cube after subdivide levels 3, a rough boulder:\n"
        + ExampleMarker + Example + "\n"
        + """More: help {"tool":"displace"} gives the result fields, refine's rules, graphs that read the mesh and every error.""";

    /// <summary>What left the description (T-236), in the same words: <c>help {"tool":"displace"}</c> returns it.</summary>
    public const string Reference =
        "A graph that reads the mesh (mesh_curvature, mesh_occlusion, mesh_mask, mesh_position, in it or a nested file) is evaluated on the mesh being displaced as it is before any vertex moves, as the normals are: on its UV layout at the graph's size, occlusion cast against every mesh of the model, so a wear output raises or sinks the edges it finds; a second displace reads the moved mesh. "
        + "refine (T-274): the faces are first tessellated at max_edge as tessellate does; then each triangle is sampled at 25 points spread evenly over it (its edge midpoints and centre among them), and where the displaced surface there is more than tolerance from the flat triangle through its displaced corners, its longest edge above min_edge is split at its midpoint, the triangulation kept constrained Delaunay, until none is left. The error is read as the displacement moves each point (T-282): a corner along axis or its vertex's normal (each face's weighted by its area, as displace takes it after the cut, so a border vertex shared with an unselected side moves out as well as up) by its height (noise at the position; a graph at its UV, a seam vertex's the mean over its corners); a point between corners along their directions blended, by the height at its UV blended from the face's corners plus the blend of how far each corner's height is from the face's own. The normals and a seam's mean depend on the cut, so the cut is made again with the moves the last one gave while a triangle wider than min_edge, read with a move other than displace's, is over tolerance; after 8 such cuts what is left over is counted. over_tolerance counts the triangles of the cut, before the flips, over tolerance under the moves displace makes. A point split on the selection's border goes into the neighbour's loop and the neighbour is not otherwise changed; with pin_border such points stay on the neighbour's plane, and the error reads the border where it stays, so the triangles beside it split until the drop to it is within tolerance or min_edge wide. refine.feature_level (T-276, 0 to 1, a graph source only; noise refuses it) traces the graph's contour at that height in UV space over each selected face, maps it onto the face through its own triangles, simplifies it to within tolerance with no segment shorter than min_edge, and inserts it as constraint edges before refinement, so a hard step's outline lies on mesh edges instead of a sawtooth slope; where it meets the selection's border the point goes into the neighbour's loop, as tessellate's do. Then (T-275) each pair of triangles in the selection sharing an interior edge that makes a convex quad takes the diagonal whose two triangles fit the heights better (read at both diagonals' midpoints, the four candidate triangles' centres and the quad's centre) when that keeps the pair within tolerance, read as above under the moves displace makes on the cut before the flips (a flip's own change to the normals is not read again), or, for a pair already over it, no worse (T-282); the drop to a pinned border is excused only at min_edge, as refine excuses it, so a flip never widens it into a ramp, repeated until no flip helps, so a ridge or valley crossing the lattice at an angle follows edges, with no vertex added; border edges of the selection, feature lines, hard edges, seams and edges between faces of different colour, material or group never flip, and the flips are part of the same edit and undo step. The pieces are displaced with the faces, so every new vertex is in created, not moved. The same budget as tessellate holds: refused before any work when the start at max_edge is predicted over 200,000 new vertices, and refused, nothing changed, when refinement makes more than 200,000 (give a larger tolerance or min_edge). "
        + "Worked example on define_mesh's unit cube, its top (face 3, +y) roughened with dense vertices only where the bumps need them and its sides unmoved: {\"source\":{\"noise\":{\"seed\":7,\"scale\":0.2,\"octaves\":3}},\"amount\":0.1,\"faces\":[3],\"pin_border\":true,\"refine\":{\"tolerance\":0.005,\"max_edge\":0.25,\"min_edge\":0.02}}. "
        + "Returns JSON {vertices, faces, edges, closed, bounds:{min,max}, warnings:[], created:{vertices:{first, count}, faces:{first, count}}, deleted:{vertices:[], faces:[]}, split: [] without refine, with it the faces cut as tessellate reports them ({count, first} with the first 10 at summary, the whole list at full), moved: the vertices moved, {count, first: the first 10 ids, ascending} at the default summary verbosity and the whole ascending id list at full, largest: the largest offset in metres, and with refine over_tolerance: the triangles left over tolerance because min_edge stopped them, leaving out those over only because a corner is on a pinned border, with a warning when there are any}; "
        + "a kind of warning past 3 is one line, as in every report, and a warning says when the mesh is too coarse for the source to show (fewer than two vertices to a bump). "
        + "Errors, each a tool error that changes nothing: no source, or both graph and noise; a graph file that is missing (the error lists the .texgraph files in its folder), will not read or has faults; an output the graph has not, or a colour one; a mesh without UVs for a graph; for a graph that reads the mesh, overlapping UVs or a mesh_mask naming a group or material the mesh lacks; amount missing or zero; midlevel outside 0 to 1; a zero axis; octaves outside 1 to 8; scale not above 0; an unknown vertex, face or group; a selection that matches no vertex; a face that would cross itself; the selection's edges did not settle (give a larger min_edge); refine not an object, a key it does not take, tolerance, max_edge or min_edge missing or not above 0, min_edge above max_edge, feature_level not a number, outside 0 to 1, or given with a noise source, refine with vertices or with no faces or group, or over the budget; pin_border with vertices or with no selection.";

    public static McpServerTool Create() => MeshToolSupport.Create<DisplaceTool>("displace", Text, WithVerbosity(WithMesh(new JsonObject
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["source"] = new JsonObject
            {
                ["description"] = "Where the heights come from: {\"graph\": \"rock.texgraph\", \"output\": \"height\"} or {\"noise\": {\"seed\": 0, \"scale\": 1, \"octaves\": 4}}.",
                ["type"] = "object",
            },
            ["amount"] = new JsonObject { ["description"] = "Metres moved for a height of 1 above midlevel; negative dents.", ["type"] = "number" },
            ["midlevel"] = new JsonObject { ["description"] = "The height, 0 to 1, that stays where it is; default 0.5.", ["type"] = "number", ["minimum"] = 0, ["maximum"] = 1 },
            ["axis"] = new JsonObject
            {
                ["description"] = "A fixed direction [x, y, z] to move along in place of each vertex's normal.",
                ["type"] = "array",
                ["items"] = new JsonObject { ["type"] = "number" },
                ["minItems"] = 3,
                ["maxItems"] = 3,
            },
            ["pin_border"] = new JsonObject { ["description"] = "With faces or group: a vertex also on a face outside them does not move; default false.", ["type"] = "boolean" },
            ["vertices"] = new JsonObject { ["description"] = "Vertex ids to displace.", ["type"] = "array", ["items"] = new JsonObject { ["type"] = "integer" } },
            ["faces"] = new JsonObject { ["description"] = "Face ids whose corners to displace.", ["type"] = "array", ["items"] = new JsonObject { ["type"] = "integer" } },
            ["group"] = new JsonObject { ["description"] = "A face group from define_group whose corners to displace.", ["type"] = "string" },
            ["refine"] = new JsonObject
            {
                ["description"] = "With faces or group: tessellate them first, denser where the field has detail: {\"tolerance\": metres, \"max_edge\": metres, \"min_edge\": metres, \"feature_level\": 0 to 1, graph only, optional}.",
                ["type"] = "object",
            },
        },
        ["required"] = new JsonArray("source", "amount"),
    })), "source.graph");

    public CallToolResult Run(RequestContext<CallToolRequestParams> context, JsonElement? source = null, JsonElement? amount = null,
        JsonElement? midlevel = null, JsonElement? axis = null, JsonElement? vertices = null, JsonElement? faces = null,
        JsonElement? group = null, JsonElement? pin_border = null, JsonElement? refine = null, JsonElement? mesh = null, JsonElement? verbosity = null)
    {
        const string tool = "displace";
        var errors = UnknownArguments(tool, context, "source", "amount", "midlevel", "axis", "vertices", "faces", "group", "pin_border", "refine", "mesh", "verbosity");
        var level = ReadVerbosity(verbosity, errors);
        var name = MeshName(mesh, errors);
        var by = Number("amount", amount, errors);
        var mid = Number("midlevel", midlevel, errors, required: false) ?? 0.5f;
        Vector3? direction = Absent(axis) ? null : Vec3("axis", axis, errors);
        var v = Ids("vertices", vertices, errors);
        var f = Ids("faces", faces, errors);
        var pin = OptionalBool("pin_border", pin_border, errors);
        var groupName = OptionalString("group", group, errors);
        if (groupName is not null && (v is not null || f is not null)) errors.Add("group: give group, or vertices and faces, not both");
        var from = Source(source, errors);
        var refinement = Refine(refine, errors);
        if (errors.Count > 0) return Failed(tool, errors);

        DisplaceReport? report = null;
        var before = (Vertices: 0, Faces: 0);
        string? noGroup = null, onMesh = null;
        var snapshot = store.Edit(tool, name, (model, target) =>
            {
                before = (target.Mesh.Vertices.Count, target.Mesh.Faces.Count);
                var selected = FacesOrGroup(target.Mesh, f, groupName, ref noGroup);
                EditResult By(DisplaceSource heights) => Displacement.Displace(target.Mesh, v, heights, by!.Value, mid, direction, out report, selected, pin, refinement);
                if (from is not MeshReadingGraph g) return By(from!);
                // Every other check first, on a stand-in field, so a wrong argument is told before the mesh's maps are baked under the lock.
                var dry = By(Blank(g, mid));
                if (!dry.Succeeded) return dry;
                var heights = OnMesh(g, model, target, ref onMesh);
                // A graph that would not evaluate on this mesh selects nothing, so the edit is refused and onMesh says why.
                return onMesh is null ? By(heights)
                    : Displacement.Displace(target.Mesh, [], heights, by!.Value, mid, direction, out report);
            },
            out var result, out var problem);
        if (problem is not null) return Failed(tool, [problem]);
        if (onMesh is not null) return Failed(tool, [onMesh]);
        if (noGroup is not null) return Failed(tool, [noGroup]);
        if (snapshot is null) return Error($"{tool}: " + NoMesh);
        if (!result!.Succeeded) return Failed(tool, result.Errors.Select(x => x.ToString()));

        var edited = snapshot.Model.Find(name ?? snapshot.Model.Meshes[0].Name)!;
        var body = Report(edited, level);
        body["warnings"] = WarningLines(MeshReport.Create(edited).Warnings, level).Concat(report!.Warnings).ToArray();
        body["created"] = new
        {
            vertices = new { first = before.Vertices, count = result.NewVertices.Count },
            faces = new { first = before.Faces, count = result.NewFaces.Count },
        };
        body["deleted"] = Deleted(result.Deleted);
        body["split"] = Split(result.Split, level);
        body["moved"] = Moved(result.MovedVertices, level);
        body["largest"] = Math.Round(report.Largest, 6);
        if (report.OverTolerance is { } over) body["over_tolerance"] = over;
        return Quiet(Ok(body), level);
    }

    /// <summary>The source argument as a <see cref="DisplaceSource"/>: a graph's output read into a height field, or noise.</summary>
    private DisplaceSource? Source(JsonElement? value, List<string> errors)
    {
        if (Absent(value))
        {
            errors.Add("source: required but missing; give {\"graph\": ..., \"output\": ...} or {\"noise\": {...}}");
            return null;
        }
        var x = value!.Value;
        if (x.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"source: expected an object, got {Describe(x)}");
            return null;
        }
        var keys = x.EnumerateObject().Select(p => p.Name).ToList();
        foreach (var k in keys.Where(k => k is not ("graph" or "output" or "noise")))
            errors.Add($"source.{k}: source takes graph and output, or noise");
        var hasGraph = x.TryGetProperty("graph", out var graph);
        var hasNoise = x.TryGetProperty("noise", out var noise);
        if (hasGraph == hasNoise)
        {
            errors.Add(hasGraph ? "source: give graph or noise, not both" : "source: give graph (and output, default height) or noise");
            return null;
        }
        if (hasNoise)
        {
            if (x.TryGetProperty("output", out _)) errors.Add("source.output: output goes with graph, not noise");
            return Noise(noise, errors);
        }
        x.TryGetProperty("output", out var output);
        return Graph(graph, output, errors);
    }

    /// <summary>T-274's refine argument, {tolerance, max_edge, min_edge}, all required; their ranges are the Core's to check.</summary>
    private static Refinement? Refine(JsonElement? value, List<string> errors)
    {
        if (Absent(value)) return null;
        var x = value!.Value;
        if (x.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"refine: expected an object {{tolerance, max_edge, min_edge}}, got {Describe(x)}");
            return null;
        }
        var before = errors.Count;
        foreach (var p in x.EnumerateObject().Where(p => p.Name is not ("tolerance" or "max_edge" or "min_edge" or "feature_level")))
            errors.Add($"refine.{p.Name}: refine takes tolerance, max_edge, min_edge and feature_level");
        double Metres(string key)
        {
            if (!x.TryGetProperty(key, out var n) || n.ValueKind == JsonValueKind.Null) errors.Add($"refine.{key}: required but missing");
            else if (n.ValueKind == JsonValueKind.Number && double.IsFinite(n.GetDouble())) return n.GetDouble();
            else errors.Add($"refine.{key}: expected a number of metres, got {(n.ValueKind == JsonValueKind.Number ? n.GetRawText() : Describe(n))}");
            return 0;
        }
        double? FeatureLevel()
        {
            if (!x.TryGetProperty("feature_level", out var n) || n.ValueKind == JsonValueKind.Null) return null;
            if (n.ValueKind == JsonValueKind.Number && double.IsFinite(n.GetDouble())) return n.GetDouble();
            errors.Add($"refine.feature_level: expected a number from 0 to 1, got {(n.ValueKind == JsonValueKind.Number ? n.GetRawText() : Describe(n))}");
            return null;
        }
        var refine = new Refinement(Metres("tolerance"), Metres("max_edge"), Metres("min_edge"),
            FeatureLevel());
        return errors.Count == before ? refine : null;
    }

    private static NoiseSource? Noise(JsonElement noise, List<string> errors)
    {
        if (noise.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"source.noise: expected an object {{seed, scale, octaves}}, got {Describe(noise)}");
            return null;
        }
        var before = errors.Count;
        foreach (var p in noise.EnumerateObject().Where(p => p.Name is not ("seed" or "scale" or "octaves")))
            errors.Add($"source.noise.{p.Name}: noise takes seed, scale and octaves");
        int Whole(string key, int fallback)
        {
            if (!noise.TryGetProperty(key, out var n) || n.ValueKind == JsonValueKind.Null) return fallback;
            if (n.ValueKind == JsonValueKind.Number && n.TryGetInt32(out var i)) return i;
            errors.Add($"source.noise.{key}: expected a whole number from {int.MinValue} to {int.MaxValue}, got {n.GetRawText()}");
            return fallback;
        }
        var seed = Whole("seed", 0);
        var octaves = Whole("octaves", 4);
        var scale = 1.0;
        if (noise.TryGetProperty("scale", out var s) && s.ValueKind != JsonValueKind.Null)
        {
            if (s.ValueKind == JsonValueKind.Number && double.IsFinite(s.GetDouble())) scale = s.GetDouble();
            else errors.Add($"source.noise.scale: expected a finite number of metres, got {(s.ValueKind == JsonValueKind.Number ? s.GetRawText() : Describe(s))}");
        }
        return errors.Count == before ? new NoiseSource(seed, scale, octaves) : null;
    }

    /// <summary>A graph with a mesh node: evaluated by <see cref="OnMesh"/> on the mesh being displaced, under the store's lock.</summary>
    private sealed record MeshReadingGraph(string Path, string Output) : DisplaceSource;

    /// <summary>
    /// <paramref name="graph"/>'s output evaluated on <paramref name="target"/> as it is now, before the displace moves it (T-236): the mesh
    /// nodes bound to a <see cref="MeshBakeSource"/> of it in <paramref name="model"/>. A problem goes in <paramref name="problem"/>, in
    /// <see cref="GraphSlotProblem"/>'s wording, with a stand-in field returned.
    /// </summary>
    private static DisplaceSource OnMesh(MeshReadingGraph graph, Model model, NamedMesh target, ref string? problem)
    {
        try
        {
            var registry = MeshNodes.Register(NodeRegistry.BuiltIn, new MeshBakeSource(model, target.Name));
            var read = TexGraphFile.ReadFile(graph.Path, registry);
            if (read.Graph is not { } loaded) throw new GraphSlotException($"the graph file '{graph.Path}' cannot be read: {read.Error}");
            var evaluator = new GraphEvaluator(loaded, registry);
            // The file was read once already; if it changed since, the output may be gone or no longer grey.
            if (!evaluator.Has(graph.Output) || evaluator.KindOf(graph.Output) != PortKind.Grey)
                throw new GraphOutputException($"the graph file '{graph.Path}' changed while displace read it: it has no greyscale output '{graph.Output}' now");
            return Field(evaluator, loaded.Size, graph.Output);
        }
        catch (Exception e) when (GraphSlotProblem.IsCause(e) || e is UnauthorizedAccessException)
        {
            problem = GraphSlotProblem.Of("source.graph", e);
            return Blank(graph, 0.5f);
        }
    }

    /// <summary>
    /// A one-texel stand-in of <paramref name="height"/> for a graph not yet evaluated on the mesh. At midlevel it moves no vertex, so
    /// the dry run of the other checks refuses nothing the real displace would make (RV-109).
    /// </summary>
    private static FieldSource Blank(MeshReadingGraph graph, float height) => new(new HeightField(1, 1, [height]), graph.Output);

    /// <summary><paramref name="output"/> evaluated at <paramref name="size"/> into a height field.</summary>
    private static FieldSource Field(GraphEvaluator evaluator, int size, string output)
    {
        var values = new float[size * size];
        evaluator.Evaluate(output, size, tile =>
        {
            for (var y = tile.Rect.Y; y < tile.Rect.Bottom; y++)
                tile.Row(y).CopyTo(values.AsSpan(y * size + tile.Rect.X, tile.Rect.Width));
        });
        return new FieldSource(new HeightField(size, size, values), output);
    }

    private DisplaceSource? Graph(JsonElement graph, JsonElement output, List<string> errors)
    {
        if (graph.ValueKind != JsonValueKind.String)
        {
            errors.Add($"source.graph: expected a .texgraph path, got {Describe(graph)}");
            return null;
        }
        var outputName = "height";
        if (output.ValueKind == JsonValueKind.String) outputName = output.GetString()!;
        else if (output.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
        {
            errors.Add($"source.output: expected an output's name, got {Describe(output)}");
            return null;
        }

        var target = ToolPaths.Resolve("displace", graph.GetString(), TexGraphFile.Extension, out var pathError, toolFolder.Directory, verb: "reads");
        if (target is null)
        {
            errors.Add("source.graph: " + pathError!["displace: ".Length..]);
            return null;
        }
        if (!File.Exists(target.FullPath))
        {
            errors.Add("source.graph: " + DefineMaterialTool.Missing(target, TexGraphFile.Extension));
            return null;
        }

        TexGraphReadResult read;
        try
        {
            read = TexGraphFile.ReadFile(target.FullPath, GraphSlotBake.Unbound);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            errors.Add($"source.graph: {target.FullPath} could not be read: {e.Message}");
            return null;
        }
        if (read.Graph is not { } loaded)
        {
            errors.Add($"source.graph: {target.FullPath} is not a texture graph: {read.Error}");
            return null;
        }
        if (read.Faults.Count > 0)
        {
            errors.Add($"source.graph: {target.FullPath} has {read.Faults.Count.ToString(CultureInfo.InvariantCulture)} fault(s), so it does not evaluate: "
                + string.Join("; ", read.Faults.Select(x => x.Message)) + "; fix them in patina");
            return null;
        }

        var evaluator = new GraphEvaluator(loaded, GraphSlotBake.Unbound);
        if (!evaluator.Has(outputName))
        {
            errors.Add($"source.output: {target.FileName} has no {outputName} output; it has {string.Join(", ", evaluator.Outputs)}");
            return null;
        }
        if (evaluator.KindOf(outputName) != PortKind.Grey)
        {
            var greys = evaluator.Outputs.Where(o => evaluator.KindOf(o) == PortKind.Grey).ToList();
            errors.Add($"source.output: {outputName} is a colour output, and displace needs a greyscale one; "
                + (greys.Count > 0 ? $"{target.FileName}'s greyscale outputs are {string.Join(", ", greys)}" : $"{target.FileName} has none"));
            return null;
        }

        bool readsMesh;
        try
        {
            readsMesh = GraphSlotBake.Read(target.FullPath).ReadsMesh;
        }
        catch (GraphSlotException e)
        {
            errors.Add("source.graph: " + GraphSlotProblem.Cause(e));
            return null;
        }
        return readsMesh ? new MeshReadingGraph(target.FullPath, outputName) : Field(evaluator, loaded.Size, outputName);
    }
}
