# Design for manufacturing — quick checklist
Keywords / ES: fabricabilidad, diseño para fabricación, mecanizado, torneado, fresado, fundición, moldeo, chapa, costos, DFMXpress.
Use with `sw_measure`, `sw_check`, `sw_view` and, when licensed, the DFMXpress / Costing tools (`sw_docs_search dfmxpress scope=ui`).

## Machining
- Internal corners need a radius ≥ the tool radius; deep narrow pockets are expensive (depth ≲ 3–4× tool diameter is comfortable).
- Standard hole sizes and thread designations (Hole Wizard); blind threaded holes need extra depth beyond the thread.
- Tolerances only where the function needs them; everything else on the general tolerance.
- Datum features that can be fixtured and measured.

## Sheet metal
See guide/sheet-metal: flange length, hole-to-bend distance, consistent bend radius, flat pattern must unfold.

## Welding
- Access for the torch and for inspection; avoid welds in high-stress corners; fewer, simpler members; standard profiles.

## Plastics (molded)
- Uniform wall thickness, draft on all faces parallel to the pull direction, ribs thinner than the wall, generous radii.
  Check with Draft Analysis / Thickness Analysis (`sw_docs_search "draft analysis" scope=ui`).

## Assemblies
- Fewer parts and fastener types; self-locating features; clearances for assembly tools; interference check.

## Sources
- Installed user help: DFMXpress (ui/dfmxpress), Costing, Draft Analysis, Thickness Analysis.
- guide/sheet-metal sources for the sheet-metal values.
