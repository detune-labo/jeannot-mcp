# Drafting: dimensioning
Keywords / ES: acotación, acotar, cotas, línea de cota, línea auxiliar, cota funcional, cadena de cotas, cotas en paralelo, cota de referencia, cota teórica exacta, símbolos de diámetro y radio, chaflán.
Part of the drafting set (guide/drafting-standards). Jeannot: `sw_drawing dimensions` imports the model's dimensions
(associative), names the ones that land on a face the view hides (`HIDDEN in 'view'`), and `arrange` lays them out.

## Principles (ISO 129-1:2018; IRAM 4513) [S1][S2]
- **Complete and once only:** every feature fully sized and located, each dimension shown once, on one view; nothing a
  maker has to calculate or measure from the drawing.
- **Functional dimensions first:** dimension functional features (fits, mounting faces, hole positions) directly from the
  datums or functional references; non-functional ones as they will be made or checked.
- **No closed chains:** a chain of dimensions plus the overall dimension over-defines; leave one out, or show it as an
  auxiliary (reference) dimension in parentheses.
- **Where the shape is seen:** dimension a feature on the view that shows its true shape (holes where they appear as
  circles or in the section that cuts them; diameters of turned parts on the longitudinal view). **Never dimension to a
  hidden edge**: make a section (guide/drafting-views-sections).
- Model dimensions imported from the part are the right start (they follow changes): delete the ones that do not serve
  manufacturing and add the missing ones; never type a value over a dimension.

## Layout
- Dimension lines: continuous narrow, parallel to the measured length, outside the outline when possible, at least ~7 mm
  from the outline and ~5–7 mm apart, smaller dimensions inside, larger outside, so that lines do not cross.
- Extension lines: continuous narrow, slightly beyond the dimension line (~2 mm), a small gap from the outline allowed.
  Centre lines and outlines may serve as extension lines; never as dimension lines.
- Text: above the dimension line, readable from the bottom or the right of the sheet (ISO method 1); unit mm not written.
  Decimal comma in ISO and IRAM practice (12,5); point in ASME.
- Arrangements: chain (in series), parallel (from one reference), running (superimposed, from one origin with a small
  circle), coordinates (table) for many holes.
- Same-size features: one dimension with the count, "8× Ø8"; equally spaced on a pitch circle "8× Ø8 EQS" with the
  pitch circle Ø and one angle (or none if evenly spaced from an axis).

## Symbols
Ø diameter · R radius · SØ / SR sphere · □ square · ⌒ over the value: arc length · "C2" or "2 × 45°" chamfer ·
(30) auxiliary/reference · 30 in a frame: theoretically exact dimension (TED, used with geometrical tolerances) ·
underlined value: not to scale · "t = 2": thickness of a flat part · threads by designation (guide/drafting-threads-finishes-welds).
Counterbore, countersink and depth symbols (⌴ ⌵ ↧) come from ASME and are allowed by ISO 129-1:2018; Hole Wizard puts the
callout with the hole.

## Tolerances on dimensions
Size tolerances, fits and the general tolerance note: guide/drafting-tolerances.

## ASME differences (Y14.5-2018)
Text unidirectional (reads from the bottom) by default; decimal point; in mm no trailing zeros, a leading zero below 1
(0.5); basic dimensions in a frame as ISO TED; "REF" or parentheses for reference dimensions; "X" for counts (8X).

## Sources
- [S1] ISO 129-1:2018 + Amd 1:2020 Indication of dimensions and tolerances — General principles: https://www.iso.org/standard/29015.html (page of the earlier edition, with links to the current)
- [S2] UNSJ, acotación y escalas (IRAM 4513): https://sistemasycad.fi.unsj.edu.ar/wp-content/uploads/04-Unidad-IV-ACOTACIÓN-Y-ESCALAS.pdf
- ASME Y14.5-2018 Dimensioning and Tolerancing: title and scope only.
