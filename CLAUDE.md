# jeannot-mcp — notes for agents working on this repository

These notes are for **developing Jeannot**. To *use* Jeannot in your own CAD project, see `docs/agent-instructions.md`.

## What it is
An MCP server (stdio, JSON-RPC) in a single C# executable that drives SOLIDWORKS through its COM API, indexes the installed help
and learns recipes. Windows + SOLIDWORKS only.

## Layout
- `src/Program.cs`: entry point, MCP protocol, command line (`--tool`, `--run`, `--index`).
- `src/Tools.cs`: tool list and dispatch, resources, prompts.
- `src/Model.cs`: tool implementations (sketch, run, view, check, files, add-ins…).
- `src/Reflect.cs`: reflection layer (`sw_call`, `sw_feature`, `sw_inspect`, `sw_api_reflect`).
- `src/Docs.cs`: CHM index (BM25).
- `src/Lib.cs`: the `Sw` helper class, also available to `sw_run` scripts.
- `src/Core.cs`: config, interop loading, connection, results.
- `src/Dialogs.cs`: modal dialog guard. `src/Progress.cs`: progress window, Stop / Teach / feedback, tray icon.
- `knowledge/guides/`: domain guides. `knowledge/recipes/`: verified API procedures.
- `tests/`, `examples/`.

## Build and test
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1              # -> bin\jeannot.exe
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 -Out bin-dev # while a client keeps bin\jeannot.exe locked
powershell -ExecutionPolicy Bypass -File tests\protocol.ps1                # no SOLIDWORKS needed
powershell -ExecutionPolicy Bypass -File tests\integration.ps1             # drives SOLIDWORKS
powershell -ExecutionPolicy Bypass -File tests\progress.ps1                # progress window (UI Automation), no SOLIDWORKS
bin\jeannot.exe --tool <name> "@args.json"                                 # try one tool
```
A change is done when both tests pass.

## Rules
- **C# 5 only** (the .NET Framework 4 `csc.exe` that ships with Windows): no `$""`, `?.`, `nameof`, `=>` members, `out var`.
- Write `System.Environment` and `System.Convert`: the SOLIDWORKS interop defines types with the same names.
- Never use bare strings with `\n` produced by scripts that rewrite source: check the diff for broken string literals.
- Language-neutral: never select planes, views or features by localized names. Use type, position, index or geometry (see `Sw` in `src/Lib.cs`).
- Keep the tool list small: describe parameters briefly. Put details in `knowledge/guides/usage.md` (section "Optional parameters").
- A new tool needs:
  - its entry in `Tools.cs` (list + dispatch);
  - a line in the README table;
  - usage notes in `knowledge/guides/usage.md`;
  - a test if it can be checked without SOLIDWORKS.
- Recipes only when **verified** on a real installation. First line: title. Second line: `Status: verified on SOLIDWORKS <year> (<version>)` + Spanish keywords.
  End with the help pages used.
- Never commit:
  - Dassault content: CHMs, interop DLLs, templates;
  - SOLIDWORKS models (`*.SLD*`);
  - `jeannot.config.json`;
  - personal paths or names.
