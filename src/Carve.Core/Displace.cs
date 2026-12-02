using System.Numerics;
using static Carve.Core.MeshEdits;
using static Carve.Core.PlaneGeometry;

namespace Carve.Core;

/// <summary>
/// A greyscale height field (T-223): <see cref="Width"/> by <see cref="Height"/> values, row-major with the top row first,
/// texel (x, y) centred at uv ((x + 0.5) / width, (y + 0.5) / height), as <see cref="Baking.BakeImage"/> and M-7's
/// textures are, so uv (0, 0) is the top-left corner.
/// </summary>
public sealed class HeightField
{
    private readonly float[] _values;

    public HeightField(int width, int height, float[] values)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (values.Length != width * height) throw new ArgumentException("one value per texel", nameof(values));
        Width = width;
        Height = height;
        _values = values;
    }

    public int Width { get; }
    public int Height { get; }

    public float this[int x, int y] => _values[y * Width + x];

    /// <summary>Bilinear at <paramref name="uv"/>, wrapping in both directions.</summary>
    public double Sample(Vector2 uv)
    {
        double fx = uv.X * (double)Width - 0.5, fy = uv.Y * (double)Height - 0.5;
        double x0 = Math.Floor(fx), y0 = Math.Floor(fy);
        double tx = fx - x0, ty = fy - y0;
        int ax = Wrap((long)x0, Width), bx = Wrap((long)x0 + 1, Width), ay = Wrap((long)y0, Height), by = Wrap((long)y0 + 1, Height);
        double top = this[ax, ay] * (1 - tx) + this[bx, ay] * tx;
        double bottom = this[ax, by] * (1 - tx) + this[bx, by] * tx;
        return top * (1 - ty) + bottom * ty;
    }

    private static int Wrap(long v, int n) => (int)(((v % n) + n) % n);

    /// <summary>
    /// About how many features (a rise and a fall) the field has across, in the wider of its two directions: the mean,
    /// over rows and over columns, of how often a line crosses the field's mean, halved.
    /// </summary>
    public double FeaturesAcross()
    {
        var mean = _values.Average(v => (double)v);
        double Crossings(int n, Func<int, float> at)
        {
            var count = 0;
            for (var i = 0; i < n; i++)
                if ((at(i) > mean) != (at((i + 1) % n) > mean)) count++;
            return count / 2.0;
        }
        var rows = Enumerable.Range(0, Height).Average(y => Crossings(Width, x => this[x, y]));
        var columns = Enumerable.Range(0, Width).Average(x => Crossings(Height, y => this[x, y]));
        return Math.Max(rows, columns);
    }
}

/// <summary>Where <see cref="Displacement.Displace"/> reads a vertex's height h, 0 to 1.</summary>
public abstract record DisplaceSource;

/// <summary>A height field read at the vertex's UVs; <see cref="Name"/> names it in messages.</summary>
public sealed record FieldSource(HeightField Field, string Name) : DisplaceSource;

/// <summary>
/// Seeded 3D gradient noise summed over <see cref="Octaves"/> (fBm: each octave twice the frequency and half the
/// amplitude of the one before), read at the vertex's position over <see cref="Scale"/> metres, the first octave's cell.
/// </summary>
public sealed record NoiseSource(int Seed, double Scale, int Octaves) : DisplaceSource;

/// <summary>
/// T-274's <c>refine</c>: the selected faces are tessellated before they are displaced, triangles split until the displaced
/// surface is within <see cref="Tolerance"/> metres of the field (sampled at 25 points of each triangle), no edge longer than
/// <see cref="MaxEdge"/> and none split once it is <see cref="MinEdge"/> or shorter (D-9).
/// </summary>
public sealed record Refinement(double Tolerance, double MaxEdge, double MinEdge, double? FeatureLevel = null);

/// <summary>
/// What a displace did beside its edit: the largest offset, in metres, its warnings, and with <see cref="Refinement"/> the
/// triangles left over the tolerance because <c>min_edge</c> stopped them (null without refine).
/// </summary>
public sealed record DisplaceReport(double Largest, IReadOnlyList<string> Warnings, int? OverTolerance = null);

/// <summary>
/// T-223's displace: each selected vertex moves along its vertex normal (or a fixed axis) by
/// <c>amount * (h - midlevel)</c>. Only positions change; ids, faces, UVs, groups and every other layer are kept.
/// </summary>
public static class Displacement
{
    public const int MaxOctaves = 8;

    /// <summary>
    /// Displaces the union of <paramref name="vertices"/> and every corner of <paramref name="faces"/>; the whole mesh's
    /// vertices (those on a live face) when both are null. <paramref name="report"/> is set when the edit succeeds.
    /// </summary>
    public static EditResult Displace(PolygonMesh mesh, IReadOnlyCollection<int>? vertices, DisplaceSource source,
        float amount, float midlevel, Vector3? axis, out DisplaceReport? report, IReadOnlyCollection<int>? faces = null, bool pinBorder = false, Refinement? refine = null)
    {
        report = null;
        var errors = new List<MeshError>();
        if (refine is not null)
        {
            if (!(refine.Tolerance > 0 && double.IsFinite(refine.Tolerance))) errors.Add(new MeshError("refine.tolerance", Invariant($"{refine.Tolerance} is not above 0")));
            if (!(refine.MaxEdge > 0 && double.IsFinite(refine.MaxEdge))) errors.Add(new MeshError("refine.max_edge", Invariant($"{refine.MaxEdge} is not above 0")));
            if (!(refine.MinEdge > 0 && double.IsFinite(refine.MinEdge))) errors.Add(new MeshError("refine.min_edge", Invariant($"{refine.MinEdge} is not above 0")));
            else if (refine.MinEdge > refine.MaxEdge) errors.Add(new MeshError("refine.min_edge", Invariant($"{refine.MinEdge} is above max_edge {refine.MaxEdge}")));
            if (refine.FeatureLevel is { } level && !(level >= 0 && level <= 1)) errors.Add(new MeshError("refine.feature_level", Invariant($"{level} is outside 0 to 1")));
            if (refine.FeatureLevel is not null && source is NoiseSource) errors.Add(new MeshError("refine.feature_level", "needs a graph source: noise has no steps to follow"));
            if (vertices is not null || faces is null) errors.Add(new MeshError("refine", "needs faces or group: refinement cuts faces, not vertices"));
        }
        if (!float.IsFinite(amount)) errors.Add(new MeshError("amount", "is not finite"));
        else if (amount == 0) errors.Add(new MeshError("amount", "is zero: nothing would change"));
        if (!(midlevel >= 0 && midlevel <= 1)) errors.Add(new MeshError("midlevel", Invariant($"{midlevel} is outside 0 to 1")));
        Vector3? direction = null;
        if (axis is { } a)
        {
            if (!float.IsFinite(a.X) || !float.IsFinite(a.Y) || !float.IsFinite(a.Z)) errors.Add(new MeshError("axis", "is not finite"));
            else if (a == Vector3.Zero) errors.Add(new MeshError("axis", "is zero: it gives no direction"));
            else direction = Vector3.Normalize(a);
        }
        if (source is NoiseSource n)
        {
            if (!(n.Scale > 0 && double.IsFinite(n.Scale))) errors.Add(new MeshError("source.noise.scale", Invariant($"{n.Scale} is not above 0")));
            if (n.Octaves < 1 || n.Octaves > MaxOctaves) errors.Add(new MeshError("source.noise.octaves", Invariant($"{n.Octaves} is outside 1 to {MaxOctaves}")));
        }

        var selected = new SortedSet<int>();
        if (vertices is null && faces is null) selected.UnionWith(mesh.LiveFaces.SelectMany(f => mesh.Faces[f].Corners));
        else
        {
            errors.AddRange(UnknownElements(mesh, vertices ?? [], [], faces ?? []));
            selected.UnionWith((vertices ?? []).Where(v => mesh.VertexProblem(v) is null));
            selected.UnionWith((faces ?? []).Where(f => mesh.FaceProblem(f) is null).SelectMany(f => mesh.Faces[f].Corners));
        }
        if (pinBorder && (vertices is not null || faces is null))
            errors.Add(new MeshError("pin_border", "needs faces or group: a selection of vertices, or none, has no border"));
        else if (pinBorder && errors.Count == 0)
            selected.ExceptWith(Border(mesh, faces!));
        // Refinement adds the vertices to move, so an all-border selection is checked after it, on the cut faces.
        if (refine is not null && errors.Count == 0) return Refined(mesh, source, amount, midlevel, direction, out report, faces!, pinBorder, refine);
        if (errors.Count == 0 && selected.Count == 0)
            errors.Add(new MeshError("selection", pinBorder ? "matches no vertex off the border: nothing to displace" : "matches no vertex: nothing to displace"));
        if (errors.Count > 0) return EditResult.Refused(errors);

        var normals = AreaNormals(mesh);

        // A vertex on no face, or whose faces' normals cancel (a two-sided card), has no normal: without an axis it has nowhere to go, so it is left out and named.
        var stranded = direction is null ? selected.Where(v => normals[v] == Vector3.Zero).ToList() : [];
        selected.ExceptWith(stranded);
        if (selected.Count == 0)
            return EditResult.Refused([new MeshError("selection", "matches no vertex with a normal (each is on no face, or its faces face opposite ways): give axis to move them")]);

        var heights = Heights(mesh, selected, source, errors);
        if (errors.Count > 0) return EditResult.Refused(errors);

        var largest = 0.0;
        var moved = new List<KeyValuePair<int, Vector3>>();
        foreach (var v in selected)
        {
            var along = direction ?? Vector3.Normalize(normals[v]);
            var offset = amount * (heights[v] - midlevel);
            largest = Math.Max(largest, Math.Abs(offset));
            moved.Add(KeyValuePair.Create(v, mesh.Vertices[v] + along * (float)offset));
        }

        var result = mesh.Edit(movedVertices: moved);
        var edited = EditResult.From(mesh, result, [.. selected], [], [], []);
        if (edited.Succeeded)
        {
            var warnings = new List<string>();
            if (stranded.Count > 0)
                warnings.Add($"vertices {Listed(stranded)} have no normal (on no face, or their faces face opposite ways) and did not move; give axis to move them");
            if (Coarse(mesh, selected, source) is { } coarse) warnings.Add(coarse);
            report = new DisplaceReport(largest, warnings);
        }
        return edited;
    }

    /// <summary>Normals as taken from the mesh before any vertex moves: each face's unit normal weighted by its area, not normalised.</summary>
    private static Vector3[] AreaNormals(PolygonMesh mesh)
    {
        var normals = new Vector3[mesh.Vertices.Count];
        foreach (var f in mesh.LiveFaces)
        {
            var weighted = mesh.FaceNormal(f) * (float)mesh.FaceArea(f);
            foreach (var v in mesh.Faces[f].Corners) normals[v] += weighted;
        }
        return normals;
    }

    /// <summary>pin_border's fixed vertices: every corner of a live face outside <paramref name="faces"/>.</summary>
    private static IEnumerable<int> Border(PolygonMesh mesh, IEnumerable<int> faces)
    {
        var inside = faces.ToHashSet();
        return mesh.LiveFaces.Where(f => !inside.Contains(f)).SelectMany(f => mesh.Faces[f].Corners);
    }

    /// <summary>
    /// T-274: the faces refined by the displaced field's error (<see cref="Tessellation.Refine"/>), then every corner of them
    /// and their pieces displaced, as one edit. The error reads the same heights as the displacement: noise at the position,
    /// a field at the UV blended from the face's corners; along the axis, or the face's normal.
    /// </summary>
    private static EditResult Refined(PolygonMesh mesh, DisplaceSource source, float amount, float midlevel, Vector3? axis,
        out DisplaceReport? report, IReadOnlyCollection<int> faces, bool pinBorder, Refinement refine)
    {
        report = null;
        var flipped = RefinedCut(mesh, source, amount, midlevel, axis, faces, pinBorder, refine, out var cut, out var over);
        if (!flipped.Succeeded) return flipped;
        List<int> pieces = [.. faces.Concat(cut.NewFaces)];
        var displaced = Displace(flipped.Mesh!, null, source, amount, midlevel, axis, out var moved, pieces, pinBorder);
        if (!displaced.Succeeded) return displaced;
        var warnings = moved!.Warnings.ToList();
        if (over > 0)
            warnings.Add(Invariant($"{over} triangles are still over tolerance {refine.Tolerance:G6} where min_edge {refine.MinEdge:G6} stopped refinement; give a smaller min_edge to follow the field closer"));
        report = moved with { Warnings = warnings, OverTolerance = over };
        var count = mesh.Vertices.Count;
        return EditResult.Made(displaced.Mesh!, [.. displaced.MovedVertices.Where(v => v < count)], cut.NewVertices, cut.NewFaces,
            split: cut.Split);
    }

    /// <summary>
    /// <see cref="Refined"/>'s flat mesh, the one displace then moves: the faces cut (<paramref name="cut"/>, its pieces
    /// <paramref name="faces"/> and the cut's new faces) and their edges flipped; <paramref name="over"/> the triangles min_edge stopped.
    /// </summary>
    internal static EditResult RefinedCut(PolygonMesh mesh, DisplaceSource source, float amount, float midlevel, Vector3? axis,
        IReadOnlyCollection<int> faces, bool pinBorder, Refinement refine, out EditResult cut, out int over)
    {
        double Rise(Vector3 at, Vector2? uv)
        {
            var h = source switch
            {
                NoiseSource noise => Noise.Height(at, noise),
                FieldSource field when uv is { } st => field.Field.Sample(st),
                _ => midlevel, // a face without UVs: the displacement after refuses it and says why
            };
            return amount * (h - midlevel);
        }
        var feature = refine.FeatureLevel is { } level && source is FieldSource fs ? new FeatureSpec(fs.Field, level) : null;
        // T-282: a corner is measured as displace will move it, which only the cut shows (the areas of its pieces weigh its
        // normal, a seam's corners its height): each round measures with the moves the last round's cut gave, until no
        // triangle refine passed with a corner's move other than displace's is over tolerance (or min_edge stopped it). An
        // answer over tolerance is kept from round to round. A flip makes no pair worse, measured the same way.
        var moves = new Dictionary<Vector3, (Vector3 Along, double Rise)>();
        var used = new Dictionary<Vector3, (Vector3 Along, double Rise)>();
        var largest = Math.Abs(amount) * Math.Max(midlevel, 1 - midlevel);
        var measured = new Dictionary<int, Dictionary<((Vector2D, Vector2D, Vector2D) Points, int Flags), bool>>();
        EditResult flipped;
        for (var round = 1; ; round++)
        {
            used.Clear();
            var refining = new Refining(refine.Tolerance, refine.MinEdge, f => axis ?? mesh.FaceNormal(f), Rise, pinBorder, feature)
                { Moved = (at, plain) => used[at] = moves.GetValueOrDefault(at, plain), Measured = measured };
            cut = Tessellation.Refine(mesh, refine.MaxEdge, [.. faces], refining, out over, out var features);
            if (!cut.Succeeded) return cut;
            List<int> pieces = [.. faces.Concat(cut.NewFaces)];
            var pinned = pinBorder ? Border(cut.Mesh!, pieces).ToHashSet() : [];
            // RV-131: the flips are judged under the moves displace will make on this cut, not the last round's.
            Remeasure(cut.Mesh!, pieces, pinned, source, amount, midlevel, axis, moves);
            var worst = Worst(cut.Mesh!, pieces, pinned, Rise, axis, refine.Tolerance, refine.MinEdge, moves, flips: true);
            flipped = HeightFlips.Flip(cut.Mesh!, pieces, pinned, Rise, features, (worst, refine.Tolerance)); // T-275: reading the field on the flat mesh gives what displacing then reading would
            if (!flipped.Succeeded) return flipped;
            Remeasure(flipped.Mesh!, pieces, pinned, source, amount, midlevel, axis, moves);
            // Refine's own triangles, read with the moves displace will make. One wider than min_edge and over tolerance with
            // a corner refine read another move for is one it would have split had it known (RV-130: refine reads a bent
            // face's points on its own triangles, so a triangle refine read with displace's moves is its answer to keep).
            var made = cut.Mesh!;
            var check = Worst(made, pieces, pinned, Rise, axis, refine.Tolerance, refine.MinEdge, moves);
            bool Stale(int v) => used.TryGetValue(made.Vertices[v], out var was) && moves.TryGetValue(made.Vertices[v], out var now)
                && ((now.Along * (float)now.Rise - was.Along * (float)was.Rise).Length() > refine.Tolerance * 1e-3
                    || (now.Along - was.Along).Length() * largest > refine.Tolerance * 1e-3);
            bool Over(int f, IReadOnlyList<int> c) => check(f, [.. c], made.Uvs?.Of(f) is { } u ? [.. u] : null, refine.Tolerance) > refine.Tolerance;
            var left = pieces.Count(f => made.Faces[f].Corners is { Count: 3 } c && Wide(made, c, refine.MinEdge) && c.Any(Stale) && Over(f, c));
            // shortcut: what is still over after MaxRounds is displaced as it stands and counted; raise MaxRounds if it is ever seen.
            if (left == 0 || round == MaxRounds)
            {
                // RV-130: what min_edge stopped, read with the moves displace makes, not refine's answers under earlier ones.
                over = left + pieces.Count(f => made.Faces[f].Corners is { Count: 3 } c && !Wide(made, c, refine.MinEdge) && Over(f, c));
                break;
            }
            foreach (var answers in measured.Values)
                foreach (var key in answers.Where(a => !a.Value).Select(a => a.Key).ToList()) answers.Remove(key);
        }
        return flipped;
    }

    private const int MaxRounds = 8;

    private static int IndexOf(IReadOnlyList<int> corners, int v)
    {
        for (var k = 0; k < corners.Count; k++)
            if (corners[k] == v) return k;
        throw new InvalidOperationException("a vertex not on its face");
    }

    /// <summary>Whether a triangle has an edge longer than min_edge, with room for the mesh's floats.</summary>
    private static bool Wide(PolygonMesh mesh, IReadOnlyList<int> c, double minEdge) =>
        Enumerable.Range(0, 3).Any(k => Vector3.Distance(mesh.Vertices[c[k]], mesh.Vertices[c[(k + 1) % 3]]) > minEdge * (1 + 1e-4));

    /// <summary>
    /// T-282: how far a triangle of <paramref name="mesh"/> (the cut; of face f, its corners and UVs) is from the surface at
    /// worst, measured as refine measures: each corner moved as <paramref name="moves"/> say (by flat position; else along the face by
    /// its own height; a pinned corner unmoved, and the samples on the pinned rim skipped), a point between them along their
    /// directions blended, by the field's height there and the blend of how far each corner's height is from the face's own.
    /// A triangle at min_edge over tolerance only because a corner is pinned is let be, as refine lets it be: its worst is the
    /// one unpinned.
    /// Past the bound it is given the call stops, with an answer past it. Whole answers are kept by the triangle's corners.
    /// </summary>
    private static Func<int, int[], Vector2[]?, double, double> Worst(PolygonMesh mesh, List<int> pieces, IReadOnlySet<int> pinned,
        Func<Vector3, Vector2?, double> rise, Vector3? axis, double tolerance, double minEdge, Dictionary<Vector3, (Vector3 Along, double Rise)> moves,
        bool flips = false)
    {
        static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);
        static (int, int, int) Sorted(int a, int b, int c) => a > b ? Sorted(b, a, c) : b > c ? Sorted(a, c, b) : (a, b, c);
        var inside = pieces.ToHashSet();
        var rim = mesh.LiveFaces.Where(f => !inside.Contains(f))
            .SelectMany(f => mesh.Faces[f].Loop.Select((v, k) => Key(v, mesh.Faces[f].Loop[(k + 1) % mesh.Faces[f].Loop.Count]))).ToHashSet();

        // The worst error of triangle c of face f, read through read; past stop the reading stops with an answer past it.
        double Measure(int f, int[] c, Vector2[]? uvs, double stop, Func<Vector3, Vector2?, double> read)
        {
            var along = axis ?? mesh.FaceNormal(f);
            Span<Vector3D> flat = stackalloc Vector3D[3], dirs = stackalloc Vector3D[3], corner = stackalloc Vector3D[3];
            Span<double> plain = stackalloc double[3], extra = stackalloc double[3];
            for (var k = 0; k < 3; k++) { flat[k] = D(mesh.Vertices[c[k]]); plain[k] = read(mesh.Vertices[c[k]], uvs?[k]); }
            double Off(bool pinning, Span<Vector3D> flat, Span<Vector3D> dirs, Span<Vector3D> corner, Span<double> plain, Span<double> extra)
            {
                for (var k = 0; k < 3; k++)
                {
                    var (dir, height, moving) = pinning && pinned.Contains(c[k]) ? (along, plain[k], false)
                        : moves.TryGetValue(mesh.Vertices[c[k]], out var move) ? (move.Along, move.Rise, true) : (along, plain[k], true);
                    dirs[k] = D(dir);
                    extra[k] = height - plain[k];
                    corner[k] = moving ? flat[k] + D(dir * (float)height) : flat[k];
                }
                var (rab, rbc, rca) = pinning ? (rim.Contains(Key(c[0], c[1])), rim.Contains(Key(c[1], c[2])), rim.Contains(Key(c[2], c[0]))) : (false, false, false);
                var off = 0.0;
                for (var i = 0; i <= 6; i++)
                    for (var j = 0; i + j <= 6; j++)
                    {
                        var k = 6 - i - j;
                        if (i == 6 || j == 6 || k == 6 || (k == 0 && rab) || (i == 0 && rbc) || (j == 0 && rca)) continue;
                        var (wa, wb, wc) = (i / 6.0, j / 6.0, k / 6.0);
                        var p = flat[0] * wa + flat[1] * wb + flat[2] * wc;
                        Vector2? uv = uvs is null ? null : uvs[0] * (float)wa + uvs[1] * (float)wb + uvs[2] * (float)wc;
                        var h = read(new Vector3((float)p.X, (float)p.Y, (float)p.Z), uv) + wa * extra[0] + wb * extra[1] + wc * extra[2];
                        var surface = p + (dirs[0] * wa + dirs[1] * wb + dirs[2] * wc) * h;
                        off = Math.Max(off, Length(surface - (corner[0] * wa + corner[1] * wb + corner[2] * wc)));
                        if (off > stop) return off;
                    }
                return off;
            }
            // A pinned corner's cliff is let be only at min_edge, as refine lets it be (RV-129): a wider ramp to the rim is
            // read as it is. The mesh holds floats: an edge refine left at min_edge reads a little longer.
            var wide = Math.Max(Length(flat[0] - flat[1]), Math.Max(Length(flat[1] - flat[2]), Length(flat[2] - flat[0]))) > minEdge * (1 + 1e-4);
            var worst = Off(true, flat, dirs, corner, plain, extra);
            if (worst > tolerance && !wide && pinned.Count > 0 && Off(false, flat, dirs, corner, plain, extra) is var unpinned && unpinned <= tolerance) worst = unpinned;
            return worst;
        }

        // Every piece, and for the flips both triangles each interior edge's flip would make, read in full in parallel first
        // (as the bakes are): each answer is the same whichever thread reads it, and they are kept in a fixed order.
        var jobs = new List<(int F, int[] C, Vector2[]? Uv)>();
        var triangles = pieces.Where(f => mesh.Faces[f].Corners.Count == 3 && !mesh.Faces[f].HasHoles).ToList();
        foreach (var f in triangles) jobs.Add((f, [.. mesh.Faces[f].Corners], mesh.Uvs?.Of(f) is { } u ? [.. u] : null));
        if (flips)
        {
            var sides = new Dictionary<(int, int), List<int>>();
            foreach (var f in triangles)
            {
                var c = mesh.Faces[f].Corners;
                for (var k = 0; k < 3; k++)
                {
                    var e = Key(c[k], c[(k + 1) % 3]);
                    if (!sides.TryGetValue(e, out var list)) sides[e] = list = [];
                    list.Add(f);
                }
            }
            foreach (var ((a, b), faces) in sides)
            {
                if (faces.Count != 2) continue;
                // As HeightFlips names them: f1 runs p, q, r and f2 runs q, p, s; the flip makes r, p, s and s, q, r.
                var (f1, f2) = (faces[0], faces[1]);
                var (t1, t2) = (mesh.Faces[f1].Corners, mesh.Faces[f2].Corners);
                var i = IndexOf(t1, a);
                var (p, q) = t1[(i + 1) % 3] == b ? (a, b) : (b, a);
                i = IndexOf(t1, p);
                var r = t1[(i + 2) % 3];
                var s = t2[(IndexOf(t2, p) + 1) % 3];
                var (u1, u2) = (mesh.Uvs?.Of(f1), mesh.Uvs?.Of(f2));
                Vector2[]? Uvs(params (IReadOnlyList<Vector2>? Of, IReadOnlyList<int> T, int V)[] at) =>
                    u1 is null || u2 is null ? null : [.. at.Select(x => x.Of![IndexOf(x.T, x.V)])];
                jobs.Add((f1, [r, p, s], Uvs((u1, t1, r), (u1, t1, p), (u2, t2, s))));
                jobs.Add((f1, [s, q, r], Uvs((u2, t2, s), (u1, t1, q), (u1, t1, r))));
            }
        }
        // Read to the tolerance: an answer past it is where a reading to any bound at or under the tolerance stops too.
        var answers = new double[jobs.Count];
        Parallel.For(0, jobs.Count, j => answers[j] = Measure(jobs[j].F, jobs[j].C, jobs[j].Uv, tolerance, rise));
        var known = new Dictionary<(int, int, int), double>();
        var past = new Dictionary<(int, int, int), double>();
        for (var j = 0; j < jobs.Count; j++)
            (answers[j] <= tolerance ? known : past).TryAdd(Sorted(jobs[j].C[0], jobs[j].C[1], jobs[j].C[2]), answers[j]);

        // The triangles the flips make later are read as asked. The edge points of neighbouring triangles are the same
        // points: the field is read once at each (as HeightFlips reads it).
        var risen = new Dictionary<(Vector3, Vector2?), double>();
        double Read(Vector3 at, Vector2? uv) => risen.TryGetValue((at, uv), out var h) ? h : risen[(at, uv)] = rise(at, uv);
        return (f, c, uvs, bound) =>
        {
            var key = Sorted(c[0], c[1], c[2]);
            if (known.TryGetValue(key, out var answer)) return answer;
            var stop = Math.Max(bound, tolerance);
            if (stop == tolerance && past.TryGetValue(key, out var over)) return over;
            var worst = Measure(f, c, uvs, stop, Read);
            if (worst <= stop) known[key] = worst; // an early stop's answer holds only for bounds below it
            return worst;
        };
    }

    /// <summary>
    /// T-282: sets <paramref name="moves"/> to how displace will move each vertex it moves on the cut (the corners of
    /// <paramref name="pieces"/> less <paramref name="pinned"/>), by flat position: a vertex with no normal and no axis stays
    /// (a zero move). A position two vertices share (an unwelded crease) has no move, so each face reads it as its own.
    /// A mesh displace would refuse leaves no moves: it refuses after.
    /// </summary>
    private static void Remeasure(PolygonMesh mesh, List<int> pieces, IReadOnlySet<int> pinned, DisplaceSource source, float amount,
        float midlevel, Vector3? axis, Dictionary<Vector3, (Vector3 Along, double Rise)> moves)
    {
        moves.Clear();
        var corners = pieces.SelectMany(f => mesh.Faces[f].Corners).Where(v => !pinned.Contains(v)).ToHashSet();
        var shared = corners.GroupBy(v => mesh.Vertices[v]).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var errors = new List<MeshError>();
        var heights = Heights(mesh, corners, source, errors);
        if (errors.Count > 0) return;
        var normals = AreaNormals(mesh);
        foreach (var v in corners)
            if (!shared.Contains(mesh.Vertices[v]))
                moves[mesh.Vertices[v]] = axis is null && normals[v] == Vector3.Zero ? (Vector3.Zero, 0.0)
                    : (axis ?? Vector3.Normalize(normals[v]), amount * (heights[v] - midlevel));
    }

    private static Dictionary<int, double> Heights(PolygonMesh mesh, IEnumerable<int> selected, DisplaceSource source, List<MeshError> errors)
    {
        var heights = new Dictionary<int, double>();
        switch (source)
        {
            case NoiseSource noise:
                foreach (var v in selected) heights[v] = Noise.Height(mesh.Vertices[v], noise);
                return heights;
            case FieldSource field:
                if (mesh.Uvs is not { IsEmpty: false } uvs || uvs.MappedFaces.Count == 0)
                {
                    errors.Add(new MeshError("source.graph", "the mesh has no UVs to read the graph at; give it UVs with project_uvs or unwrap first, or displace by noise"));
                    return heights;
                }
                // A vertex on a seam has several UVs: it takes the mean of its samples, so the seam does not tear.
                var sum = new Dictionary<int, (double Total, int Count)>();
                var wanted = selected.ToHashSet();
                foreach (var f in mesh.LiveFaces)
                {
                    if (uvs.Of(f) is not { } corners) continue;
                    var face = mesh.Faces[f];
                    for (var k = 0; k < face.Corners.Count; k++)
                    {
                        var v = face.Corners[k];
                        if (!wanted.Contains(v)) continue;
                        var (total, count) = sum.GetValueOrDefault(v);
                        sum[v] = (total + field.Field.Sample(corners[k]), count + 1);
                    }
                }
                var unmapped = wanted.Where(v => !sum.ContainsKey(v)).Order().ToList();
                if (unmapped.Count > 0)
                {
                    errors.Add(new MeshError("selection", $"vertices {Listed(unmapped)} are on no face with UVs, so the graph cannot be read for them; map their faces (project_uvs, unwrap) or leave them out"));
                    return heights;
                }
                foreach (var (v, (total, count)) in sum) heights[v] = total / count;
                return heights;
            default:
                throw new ArgumentException("an unknown source", nameof(source));
        }
    }

    /// <summary>Up to 10 ids, then how many more.</summary>
    private static string Listed(IReadOnlyList<int> ids) =>
        string.Join(", ", ids.Take(10)) + (ids.Count > 10 ? Invariant($" and {ids.Count - 10} more") : "");

    /// <summary>
    /// A warning when the selected part of the mesh is too coarse for the source to show: fewer than two vertices to a
    /// feature, where a feature is the noise's first cell or one rise and fall of the field across its UVs.
    /// </summary>
    private static string? Coarse(PolygonMesh mesh, IReadOnlySet<int> selected, DisplaceSource source)
    {
        var edges = mesh.Topology.Edges.Where(e => selected.Contains(e.Lo) && selected.Contains(e.Hi)).ToList();
        if (edges.Count == 0) return null;
        switch (source)
        {
            case NoiseSource noise:
            {
                var mean = edges.Average(e => (double)Vector3.Distance(mesh.Vertices[e.Lo], mesh.Vertices[e.Hi]));
                return mean > noise.Scale / 2
                    ? Invariant($"the mesh is too coarse for the noise to show: its edges average {mean:0.###} m, more than half of scale {noise.Scale:0.###} m; subdivide first, or raise scale")
                    : null;
            }
            case FieldSource field:
            {
                var lengths = new List<double>();
                foreach (var f in mesh.LiveFaces)
                {
                    if (mesh.Uvs?.Of(f) is not { } uv) continue;
                    var face = mesh.Faces[f];
                    for (var hole = -1; hole < face.Holes.Count; hole++)
                    {
                        var loop = face.LoopAt(hole);
                        for (var i = 0; i < loop.Count; i++)
                        {
                            int a = loop[i], b = loop[(i + 1) % loop.Count];
                            if (selected.Contains(a) && selected.Contains(b))
                                lengths.Add(Vector2.Distance(uv[face.CornerAt(hole, i)], uv[face.CornerAt(hole, (i + 1) % loop.Count)]));
                        }
                    }
                }
                if (lengths.Count == 0) return null;
                var across = 1 / lengths.Average();
                var features = field.Field.FeaturesAcross();
                return across < 2 * features
                    ? Invariant($"the mesh is too coarse for {field.Name} to show: about {across:0.#} vertices across its UVs, for about {features:0.#} features across the output; subdivide first")
                    : null;
            }
            default:
                return null;
        }
    }
}

/// <summary>
/// Seeded 3D gradient noise (Perlin's improved noise, gradients from an integer hash of the lattice point and the seed),
/// in double, so a seed and a position give the same value on every machine. No <see cref="System.Random"/>.
/// </summary>
public static class Noise
{
    /// <summary>The fBm of <paramref name="source"/> at <paramref name="p"/> mapped to 0 to 1: 0.5 + sum / (2 * the amplitudes' sum), clamped.</summary>
    public static double Height(Vector3 p, NoiseSource source)
    {
        double sum = 0, amplitude = 1, total = 0, frequency = 1 / source.Scale;
        for (var o = 0; o < source.Octaves; o++)
        {
            var seed = Mix((uint)source.Seed + (uint)o * 0x9E3779B9u);
            // Each octave is shifted off the lattice by its own fraction, so a lattice point (where gradient noise is 0) is not one in every octave.
            var shift = (seed & 0xFFFF) / 65536.0 + 0.5;
            sum += amplitude * Gradient(p.X * frequency + shift, p.Y * frequency + shift * 1.3, p.Z * frequency + shift * 1.7, seed);
            total += amplitude;
            amplitude *= 0.5;
            frequency *= 2;
        }
        return Math.Clamp(0.5 + sum / (2 * total), 0, 1);
    }

    /// <summary>Gradient noise at (x, y, z), about -1 to 1, 0 at every lattice point.</summary>
    public static double Gradient(double x, double y, double z, uint seed)
    {
        double fx = Math.Floor(x), fy = Math.Floor(y), fz = Math.Floor(z);
        int ix = (int)fx, iy = (int)fy, iz = (int)fz;
        double dx = x - fx, dy = y - fy, dz = z - fz;
        double u = Fade(dx), v = Fade(dy), w = Fade(dz);
        double Corner(int cx, int cy, int cz) => Dot(Hash(ix + cx, iy + cy, iz + cz, seed), dx - cx, dy - cy, dz - cz);
        double Lerp(double a, double b, double t) => a + (b - a) * t;
        return Lerp(
            Lerp(Lerp(Corner(0, 0, 0), Corner(1, 0, 0), u), Lerp(Corner(0, 1, 0), Corner(1, 1, 0), u), v),
            Lerp(Lerp(Corner(0, 0, 1), Corner(1, 0, 1), u), Lerp(Corner(0, 1, 1), Corner(1, 1, 1), u), v), w);
    }

    private static double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);

    /// <summary>One of the twelve cube-edge gradients (Perlin 2002), dotted with (x, y, z).</summary>
    private static double Dot(uint h, double x, double y, double z) => (h % 12) switch
    {
        0 => x + y, 1 => -x + y, 2 => x - y, 3 => -x - y,
        4 => x + z, 5 => -x + z, 6 => x - z, 7 => -x - z,
        8 => y + z, 9 => -y + z, 10 => y - z, _ => -y - z,
    };

    private static uint Hash(int x, int y, int z, uint seed) =>
        Mix(seed ^ ((uint)x * 0x8DA6B343u) ^ ((uint)y * 0xD8163841u) ^ ((uint)z * 0xCB1AB31Fu));

    private static uint Mix(uint h)
    {
        h ^= h >> 16; h *= 0x7FEB352Du;
        h ^= h >> 15; h *= 0x846CA68Bu;
        h ^= h >> 16;
        return h;
    }
}
