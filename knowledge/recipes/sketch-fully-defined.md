# Fully defined sketches: geometry, relations, named dimensions, mirroring
Status: verified on SOLIDWORKS 2026 (34.0.0)
Keywords / ES: croquis totalmente definido, subdefinido, sobredefinido, relaciones, cotas con nombre, simetría de croquis, sin relación Fija.

## Fast path: sw_sketch
```json
{"plane":"front","units":"mm",
 "entities":[{"id":"r","crect":[0,0,40,25]},{"id":"h","circle":[0,0,10]}],
 "relations":[["coincident","r.center","origin"],["coincident","h.center","origin"]],
 "dims":[{"of":["r.0"],"value":80,"name":"Length"},{"of":["r.1"],"value":50,"name":"Width"},{"of":["h"],"value":20,"name":"Bore"}],
 "name":"Profile"}
```
Reports `FullyConstrained | UnderConstrained | OverConstrained (+ "over-defined by": the relation or dimension that broke it, and the relations in conflict)`. Refs: `id`, `id.start|end|center`,
`id.N` (side N of a rectangle/polygon), `origin`, `$saved`. Relations: horizontal, vertical, coincident, tangent, equal, concentric,
parallel, perpendicular, midpoint, collinear, symmetric (two items + centerline), fix, or any raw `sg…` name.

## By code (sw_run)
1. Select the plane (`Sw.Plane(doc,0).Select2(false,0)`) or a face (`Sw.SelAt(doc,"FACE",x,y,z)`), `SketchManager.InsertSketch(true)`.
2. `using (new Sw.Quiet(swApp))` — no inference from model edges (they add hidden coincidences that over-define), no Modify dialog.
3. Draw exact geometry; `SketchManager.AddToDB = true` creates entities without automatic relations (deterministic), then add them:
   select with `SketchSegment.Select4` / `SketchPoint.Select4` and `doc.SketchAddConstraints("sgTANGENT")`.
4. Symmetric profiles: draw one quadrant, then `doc.SketchMirror()` with entities marked 1 and the centerline marked 2 —
   mirrored copies inherit symmetric relations.
5. Dimension: select 1–2 items, `doc.AddDimension2(x,y,z)` (two parallel lines = distance, circle = diameter, two circles =
   center distance, two concentric circles = radial difference), then `Dimension.SetSystemValue3(value_m, swSetValue_InThisConfiguration, null)`
   and **name it** (`Dimension.Name = "A"`) for equations, configurations and design tables. Full name: `A@SketchName`.
6. Check `((Sketch)sm.ActiveSketch).GetConstrainedStatus() == swFullyConstrained (3)`;
   if over-defined: `Sketch.RelationManager.GetRelations(swOverDefining)`.

## Traps
- With inference off nothing snaps to the origin: tie it explicitly (`coincident … origin`). `Sw.SelectOrigin` finds the origin
  point whatever the language ("Point1@Origin", "Point1@Origen", …).
- Corner/center rectangles created with `AddToDB = true` have no horizontal/vertical relations: add them (`sw_sketch` does).
- Center rectangles with `AddToDB = true` may also come without diagonals or without the center point (always at the origin): build the missing ones and tie the center with midpoint relations (`sw_sketch` does). Verified SW 2026.
- After a sketch is closed, the first `InsertSketch(true)` on a newly selected plane is sometimes ignored: check `ActiveSketch` and retry once (`sw_sketch` does). Verified SW 2026.
- Sketch coordinates are in the sketch's own 2D system. On faces and non-base planes convert model points with `Sw.ToSketch`.
- Tangent from an external point P to a circle (center O, radius R): angle = atan2(P−O) ± acos(R/|P−O|).

## Sources
- Installed API help: ISketchManager::CreateArc (direction ±1), IModelDoc2::SketchAddConstraints (relation names),
  IModelDoc2::AddDimension2, IModelDoc2::SketchMirror (marks 1 and 2), ISketch::GetConstrainedStatus,
  ISketchRelationManager::GetRelations, "Constrain Sketch Example (C#)".
