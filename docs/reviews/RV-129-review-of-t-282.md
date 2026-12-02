---
description: >-
  Review of T-282
---
# RV-129 — Review of T-282

**Status:** Answered

**Reviews:** T-282

**Round:** 1

**Previous:** —

**Diff:** bc5e05290706673b541f99e86b197a8350d393e1 against origin/main

**Reviewer:** claude-opus-5-5 (two fresh agents)

<!-- Diff: `<patch-id> against <base>`, the `git patch-id --stable` of `git diff <base>...HEAD`
     with the tracker's docs/ left out (reviews.diff_patch_id computes it). Reviewer: the model
     or agent that reviewed. The reviewer writes one ### per finding under ## Findings, saying
     what was found and where, with an **Outcome:** line left as —; the implementer fills each
     with `fixed`, `skipped: <reason>` or `no change needed: <reason>`, then sets
     **Status:** Answered. Several reviewers in one round write into this one file, each under
     its own `## Findings: <its part>` heading in place of ## Findings; every ### under any of
     them is a finding. See the cairn skill's references/artifacts.md and orchestration.md. -->

## Findings: the measure and its rounds

### Coincident vertices share one move, so one face is mis-measured and every refine runs all 8 rounds

The moves are keyed by flat position alone (`moves`, `used`: src/Carve.Core/Displace.cs:249, 257; written at
Displace.cs:359; looked up through `Exact` at src/Carve.Core/Tessellation.cs:416 and 426). Two distinct vertices at one
position (an unwelded crease, a detached part, a mirror before weld, two-sided card faces whose cuts make coincident
inner vertices) get one entry: Remeasure writes the move of whichever comes last in the `corners` set, and the measure
reads that move for both. Displace moves each by its own normal. Failure case: two quads meeting at a right angle along
an edge whose vertices are not shared, both selected, no axis, noise. The edge vertices of one quad are measured as
moving along the other quad's normal, so the tolerance does not hold along that edge on one side. The `changed` test
(Displace.cs:360) also fails to settle: `used[at]` holds one value, the vertex whose move differs from it is flagged
every round, and the loop always runs to `MaxRounds`. That costs 8 full cuts, flip passes and remeasures, and it lands
on the shortcut the spec says has never been seen. Possible fixes: key by (original face, position), which both sides
know (Refine has `f`, and RefinedCut can map pieces to their face through `cut.Split`). Or find positions with more
than one vertex in Remeasure and leave them out of `moves` and `changed`, which falls back to today's reading for them.
I found this by reading the code; I did not run a scratch test for it.

**Outcome:** fixed

`Remeasure` gives no move to a position two of the vertices it moves share, so each face reads it as its own; the rounds now end on the result's triangles being within tolerance under their own moves (below), not on the moves holding still, so such a refine no longer runs to the cap. Not covered by a test: a fold of two unwelded quads passed with and without the fix (a wrong direction there only over-refines), so it was not kept.

### The change threshold looks only at the corner's displacement, not at the direction the measure blends

Remeasure (Displace.cs:360) flags a corner only when `Along * Rise` moves by more than tolerance/1000. The measure also
uses a corner's `Along` on its own: a point between the corners moves along the barycentric blend of the corners'
directions times the field's height at that point (Tessellation.cs, `Measured`, the non-plain `surface`). When a
corner's rise is about 0, any change in its direction goes unseen, yet it shifts the reference surface inside the
triangle by up to `w * |dir' - dir| * h(p)`. Failure case: a graph that sits at midlevel over a region (a step graph with
its low side at midlevel, as `feature_level` scenes use), the cube top, no axis. A border vertex that first appears in
the last round is measured with the face's plain direction (+y), because it has no entry in `moves` yet. Its real
direction is about (0,1,1)/sqrt 2. Both readings have rise 0, so nothing is flagged and the loop ends. A triangle from
that corner to corners on the high side of the step is then judged with interior points pushed along the wrong blend.
At the centroid of a 45-degree change with height H, that is about 0.25 H of error that the measure never saw, which can
be many times the tolerance. Comparing direction and rise separately would close this: flag when the rise changes by
more than tol/1000, or when the direction changes and the triangle has any nonzero height. Since a corner's direction
matters wherever the field is nonzero, the simplest choice is to flag any corner that was read with the plain fallback
(`!moves.ContainsKey(at)` when `Moved` was called) and whose real direction is not the face's.

**Outcome:** fixed

the change threshold is gone. A round now ends when every triangle of the flipped result, measured with the moves displace will make (`Worst` with `Remeasure`'s moves), is within tolerance or at min_edge; what is still over after 8 rounds is added to over_tolerance. A direction change that matters is caught there directly.

### Remeasure works on a different vertex set from the one displace moves

Remeasure (Displace.cs:344-363) reads heights and normals for every corner of the pieces. Displace reads them only for
the corners it moves: pieces' corners less `Border` under pin_border, and less stranded vertices without an axis. This
causes two mismatches.
(a) Stranded vertices (zero area normal, no axis) are skipped at Displace.cs:356, so the measure falls back to moving
them along the face by the face's own height. Displace leaves them where they are and warns. Failure case: a card
whose two faces are both selected, attached to a solid so that displace still runs. The card-only vertices are
measured as moving by up to the field's height, but they stay flat, so their triangles are not held to the tolerance.
Reading them as unmoved (`Moves = false`) would match displace.
(b) `Heights` runs on the wider set (Displace.cs:349). A pinned border vertex that lies on no face with UVs makes it
fail, and `Remeasure` then returns false on round 1. Displace's own `Heights` leaves border vertices out, so it still
succeeds, and the whole T-282 measure is silently skipped (plain readings throughout). Failure case: a graph source and
pin_border, where one small selected face on the border has no UVs and every corner of it is on the border. This is
rare, but it costs nothing to avoid: pass Remeasure the set displace will move.

**Outcome:** fixed

`Remeasure` now takes the vertices displace moves (the pieces' corners less the pinned border), so a pinned vertex on no face with UVs no longer stops it, and a vertex with no normal and no axis gets a zero move (it stays).

## Findings: the flips, cost and tests

### The pinned-rim excusal lets flips build wide ramps to the border that refine itself would have split

`Worst` excuses a triangle that is over tolerance only because a corner is pinned: it takes the unpinned reading
(src/Carve.Core/Displace.cs:333). `TryFlip` then accepts such a triangle as within tolerance
(src/Carve.Core/HeightFlips.cs:139-145). Refine does not work that way. Its excusal (`Excused`,
src/Carve.Core/Tessellation.cs:499) only stops a triangle that min_edge has already stopped from being counted. Any
over-tolerance triangle with an edge above min_edge is still split, and that is what keeps the drop to a pinned border
"within tolerance or min_edge wide" (DisplaceTool.cs:42). A flip can join a rim vertex to an interior vertex further
away and so make that drop wide again, and the check lets it through.

Measured on the documented cube-top example (noise 7/0.2/3, amount 0.1, faces [3], pin_border, refine
0.005/0.25/0.02), in a scratch copy, with every piece read by `Worst` without the excusal, as refine's `Over` reads it:

| Mesh | Pieces over tolerance | Longest edge above min_edge |
|---|---|---|
| The cut before flips | 244 | 0 (all 244 have a pinned corner) |
| After the flips, each of 3 rounds | 141 to 152 | 122 to 132 (all have a pinned corner) |

`over_tolerance` reports 0. Base flips had no check at all, so this is not a regression. But the new check is meant to
hold the flips to refine's measure, and at the rim it does not. One possible fix: in the flip check, excuse a triangle
only when its longest edge is already at min_edge, as refine's own rule would leave it.

**Outcome:** fixed

`Worst` excuses a pinned corner's cliff only at min_edge (1e-4 slack for the mesh's floats), as refine does, so a flip can no longer widen the drop to the rim into a ramp. A first fix read every wide over-tolerance triangle as infinitely over; that also barred the flips that tidy a hard step's walls (scenario-cuts' feature frames went back to comb walls), so it was narrowed to the pinned excusal. The person chose this (B) over keeping the ramps on 2026-12-02, from scenario-cuts' refine frames at the rim.

### The UV seam test cannot fail: with an axis the seam mean cancels out of the measure, and the test's field reads alike on both sides

`Two_faces_meeting_at_a_uv_seam_are_within_tolerance_where_displace_reads_the_seam_mean`
(tests/Carve.Core.Tests/RefineTests.cs:195) passes on the base code. I built origin/main in a scratch worktree, added a
base-logic `RefinedCut` shim and copied the class in. The cube test failed there (36 of 794 over), so that test is good.
The seam test passed. There are two reasons:

1. The field is `0.5 + 0.4 sin(4πu)`. It reads about 0.5 at both u 0.5 and u 0.75 (RefineTests.cs:200, 202), so the
   seam vertices' mean equals each side's own height.
2. More fundamentally, the test gives an axis. With every corner moving along the same direction, the measure's
   correction `Σ w_k (rise_k − own_k)` appears both in the surface and in the triangle through the displaced corners, and
   cancels. The error reduces to `|h(p) − Σ w_k own_k|`, which is exactly the base measure. This holds in `Measured`
   (Tessellation.cs) and in `Worst` alike, and in the test's `Held`, which restates the same model. I checked it by
   changing the UV offset to 0.125 (u 0.5 against 0.625, a seam step of 0.04 m against a tolerance of 0.002). The base
   still passes.

So the seam test checks nothing that T-282 changed. Without an axis, the seam mean enters only through the blended
directions, as a second-order term. That is the only case in which a seam test could see the change, and it would need
a field that differs across the seam.

The docs repeat the claim. The guide says "and at a seam's mean height, so it holds ... across UV seams"
(guide/meshes-colours-and-surfaces.md:12). Under this model, the tolerance at a seam held before T-282 too: the measure
counts the seam's jump as part of the target surface rather than as error.

More generally, `Held` (RefineTests.cs:228-271) is independent of the implementation in its normals, its corner means
and its check that displace moved each corner. Its surface between the corners is the implementation's formula
restated. Fix: make the seam test axis-free on a bent pair of faces, with a field that differs across the seam, and
check that it fails on the base. Or drop the seam claim from the docs.

**Outcome:** fixed

replaced by `A_fold_on_a_uv_seam_is_within_tolerance_where_displace_reads_the_seam_mean`: two quads folded 90 degrees, no axis, a seam on the fold with the field reading about 0.22 on one side and 0.20 on the other, amount 0.3. It fails on the old measure (8 of 102 triangles over, worst 0.025 against 0.004) and passes on the new one. A larger seam jump on a fold is a step no triangulation follows (the jump times the change in direction does not shrink with size); the guide now says such a seam is split down to min_edge. The cube test also fails on the old measure (36 of 794 over). `Held`'s surface between corners is the definition the task states, so it restates it by design; its normals, corner means and corner moves are worked independently.

### The docs say flips need both new triangles within tolerance; the code also lets an over-tolerance pair flip

The Reference says a pair takes the better diagonal "when both are within tolerance, read as above"
(src/Carve.Server/DisplaceTool.cs:42). The guide says "where its triangles stay within `tolerance`"
(guide/meshes-colours-and-surfaces.md:12). The code (HeightFlips.cs:143-144) also flips a pair that is already over
tolerance when the new pair is no worse than the old pair's worst. The As built says this was the fix for
scenario-cuts' `feature-with` walls. The code also excuses triangles that are over only because of a pinned corner (see
the first finding). A reader of `help` would conclude that a flip never leaves a triangle over tolerance, which is not
true near a hard step or a pinned rim. One clause fixes it, for example: "when both are within tolerance, or no worse
than the pair they replace".

**Outcome:** fixed

`Reference` and the guide now say a flip keeps a pair within tolerance or, for a pair already over it, no worse, and that a flip never makes a triangle over tolerance wider than min_edge, a ramp to a pinned border included; `Reference` also says how the rounds end and that the leftover is counted.

### The timing test is close to its bound, and the flip check has no obvious cheap cut

`A_refine_near_the_budget_takes_well_under_a_minute` (tests/Carve.Core.Tests/RefineTests.cs:277) reaches the 60 s bound
under load. I instrumented a scratch copy of HEAD (Debug, test run alone; each time is the mean of 3 runs):

| Step | Time |
|---|---|
| Refine | 13.0 s (one round: with an axis and noise nothing changed) |
| Flips without the check | 11.7 s |
| Flips with the check | 27.5 to 29.6 s |
| Remeasure | 0.6 s |
| Displace | 2.3 s |

The check adds about 16 s. That time goes to 708k triangle measures (793k `Worst` calls, so only 11% are cache hits),
4.9M noise reads (about 6 s), and about 17M lookups in the `risen` memo plus the per-sample arithmetic.

Two cuts I tried do not help:
- Sharing one memo between the flips' fit and `Worst` saves 0.75M of 9.0M reads, with no measurable time change.
- Removing `Worst`'s memo costs 11 s more (16.8M reads), so the memo is worth keeping.

Each `Worst` call is a flip the fit has already chosen, and both new triangles must be read in full to show they are
within tolerance. I found no safe way to skip work. The remaining headroom is a risk to report, not a code fix: about
43 s alone against 60 s, and the test failed at 91.5 s in a loaded verify run. A heavier machine load, or a later
change, will fail it again. This is the person's call; the test must not be loosened.

**Outcome:** no change needed: the bound is kept. On a quiet machine the test takes 41 s (base 26 s); it went over only in a fully loaded verify and passed on its own. The cost is recorded in the task's As built.


## Summary

Seven findings from two reviewers: six fixed, one (the timing bound) no change needed. The rounds now end on the result being within tolerance under its own moves, flips never make a wide over-tolerance triangle, and the seam test was rebuilt so that it fails on the old measure. The fixes changed code, so a second round reviews them.
