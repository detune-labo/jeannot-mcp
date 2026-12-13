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
| Part modeling, design intent | modeling | sketch-fully-defined, extrude-cut-mirror, configurations, material-properties, api-basics | sw_sketch, sw_feature, sw_call (I) | flange | ◐ guide short: feature choice per shape (revolve, shell, loft, sweep), equations, references; materials |
| Reading drawings, images, PDF | (in drafting-standards) | drawing-reading | sw_image (I) | flange from an image | ◐ guide `reading-drawings` missing (photos, sketches by hand, PDF vector) |
| Drafting: views, lines, scales, title block | drafting-standards | drawings, iram-title-block | sw_drawing (I) | flange, shaft-pulley | ◐ split into drafting-* guides: formats and title block, views and sections, dimensioning, threads, surface finish and welding symbols, assembly drawings |
| Sections and cuts | drafting-standards | drawing-section-scope, assembly-section-hatch | sw_drawing section (I) | shaft-pulley | ◐ ribs, half and local sections not automated |
| Dimensioning | drafting-standards | dimxpert-drawing-frames-iram | sw_drawing (I) | flange | ◐ no hidden-edge dimensions check per view type in every case; chains, functional dimensioning examples |
| Tolerances, fits, GD&T | drafting-standards (short) | dimxpert-* (5) | sw_dimxpert (I) | flange | ◐ guide `tolerancing` missing (ISO 286 fits, ISO 1101 / ASME Y14.5 differences, datum systems); decimal comma on imported frames |
| Tolerance stack-up | tolanalyst | | sw_addin | | ◐ |
| Assemblies | assemblies | assembly-mates, toolbox-parts-from-master | sw_mate, sw_toolbox (I) | shaft-pulley | ◐ top-down, sub-assemblies, patterns of components, motion limits |
| Sheet metal | sheet-metal | sheet-metal | sw_feature | | ◐ no bench exercise |
| Weldments | weldments | | | | ◐ no recipe, no exercise |
| Manufacturing (DFM) | dfm-checklist | | | | ◐ machining, casting, plastics, 3D printing criteria |
| Simulation | simulation-basics | simulation-static | sw_addin | | ◐ no tool, no exercise |
| Routing (conduit, pipe, electrical) | | routing-conduit-api-limits, conduit-3d-sketch-sweep | | house electrical installation (paused) | ✘ guide, tools; house electrical installation criteria |
| Localized UI | localized-ui | | selection by geometry | | ✔ |
| File exchange (STEP, DXF, IGES, versions) | | | sw_file | | ✘ guide |
| Materials | | material-properties | | | ✘ guide (choice, designation by standard) |
| Other add-ins: Motion, MBD, Design Checker, Costing, CAM, Flow, Plastics, PDM | | | | | ✘ |

## Bench exercises
Kept outside the repo for now (they use SOLIDWORKS files). Planned: exercise statements in the repo, without `.SLD*` files,
solved from scratch by a new agent at each release.
- Flange with threaded hub: part from an image, DimXpert, IRAM drawing with section.
- Shaft-pulley assembly: Toolbox parts, mates, assembly drawing with section and BOM.
- House electrical installation (Routing): paused until the Routing stage.

## Automatic checks of the knowledge base (tests/protocol.ps1)
Every guide and recipe named in guide/index; every `guide/NAME` and `recipe/NAME` reference resolves; every file has a
`Keywords / ES:` line; no file starts with a byte order mark (it would end up in the resource titles). Spanish searches:
accents folded, one word missing still finds the recipe, no match says so.
Not checked yet: sources cited in every guide; Spanish words with another ending ("desplegado" does not find "desplegar").
