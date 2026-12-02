---
description: >-
  A part may be marked keep and carry a UV offset, and the record of a run keeps each part's call key, in Carve file version 13
---
# T-289 — Carve file version 13: keep, UV offsets and call keys

**Status:** Open

**Pri:** P1

**Milestone:** M-36

**Batch:** — (standalone)

**Depends on:** T-283

**Verify:** core-unit, server-unit, server-regression

## Goal

A part can be marked `keep`, so it keeps its own node in the default export, and can carry a UV offset that shifts the
UVs it shows. The record of a run keeps each placement's call key. All three are kept in Carve file version 13.

## Scope

- **`Part`** gains:
  - `Keep` (bool);
  - `UvOffset` (`Vector2`, default zero), which must be finite (`Part.Problems`, field `uv_offset`). It is allowed on
    an instance and on an owner, and an empty has none.
  - `IsPlain` stays false when either is set.
- **Drawing.** Where the Core places a part's geometry for drawing (the placed mesh that `render` and `check` read),
  that part's UVs are shifted by its `UvOffset`. The stored, shared mesh is unchanged. `render`'s checker and `uvs`
  looks show the shift, held by a `server-regression` render test of two instances with different offsets.
- **The run record** (`generated`, M-35) gains, per run, the placements it made. Each is held as the placement name,
  the part function's name, its arguments as JSON, the call key, and the owner it is an instance of, if any. M-36's
  T-290 writes it and T-291 reads it.
- **Carve file version 13**: version 12 (T-283) with `keep` and `uv_offset` on a part and the placements in a run's
  record. Each is written only when present, so every existing file and every version 12 file is written byte for
  byte as before. `CarveFileTests` round trips, and the earlier versions' refusal of a newer file.
- **Tools.**
  - `define_part` takes `keep` and `uv_offset` (absent keeps the current value, as its other fields do).
  - `get_parts` reports them.
  - Descriptions are re-measured under 3,686, with details in `help`.
  - Update [guide/parts.md](../../guide/parts.md).
- **Content**: `define_part`'s help gets a worked example of two instances of a 1 m tile, the second at
  `uv_offset: [1, 0]`, drawn in the checker look so the cells run on across the pair. A test runs it as written.

## Notes

- **Ruled by the person (2026-12-02):**
  - `keep` as a per-part flag: in the default export a `keep` part gets its own node as `moves` does, without implying
    motion, and `export mode: scene` gives every part a node;
  - UVs part-local in metres, with a per-instance offset so the base mesh's UVs are shared;
  - the rerun key is kept in the file's record.
- Builds on T-283's version 12. This task **owns version 13** and the record's shape. Write both down in
  `### As built` for T-290, T-291 and T-292, as a format others build on. M-37 and M-38 add versions after this one;
  none runs beside it.
- The export is T-292's. This task does not touch `GlbParts`.
- Defaults open to loosening: `uv_offset` allowed on any part with geometry. Anything else goes back to the person.
