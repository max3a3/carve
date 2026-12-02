# From an empty file to a game

The `.mcp.json` entry in the [README](../README.md#install) is all the setup. The calls, in order, with
the paths relative to the folder carve was started in (its working directory):

1. `define_mesh` the cube (the example in its description), then edit it with
   `move` and `extrude`.
2. `save` with `{"path":"crate.carve"}`. This writes `crate.carve`, the file to
   keep working in: the polygons and their ids exactly, not the undo history.
   Missing folders are created, and a file already there is replaced (the result
   says so).
3. In a later session, `open` with `{"path":"crate.carve"}`. It replaces the
   current mesh in one step (`undo` takes it back to the mesh before it; the first mesh a process has cannot be undone, so undo straight after an `open` that gave the process its first mesh is an error, while a process that had a mesh before it can undo it; only the last 100 changes are kept), and the ids from before
   the save still name the same vertices and faces. Carve remembers no current
   file, so the path is given every time. A path that is not there is an error
   that names the full path and lists the `.carve` files in that folder.
4. `export` with `{"path":"C:/path/to/game/Content/models/crate.glb"}`. The
   `.glb` is only for the game; it keeps triangles, not faces, so edit the
   `.carve` file and export again, adding `"overwrite":true`: export never
   replaces a file without it.
5. The game loads it with one line:

   ```csharp
   models.LoadModel(new ContentPath("models/crate.glb"))
   ```

Without an MCP client or a running server, convert the same saved source with
the command-line converter:

```powershell
dotnet run --project src/Carve.Convert -- "C:/path to/crate.carve" "C:/path to/game/Content/models/crate.glb"
```

Add `--overwrite` to replace an existing `.glb`. `--allow-unweighted` uses the
MCP export escape hatch for a work-in-progress skinned model;
`--limits <path>` names a game-limits JSON file or folder, and `--write-limits`
creates or fills its starting values. Texture and graph paths in the `.carve`
file resolve from that file's folder, not the process working directory.

The tool descriptions carry the same sequence, so an agent that has only the
tool list can follow it.

`clear` empties the model (meshes, parts, materials, skeleton, clips) as one
step, which `undo` takes back. For the session, carve keeps every call that
made an undo step, with its arguments as sent, for `save_script` ([Scripts](scripts.md)): `undo` takes
the call back out, and `clear` or a whole-model `open` starts the list again.
`save` leaves it alone and the `.carve` file never holds it.
