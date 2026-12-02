---
description: >-
  Review of T-282, round 3: checking RV-130's answers
---
# RV-131 — Review of T-282, round 3: checking RV-130's answers

**Status:** Answered

**Reviews:** T-282

**Round:** 3

**Previous:** RV-130

**Diff:** fe752e983ea6f48f72918d693a2c5b04a3d108e3 against origin/main

**Reviewer:** claude-opus-5-5 (one fresh agent)

<!-- Diff: `<patch-id> against <base>`, the `git patch-id --stable` of `git diff <base>...HEAD`
     with the tracker's docs/ left out (reviews.diff_patch_id computes it). Reviewer: the model
     or agent that reviewed. The reviewer writes one ### per finding under ## Findings, saying
     what was found and where, with an **Outcome:** line left as —; the implementer fills each
     with `fixed`, `skipped: <reason>` or `no change needed: <reason>`, then sets
     **Status:** Answered. Several reviewers in one round write into this one file, each under
     its own `## Findings: <its part>` heading in place of ## Findings; every ### under any of
     them is a finding. See the cairn skill's references/artifacts.md and orchestration.md. -->

## Findings

### Flips are judged under the previous round's moves, and nothing checks the flipped result, so a flip can leave a wide triangle over tolerance

The flip check's `worst` is built from `moves` before this round's `Remeasure` (src/Carve.Core/Displace.cs:263-266).
On round 1 that is no moves at all, so every corner is read along the face by its own height. On a later round it is
the moves from the previous round's flipped mesh. `Remeasure` then works out the moves displace will really make from
this round's flipped mesh. But the end-of-round check (`check`, `left`, `over`, Displace.cs:271-281) reads only
refine's cut, before the flips. A flip that was within tolerance under the old moves can be over it under the final
ones, and no round sees it. That breaks the rule the person chose ("a pair within tolerance stays within it"; the As
built's "Flips held to the tolerance") without an axis, and the Reference's "when that keeps the pair within
tolerance, read as above" (src/Carve.Server/DisplaceTool.cs:42).

Measured in a scratch copy of HEAD, with counters only. On the final round I read `flipped.Mesh` with a fresh `Worst`
under the final `moves`, and under the moves the flip was judged by:
- The unit cube, all six faces, noise 7/0.2/3, amount 0.1, no axis, no pin, refine 0.005/0.25/0.02. The rounds end
  after 4 with over_tolerance 0. The flipped mesh has 4 triangles wider than min_edge and over tolerance (worst 0.0060
  against 0.005). All 4 were made by flips (they are not in refine's cut), and all 4 are within tolerance under the
  moves the flip used.
- Faces [3, 1] (top and front), same source, refine 0.003/0.25/0.02. 3 rounds, over_tolerance 6. The flipped mesh
  has 4 wide triangles over tolerance (worst 0.0040 against 0.003), all made by flips and all within tolerance under
  the flip's moves.
- With an axis, or on the single cube top, I found none: the moves hardly change between rounds there.

Fix: judge the flips under the moves of refine's cut (run `Remeasure` on `cut.Mesh` before the flips). Or include the
flipped result's wide over-tolerance triangles in the end-of-round check, so the next round re-cuts.

**Outcome:** skipped: partly done here and the rest filed as T-297, the person's choice of 2026-12-02. `RefinedCut` now works out the moves on the cut before flipping (`Remeasure` on the cut), so the flips are judged under the moves displace makes on that cut, not the last round's; your whole-cube case went from 4 to 2 triangles over (worst 0.0055 against 0.005). What is left is the flips' own change to the piece areas, and so to the normals; T-297 re-reads the flipped result. The Reference and the guide now say the flips are read under the moves before them.

### over_tolerance is counted on the cut before the flips, but the "no worse" rule lets flips turn narrow over-tolerance pairs into wide over-tolerance triangles

`over` is counted on refine's cut (Displace.cs:281). RV-130's answer justifies this with "a flip makes no pair worse".
But the no-worse rule (src/Carve.Core/HeightFlips.cs:143-144) compares each pair's worst triangle. It lets a flip turn
two narrow triangles, both over tolerance, into a pair in which a triangle wider than min_edge is over tolerance (no
worse than the old pair's worst). The mesh displace moves then holds wide over-tolerance triangles that are counted
nowhere. Meanwhile over_tolerance counts narrow triangles that are no longer in the mesh. The Reference says
over_tolerance is "the triangles left over tolerance because min_edge stopped them" (DisplaceTool.cs:44), and the
guide says "counts the triangles `min_edge` stopped". In the result, some over-tolerance triangles were not stopped
by min_edge at all, and a smaller min_edge would not have helped them.

Measured in the same scratch copy, on RV-130's case: the cube top, noise 7/0.2/3, amount 0.1, no axis, no pin, refine
0.002/0.25/0.06. 3 rounds; over_tolerance 658, counted on the cut. On the flipped result under the final moves there
are 305 narrow triangles over tolerance and 211 wide ones (worst 0.0069 against 0.002). All 211 were made by flips,
and they are over under the flip's own moves too, so this is the no-worse rule, not the finding above.

The person's rule allows these flips, so the flips themselves may be accepted. The count and its description do not
match what is delivered, though. Either count on the flipped result (narrow over plus wide over, the latter said to be
left by a flip), or keep a flip from making a wide triangle over tolerance out of narrow ones. Or, if both are kept,
say in the Reference and guide that over_tolerance is read before the flips.

**Outcome:** skipped: filed as T-297, the person's choice of 2026-12-02: over_tolerance is counted on refine's cut before the flips, and the Reference and the guide now say so; T-297 counts it on the flipped result.

## Summary

RV-130's two outcomes and RV-129's pinned-rim outcome hold in the code. The bent quad reports 0. `over` is `left`
plus the narrow triangles over tolerance under the final moves, with no double counting, and the pinned excusal is
applied only at min_edge. In my runs, no corner of a wide over-tolerance triangle was missing from `used`: the answers
kept across rounds are all "over", so refine splits them unless they are narrow. The `Worst` cache stores only answers
computed in full, so it is sound for any bound. The 15 Refine and HeightFlip tests pass. Two problems remain, both
measured, and both from the flips being outside the end-of-round check. Without an axis, flips judged under the
previous round's moves leave wide triangles over tolerance in a pair that was within it. The no-worse rule makes wide
over-tolerance triangles that over_tolerance, counted before the flips, does not see.
