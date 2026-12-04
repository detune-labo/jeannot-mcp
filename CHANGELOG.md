# Changelog

## 0.2.0 — 2026-12-04
- Progress window (`sw_progress`): small always-on-top corner window that never takes the focus, with the task, current step,
  progress bar and time left (measured step times blended with the agent's estimate). Shows the running tool and dialog-guard
  events by itself. **Stop** makes the next call return `STOPPED` without running; **Teach** lets the user demonstrate an
  action by hand (journal marked and read for the agent; `teach=` lets the agent ask and wait); feedback link to the repository.
  Tray icon with the same actions. Config `"progress": "on" | "off"`, `"feedback_url"`. Test: `tests/progress.ps1`.
- Modal dialog guard: SOLIDWORKS dialogs that block an API call (e.g. "all documents must be saved") are answered after 3 s
  by a conservative policy (save all only inside the workspace, otherwise Cancel; lone OK acknowledged; progress windows left
  alone) and reported in the tool result. Reads task-dialog text through UI Automation. Config `"dialogs": "auto" | "off"`.

## 0.1.0 — 2026-12-04
First public version.
- MCP server (stdio) in a single C# 5 executable, no runtime dependencies besides Windows and SOLIDWORKS.
- Universal control: `sw_call` (any method/property by reflection), `sw_feature` (any FeatureData), `sw_sketch` (declarative), `sw_run` (C# with every installed interop), `sw_command` (UI commands and macros), `sw_addin` (list / load / unload add-ins: resolves title, ProgID or GUID to the DLL that `LoadAddIn` needs).
- Discovery: `sw_api_reflect`, `sw_inspect`, `sw_selection`, `sw_journal`.
- Knowledge: local index of every installed help file (API, user help, official tutorials) with `sw_docs_search/read/toc`; guides and verified recipes; `sw_learn` for user recipes.
- Self-checks: `sw_check`, `sw_measure`, `sw_view` (cropped, grid, `region` zoom on drawings), `sw_tree`.
- `sw_sketch` reports where the sketch axes point in the model and deletes its own sketch when it fails; selections by point (`at`) use document units and pick faces/edges/vertices by geometry.
- Verified recipes include Simulation (static study checked against beam theory) and DimXpert (auto scheme on a turned part, import into a drawing, Ⓜ frames that dangle).
- Command line: `--tool NAME JSON|@file`, `--run file.cs`, `--index [--force]`. Tests: `tests/protocol.ps1`, `tests/integration.ps1` (replays `examples/`).
- Release zip (`release.ps1`): `bin\jeannot.exe` + `knowledge/` + docs. Docs for users (`docs/agent-instructions.md`) and contributors (`CONTRIBUTING.md`, `CLAUDE.md`/`AGENTS.md`).
