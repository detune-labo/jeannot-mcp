# Drafting standards: production drawings
Commands: `sw_docs_search "model view" scope=ui`, tutorial `tutorial/otadvanceddrawings`. Standards are paywalled: this is a summary;
check the edition your organization uses. Notas para Argentina: las normas IRAM 45xx siguen en general a ISO.

## Projection method
- ISO first angle (European, method E) is the ISO default; third angle (method A) is the US/ASME default. Show the projection symbol
  in the title block [S1][S2]. IRAM 4501 uses ISO method E (first angle) [S6].

## Views, lines, scales, sheets
- Minimum number of views that defines the part; main view = most descriptive, in functional/machining position. Sections instead of
  hidden lines for internal shapes [S2][S3].
- Line types and widths per ISO 128 (IRAM 4502): continuous wide = visible edges; continuous narrow = dimension/projection/hatching;
  dashed narrow = hidden; long-dash dotted narrow = center lines/axes [S2][S6].
- Preferred scales 1:1, 1:2, 1:5, 1:10… and 2:1, 5:1… (ISO 5455; IRAM 4505) [S6]. Sheet sizes A-series (ISO 5457; IRAM 4504).
- Title block (ISO 7200; IRAM 4508): part name, number, material, scale, projection, author, date, revision, general tolerance.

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
- If the drawing standard requires a decimal comma, use drawing frames on the sheet: imported DimXpert frames keep the point.
- Verified API flow and traps: recipe/dimxpert-scheme-to-drawing, recipe/dimxpert-mmc-dangling.

## Before issuing (review checklist)
`sw_check` (no dangling annotations), every feature located and sized, tolerances where function needs them, material and treatment,
title block complete, scale and projection symbol, BOM and balloons for assemblies, PDF export.

## Sources
- [S1] ISO 128-30:2001 basic conventions for views (annexes on first/third angle): https://www.iso.org/obp/ui/#iso:std:iso:128:-30:ed-1:en
- [S2] ISO 128-3:2022 views, sections and cuts (follows ISO 5456-2): https://www.iso.org/standard/83356.html
- [S3] ISO 129-1 (2004 withdrawn → 2018 + Amd 1:2020): https://www.iso.org/standard/29015.html
- [S4] ISO 2768-1:1989: https://www.iso.org/standard/7748.html · ISO 2768:2026: https://www.iso.org/standard/85741.html
- [S5] ISO/TC 10 Technical product documentation catalogue: https://www.iso.org/committee/45986/x/catalogue/
- [S6] UTN FRH, normas IRAM de dibujo (4501 método, 4502 líneas, 4504 formatos, 4505 escalas, 4508 rótulo): https://frh.cvg.utn.edu.ar/mod/resource/view.php?id=73286 ·
  UNSJ, acotación y escalas (IRAM 4513): https://sistemasycad.fi.unsj.edu.ar/wp-content/uploads/04-Unidad-IV-ACOTACIÓN-Y-ESCALAS.pdf
