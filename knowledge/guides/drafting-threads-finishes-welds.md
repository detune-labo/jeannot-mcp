# Drafting: threads, surface texture, edges, treatments and welds
Keywords / ES: rosca, representación de roscas, rosca cosmética, designación de rosca, M10x1,25, 6g 6H, rugosidad, terminación superficial, estado superficial, Ra, aristas, tratamiento térmico, soldadura, símbolo de soldadura, cordón, filete.
Part of the drafting set (guide/drafting-standards).

## Threads (ISO 6410-1; designation ISO 965 / ISO 261) [S1]
- **External thread, side view:** crests (major Ø) continuous wide; roots (minor Ø) continuous narrow; the thread end a
  continuous wide line across. **End view:** crest circle wide, root as a narrow ¾ circle (open about a quarter).
- **Internal thread:** in a section, crests (minor Ø) wide and roots (major Ø) narrow; the hatching goes up to the wide
  line (the minor Ø). End view: root as a narrow ¾ circle, crest circle wide. Hidden threads: all dashed narrow.
- **Assembled:** the external thread covers the internal one.
- **Designation:** metric coarse "M10"; fine "M10×1,25"; with tolerance class "M42×1,5-6g" (external, small letter) or
  "M10-6H" (internal); left hand "LH"; length or depth dimensioned separately (or "M10-6H ↧15" with the drill depth).
  Pipe threads: "G 1/2" (ISO 228, not sealing), "R 1/2" / "Rp 1/2" (ISO 7-1, sealing). Unified (inch): "1/4-20 UNC-2A".
- In SOLIDWORKS: cosmetic threads (Hole Wizard holes carry them; on shafts `InsertCosmeticThread3`, guide/usage 1) show
  as the standard representation in drawings when the document option for cosmetic threads is on; the callout is
  inserted from the thread (`sw_drawing` imports it with the annotations).
- Thread undercuts (gargantas) per DIN 76 / ISO 4755: dimensioned in a detail view.

## Surface texture (ISO 1302:2002 → ISO 21920-1:2021) [S2]
- Symbol: basic tick (any process); with a bar: material removal required; with a circle: removal not allowed. The value
  "Ra 3,2" (µm) on the long leg; process, lay and allowance in their positions when needed.
- Usual Ra values: 0,4 · 0,8 · 1,6 · 3,2 · 6,3 · 12,5. Rough guide: turning or milling 1,6–6,3; reaming or fine turning
  0,8–1,6; grinding 0,2–0,8; fits and seals need their own values (ask, or follow the bearing or seal maker).
- On the drawing: on the surface, its extension line or a leader, readable from the bottom or the right. The general
  texture near the title block with the others in parentheses: "Ra 6,3 (✓ ✓)" (simplified indication).
- ISO 21920-1 replaces ISO 1302 with changes in the default parameters and the syntax: check which edition is required.

## Edges, treatments, notes
- Undefined edges (deburr, sharp edge, burr direction): ISO 13715, e.g. "Edges ISO 13715 −0,3" in the general notes.
- Heat treatment and coatings: a note with the process and result ("Templado y revenido 40–45 HRC", "Cincado 8 µm");
  partial treatment marked with a long-dash dotted wide line (ISO 04.2) and dimensioned. Never invent a treatment: ask.
- General notes (ES: notas generales): unspecified radii and chamfers, general tolerances, texture, edges, material and
  treatment, in a block near the title block.

## Welds (ISO 2553:2019) [S3]
- Arrow line to the joint, reference line continuous; ISO system A adds a dashed identification line: the symbol on the
  continuous line = weld on the arrow side, on the dashed line = other side. System B (like AWS A2.4, no dashed line):
  below the line = arrow side.
- Elementary symbols: fillet (triangle), I, V, bevel, U, J butt welds, plug, spot, seam. Fillet size "a5" (throat) or
  "z7" (leg) before the symbol, length after it ("a5 ▲ 100", intermittent "n × l (e)").
- Supplementary: weld all round (circle at the joint of arrow and reference line), site weld (flag), surface shape.
- Process number in the tail (ISO 4063: 111 manual metal arc, 135 MAG, 141 TIG). Weldments in SOLIDWORKS: guide/weldments
  (weld beads and weld tables).

## ASME differences
Thread representation simplified or schematic per ASME Y14.6; surface texture per ASME Y14.36 (no "Ra" on the symbol in
older practice, µin in inch drawings); welding symbols per AWS A2.4 (no dashed line; below = arrow side).

## Sources
- [S1] ISO 6410-1:1993 Screw threads and threaded parts — conventions; ISO 965-1 / ISO 261 metric threads; ISO 228-1, ISO 7-1 pipe threads: titles and scope.
- [S2] ISO 1302:2002 Indication of surface texture; ISO 21920-1:2021 Surface texture: profile — indication: titles and scope.
- [S3] ISO 2553:2019 Welding and allied processes — Symbolic representation on drawings; ISO 4063 process numbers: titles and scope.
- ISO 13715 Edges of undefined shape; DIN 76-1 / ISO 4755 thread run-outs and undercuts; ASME Y14.6, Y14.36; AWS A2.4: titles and scope.
