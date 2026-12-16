# Knowledge and tool coverage (for maintainers)
What Jeannot covers, topic by topic, and what is missing. Goal: any agent can use SOLIDWORKS and its add-ins professionally
and without errors, so each topic needs criteria (a guide), verified procedures (recipes), a tool where the API allows it,
tests, and a bench exercise that an agent solves from scratch at each release.
Agents start at guide/index; this file is not served to them. Update it with every change to `knowledge/` or to a tool.

Legend: ✔ covered · ◐ partial · ✘ missing. Tests: `I` = tests/integration.ps1 (needs SOLIDWORKS), `P` = tests/protocol.ps1.

## Communication (tools and workflow)
| Topic | Status | Where | Gaps |
|---|---|---|---|
| Learning loop: help, API, reflection, recipes | ✔ | guide/usage 1; sw_docs_*, sw_api_reflect, sw_inspect, sw_learn; P | `sw_docs_toc`, `sw_inspect` without tests |
| Teaching by hand, journal, selection | ✔ | guide/usage 1b; sw_progress teach=, sw_journal, sw_selection | sw_journal, sw_selection without tests |
| Progress window, Stop, dialogs | ✔ | guide/usage 1b; sw_progress; tests/progress.ps1 | |
| Files, workspace, read-only, versions | ✔ | sw_file (I), JEANNOT_CONFIG | |
| Checks: errors, definition, interferences, annotations | ✔ | sw_check (I) | |
| Add-ins | ◐ | sw_addin (I) | MBD, Motion, 3DCloudByMe not listed |

## Knowledge (criteria and procedures)
| Topic | Guide | Recipes | Tool | Bench exercise | Status / gaps |
|---|---|---|---|---|---|
| Part modeling, design intent | modeling | sketch-fully-defined, extrude-cut-mirror, hole-wizard, configurations, material-properties, api-basics | sw_sketch, sw_feature, sw_call (I) | flange | ◐ surfaces and multibody techniques not covered |
| Reading drawings, images, PDF | reading-drawings | drawing-reading | sw_image (I) | flange from an image | ◐ no exercise from a photo, a hand sketch or a third-angle / inch drawing |
| Drafting: standards map, sheets, title block, lines, scales | drafting-standards, drafting-sheets | drawings, iram-title-block | sw_drawing (I) | flange, shaft-pulley | ✔ (IRAM margins and folding: follow the template) |
| Views, sections and cuts | drafting-views-sections | drawing-section-scope, assembly-section-hatch | sw_drawing section (I) | shaft-pulley | ◐ ribs, half and local sections not automated |
| Dimensioning | drafting-dimensioning | dimxpert-drawing-frames-iram | sw_drawing (I) | flange | ◐ worked examples (functional dimensioning of a turned part) missing |
| Tolerances, fits, GD&T | drafting-tolerances | dimxpert-* (5) | sw_dimxpert (I) | flange | ◐ GD&T in depth (datum systems, profile, composite frames, worked examples) for a later `tolerancing` guide; decimal comma on imported frames |
| Tolerance stack-up | tolanalyst | | sw_addin | | ◐ |
| Threads, surface texture, edges, welds | drafting-threads-finishes-welds | | sw_call (cosmetic thread) | flange (thread) | ◐ no tool for surface texture or weld symbols; weld symbols untested |
| Assembly drawings, BOM, balloons | drafting-assemblies | drawing-section-scope, assembly-section-hatch, drawings | sw_drawing (I) | shaft-pulley | ✔ |
| Assemblies | assemblies | assembly-mates, toolbox-parts-from-master | sw_mate, sw_toolbox (I) | shaft-pulley | ◐ no recipe for component patterns, flexible sub-assemblies or limit mates |
| Sheet metal | sheet-metal | sheet-metal | sw_feature | | ◐ no bench exercise |
| Weldments | weldments | | | | ◐ no recipe, no exercise |
| Manufacturing (DFM) | dfm-checklist | | | | ◐ machining, casting, plastics, 3D printing criteria |
| Simulation | simulation-basics | simulation-static | sw_addin | | ◐ no tool, no exercise |
| Routing (conduit, pipe, electrical) | | routing-conduit-api-limits, conduit-3d-sketch-sweep | | house electrical installation (paused) | ✘ guide, tools; house electrical installation criteria |
| Localized UI | localized-ui | | selection by geometry | | ✔ |
| File exchange (STEP, DXF, IGES, versions) | file-exchange | | sw_file (I) | | ◐ no recipe for export options (STL resolution, DXF of a flat pattern) |
| Materials | materials | material-properties | sw_call | flange (SAE 1020) | ◐ no tool to create a custom material |
| Other add-ins: Motion, MBD, Design Checker, Costing, CAM, Flow, Plastics, PDM | | | | | ✘ |

## Bench exercises
Original statements in `exercises/` (no SOLIDWORKS files, no third-party drawings), solved from scratch by a new agent at each
release: 01 turned flange, 02 bracket from an incomplete spec, 03 shaft assembly, 04 sheet-metal bracket. Not yet run.
Kept outside the repo (third-party material, used only locally):
- Flange with threaded hub: part from an image, DimXpert, IRAM drawing with section.
- Shaft-pulley assembly: Toolbox parts, mates, assembly drawing with section and BOM.
- House electrical installation (Routing): paused until the Routing stage.

## Automatic checks of the knowledge base (tests/protocol.ps1)
Every guide and recipe named in guide/index; every `guide/NAME` and `recipe/NAME` reference resolves; every file has a
`Keywords / ES:` line; no file starts with a byte order mark (it would end up in the resource titles). Spanish searches:
accents folded, one word missing still finds the recipe, no match says so.
Not checked yet: sources cited in every guide; Spanish words with another ending ("desplegado" does not find "desplegar").
