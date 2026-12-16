# Assemblies
Keywords / ES: tornillería, longitud de bulón, longitud de enrosque, agujero pasante ISO 273, número de pieza, nombres de archivo, ensamblaje, ensamble, conjunto, subensamblaje, ascendente, descendente, matriz de componentes, subensamblaje flexible, relación de límite, relaciones de posición, componente fijo, componente base, interferencias.
Commands: `sw_docs_search mate scope=ui`; tutorials: `tutorial/otassemblymates`, `tutorial/otassemblymotion`; API: `IAssemblyDoc.AddComponent5`,
`IAssemblyDoc.CreateMate` + `CreateMateData` (`sw_api_reflect name=swMateType_e`).

## Practice
- **Fix one base component** (the frame/housing), with its origin and planes on the assembly's (`sw_mate insert` does it for
  the first component), and locate everything else with mates; `sw_check` warns when nothing is fixed.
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

## Fasteners: check each joint (ES: tornillería, uniones abulonadas)
Typical mistakes in bolted joints, to check on every bolt, screw and nut before releasing. Values below are the usual
ones; when the design or the user gives others, those rule.
- **Clearance hole matches the bolt** (ISO 273, Hole Wizard "clearance" type, same size as the Toolbox bolt). Fine /
  medium / coarse: M6 6.4 / 6.6 / 7 · M8 8.4 / 9 / 10 · M10 10.5 / 11 / 12 · M12 13 / 13.5 / 14.5 · M16 17 / 17.5 / 18.5.
  A socket head cap screw sunk in the part needs the counterbore of that screw (Hole Wizard counterbore, same standard).
- **Bolt with nut: length.** L ≥ grip (thickness of the clamped parts) + washers + nut height + about 2 pitches, so that
  2–3 threads show past the nut; then take the next standard length the Toolbox offers. Too long is also a mistake.
- **Screw in a tapped hole: engagement.** Thread engaged at least about 1×d in steel, 1.25×d in cast iron, 2×d in
  aluminium. The screw tip must not reach the end of the thread (leave about 2 pitches); a blind tapped hole is drilled
  deeper than its thread (Hole Wizard adds it from the standard).
- **Washers** under the nut and under the head on soft materials (aluminium, plastics) and slotted holes.
- **How to check with Jeannot:** the Toolbox answer gives size and length; `sw_measure` the grip (distance between the
  clamped outer faces) and the engagement (from the tapped face to the screw tip); `sw_check interference=true`.
  Thread overlap of fasteners (Toolbox parts, or custom property `IsFastener` = 1) is expected: `sw_check` reports it
  apart as "fastener interferences"; every other pair is a real interference. A home-made screw needs `IsFastener` = 1.
- Report each joint in the final answer: designation, grip or engagement measured, and the rule it meets (or not).

## Names, numbers and order (ES: nombres, números de pieza)
- **File name = part name or part number** ("Eje_principal.SLDPRT", "SP-001.SLDPRT"): the BOM's part number column shows
  the document name by default (configuration option "Part number displayed when used in a BOM").
  Never leave "Pieza1"; component instances follow the file name (-1, -2) and are not renamed.
- **Custom properties in every part:** description (Descripción), material (recipe/material-properties), part number when
  the user has one, and the designation for standard parts. The BOM and the title block read them
  (guide/drafting-assemblies); a missing property is an empty cell.
- **Mates with names that say the intent** (`sw_mate name=`: "Eje concéntrico rodamiento", "Apoyo base"), at least the
  ones a reader must find; group them in folders by subassembly or function when there are many.
- **Subassemblies** as the product is built or bought (guide above); the tree reads top-down in assembly order.
- Configurations for variants of the assembly (with / without an option), not copies of the file.

## Checks before releasing
`sw_check` (mate errors, interferences grouped by pair) · every bolted joint checked (above) · files and properties named (above) · `sw_mate action=list` (warns when more than one component is fixed) · clearances where parts must not
touch (interference detection with clearance, or `sw_measure` distance) · moving parts dragged through their range
(limit mates for the stops) · the BOM shows standard designations and materials.

## Exploded views and BOM
- Exploded view steps in assembly order; explode lines help the reader.
- BOM from the assembly drawing, balloons attached to components, item numbers consistent with the BOM.

## Sources
- Installed user help (scope=ui): "Mates", "Mate PropertyManager", "Interference Detection", "Exploded Views", "Bills of Materials".
- Installed user help: "Interference Detection with Fasteners", "Bill of Materials - Part Number Column".
- ISO 273 (clearance holes for bolts and screws): fine / medium / coarse series. Engagement and protrusion values:
  usual design practice, not a standard requirement: the user's values rule.
- Installed official tutorials: Assembly Mates, Assembly Motion.
