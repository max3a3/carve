---
description: >-
  Review of T-282, round 5: the parallel flip check
---
# RV-133 — Review of T-282, round 5: the parallel flip check

**Status:** Answered

**Reviews:** T-282

**Round:** 5

**Previous:** RV-132

**Diff:** ecb690b8eee4875ee490ffe8e7afc0688ea4a310 against origin/main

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

### A pair's second triangle is now measured along its own face's normal, not f1's

**What.** `Measure` reads `along = axis ?? mesh.FaceNormal(f)` (src/Carve.Core/Displace.cs:327), so with no axis its answer
depends on the face it is given, but both caches are keyed by the sorted corners alone (Displace.cs:408, :417).
`TryFlip` asks for both triangles of a pair with the first face, `worst(f1, t2, uvs[f2], ...)`
(src/Carve.Core/HeightFlips.cs:143-144). Before this commit, a piece first asked for as some edge's `t2` was measured along
`f1`'s normal and kept under its corners. Now every piece is measured up front with its own face
(Displace.cs:370), and that value wins. The same holds for the candidate triangles when `sides` and `uses` name the pair in
a different order (`pieces` order, which starts with the caller's `faces` as given, against `LiveFaces` order). Then the job
is measured with `f2` where `TryFlip` passes `f1`. The corners, their order and the UVs still match in that case; I checked.

**Why it matters.** The claim that no answer and no flip decision changes holds only where the two faces' normals are
equal. `along` is used only for pinned corners, seam-shared positions and zero-normal corners (no entry in `moves`), and
only with `axis` null. `Flippable` lets two faces differ by up to about 0.81 degrees (dot >= 1 - 1e-4, HeightFlips.cs).
Pieces of one planar face have normals that differ only in their last bits.

**Failure case (not reproduced).** Take a non-planar selected quad, or two nearly coplanar selected faces, with `pin_border`
and no axis. Let `t2` have a pinned corner of height h = 0.05 and its face's normal be 0.01 rad off `f1`'s. The blended
direction at the samples near that corner then differs by up to about h x 0.01 = 5e-4. That moves a measure lying within
5e-4 of the tolerance (or of the `Math.Max(worst(t1), worst(t2))` bound) to the other side, so a flip that was refused is
made or the reverse. The answer before the commit already depended on which call came first; this commit changes which call
that is. The new value (each triangle along its own face) is arguably the better one, but then the commit's message and
"as built" should not say that nothing changes. The alternative is to key the caches by face as well, or to measure jobs
with the face `TryFlip` will pass.

I compared nine refines between this commit and 0511ae14 in a scratch copy: the cube top with noise (no axis, no axis with
pin, +Y with pin), RV-130's bent quad, the detail slab with pin, the top of a UV sphere and a 3 x 3 non-planar grid, the last
two given faces out of order, both with and without pin and with no axis. All nine gave the same vertices and faces byte for
byte, so I found no case where this changes the output.

**Outcome:** no change needed: a triangle read along its own face's normal is the better reading, and the difference needs no axis, two faces within the 0.8 degrees `Flippable` allows, and a pinned, shared or stranded corner; the nine refines you compared were byte-identical. The task's As built no longer says the flips are unchanged, only that the order of work does not change them.

## Summary

The up-front read gives the same values as the sequential read it replaces. Every `known` entry is the full answer,
including the pinned excusal and the wide case. Every `past` entry is exactly what a read with a bound at or under the
tolerance returns. The reconstructed p, q, r, s and UVs match `Flippable` and `TryFlip`, the parallel part reads only
immutable state and pure functions (noise, `HeightField.Sample`, `FaceNormal`), and the result is deterministic. The one gap
is that both caches ignore which face's normal a triangle was measured along. This commit changes which face that is for a
pair's second triangle, so with no axis an answer can differ slightly from before. Nine refines compared against 0511ae14
were byte-identical, and the Refine and HeightFlip tests pass.
