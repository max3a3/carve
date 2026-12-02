---
description: >-
  A mesh may be marked interior, a closed shell wound inward to be seen from inside, which check accepts and Carve file version 12 keeps
---
# T-283 — A mesh's interior flag, in Carve file version 12

**Status:** Open

**Pri:** P1

**Milestone:** M-43

**Batch:** — (standalone)

**Depends on:** — (none)

**Verify:** core-unit, server-unit, scenario-replay

## Goal

A mesh can be marked `interior`: a closed shell wound inward, meant to be seen from inside. `check` accepts it, and
the Carve file keeps the flag as version 12. A room's niche can then be checked clean.

## Scope

- **Core.** The flag belongs to the model's named entry (`NamedMesh`, beside the name), not to `PolygonMesh`. So
  every edit tool keeps it when it replaces the mesh under that name, with no change to `EditProvenance`.
  `define_mesh` sets it from a new argument, `interior` (boolean, default false). Replacing a mesh with
  `define_mesh` sets the flag as given. A part that is an instance shows its source's flag.
- **check** (`MeshHealth`), on an interior mesh: a closed shell whose signed volume is *above*
  +1e-6 x (bounds diagonal)^3 is reported as a new problem, `interior-outward`. Its message: "closed shell ... of an
  interior mesh is wound outward, so from inside a game culls it and sees nothing: reverse every face loop of that
  shell and call define_mesh again". A shell wound inward is not `inside-out` on an interior mesh. The stats'
  `volume` stays as it is (negative for an inward shell). On a mesh that is not interior, nothing changes.
- **Carve file version 12**: version 11 with `"interior": true` on a mesh. It is written only when true, and the
  version only when some mesh is interior, so every existing file is written byte for byte as before
  (`CarveFile`'s lowest-version rule). A `CarveFileTests` round trip, and a pre-version-12 reader's refusal message as
  the earlier versions have one. `get_mesh` reports `interior` (only when true). `save mesh=`/`open mesh=` carry it.
- **Texts.** One sentence each in the `define_mesh` and `check` descriptions, with the details in their `help`
  entries, re-measured under 3,686 characters (`HelpToolTests`). Update the
  [guide/meshes-colours-and-surfaces.md](../../guide/meshes-colours-and-surfaces.md) section on several meshes, and
  [guide/asking-the-mesh.md](../../guide/asking-the-mesh.md) where it lists check's problems. Change
  `guide/tools.md` rows only if a row's `help` pointers change.
- **Content.** `define_mesh`'s help gets a worked example: a 1 m box wound inward with `interior: true`, which
  `check` passes silently, and the same box without the flag, which `check` reports as `inside-out`. A test runs both
  as written.
- **Replay.** `EveryToolStage.cs` (scenario-replay) adds a `define_mesh` with `interior: true`, so D-8's replay
  invariant covers the flag.

## Notes

- The person's ruling at M-36's planning, 2026-12-02: generators wind inward where asked, and the mesh records an
  `interior` flag that `check` reads. The split of the generators into M-43 is Waystone's filter's answer, the same
  day, not yet the person's.
- **This task owns Carve file version 12.** M-36's T-289 adds version 13 on top of it. Write down in `### As built`
  the exact JSON key and where it sits, for T-285, T-286 and T-289.
- Defaults the spec does not settle, open to loosening: the problem's id `interior-outward`; the flag lives on
  `NamedMesh`. Anything else unsettled (e.g. an open, unclosed interior mesh) goes back to the person, not landed.
- The `export` writes an interior mesh as it is wound. Nothing in the `.glb` marks it.
- Design note: this decides a file field others build on. Write it down plainly.
