---
description: >-
  run_script builds each part function's call at the origin and places it, a repeat call with equal arguments as an instance, children named placement/child
---
# T-290 — Placement and instances from part functions

**Status:** Open

**Pri:** P1

**Milestone:** M-36

**Batch:** — (standalone)

**Depends on:** T-288, T-289

**Verify:** server-unit, scenario-replay

## Goal

A script that declares part functions and places them builds a part tree in `run_script`. Each call is built once at
the origin, each repeat call with equal arguments is an instance of the first, and a body's children are named
`placement/child`.

## Scope

- **The host** (`ScriptRun` in `RunScriptTool.cs`, or a file beside it) implements T-288's placement member.
  1. **Build the call.** A call key not yet built in this run runs its body against a scratch model at the origin,
     with the same served tools in-process as statements use now.
  2. **Refused inside a body**, naming the line: `open`, `clear`, `run_script`, `define_part`, `delete_mesh`,
     `detach`, `keep_level`, and the skeleton, weight, clip and target tools.
  3. **Join.** Every mesh the body made is joined (`Model.Join`), in the order made, into the part's one mesh.
     Materials the body defines go to the model's table; the same name with a different definition is refused.
     Interior and outward meshes in one body are refused, naming both.
  4. **Name and place.** The first placement of a key owns the joined mesh under its own name. A later placement of
     the same key is `instance_of` that owner. Children the body placed become parts named `placement/child` under the
     placement. A repeat call's children are instances of the first call's children, the empties copied. A body's
     child name containing `/` is refused.
  5. **Placement arguments**: `name` (required), `parent`, `translation`, `rotation`, `scale`, `uv_offset`, `keep`,
     `moves`, as `define_part` takes them. A scale with a component below 0 is refused, naming the fix: "a mirrored
     part is a second part function, or `mirror` inside the body".
  6. **Budgets.** The face budget counts a key's faces once.
  7. **The record.** Placements are recorded in the run's record (T-289's shape), and the ownership rules of M-35
     apply to placed parts as to meshes.
- **Texts.**
  - The `help scripts` topic (`ScriptsTopic.cs`) explains part functions, with a worked example (a beam placed three
    times and a window with a `glass` child), run as written by a test.
  - The `run_script` description gains one sentence, re-measured under 3,686.
  - Update [guide/scripts.md](../../guide/scripts.md) and [guide/parts.md](../../guide/parts.md).
- **Tests** (`server-unit`, in `ToolHarness`):
  - instances share their owner;
  - children named and instanced;
  - every refusal, with its line;
  - a run of equal calls builds each key once (counted);
  - `undo` takes the whole run back;
  - the result's counts.
- **Replay.** A stage line in scenario-replay: a session that ran a part script, exported by `save_script`, then
  cleared and replayed, saves the same file byte for byte.

## Notes

- **Ruled by the person (2026-12-02):**
  - the `part` block and a script-only `place`;
  - subtrees;
  - `placement/child` names;
  - mirror refused;
  - a UV offset per instance;
  - `keep`.
- What the body's result looks like in `run_script`'s answer (per part: counts and bounds, folded as M-23 folds) is
  this task's choice within D-8's rule "never the geometry". Write it down.
- B-19: `run_script` slows with the mesh count. Measure a run of 100 placements of 10 keys and record the time in
  `### As built`. If it is past 10 s, say so to the person; do not fix B-19 here.
- Design-heavy, building on T-288's API: an Opus member. Anything the spec does not settle (e.g. a placement's `parent`
  outside the run's own parts) goes back to the person.
