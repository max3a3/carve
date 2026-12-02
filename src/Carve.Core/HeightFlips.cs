using System.Numerics;

namespace Carve.Core;

/// <summary>
/// T-275: data-dependent triangulation (Dyn, Levin and Rippa, 1990) of a refined displace. For each pair of triangles that
/// share an interior edge and form a convex quad in one plane, the diagonal whose two triangles fit the displacement
/// better is kept, so a ridge or valley that crosses the lattice at an angle runs along edges. No vertex is added. A border
/// edge of the selection, a hard edge, a seam, a feature line's edge (T-276), and an edge between faces of different colour,
/// material or group never flip.
/// The fit is read on the flat mesh, where the rise at a corner is what displacement will give it (0 at a pinned corner).
/// </summary>
internal static class HeightFlips
{
    private const int MaxPasses = 64;

    // Quad corners A B C D; sample points as weights over them: the two diagonals' midpoints, the four candidate triangles'
    // centres, and the quad's centre.
    private static readonly double[][] Samples =
    [
        [.5, 0, .5, 0], [0, .5, 0, .5],
        [1 / 3.0, 1 / 3.0, 1 / 3.0, 0], [1 / 3.0, 0, 1 / 3.0, 1 / 3.0], [1 / 3.0, 1 / 3.0, 0, 1 / 3.0], [0, 1 / 3.0, 1 / 3.0, 1 / 3.0],
        [.25, .25, .25, .25],
    ];

    /// <summary>
    /// Flips among <paramref name="pieces"/> (the selected faces and what refinement cut them into). <paramref name="rise"/>
    /// is the displacement at a position and UV along the shared direction; <paramref name="pinned"/> are the vertices that stay;
    /// <paramref name="kept"/> the edges (lower id first) that never flip, a feature line's; <paramref name="error"/>, when
    /// given, refine's measure of a triangle (of the face the quad's first triangle is, its corners, its UVs, and a bound past
    /// which the answer is only that it is past it) and its tolerance (T-282): a flip is made only when its two triangles' worst error is within the larger of the tolerance and the worst of
    /// the two it replaces, so a pair within tolerance stays within it.
    /// </summary>
    public static EditResult Flip(PolygonMesh mesh, IEnumerable<int> pieces, IReadOnlySet<int> pinned, Func<Vector3, Vector2?, double> rise,
        IReadOnlySet<(int, int)>? kept = null, (Func<int, int[], Vector2[]?, double, double> Worst, double Tolerance)? error = null)
    {
        var tris = new Dictionary<int, int[]>();
        var uvs = new Dictionary<int, Vector2[]?>();
        var keys = new Dictionary<int, string>();
        foreach (var f in pieces.Distinct())
        {
            if (mesh.FaceProblem(f) is not null || mesh.Faces[f] is not { Corners.Count: 3, HasHoles: false } face) continue;
            tris[f] = [.. face.Corners];
            uvs[f] = mesh.Uvs?.Of(f) is { } c ? [.. c] : null;
            keys[f] = FaceStyle.KeyOf(mesh.Style, f);
        }

        var uses = new Dictionary<(int, int), List<int>>();
        foreach (var f in mesh.LiveFaces)
        {
            var loop = mesh.Faces[f].Loop;
            for (var k = 0; k < loop.Count; k++) Edge(uses, loop[k], loop[(k + 1) % loop.Count]).Add(f);
        }

        // RV-126: the field is read again at the same points (corners, shared midpoints, both diagonals' samples); it is pure.
        var risen = new Dictionary<(Vector3, Vector2?), double>();
        var field = rise;
        rise = (at, uv) => risen.TryGetValue((at, uv), out var h) ? h : risen[(at, uv)] = field(at, uv);
        var changed = new SortedSet<int>();
        var fits = new Dictionary<FitKey, bool>();
        var asked = new Dictionary<(int, int), Asked>();
        // RV-126: each pass visits the edges in order, as a pass over every edge between two pieces would, but only those whose
        // answer may have changed: a triangle of theirs flipped, or the diagonal they wait for went. An edge dirtied ahead of
        // the pass's place that was there when the pass began is visited in this pass; any other, in the next.
        var order = Comparer<(int, int)>.Default;
        var now = new SortedSet<(int, int)>(uses.Where(u => u.Value.Count == 2 && tris.ContainsKey(u.Value[0]) && tris.ContainsKey(u.Value[1])).Select(u => u.Key));
        var later = new SortedSet<(int, int)>();
        var waiting = new Dictionary<(int, int), HashSet<(int, int)>>();
        void Wait((int, int) diagonal, (int, int) edge) => (waiting.TryGetValue(diagonal, out var w) ? w : waiting[diagonal] = []).Add(edge);
        for (var pass = 0; pass < MaxPasses; pass++)
        {
            var flipped = false;
            var (fresh, gone) = (new HashSet<(int, int)>(), new HashSet<(int, int)>()); // made in this pass and not there at its start; there at its start and since removed
            while (now.Count > 0)
            {
                var edge = now.Min;
                now.Remove(edge);
                if (!uses.TryGetValue(edge, out var pair) || pair.Count != 2) continue;
                int f1 = pair[0], f2 = pair[1];
                if (!tris.ContainsKey(f1) || !tris.ContainsKey(f2) || keys[f1] != keys[f2]) continue;
                if (mesh.Shade?.IsHard(edge.Item1, edge.Item2) == true || mesh.Uvs?.IsSeam(edge.Item1, edge.Item2) == true || kept?.Contains(edge) == true) continue;
                // An edge whose two triangles are unchanged since it was last asked has the same answer (a flip replaces the arrays).
                if (asked.TryGetValue(edge, out var last) && last.F1 == f1 && last.F2 == f2 && last.T1 == tris[f1] && last.T2 == tris[f2]
                    && (!last.Ok || uses.ContainsKey(last.Diagonal)))
                {
                    if (last.Ok) Wait(last.Diagonal, edge);
                    continue;
                }
                if (!TryFlip(mesh, tris, uvs, uses, pinned, rise, fits, asked, edge, f1, f2, error))
                {
                    if (asked[edge] is { Ok: true } blocked) Wait(blocked.Diagonal, edge);
                    continue;
                }
                changed.Add(f1); changed.Add(f2);
                flipped = true;
                var diagonal = asked[edge].Diagonal;
                if (!fresh.Remove(edge)) gone.Add(edge);
                if (!gone.Remove(diagonal)) fresh.Add(diagonal);
                var dirty = new List<(int, int)> { diagonal };
                foreach (var t in new[] { tris[f1], tris[f2] })
                    for (var k = 0; k < 3; k++) dirty.Add(t[k] < t[(k + 1) % 3] ? (t[k], t[(k + 1) % 3]) : (t[(k + 1) % 3], t[k]));
                if (waiting.Remove(edge, out var freed)) dirty.AddRange(freed);
                foreach (var d in dirty)
                    (order.Compare(d, edge) > 0 && !fresh.Contains(d) ? now : later).Add(d);
            }
            if (!flipped) break;
            (now, later) = (later, now);
        }
        if (changed.Count == 0) return EditResult.Made(mesh, [], [], []);

        var provenance = new EditProvenance();
        foreach (var f in changed) provenance.Face(f, new FaceOrigin(f, CornerOriginKind.None)); // the UVs are set by vertex below
        var result = mesh.Edit(reshapedFaces: changed.Select(f => KeyValuePair.Create(f, new Face(tris[f]))));
        if (!result.Succeeded) return EditResult.Refused(result.Errors);
        var edited = EditResult.From(mesh, result, [], [], [], [], provenance: provenance);
        if (!edited.Succeeded || mesh.Uvs is null) return edited;
        var withUvs = edited.Mesh!.Uvs!.WithFaces(changed.Where(f => uvs[f] is not null)
            .Select(f => KeyValuePair.Create(f, (IReadOnlyList<Vector2>?)uvs[f])));
        return edited.WithMesh(edited.Mesh!.WithUvs(withUvs));
    }

    private static List<int> Edge(Dictionary<(int, int), List<int>> uses, int a, int b)
    {
        var key = a < b ? (a, b) : (b, a);
        return uses.TryGetValue(key, out var l) ? l : uses[key] = [];
    }

    private static bool TryFlip(PolygonMesh mesh, Dictionary<int, int[]> tris, Dictionary<int, Vector2[]?> uvs, Dictionary<(int, int), List<int>> uses,
        IReadOnlySet<int> pinned, Func<Vector3, Vector2?, double> rise, Dictionary<FitKey, bool> fits, Dictionary<(int, int), Asked> asked,
        (int, int) edge, int f1, int f2, (Func<int, int[], Vector2[]?, double, double> Worst, double Tolerance)? error)
    {
        var t1 = tris[f1]; var t2 = tris[f2];
        var ok = Flippable(mesh, tris, uvs, pinned, rise, fits, edge, f1, f2, out var p, out var q, out var r, out var s);
        var diagonal = s < r ? (s, r) : (r, s);
        // f1 becomes r, p, s and f2 becomes s, q, r; the edges q - r and p - s change hands, p - q goes and s - r joins.
        Vector2? Uv(int f, int v) => uvs[f] is { } u ? u[Array.IndexOf(tris[f], v)] : null;
        var u1 = !ok || uvs[f1] is null ? null : new[] { Uv(f1, r)!.Value, Uv(f1, p)!.Value, Uv(f2, s)!.Value };
        var u2 = !ok || uvs[f1] is null ? null : new[] { Uv(f2, s)!.Value, Uv(f1, q)!.Value, Uv(f1, r)!.Value };
        if (ok && !uses.ContainsKey(diagonal) && error is var (worst, tolerance))
        {
            // Within tolerance is enough; else no worse than the pair it replaces.
            bool Within(double bound) => worst(f1, [r, p, s], u1, bound) <= bound && worst(f1, [s, q, r], u2, bound) <= bound;
            ok = Within(tolerance) || Math.Max(worst(f1, t1, uvs[f1], tolerance), worst(f1, t2, uvs[f2], tolerance)) > tolerance
                && Within(Math.Max(worst(f1, t1, uvs[f1], double.PositiveInfinity), worst(f1, t2, uvs[f2], double.PositiveInfinity)));
        }
        asked[edge] = new Asked(f1, f2, t1, t2, diagonal, ok);
        if (!ok || uses.ContainsKey(diagonal)) return false;

        tris[f1] = [r, p, s]; tris[f2] = [s, q, r];
        uvs[f1] = u1; uvs[f2] = u2;
        uses.Remove(p < q ? (p, q) : (q, p));
        Edge(uses, q, r).Remove(f1); Edge(uses, q, r).Add(f2);
        Edge(uses, p, s).Remove(f2); Edge(uses, p, s).Add(f1);
        Edge(uses, s, r).AddRange([f1, f2]);
        return true;
    }

    /// <summary>What an edge was last asked: of which two triangles, its other diagonal, and whether it flips should that diagonal be free.</summary>
    private readonly record struct Asked(int F1, int F2, int[] T1, int[] T2, (int, int) Diagonal, bool Ok);

    /// <summary>Whether the quad round <paramref name="edge"/> may and should flip, the diagonal s - r being free.</summary>
    private static bool Flippable(PolygonMesh mesh, Dictionary<int, int[]> tris, Dictionary<int, Vector2[]?> uvs,
        IReadOnlySet<int> pinned, Func<Vector3, Vector2?, double> rise, Dictionary<FitKey, bool> fits, (int, int) edge, int f1, int f2,
        out int p, out int q, out int r, out int s)
    {
        // f1 runs p, q, r and f2 runs q, p, s (so the quad runs p, s, q, r); the new diagonal is s - r.
        (p, q) = edge;
        var t1 = tris[f1]; var t2 = tris[f2];
        var i = Array.IndexOf(t1, p);
        if (t1[(i + 1) % 3] != q) (p, q) = (q, p);
        i = Array.IndexOf(t1, p);
        r = t1[(i + 2) % 3];
        s = t2[(Array.IndexOf(t2, p) + 1) % 3];

        var uv1 = uvs[f1]; var uv2 = uvs[f2];
        if ((uv1 is null) != (uv2 is null)) return false;
        Vector2? Uv(int[] t, Vector2[]? uv, int v) => uv is null ? null : uv[Array.IndexOf(t, v)];
        if (uv1 is not null && (Uv(t1, uv1, p) != Uv(t2, uv2, p) || Uv(t1, uv1, q) != Uv(t2, uv2, q))) return false;

        int[] quad = [p, s, q, r];
        Vector2?[] qu = [Uv(t1, uv1, p), Uv(t2, uv2, s), Uv(t1, uv1, q), Uv(t1, uv1, r)];
        var pos = quad.Select(v => mesh.Vertices[v]).ToArray();
        var n = mesh.FaceNormal(f1);
        if (Vector3.Dot(n, mesh.FaceNormal(f2)) < 1 - 1e-4f) return false;

        var scale = Math.Max(Vector3.DistanceSquared(pos[0], pos[2]), Vector3.DistanceSquared(pos[1], pos[3]));
        for (var k = 0; k < 4; k++)
            if (Area(pos[k], pos[(k + 1) % 4], pos[(k + 2) % 4], n) <= 1e-6 * scale) return false; // not strictly convex

        // RV-126: each pass asks of every edge again; the same quad of the same two faces has the same answer.
        var key = new FitKey(f1, f2, p, s, q, r, qu[0], qu[1], qu[2], qu[3]);
        if (!fits.TryGetValue(key, out var better)) fits[key] = better = Better(pos, qu, quad, n, pinned, rise);
        return better;
    }

    private readonly record struct FitKey(int F1, int F2, int P, int S, int Q, int R, Vector2? U0, Vector2? U1, Vector2? U2, Vector2? U3);

    /// <summary>Whether the quad p, s, q, r fits the displacement better split by s - r than by p - q.</summary>
    private static readonly int[][] Now = [[0, 1, 2], [0, 2, 3]], Other = [[0, 1, 3], [1, 2, 3]];

    private static bool Better(Vector3[] pos, Vector2?[] qu, int[] quad, Vector3 n, IReadOnlySet<int> pinned, Func<Vector3, Vector2?, double> rise)
    {
        var corner = quad.Select((v, k) => pinned.Contains(v) ? 0 : rise(pos[k], qu[k])).ToArray();
        double Fit(int[][] triangles)
        {
            var total = 0.0;
            foreach (var w in Samples)
            {
                var at = Vector3.Zero; var st = Vector2.Zero;
                for (var k = 0; k < 4; k++) { at += pos[k] * (float)w[k]; if (qu[k] is { } u) st += u * (float)w[k]; }
                var truth = rise(at, qu[0] is null ? null : st);
                var best = double.NegativeInfinity; var surface = 0.0;
                foreach (var t in triangles)
                {
                    var total2 = Area(pos[t[0]], pos[t[1]], pos[t[2]], n);
                    var (b0, b1, b2) = (Area(at, pos[t[1]], pos[t[2]], n) / total2, Area(pos[t[0]], at, pos[t[2]], n) / total2, Area(pos[t[0]], pos[t[1]], at, n) / total2);
                    var least = double.IsNaN(b0) || double.IsNaN(b1) || double.IsNaN(b2) ? double.NaN : Math.Min(b0, Math.Min(b1, b2)); // as Enumerable.Min
                    if (least <= best) continue;
                    best = least;
                    surface = b0 * corner[t[0]] + b1 * corner[t[1]] + b2 * corner[t[2]];
                }
                total += (truth - surface) * (truth - surface);
            }
            return total;
        }
        // Corners 0 1 2 3 = p s q r: the current diagonal is 0 - 2, the other 1 - 3.
        var now = Fit(Now);
        var other = Fit(Other);
        return other < now * (1 - 1e-9) - 1e-18;
    }

    /// <summary>Twice nothing: the signed area of a, b, c seen from along <paramref name="n"/>.</summary>
    private static double Area(Vector3 a, Vector3 b, Vector3 c, Vector3 n) => Vector3.Dot(Vector3.Cross(b - a, c - a), n) / 2;
}
