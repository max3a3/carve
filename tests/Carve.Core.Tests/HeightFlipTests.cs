using System.Numerics;
using Xunit;
using static Carve.Core.Tests.TestMeshes;

namespace Carve.Core.Tests;

/// <summary>T-275: height-fitting edge flips after a refined displace, on M-42's fixture and on a single quad.</summary>
[Trait("Tier", "unit")]
public class HeightFlipTests
{
    private const float Amount = 0.2f;
    private const double Close = 0.02;
    private static readonly Refinement Refine = new(0.005, 0.3, 0.04);
    private static readonly FieldSource Source = new(DetailField(), "detail");

    /// <summary>The same refinement and displacement as displace's, without the flips.</summary>
    private static PolygonMesh Unflipped()
    {
        var field = DetailField();
        var refining = new Refining(Refine.Tolerance, Refine.MinEdge, _ => Vector3.UnitY, (_, uv) => Amount * (field.Sample(uv!.Value) - 0.5), true);
        var cut = Ok(Tessellation.Refine(DetailSlab(), Refine.MaxEdge, [0], refining, out _, out _));
        var pieces = Enumerable.Range(0, cut.Faces.Count).Where(f => cut.Faces[f].Loop.Count == 3).ToList();
        return Ok(Displacement.Displace(cut, null, Source, Amount, 0.5f, Vector3.UnitY, out _, pieces, pinBorder: true));
    }

    private static PolygonMesh Flipped() =>
        Ok(Displacement.Displace(DetailSlab(), null, Source, Amount, 0.5f, Vector3.UnitY, out _, [0], pinBorder: true, refine: Refine));

    [Fact]
    public void The_flips_add_no_check_warnings() => Assert.Equal(MeshReport.Create(DetailSlab()).Warnings, MeshReport.Create(Flipped()).Warnings);

    /// <summary>Signed distance of a top point from the ridge line x + z = 5 (u + v = 1.25).</summary>
    private static double Side(Vector3 p) => (p.X + p.Z - 5) / Math.Sqrt(2);

    /// <summary>How far an edge runs across the ridge: the change of side per unit length (0 along it, 1 square across).</summary>
    private static double Across(PolygonMesh m, int a, int b) => Math.Abs(Side(m.Vertices[a]) - Side(m.Vertices[b])) / (m.Vertices[a] - m.Vertices[b]).Length();

    /// <summary>Each interior edge of the top (A, B) with the vertex opposite it in each face (C, D).</summary>
    private static IEnumerable<(int A, int B, int C, int D)> Quads(PolygonMesh m)
    {
        var top = m.Style!.FacesOf(DetailGroup)!;
        foreach (var g in top.SelectMany(f => m.Faces[f].Loop.Select((v, k) => (f, v, w: m.Faces[f].Loop[(k + 1) % 3]))).GroupBy(e => e.v < e.w ? (e.v, e.w) : (e.w, e.v)))
        {
            var uses = g.ToList();
            if (uses.Count != 2) continue;
            var r = m.Faces[uses[0].f].Loop.Single(v => v != g.Key.Item1 && v != g.Key.Item2);
            var s = m.Faces[uses[1].f].Loop.Single(v => v != g.Key.Item1 && v != g.Key.Item2);
            yield return (g.Key.Item1, g.Key.Item2, r, s);
        }
    }

    /// <summary>
    /// The interior edges of the top whose quad is convex and off the pinned rim, with the other diagonal fitting the field
    /// better than the one used on a lattice of 5 x 5 inside the quad, which the flip pass does not look at, by a factor of 2.
    /// </summary>
    private static int Misfits(PolygonMesh m)
    {
        var field = DetailField();
        var count = 0;
        foreach (var (a, b, c, d) in Quads(m))
        {
            var (pa, pb, pc, pd) = (m.Vertices[a], m.Vertices[b], m.Vertices[c], m.Vertices[d]); // a-b is the edge, c and d are opposite
            Vector3[] quad = [pa, pc, pb, pd];
            if (quad.Any(p => p.X < 1e-3f || p.X > 4 - 1e-3f || p.Z < 1e-3f || p.Z > 4 - 1e-3f)) continue;
            static float X(Vector3 p, Vector3 q, Vector3 r) => (q.X - p.X) * (r.Z - p.Z) - (q.Z - p.Z) * (r.X - p.X);
            var signs = Enumerable.Range(0, 4).Select(k => Math.Sign(X(quad[k], quad[(k + 1) % 4], quad[(k + 2) % 4]))).ToList();
            if (signs.Any(s => s != signs[0]) || signs[0] == 0) continue;
            double Fit(Vector3[][] tris)
            {
                var total = 0.0;
                for (var i = 0; i < 5; i++)
                    for (var j = 0; j < 5; j++)
                    {
                        float s = (i + 0.5f) / 5, t = (j + 0.5f) / 5;
                        var p = (1 - s) * ((1 - t) * quad[0] + t * quad[3]) + s * ((1 - t) * quad[1] + t * quad[2]);
                        var wanted = 0.5 + Amount * (field.Sample(new Vector2(p.X / 4, p.Z / 4)) - 0.5);
                        var best = double.NegativeInfinity;
                        var y = 0.0;
                        foreach (var tri in tris)
                        {
                            var area = X(tri[0], tri[1], tri[2]);
                            var (wa, wb) = (X(p, tri[1], tri[2]) / area, X(tri[0], p, tri[2]) / area);
                            var min = Math.Min(Math.Min(wa, wb), 1 - wa - wb);
                            if (min <= best) continue;
                            best = min;
                            y = wa * tri[0].Y + wb * tri[1].Y + (1 - wa - wb) * tri[2].Y;
                        }
                        total += (y - wanted) * (y - wanted);
                    }
                return total;
            }
            var used = Fit([[quad[0], quad[1], quad[2]], [quad[0], quad[2], quad[3]]]); // the diagonal a-b
            var other = Fit([[quad[0], quad[1], quad[3]], [quad[1], quad[2], quad[3]]]);
            if (other * 2 < used && used - other > 1e-6) count++;
        }
        return count;
    }

    /// <summary>
    /// The ridge crest traced from the fixture's field: for each texel row whose whole tent lies in the texture (v 0.33 to 0.68),
    /// the centroid of the row's rise above 0.5, as a point in uv; the points in row order are the crest, a polyline.
    /// </summary>
    private static Vector2[] Crest()
    {
        var field = DetailField();
        var points = new List<Vector2>();
        for (var y = 21; y <= 43; y++)
        {
            double sum = 0, at = 0;
            for (var x = 32; x < 64; x++)
            {
                var h = field.Sample(new Vector2((x + 0.5f) / 64, (y + 0.5f) / 64)) - 0.5;
                if (h <= 0) continue;
                sum += h; at += h * (x + 0.5) / 64;
            }
            points.Add(new Vector2((float)(at / sum), (y + 0.5f) / 64));
        }
        return [.. points];
    }

    private static double Cross2(Vector2 o, Vector2 a, Vector2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

    /// <summary>Whether the segment p - q passes through the crest polyline (strictly across one of its pieces).</summary>
    private static bool Crosses(Vector2[] crest, Vector2 p, Vector2 q) => Enumerable.Range(0, crest.Length - 1).Any(i =>
        Math.Sign(Cross2(p, q, crest[i])) * Math.Sign(Cross2(p, q, crest[i + 1])) < 0 && Math.Sign(Cross2(crest[i], crest[i + 1], p)) * Math.Sign(Cross2(crest[i], crest[i + 1], q)) < 0);

    private static double DistanceTo(Vector2[] crest, Vector2 p) => Enumerable.Range(0, crest.Length - 1).Min(i =>
    {
        Vector2 a = crest[i], d = crest[i + 1] - a;
        var t = Math.Clamp(Vector2.Dot(p - a, d) / d.LengthSquared(), 0, 1);
        return (p - (a + d * t)).Length();
    });

    /// <summary>
    /// The edges of the top that cross the crest, whose quad T-275's rules would let flip (both faces of the top, strictly
    /// convex seen from above, the other diagonal not already an edge) and whose other diagonal lies along the crest: both of
    /// its ends within 0.02 m of it (and not across it). Each is a place where a flip could have put the edge along the ridge.
    /// An edge shorter than one texel of the field is not counted as a miss (the person's ruling, 2026-12-01): the field cannot place
    /// the ridge finer than that; those are counted in <paramref name="subTexel"/>. Nor does an edge with an end within a quarter texel
    /// (0.016 m) of the traced crest (the person's second ruling, 2026-12-01): the crest is traced only to a texel.
    /// </summary>
    private static List<(int A, int B)> MissedFlips(PolygonMesh m, Vector2[] crest, out int crossing, out int subTexel)
    {
        crossing = subTexel = 0;
        var texel = 4.0 / DetailField().Width; // the field cannot place the ridge finer than one texel
        var missed = new List<(int, int)>();
        var edges = Quads(m).Select(q => (q.A, q.B)).ToHashSet();
        Vector2 Uv(int v) => new(m.Vertices[v].X / 4, m.Vertices[v].Z / 4);
        foreach (var (a, b, c, d) in Quads(m))
        {
            if (!Crosses(crest, Uv(a), Uv(b))) continue;
            crossing++;
            Vector2[] quad = [Uv(a), Uv(c), Uv(b), Uv(d)];
            var signs = Enumerable.Range(0, 4).Select(k => Math.Sign(Cross2(quad[k], quad[(k + 1) % 4], quad[(k + 2) % 4]))).ToList();
            if (signs.Any(s => s != signs[0]) || signs[0] == 0) continue; // not strictly convex: cannot flip
            if (Enumerable.Range(0, 4).Any(k => Math.Abs(Cross2(quad[k], quad[(k + 1) % 4], quad[(k + 2) % 4])) <= 1e-6 * 2 * Math.Max((quad[0] - quad[2]).LengthSquared(), (quad[1] - quad[3]).LengthSquared()) / 4)) continue;
            if (edges.Contains(c < d ? (c, d) : (d, c))) continue;
            if (DistanceTo(crest, Uv(c)) * 4 > 0.02 || DistanceTo(crest, Uv(d)) * 4 > 0.02 || Crosses(crest, Uv(c), Uv(d))) continue;
            if ((m.Vertices[a] - m.Vertices[b]).Length() < texel || Math.Min(DistanceTo(crest, Uv(a)), DistanceTo(crest, Uv(b))) * 4 <= texel / 4) subTexel++; else missed.Add((a, b));
        }
        return missed;
    }

    [Fact]
    public void After_the_flips_no_edge_crosses_the_ridge_crest_where_a_flip_could_have_put_it_along_the_crest()
    {
        var crest = Crest();
        var before = MissedFlips(Unflipped(), crest, out _, out var subBefore);
        var after = MissedFlips(Flipped(), crest, out var crossing, out var subTexel);
        Assert.True(crossing > 5, $"{crossing} edges cross the crest after the flips");
        Console.Error.WriteLine($"ridge crest: {crossing} crossing edges, {after.Count} misses of a texel or longer, {subTexel} sub-texel misses ignored (unflipped: {before.Count} and {subBefore})");
        Assert.True(after.Count == 0, $"{after.Count} of {crossing} crossing edges (a texel or longer) could lie along the crest (before the flips: {before.Count}): {string.Join(", ", after.Take(5))}");
    }

    [Fact]
    public void Flips_add_no_vertex_keep_the_mesh_closed_the_rest_unchanged_and_fit_no_worse()
    {
        PolygonMesh before = Unflipped(), after = Flipped();
        Assert.Equal(before.Vertices, after.Vertices);
        Assert.Equal(before.LiveFaces.Count(), after.LiveFaces.Count());
        Assert.True(MeshReport.Create(after).Closed);
        foreach (var f in Enumerable.Range(1, 5)) Assert.Equal(before.Faces[f].Loop, after.Faces[f].Loop);
        Assert.Equal(before.Style!.FacesOf(DetailGroup)!.Order(), after.Style!.FacesOf(DetailGroup)!.Order());
        Assert.Equal(before.Uvs!.MappedFaces.Count, after.Uvs!.MappedFaces.Count);
        foreach (var f in after.Style!.FacesOf(DetailGroup)!) // each corner keeps the UV of its vertex
            Assert.True(after.Uvs!.Of(f)!.Zip(after.Faces[f].Loop).All(c => Math.Abs(c.First.X - after.Vertices[c.Second].X / 4) < 1e-4 && Math.Abs(c.First.Y - after.Vertices[c.Second].Z / 4) < 1e-4));

        var field = DetailField();
        double Error(PolygonMesh m)
        {
            var top = m.Style!.FacesOf(DetailGroup)!.Select(f => m.Faces[f].Loop.Select(v => m.Vertices[v]).ToArray()).ToList();
            var total = 0.0;
            for (var i = 0; i < 100; i++)
                for (var j = 0; j < 100; j++)
                {
                    double x = (i + 0.5) * 0.04, z = (j + 0.5) * 0.04;
                    foreach (var t in top)
                    {
                        double Cross(Vector3 p, Vector3 q, double px, double pz) => (q.X - p.X) * (pz - p.Z) - (q.Z - p.Z) * (px - p.X);
                        var area = Cross(t[0], t[1], t[2].X, t[2].Z);
                        var (wa, wb) = (Cross(t[1], t[2], x, z) / area, Cross(t[2], t[0], x, z) / area);
                        if (wa < -1e-9 || wb < -1e-9 || 1 - wa - wb < -1e-9) continue;
                        var y = wa * t[0].Y + wb * t[1].Y + (1 - wa - wb) * t[2].Y;
                        var wanted = 0.5 + Amount * (field.Sample(new Vector2((float)x / 4, (float)z / 4)) - 0.5);
                        total += (y - wanted) * (y - wanted);
                        break;
                    }
                }
            return total;
        }
        Assert.True(Error(after) <= Error(before), $"error {Error(after):G4} against {Error(before):G4} before the flips");
    }

    /// <summary>A unit square in two triangles with the diagonal 0 - 2; the rise is a ridge along the other diagonal.</summary>
    private static (PolygonMesh Mesh, Func<Vector3, Vector2?, double> Rise) Quad() =>
        (Make([new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(0, 0, 1)], [[0, 3, 2], [0, 2, 1]]),
            (p, _) => Math.Max(0, 1 - Math.Abs(p.X - p.Z) / 0.3));

    [Fact]
    public void A_pair_flips_to_the_diagonal_that_follows_the_ridge_and_a_hard_edge_a_colour_or_a_border_hold_it()
    {
        // Ridge along x = z, which is the diagonal 0 - 2: already along it, so nothing flips. Along x + z = 1 it flips to 1 - 3.
        var (mesh, along) = Quad();
        Assert.Equal(mesh.Faces[0].Loop, Ok(HeightFlips.Flip(mesh, [0, 1], new HashSet<int>(), along)).Faces[0].Loop);

        Func<Vector3, Vector2?, double> across = (p, _) => Math.Max(0, 1 - Math.Abs(p.X + p.Z - 1) / 0.3);
        var flipped = Ok(HeightFlips.Flip(mesh, [0, 1], new HashSet<int>(), across));
        Assert.All(new[] { 0, 1 }, f => Assert.Contains(1, flipped.Faces[f].Loop));
        Assert.All(new[] { 0, 1 }, f => Assert.Contains(3, flipped.Faces[f].Loop));

        var hard = mesh.WithShade(MeshShade.Flat.WithEdges([(0, 2)], true));
        Assert.Equal(mesh.Faces[0].Loop, Ok(HeightFlips.Flip(hard, [0, 1], new HashSet<int>(), across)).Faces[0].Loop);
        var coloured = mesh.WithStyle(FaceStyle.None.WithColour([0], "#ff0000"));
        Assert.Equal(mesh.Faces[0].Loop, Ok(HeightFlips.Flip(coloured, [0, 1], new HashSet<int>(), across)).Faces[0].Loop);
        Assert.Equal(mesh.Faces[0].Loop, Ok(HeightFlips.Flip(mesh, [0], new HashSet<int>(), across)).Faces[0].Loop); // the other face is outside the selection
    }
}
