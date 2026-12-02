---
description: >-
  Review of T-282, round 4: checking RV-131's answers
---
# RV-132 — Review of T-282, round 4: checking RV-131's answers

**Status:** Answered

**Reviews:** T-282

**Round:** 4

**Previous:** RV-131

**Diff:** 51ed8e568adf1c031cc5513bbca9d196ce19cd52 against origin/main

**Reviewer:** claude-opus-5-5 (one fresh agent)

<!-- Diff: `<patch-id> against <base>`, the `git patch-id --stable` of `git diff <base>...HEAD`
     with the tracker's docs/ left out (reviews.diff_patch_id computes it). Reviewer: the model
     or agent that reviewed. The reviewer writes one ### per finding under ## Findings

No findings. Checked: in `RefinedCut` (src/Carve.Core/Displace.cs:263-282) the first `Remeasure` runs on `cut.Mesh` and feeds only `Worst` and `HeightFlips.Flip` (whose `worst` closure is called synchronously inside `Flip`, so the second call's `moves.Clear()` cannot reach it); the second `Remeasure` overwrites `moves` with the flipped mesh's moves before `check`, `Stale`, `left`, `over` and the next round's `Refining.Moved` read them, so those see the same moves as before 393ffcb8. `Flip` edits only `reshapedFaces` through `mesh.Edit` (HeightFlips.cs:111), so face ids, vertex ids and positions are the cut's; `moves` and `used` are keyed by position and `Stale` reads `made.Vertices[v]` on the cut, which matches the flipped mesh vertex for vertex; `pinned` is the selection border, which flips never touch. RV-131's two outcomes match the code and T-297's Scope covers both what they defer (re-reading the flipped result under its own moves, counting `over_tolerance` on it) and the whole-cube test. The Reference (DisplaceTool.cs:42) and the guide's refine sentence say what the code does: flips judged under the moves on the cut before them, the count taken on the cut's triangles under the moves displace makes. `RefineAlongDisplaceTests` still covers T-282's Scope (cube top without axis or pin, border triangles held on the flipped result; the UV-seam fold; plus the bent quad's count), and the 15 Refine and HeightFlip tests pass after a fresh build.

## Summary

393ffcb8 is correct: the pre-flip `Remeasure` changes only what the flips are judged under, and everything after the flips still reads the flipped mesh's moves on ids and positions the flips leave alone. RV-131's outcomes, T-297's scope, the docs and the remaining tests agree with the code.
