# Assemblies
Keywords / ES: ensamblaje, ensamble, conjunto, subensamblaje, ascendente, descendente, matriz de componentes, subensamblaje flexible, relación de límite, relaciones de posición, componente fijo, componente base, interferencias.
Commands: `sw_docs_search mate scope=ui`; tutorials: `tutorial/otassemblymates`, `tutorial/otassemblymotion`; API: `IAssemblyDoc.AddComponent5`,
`IAssemblyDoc.CreateMate` + `CreateMateData` (`sw_api_reflect name=swMateType_e`).

## Practice
- **Fix one base component** (the frame/housing) and locate everything else with mates; `sw_check` warns when nothing is fixed.
- Mate with intent: use the planes/axes that represent function (shaft axis concentric to bore axis, mounting faces coincident),
  preferably reference planes of the parts, not temporary faces.
- Leave only the motion degrees of freedom that exist in reality; mechanical mates (gear, rack-and-pinion, cam, screw) couple motions.
- Subassemblies = how it is built/bought; they keep the top level light and the BOM meaningful.
- Run interference detection before releasing (`sw_check interference=true`); coincident faces are not interferences.
- Fasteners from Toolbox or a library, so the BOM has standard designations.

## Building it (ES: armado del ensamble)
- With Jeannot: `sw_mate` inserts components and mates them by geometry (guide/usage 1e2, recipe/assembly-mates);
  standard parts from `sw_toolbox` (guide/usage 1e, recipe/toolbox-parts-from-master), never modeled by hand.
- Bottom-up (parts first, then mated) is the default. Top-down (parts sketched in the context of the assembly) creates
  external references: use it only when a part's size really follows another, and lock or break the references when done.
- Components that repeat (bolts on a pitch circle) with a component pattern driven by the feature pattern of the part,
  not inserted and mated one by one.
- A subassembly that must move inside the top level is set to flexible.
- Check the state after mating: every component either fixed (only the base) or fully defined by mates, except the
  real degrees of freedom; `sw_mate` reports it.

## Checks before releasing
`sw_check` (mate errors, interferences grouped by pair) · `sw_mate action=list` (warns when more than one component is fixed) · clearances where parts must not
touch (interference detection with clearance, or `sw_measure` distance) · moving parts dragged through their range
(limit mates for the stops) · the BOM shows standard designations and materials.

## Exploded views and BOM
- Exploded view steps in assembly order; explode lines help the reader.
- BOM from the assembly drawing, balloons attached to components, item numbers consistent with the BOM.

## Sources
- Installed user help (scope=ui): "Mates", "Mate PropertyManager", "Interference Detection", "Exploded Views", "Bills of Materials".
- Installed official tutorials: Assembly Mates, Assembly Motion.
