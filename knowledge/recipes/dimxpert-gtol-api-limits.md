# DimXpert by API: inserted or edited frames break or drop on reopen; only frames born from the scheme defaults are reliable
Status: verified on SOLIDWORKS 2026 (34.0), Spanish UI, save → close → reopen. Keywords / ES: DimXpert, marco colgado, flecha roja, árbol DimXpert, InsertGtol, SetFrameValues2, desvinculado.
Refines recipe/dimxpert-mmc-dangling and recipe/dimxpert-drawing-frames-iram.

## What breaks
- `IDimXpertPart.InsertGtol(type)` with the face selected (best: `((Entity)dxFeature.GetFaces()[0]).Select4`) links the frame
  to the feature (`a.Feature` = the plane). **The first `Gtol.SetFrameValues2` unlinks it** (`a.Feature` == null): after a
  reopen the frame is empty and dangling, with a red arrow in the DimXpertManager tree.
- `SetFrameValues2` on an **auto-generated** frame keeps the link, but the value is parsed meters → mm: "0.1" stores
  Tolerance = 100; "0.0001" stores 0.1 but displays "0,0001". Changing the document units does not help. No call sets both right.
- `IDimXpertGtol` has no setters. The DimXpert API is essentially read-only, plus InsertDatum, InsertSizeDimension,
  InsertLocationDimension, InsertGtol and AutoDimensionScheme.
- Scoped second passes of `AutoDimensionScheme` (`ScopeAllFeature = false`, datums + one feature preselected) add nothing.
- The auto scheme never puts a runout on a datum feature: insert that datum **after** the scheme.
- The default filters (65535) turn a stepped bore into a Counterbore compound hole with one shared tolerance.
  Excluding Counterbore (256), Countersink (512) and CompoundHole (32768) leaves the bores out entirely: add them with
  `InsertSizeDimension`, which returns False but works.
- `InsertLocationDimension` to the bottom face of a bore re-creates a counterbore compound feature with an "angle between 270°".
  Deleting the angle leaves an orphan compound feature: avoid it and put that depth on the drawing.
- `dx.DeleteAllTolerances()` clears annotations and features. Afterwards fetch `DimXpertPart` again and **save before the
  next step**: inserting datums in the same call returned False and the auto scheme threw RPC_E_SERVERFAULT.

## Retested 11/12/2026 (Jeannot 0.3.0, typed swdimxpert interop): still no way
- `InsertGtol(Parallelism)` on a plane, then the **old** `Gtol.SetFrameValues(1, "0.06", "", "A", "", "")`: the frame leaves
  `DimXpertPart.GetAnnotations()` at once (unlinked), like with `SetFrameValues2`.
- `InsertGtol` then `SetFrameValues2(1, "0.06mm", …)`, **no rebuild**: unlinked immediately (dangling), so it is not the rebuild.
- `SetFrameValues2(1, "0.05mm", …)` on an auto-scheme flatness frame: returns True, and after save and reopen it still reads 0.02.
- A frame the scheme does not make is therefore added by a person (teach mode; with no answer it goes to the task report
  as a correction by hand). Never drawn on the drawing instead: it would have no link to the part.

## Reliable procedure
1. `DeleteAllTolerances` → save.
2. Defaults in meters (`swUserPreferenceDoubleValue_e` 135 flatness, 136 perpendicularity of a feature of size, 140 position,
   144 runout) → datums A (plane) and C (pilot) → auto scheme (turned, geometric, polar, filters without 256/512/32768) →
   datum B on the bore.
3. Delete the auto frames you do not want.
4. Size dimensions of the bores. Limit tolerances on **dimensions** in the part are safe.
5. Frames that need other values or datums: drawing frames only.
6. `sw_check`: it reports DimXpert annotations without a feature, dangling frames, features with no annotation and duplicates.

## Drawing
- Every annotation black: `Annotation.Color = 0` on every annotation of every view, the imported DimXpert ones included.
- Edge picks with rounded sheet coordinates can select the view (type 12). Find edges with
  `View.GetVisibleEntities2(rootComponent, swViewEntityType_Edge)`, map their vertices with `ModelToViewTransform`, then
  `View.SelectEntity(edge, append)`.
- Diameter dimensions with the text beside them: the dimension line is not at the text x. Read `DisplayData.GetLineAtIndex3`
  (doubles 4–5 and 7–8 are the end points) and pick a point on the dimension line. Check `GetNameForSelection()` before `InsertGtol`.
- A datum tag on a leader diameter dimension anchors at the pick point: select the dimension on its leader outside the part.
