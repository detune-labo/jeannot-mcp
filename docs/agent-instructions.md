# Instructions for your agent (paste into CLAUDE.md or AGENTS.md)

Jeannot already sends a short instruction to the client when it connects. The block below makes the agent work better on a real
project: paste it into the instruction file of the project where you use Jeannot and adapt the paths.

- **Claude Code** reads `CLAUDE.md` (project folder, or `%USERPROFILE%\.claude\CLAUDE.md` for all projects).
- **Codex, Cursor and other agents** read `AGENTS.md` in the project folder.
- Use one file and point the other to it if you use several agents.

```markdown
## SOLIDWORKS through Jeannot (MCP server `jeannot`)
- Learn before acting: search the installed help and recipes first (`sw_docs_search`, scope ui → api → recipe),
  then get exact signatures with `sw_api_reflect` / live values with `sw_inspect`. Do not guess API arguments.
- Add-ins (Simulation, Flow, Routing, CAM…) may be installed but off: check `sw_addin` before saying something is unavailable.
- Sketches fully defined, with named dimensions and design intent; prefer `sw_sketch` / `sw_feature` over long scripts.
- After every step: `sw_check` (errors, under/over-defined sketches) and `sw_view` (look at the result). Measure with `sw_measure`.
- Files: save and export only inside the Jeannot workspace (<your workspace folder>). Files in <your read-only folders> are never modified.
- Never invent dimensions, tolerances or materials: ask, or mark the assumption in the summary.
- Drawings: follow <ISO / ASME / your company standard>; first-angle or third-angle projection: <choose>.
- When something new works, save it with `sw_learn` (purpose, tested code, traps).
- Long jobs: report them with `sw_progress` (task + total, then step + text, then done). If a call answers STOPPED, stop and ask.
  If you cannot find how to do something, ask me to show you with `sw_progress teach="…"`.
- UI language of SOLIDWORKS here: <English/Spanish/…> (feature and view names are localized; select by geometry or type, not by name).
```

Spanish summary / Resumen: copiá el bloque en el `CLAUDE.md` (Claude Code) o `AGENTS.md` (otros agentes) del proyecto donde uses
Jeannot y completá las rutas, la norma de dibujo y el idioma de SOLIDWORKS.
