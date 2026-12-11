# Jeannot — a learning copilot for SOLIDWORKS

**jeannot-mcp** is a [Model Context Protocol](https://modelcontextprotocol.io) server that lets an AI agent (Claude Code, Claude Desktop
or any MCP client) operate **SOLIDWORKS** on Windows: model parts, sheet metal, weldments and assemblies, make drawings, run studies,
export files — and **learn what it does not know yet** from the documentation installed with SOLIDWORKS and from what you do by hand.

**🇦🇷 Instalación paso a paso en español: [docs/instalacion.md](docs/instalacion.md)**

> *Jeannot* is the French diminutive of *Jean*: the apprentice who grows by learning, and your right hand at the CAD station.

## Why it is different
Most CAD automation servers wrap a fixed list of operations. Jeannot gives the agent four universal mechanisms instead, so any action
SOLIDWORKS can perform is reachable:

| Mechanism | Tools | What it gives the agent |
|---|---|---|
| **Read** | `sw_docs_search`, `sw_docs_read`, `sw_docs_toc` | A local full-text index of **every help file of your installation**: the API reference of every module (core, Simulation, Routing, Motion, PDM, Document Manager, DimXpert, Toolbox…), the complete user help, and the official tutorials. Plus curated guides and verified recipes. |
| **Discover** | `sw_api_reflect`, `sw_inspect`, `sw_selection` | Exact signatures and enum values straight from the installed interop assemblies; live property values of any object (a feature's definition, a component, a drawing view…); what the user has selected and how to select it from code. |
| **Read a drawing** | `sw_image` | Pictures (PNG, JPG, BMP…) and PDF pages of the drawing to model: zoom into a region, a labelled pixel grid, calibrate px/mm on a known dimension and measure every segment. PDFs are rendered by Windows itself; nothing extra to install. |
| **Act** | `sw_sketch`, `sw_feature`, `sw_call`, `sw_run`, `sw_command`, `sw_addin`, `sw_file` | Declarative fully-defined sketches; any feature through its FeatureData; any API method with named JSON arguments (units like `"20mm"`, enum names); faces and edges selected **by shape** (plane with a normal, cylinder of a diameter…) in any UI language; C# scripts with the full API; UI commands and macros; turn add-ins (Simulation, Flow, Routing, CAM, Toolbox, TolAnalyst…) on and off, also at every start. |
| **Standard parts** | `sw_toolbox` | Toolbox bolts, nuts, washers, bearings, keys… from the Toolbox database, without the add-in UI: browse standards and types, list sizes, make a size as a configuration of one workspace copy per type (masters are never saved), optionally inserted into an assembly. |
| **Assembly mates** | `sw_mate` | Insert components (the first one is the fixed base, the rest float) and place them with mates between faces or edges found by shape, or base planes; reports each component's state and names a mate that over-defines the assembly. |
| **Drawings** | `sw_drawing` | Sheets (A4-A0, ISO/DIN formats, scale, first angle), views placed by their centre in sheet mm, sections through a model point, unhatched shafts and fasteners, imported DimXpert or model dimensions with auto arrange, datums and frames attached to an edge or to the dimension of a value (decimal comma), BOM and balloons, title block fields, all in black; overlaps and dangling annotations reported. |
| **Tolerance** | `sw_dimxpert` | DimXpert in the order that survives a reopen: clean, default frame values, datums, auto scheme (turned or prismatic), limits on the dimensions; every step checked for dangling or duplicated annotations. |
| **Learn & verify** | `sw_journal`, `sw_learn`, `sw_check`, `sw_view`, `sw_measure`, `sw_tree` | Reads the API calls SOLIDWORKS records when *you* perform an action; saves verified recipes for next time; reports rebuild errors, under/over-defined sketches, DimXpert problems, flat patterns that do not unfold, interferences (grouped by pair of components), dangling annotations on every drawing sheet; cropped screenshots. |
| **Keep the user in the loop** | `sw_progress` | A small dark window that never takes the focus (a normal window, or always on top if the user chooses), with its own taskbar button (progress shown in the button): task, current step, progress bar, time left; resize it to read long lines and the history of every step and tool call. The user can **Stop** the agent (it stops before its next action, never in the middle of a SOLIDWORKS operation), **Teach** it an action by doing it by hand, and leave **feedback** on this repository. At the end it waits for **OK** and links to an HTML **task report** (steps and times, time in tools and agent time, tool calls, errors, dialogs, recipes learned; the latest also as `latest.html`). |

The server is a single C# executable with no runtime dependencies other than Windows and SOLIDWORKS. Nothing from Dassault Systèmes
is redistributed: the help files are indexed on your machine and the interop assemblies are loaded from your installation.

## Requirements
- Windows 10/11 x64 with **.NET Framework 4.x** (included in Windows).
- A licensed **SOLIDWORKS** installation (developed and tested on SOLIDWORKS 2026, Spanish UI; designed to be UI-language neutral).
  Add-in APIs (Simulation, Routing, PDM…) need their license; `sw_addin` loads the add-in.
- An MCP client, e.g. [Claude Code](https://claude.com/claude-code) or Claude Desktop.

## Install
### Option A — download (no build tools needed)
1. Download `jeannot-mcp-<version>.zip` from [Releases](https://github.com/detune-labo/jeannot-mcp/releases).
2. Windows may block files downloaded from the internet: right-click the zip → Properties → **Unblock** → OK.
3. Right-click → **Extract All…** → destination `C:\Tools\jeannot-mcp`. You get `C:\Tools\jeannot-mcp\bin\jeannot.exe`.
   Any folder works, but keep `bin\` and `knowledge\` together: the exe reads `knowledge\` from the folder above it.

### Option B — build from source
```powershell
git clone https://github.com/detune-labo/jeannot-mcp
cd jeannot-mcp
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1        # finds SOLIDWORKS and csc.exe, builds bin\jeannot.exe
```
Building needs nothing extra: `csc.exe` ships with the .NET Framework 4 included in Windows. Build from source if your SOLIDWORKS
version is not the one the release was tested with.

### Docs index (both options)
```powershell
bin\jeannot.exe --index        # optional: builds the index of your installed help now (10–40 min, once)
```
If you skip it, the server builds it in the background the first time it runs; meanwhile guides and recipes work.
The index lives in `%LOCALAPPDATA%\jeannot\` (a few hundred MB, never part of the repo).

### Configure (optional)
Copy `jeannot.config.example.json` to `jeannot.config.json` in the jeannot-mcp folder (next to `bin\`), or to `%LOCALAPPDATA%\jeannot\config.json`:
```json
{ "workspace": "C:\\Users\\me\\Documents\\cad", "readOnly": ["C:\\Users\\me\\Documents\\cad\\released"] }
```
- `workspace`: the only folder Jeannot saves/exports into (default `Documents\jeannot`). Relative paths in tools resolve here.
- `readOnly`: folders whose files always open read-only and are never written (e.g. released drawings, files you received).
- `solidworks`: install folder, only if it is not found in the registry.
- `dialogs`: `"auto"` (default) answers SOLIDWORKS modal dialogs that would block a call; `"off"` leaves them to you.
- `progress`: `"on"` (default) shows the progress window; `"off"` hides it (`sw_progress` is still accepted, and the task report is still written).
- `feedback_url`: where the window's feedback link points (default: a new issue on this repository).

**One configuration per project:** set `JEANNOT_CONFIG` to the project's own config file in its MCP registration; it is read
before the shared one (relative paths in it resolve next to it). In a project's `.mcp.json`:
```json
{ "mcpServers": { "jeannot": { "command": "C:\\Tools\\jeannot-mcp\\bin\\jeannot.exe",
    "env": { "JEANNOT_CONFIG": "C:\\Users\\me\\Documents\\course\\jeannot.config.json" } } } }
```

### Register with your MCP client
**Claude Code** — for all your projects (`--scope user`) or only the current one (`--scope project`, writes `.mcp.json`):
```powershell
claude mcp add jeannot --scope user -- "C:\Tools\jeannot-mcp\bin\jeannot.exe"
```
**Claude Desktop** — edit `%APPDATA%\Claude\claude_desktop_config.json` (Settings → Developer → Edit Config) and restart it:
```json
{ "mcpServers": { "jeannot": { "command": "C:\\Tools\\jeannot-mcp\\bin\\jeannot.exe", "args": [] } } }
```
**Other clients** (Cursor, VS Code, Codex…): any MCP client that runs stdio servers; the command is the path to `jeannot.exe`, no arguments.

### Quick start
1. Open SOLIDWORKS (Jeannot also starts it if it is closed).
2. In your client ask: *"Use jeannot: show sw_status"*. You should see the SOLIDWORKS version and the open documents.
3. Then ask for real work, e.g. *"Model a 80 × 50 × 12 mm plate with a centered Ø20 hole, fully defined, and show me an iso view."*

### Tell your agent how to work (CLAUDE.md / AGENTS.md)
The server already sends its own short instructions. For better results, paste the block from
[docs/agent-instructions.md](docs/agent-instructions.md) into the instruction file of the project where you use Jeannot:
`CLAUDE.md` for Claude Code, `AGENTS.md` for agents that read that file (Codex, Cursor and others).

### Update / uninstall
- Update: download the new zip (or `git pull` + `build.ps1`) and restart your client. Close the client first if the exe is in use.
- Uninstall: remove the server from your client (`claude mcp remove jeannot`), delete the jeannot-mcp folder and
  `%LOCALAPPDATA%\jeannot\` (index and your learned recipes; keep `recipes\` if you want them).

## How the agent works with it
The server sends a short instruction with the **learning loop**: search the docs (ui → api → tutorial → recipe) → reflect/inspect for
exact signatures and live values → act → `sw_check` + `sw_view` → `sw_learn`. The full usage guide is the resource
`jeannot://guide` (also `knowledge/guides/usage.md`). Prompts are included for common workflows: `model-part`, `production-drawing`,
`learn-action`, `review-model`.

Example calls:
```jsonc
// a fully defined plate with a centered bore, in one call
sw_sketch {"plane":"front","units":"mm","entities":[{"id":"r","crect":[0,0,40,25]},{"id":"h","circle":[0,0,10]}],
           "relations":[["coincident","r.center","origin"],["coincident","h.center","origin"]],
           "dims":[{"of":["r.0"],"value":80,"name":"Length"},{"of":["r.1"],"value":50,"name":"Width"},{"of":["h"],"value":20,"name":"Bore"}],"name":"Profile"}
// extrude it: only the arguments that matter, units and enum names allowed
sw_call {"target":"doc/FeatureManager","method":"FeatureExtrusion3","select":[{"name":"Profile"}],
         "args":{"Sd":true,"T1":"swEndCondBlind","D1":"12mm","Merge":true,"UseFeatScope":true,"UseAutoSelect":true}}
// learn something new
sw_docs_search {"query":"hole wizard counterbore","scope":"api"}
sw_api_reflect {"name":"IFeatureManager.HoleWizard5"}
```

## Knowledge
- `knowledge/guides/`: modeling and design intent, sheet metal, weldments, assemblies, drafting standards (ISO / ASME / IRAM),
  simulation basics, DFM checklist. Every rule cites its source.
- `knowledge/recipes/`: API procedures verified on a real installation (status line says on which version).
- Your own recipes from `sw_learn` go to `%LOCALAPPDATA%\jeannot\recipes\`. Good ones are welcome as pull requests.

## Safety
`sw_run`, `sw_call` and `sw_command` have the full power of the SOLIDWORKS API; the agent can change or close documents. Saving and
exporting are limited to the workspace, read-only folders are enforced on open and save, and `sw_file close` never saves.
Modal dialogs that would block a call are answered by a fixed, conservative policy and reported in the result: "save all"
only when every open document is saved inside the workspace and none is read-only, otherwise Cancel (see `jeannot://guide`).
Keep backups of anything important and review what the agent proposes.

## Tests
```powershell
powershell -ExecutionPolicy Bypass -File tests\protocol.ps1      # protocol + docs, no SOLIDWORKS needed
powershell -ExecutionPolicy Bypass -File tests\integration.ps1   # drives SOLIDWORKS: replays examples\*.jsonl, closes the parts without saving
powershell -ExecutionPolicy Bypass -File tests\progress.ps1      # progress window: presses Stop / Teach / Done via UI Automation, no SOLIDWORKS needed
```

Any tool also runs from the command line, which helps when writing scripts or debugging:
```powershell
bin\jeannot.exe --tool sw_status
bin\jeannot.exe --tool sw_sketch "@args.json"   # JSON arguments from a file (avoids Windows quoting)
bin\jeannot.exe --run script.cs
```

## Troubleshooting
| Symptom | Fix |
|---|---|
| "SOLIDWORKS not found" | Set `"solidworks": "C:\\Program Files\\SOLIDWORKS Corp\\SOLIDWORKS"` in the config. |
| Docs search says the index is building | Wait or run `bin\jeannot.exe --index` once; guides and recipes work meanwhile. |
| An add-in API returns nothing (Simulation, Flow, Routing…) | It is probably installed but off: `sw_addin` lists them, `sw_addin {"load":"Simulation"}` turns one on. |
| The exe cannot be replaced when updating | Your MCP client is running it: rename the running `jeannot.exe` (e.g. to `jeannot-old.exe.old`), copy the new one, then reload the client. |
| Screenshots are blank | SOLIDWORKS must not be minimized. |
| You do not want the progress window | Set `"progress": "off"` in the config. Its × (or right-click > hide) hides it until the next task; minimize it from its taskbar button. |
| A call returns with a `[dialog] … pressed "Cancelar"` line | SOLIDWORKS asked something (e.g. save all documents) that was not safe to accept: save the documents inside the workspace and retry. |
| Errors with another SOLIDWORKS version | Build from source (Option B) against your installation and open an issue with the output. |

## Limitations
- Windows only (SOLIDWORKS is Windows-only). Tested on SOLIDWORKS 2026 (Spanish UI); other versions should work where the API is the same.
- The journal (`sw_journal`) is written by SOLIDWORKS in blocks; when it lags, record a macro and read it with `macro=`.
- Excel-based design tables depend on a working Excel; per-configuration values work without it.
- A few things have no API: e.g. a DimXpert datum on a cylinder attached to its size dimension (leader "Dimension").
  Jeannot asks the user to do it once by hand (Teach); unanswered, it goes to the report's list of manual corrections.

## Contributing
Issues and pull requests are welcome, especially verified recipes: see [CONTRIBUTING.md](CONTRIBUTING.md).

## License
MIT. SOLIDWORKS is a registered trademark of Dassault Systèmes SolidWorks Corporation; this project is not affiliated with or endorsed by Dassault Systèmes.
