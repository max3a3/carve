---
description: >-
  scenario-room shows the stone room in cutaways, from below and close on its window, door and niche, every pixel worked from the geometry
---
# T-294 — The stone room in frames

**Status:** Open

**Pri:** P1

**Milestone:** M-36

**Batch:** — (standalone)

**Depends on:** T-293

**Verify:** server-unit

## Goal

The stone room can be looked at the way a game will show it, from inside, and every frame is checked against the
geometry, with a check that a wrong camera or a mirrored view fails.

## Scope

- **`FramesStage.cs`** in scenario-room, after the build stage. Its frames:
  - **Cutaways**: `render part: shell` from a high front three-quarter direction and from a high back-left one, showing
    the floor tiles, the window in the far wall, the door and the niche from inside.
  - **Ceiling from below**: `render part: ceiling`, view `-y` and a low slant, showing the five beams under the boards.
  - **Close frames**:
    - `window_north` with its glass, zoomed, from inside (direction +z, toward the wall's inner face) and at a slant;
    - `door_west` with its handle, from +x and from the front;
    - `niche_east` alone, from inside, showing its inward walls.
  - **Checker look**: on `floor` from above, the cells running on across tile gaps (`uv_offset`), and on `wall_north`
    from inside.
  - **Wireframe**: on `wall_north`, showing the window opening's reveals.
- **Every probe** is worked from the geometry by the Cuts ray test, with the shed's camera, the Crate's `ColourRule.cs`
  and the `CutsChecks.cs`, `ShapesChecks.cs` rules linked as scenario-shapes links them.
  - Each frame has a check that a mirrored or turned camera fails, which is why the window and door are off-centre.
  - Each shaded frame has a contrast check (M-42).
- **Breaks** added to `CARVE_ROOM_BREAK`: `mirror`, `uv-offset-ignored` and `niche-outward`, each failing in frames.
- **Frame review**: a separate agent looks at every frame itself, and the goldens are opened on that review.

## Notes

- `**Verify:**` gets `scenario-room` from T-293, which creates the suite. Planning could not name it, since `cairn lint`
  refuses a suite that `tests.json` does not have yet.

- The person agreed the layout and the cutaway approach: no new render camera; the walls and floor are drawn without
  the ceiling from a high angle, and the ceiling from below (2026-12-02).
- Name the shared frame rules at the start (the line rule, narrow faces, in sight) from a measured frame of this room,
  not by eye (M-10: the line rule took four rounds). A threshold the spec does not settle goes back to the person.
- This task draws many frames. Keep it apart from the script work (T-293). If the suite's time passes two thirds of
  its timeout, ask before splitting it by stage, as scenario-patina is split.
