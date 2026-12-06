# Reading a drawing before modeling (dimension table, thread, undercut, datums, section, low-resolution image)
Status: verified on SOLIDWORKS 2026 (34.0). Keywords / ES: lectura de planos, interpretar cotas, rosca, garganta, datum, corte, imagen de baja resolución.

## Purpose
Turn a drawing (image or PDF) into a checked table of dimensions **before** creating any geometry.
Most modeling mistakes come from misreading the drawing, not from the API.

## Method (in this order)
0. **Enlarge the image.** Never read a drawing at thumbnail resolution. Find the views with `sw_image action=grid`, then crop
   every view and enlarge it with `sw_image action=crop region=[x1,y1,x2,y2]` (PDFs too, with `page=`) before interpreting
   anything. At low resolution a recess looks like a boss and an extension line looks like an edge.
1. **Inventory of views.** Which are sections (hatching and a cutting line with letters), front, detail or auxiliary views,
   and the projection method (symbol in the title block). Decide which model axis each sheet direction is.
2. **Solid and void.** In a section, hatched is material and white inside the outline is void. Follow the outer and the inner
   outline separately, segment by segment. A Ø dimensioned on the side of a flat face may be a **recess** (void), not a boss:
   look whether the outline goes out or in.
3. **Dimension table.** For every dimension write down:
   - the value or the limits (6.6/6.1 → nominal 6.35);
   - the kind: Ø, length, depth, angle, PCD, basic (boxed);
   - **the two elements its extension lines touch.** Follow each extension line pixel by pixel to the edge where it starts:
     the extension lines of a Ø can cross the whole part (in the example below the Ø36 was dimensioned on the flange side but
     belonged to the undercut of the hub);
   - whether it sizes a **feature** or **locates** one.
4. **Scale by pixels.** Take a safe dimension (the bore Ø or the overall length) as px/mm reference
   (`sw_image action=calibrate points=[[x1,y1],[x2,y2]] mm=41.2`) and **measure every segment** in the image
   (`sw_image action=measure points=[[x,y],…]`). Each dimension read must match what is measured. If it does not (a 9.5 on a segment that measures 15), the
   assignment is wrong.
5. **Dimension chains.** Group the lengths of one direction and check that they close: overall 41.2 − 35.5 = 5.7 of flange;
   41.2 − 25.45 = 15.75 from face A to the collar face. A chain that does not close means a wrong reading.
6. **Callouts and symbols.**
   - **Undercut (thread relief):** a smaller Ø drawn between a shoulder and the threaded segment, often with a fillet or
     chamfer where the thread starts. Its width is usually dimensioned from the shoulder to the thread start; its Ø may be far away.
   - **Thread:** the segment with the callout Ø (M42). The cosmetic thread covers that segment, which may run from the undercut
     to the next shoulder ("up to next").
   - Datum triangle on a face or its extension line = **plane**. On the dimension line of a Ø = **axis** of that feature of size.
   - Ⓜ in a frame: the feature or datum is of size (MMC). Boxed dimension = basic.
   - A frame's leader ends on the face it controls: follow it (e.g. ∥ 0.06 A on the end face of the collar).
   - nX Ø… = pattern: count the holes in the other view and check the PCD and the angle.
7. **Ambiguities.** List them and **confirm them with the user before modeling**: a table of segments with their dimensions from
   datum A, plus the corners with no dimension (fillets, chamfers). Whatever stays an assumption goes into the report.
8. Only then model, with sketch dimensions that follow the same chains as the drawing.

## Real example: flange with threaded hub (three readings, two wrong)
- **Reading 1 (wrong).** The Ø44.6 (datum C) was read as a protruding pilot; the Ø36 as a stepped bore 20 deep, which is not on
  the drawing; 6.6/6.1 as an undercut in the wrong place; the thread over the whole Ø42.
- **Reading 2 (wrong).** 6.6/6.1 read as the thread length against the collar. Only the thread was fixed, without redoing the table.
- **Right reading** (image enlarged and measured in pixels), lengths from A = the flat face of the flange without hub:
  flange Ø99.5 from 0 to 5.7; collar Ø56.6 from 5.7 to 15.75 (its end face carries ∥ 0.06 A); **undercut Ø36.0/35.5 × 6.6/6.1**
  from 15.75 to 22.1; **thread M42 from 22.1 to 31.7** with chamfers at both ends; end Ø31.7 from 31.7 to 41.2 (9.6/9.4);
  **recess Ø44.6 (datum C)** in face A, depth 9.6/9.4, with a radius at the bottom; Ø20 (datum B) through.
- **Lesson:** when the user points at one mistake, redo the **whole** table with the enlarged image, not only that detail.
  There were more mistakes than the one pointed at.

## DimXpert with the drawing's dimension chains (verified)
The auto scheme dimensions everything from A. To reproduce the drawing's chains:
- delete the `DistanceBetween` dimensions that do not match;
- `InsertLocationDimension` between two parallel plane faces (select both; `op.FeatureSelectorOptions = new int[]{0,0}`).

Trap: the pick point on a face must not fall on a hole of a pattern, or an "angle between" against the hole is created.
Check the type of the annotation created.

## Fix an existing cosmetic thread (tested, SW 2026)
```csharp
var f = (Feature)((PartDoc)doc).FeatureByName("<cosmetic thread>");   // a sub-feature of the revolve; find it by type, names are translated
var d = (CosmeticThreadFeatureData)f.GetDefinition();
d.AccessSelections(doc, null);
d.Edge = startEdge;        // circular edge where the thread starts
d.EndCondition = 0;        // swCosmeticEndConditions_e: 0 Blind, 1 BlindUptoNext, 2 Through, 3 Blind2Dia
d.BlindDepth = 0.00635;
f.ModifyDefinition(d, doc, null);
```
Trap: the depth is ignored while the end condition is still 1. Set `EndCondition = 0` explicitly and read the definition back.

## Dimension to the end of a thread on a drawing
The thread-end line of a section is not an edge: select it with `SelectByID2("", "CTHREAD", x, y, …)`. To find it:
`View.GetFirstCThread()` → `CThread.GetDisplayData().GetLineAtIndex3(i)` gives its lines in sheet meters; take the line
perpendicular to the axis. Then the shoulder edge (`EDGE`) + `CTHREAD` (append) + `AddDimension2`.
