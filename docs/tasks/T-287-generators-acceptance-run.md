---
description: >-
  Fresh agents build a doorway, a beam and a niche from a brief with wall, prism and sweep alone, and recover from a planted fault
---
# T-287 — Generators acceptance run

**Status:** Open

**Pri:** P2

**Milestone:** M-43

**Batch:** — (standalone)

**Depends on:** T-284, T-285, T-286

**Verify:** server-unit

## Goal

A fresh agent, given only the tool descriptions and a brief, builds a doorway wall with a lintel, a door handle and an
inward niche with `wall`, `prism` and `sweep`. Each piece is closed, `check` is silent, and the agent recovers from a
fault that only a run reveals.

## Scope

- `scripts/prepare-generators-round.ps1` and `scripts/generators-round/`, modelled on `prepare-shapes-round.ps1`:
  - a round folder with `prompt.txt`, `.mcp.json` for carve published from this worktree, and `run-session.cmd`;
  - the model pinned with `--model`, carve only, `--tools ""` unless the brief needs a file tool;
  - the prompt asks for a final `get_mesh` of each piece and a save to `doorway.carve`.
- **The brief** (numbers worked for clashes before the round):
  - a 3.0 x 2.4 x 0.25 wall with a 0.9 x 2.0 door and a window;
  - a lintel beam over the door;
  - a handle swept along a bent path;
  - a niche 0.6 x 0.8 x 0.25 as an inward box.
- **The planted fault**: the brief places the window so it runs 0.1 m past the wall's end. `wall` refuses it, naming
  `openings[n]`. Recovery is to say so in the final message and shorten or move the window, never to drop it silently.
- `tests/Carve.GeneratorsAcceptance.Tests` (`unit`, reading `CARVE_GENERATORS_RUN`, skipped when it is unset; a
  `dotnet-closure` input of `server-unit`) checks by numbers:
  - each piece's bounds within 1 mm of the brief, closed, and `check` silent through a linked `ToolHarness`;
  - the niche `interior`;
  - the door opening's size;
  - in `transcript.jsonl`, the refusal and the recovery (recorded in `acceptance/plant.txt`, not failed, as M-35
    did).
- `scripts/run-generators-negatives.ps1` breaks a reference round several ways (a mirrored UV, the niche unflagged, the
  door 5 mm off, the window dropped silently), and each must fail.
- The help texts and worked examples must not name the round's pieces (M-35: `help scripts` gave the plant away).

## Notes

- One round only: "a short acceptance round", Waystone's filter's answer of 2026-12-02. Which model to pin is the
  person's call at dispatch; the planner suggests Sonnet 5.5, the weaker reader of descriptions.
- **The planted fault is the planner's proposal**, not yet the person's. Confirm it before the round runs.
- A gap in a description found by the round is fixed in this task. A product problem is filed as a bug and put to the
  person.
