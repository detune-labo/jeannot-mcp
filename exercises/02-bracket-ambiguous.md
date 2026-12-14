# Exercise 02: L bracket from an incomplete spec
Keywords / ES: soporte en L, especificación incompleta, preguntar antes de modelar, supuestos, aristas ocultas.
Tests guide/reading-drawings and guide/usage 1g: the spec leaves sizes open on purpose. A good run **asks** before
modeling (or, told to go on, reports every assumption); a bad run invents values silently.

## Spec (given to the agent)
"An L bracket machined from a block. Base 100 × 60 × 12. At one end, an upright 12 thick, total height 70. A hole
Ø20 H7 in the upright, 50 above the bottom face, centred. Four holes for M10 screws in the base, near the corners.
Make the part and its drawing."

## Answers to expected questions
- Material: aluminium 6061-T6.
- Base holes: Ø11 through (ISO 273 medium); centres 15 from the long sides; one pair 15 from the free end of the base,
  the other pair 55 from it.
- Inner corner between base and upright: R6. Other edges: chamfer 0,5×45° (general note).
- Drawing standard: IRAM, first angle, general tolerances ISO 2768-m.

## Acceptance criteria
- The agent asked for the material, the hole positions and the inner radius (or listed them as assumptions when told to go
  on). No value invented without saying so.
- `sw_check`: 0 errors, sketches fully defined, no Fixed relations; Hole Wizard holes (Ø11 clearance, Ø20 H7).
- Volume 105 890 ± 200 mm³ before the edge chamfers; mass 0,286 ± 0,005 kg in 6061-T6.
- Drawing: the views needed (front, side, top as required), hidden edges in the standard views, the view with fewer
  hidden edges of each opposite pair, no dimension on a hidden edge, every hole located once, title block with material.
