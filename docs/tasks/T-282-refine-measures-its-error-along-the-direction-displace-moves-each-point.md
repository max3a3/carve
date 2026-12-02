---
description: >-
  Refine's error measure offsets points along the face normal while displace moves each vertex along its area-weighted normal (and reads a seam's mean UV), so without an axis the tolerance does not hold on border and angled triangles
---
# T-282 — Refine measures its error along the direction displace moves each point

**Status:** Done

**Pri:** P3

**Milestone:** — (off-milestone)

**Batch:** — (standalone)

**Depends on:** — (none)

## Goal

`refine`'s tolerance holds on every triangle with no `axis` given: the error is measured along the direction
`displace` moves each point, and the height is read as `displace` reads it at a UV seam.

## Scope

- In `src/Carve.Core/Displace.cs` (`Offset`, `Rise`) and the refine measure, use the vertex's area-weighted normal
  over all live faces (as `Displace` does), not the face normal, and the mean of a seam vertex's corner UVs. A new
  vertex's normal is known only after the cut, so this needs the measure re-run, or the normal estimated, after it.
- Core tests: a cube top refined without `axis` and unpinned, within tolerance on the border triangles; a UV seam.
- It changes refine's output when no axis is given, the documented cube-top example included: update the example's
  numbers, and have the Cuts frames that change reviewed.

## Notes

RV-126 (M-42's review, 2026-12-01): skipped there because it changes refine's output. The fixture is flat and
pinned, so no M-42 test sees it.

### As built

- **The measure** (`Tessellation.RefineByError`): each corner of a measured triangle is read as `displace` moves its
  vertex: along `axis` or its area-weighted normal over all live faces, by its height (noise at the position; a graph's
  mean over the vertex's corners, so a seam vertex reads the mean). A point between the corners moves along their
  directions blended (barycentric, not normalised), by the field's height at its UV plus the blend of how far each
  corner's height is from the face's own. A triangle whose corners all move along the face's direction by the face's
  own height is measured exactly as before, bit for bit. A pinned corner keeps the old reading (along the face, unmoved).
  `Refining` now takes `Along` (face to direction) and `Rise` (position and UV to rise) in place of `Offset`, plus two
  optional init members: `Moved` (a corner's move by flat position) and `Measured` (the answer cache, kept by the caller).
- **Re-measured after the cut** (`Displacement.RefinedCut`): the normals and a seam's mean depend on the cut, so each
  round cuts and flips, then works out the move `displace` will give each vertex it moves (`Remeasure`, with the same
  `AreaNormals` and `Heights` that `Displace` uses; pinned vertices left out; a vertex with no normal and no axis stays;
  a position two moved vertices share, an unwelded crease, gets no move, so each face reads it as its own). The cut is
  made again (moves looked up by flat position, answers over tolerance kept) while one of refine's triangles is wider than
  `min_edge`, over tolerance under those moves (`Worst`), and has a corner refine read another move for: a bent face's
  points are read on its own triangles by refine and on the flat pieces by `Worst`, which is no stale move (RV-130). What
  is still over after 8 rounds is counted (a `shortcut:` comment marks the cap). `over_tolerance` is counted at the end
  from refine's cut under the moves `displace` makes (its triangles at `min_edge` over tolerance, a pinned corner's cliff
  excused), not from refine's answers under earlier moves. With an axis and noise one round suffices; the new tests take two.
- **Flips held to the tolerance** (the person's choice, 2026-12-02, when the flip pass was found to break the tolerance
  even with an axis: 4 of 794 triangles on the cube top along +y, 18 of 812 without an axis): `HeightFlips.Flip` takes
  an optional `error` (a triangle's worst error under the same measure, `Displacement.Worst`, and the tolerance). A flip
  is made only when its two triangles' worst error is within the larger of the tolerance and the worst of the pair it
  replaces: a pair within tolerance stays within it, and a pair already over it (a hard step `min_edge` stops) may still
  flip to a better one. A first cut that refused every flip leaving a triangle over tolerance broke scenario-cuts'
  `feature-with` walls into slivers (the frame review caught it), so this rule replaced it. A pinned corner's cliff is
  excused only at `min_edge` (1e-4 slack for the mesh's floats), as refine excuses it, so a flip never widens the drop to
  a pinned rim into a ramp (RV-129). That changes scenario-cuts' `refine-refined` frames at the rim (min_edge slivers and
  streakier shading where base had ramps); the person chose it over keeping the ramps on 2026-12-02 (review of
  `G:/My Drive/artifacts/carve/T-282/round-1`). `Worst` reads the field once per point (neighbours' edge points
  coincide), keeps whole answers by corners, and stops past the bound it is given.
- **Cost**: `RefineTimingTests` (the 200,000-vertex budget case) took 41 s alone on a quiet machine before RV-131's
  change (main: 26 s), and went over its 60 s bound in suite `core-regression` (run beside the decimate budget test:
  91 s even on an idle queue) once the flips were judged under the cut's own moves. Waystone's filter answered (not the
  person; 2026-12-02, for the person to confirm or overturn): read the flip check's triangles in parallel, as the bakes
  are, keep the bound and the check, and come back with measured times if that is not enough. `Worst` now reads every
  piece and both triangles of every interior edge's flip up front with `Parallel.For`, to the tolerance (an answer past it
  is kept as the point a reading to any bound at or under the tolerance stops at too), in a fixed order, so no answer
  depends on the threads; the rest are read as asked. A triangle is read along its own face's normal there, not the
  pair's first face's (RV-133; it matters only with no axis, at a pinned, shared or stranded corner; nine refines compared
  byte-identical). The suite then passed on an idle queue (both tests 55 s); the refine case alone
  took 48 s. Under a loaded machine it has gone over; the margin is thin.
- `Displacement.RefinedCut` is internal: the flat, flipped mesh `displace` then moves, for tests.
- **Tests** (`RefineAlongDisplaceTests`, core-unit): the unit cube's top refined by noise with no axis and no pin, and
  two quads folded 90 degrees with a UV seam on the fold (no axis, a field reading about 0.22 and 0.20 across it), each
  held per triangle, over the measure's 25 points, to the surface worked in the test from the flat cut (its own
  area-weighted normals and corner means; the surface between corners is the task's definition). They also check that
  `displace` moved every corner that way, and that enough border or fold triangles were checked. On the old measure the
  cube fails (36 of 794 over) and the fold fails (8 of 102, worst 0.025 against 0.004). With a single direction the
  seam's mean cancels out of the error, so only a seam where directions vary shows it. A bent quad (one corner raised 0.1)
  reports no triangle over tolerance (it reported 13 after 8 rounds before RV-130's fix).
- **Frames**: scenario-cuts' frames were compared by hash with a run of the base commit; 5 of 37 differ. The
  `feature-*` ones have a few local diagonals changed and the step's outline still on mesh edges (reviewed by a subagent);
  `refine-refined-*` is the rim change above, which the person chose.
- **Docs**: `displace`'s `Reference` (refine's paragraph: how the error is read, when the cut is made again, what
  `over_tolerance` counts, and the flip rule) and `guide/meshes-colours-and-surfaces.md`'s refine sentence (a seam whose
  sides read very different heights is a step split down to `min_edge`; the drop to a pinned border stays `min_edge`
  wide). The help's cube-top example is pinned and documents no output numbers, so it has nothing to update; its test's
  bounds still hold.
- **Flips read before themselves** (RV-131, the person's choice of 2026-12-02 to land this and file the rest as T-297):
  the moves the flips are judged under are worked out on the cut before flipping. A flip changes the piece areas, and so
  the normals `displace` then uses, and that is not read again: on the whole unit cube (no axis, 0.005/0.25/0.02) 2 of
  5,118 triangles end up over (worst 0.0055); the cube top alone and every axis case are clean. `over_tolerance` is
  counted on the cut before the flips. T-297 holds the flipped result and counts on it.
- **Not verified**: the error is held at the measure's 25 samples per triangle, not on the continuous surface; the
  8-round cap was not reached by any test (a large seam jump on a fold does reach it, and is counted); the unwelded-crease
  fix has no test that tells it apart (a wrong direction there only over-refines).
