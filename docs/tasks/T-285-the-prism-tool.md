---
description: >-
  prism pushes a flat outline with holes out to a depth, wound outward or inward, with UVs in metres, as a tool and a script statement
---
# T-285 — The prism tool

**Status:** Open

**Pri:** P1

**Milestone:** M-43

**Batch:** — (standalone)

**Depends on:** T-283

**Verify:** core-unit, server-unit, scenario-shapes, scenario-replay

## Goal

One call pushes a flat outline, with holes, out to a depth: a beam, a slab, a door, a window pane, a frame. It winds
outward, or inward with an `interior` mesh where asked, and its UVs are in metres.

## Scope

- **Core** `src/Carve.Core/Prism.cs`: `Prism.Build(outline, holes, depth, inward)`.
  - The outline is points `[x, y]` in the z = 0 plane, in either winding, which the build normalises. It is pushed
    from z = 0 to z = `depth`.
  - The caps are single faces with holes (file version 4's). The sides are one quad per outline and hole edge.
  - Outward: every face is wound outward, the mesh is closed, and `check` is silent.
  - `inward: true`: every loop is reversed, and the mesh is marked `interior` (T-283), so `check` is silent on it too.
- **Refusals**, each naming its argument: fewer than 3 points; repeated or collinear-only points; a self-crossing
  outline or hole; a hole not strictly inside the outline; holes that overlap or touch; `depth` not > 0; more than
  1,024 points in all.
- **UVs in metres**, never mirrored:
  - caps: u = x, v = y on the z = depth cap; u = -x, v = y on the z = 0 cap, so each reads unmirrored from outside;
  - sides: u = distance along the loop, v = z.
  - With `inward`, the same layout as seen from inside. Every face's UV area has its winding's sign.
- **Tool** `prism {name, outline, holes?, depth, inward?, verbosity?}` in `src/Carve.Server/PrismTool.cs`,
  conventions as T-284's `wall`: description under 3,686, a `help` entry, a worked example run as written.
- **Docs**: a section in [guide/meshes-colours-and-surfaces.md](../../guide/meshes-colours-and-surfaces.md) beside
  `primitive` and `wall`, and a row in [guide/tools.md](../../guide/tools.md).
- **Replay**: `EveryToolStage` calls `prism` once outward and once with `inward`.
- **Content**: `scenarios/Carve.Scenario.Shapes/PrismStage.cs`, one line in `ShapesStages.cs`.
  - An L-shaped outline with two holes of different sizes (no symmetry), depth 0.4, shaded from the front, the back
    left and above, in the wireframe and in the checker look.
  - A 0.8 x 1.0 x 0.4 box made with `inward: true`, shaded from the front and from the back left. Its near faces are
    culled, so each view shows its inside walls. `check` answers no problems on it.
  - Every probe is worked from the geometry with the Cuts ray test. Breaks: `prism-cap-mirror` and
    `prism-inward-unflagged` (no `interior` flag, so `check` must report `inside-out`).

## Notes

- Ruled by the person (2026-12-02): inward where asked, with the mesh's `interior` flag; UVs in metres, part-local.
- M-36's room uses `prism` for beams, slabs, the door, the glass, the tiles and the inward niche box, and the window's
  mullions. Keep the argument names stable: M-36's tasks are written against them.
- Shared files with T-284 and T-286 are add-only, so a conflict is settled by keeping both sides.
- Defaults open to loosening: either winding of the outline is accepted, and the 1,024-point cap. Anything the spec
  does not settle goes back to the person.
