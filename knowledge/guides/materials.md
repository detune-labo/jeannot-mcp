# Materials: choosing, designating and assigning them
Keywords / ES: material, acero SAE 1020, SAE 1045, SAE 4140, acero inoxidable AISI 304, aluminio 6061, latón, fundición gris, plásticos, designación de materiales, equivalencias, densidad, masa.
Assigning by API and custom properties: recipe/material-properties. Treatments and coatings on the drawing:
guide/drafting-threads-finishes-welds.

## Rule
The material comes from the user, the source drawing or the specification. **Never choose one silently**: if it is missing,
ask; if the work must go on, propose one with the reason and list it as an assumption (guide/usage 1g).

## Designation (ES: designación)
Write it as the standard the drawing uses and keep the same text in the part's material, the title block and the BOM.
| Family | Argentina / USA (SAE, AISI, AA) | EN / ISO (approximate equivalent) | Typical use |
|---|---|---|---|
| Low-carbon steel | SAE 1010, SAE 1020 | C10, C22 | general parts, welded, case hardening |
| Medium-carbon steel | SAE 1045 | C45 | shafts, gears, quenched and tempered |
| Alloy steel | SAE 4140 | 42CrMo4 | highly loaded shafts and bolts |
| Free-cutting steel | SAE 12L14, 1215 | 11SMnPb30, 11SMn30 | turned small parts |
| Stainless | AISI 304, AISI 316 | X5CrNi18-10 (1.4301), X5CrNiMo17-12-2 (1.4401) | food, corrosion |
| Aluminium | AA 6061-T6, 6063-T5, 7075-T6 | EN AW-6061, -6063, -7075 | machined parts, extrusions, light structures |
| Grey cast iron | ASTM A48 class 30 / 40 | EN-GJL-200 / EN-GJL-250 | housings, beds |
| Brass | C36000 | CuZn39Pb3 | turned fittings |
| Plastics | POM (acetal), PA6, PEEK, ABS, PLA | | bushings, gears, housings, 3D printing |
Equivalences are approximate (composition and properties differ by standard): use them to find a library material, not
to replace the one asked for.

## In SOLIDWORKS
- Library `SOLIDWORKS Materials`: AISI 1020, AISI 1045, AISI 4140, AISI 304 and 316, 6061-T6, grey cast iron, many
  plastics. SAE and AISI carbon steels with the same number are the same grade: "Acero SAE 1020" may use the library's
  "AISI 1020" for its properties, with the drawing text as the user wrote it (custom property or a custom material).
- A material missing from the library: a custom material in a user library with its density and, for simulation, its
  elastic properties from a datasheet; cite the source.
- Assign with `Sw.Material` or `sw_call SetMaterialPropertyName2`: English or localized name, checked after applying. The raw
  API ignores any name not in the UI language without an error (recipe/material-properties).

## Checks
- Mass plausible (`sw_measure`): density ≈ 7850 kg/m³ steel, 8000 stainless, 2700 aluminium, 7200 cast iron, 8500 brass,
  1100–1450 plastics. A mass ten times off means wrong units or no material.
- The title block and the BOM show the material (they read the part's properties): check them on the drawing.

## Sources
- SOLIDWORKS material library (installed help: "Materials"); common steel designations SAE J403 / AISI and EN 10083 / EN 10088:
  titles and scope; densities are typical handbook values.
