# Knowledge map: what to read before each task
Read this first, then only the guides and recipes for the task at hand. Guides give the criteria (what a professional result
looks like); recipes give verified code and traps; guide/usage explains the tools. Open any of them with
`sw_docs_read id=guide/NAME` or `id=recipe/NAME`; `sw_docs_search scope=recipe` finds recipes by topic, also in Spanish.
Keywords / ES: mapa, índice, qué leer antes de cada tarea, por dónde empezar, guías, recetas, criterios.

## Always
- guide/usage: the learning loop (section 1) and the **working rules** (section 1g: tools first, no invented data,
  assumptions and shortcuts reported, verify before saying something does not exist).
- guide/localized-ui: when SOLIDWORKS runs in another language (names of features, planes and views are translated).
- Nothing below covers it? Follow the learning loop (guide/usage section 1), or the prompt `learn-action`, and save what
  worked with `sw_learn`.

## By task
| Task (ES) | Criteria (guides) | Verified procedures (recipes) | Main tools |
|---|---|---|---|
| Model a part (modelar una pieza) | guide/modeling, guide/materials | recipe/sketch-fully-defined, recipe/extrude-cut-mirror, recipe/hole-wizard, recipe/configurations, recipe/material-properties, recipe/api-basics | sw_sketch, sw_feature, sw_call, sw_check, sw_view, sw_measure |
| Model from a drawing, image or PDF (modelar desde un plano o imagen) | guide/reading-drawings, guide/modeling, guide/drafting-standards (conventions being read) | recipe/drawing-reading | sw_image (guide/usage 1c), then as above |
| Sheet metal (chapa) | guide/sheet-metal | recipe/sheet-metal | sw_feature, sw_check (unfolding) |
| Weldments, structural frames (soldaduras, estructuras) | guide/weldments | | sw_call, sw_run |
| Design for manufacturing review (fabricabilidad) | guide/dfm-checklist | | sw_check, sw_measure, sw_view |
| Assembly (ensamble) | guide/assemblies | recipe/assembly-mates, recipe/toolbox-parts-from-master | sw_mate (guide/usage 1e2), sw_toolbox (1e), sw_check (interferences) |
| Tolerancing in the model, GD&T, DimXpert (tolerancias geométricas) | guide/drafting-tolerances | recipe/dimxpert-scheme-entity-select, recipe/dimxpert-mmc-dangling, recipe/dimxpert-gtol-api-limits, recipe/dimxpert-datum-on-dimension | sw_dimxpert (guide/usage 1d) |
| Tolerance stack-up (cadena de tolerancias) | guide/tolanalyst | | sw_addin, sw_call |
| Production drawing of a part (plano de pieza) | guide/drafting-standards (start), guide/drafting-sheets, guide/drafting-views-sections, guide/drafting-dimensioning, guide/drafting-tolerances, guide/drafting-threads-finishes-welds | recipe/drawings, recipe/iram-title-block, recipe/dimxpert-scheme-to-drawing, recipe/dimxpert-drawing-frames-iram, recipe/dimxpert-datum-on-dimension | sw_drawing (guide/usage 1f), sw_file (PDF) |
| Assembly drawing, sections, BOM (plano de conjunto, corte, lista de materiales) | guide/drafting-standards (start), guide/drafting-assemblies, guide/drafting-views-sections | recipe/drawing-section-scope, recipe/assembly-section-hatch, recipe/drawings | sw_drawing (section, bom, balloons) |
| Any add-in: what it does, its API entry, what Jeannot covers (complementos) | guide/addins | | sw_addin, sw_api_reflect |
| Static analysis (simulación estática) | guide/simulation-basics | recipe/simulation-static | sw_addin, sw_call, sw_run |
| Conduits, cables, Routing (cañerías, conductos, cableado) | | recipe/routing-conduit-api-limits, recipe/conduit-3d-sketch-sweep | sw_addin, sw_run, sw_progress teach= |
| Export, import, send files (exportar, importar, versiones) | guide/file-exchange | | sw_file (save by extension, info) |
| Review a model or drawing (revisar) | guide/modeling, guide/drafting-standards (its review checklist), guide/dfm-checklist | | prompt `review-model`; sw_tree, sw_check, sw_view |

## Before handing over any deliverable
`sw_check` with no errors; every sketch fully defined (no Fixed relations); drawings reviewed zoomed in; files saved inside
the workspace; a short list of assumptions and shortcuts (guide/usage 1g).
