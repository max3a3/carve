---
description: >-
  export mode scene writes every part as a named glTF node, keep gives a part its node in the default export, instances share one mesh and an offset instance gets its own
---
# T-292 — The scene export

**Status:** Open

**Pri:** P1

**Milestone:** M-36

**Batch:** — (standalone)

**Depends on:** T-289

**Verify:** server-unit, server-regression, scenario-parts

## Goal

A model reaches a game with each object still its own. `export mode: scene` writes every part as a glTF node under its
name. In the default export, a part marked `keep` keeps its node as a `moves` part does. Instances share one glTF
mesh, except where a UV offset sets one apart.

## Scope

- **`GlbParts`**: the planner's "keeps a node" test widens.
  - In the default mode, a part keeps a node when it is `moves` or `keep`, and the rest merge into their nearest kept
    ancestor as today. A model with neither is still written by `GlbExport`, unchanged.
  - In `mode: scene`, every part keeps a node, empties included, named after the part (a `/` in the name kept).
  - Node order stays pre-order, and transforms are the part's own local TRS (no shear fold is needed, since nothing
    merges).
- **Instances**: those with equal `uv_offset` share one glTF mesh. An instance whose offset differs from its source's
  gets its own glTF mesh with its UVs shifted. Comment it at the site: `// Interim until engine need 9: ...` (D-1,
  added at M-36's planning).
  - Confirm the need in a `server-regression` test: write a file carrying `KHR_texture_transform` on a material and
    show what the loader makes of it. If the loader honours it, stop and ask the person before choosing the extension
    over the interim.
- **Refused in `mode: scene`**, each naming the cause: morph targets and a skin. The engine's split load refuses both
  (`ModelParseOptions.SplitParts`).
- **Texts.**
  - `export`'s `mode` description gains `scene`, and `keep` is noted.
  - The description is re-measured under 3,686; it is near the cut, so details go to `help export`.
  - The result line names the node count, as `GlbParts.Describe` does.
  - Update [guide/parts.md](../../guide/parts.md) and the export section of
    [guide/modelling.md](../../guide/modelling.md).
- **Tests.**
  - `server-unit`: the plan for scene and `keep` on the rover's tree, and the refusals.
  - `server-regression`: a scene file read back through the engine's loader with `SplitParts`, every node's name,
    parent and TRS equal to the part's, instances sharing one `ParsedPartMesh`, and an offset instance with its own.
- **Content**: scenario-parts exports the rover a second time in `mode: scene` as
  `game/Content/models/rover-scene.glb`. `tests/Carve.PartsLoad.Tests` reads it split: every part a node by name,
  and the four wheels sharing one mesh. Existing `rover.glb` checks are unchanged.

## Notes

- **Ruled by the person (2026-12-02):**
  - `export mode: scene` keeps every part;
  - a per-part `keep` flag in the default export;
  - mirror refused;
  - an offset instance baked into its own glTF mesh, recorded as engine need 9.
- Engine need 9 was found from the engine's docs at planning, not by a probe; the regression test above is the probe.
  The engine's docs say a `SplitParts` load keeps every mesh node, static or not, with its name and local TRS, and
  deduplicates shared glTF meshes. So static nodes need nothing more.
- Every existing export must stay byte-identical. A changed baseline goes back to the person.
