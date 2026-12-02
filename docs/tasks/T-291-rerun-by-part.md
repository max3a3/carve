---
description: >-
  A rerun rebuilds only the parts whose function or arguments changed, and keeps the rest as they were
---
# T-291 — Rerun by part

**Status:** Open

**Pri:** P1

**Milestone:** M-36

**Batch:** — (standalone)

**Depends on:** T-290

**Verify:** server-unit

## Goal

Rerunning a script after one function changes rebuilds only the placements whose call key changed. The rest keep
their meshes, unbuilt, with the same bytes as a full rebuild would give.

## Scope

- **On a rerun** of a path the record holds, each placement's call key is compared with the record's placement of the
  same name (T-289):
  - **Equal**, and the owner mesh's content hash still the record's: the body is not run, and the existing mesh and
    part are kept. The placement's transform, `uv_offset`, `keep` and parent are still applied as written.
  - **Equal, but the owner mesh was edited by hand**: rebuilt, with M-35's warning naming the mesh whose edits were
    lost (D-8, *A hand edit to a generated part*).
  - **Changed or new**: built as T-290 builds.
  - **Gone**: removed by M-35's rerun rules, including the refusal when another part is an instance or child of it.
- **The answer.** `run_script`'s result adds `rebuilt` and `kept` (placement names, folded past a few).
- **Tests** (`server-unit`):
  - a 20-placement script rerun unchanged rebuilds nothing;
  - with one `fn` that one part reaches edited, it rebuilds exactly that part's placements;
  - with one argument changed, that placement alone (no longer an instance; a new owner if it was the owner);
  - a hand-edited owner is rebuilt and warned;
  - a rerun after `save` and `open` keeps as before;
  - every case's model is byte-equal to a run from `clear`.
- **Texts.** The `help scripts` topic and [guide/scripts.md](../../guide/scripts.md) get the rerun rule.

## Notes

- Ruled by the person (2026-12-02): the key is kept in the file's record, so a rerun after reopening still skips.
- **The invariant**: a rerun's model is byte-equal to the same script run from `clear`, and skipping is only speed.
  Any case where they would differ goes back to the person, not landed.
- When an owner's key changes but its instances' keys do not, ownership moves to the first remaining placement of the
  old key. Make sure the result is still byte-equal to a run from `clear`.
- Measure the 20-placement rerun with one part changed against a full run, and record both times in `### As built`.
