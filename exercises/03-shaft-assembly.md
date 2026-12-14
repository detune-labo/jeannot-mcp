# Exercise 03: shaft on two bearings with a pulley
Keywords / ES: conjunto, eje, rodamientos, polea, chaveta, Toolbox, relaciones de posición, corte de conjunto, lista de materiales, globos.

## Spec (given to the agent)
A shaft turns in a housing on two deep-groove ball bearings 6005-2RS; a pulley is keyed on the free end.
- Housing: a block 120 (along the shaft) × 80 × 70, with a through bore for the bearings: Ø47 K7 at both ends, 12 deep,
  Ø50 between them (clearance). Base face with 4 holes Ø9 for fixing.
- Shaft: Ø25 k6 at the bearing seats, a shoulder Ø30 between the bearings (fitting between the bearing inner rings), a free
  end Ø25 × 40 outside the housing with a key seat for a parallel key DIN 6885 A 8×7×28.
- Bearings held axially by the shaft shoulders on the inside and an internal circlip DIN 472 47×1,75 at each end of the housing.
- Pulley: hub bore Ø25 H7 with keyway, outer Ø100, width 30, held by an M8 screw (ISO 4762) with a washer in the shaft end.
- Material: housing grey cast iron EN-GJL-250, shaft SAE 1045, pulley aluminium 6061-T6.

## Deliverables
Parts, assembly, assembly drawing with a section through the axis, BOM and balloons; PDF; report with assumptions.

## Answers to expected questions
- Shaft length and shoulder lengths: as needed for the housing above, with 1 mm axial play in total.
- Pulley groove: not needed (plain cylinder Ø100).
- Fits: as given; write them at the interfaces on the drawing.

## Acceptance criteria
- Standard parts (bearings, key, circlips, screw, washer) from `sw_toolbox` or Toolbox masters, never modeled by hand; the BOM
  shows their standard designations.
- Only the housing fixed; every other component positioned by mates (no Fixed); the shaft keeps its rotation.
- `sw_check`: no mate errors; no interferences other than the intended fits.
- Section: shaft, key, screw, washer and circlips not cut lengthwise; bearing balls not hatched; adjacent parts hatched
  differently; label CORTE A-A; arrows correct for first angle.
- Fits written at the interfaces (Ø47 K7, Ø25 k6, Ø25 H7); balloons aligned, one per part, matching the BOM.
