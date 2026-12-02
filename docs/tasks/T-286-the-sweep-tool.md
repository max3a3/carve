---
description: >-
  sweep carries an outline along a path, open or closed, wound outward or inward, with UVs in metres, as a tool and a script statement
---
# T-286 — The sweep tool

**Status:** Open

**Pri:** P1

**Milestone:** M-43

**Batch:** — (standalone)

**Depends on:** T-283

**Verify:** core-unit, server-unit, scenario-shapes, scenario-replay

## Goal

One call carries a flat outline along a path of points: a window frame round its opening, a handle, a cornice. It
winds outward, or inward with an `interior` mesh, and its UVs are in metres.

## Scope

- **Core** `src/Carve.Core/Sweep.cs`: `Sweep.Build(outline, path, closed, up, inward)`.
  - The outline is points `[x, y]` in its own plane. Along the path, its x axis is the side vector (tangent x up) and
    its y axis is perpendicular to both. `up` defaults to +y.
  - At each inner corner the outline is mitred: it is placed on the bisecting plane and stretched across it, so the
    swept piece keeps its thickness.
  - An open path is capped at both ends with single faces, which may be concave. A closed path joins its last point to
    its first, with no caps.
  - Outward or `inward` with the `interior` flag, as `prism`. The mesh is closed, and `check` is silent.
- **Refusals**, each naming its argument: an outline that is degenerate or self-crossing; fewer than 2 path points
  (3 when closed); repeated consecutive points; a segment parallel to `up`; a corner turning more than 135 degrees;
  more than 1,024 path points.
- **UVs in metres**, never mirrored: u = distance round the outline, v = distance along the path's centreline. Caps as
  `prism`'s caps.
- **Tool** `sweep {name, outline, path, closed?, up?, inward?, verbosity?}` in `src/Carve.Server/SweepTool.cs`,
  conventions as `wall` and `prism`.
- **Docs**: a section in [guide/meshes-colours-and-surfaces.md](../../guide/meshes-colours-and-surfaces.md), a row in
  [guide/tools.md](../../guide/tools.md).
- **Replay**: `EveryToolStage` calls `sweep` open and closed.
- **Content**: `scenarios/Carve.Scenario.Shapes/SweepStage.cs`, one line in `ShapesStages.cs`.
  - A picture frame: an L outline swept round a closed rectangle 1.2 x 0.8.
  - A handle: an octagon swept along a bent open path of 4 points, not symmetric.
  - Each is shaded from the front, the back left and above, in the wireframe and in the checker look. Probes are
    worked from the geometry, with breaks `sweep-no-mitre` and `sweep-twist` (the frame flipped at one corner).

## Notes

- Ruled by the person (2026-12-02): inward where asked, with the `interior` flag; UVs in metres, part-local.
- M-36's room sweeps the window frame (a closed path) and the door handle (an open path).
- Defaults open to loosening: the fixed `up` frame (no rotation-minimising frame), the 135-degree corner limit and the
  1,024-point cap. Settle the corner limit from a measured frame of the mitre, not by eye. Anything the spec does not
  settle goes back to the person.
- Shared files with T-284 and T-285 are add-only, so a conflict is settled by keeping both sides.
