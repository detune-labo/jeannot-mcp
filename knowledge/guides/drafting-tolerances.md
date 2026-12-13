# Drafting: tolerances, fits and geometrical tolerancing
Keywords / ES: tolerancias, tolerancia general, ajustes, agujero base, eje base, juego, apriete, H7/g6, tolerancias geométricas, GD&T, datums, referencias, marco de tolerancia, máximo material, DimXpert.
Part of the drafting set (guide/drafting-standards). Jeannot: `sw_dimxpert` (guide/usage 1d) puts size and geometrical
tolerances in the model; `sw_drawing annotations` imports them into the drawing. Never invent a tolerance: take it from
the source drawing or the function, or ask; a value chosen by the agent is an assumption to report.

## Size tolerances (ISO 14405-1, ISO 129-1)
- Ways to write one: class "Ø20 H7"; class with deviations "Ø20 H7 (+0,021/0)"; deviations "20 +0,1/−0,05"; symmetric
  "20 ±0,1"; limits "Ø20,021 / Ø20,000". A source drawing with limits: model the mean value unless the design intent says
  otherwise, and keep the limits as the tolerance.
- **Principle of independence (ISO 8015, the ISO default):** size and form are independent; when the size must also bound
  the form (a fit), add the envelope Ⓔ to the size, or write "ISO 14405 Ⓔ" near the title block for all sizes.
  ASME's Rule #1 applies the envelope by default: a key difference when reading US drawings.

## Fits (ISO 286-1/-2) [S1]
- Letter = position of the zone (holes capital, shafts small), number = IT grade (smaller = tighter). **Hole basis** (H
  holes) is the usual system: standard reamers and gauges; shaft basis (h shafts) for long drawn shafts carrying several parts.
- Common hole-basis fits (preferred series; check values in ISO 286-2 or a table):
| Fit | Type | Typical use |
|---|---|---|
| H11/c11 | loose clearance | rough mechanisms, pins in clevises |
| H9/d9 | free running | large clearances, high speed or temperature |
| H8/f7 | running | shafts in plain bearings, gears on shafts that slide |
| H7/g6 | sliding | precise location that must still slide (spigots, guides) |
| H7/h6 | locational clearance | parts assembled by hand that do not move, centring |
| H7/k6 | transition | hubs, couplings, pulleys with a key |
| H7/n6 | transition, tighter | located parts assembled with a press |
| H7/p6 | light interference | bushes, parts that must not move without a key |
| H7/s6 | interference (press fit) | permanent assemblies, torque by friction |
- Rolling bearings: the seat tolerances come from the bearing maker's tables (load and rotation), not from a generic fit.
- On an assembly drawing write the fit at the interface: "Ø20 H7/g6".

## General tolerances (ISO 2768) [S2]
- One note for every dimension without its own tolerance, e.g. "ISO 2768-m" (linear and angular) or "ISO 2768-mK"
  (+ geometrical class H, K or L of ISO 2768-2). Linear values of ISO 2768-1 (± mm):
| Class | 0.5–3 | >3–6 | >6–30 | >30–120 | >120–400 | >400–1000 | >1000–2000 |
|---|---|---|---|---|---|---|---|
| f fine | 0.05 | 0.05 | 0.1 | 0.15 | 0.2 | 0.3 | 0.5 |
| m medium | 0.1 | 0.1 | 0.2 | 0.3 | 0.5 | 0.8 | 1.2 |
| c coarse | 0.2 | 0.3 | 0.5 | 0.8 | 1.2 | 2 | 3 |
| v very coarse | – | 0.5 | 1 | 1.5 | 2.5 | 4 | 6 |
- ISO 2768:2026 replaces the 1989 part 1 and ISO 22081 is the newer way to give general geometrical specifications: check
  which one the school or company uses and write that one.
- Every feature that matters for function gets its own tolerance; the general one covers only the rest.

## Geometrical tolerances (ISO 1101, ISO 5459, ISO 2692) [S3]
- Characteristics: form (straightness ⏤, flatness ⏥, roundness ○, cylindricity ⌭, need no datum); orientation (parallelism
  ∥, perpendicularity ⟂, angularity ∠); location (position ⌖, coaxiality ◎, symmetry ⌯); runout (circular ↗, total ⌰);
  profile of a line ⌒ or a surface ⌓ (with or without datums).
- Frame: symbol | zone (Ø for a cylindrical zone) + modifiers | primary | secondary | tertiary datum. The leader arrow
  on the surface or its extension line (a surface) or in line with the dimension line (an axis or median plane).
- **Datums (ISO 5459):** chosen by function (mounting face A, locating bore B…), shown with a filled or open triangle on
  the surface or extension line; for an axis, the triangle in line with the size dimension line. The datum system's order
  matters: primary removes the most degrees of freedom.
- **Ⓜ maximum material (ISO 2692):** bonus tolerance as the feature departs from MMC, for clearance fits and holes for
  fasteners; the feature must keep a size tolerance. Ⓛ least material for minimum wall. Locations of hole patterns
  use theoretically exact dimensions (framed) and a position tolerance.
- Typical turned part: face A flat; bore or spigot B perpendicular to A; runout of the other diameters to A-B; holes on a
  pitch circle by position Ø… Ⓜ to A and B.

## DimXpert / MBD (tolerancing in the 3D model)
- Insert the datums yourself first, in the order the function needs (A primary face, B/C axes…); otherwise the auto scheme chooses them.
- Set the DimXpert default values (Document Properties > DimXpert) before running the auto scheme, so frames are born right instead of edited.
- Features controlled at maximum material (Ⓜ) must keep a size tolerance: removing it makes the frame dangle.
- Treat the auto scheme as a draft: delete what the function does not need and add what it misses (e.g. parallelism, basic dimensions of patterns).
- **A part's datums and frames come from its DimXpert and are imported into the drawing; never draw them on the sheet**: a
  drawn datum has no link to the part and does not follow a change. A drawing that has drawn ones: report it and move them
  to DimXpert (ES: datums desde DimXpert, no dibujados).
- If the drawing standard requires a decimal comma, imported DimXpert frames keep the point: report it as a known limitation.
- Verified API flow and traps: recipe/dimxpert-scheme-to-drawing, recipe/dimxpert-mmc-dangling, recipe/dimxpert-gtol-api-limits,
  recipe/dimxpert-datum-on-dimension.

## ASME differences (Y14.5-2018)
Rule #1 (envelope by default) instead of independence; datum feature symbol is a framed letter with a triangle, as ISO;
concentricity and symmetry were removed in 2018 (use position, runout or profile); "basic dimensions" = ISO TED; the
all-around and between symbols differ in detail. A US drawing read with ISO rules (or the reverse) changes its meaning:
check the standard named on the drawing.

## Sources
- [S1] ISO 286-1:2010 / 286-2:2010 ISO code system for tolerances on linear sizes: titles, structure and preferred fits.
- [S2] ISO 2768-1:1989: https://www.iso.org/standard/7748.html · ISO 2768:2026: https://www.iso.org/standard/85741.html
- [S3] ISO 1101:2017 geometrical tolerancing; ISO 5459:2011 datums; ISO 2692:2021 MMR/LMR; ISO 8015:2011 fundamentals;
  ISO 14405-1:2016 linear sizes: titles and scope.
- ASME Y14.5-2018 Dimensioning and Tolerancing: title and scope only.
