# Carve

Carve is a 3D modelling tool for Claude agents, served over MCP. An agent
defines meshes by coordinates or from primitives, edits them with tools (move,
extrude, cut, mirror, subdivide, displace), asks the mesh questions (`check`,
`select`), looks at it through offscreen renders, gives it UVs, materials,
parts, a skeleton, clips and morph targets, and exports a `.glb` that a game on
the [Empyrean](https://www.nuget.org/packages/Arcodiant.Empyrean) engine loads
as it is.

**patina** is its sister server for texture graphs: an agent builds a graph of
nodes, looks at it on a swatch, measures it with `check`, and exports PNGs a
carve material wears, or names the graph in a material directly.

## Install

Add both servers to the `.mcp.json` of the project whose agent should model
(change the paths to where this repo is checked out; leave out `patina` if you
do not need texture graphs):

```json
{
  "mcpServers": {
    "carve": {
      "command": "dotnet",
      "args": ["run", "--project", "C:/path/to/carve/src/Carve.Server", "--no-launch-profile"]
    },
    "patina": {
      "command": "dotnet",
      "args": ["run", "--project", "C:/path/to/carve/src/Patina.Server", "--no-launch-profile"]
    }
  }
}
```

It needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) and a Vulkan
device (a GPU with a current driver). Every package, including the engine,
comes from nuget.org, so the first `dotnet run` restores everything. There is no
window; every look is an offscreen render. If no device is found the server
stays up and `render` says so. Paths the tools take are relative to the folder
the server was started in.

Each tool's description is complete enough to use the tool and stays under
Claude Code's cut of a tool description (4,096 characters; each is held to
3,686). What does not fit is in carve's `help` tool: `help {}` lists its entries
and topics, `help {"tool":"render"}` gives one tool's full reference, and
`help {"topic":"warnings"}` or `help {"topic":"scripts"}` a topic. A
description ends with `More: help ...` when it has one.

## Build and test

```
dotnet build Carve.slnx
dotnet test tests/Carve.Core.Tests --filter "Tier!=regression"
dotnet test tests/Carve.Server.Tests --filter "Tier!=regression"
```

Those two need no GPU and are what CI runs. The version comes from the
`vX.Y.Z` git tags, so fetch them. The other suites, the update check and how to
turn it off are in [Building, versions and test suites](guide/building.md).

## Convert a `.carve` file

Build once, then convert an editable `.carve` model directly without starting
the MCP server or opening a graphics device:

```powershell
dotnet run --project src/Carve.Convert -- "C:/path to/crate.carve" "C:/path to/game/Content/models/crate.glb"
```

The output path is refused if it already exists; add `--overwrite` to replace
it. Materials and graph paths are resolved from the `.carve` file's folder.
The optional `--allow-unweighted`, `--limits <path>`, and `--write-limits`
switches match the MCP `export` mode's corresponding options.

## Documentation

- [The guide](guide/README.md): a page per area, from an empty file to a game
  through cutting, UVs, materials, baking, characters and morph targets, and
  patina's nodes, outputs, swatch and check.
- [Tool quick reference](guide/tools.md): every tool of carve and patina, one
  line each, with its key arguments and where to read more.
- The samples in `samples/` are named in the guide pages that use them.

## License

Carve is released under the [MIT license](LICENSE).
