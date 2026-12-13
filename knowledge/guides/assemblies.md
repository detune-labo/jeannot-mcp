# Assemblies
Keywords / ES: ensamblaje, ensamble, conjunto, subensamblaje, relaciones de posición, componente fijo, componente base, interferencias.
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

## Exploded views and BOM
- Exploded view steps in assembly order; explode lines help the reader.
- BOM from the assembly drawing, balloons attached to components, item numbers consistent with the BOM.

## Sources
- Installed user help (scope=ui): "Mates", "Mate PropertyManager", "Interference Detection", "Exploded Views", "Bills of Materials".
- Installed official tutorials: Assembly Mates, Assembly Motion.
