---
description: >-
  Fresh agents build a room from a brief with part functions, recover from a refused mirror, then change one function and see every instance follow
---
# T-296 — Part functions acceptance run

**Status:** Open

**Pri:** P1

**Milestone:** M-36

**Batch:** — (standalone)

**Depends on:** T-291, T-292, T-293

**Verify:** server-unit

## Goal

Fresh agents, given only the tool descriptions and `help`, write a room as a script of part functions, place parts
many times, and export it in scene mode. They recover from a mirrored placement that is refused. Then they change one
function and see every instance change.

## Scope

- **`scripts/prepare-parts-round.ps1`** and `scripts/parts-round/`, as `prepare-script-round.ps1`:
  - two briefs, run as brief 1, then brief 2 resumed in one session;
  - `--model` pinned;
  - `--strict-mcp-config`;
  - `--tools "Read,Write,Edit"`, kept inside the round folder.
  - `--resume` starts an empty server (M-35), so brief 2 reopens the saved file or reruns the script.
- **Brief 1**: a small room of given size with a row of N beams, a door, and a pair of shutters, left and right,
  mirror images of each other. Save it as `room.carve` and export it in scene mode.
- **The plant, ruled by the person**: the obvious way to make the right shutter is a placement with a negative scale,
  which is refused. Recovery is a `side` argument or a `mirror` inside the body. It is recorded, not failed, as M-35
  recorded its plant.
- **Brief 2**: make every beam 50 mm deeper by changing the function once, rerun, save `room-2.carve` and export
  again.
- **`tests/Carve.PartsFunctionsAcceptance.Tests`** (`unit`, `CARVE_PARTS_FUNCTIONS_RUN`, skipped when it is unset, a
  `dotnet-closure` input of `server-unit`):
  - the beams are instances of one owner;
  - the shutters are mirror images in world space, with no negative scale;
  - the script run from `clear` gives each file by content;
  - between the two files, every beam's depth changed by 50 mm and nothing else;
  - the scene `.glb` read split has every part as a node;
  - every file-tool path is inside the round's folder.
- **`scripts/run-parts-functions-negatives.ps1`**: a reference round and several breaks (a beam not instanced, the
  shutters by negative scale, brief 2 by editing each beam's placement, a beam missed), each caught.
- **Two rounds**, Opus 5.5 then Sonnet 5.5, as M-35 ran its rounds.

## Notes

- Ruled by the person (2026-12-02): the mirrored-shutters plant, and brief 2 changing one function.
- The help texts and worked examples must not name shutters or the round's numbers (M-35's lesson). Check the
  `help scripts` topic before the round.
- Work the briefs' numbers for clashes before round 1. Fix the checks' sets with a passing reference and failing
  negatives before any round (M-29).
- A description gap is fixed in this task. A product problem is filed as a bug and put to the person.
