using System.Numerics;
using static Carve.Core.PlaneGeometry;

namespace Carve.Core;

/// <summary>
/// <c>tessellate</c> (T-237): the selected faces cut into triangles on their own planes, none with an edge longer than
/// <c>max_edge</c>, moving no existing vertex.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Edges.</b> Every edge of a selected face (outer loop and holes) is cut into the fewest equal pieces no longer
/// than <c>max_edge</c>, by its own length. The new points go into every face on that edge, so an unselected neighbour
/// takes them into its loop, in order, and is not otherwise changed: no T-junction, and the mesh stays closed.</item>
/// <item><b>Inside.</b> An equilateral lattice at <c>max_edge</c> spacing in the face's plane, each point kept only inside
/// the face and at least half the spacing clear of its loops. The face's loop points and the lattice are triangulated by a
/// constrained Delaunay triangulation (<see cref="ConstrainedDelaunay"/>) with every loop edge a constraint, so holes stay
/// holes; then any inner edge longer than <c>max_edge</c> (in the strip by the loops) is split at its midpoint until none
/// is. A new inner point lies on the face's own triangles (<see cref="Triangulator"/>), blended from the three corners of
/// the one it falls in.</item>
/// <item><b>Ids.</b> Edge points are appended first, edge by edge in the order the selected faces reach them, from the
/// lower vertex id; then each face's inner points, face by face. Each selected face keeps its id on the triangle at its
/// first corner; its other triangles are appended, face by face. <c>split</c> lists each face that became more than one
/// triangle.</item>
/// <item>Every piece takes its face's colour, material and groups; corner values (UVs) are found by vertex from the face
/// it was, and a split hard edge or seam stays one along its pieces (<see cref="EditProvenance"/>).</item>
/// </list>
/// </remarks>
public static class Tessellation
{
    /// <summary>The most new vertices one call may add (the person's ruling, 2026-11-27); a call predicted over it is refused.</summary>
    public const int Budget = 200_000;

    /// <summary>The points refinement adds in the strip along a face's loops, per <c>max_edge</c> of loop length (RV-101: measured
    /// at 0.8 to 3.0 on a quad and on long strips one to four max_edge wide; past the prediction, the hard stop holds).</summary>
    public const double StripPoints = 3.5;

    /// <summary>
    /// The new vertices a call is predicted to add, before any work: each edge's points, each face's area over the
    /// lattice's cell (max_edge squared times sqrt 3 / 2), and <see cref="StripPoints"/> for each max_edge of each face's
    /// loops, the points refinement adds by the loops. In doubles, so a tiny max_edge cannot overflow.
    /// </summary>
    public static double Predicted(PolygonMesh mesh, IReadOnlyList<int> faces, double maxEdge)
    {
        var edges = new HashSet<(int, int)>();
        double count = 0;
        foreach (var f in faces)
        {
            count += mesh.FaceArea(f) / (maxEdge * maxEdge * Math.Sqrt(3) / 2);
            foreach (var loop in mesh.Faces[f].Holes.Prepend(mesh.Faces[f].Loop))
                for (var i = 0; i < loop.Count; i++)
                {
                    var (a, b) = (loop[i], loop[(i + 1) % loop.Count]);
                    var pieces = Length(D(mesh.Vertices[b]) - D(mesh.Vertices[a])) / maxEdge;
                    count += StripPoints * pieces;
                    if (edges.Add(a < b ? (a, b) : (b, a))) count += Math.Max(0, Math.Ceiling(pieces - 1e-9) - 1);
                }
        }
        return count;
    }

    private static MeshError OverBudget(double maxEdge, string about, int budget) => new("max_edge", MeshEdits.Invariant(
        $"{maxEdge:G6} would add {about} new vertices, over the budget of {budget:N0}; give a larger max_edge or fewer faces"));

    private static MeshError OverBudget(Refining? refine, double maxEdge, int stop) => refine is null
        ? OverBudget(maxEdge, MeshEdits.Invariant($"more than {stop:N0}"), stop)
        : new("refine", MeshEdits.Invariant(
            $"would add more than {stop:N0} new vertices, over the budget of {stop:N0}; give a larger tolerance or min_edge, or fewer faces"));

    public static EditResult Tessellate(PolygonMesh mesh, double maxEdge, IReadOnlyList<int>? faces = null) =>
        Tessellate(mesh, maxEdge, faces, Budget, null, out _, out _);

    /// <summary>
    /// T-274's refinement step, the Core entry point <c>displace</c>'s <c>refine</c> reaches: the selected faces tessellated at
    /// <c>max_edge</c> as <see cref="Tessellate(PolygonMesh, double, IReadOnlyList{int}?)"/> does, then each triangle whose
    /// displaced surface, sampled at 25 points over it, departs from the flat triangle through its displaced
    /// corners by more than the tolerance has its longest edge (above <c>min_edge</c>) split, the triangulation kept
    /// constrained Delaunay, until none is left. A split on an edge of the selection's border goes into the neighbour's loop,
    /// as tessellate's edge points do (with <c>pin_border</c> it stays there, on the neighbour's plane).
    /// Nothing is displaced: <see cref="Displacement.Displace"/> moves the vertices afterwards.
    /// </summary>
    /// <param name="over">The triangles left over the tolerance because <c>min_edge</c> stopped them.</param>
    /// <param name="kept">The feature lines' edges in the result, by vertex id (lower first), which the flip pass must keep.</param>
    internal static EditResult Refine(PolygonMesh mesh, double maxEdge, IReadOnlyList<int> faces, Refining refine, out int over,
        out IReadOnlySet<(int, int)> kept) =>
        Tessellate(mesh, maxEdge, faces, Budget, refine, out over, out kept);

    /// <param name="stop">The hard stop: the new vertices actually made may not pass it (<see cref="Budget"/>; lower only in tests).</param>
    internal static EditResult Tessellate(PolygonMesh mesh, double maxEdge, IReadOnlyList<int>? faces, int stop) =>
        Tessellate(mesh, maxEdge, faces, stop, null, out _, out _);

    internal static EditResult Tessellate(PolygonMesh mesh, double maxEdge, IReadOnlyList<int>? faces, int stop, Refining? refine, out int over,
        out IReadOnlySet<(int, int)> kept)
    {
        over = 0;
        kept = new HashSet<(int, int)>();
        var errors = new List<MeshError>();
        if (!double.IsFinite(maxEdge) || maxEdge <= 0)
            errors.Add(new MeshError("max_edge", MeshEdits.Invariant($"{maxEdge} is not above 0")));
        if (faces is not null) errors.AddRange(MeshEdits.UnknownElements(mesh, [], [], faces));
        if (errors.Count > 0) return EditResult.Refused(errors);
        var selected = (faces ?? mesh.LiveFaces.ToList()).Distinct().Order().ToList();
        if (selected.Count == 0) return EditResult.Refused([new MeshError("faces", "list at least one face")]);
        var predicted = Predicted(mesh, selected, maxEdge);
        // With pin_border, the selection's border edges and their corners stay put: the error reads them unmoved.
        HashSet<(int, int)>? rim = null;
        if (refine is { PinBorder: true })
        {
            var inside = selected.ToHashSet();
            rim = [.. mesh.LiveFaces.Where(f => !inside.Contains(f))
                .SelectMany(f => new[] { mesh.Faces[f].Loop }.Concat(mesh.Faces[f].Holes))
                .SelectMany(l => l.Select((v, i) => (v, w: l[(i + 1) % l.Count])))
                .Select(e => e.v < e.w ? (e.v, e.w) : (e.w, e.v))];
        }
        if (predicted > Budget)
            return EditResult.Refused([OverBudget(maxEdge, MeshEdits.Invariant($"about {predicted:N0}"), Budget)]);

        var verts = mesh.Vertices;
        var added = new List<Vector3>();
        var stencils = new List<Stencil>();
        Vector3 At(int v) => v < verts.Count ? verts[v] : added[v - verts.Count];

        // 1. Every edge of a selected face, cut into equal pieces by its own length: each edge's points as fractions from its lower id.
        var cuts = new Dictionary<(int Lo, int Hi), SortedSet<double>>();
        var edgeOrder = new List<(int Lo, int Hi)>();
        foreach (var f in selected)
            foreach (var loop in mesh.Faces[f].Holes.Prepend(mesh.Faces[f].Loop))
                for (var i = 0; i < loop.Count; i++)
                {
                    var (a, b) = (loop[i], loop[(i + 1) % loop.Count]);
                    var key = a < b ? (a, b) : (b, a);
                    if (cuts.ContainsKey(key)) continue;
                    var length = Length(D(verts[key.Item2]) - D(verts[key.Item1]));
                    var pieces = (int)Math.Ceiling(length / maxEdge - 1e-9);
                    cuts[key] = [.. Enumerable.Range(1, Math.Max(0, pieces - 1)).Select(k => (double)k / pieces)];
                    edgeOrder.Add(key);
                }

        // T-276: each selected face's feature lines, their ends on the face's edges added to those edges' cuts (every face on the edge takes them).
        var features = new Dictionary<int, List<List<Vector3D>>>();
        if (refine?.Feature is { } feature)
            foreach (var f in selected)
            {
                var lines = FeatureLines.Trace(mesh, f, feature, refine.Tolerance, refine.MinEdge);
                if (lines.Count == 0) continue;
                features[f] = lines;
                foreach (var p in lines.SelectMany(l => new[] { l[0], l[^1] }))
                    foreach (var (key, t) in FeatureLines.EdgeHits(mesh, f, p))
                    {
                        var length = Length(D(verts[key.Hi]) - D(verts[key.Lo]));
                        if (!cuts[key].Any(c => Math.Abs(c - t) * length < refine.MinEdge / 2)) cuts[key].Add(t);
                    }
            }

        // Refinement may split a face's loop edge; then the whole cut is redone with that point on the edge, so every face on
        // the edge takes it and the ids stay in tessellate's order. Plain tessellate settles in one pass.
        Dictionary<(int Lo, int Hi), List<int>> chains;
        SortedDictionary<int, Face> reshaped;
        List<Face> newFaces;
        List<(int Face, int[] Added)> made;
        var measured = refine?.Measured ?? new Dictionary<int, Dictionary<((Vector2D, Vector2D, Vector2D) Points, int Flags), bool>>();
        for (var pass = 0; ; pass++)
        {
            added.Clear();
            stencils.Clear();
            chains = [];
            var chainAt = new Dictionary<int, ((int Lo, int Hi) Key, double T)>();
            foreach (var key in edgeOrder)
            {
                if (cuts[key].Count == 0) continue;
                var chain = new List<int>();
                foreach (var t in cuts[key])
                {
                    chainAt[verts.Count + added.Count] = (key, t);
                    chain.Add(verts.Count + added.Count);
                    stencils.Add(Stencil.Lerp(key.Item1, key.Item2, t));
                    added.Add(Vector3.Lerp(verts[key.Item1], verts[key.Item2], (float)t));
                }
                chains[key] = chain;
            }
            if (added.Count > stop) return EditResult.Refused([OverBudget(refine, maxEdge, stop)]);

            // 2. Every live face takes the new points on its edges into its loops.
            reshaped = [];
            foreach (var f in mesh.LiveFaces)
            {
                var face = mesh.Faces[f];
                var changed = false;
                var loop = FaceSplit.Insert(face.Loop, chains, ref changed);
                var holes = face.Holes.Select(h => FaceSplit.Insert(h, chains, ref changed)).ToArray();
                if (changed) reshaped[f] = new Face(loop, holes);
            }

            // 3. Each selected face, triangulated with its lattice (and refined by the field's error).
            newFaces = [];
            made = [];
            over = 0;
            var splits = new List<((int Lo, int Hi) Key, double T)>();
            var context = refine is null ? null : new RefineContext(refine, chainAt, splits, rim, features, measured);
            foreach (var f in selected)
            {
                var original = mesh.Faces[f];
                var face = reshaped.GetValueOrDefault(f) ?? original;
                List<(int A, int B, int C)>? triangles;
                try { triangles = Triangulate(mesh, f, face, maxEdge, At, added, stencils, stop - added.Count, context); }
                catch (InvalidOperationException)
                {
                    // RV-101: thin faces turned off the axes are refused by the triangulation (B-15); its own message is internal.
                    errors.Add(new MeshError($"faces[{f}]", MeshEdits.Invariant($"is too thin for max_edge {maxEdge:G6}; give a larger max_edge, or cut the face across first")));
                    continue;
                }
                // The hard stop (RV-101): the made count passed the budget though the prediction did not; nothing is committed.
                if (triangles is null) return EditResult.Refused([OverBudget(refine, maxEdge, stop)]);
                var first = triangles.FindIndex(t => t.A == original.Loop[0] || t.B == original.Loop[0] || t.C == original.Loop[0]);
                if (first > 0) (triangles[0], triangles[first]) = (triangles[first], triangles[0]);
                reshaped[f] = new Face([triangles[0].A, triangles[0].B, triangles[0].C]);
                var ids = new int[triangles.Count - 1];
                for (var i = 1; i < triangles.Count; i++)
                {
                    ids[i - 1] = mesh.Faces.Count + newFaces.Count;
                    newFaces.Add(new Face([triangles[i].A, triangles[i].B, triangles[i].C]));
                }
                made.Add((f, ids));
            }
            if (errors.Count > 0) return EditResult.Refused(errors);
            if (context is not null) (over, kept) = (context.Over, context.FeatureEdges);
            if (splits.Count == 0) break;
            if (pass >= 64) return EditResult.Refused([new MeshError("refine", "the selection's edges did not settle; give a larger min_edge")]);
            foreach (var (key, t) in splits) cuts[key].Add(t);
        }

        var result = mesh.Edit(reshapedFaces: reshaped, addedVertices: added, addedFaces: newFaces);
        if (!result.Succeeded) return EditResult.Refused(result.Errors);

        var provenance = new EditProvenance();
        for (var k = 0; k < stencils.Count; k++) provenance.Vertex(verts.Count + k, VertexOrigin.Blend(stencils[k]));
        foreach (var f in reshaped.Keys) provenance.Face(f, new FaceOrigin(f, CornerOriginKind.Vertex));
        foreach (var (f, pieceIds) in made)
            foreach (var piece in pieceIds) provenance.Face(piece, new FaceOrigin(f, CornerOriginKind.Vertex));
        foreach (var ((lo, hi), chain) in chains) provenance.Split(lo, hi, chain);
        var split = made.Where(m => m.Added.Length > 0).Select(m => new SplitFace(m.Face, [m.Face, .. m.Added])).ToList();
        var edit = EditResult.From(mesh, result, [], Enumerable.Range(verts.Count, added.Count).ToArray(),
            Enumerable.Range(mesh.Faces.Count, newFaces.Count).ToArray(), [], provenance: provenance);
        return edit.WithSplit(split);
    }

    /// <summary>
    /// One refinement pass's shared state: the chain points by vertex id, and what the faces found. <see cref="Rim"/>: with
    /// pin_border, the edges the selection shares with faces outside it; else null.
    /// </summary>
    private sealed record RefineContext(Refining Refine, Dictionary<int, ((int Lo, int Hi) Key, double T)> ChainAt,
        List<((int Lo, int Hi) Key, double T)> Splits, HashSet<(int, int)>? Rim, Dictionary<int, List<List<Vector3D>>> Features,
        Dictionary<int, Dictionary<((Vector2D, Vector2D, Vector2D) Points, int Flags), bool>> Measured)
    {
        public int Over { get; set; }

        /// <summary>RV-126: the feature lines' edges as made, by vertex id, lower first.</summary>
        public HashSet<(int, int)> FeatureEdges { get; } = [];
    }

    /// <summary>
    /// Face <paramref name="f"/>, with the edge points already in its loops (<paramref name="face"/>), as triangles by vertex
    /// id, counter-clockwise seen from outside; its new inner points are appended to <paramref name="added"/>.
    /// </summary>
    /// <returns>Null when the face's new inner points would pass <paramref name="room"/>.</returns>
    private static List<(int A, int B, int C)>? Triangulate(PolygonMesh mesh, int f, Face face, double maxEdge,
        Func<int, Vector3> at, List<Vector3> added, List<Stencil> stencils, int room, RefineContext? refining)
    {
        var original = mesh.Faces[f];
        var normal = PolygonMesh.Unit(PolygonMesh.NewellVector(mesh.Vertices, original.Loop));
        var (u, w) = Basis(normal);
        var origin = D(mesh.Vertices[original.Loop[0]]);
        Vector2D Q(Vector3D x) => new(Dot(x - origin, u), Dot(x - origin, w));
        Vector2D Of(int v) => Q(D(at(v)));

        var loops = face.Holes.Prepend(face.Loop).ToArray();
        var outer = loops[0].Select(Of).ToArray();
        var (minX, minY, maxX, maxY) = (outer.Min(p => p.X), outer.Min(p => p.Y), outer.Max(p => p.X), outer.Max(p => p.Y));
        var cdt = new ConstrainedDelaunay(minX, minY, maxX, maxY);
        var ids = new List<int> { -1, -1, -1 }; // the triangulation's point index to vertex id; -1 a new inner point
        var index = new Dictionary<int, int>();
        foreach (var loop in loops)
            foreach (var v in loop)
            {
                index[v] = cdt.Add(Of(v));
                ids.Add(v);
            }

        // T-276: the feature lines' points (an end on a loop edge is that edge's cut point), their segments constrained below.
        var before = cdt.PointCount;
        var planeLoops = loops.Select(l => l.Select(Of).ToArray()).ToArray();
        var featureEdges = new List<(int, int)>();
        if (refining is not null && refining.Features.TryGetValue(f, out var lines))
            foreach (var line in lines)
            {
                var previous = -1;
                // A segment over max_edge is cut into equal pieces: refinement never splits a constrained edge.
                var spots = new List<(Vector2D P, bool End)>();
                for (var i = 0; i < line.Count; i++)
                {
                    var q = Q(line[i]);
                    if (i > 0)
                    {
                        var pieces = (int)Math.Ceiling(Distance(spots[^1].P, q) / maxEdge - 1e-9);
                        for (var k = 1; k < pieces; k++) spots.Add((spots[^1].P + (q - spots[^1].P) * (1.0 / (pieces - k + 1)), false));
                    }
                    spots.Add((q, i == 0 || i == line.Count - 1));
                }
                foreach (var (p, end) in spots)
                {
                    var snap = end ? refining.Refine.MinEdge / 2 : 1e-6;
                    var hit = Enumerable.Range(3, cdt.PointCount - 3).Where(k => (k < ids.Count && ids[k] >= 0 || Distance(cdt.Point(k), p) < 1e-6) && Distance(cdt.Point(k), p) <= snap)
                        .OrderBy(k => Distance(cdt.Point(k), p)).Cast<int?>().FirstOrDefault();
                    if (hit is null) { hit = cdt.Add(p); ids.Add(-1); }
                    if (previous >= 0 && previous != hit) featureEdges.Add((previous, hit.Value));
                    previous = hit.Value;
                }
            }
        var lattice = Lattice(planeLoops, maxEdge)
            .Where(p => !featureEdges.Any(e => SegmentDistance(new Vector3D(p.X, p.Y, 0), new Vector3D(cdt.Point(e.Item1).X, cdt.Point(e.Item1).Y, 0), new Vector3D(cdt.Point(e.Item2).X, cdt.Point(e.Item2).Y, 0)) < 1e-6)).ToList();
        if (lattice.Count + cdt.PointCount - before > room) return null;
        var cap = before + room; // the loop points and super triangle are not new vertices
        foreach (var p in lattice)
        {
            cdt.Add(p);
            ids.Add(-1);
        }

        foreach (var loop in loops)
            for (var i = 0; i < loop.Count; i++) cdt.Constrain(index[loop[i]], index[loop[(i + 1) % loop.Count]]);
        cdt.Legalize();
        cdt.Classify();
        // After Classify: a feature line is a constraint but no boundary, so it must not flip what is inside.
        foreach (var (a, b) in featureEdges)
            if (!cdt.IsConstrained(a, b)) cdt.Constrain(a, b);
        if (featureEdges.Count > 0) cdt.Legalize();
        if (!cdt.Refine(maxEdge, cap)) return null;

        // A point of the face's plane, on the face's own triangles: the one it lies in and its weights there.
        var own = Triangulator.TriangulateFace(mesh, f).Select(t => (t.A, t.B, t.C, P: Q(D(mesh.Vertices[t.A])), R: Q(D(mesh.Vertices[t.B])), S: Q(D(mesh.Vertices[t.C])))).ToArray();
        (int A, int B, int C, double Wa, double Wb, double Wc) Blend(Vector2D p)
        {
            var (best, weights) = (-1, (0.0, 0.0, 0.0));
            var bestMin = double.NegativeInfinity;
            for (var k = 0; k < own.Length; k++)
            {
                var tri = own[k];
                var area = Orient(tri.P, tri.R, tri.S);
                if (area == 0) continue;
                var (wa, wb) = (Orient(p, tri.R, tri.S) / area, Orient(tri.P, p, tri.S) / area);
                var wc = 1 - wa - wb;
                var least = Math.Min(wa, Math.Min(wb, wc));
                if (least > bestMin) (best, bestMin, weights) = (k, least, (wa, wb, wc));
            }
            return (own[best].A, own[best].B, own[best].C, weights.Item1, weights.Item2, weights.Item3);
        }

        // A point on one of the face's own loop edges (not a feature line's).
        bool OnLoop(Vector2D m) => planeLoops.Any(l => l.Select((a, k) => SegmentDistance(new Vector3D(m.X, m.Y, 0), new Vector3D(a.X, a.Y, 0), new Vector3D(l[(k + 1) % l.Length].X, l[(k + 1) % l.Length].Y, 0))).Any(d => d < 1e-5));

        if (refining is not null && !RefineByError(mesh, f, cdt, ids, Blend, refining, cap, maxEdge, featureEdges.Count == 0 ? null : OnLoop)) return null;

        // Each new inner point blended from the corners of the face's own triangle it lies in.
        var vertexOf = new int[cdt.PointCount];
        for (var i = 3; i < cdt.PointCount; i++)
        {
            if (i < ids.Count && ids[i] >= 0) { vertexOf[i] = ids[i]; continue; }
            var (ta, tb, tc, wa, wb, wc) = Blend(cdt.Point(i));
            var stencil = Stencil.Of([(ta, wa), (tb, wb), (tc, wc)]);
            vertexOf[i] = mesh.Vertices.Count + added.Count;
            stencils.Add(stencil);
            var position = D(mesh.Vertices[ta]) * wa + D(mesh.Vertices[tb]) * wb + D(mesh.Vertices[tc]) * wc;
            added.Add(new Vector3((float)position.X, (float)position.Y, (float)position.Z));
        }
        var inside = cdt.Inside().ToList();
        // RV-126: a feature line's edges (and the halves refinement split them into) are the constraints on no loop edge.
        if (featureEdges.Count > 0)
            foreach (var t in inside)
                foreach (var (a, b) in new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
                    if (cdt.IsConstrained(a, b) && !OnLoop((cdt.Point(a) + cdt.Point(b)) * 0.5))
                        refining!.FeatureEdges.Add(vertexOf[a] < vertexOf[b] ? (vertexOf[a], vertexOf[b]) : (vertexOf[b], vertexOf[a]));
        return inside.Select(t => (vertexOf[t.A], vertexOf[t.B], vertexOf[t.C])).ToList();
    }

    /// <summary>
    /// T-274: refines face <paramref name="f"/>'s triangulation where the displaced field departs from the flat triangle by
    /// more than the tolerance (<see cref="ConstrainedDelaunay.RefineWhere"/>), recording each split of a loop edge in the
    /// context as a fraction along its mesh edge. False at the hard stop.
    /// </summary>
    private static bool RefineByError(PolygonMesh mesh, int f, ConstrainedDelaunay cdt, List<int> ids,
        Func<Vector2D, (int A, int B, int C, double Wa, double Wb, double Wc)> blend, RefineContext context, int cap, double maxEdge, Func<Vector2D, bool>? onLoop)
    {
        var refine = context.Refine;
        var corners = mesh.Faces[f].Corners;
        var uvs = mesh.Uvs?.Of(f);
        Vector2? UvOf(int v) => uvs is null ? null : uvs[IndexOf(corners, v)];
        // Each loop point that lies on a mesh edge, by triangulation index: the edge and the fraction along it from its lower id.
        var on = new Dictionary<int, ((int Lo, int Hi) Key, double T)>();
        for (var i = 3; i < ids.Count; i++)
            if (ids[i] >= 0 && context.ChainAt.TryGetValue(ids[i], out var e)) on[i] = e;

        (int, int) EdgeOf(int a, int b) =>
            on.TryGetValue(a, out var ea) ? ea.Key : on.TryGetValue(b, out var eb) ? eb.Key
            : ids[a] < ids[b] ? (ids[a], ids[b]) : (ids[b], ids[a]);

        // A point of the face: where it is flat, that as a vertex would have it, and its UV.
        (Vector3D Flat, Vector3 At, Vector2? Uv) PointOf(Vector2D p)
        {
            var (a, b, c, wa, wb, wc) = blend(p);
            var position = D(mesh.Vertices[a]) * wa + D(mesh.Vertices[b]) * wb + D(mesh.Vertices[c]) * wc;
            Vector2? uv = UvOf(a) is { } ua ? ua * (float)wa + UvOf(b)!.Value * (float)wb + UvOf(c)!.Value * (float)wc : null;
            return (position, new Vector3((float)position.X, (float)position.Y, (float)position.Z), uv);
        }
        var along = refine.Along(f);
        // A loop point's position as the cut makes its vertex (an old vertex, or a lerp along its edge), so it finds its move.
        Vector3 Exact(int i, Vector3 at) => i >= ids.Count || ids[i] < 0 ? at
            : ids[i] < mesh.Vertices.Count ? mesh.Vertices[ids[i]]
            : context.ChainAt.TryGetValue(ids[i], out var e) ? Vector3.Lerp(mesh.Vertices[e.Key.Lo], mesh.Vertices[e.Key.Hi], (float)e.T) : at;
        // T-282: a corner moves as displace will move its vertex (along its area-weighted normal, by a seam's mean height) where
        // the last round's cut said so; else, and on a pinned border, along the face's direction by the face's own height.
        Move MoveOf(int i, bool pinned)
        {
            var (flat, at, uv) = PointOf(cdt.Point(i));
            var plain = refine.Rise(at, uv);
            if (pinned) return new(flat, along, plain, plain, false);
            var (dir, rise) = refine.Moved is { } moved ? moved(Exact(i, at), (along, plain)) : (along, plain);
            return new(flat, dir, rise, plain, true);
        }
        // With pin_border, a loop edge on the selection's border stays put, and so do the points on it.
        bool Loop(int a, int b) => onLoop is null || onLoop((cdt.Point(a) + cdt.Point(b)) * 0.5);
        bool RimEdge(int a, int b) => context.Rim is { } rim && cdt.IsConstrained(a, b) && Loop(a, b) && rim.Contains(EdgeOf(a, b));
        bool Pinned(int i) => context.Rim is { } rim && (on.TryGetValue(i, out var e) ? rim.Contains(e.Key)
            : i < ids.Count && ids[i] >= 0 && rim.Any(r => r.Item1 == ids[i] || r.Item2 == ids[i]));
        var cache = new Dictionary<int, Move>();
        Move Corner(int i) => cache.TryGetValue(i, out var d) ? d : cache[i] = MoveOf(i, Pinned(i));

        // The barycentric lattice of order 6 less the corners: the edge midpoints, the centre and 22 more (the person,
        // 2026-12-01: enough samples that a feature narrower than the triangle, as the step's edge, is still seen).
        const int Order = 6;
        // Each pass asks of every triangle again; one whose corners are unchanged has the same answer.
        var known = new Dictionary<(int, int, int), bool>();
        bool Over(int a, int b, int c)
        {
            var key = a < b && a < c ? (a, b, c) : b < c ? (b, c, a) : (c, a, b);
            if (known.TryGetValue(key, out var answer)) return answer;
            return known[key] = Remembered(a, b, c);
        }
        // RV-126: a later pass redoes the cut and asks again of the same triangles: the answer is the same for the same corners,
        // in the same order, pinned and on the rim alike.
        var seen = context.Measured.TryGetValue(f, out var m) ? m : context.Measured[f] = [];
        bool Remembered(int a, int b, int c)
        {
            var flags = context.Rim is null ? 0 : (Pinned(a) ? 1 : 0) | (Pinned(b) ? 2 : 0) | (Pinned(c) ? 4 : 0)
                | (RimEdge(a, b) ? 8 : 0) | (RimEdge(b, c) ? 16 : 0) | (RimEdge(c, a) ? 32 : 0);
            var key = ((cdt.Point(a), cdt.Point(b), cdt.Point(c)), flags);
            return seen.TryGetValue(key, out var answer) ? answer : seen[key] = Measured(a, b, c);
        }
        // With pin_border off (pinnedRim false), every corner is where the displacement puts it and no sample is skipped.
        bool Measured(int a, int b, int c, bool pinnedRim = true)
        {
            var (ma, mb, mc) = pinnedRim ? (Corner(a), Corner(b), Corner(c)) : (MoveOf(a, false), MoveOf(b, false), MoveOf(c, false));
            var (da, db, dc) = (ma.Displaced, mb.Displaced, mc.Displaced);
            // Each corner as the face alone would move it: a sample then moves along the face's direction by its own height, as before.
            var plain = ma.Along == along && mb.Along == along && mc.Along == along && ma.Rise == ma.Plain && mb.Rise == mb.Plain && mc.Rise == mc.Plain;
            var (pa, pb, pc) = (cdt.Point(a), cdt.Point(b), cdt.Point(c));
            var (rab, rbc, rca) = pinnedRim ? (RimEdge(a, b), RimEdge(b, c), RimEdge(c, a)) : (false, false, false);
            for (var i = 0; i <= Order; i++)
                for (var j = 0; i + j <= Order; j++)
                {
                    var k = Order - i - j;
                    if (i == Order || j == Order || k == Order) continue;
                    // A point on a pinned edge is where the flat triangle is: the cliff to the border is accepted (T-263's ramp).
                    if ((k == 0 && rab) || (i == 0 && rbc) || (j == 0 && rca)) continue;
                    var (wa, wb, wc) = ((double)i / Order, (double)j / Order, (double)k / Order);
                    var (flat, at, uv) = PointOf(pa * wa + pb * wb + pc * wc);
                    var rise = refine.Rise(at, uv);
                    // T-282: else a point between the corners moves along their directions blended, by the field's height there
                    // and the blend of how far each corner's height (a seam's mean) is from the face's own.
                    var surface = plain ? flat + D(along * (float)rise)
                        : flat + (D(ma.Along) * wa + D(mb.Along) * wb + D(mc.Along) * wc)
                            * (rise + wa * (ma.Rise - ma.Plain) + wb * (mb.Rise - mb.Plain) + wc * (mc.Rise - mc.Plain));
                    if (Length(surface - (da * wa + db * wb + dc * wc)) > refine.Tolerance) return true;
                }
            return false;
        }

        void Split(int a, int b, int p)
        {
            if (!Loop(a, b)) return; // a feature line's edge is no mesh edge
            var key = EdgeOf(a, b);
            double T(int i) => on.TryGetValue(i, out var e) ? e.T : ids[i] == key.Item1 ? 0 : 1;
            var t = (T(a) + T(b)) / 2;
            on[p] = (key, t);
            context.Splits.Add((key, t));
        }

        // RV-126: a triangle left over only because a corner is pinned (the accepted cliff to the rim, T-263's ramp) is not
        // counted: unpinned it would be within tolerance, so no smaller min_edge would help it.
        bool Excused(int a, int b, int c) => (Pinned(a) || Pinned(b) || Pinned(c)) && !Measured(a, b, c, pinnedRim: false);
        var left = cdt.RefineWhere(Over, refine.MinEdge, Split, cap, context.Rim is null ? null : Excused);
        if (left < 0) return false;
        context.Over += left;
        // A split's new edges are Delaunay but may pass max_edge; the cap holds after refinement too.
        // Without flips: in a near-cocircular lattice a flip lengthens a neighbour past max_edge and the re-split cascades.
        return cdt.Refine(maxEdge, cap, legalize: false);
    }

    private static double Distance(Vector2D a, Vector2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static int IndexOf(IReadOnlyList<int> corners, int v)
    {
        for (var k = 0; k < corners.Count; k++)
            if (corners[k] == v) return k;
        throw new InvalidOperationException("a vertex not on its face");
    }

    /// <summary>
    /// The equilateral lattice at <paramref name="maxEdge"/> over a face's projected loops (<paramref name="loops"/>[0] the
    /// outer), each point kept only inside the face and at least half the spacing clear of every loop segment, in row order.
    /// RV-100: the same points as testing <see cref="PlaneGeometry.Inside"/> and every segment per point, found in about
    /// linear time: a row's loop crossings are worked once, and the segments are bucketed in a grid of half the spacing.
    /// </summary>
    internal static List<Vector2D> Lattice(Vector2D[][] loops, double maxEdge)
    {
        var outer = loops[0];
        var (minX, minY, maxX, maxY) = (outer.Min(p => p.X), outer.Min(p => p.Y), outer.Max(p => p.X), outer.Max(p => p.Y));
        var clear = maxEdge / 2;
        static Vector3D Flat(Vector2D p) => new(p.X, p.Y, 0);
        (int, int) Cell(double x, double y) => ((int)Math.Floor((x - minX) / clear), (int)Math.Floor((y - minY) / clear));
        var grid = new Dictionary<(int, int), List<(Vector3D A, Vector3D B)>>();
        foreach (var loop in loops)
            for (var i = 0; i < loop.Length; i++)
            {
                var (a, b) = (loop[i], loop[(i + 1) % loop.Length]);
                var (lo, hi) = (Cell(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), Cell(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
                for (var cx = lo.Item1; cx <= hi.Item1; cx++)
                    for (var cy = lo.Item2; cy <= hi.Item2; cy++)
                    {
                        if (!grid.TryGetValue((cx, cy), out var list)) grid[(cx, cy)] = list = [];
                        list.Add((Flat(a), Flat(b)));
                    }
            }

        var kept = new List<Vector2D>();
        var crossings = loops.Select(_ => new List<double>()).ToArray();
        // A point is in a loop when an odd number of the row's crossings lie to its right, as PlaneGeometry.InPolygon counts.
        static bool In(List<double> row, double x) => row.Count(c => x < c) % 2 == 1;
        var rowStep = maxEdge * Math.Sqrt(3) / 2;
        for (var j = 0; minY + j * rowStep < maxY; j++)
        {
            var y = minY + j * rowStep;
            for (var l = 0; l < loops.Length; l++)
            {
                crossings[l].Clear();
                var loop = loops[l];
                for (var i = 0; i < loop.Length; i++)
                {
                    var (a, b) = (loop[i], loop[(i + 1) % loop.Length]);
                    if ((a.Y > y) != (b.Y > y)) crossings[l].Add(a.X + (y - a.Y) * (b.X - a.X) / (b.Y - a.Y));
                }
            }
            for (var x = minX + (j % 2) * maxEdge / 2; x < maxX; x += maxEdge)
            {
                if (!In(crossings[0], x) || crossings.Skip(1).Any(c => In(c, x))) continue;
                var p = new Vector2D(x, y);
                // A segment nearer than `clear` overlaps the 3 x 3 cells round p; one more ring covers rounding at the cell edges.
                var (px, py) = Cell(x, y);
                var near = false;
                for (var cx = px - 2; cx <= px + 2 && !near; cx++)
                    for (var cy = py - 2; cy <= py + 2 && !near; cy++)
                        near = grid.TryGetValue((cx, cy), out var list) && list.Any(s => SegmentDistance(Flat(p), s.A, s.B) < clear);
                if (!near) kept.Add(p);
            }
        }
        return kept;
    }
}

/// <summary>
/// T-274: what error-driven refinement needs beside <c>max_edge</c>: the tolerance in metres, the floor on edge length,
/// the face's own direction (axis or its normal, by face id) and rise at a point (position, UV when the face has them).
/// </summary>
internal sealed record Refining(double Tolerance, double MinEdge, Func<int, Vector3> Along, Func<Vector3, Vector2?, double> Rise, bool PinBorder = false,
    FeatureSpec? Feature = null)
{
    /// <summary>
    /// T-282: a corner's move (direction, rise) as displace will make it, by the vertex's flat position, given the face's own
    /// (<see cref="Along"/> and <see cref="Rise"/>); none keeps the face's own.
    /// </summary>
    public Func<Vector3, (Vector3 Along, double Rise), (Vector3 Along, double Rise)>? Moved { get; init; }

    /// <summary>T-282: the measure's answers by face, kept by the caller across refinements of the same faces.</summary>
    public Dictionary<int, Dictionary<((Vector2D, Vector2D, Vector2D) Points, int Flags), bool>>? Measured { get; init; }
}

/// <summary>T-282: a corner of a measured triangle: where it is flat, its direction and rise, the face's own rise, and whether it moves.</summary>
internal readonly record struct Move(Vector3D Flat, Vector3 Along, double Rise, double Plain, bool Moves)
{
    public Vector3D Displaced => Moves ? Flat + PlaneGeometry.D(Along * (float)Rise) : Flat;
}
