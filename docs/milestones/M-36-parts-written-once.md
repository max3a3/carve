---
description: >-
  Script functions return parts that are placed many times as instances, with wall, prism and sweep generators and an export that keeps each part as its own node
---
# M-36 — Parts written once

**Status:** Planned

**Depends on:** M-43, M-35, M-10

**One-liner:** *Script functions return parts that are placed many times as instances, with wall, prism and sweep generators and an export that keeps each part as its own node*

## What this milestone delivers

An agent writes a beam bay, a hinge or a window frame once, as a function that returns a part, and places it many times. A whole room comes from one script, in Carve alone, and reaches a game with each object still its own.

- Functions that return parts: pure, with no I/O, under the step and face budget, built at the origin and placed by the caller. `window(width, height, mullions=1)` sizes itself to its opening.
- Calls with equal arguments are instances of one part ([M-9](M-9-parts.md)), and a rerun rebuilds only the parts whose function or arguments changed.
- Generators for flat-sided building, each a tool and so a script statement: a wall with openings, a prism (a flat outline with holes, pushed out), and a sweep of an outline along a path. They wind outward, or inward where asked, and never mirror a UV.
- A scene export: one glTF node for each part, under the part's name, with one shared mesh for instances. Today every static part merges into the root, and only a part marked `moves` keeps a node.

Content: the stone room (walls with a window and a door, a beamed ceiling, a tiled floor), from one script with its part functions, rendered and exported with the door, beams and glass as named nodes.

Plans against [D-8](../design/D-8-scripts-the-call-journal-and-atomic-edits.md).

## Estimated size

About **8 tasks**, at the top of the range; the generators could be split off as a milestone before this one:

1. Part values and registered functions, with the cache by arguments.
2. Placement as M-9 parts and instances, and rerun by part.
3. The wall with openings.
4. The prism and the sweep.
5. The scene export mode.
6. The stone room, its script and its scenario.
7. The exported room read back through the engine's loader, node by node.
8. Acceptance: fresh agents build a room from a brief, then change one function and see every instance change.

## Why

The stone-room project's feature request (2026-11-22, items 1 and 7) and its session's summary of reusable functions. Its script had to get winding and UVs right by hand; its export merged the door, beams and glass into one mesh.

## Open at planning

- Mirrored placement (D-8, Open): refused, or its own mesh.
- Shared UVs against anchored UVs (D-8, Open): a wall whose courses must line up with its neighbour's cannot share UVs with it. Settle with [M-37](M-37-real-sizes.md).
- Which parts the scene export keeps apart: every part, or by a flag, as `moves` works today.
- Does the engine's loader keep a static node's name and transform? If not, that is an engine need.
- Interior shells: a room is seen from inside, so its generators wind inward and `check` must accept that ([M-23](M-23-quiet-on-dense-meshes.md)'s intent flags).
- Whether [M-10](M-10-shape-tools.md)'s primitives need anything more to be used from a function.

**Decided at planning (2026-12-02).** By the person unless marked otherwise:

- **Split** (Waystone's filter's answer, not yet the person's, for them to confirm or overturn). The wall, prism and
  sweep and the `interior` flag moved to [M-43](M-43-walls-prisms-and-sweeps.md), which this milestone depends on.
  The reason is CLAUDE.md's *Size by feedback*: the plan had come to 12 tasks, and the generators alone are a point
  where something can be tried.
- **Part functions.** A `part name(args, x = default) { tool statements }` block, whose body builds at the origin. A
  script-only `place(part: f(...), name:, parent:, translation:, rotation:, scale:, uv_offset:, keep:, moves:)`
  places it.
  - The first placement of a call owns the geometry. Every later call with equal arguments, equal by value, is an
    `instance_of` it.
  - `place` is the one statement that is not an MCP tool.
- **Subtrees.** A body may `place` children, named `placement/child` (`window_north/glass`). Every mesh the body makes
  is joined into the part's one mesh.
- **Mirrored placement**: refused, naming the fix (a second function, or `mirror` in the body). This settles D-8's
  *Mirrored placement*.
- **UVs**: part-local, in metres, never mirrored, and shared by instances. Each placement may carry a `uv_offset`, so
  courses line up while the base mesh stays shared. This settles D-8's *Shared UVs against anchored UVs* for M-36;
  M-37's anchor computes the offsets.
  - Export: an instance whose offset differs gets its own glTF mesh, as an interim. Engine need 9 (D-1): the loader
    documents no `KHR_texture_transform` and no per-node UV offset. This was found from the docs, not a probe; T-292
    probes it.
- **Export**:
  - `export mode: scene` gives every part a node.
  - A per-part `keep` flag gives a part its node in the default export, as `moves` does, without implying motion.
  - Instances share one glTF mesh.
  - The engine's `SplitParts` load keeps every mesh node, static or not, with its name and local TRS, and
    deduplicates shared meshes. That answers the open question from the docs: no engine need for static nodes.
- **Interior shells**: generators wind inward where asked, and the mesh records `interior`, which `check` accepts
  (built in M-43). The room uses it for a niche in the east wall.
- **Rerun key**: kept in the run's record in the file (Carve file version 13, T-289), so a rerun after reopening still
  skips unchanged parts. A rerun is byte-equal to a run from `clear`.
- **M-10's primitives** need nothing more: a body's meshes are joined into one.
- **Acceptance plant**: mirrored shutters. Brief 2 changes one function and every instance follows.
- **The stone room, agreed sketch** (seen from inside as cutaways, with no new render camera):

```
PLAN (looking down -y; x right, z down), metres

  x=-0.4  0                                 6  6.4
   +------[==window==]-----------------------+  z=-0.4
   |  NORTH WALL  (window: centre x=2.0,     |
   |   1.2 wide, sill y=1.0, 1.4 tall)       |
   +--+--------------------------------+-----+  z=0
   |  | floor: 12 x 8 tiles, tile(0.48)|     |
   |  |  at 0.5 m pitch, y 0..0.03     |  E  |  niche: east wall, centre z=1.2,
   |W |  (96 instances, one mesh)      |  A  |   0.8 wide, sill 1.0, 1.0 tall,
   |E |                                |  S  |   niche(0.8, 1.0, 0.4) inward
  door|  beams overhead: x=1,2,3,4,5   |  T  |
   |S |  running z=0..4 (5 instances)  |     |
   |T |                                |     |
   +--+--------------------------------+-----+  z=4
   |  SOUTH WALL (plain)                     |
   +-----------------------------------------+  z=4.4
  door: west wall, centre z=2.8, 1.0 wide, 2.1 tall
  walls 0.4 thick, 3.0 high; ceiling boards y=3.0..3.1
  beams 0.20 wide x 0.25 deep, y=2.75..3.0

PART TREE (each a glTF node in mode: scene)
  room
    shell                          (planner's addition, to confirm)
      walls: wall_north, wall_south, wall_east, wall_west
      floor: tile_0_0 .. tile_11_7  (uv_offset = position)
      window_north                 frame = sweep + mullion prism
        window_north/glass         pane(1.2, 1.4) prism
      door_west (keep)             prism slab 1.0 x 2.1 x 0.05
        door_west/handle           sweep on a bent path
      niche_east                   inward prism (interior)
    ceiling: ceiling_boards, beam_1 .. beam_5
```

- **Scry is the game** for T-295 (the person, 2026-12-02), in place of the model viewer.
  - Its scenes give cameras inside the room. It is a review look, not a gated check.
  - The scenes draw the room through the engine's `ModelParts` component, which draws each primitive in its own
    material. A `MeshInstance` would draw the first material only (D-1 row 10, Empyrean-Issues#94).
- **Order.** M-43 lands first.
  - Wave 1: T-288 (language) beside T-289 (file version 13).
  - Wave 2: T-290 (placement) beside T-292 (scene export).
  - Wave 3: T-291 (rerun by part).
  - Wave 4: T-293 (the room script).
  - Wave 5: T-294 (frames) beside T-295 (the room in a game).
  - Wave 6: T-296 (acceptance).
  - T-288 and T-290 are design-heavy (a public language API), so plan Opus members and room for a second agent each.

## Required tasks

- [ ] [T-288](../tasks/T-288-part-functions-in-the-script-language.md) — A script declares part functions, whose bodies call tools and may place children, and places what they return with place; calls are keyed by function and arguments
- [ ] [T-289](../tasks/T-289-carve-file-version-13-keep-uv-offsets-and-call-keys.md) — A part may be marked keep and carry a UV offset, and the record of a run keeps each part's call key, in Carve file version 13
- [ ] [T-290](../tasks/T-290-placement-and-instances-from-part-functions.md) — run_script builds each part function's call at the origin and places it, a repeat call with equal arguments as an instance, children named placement/child
- [ ] [T-291](../tasks/T-291-rerun-by-part.md) — A rerun rebuilds only the parts whose function or arguments changed, and keeps the rest as they were
- [ ] [T-292](../tasks/T-292-the-scene-export.md) — export mode scene writes every part as a named glTF node, keep gives a part its node in the default export, instances share one mesh and an offset instance gets its own
- [ ] [T-293](../tasks/T-293-the-stone-room-script.md) — samples/stone-room.carvescript builds the stone room from its part functions, and scenario-room runs it, checks its tree, reruns one function and saves it
- [ ] [T-294](../tasks/T-294-the-stone-room-in-frames.md) — scenario-room shows the stone room in cutaways, from below and close on its window, door and niche, every pixel worked from the geometry
- [ ] [T-295](../tasks/T-295-the-stone-room-in-a-game.md) — The stone room exported in scene mode is read back through the engine's loader node by node and drawn in Scry from inside
- [ ] [T-296](../tasks/T-296-part-functions-acceptance-run.md) — Fresh agents build a room from a brief with part functions, recover from a refused mirror, then change one function and see every instance follow

## Retrospective
