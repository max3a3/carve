using System.Numerics;
using Xunit;
using static Carve.Core.Tests.TestMeshes;

namespace Carve.Core.Tests;

/// <summary>T-274: displace's refine, error-driven refinement, on M-42's fixture (<see cref="TestMeshes.DetailSlab"/>).</summary>
[Trait("Tier", "unit")]
public class RefineTests
{
    private const float Amount = 0.2f;
    private static readonly Refinement Refine = new(0.005, 0.3, 0.04);
    private const int DetailTop = 0;
    private static readonly Vector3 Up = Vector3.UnitY;

    private static EditResult Refined(PolygonMesh mesh, Refinement refine, out DisplaceReport? report) =>
        Displacement.Displace(mesh, null, new FieldSource(DetailField(), "detail"), Amount, 0.5f, Up, out report,
            [DetailTop], pinBorder: true, refine: refine);

    /// <summary>The top's triangles (the group after the edit), projected to x-z.</summary>
    private static List<(Vector3 A, Vector3 B, Vector3 C)> Top(PolygonMesh mesh) =>
        [.. mesh.Style!.FacesOf(DetailGroup)!.Select(f => mesh.Faces[f].Loop).Select(l => (mesh.Vertices[l[0]], mesh.Vertices[l[1]], mesh.Vertices[l[2]]))];

    /// <summary>
    /// The displaced surface's height at (x, z), from the triangle it lies in, that triangle's longest edge, and whether it
    /// touches the slab's rim.
    /// </summary>
    private static (double Y, double Longest, bool Rim) HeightAt(List<(Vector3 A, Vector3 B, Vector3 C)> top, double x, double z)
    {
        foreach (var (a, b, c) in top)
        {
            double Cross(Vector3 p, Vector3 q, double px, double pz) => (q.X - p.X) * (pz - p.Z) - (q.Z - p.Z) * (px - p.X);
            var area = Cross(a, b, c.X, c.Z);
            var (wa, wb) = (Cross(b, c, x, z) / area, Cross(c, a, x, z) / area);
            var wc = 1 - wa - wb;
            if (wa < -1e-9 || wb < -1e-9 || wc < -1e-9) continue;
            var longest = new[] { a - b, b - c, c - a }.Max(e => new Vector2(e.X, e.Z).Length());
            static bool OnRim(Vector3 p) => p.X is < 1e-4f or > 4 - 1e-4f || p.Z is < 1e-4f or > 4 - 1e-4f;
            return (wa * a.Y + wb * b.Y + wc * c.Y, longest, OnRim(a) || OnRim(b) || OnRim(c));
        }
        throw new InvalidOperationException($"({x}, {z}) is on no top triangle");
    }

    [Fact]
    public void The_refined_surface_is_within_tolerance_of_the_field_on_a_100_by_100_grid()
    {
        // The person, 2026-12-01: an independent grid across the group, skipping only the triangles on the pinned rim (the
        // filter's accepted cliff, T-263's ramp) and those min_edge stopped (reported).
        var mesh = Ok(Refined(DetailSlab(), Refine, out var report));
        var top = Top(mesh);
        var field = DetailField();
        var (missed, checkedCount, stopped) = (new List<string>(), 0, 0);
        for (var i = 0; i < 100; i++)
            for (var j = 0; j < 100; j++)
            {
                var (x, z) = ((i + 0.5) * 0.04, (j + 0.5) * 0.04);
                var (y, longest, rim) = HeightAt(top, x, z);
                if (rim) continue;
                if (longest <= Refine.MinEdge * 1.0001) { stopped++; continue; }
                checkedCount++;
                var wanted = 0.5 + Amount * (field.Sample(new Vector2((float)x / 4, (float)z / 4)) - 0.5);
                if (Math.Abs(y - wanted) > Refine.Tolerance) missed.Add($"({x:F2}, {z:F2}) off {y - wanted:F4}");
            }
        Assert.True(checkedCount > 8000, $"checked {checkedCount}, stopped {stopped}");
        Assert.True(missed.Count == 0, $"{missed.Count} of {checkedCount} grid points over tolerance: {string.Join("; ", missed.Take(10))}");
        Assert.Equal(84, report!.OverTolerance); // RV-126: the step's edge, which min_edge stops; the triangles on the pinned rim are not counted
    }

    [Fact]
    public void The_flat_half_is_no_denser_than_uniform_at_max_edge_and_the_whole_lighter_than_uniform_at_min_edge()
    {
        var refined = Ok(Refined(DetailSlab(), Refine, out _));
        var coarse = Ok(Tessellation.Tessellate(DetailSlab(), Refine.MaxEdge, [DetailTop]));
        var fine = Ok(Tessellation.Tessellate(DetailSlab(), Refine.MinEdge, [DetailTop]));
        // The flat half less max_edge at each side: the field wraps at x = 0 and the ridge meets x = 2.
        const float Margin = 0.3f;
        static int FlatHalf(PolygonMesh m) => m.Vertices.Count(p => p.Y > 0.25f && p.X is > Margin and < 2 - Margin);
        Assert.True(FlatHalf(refined) <= FlatHalf(coarse), $"flat half: refined {FlatHalf(refined)}, uniform at max_edge {FlatHalf(coarse)}");
        Assert.True(refined.Vertices.Count < fine.Vertices.Count / 4, $"refined {refined.Vertices.Count}, uniform at min_edge {fine.Vertices.Count}");
        Assert.True(refined.Vertices.Count > coarse.Vertices.Count, "refinement added nothing where the field has detail");
    }

    [Fact]
    public void Neighbours_are_unmoved_and_unsplit_and_the_mesh_stays_closed()
    {
        var slab = DetailSlab();
        var result = Refined(slab, Refine, out _);
        var mesh = Ok(result);
        for (var v = 0; v < slab.Vertices.Count; v++) Assert.Equal(slab.Vertices[v], mesh.Vertices[v]);
        Assert.Equal([DetailTop], result.Split.Select(s => s.Face));
        for (var f = 1; f < slab.Faces.Count; f++)
        {
            // A side keeps its corners in order and gains only points on its rim, which stay on its plane.
            var loop = mesh.Faces[f].Loop;
            Assert.Equal(slab.Faces[f].Loop, loop.Where(v => v < slab.Vertices.Count));
            Assert.All(loop, v => Assert.Equal(0, Vector3.Dot(mesh.Vertices[v] - slab.Vertices[slab.Faces[f].Loop[0]], slab.FaceNormal(f)), 5));
        }
        var report = MeshReport.Create(mesh);
        Assert.True(report.Closed);
        Assert.Equal(MeshReport.Create(slab).Warnings, report.Warnings);
    }

    [Fact]
    public void Refinement_is_deterministic_and_reports_what_min_edge_stopped()
    {
        var first = Ok(Refined(DetailSlab(), Refine, out var a));
        var again = Ok(Refined(DetailSlab(), Refine, out var b));
        Assert.Equal(first.Vertices, again.Vertices);
        Assert.Equal(a!.OverTolerance, b!.OverTolerance);

        // A floor too coarse for the step leaves triangles over, counted and warned of.
        Ok(Refined(DetailSlab(), Refine with { MinEdge = 0.2 }, out var coarse));
        Assert.True(coarse!.OverTolerance > 0);
        Assert.Contains(coarse.Warnings, w => w.Contains("still over tolerance") && w.Contains("min_edge 0.2"));
    }

    [Fact]
    public void Noise_refines_too_and_shared_edges_between_selected_faces_stay_matched()
    {
        // Two faces of a grid share an edge; refinement splits it for both, so the mesh stays closed with no T-junction.
        var grid = Grid(2, 1);
        var result = Displacement.Displace(grid, null, new NoiseSource(3, 0.2, 3), 0.1f, 0.5f, Vector3.UnitZ, out var report,
            [0, 1], refine: new Refinement(0.002, 0.2, 0.01));
        var mesh = Ok(result);
        Assert.True(mesh.Vertices.Count > Ok(Tessellation.Tessellate(grid, 0.2, [0, 1])).Vertices.Count);
        var edges = mesh.LiveFaces.SelectMany(f => mesh.Faces[f].Loop.Select((v, i) => (v, w: mesh.Faces[f].Loop[(i + 1) % mesh.Faces[f].Loop.Count])))
            .GroupBy(e => e.v < e.w ? (e.v, e.w) : (e.w, e.v)).ToList();
        // Open grid: every edge is on one or two faces, never a dangling half of a split edge inside.
        var inner = edges.Where(g => g.Count() == 1).Select(g => g.Key).Where(e =>
            mesh.Vertices[e.Item1].X is > 0.01f and < 0.49f && mesh.Vertices[e.Item1].Y is > 0.01f and < 0.24f).ToList();
        Assert.Empty(inner);
        Assert.Equal(0, report!.OverTolerance);
    }

    [Fact]
    public void Refine_needs_faces_and_a_floor_below_its_cap()
    {
        var field = new FieldSource(DetailField(), "detail");
        var byVertices = Displacement.Displace(DetailSlab(), [4, 5], field, Amount, 0.5f, Up, out _, refine: Refine);
        Assert.Contains(byVertices.Errors, e => e.Element == "refine");
        var upsideDown = Displacement.Displace(DetailSlab(), null, field, Amount, 0.5f, Up, out _, [DetailTop], refine: new Refinement(0.01, 0.1, 0.2));
        Assert.Contains(upsideDown.Errors, e => e.Element == "refine.min_edge");
        var zero = Displacement.Displace(DetailSlab(), null, field, Amount, 0.5f, Up, out _, [DetailTop], refine: new Refinement(0, 0.1, 0.01));
        Assert.Contains(zero.Errors, e => e.Element == "refine.tolerance");
    }

    [Fact]
    public void The_hard_stop_refuses_a_refinement_that_passes_it_and_changes_nothing()
    {
        var field = DetailField();
        var refining = new Refining(1e-6, 0.001, _ => Up, (_, uv) => Amount * (field.Sample(uv!.Value) - 0.5));
        var result = Tessellation.Tessellate(DetailSlab(), 0.3, [DetailTop], 2_000, refining, out _, out _);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Element == "refine" && e.Message.Contains("2,000"));
    }

    [Fact]
    public void The_help_example_refines_the_cube_top_by_noise()
    {
        var result = Displacement.Displace(Cube(), null, new NoiseSource(7, 0.2, 3), 0.1f, 0.5f, null, out var report, [3],
            pinBorder: true, refine: new Refinement(0.005, 0.25, 0.02));
        var mesh = Ok(result);
        Assert.True(MeshReport.Create(mesh).Closed);
        Assert.InRange(result.NewVertices.Count, 25, 3000);
        // RV-126: the cliff to the pinned rim is accepted, so it is neither counted nor warned of.
        Assert.Equal(0, report!.OverTolerance);
        Assert.DoesNotContain(report.Warnings, w => w.Contains("still over tolerance"));
    }
}

/// <summary>
/// T-282: refine's tolerance holds with no axis and no pin, where displace moves a vertex along its area-weighted normal, and
/// at a UV seam, where it reads the mean of the vertex's corners. The moves and the error are worked here from the flat cut.
/// </summary>
[Trait("Tier", "unit")]
public class RefineAlongDisplaceTests
{
    [Fact]
    public void A_cube_top_refined_without_axis_or_pin_is_within_tolerance_on_its_border_triangles()
    {
        var source = new NoiseSource(7, 0.2, 3);
        var refine = new Refinement(0.005, 0.25, 0.02);
        var flat = Ok(Displacement.RefinedCut(Cube(), source, 0.1f, 0.5f, null, [3], false, refine, out var cut, out _));
        var displaced = Ok(Displacement.Displace(Cube(), null, source, 0.1f, 0.5f, null, out _, [3], refine: refine));
        static bool OnRim(Vector3 p) => p.X is < 1e-5f or > 1 - 1e-5f || p.Z is < 1e-5f or > 1 - 1e-5f;
        var held = Held(flat, displaced, [3, .. cut.NewFaces], null, 0.1f, (at, _) => Noise.Height(at, source), refine, OnRim);
        Assert.True(held.Rim > 50, $"checked {held.Rim} triangles on the top's border");
        Assert.True(held.Missed.Count == 0, $"{held.Missed.Count} of {held.Checked} triangles over tolerance: {string.Join("; ", held.Missed.Take(10))}");
        // The border's vertices go out sideways as well as up: along the top's normal the measure would be wrong there.
        Assert.Contains(flat.Vertices.Select((p, v) => (p, v)).Where(x => x.p.Y > 1 - 1e-5f && OnRim(x.p)),
            x => Math.Abs(displaced.Vertices[x.v].X - x.p.X) + Math.Abs(displaced.Vertices[x.v].Z - x.p.Z) > 0.01f);
    }

    [Fact]
    public void A_fold_on_a_uv_seam_is_within_tolerance_where_displace_reads_the_seam_mean()
    {
        // Two quads folded along x = 0.5 (A in y = 0, facing +y; B in x = 0.5, facing +x), no axis, so the fold's corners
        // move out along the diagonal. A maps u 0..0.5 and B u 0.55..0.8: across the fold the field reads 0.1 on A's side and
        // about 0.12 on B's, and displace moves each fold vertex by the mean. With a single direction the seam's mean cancels
        // out of the error (RV-129); along a varying one it does not.
        var fold = Make([new(0, 0, 0), new(0.5f, 0, 0), new(0.5f, 0, 0.5f), new(0, 0, 0.5f), new(0.5f, 0.5f, 0), new(0.5f, 0.5f, 0.5f)],
            [[0, 3, 2, 1], [1, 4, 5, 2]]);
        Vector2 Uv(int f, Vector3 p) => f == 0 ? new(p.X, p.Z * 2) : new(0.52f + p.Y * 0.5f, p.Z * 2);
        var uvs = new[] { 0, 1 }.Select(f => KeyValuePair.Create(f, (IReadOnlyList<Vector2>?)fold.Faces[f].Corners.Select(v => Uv(f, fold.Vertices[v])).ToArray()));
        var mesh = fold.WithUvs(MeshUvs.None.WithFaces(uvs));
        var field = new HeightField(256, 4, [.. Enumerable.Range(0, 1024).Select(i => (float)(0.5 + 0.4 * Math.Sin(2 * Math.PI * (((i % 256) + 0.5) / 256 + 0.125))))]);
        var source = new FieldSource(field, "wave");
        var refine = new Refinement(0.004, 0.25, 0.02);
        var flat = Ok(Displacement.RefinedCut(mesh, source, 0.3f, 0.5f, null, [0, 1], false, refine, out var cut, out _));
        var displaced = Ok(Displacement.Displace(mesh, null, source, 0.3f, 0.5f, null, out _, [0, 1], refine: refine));
        static bool OnFold(Vector3 p) => Math.Abs(p.X - 0.5f) < 1e-5f && Math.Abs(p.Y) < 1e-5f;
        var held = Held(flat, displaced, [0, 1, .. cut.NewFaces], null, 0.3f, (_, uv) => field.Sample(uv!.Value), refine, OnFold);
        Assert.True(held.Missed.Count == 0, $"{held.Missed.Count} of {held.Checked} triangles over tolerance: {string.Join("; ", held.Missed.Take(10))}");
        Assert.True(held.Rim > 10, $"checked {held.Rim} triangles on the fold");
    }

    [Fact]
    public void A_bent_quad_reports_nothing_over_that_min_edge_did_not_stop()
    {
        // RV-130: refine reads a bent face's points on its own triangles, the pieces are flat; that difference is no stale move.
        var bent = Make([new(0, 0, 0), new(0, 0, 1), new(1, 0.1f, 1), new(1, 0, 0)], [[0, 1, 2, 3]]);
        var result = Displacement.Displace(bent, null, new NoiseSource(7, 0.2, 3), 0.1f, 0.5f, null, out var report, [0],
            refine: new Refinement(0.002, 0.25, 0.02));
        Ok(result);
        Assert.Equal(0, report!.OverTolerance);
    }

    /// <summary>
    /// Each piece of the flat cut with its longest edge above min_edge, sampled at the measure's 25 points: the displaced
    /// triangle against the surface, each point moved along its corners' directions blended, by the field's height there
    /// plus the blend of how far each corner's height (displace's: the mean over its corners) is from the face's own.
    /// Also holds that displace moved every corner as worked here. <paramref name="marked"/> picks the triangles counted in Rim.
    /// </summary>
    private static (int Checked, int Rim, List<string> Missed) Held(PolygonMesh flat, PolygonMesh displaced, IReadOnlyCollection<int> pieces,
        Vector3? axis, float amount, Func<Vector3, Vector2?, double> height, Refinement refine, Func<Vector3, bool> marked)
    {
        var normals = new Vector3[flat.Vertices.Count];
        var sums = new Dictionary<int, (double Total, int Count)>();
        foreach (var f in flat.LiveFaces)
        {
            var corners = flat.Faces[f].Corners;
            var uvs = flat.Uvs?.Of(f);
            for (var k = 0; k < corners.Count; k++)
            {
                normals[corners[k]] += flat.FaceNormal(f) * (float)flat.FaceArea(f);
                var (total, count) = sums.GetValueOrDefault(corners[k]);
                sums[corners[k]] = (total + height(flat.Vertices[corners[k]], uvs?[k]), count + 1);
            }
        }
        double Rise(double h) => amount * (h - 0.5);
        Vector3 Along(int v) => axis ?? Vector3.Normalize(normals[v]);
        double RiseOf(int v) => Rise(sums[v].Total / sums[v].Count);

        var (checkedCount, rim, missed) = (0, 0, new List<string>());
        foreach (var f in pieces)
        {
            var c = flat.Faces[f].Corners;
            Assert.Equal(3, c.Count);
            foreach (var v in c)
                Assert.True((displaced.Vertices[v] - (flat.Vertices[v] + Along(v) * (float)RiseOf(v))).Length() < 1e-5f, $"vertex {v} moved otherwise");
            var p = c.Select(v => flat.Vertices[v]).ToArray();
            if (new[] { p[0] - p[1], p[1] - p[2], p[2] - p[0] }.Max(e => e.Length()) <= refine.MinEdge * 1.0001) continue;
            checkedCount++;
            if (p.Count(marked) >= 1) rim++;
            var uvs = flat.Uvs?.Of(f);
            var own = Enumerable.Range(0, 3).Select(k => Rise(height(p[k], uvs?[k]))).ToArray();
            var worst = 0.0;
            for (var i = 0; i <= 6; i++)
                for (var j = 0; i + j <= 6; j++)
                {
                    var w = new[] { i / 6.0, j / 6.0, (6 - i - j) / 6.0 };
                    if (w.Contains(1.0)) continue;
                    Vector3D Sum(Func<int, Vector3D> of) => of(0) * w[0] + of(1) * w[1] + of(2) * w[2];
                    var at = Sum(k => Vector3D.From(p[k]));
                    Vector2? uv = uvs is null ? null : uvs[0] * (float)w[0] + uvs[1] * (float)w[1] + uvs[2] * (float)w[2];
                    var rise = Rise(height(new Vector3((float)at.X, (float)at.Y, (float)at.Z), uv)) + Enumerable.Range(0, 3).Sum(k => w[k] * (RiseOf(c[k]) - own[k]));
                    var surface = at + Sum(k => Vector3D.From(Along(c[k]))) * rise;
                    var triangle = Sum(k => Vector3D.From(displaced.Vertices[c[k]]));
                    worst = Math.Max(worst, (surface - triangle).Length());
                }
            if (worst > refine.Tolerance) missed.Add($"face {f}{(p.Any(marked) ? " (marked)" : "")} off {worst:F4}");
        }
        return (checkedCount, rim, missed);
    }
}

/// <summary>RV-126: refine near the 200,000-vertex budget finishes well inside a minute.</summary>
[Trait("Tier", "regression")]
public class RefineTimingTests
{
    [Fact]
    public void A_refine_near_the_budget_takes_well_under_a_minute()
    {
        // The reviewer's case (a 6 x 6 quad, noise 7/0.3/5, refine 0.001/0.2/0.04, 272 s in Debug before), on an 8 x 8 quad at min_edge 0.025.
        var quad = Make([new(0, 0, 0), new(0, 0, 8), new(8, 0, 8), new(8, 0, 0)], [[0, 1, 2, 3]]);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = Displacement.Displace(quad, null, new NoiseSource(7, 0.3, 5), 1f, 0.5f, Vector3.UnitY, out _, [0],
            refine: new Refinement(0.001, 0.2, 0.025));
        clock.Stop();
        Assert.True(result.Succeeded, string.Join("; ", result.Errors));
        Assert.InRange(result.NewVertices.Count, 150_000, Tessellation.Budget);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), $"{result.NewVertices.Count} new vertices in {clock.Elapsed.TotalSeconds:F1} s");
    }
}
