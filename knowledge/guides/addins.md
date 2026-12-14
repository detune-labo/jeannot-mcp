# Add-ins: what each one does, how to reach it, what Jeannot covers
Keywords / ES: complementos, Simulation, Motion, Flow Simulation, Plastics, Routing, Toolbox, TolAnalyst, Design Checker, Costing, CAM, MBD, Inspection, licencia.
Add-ins are often installed but off: `sw_addin` lists them, `load=` turns one on for this session (never at start-up
unless the user asks). A missing one: ask for a screenshot of Tools > Add-Ins (Herramientas > Complementos) before
concluding it is not there (guide/usage 1). Licences differ: an add-in that loads may still refuse to work without its licence.
- `sw_addin` lists what is **registered** on the PC. The user sees add-ins in two places that do not match: Tools > Add-Ins
  (Herramientas > Complementos) may list only a few (on one PC: FeatureWorks, MBD, Motion, Routing, Simulation, Toolbox,
  Utilities, 3DCloudByMe), while the CommandManager tab "SOLIDWORKS Add-Ins" (Complementos de SOLIDWORKS) also toggles
  CircuitWorks, Visualize, ScanTo3D, TolAnalyst, Flow Simulation, Plastics and Inspection. An add-in missing from the dialog
  is not necessarily unavailable: check that tab, or just `load` it and see what it answers, before saying it is not there.
- Some add-ins are invisible to Jeannot: **3DCloudByMe Plug-in** (3DEXPERIENCE) leaves nothing in the registry. Ask the
  user (screenshot of the dialog) when one is expected but missing.

| Add-in | Use | How the API reaches it | In Jeannot |
|---|---|---|---|
| Simulation | stress, frequency, buckling, thermal | `Sw.AddIn(swApp, "Simulation")` → `CwAddincallback.CosmosWorks` → `ActiveDoc` → `StudyManager` | guide/simulation-basics, recipe/simulation-static |
| Motion | motion studies, forces, motors | `doc.Extension.GetMotionStudyManager()` (interop swmotionstudy); the add-in has no object | load only |
| Flow Simulation | fluid flow and heat transfer | its own API (installed help, scope=api): search before use | load only |
| Plastics | injection molding | its own API, if any: search before use | load only |
| Routing | pipes, tubes, electrical cables and conduit | `AssemblyDoc.GetRouteManager()`, `doc.Extension.GetRoutingComponentManager()` | recipe/routing-conduit-api-limits (route properties not reachable by API) |
| Toolbox | standard parts | no insertion API; masters + size tables | `sw_toolbox`, recipe/toolbox-parts-from-master |
| TolAnalyst | tolerance stack-up of assemblies | add-in object; studies mostly by UI | guide/tolanalyst |
| DimXpert / MBD | tolerancing in the model, 3D PDF | `doc.Extension.DimXpertManager[...]`; MBD is built in (load "MBD") | `sw_dimxpert`, guide/drafting-tolerances |
| Design Checker | checks drawings and models against a standards file | ProgID `SWDesignChecker.SWDesignCheck` | load only |
| Costing | manufacturing cost estimate | `doc.Extension.GetCostingManager()` | load only |
| CAM | toolpaths (CAMWorks based) | its own API | load only |
| Inspection | balloons and inspection reports | its own API | load only |
| FeatureWorks | recognizes features on imported bodies | ProgID `FeatureWorks.FeatureWorksApp` | load only (guide/file-exchange) |
| ScanTo3D, Autotrace, CircuitWorks, Visualize, Composer | scan meshes, trace images, ECAD exchange, rendering, technical illustration | own UIs | not covered |

"Load only" means Jeannot can switch it on and an agent can reach its API with `sw_api_reflect`, `sw_call` and `sw_run`;
there is no recipe or tool yet. Before using one: `sw_docs_search scope=ui` (what it does), `scope=api` and `scope=tutorial`,
then record what worked with `sw_learn` so it becomes a recipe.

## Sources
Installed help and API reflection on SOLIDWORKS 2026 (`sw_api_reflect`: `IModelDocExtension.GetMotionStudyManager`,
`GetCostingManager`, `GetRoutingComponentManager`, `IAssemblyDoc.GetRouteManager`); registry of this installation for the
add-in list.
