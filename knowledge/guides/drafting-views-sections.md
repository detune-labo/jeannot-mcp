# Drafting: views, hidden edges and sections
Keywords / ES: vistas, proyección, primer diedro, método E, vista principal, aristas ocultas, vista de detalle, vista auxiliar, vista parcial, vista interrumpida, corte, sección, rayado.
Part of the drafting set (guide/drafting-standards). Jeannot: `sw_drawing` (guide/usage 1f) places views, applies hidden
edges by view type and makes sections; recipe/drawings and recipe/drawing-section-scope for the API underneath.

## Projection method [S1][S2][S6]
- ISO allows first angle (method E, European) and third angle (method A, American); ISO/IRAM default is **first angle**,
  ASME Y14.3 default is **third angle**. The projection symbol goes in the title block; never mix methods on one drawing.
- First angle: the view seen from the left is placed on the **right** of the front view, the view from above **below** it.
  Third angle: the other way round. In SOLIDWORKS: Document Properties > Drafting Standard, and the sheet's
  "Type of projection" (Tipo de proyección: Primer ángulo).
- A view placed elsewhere than its projected position is a view by reference arrow (arrow + letter on the parent view,
  "A" above the moved view).

## Choosing views
- **Main (front) view:** the most descriptive one, with the part in its functional, machining or mounting position
  (turned parts with the axis horizontal). Then the **minimum number of views** that defines the part: one view with Ø
  and thickness notes may be enough for turned or flat parts.
- **Hidden edges (ES: aristas ocultas).** IRAM practice (as taught and expected in Argentina): the standard orthographic
  views show hidden edges as dashed narrow lines; **sections and axonometric views (isometric, dimetric, trimetric) never
  show them**. ISO 128 and ASME Y14.3 let hidden lines be left out where they add nothing: follow the standard the drawing
  is made to, and be consistent on the sheet.
- **Choosing between opposite views** (left/right side, top/bottom): the one with fewer hidden edges. The same rule picks
  the view on which a cutting line is drawn.
- **Internal shapes go in a section, not in hidden lines**: a feature that needs dimensions and is hidden in every view is
  the reason to make a section (guide/drafting-dimensioning: never dimension what is not visible).
- An isometric view helps reading but carries no dimensions in a production drawing (IRAM teaching practice).

## Other views [S2]
- **Detail view (vista de detalle):** a thin circle and a capital letter on the parent view; the enlarged view labelled
  "A (5:1)" (letter and scale). Use it for small features (grooves, undercuts, small radii) rather than crowding the view.
- **Auxiliary view (vista auxiliar):** looks square onto an inclined face; arrow and letter on the parent view; often partial
  (only the inclined face).
- **Partial and local views:** only what is needed, bounded by a freehand or zigzag narrow line, or (local view of a
  feature) drawn in third angle near it and joined by a centre line, as ISO 128-3 allows.
- **Broken view (vista interrumpida):** long constant sections shortened with break lines; dimensions keep the true length.
- **Symmetric parts:** half or quarter view, the symmetry axis marked at its ends by two short thin parallel lines.
- **Conventions:** flats on a round shaft marked by thin diagonal lines; adjacent parts and extreme positions by long-dash
  double-dotted narrow lines (ISO 05.1); small intersections may be simplified.

## Sections and cuts (ISO 128-44 / 128-50, now ISO 128-3:2022; IRAM 4507 cortes, 4509 rayados) [S2][S7][S8]
Keywords / ES: corte, sección, rayado, plano de corte, alcance de sección, medio corte, corte parcial, no se cortan.
- **Names.** IRAM 4507: a *corte* is the view of what is left after cutting; a *sección* is only the figure on the cutting
  plane. The view is labelled **"CORTE A-A"** (a Spanish SOLIDWORKS writes "SECCIÓN A-A": Jeannot's `section` sets the
  drawing's label name to CORTE). Every section carries its name wherever it lies on the sheet.
- **Cutting line.** Long-dash dotted narrow line (ISO 04.1, IRAM 4502 type G) with **wide ends**, arrows at the ends giving the
  direction of sight, capital letters at the ends in reading position. On a symmetric part cut on its axis, the ends alone
  (wide stroke, arrow, letter) are enough. Stepped cut: a letter at every bend, alphabetical, last = first (C-D-E-C); the
  section does not show the bends. A cut on an obvious plane of symmetry may go without designation.
- **Placement.** Like any view: first angle (ISO-E) puts the section on the side the arrows **point to**; third angle the other
  side. It may go elsewhere on the sheet if space requires, always named.
- **No hidden edges in a section, ever.** Half sections (half view, half section, for symmetric/turned parts) omit them too,
  unless they are needed to dimension.
- **Not cut lengthwise** (drawn whole even when the plane runs through them): fasteners (bolts, screws, nuts, washers, rivets,
  pins, keys), rolling elements of bearings, solid shafts, spokes and arms of wheels, ribs, webs and fins when the plane is parallel to their larger face.
  Cut across (plane at right angles to the axis) they are hatched. In SOLIDWORKS: **section scope** — in assemblies exclude
  components (and fasteners: Toolbox or custom property `IsFastener=1`); in parts exclude rib features.
- **Hatching (IRAM 4509 / ISO 128-50).** Thin continuous lines (IRAM type B), equally spaced, at 45° to the main axis or outline;
  adjacent parts with different direction or spacing, never meeting in arrows; very thin areas solid black; very large areas
  hatched along the outline only. The same part keeps the same hatching in every section. Pattern by material (metals: plain
  lines; ISO 128-50 has the others). **Rolling elements (balls, rollers, needles) are not hatched**; the bearing rings are.
- **Other cuts.** Regularly spaced features of a turned part (holes on a pitch circle) may be rotated into the cutting plane
  without saying so. Local (partial) cut bounded by a freehand break line. Revolved and removed sections; removed ones near the
  view joined by a 04.1 line. Successive sections may leave out what lies behind the plane.
- Jeannot: `sw_drawing section` applies the label, the arrow side and the section scope (`exclude=`, `fasteners`), and auto
  hatching for assemblies; ribs and half or local sections are not automated yet.

## ASME differences (Y14.3)
Third angle by default; "SECTION A-A" labels; same conventions for parts not cut lengthwise; hatching by material symbols
is optional (general-purpose hatching is common).

## Sources
- [S1] ISO 128-30:2001 basic conventions for views: https://www.iso.org/obp/ui/#iso:std:iso:128:-30:ed-1:en
- [S2] ISO 128-3:2022 views, sections and cuts (follows ISO 5456-2): https://www.iso.org/standard/83356.html
- [S6] UTN FRH, normas IRAM de dibujo (4501 método, 4502 líneas): https://frh.cvg.utn.edu.ar/mod/resource/view.php?id=73286
- [S7] ISO 128-44:2001 sections on mechanical engineering drawings (published as IS 10714-44:2006): §4 general (ribs, fasteners,
  shafts and spokes not cut lengthwise), §5 cutting planes, §6 removed sections, §8 successive sections
- [S8] UNSJ, Unidad VII "Cortes y secciones" (IRAM 4507, 4509, 4502): https://sistemasycad.fi.unsj.edu.ar/wp-content/uploads/07-Unidad-VII-CORTES.pdf
- ASME Y14.3-2012 Orthographic and pictorial views (title and scope only).
