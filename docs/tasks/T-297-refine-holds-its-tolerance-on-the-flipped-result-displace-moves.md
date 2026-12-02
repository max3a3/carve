---
description: >-
  Refine judges flips under the moves displace makes on the cut before flipping, but a flip changes the piece areas and so the normals; and over_tolerance is counted before the flips
---
# T-297 — Refine holds its tolerance on the flipped result displace moves

**Status:** Open

**Pri:** P3

**Milestone:** — (off-milestone)

**Batch:** — (standalone)

**Depends on:** — (none)

## Goal

`refine`'s tolerance holds on the flipped mesh `displace` moves, and `over_tolerance` counts what is over in it.

## Scope

- In `src/Carve.Core/Displace.cs` (`RefinedCut`, `Worst`) and `HeightFlips.Flip`: after the flips, read the flipped
  mesh's triangles under the moves `displace` makes on it (a flip changes the pieces' areas, so the normals), and undo or
  bar a flip that leaves a triangle over tolerance that was not; count `over_tolerance` on that mesh, so a flip that
  turns narrow over-tolerance triangles into a wide one (the no-worse rule compares only a pair's worst) is counted as
  what it is, not as stopped by `min_edge`.
- Core test: the whole unit cube refined by noise (7, 0.2, 3), amount 0.1, no axis, refine 0.005/0.25/0.02, held per
  triangle as `RefineAlongDisplaceTests.Held` holds it, with `over_tolerance` 0 (T-282 left 2 of 5,118 over, worst 0.0055).
- Keep `RefineTimingTests` under its bound; update `displace`'s `Reference` and the guide's refine sentence, which say
  the tolerance is held under the moves before the flips and the count is taken before them.

## Notes

RV-131 (T-282's third review round, 2026-12-02): the person chose to land T-282 with the moves worked out on the cut
before flipping and to file this. The cube top alone and every axis case were clean there.
