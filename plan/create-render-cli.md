# Plan: add a `.carve` to `.glb` command-line converter

## Goal

Add a .NET console project under `src/` that converts an existing Carve document
to a binary glTF (`.glb`) file without starting the MCP server or initializing a
graphics device:

```powershell
dotnet run --project src/Carve.Convert -- <input.carve> <output.glb>
```

The converter must use the same file validation, material handling, graph baking,
shading, rig, part-tree, clip, morph-target, limits, and GLB-writing behavior as
the MCP `open` plus `export` workflow. It must not maintain a second conversion
implementation.

## Scope

- A single new production project: `src/Carve.Convert`.
- Default model conversion, matching MCP `export` with `mode: "model"`.
- Existing-file protection plus an explicit `--overwrite` switch.
- Clear exit codes, stderr errors, and one success line on stdout.
- Relative and absolute input/output paths.
- Existing game-limits discovery and warnings.
- Existing graph-material baking during export.
- Tests for static, textured, graph-material, and rigged model paths.
- README and guide updates showing the command.
- Solution registration and CI/unit-test inclusion.

## Non-goals

- Do not add a GUI or interactive window.
- Do not start a Vulkan device for command-line conversion.
- Do not add `clips` or `piece` export modes in the first slice.
- Do not regenerate `.carve` files or infer missing model data.
- Do not make the converter read `.glb` files.
- Do not change the `.carve` or `.glb` formats.

## Existing pipeline to preserve

The converter must compose the existing two halves of the MCP workflow:

1. `Carve.Core.CarveFile.Read` loads and validates the model. The source file's
   directory is required so relative texture and graph paths resolve against the
   `.carve` file, not the caller's current directory.
2. The existing export pipeline in `src/Carve.Server/ExportTool.cs` selects one
   of the static, moving-parts, or skinned exporters, bakes graph material slots,
   reads game limits, writes the GLB, and reports warnings.

The lower-level classes `GlbExport`, `GlbParts`, `SkinnedExport`,
`ClipsExport`, `GraphBakes`, and `LimitsSource` already contain behavior that the
CLI must retain.

## Architectural decision

Extract the MCP-independent conversion orchestration from `ExportTool` into an
internal/export-facing service in `Carve.Server`. Keep the MCP tool as a thin
adapter for JSON argument parsing and `CallToolResult` formatting.

The new console project will reference `Carve.Server` and invoke that service
directly. It will not launch `Carve.Server` as a process, send MCP requests, or
call `EngineHost`; this keeps conversion engine-free at runtime even though the
shared assembly currently contains the graphics dependencies needed by other
features.

If exposing the service publicly would create an unintended product API, grant
the executable assembly narrow internal access with `InternalsVisibleTo` and
keep the service internal to `Carve.Server`.

## Command-line contract

### Required form

```text
Carve.Convert <input.carve> <output.glb> [--overwrite]
```

### Supported switches

Use only options needed for the first complete model-export slice:

- `--overwrite`: replace an existing output file.
- `--allow-unweighted`: allow the same in-progress skinned export escape hatch
  as MCP `export`.
- `--limits <path>`: use a named game-limits JSON file or a folder containing
  `carve-limits.json`.
- `--write-limits`: fill and write missing limits using the same starting
  values and placement rules as MCP `export`.
- `--help`: print usage and exit successfully.

Positional paths may be relative to the process working directory. The project
must reject unknown switches, duplicate switches, missing values, extra
positional arguments, and an input/output that have the wrong extension.

### Exit behavior

- `0`: conversion succeeded, or `--help` was requested.
- `2`: command-line, input-file, or validation error.
- `1`: unexpected conversion/write failure.

On success, stdout receives one summary line equivalent to MCP export's summary.
On failure, stdout remains empty and stderr receives one actionable error.
Warnings belong on the success summary rather than being treated as failures.

Cancellation should pass a `CancellationToken` through graph baking and stop
before a GLB is written.

## Implementation phases

### Phase 1: extract a reusable exporter

Create an MCP-independent export request and result near the current export
implementation:

- `ModelExportRequest`
  - resolved output path;
  - overwrite flag;
  - allow-unweighted flag;
  - optional limits path;
  - write-limits flag;
  - optional working/base directory;
  - fixed `model` mode for the CLI.
- `ModelExportResult`
  - success/failure;
  - summary text;
  - warnings;
  - written path;
  - no MCP transport types.
- `ModelExporter`
  - accepts a `Model`, export request, `GraphBakes`, and cancellation token;
  - performs graph resolution, static/part/skinned dispatch, limit checks,
    writing, and limit-file writing;
  - never relies on `RequestContext`, JSON elements, or `CallToolResult`.

Refactor `ExportTool.Run` to:

1. Parse and validate MCP-only JSON arguments.
2. Read the current model from `ModelStore`.
3. Build `ModelExportRequest`.
4. Call the shared exporter.
5. Convert the result into the same `CallToolResult` and summary text used today.

Preserve:

- no partial output when validation, graph baking, or export fails;
- overwrite behavior and replacement wording;
- limits-file search, validation, and write-after-GLB ordering;
- graph-material copies for mesh-reading graphs;
- warnings and all existing export error messages;
- deterministic bytes for identical inputs.

Add characterization tests around existing `ExportTool` before or with the
refactor so the MCP behavior is proven unchanged.

### Phase 2: add the console project

Create `src/Carve.Convert/Carve.Convert.csproj`:

- `OutputType` is `Exe`.
- `IsPackable` is `false`, matching the repository's tools/spikes convention.
- Root namespace is `Carve.Convert`.
- Reference `Carve.Server` and any required direct projects only.
- Do not add literal package versions; inherit versions from
  `Directory.Build.props`.

Add:

- `Program.cs`
  - parse options;
  - install cancellation handling;
  - call the converter;
  - write summary or error;
  - return the documented exit code.
- `ConvertOptions.cs`
  - own argument parsing;
  - keep path resolution and usage text independent of the exporter;
  - expose a stable usage string for tests.
- `CarveConverter.cs`
  - require an input ending in `.carve`;
  - require an output ending in `.glb`;
  - refuse an input path that is a directory or does not exist;
  - read the input exactly once;
  - call `CarveFile.Read(text, inputDirectory)`;
  - stop on any read error and print each model-location error;
  - instantiate the process-scoped graph-bake cache;
  - call the shared exporter with the command's current-directory base;
  - propagate typed validation failures separately from unexpected exceptions.

Create output directories only through the existing export path behavior. Never
overwrite either file by default.

Use a fixed tool identity such as `Carve.Convert` in source errors, while
retaining the established operation text needed to locate a rejected input.

### Phase 3: add the solution and test coverage

Add `src/Carve.Convert/Carve.Convert.csproj` to `Carve.slnx`.

Prefer extending `tests/Carve.Server.Tests`, because that suite already owns
open/export behavior and references the exact GLB and graph machinery:

1. Add a reference-output-only build dependency from the test project to the
   converter project, or run the published converter output through a small
   process helper.
2. Add option-parser tests:
   - help;
   - two required positional paths;
   - overwrite and optional flags;
   - unknown, duplicate, missing-value, and extra-argument refusal.
3. Add converter process tests:
   - missing input;
   - wrong input/output extension;
   - invalid `.carve` content;
   - existing GLB refusal without overwrite and byte preservation;
   - successful overwrite;
   - relative paths;
   - missing relative material file;
   - output-directory creation.
4. Add parity/export tests:
   - convert a simple static sample;
   - convert a model with embedded material textures;
   - convert a graph-material model and confirm the GLB embeds baked PNG data;
   - convert a rigged/animated model and confirm the same skin and animation
     counts as an MCP export;
   - compare converter bytes to the equivalent shared-export result where
     deterministic output is already promised.

Use temporary directories for all outputs. Tests must not rewrite committed
samples, use a GPU, or depend on the user's current directory.

If a dedicated test class cannot locate the converter executable reliably,
extract and test `CarveConverter` in-process while retaining one end-to-end
process test for the executable and exit codes.

### Phase 4: document the command

Update `README.md`:

- add the command after the MCP install/build sections;
- state that `.carve` is the editable source and `.glb` is the generated output;
- show an example with paths containing spaces as quoted arguments;
- state that a build is required after source changes and that `--no-build` is
  not part of the documented converter command.

Update `guide/modelling.md`:

- show conversion without an MCP client alongside the existing `open`/`export`
  workflow;
- document overwrite and the other supported optional flags;
- state how texture and graph paths resolve;
- state that the MCP server need not be running.

Update `AGENTS.md`'s layout and working-command summaries with the new project
and its role. Keep the architecture rules intact by documenting that the
converter is another presentation adapter over the shared exporter.

## Detailed file plan

### Modify

- `src/Carve.Server/ExportTool.cs`
  - reduce to MCP argument parsing and result presentation;
  - delegate conversion work to the shared service.
- `src/Carve.Server/Carve.Server.csproj`
  - expose internals only if the console adapter requires it.
- `tests/Carve.Server.Tests/Carve.Server.Tests.csproj`
  - build and/or reference the converter for process coverage.
- `tests/Carve.Server.Tests/ExportToolTests.cs`
  - retain MCP characterization and add parity assertions.
- `Carve.slnx`
  - register the converter.
- `README.md`
- `guide/modelling.md`
- `AGENTS.md`

### Add

- `src/Carve.Convert/Carve.Convert.csproj`
- `src/Carve.Convert/Program.cs`
- `src/Carve.Convert/ConvertOptions.cs`
- `src/Carve.Convert/CarveConverter.cs`
- `tests/Carve.Server.Tests/CarveConvertTests.cs`
- `tests/Carve.Server.Tests/ConvertOptionsTests.cs`

The exact service file names in `Carve.Server` should follow nearby naming:

- `ModelExporter.cs`
- `ModelExportRequest.cs` or records colocated in `ModelExporter.cs` when that
  keeps the public/internal surface clearer.

## Validation plan

Run the smallest checks while implementing, then the relevant complete suite:

```powershell
dotnet build Carve.slnx
dotnet test tests/Carve.Server.Tests --filter "Tier!=regression"
dotnet run --project src/Carve.Convert -- samples/arm.carve output/arm.glb --overwrite
dotnet run --project src/Carve.Convert -- samples/gardener.carve output/gardener.glb --overwrite
```

For the two sample runs:

- assert that each output starts with the binary glTF `glTF` header;
- open each through the existing `render_glb`/model-viewer path to catch malformed
  model output;
- verify textured and rigged exports keep their materials, skins, and clips;
- delete only the named generated files in `output/` after validation.

Run at least one model whose texture graph is resolved relative to its `.carve`
directory from a different current directory. This specifically verifies the
source-file-relative path rule.

## Acceptance criteria

- The new command is reachable as
  `dotnet run --project src/Carve.Convert -- <input.carve> <output.glb>`.
- The command does not need Copilot CLI, an MCP client, or a running MCP server.
- Conversion starts and completes on a machine with no initialized Vulkan
  device.
- A normal `.carve` model becomes a valid `.glb`.
- Materials, textures, graph slots, skeletons, clips, moving parts, and morph
  targets use the same code and have the same output as MCP export.
- Relative material and graph paths resolve from the `.carve` file's folder.
- Existing output is preserved unless `--overwrite` is present.
- Invalid command lines and invalid source files leave the destination untouched.
- MCP `open`/`export` tests remain unchanged in behavior.
- The solution build and non-regression server tests pass.
- README and modelling guide explain the command and its overwrite behavior.

## Main risks and mitigations

- **Duplicated export behavior:** prevent this by extracting orchestration, not
  copying export branches into the CLI.
- **Accidental GPU startup:** the converter must call neither `EngineHost` nor
  `Program` from `Carve.Server`; use a test that runs the CLI without a graphics
  device initialization path.
- **Relative texture paths using the wrong folder:** always call
  `CarveFile.Read` with the full input file's directory and add a cross-directory
  test.
- **MCP-specific result types leaking into the CLI:** make the shared service
  return a plain result type and keep `CallToolResult` creation in `ExportTool`.
- **Output partially written on a late failure:** finish graph baking and all
  preflight validation before writing the GLB, and preserve the existing
  write-limits ordering and atomic write behavior.
- **Slow or fragile process tests:** keep most tests in-process around
  `CarveConverter`; retain only the minimum process tests needed to verify the
  real executable, stdout, stderr, and exit codes.
- **Unintended dependency direction:** do not make `Carve.Core`, `Carve.Graphs`,
  or the other engine-free projects depend on the CLI or MCP project. Only the
  presentation-side CLI depends on the shared server export surface.
