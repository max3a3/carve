---
description: >-
  Review of T-282, round 2: checking RV-129's answers
---
# RV-130 — Review of T-282, round 2: checking RV-129's answers

**Status:** Answered

**Reviews:** T-282

**Round:** 2

**Previous:** RV-129

**Diff:** f92edaf550aec0d984958680704e66e49091c796 against origin/main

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

### On a non-planar face, refine and `Worst` disagree, so every round's check fails, all 8 rounds run, and over_tolerance counts triangles min_edge never stopped

Refine reads each sample at its point on the face's own triangles, and so on the bent surface of a non-planar quad
(`PointOf`, src/Carve.Core/Tessellation.cs:407-413, used at :475). `Worst` reads the sample on the flat piece through
the three corners (src/Carve.Core/Displace.cs:330-333). On a planar face the two are the same point. On a bent face the
field is read at a different position and UV, and the two answers differ by a small amount. Refine stops splitting a
triangle that it reads as just within tolerance. `Worst` then reads the same triangle as just over, and since its edges
are longer than min_edge it returns +infinity (Displace.cs:343). That triangle is in the cut every round, so `left` never
reaches 0 (Displace.cs:266-269). Every refine of such a face runs all `MaxRounds` cuts, flip passes and remeasures, and
lands on the cap that the As built says no test reached. Those triangles are then added to `over`. The warning
(Displace.cs:220) says min_edge stopped them and tells the user to lower min_edge, which would not help.

Measured in a scratch copy of HEAD, with counters only: a unit quad with one corner raised by 0.1 (`[0,3,2,1]` over
(0,0,0), (1,0,0), (1,0.1,1), (0,0,1)), noise 7/0.2/3, amount 0.1, refine 0.002/0.25/0.02, no pin.
- Along +y: 8 rounds. Refine's own over count is 0, yet `left` is 11 and over_tolerance reports 11. The 11 triangles have
  longest edges of 0.033 to 0.068 (min_edge 0.02) and finite worst errors of 0.0020 to 0.0030 against a tolerance of 0.002.
- Without an axis: the same result, 8 rounds and 11 reported.
- With the corner raised by 0.3: 8 rounds and 4 reported, of which refine counted 1.

Planar faces are not affected: the cube top settles in 1 or 2 rounds. But the quads of a subdivided or already displaced
mesh are generally non-planar (samples/boulder.carve's are), so this is the common case for a second refine.

A second effect: these infinite triangles are already present when the flips are checked. A pair that holds one passes
`Within(max(old)) = Within(+inf)` for any new pair (src/Carve.Core/HeightFlips.cs:143-144). Such a flip may make a wide
over-tolerance triangle, which contradicts the Reference's "is never made by a flip" (src/Carve.Server/DisplaceTool.cs:42).

One possible fix: have `Worst` read each sample where refine reads it (on the face's own triangles, through the same
blend), so the two measures agree on every face. The pinned-cliff and min_edge rules are already shared.

**Outcome:** fixed

The round's end check now re-cuts only for a triangle of refine's cut that is wider than min_edge, over tolerance under displace's moves, and has a corner refine read another move for: the bent-face difference is no stale move, so it ends the rounds. The flip pass no longer reads any triangle as infinitely over; it keeps the no-worse rule, with a pinned corner's cliff excused only at min_edge. `A_bent_quad_reports_nothing_over_that_min_edge_did_not_stop` (your example, unit quad with a corner raised 0.1) reported 13 over on the earlier commit, after 8 rounds, and reports 0 now.

### over_tolerance counts refine's stale answers, not the result displace receives

The `over` returned by the final round (src/Carve.Core/Displace.cs:256) is refine's count. It is taken on the cut before
the flips, under the previous round's moves. It also includes every answer that an earlier round found over tolerance:
those answers are kept on purpose (Displace.cs:274-275), even where the new moves would read the triangle as within.
Only the wide leftovers (`left`) are measured on the result. So over_tolerance is neither "the triangles left over
tolerance because min_edge stopped them" (DisplaceTool.cs:44, the guide's sentence) nor the count `Worst` would give for
the mesh that is displaced.

Measured in a scratch copy: the cube top, noise 7/0.2/3, amount 0.1, no axis, no pin, refine 0.002/0.25/0.06. It ends
after 2 rounds and reports over_tolerance 663. On the flipped result under the final moves, 509 narrow triangles are
over tolerance and none is wide. The report overstates the count by about 30%.

The As built says "what is still over after 8 rounds is added to over_tolerance", so this is the part that changed.
Fix: count `over` from `check` on the final result, as every finite answer above tolerance (the pinned excusal is
already inside `Worst`) plus `left`. That also removes the risk of counting a triangle twice when the two measures
disagree (see the finding above).

**Outcome:** fixed

over_tolerance is now counted at the end from refine's cut under the moves displace makes: its triangles at min_edge over tolerance (a pinned corner's cliff excused), plus any left wide after the cap. It is still read on the cut, not after the flips, as on main, since a flip makes no pair worse. The M-42 test's count of 84 is unchanged.

## Summary

RV-129's seven outcomes hold on planar faces: the shared-position rule, the moved-vertex set, the min_edge-only pinned
excusal, the end-of-round check and the doc changes all match the code, `known` stays sound when it caches +infinity, and
the Refine and HeightFlip tests pass (14, without the timing case). Two problems remain. On non-planar faces, refine and
`Worst` read samples at different points, which sends every refine to the 8-round cap and adds triangles that min_edge
never stopped to over_tolerance. Also, over_tolerance is taken from refine's stale, pre-flip answers rather than from the
result that is displaced.
