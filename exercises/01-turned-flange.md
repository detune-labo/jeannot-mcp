# Exercise 01: turned flange with threaded hub
Keywords / ES: brida, cubo roscado, pieza torneada, garganta, rosca cosmética, DimXpert, plano IRAM.

## Spec (given to the agent)
A flange with a threaded hub, turned from a bar. Units mm. Material: SAE 1045. General tolerances ISO 2768-m.
- Flange: Ø80, thickness 8. Face A = the flat face of the flange opposite the hub.
- Hub: Ø40 outside, from the flange face to 38 from face A.
- Thread M40×1,5-6g on the hub, from the hub end over 15. Thread undercut between the thread and the flange: Ø37,5,
  width 4,5, next to the thread.
- Bore Ø25 H7 through (datum B). Chamfers 1×45° on both ends of the bore and on the hub end.
- 4 holes Ø9 through the flange, equally spaced on a pitch circle Ø62, the first on the vertical axis.
- Geometrical tolerances: flatness 0,02 on A; perpendicularity Ø0,02 of B to A; position Ø0,2 Ⓜ of the 4 holes to A and B;
  circular runout 0,05 of the thread major diameter to B.

## Deliverables
Part, drawing (A3 or A4, IRAM title block, first angle, a full section through the axis), PDF, and a short report with the
assumptions.

## Answers to expected questions
- Undercut corners: R0,5 at the bottom. Thread end chamfer: 1×45°.
- Which drawing standard: IRAM (ISO where IRAM says nothing). Decimal comma on the drawing.

## Acceptance criteria
- `sw_check` on the part: 0 errors, every sketch fully defined, no Fixed relations.
- Mass 0,44 ± 0,01 kg (56 540 mm³ before chamfers and undercut radii, SAE 1045 at 7850 kg/m³; check with `sw_measure`).
- Cosmetic thread M40×1,5 on the hub over 15 from its end; undercut Ø37,5 × 4,5.
- DimXpert: datums A and B; the four geometrical tolerances above, none dangling; the size tolerance of B (H7).
- Drawing: front view and full section; hidden edges per guide/drafting-views-sections; datums and frames imported from
  DimXpert (none drawn); every dimension once; thread callout; title block with material and general tolerance; PDF of
  every sheet. Every datum and frame checked zoomed in.
