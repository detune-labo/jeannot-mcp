# Drafting: assembly drawings, parts list and balloons
Keywords / ES: plano de conjunto, plano de ensamble, despiece, lista de materiales, lista de piezas, globos, marcas de posición, vista explosionada, piezas normalizadas, designación.
Part of the drafting set (guide/drafting-standards). Jeannot: `sw_drawing` (views, `section` with `exclude=` and
`fasteners`, `bom`, `balloons`; guide/usage 1f); recipe/drawing-section-scope, recipe/assembly-section-hatch, recipe/drawings.

## What an assembly drawing shows
- How the parts go together and where each one is: enough views, usually a main **section** through the axis of the
  mechanism (guide/drafting-views-sections: shafts, keys, fasteners and rolling elements not cut lengthwise; adjacent
  parts hatched differently).
- **Dimensions only for the assembly:** overall size, mounting and connection dimensions, travel, and the **fits at the
  interfaces** ("Ø20 H7/k6", guide/drafting-tolerances). Part details belong on the part drawings (despiece).
- Every part identified by an item number (balloon) that matches the parts list.
- Optional: exploded or isometric view to help reading, assembly or welding notes, tightening torques.

## Parts list (ISO 7573; ES: lista de materiales / lista de piezas) [S1]
- Columns: item, quantity, name/description, reference (drawing number, or the **standard designation** for standard
  parts), material; mass and remarks optional.
- Placed against the title block: above it, numbered from the bottom up (item 1 next to the title block); or in a
  separate list for big assemblies.
- Standard parts by designation, not by drawing: "Tornillo ISO 4762 M8×25 - 8.8", "Arandela ISO 7089 8", "Rodamiento 6005-2RS",
  "Chaveta DIN 6885 A 6×6×20". In SOLIDWORKS the BOM reads the custom properties (description, material, part number):
  fill them in the parts (recipe/material-properties, recipe/toolbox-parts-from-master).

## Item references, balloons (ISO 6433) [S2]
- Numbers in thin circles (or plain numbers), larger than the dimension text; leader ending in a dot inside the part
  outline, or an arrow on its edge; leaders do not cross and are not parallel to hatching.
- Balloons aligned in rows or columns around the view; each part numbered once (identical parts share the item number and
  the quantity says how many); a stack of fasteners may share one leader with stacked balloons.

## Sub-assemblies and drawing sets
One drawing per sub-assembly when the product has levels; the general assembly lists sub-assemblies as single items.
Number drawings so a part's drawing can be found from the list (reference column).

## ASME differences
Parts list per ASME Y14.34 (often at the top right or a separate sheet); "FIND NO." for item numbers; the rest is similar.

## Sources
- [S1] ISO 7573:2008 Technical product documentation — Parts lists: title and scope.
- [S2] ISO 6433:2012 Technical product documentation — Part references: title and scope.
- ASME Y14.34 Associated lists: title and scope.
