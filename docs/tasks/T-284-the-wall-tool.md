---
description: >-
  wall builds a wall with rectangular openings at the origin, wound outward, with UVs in metres, as a tool and a script statement
---
# T-284 — The wall tool

**Status:** Open

**Pri:** P1

**Milestone:** M-43

**Batch:** — (standalone)

**Depends on:** — (none)

**Verify:** core-unit, server-unit, scenario-shapes, scenario-replay

## Goal

One call makes a wall with a window and a door in it: closed, wound outward, its UVs in metres and never mirrored.
It is a tool, so it is also a script statement.

## Scope

- **Core** `src/Carve.Core/Wall.cs`, beside `Primitives.cs`, engine-free: `Wall.Build(length, height, thickness,
  openings)`. The wall runs from x = 0 to `length` and from y = 0 to `height`, with z from -thickness/2 to
  +thickness/2. Each opening `{x, y, width, height}` is measured from the wall's left end and its floor, and cuts
  through the whole thickness.
  - An opening with y > 0 is a hole in the front and back faces (faces with holes, file version 4's). An opening at
    y = 0 (a door) is a notch in their outline, and the bottom face is split around it.
  - Each opening gets its reveals (4 faces, or 3 for a door). Every face is wound outward. The mesh is closed, and
    `check` is silent on it.
- **Refusals**, each naming the argument (`openings[1]: ...`): a size that is not > 0; an opening that leaves the
  wall or reaches its top; two openings that overlap or touch; more than 64 openings.
- **UVs in metres**, part-local:
  - front (+z) face: u = x, v = y;
  - back face: u = length - x, v = y, so it is not mirrored seen from behind;
  - top and bottom: u = x, v across the thickness;
  - ends and reveals: u along their horizontal edge, v = y.
  - Every face's UV area has the sign of its own winding (`UvArea`), so no UV is mirrored. Seams are marked at the
    wall's edges, as `primitive` marks its own.
- **Tool** `wall {name, length, height, thickness, openings?, verbosity?}` in `src/Carve.Server/WallTool.cs`,
  registered beside `primitive`. It answers as `primitive` does, and replaces a mesh or fills a part named `name` as
  `primitive` does. Its description stays under 3,686 characters, with a `help` entry (`HelpTool.Entries`) and a
  worked example run as written by a test.
- **Docs**: a section beside `primitive`'s in
  [guide/meshes-colours-and-surfaces.md](../../guide/meshes-colours-and-surfaces.md), and a row in
  [guide/tools.md](../../guide/tools.md).
- **Replay**: add `wall` to `EveryToolStage.ModelChanging` and call it there (scenario-replay).
- **Content**: `scenarios/Carve.Scenario.Shapes/WallStage.cs`, one line in `ShapesStages.cs`. The wall is
  4 x 2.5 x 0.3, with a window off-centre (x 0.6, y 1.0, 1.0 x 1.2) and a door at x 2.6 (0.9 x 2.1), so no view
  is symmetric.
  - Frames: shaded from the front, from the back left and from above; the wireframe; the checker look from the front
    and from the back left. The checker cells are the same size on the front, a reveal and the top, because the UVs
    are metres.
  - Every probe is worked from the geometry with the Cuts ray test (`CutsGeometry.cs`, which knows holes), as
    `PrimitivesStage.cs` does, with a check that a mirrored camera fails.
  - Breaks under `CARVE_SHAPES_BREAK`: `wall-uv-mirror` (the back face's u not flipped) and `wall-winding` (a reveal
    reversed). Each must fail.

## Notes

- Ruled by the person at M-36's planning (2026-12-02): UVs are part-local in metres, never mirrored, with a UV
  offset per instance coming in M-36. That makes this layout the base M-36's `uv_offset` and M-37's physical size
  scale.
- The wall has no `inward` argument: a wall is a solid. `inward` belongs to prism and sweep.
- Shared files with T-285 and T-286 (`ShapesStages.cs`, `EveryToolStage.cs`, the tool registration, `HelpTool.Entries`,
  `guide/tools.md`, the guide section): each task only adds, so a conflict is settled by keeping both sides.
- Measure scenario-shapes' run time after adding the stage. If it is past two thirds of the suite's timeout, ask the
  person before splitting the suite or raising the timeout.
- Defaults open to loosening: openings may not reach the top or touch each other, and z is centred on the thickness.
  A rule the spec does not settle goes back to the person.
