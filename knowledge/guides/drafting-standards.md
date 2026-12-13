# Drafting standards: production drawings
Commands: `sw_docs_search "model view" scope=ui`, tutorial `tutorial/otadvanceddrawings`. Standards are paywalled: this is a summary;
check the edition your organization uses. Notas para Argentina: las normas IRAM 45xx siguen en general a ISO.

## Projection method
- ISO first angle (European, method E) is the ISO default; third angle (method A) is the US/ASME default. Show the projection symbol
  in the title block [S1][S2]. IRAM 4501 uses ISO method E (first angle) [S6].

## Views, lines, scales, sheets
- Minimum number of views that defines the part; main view = most descriptive, in functional/machining position. Sections instead of
  hidden lines for internal shapes [S2][S3].
- **Hidden edges (ES: aristas ocultas).** IRAM practice (as taught and expected in Argentina): the standard orthographic views
  (front, top, sides) show hidden edges as dashed narrow lines; **sections and axonometric views (isometric, dimetric,
  trimetric) never show them**. ISO 128 and ASME Y14.3 let hidden lines be left out where they add nothing: follow the
  standard the drawing is made to, and be consistent on the sheet.
- **Choosing between opposite views** (left/right side, top/bottom): use the one with fewer hidden edges. The same rule picks
  the view on which a cutting line is drawn.
- **Never dimension a feature where it is not visible** (no dimensions to hidden edges). An internal feature that needs
  dimensions (bore, recess, groove, internal thread) is the reason to make a section: dimension it there.
- Line types and widths per ISO 128 (IRAM 4502): continuous wide = visible edges; continuous narrow = dimension/projection/hatching;
  dashed narrow = hidden; long-dash dotted narrow = center lines/axes [S2][S6].
- Preferred scales 1:1, 1:2, 1:5, 1:10… and 2:1, 5:1… (ISO 5455; IRAM 4505) [S6]. Sheet sizes A-series (ISO 5457; IRAM 4504).
- Title block (ISO 7200; IRAM 4508): part name, number, material, scale, projection, author, date, revision, general tolerance.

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

## Dimensioning (ISO 129-1:2018; IRAM 4513; ASME Y14.5 in the US) [S3]
- Every feature dimensioned once, no redundant (closed) chains; dimension functional features from their datum/functional references.
- Dimension in the view where the shape is most clearly seen; avoid dimensioning to hidden lines.
- Diameters with Ø, radii with R, threads with their designation (M10×1.5), holes by callout (Hole Wizard carries it).
- Prefer importing model dimensions (they are associative) and arranging them; add reference dimensions in parentheses only when useful.

## Tolerances and surface texture
- General tolerances: one note in the title block, e.g. "ISO 2768-m" (classes f, m, c, v) for linear/angular dimensions without an
  individual tolerance [S4]. A new ISO 2768 edition (2026) replaces the 1989 part 1: check which one your shop uses.
- Fits: ISO 286 (e.g. Ø20 H7/g6). Geometrical tolerances: ISO 1101 / ASME Y14.5 — datums on functional features.
- Surface texture symbols: ISO 1302, being replaced by ISO 21920-1 — verify the edition required.

## DimXpert / MBD (tolerancing in the 3D model)
- Insert the datums yourself first, in the order the function needs (A primary face, B/C axes…); otherwise the auto scheme chooses them.
- Set the DimXpert default values (Document Properties > DimXpert) before running the auto scheme, so frames are born right instead of edited.
- Features controlled at maximum material (Ⓜ) must keep a size tolerance: removing it makes the frame dangle.
- Treat the auto scheme as a draft: delete what the function does not need and add what it misses (e.g. parallelism, basic dimensions of patterns).
- **A part's datums and frames come from its DimXpert and are imported into the drawing; never draw them on the sheet**: a
  drawn datum has no link to the part and does not follow a change. A drawing that has drawn ones: report it and move them
  to DimXpert (ES: datums desde DimXpert, no dibujados).
- If the drawing standard requires a decimal comma, imported DimXpert frames keep the point: report it as a known limitation.
- Verified API flow and traps: recipe/dimxpert-scheme-to-drawing, recipe/dimxpert-mmc-dangling.

## Before issuing (review checklist)
`sw_check` (no dangling annotations), every feature located and sized, tolerances where function needs them, material and treatment,
title block complete, scale and projection symbol, BOM and balloons for assemblies, PDF export.
- No dimension on a hidden edge; hidden edges shown or omitted by view type as above.
- **Check every datum, frame and crowded dimension zoomed in** (`sw_view region=[…]` on the drawing, or `sw_image` crop on the
  PDF), never from a whole-sheet picture: datum triangle on the extension line or edge (in line with the dimension line when
  the datum is an axis, ISO 5459), box outside, frame leaders on the right feature, nothing overlapping.

## Sources
- [S1] ISO 128-30:2001 basic conventions for views (annexes on first/third angle): https://www.iso.org/obp/ui/#iso:std:iso:128:-30:ed-1:en
- [S2] ISO 128-3:2022 views, sections and cuts (follows ISO 5456-2): https://www.iso.org/standard/83356.html
- [S3] ISO 129-1 (2004 withdrawn → 2018 + Amd 1:2020): https://www.iso.org/standard/29015.html
- [S4] ISO 2768-1:1989: https://www.iso.org/standard/7748.html · ISO 2768:2026: https://www.iso.org/standard/85741.html
- [S5] ISO/TC 10 Technical product documentation catalogue: https://www.iso.org/committee/45986/x/catalogue/
- [S6] UTN FRH, normas IRAM de dibujo (4501 método, 4502 líneas, 4504 formatos, 4505 escalas, 4508 rótulo): https://frh.cvg.utn.edu.ar/mod/resource/view.php?id=73286 ·
  UNSJ, acotación y escalas (IRAM 4513): https://sistemasycad.fi.unsj.edu.ar/wp-content/uploads/04-Unidad-IV-ACOTACIÓN-Y-ESCALAS.pdf
- [S7] ISO 128-44:2001 sections on mechanical engineering drawings (published as IS 10714-44:2006): §4 general (ribs, fasteners,
  shafts and spokes not cut lengthwise), §5 cutting planes, §6 removed sections, §8 successive sections
- [S8] UNSJ, Unidad VII "Cortes y secciones" (IRAM 4507, 4509, 4502): https://sistemasycad.fi.unsj.edu.ar/wp-content/uploads/07-Unidad-VII-CORTES.pdf
