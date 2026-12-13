# Drafting: sheets, title block, lines, lettering and scales
Keywords / ES: formato de hoja, formatos A4 A3, márgenes, recuadro, rótulo, cuadro de rotulación, tipos de línea, espesores de línea, letras, escritura normalizada, escalas, plegado.
Part of the drafting set (guide/drafting-standards). Jeannot: recipe/iram-title-block fills the title block from custom
properties; `sw_drawing` reads the sheet format and scale.

## Sheet sizes (ISO 5457; IRAM 4504) [S1][S6]
| Size | mm | Usual orientation |
|---|---|---|
| A4 | 210 × 297 | portrait |
| A3 | 297 × 420 | landscape |
| A2 | 420 × 594 | landscape |
| A1 | 594 × 841 | landscape |
| A0 | 841 × 1189 | landscape |
- ISO 5457 frame: 20 mm filing margin on the left, 10 mm on the other sides, centring marks, optional grid references.
  IRAM 4504 uses the same A series; its margins and the folding to A4 for filing differ in detail: follow the template
  of the school or company and say which one was used.
- Choose the smallest sheet on which the views fit at a standard scale with room for dimensions, notes and the title
  block; do not shrink the scale to save a sheet.

## Title block (ISO 7200; IRAM 4508) [S2][S6]
- Bottom right corner of the frame, readable in the sheet's reading direction; ISO 7200 limits its width to 180 mm.
- ISO 7200 mandatory fields: legal owner, identification (drawing) number, date of issue, sheet number, title, approved by,
  created by, document type. Usual optional fields: revision, scale, projection symbol, material, mass, general tolerances,
  surface texture default, sheet size.
- IRAM 4508 asks for the same data in its own layout; schools add student, course and grade boxes. Fill it from the
  model's custom properties (recipe/iram-title-block) so it updates with the part.
- Material by its standard designation (e.g. "Acero SAE 1020", "AISI 304", "EN AW-6061-T6"), never invented: ask.

## Lines (ISO 128-2; IRAM 4502) [S3][S6]
| ISO type | Line | Used for |
|---|---|---|
| 01.2 | continuous wide | visible edges and outlines, thread crests (external), thread end lines |
| 01.1 | continuous narrow | dimension and extension lines, leaders, hatching, thread roots, revolved sections, short centre lines |
| 01.1 freehand / zigzag | continuous narrow | limits of partial and broken views |
| 02.1 | dashed narrow | hidden edges and outlines |
| 04.1 | long-dash dotted narrow | centre lines, axes, symmetry lines, pitch circles, cutting planes (wide at ends and changes of direction) |
| 04.2 | long-dash dotted wide | surfaces with a special requirement (e.g. heat treatment zone) |
| 05.1 | long-dash double-dotted narrow | adjacent parts, extreme positions of moving parts, outlines before forming |
- Widths from the series 0.13, 0.18, 0.25, 0.35, 0.5, 0.7, 1, 1.4, 2 mm; wide = 2 × narrow (e.g. 0.5 / 0.25 or 0.7 / 0.35),
  one pair per drawing.
- Centre lines cross on dashes, extend slightly beyond the outline, and every circle and hole gets its two axes
  (patterns: the pitch circle and the radial axes).

## Lettering (ISO 3098; IRAM 4503) [S4]
Type B, vertical or 15° slanted. Heights from the series 2.5, 3.5, 5, 7, 10, 14, 20 mm: 3.5 for dimensions and notes on
A4–A2, 5 or 7 for view labels and the title. Capital letters for labels (CORTE A-A, A (5:1)). One font and height per role.

## Scales (ISO 5455; IRAM 4505) [S5][S6]
- Full size 1:1; reduction 1:2, 1:5, 1:10, 1:20, 1:50, 1:100…; enlargement 2:1, 5:1, 10:1, 20:1, 50:1.
  (1:2.5 and 2.5:1 appear in some company and IRAM practice: avoid unless the template asks.)
- The main scale goes in the title block; a view at another scale carries its scale under its label.
- Dimensions are always the true size, whatever the scale.

## In SOLIDWORKS
Document Properties > Drafting Standard ISO (line styles, arrows, decimal separator); the sheet format (.slddrt) holds
frame and title block. Check after loading a template: decimal comma if the standard asks for it, projection type, units mm.

## ASME differences
ANSI sheet sizes (A 8.5×11 in, B 11×17 in, C, D, E) or ISO sizes; title block per ASME Y14.1; lines per ASME Y14.2 (two
widths, similar types; phantom = ISO 05.1); single-stroke gothic lettering, 3 mm minimum height.

## Sources
- [S1] ISO 5457:1999 Technical product documentation — Sizes and layout of drawing sheets.
- [S2] ISO 7200:2004 Data fields in title blocks and document headers.
- [S3] ISO 128-2:2020 Basic conventions for lines (and ISO 128-20/24 before it).
- [S4] ISO 3098-0/-2 Lettering.
- [S5] ISO 5455:1979 Scales.
- [S6] UTN FRH, normas IRAM de dibujo (4501 método, 4502 líneas, 4504 formatos, 4505 escalas, 4508 rótulo): https://frh.cvg.utn.edu.ar/mod/resource/view.php?id=73286
- ASME Y14.1 (sheet sizes and format), Y14.2 (line conventions and lettering): titles and scope only.
