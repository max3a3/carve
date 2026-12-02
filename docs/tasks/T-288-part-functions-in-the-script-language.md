---
description: >-
  A script declares part functions, whose bodies call tools and may place children, and places what they return with place; calls are keyed by function and arguments
---
# T-288 — Part functions in the script language

**Status:** Open

**Pri:** P1

**Milestone:** M-36

**Batch:** — (standalone)

**Depends on:** — (none)

**Verify:** core-unit

## Goal

The language in `Carve.Core.Scripts` reads and runs part functions: a `part` declaration whose body calls tools, and a
`place` statement that places what one call returns. Each call carries a key that is equal exactly when its function
and arguments are, by value.

## Scope

- **Grammar** (D-8's EBNF gains these rules, and `part` becomes a reserved word):
  ```
  partdecl = "part" name "(" [ pparam { "," pparam } ] ")" block ;       (* top level *)
  pparam   = name [ "=" ( number | string | "true" | "false" ) ] ;        (* defaults after every plain one *)
  place    = "place" "(" name ":" expr { "," name ":" expr } ")" ;        (* a statement; part: is required *)
  ```
  - A part call `window(1.2, 1.4)` is positional. Missing trailing arguments take their defaults.
  - A part call is a *part value*. It may stand only as `place`'s `part:` or as a `let`'s whole value, and nothing
    else may be done with it (no arithmetic, no tool argument, no `==`).
  - The body may hold any statement a script may, tool calls and `place` included, but no `param`, `fn` or `part`. It
    sees its arguments, the `fn`s, the `part`s and the built-ins, and no `param`. It has no `return`: what it builds
    is the part.
  - A part that places itself, directly or through others, is refused at read.
- **Interpreter.** `place` and the body of the part it names go to the host, through a new member of `IScriptHost`.
  - The host receives the placement's other arguments as JSON values (as a tool call's are now), the part's function
    name, its arguments, and its **call key**, plus a way to run the body against a host of its choosing: the body is
    built in a scratch model at the origin, which the server provides (T-290).
  - A `place` inside a body goes to the body's host, so children nest.
  - Steps and budgets count as now, across bodies.
- **The call key** is SHA-256 over two things:
  - the canonical text of the part's declaration and of every `fn` and `part` it reaches;
  - its arguments by value: numbers as shortest round-trip text, so `1.20` and `1.2` are equal.

  It is stable across runs, machines and whitespace or comment edits outside those declarations. Document its exact
  input.
- **Tests** in `tests/Carve.Core.Tests/Scripts/`:
  - every read refusal with its line and column;
  - defaults;
  - a fake host recording the order of placements and nested placements;
  - keys equal and unequal across a table of edits (an argument, a called `fn`'s body, a comment, whitespace).
- **D-8** *The language*: the new grammar rules, the reserved word, the part value's limits and the key's input, under
  the person's rulings below.

## Notes

- **Ruled by the person (2026-12-02):**
  - a `part` block whose body builds at the origin, and a script-only `place(part: ..., name:, parent:, translation:,
    rotation:, scale:, ...)`. The first placement owns the geometry, and each later call with equal arguments (equal
    by value) is an instance of it. `place` is the one statement that is not an MCP tool;
  - a call may be a subtree: a body may `place` children;
  - children are named `placement/child`;
  - a mirrored placement is refused.
- Engine-free: no server type crosses into Core. The host interface is this task's public API; write its shape down in
  `### As built` for T-290 and T-291. Design-heavy: plan an Opus member and room for a second agent (M-35's lesson).
- Defaults open to loosening, refused in the strictest form because nothing settles them: a part value only in
  `place` or `let`; no `param` in a body; self-placement refused at read; defaults only as literals. Anything else the
  spec does not settle goes back to the person.
- What `place`'s other arguments mean (`uv_offset`, `keep`, `moves`) is T-290's. This task passes them through.
