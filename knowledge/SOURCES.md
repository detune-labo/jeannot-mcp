# Sources

The guides and recipes are original text. Facts taken from elsewhere are cited at the end of each guide; this file is the overview.
Accessed: December 2026. Tested against: SOLIDWORKS 2026 (34.0), Spanish UI.

## Installed documentation (not redistributed)
`jeannot --index` decompiles the help files of the user's own SOLIDWORKS installation into `%LOCALAPPDATA%\jeannot\docs`:
- `<install>\api\*.chm`: API help for every module (core, constants, commands, Simulation, Routing, Motion, PDM, Document Manager, DimXpert…).
- `<install>\lang\english\sldworks.chm`: the user help (commands and PropertyManager options).
- `<install>\lang\english\*.chm`: the official tutorials.

Recipes cite the help pages they were checked against by title, e.g. "Create Base Flange Feature Example (C#)". Search for those titles with `sw_docs_search`.
Recipes marked *verified* were run on SOLIDWORKS through this server.

## Standards (summarized, not reproduced)
Only titles, scopes and widely published conventions are used. Buy the standards for the normative text.
- ISO, IRAM and ASME drawing standards (titles, scopes and widely taught conventions): the map is in `guides/drafting-standards.md`,
  each `guides/drafting-*.md` lists the standards it summarizes under `## Sources`.
- IRAM drawing standards (4501, 4502, 4504, 4505, 4507, 4508, 4509, 4513), via public university course material (UTN FRH, UNSJ).

## Public web pages
| Guide | Source |
|---|---|
| modeling | SOLIDWORKS Help "Creating Fully Defined Sketches", "Design Intent"; "Introducing SOLIDWORKS" (official PDF) |
| sheet-metal, dfm-checklist | The Fabricator (bend relief, holes near bends, minimum flange); Protolabs sheet metal guidelines; University of Florida EML2322L |
| weldments | SOLIDWORKS Help "Profiles and Cut Lists", "Weldment Cut List Tables" |
| assemblies, simulation-basics | Installed user help and tutorials only |

Each guide lists the full URLs under its own `## Sources` heading.
