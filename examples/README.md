# Examples
Each `.jsonl` file is a sequence of tool calls (one per line) as an agent would make them; `tests\integration.ps1` replays them.
Feature names in `sw_feature modify` follow the UI language (`Boss-Extrude1` in English, `Saliente-Extruir1` in Spanish):
the integration test finds the real name with `sw_tree`.
- `plate-with-bore.jsonl` — fully defined sketch, extrusion through `sw_call`, depth change through `sw_feature modify`.
- `sheet-metal-channel.jsonl` — open-profile base flange through `sw_feature` and the unfold check.
- `simulation-cantilever.cs` — static study through the Simulation API (add-in loaded with `Sw.AddIn`), checked against beam theory.
