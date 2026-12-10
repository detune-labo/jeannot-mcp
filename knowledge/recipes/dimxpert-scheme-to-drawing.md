# DimXpert: auto dimension scheme on a turned part and import into a drawing (datums, annotation views, frames)
Status: verified on SOLIDWORKS 2026 (34.0). Keywords / ES: DimXpert, acotado automático, datos de referencia, tolerancias geométricas, MBD, vistas de anotación, plano.

## Purpose
Dimension and tolerance a turned part (e.g. a flange with a bolt-hole pattern) with DimXpert, using datums A/B/C chosen by the user.
Then bring the annotations into an ISO drawing.

## Verified code (C# 5, sw_run)
```csharp
var mgr = doc.Extension.get_DimXpertManager(doc.ConfigurationManager.ActiveConfiguration.Name, true);
var dx  = (SolidWorks.Interop.swdimxpert.DimXpertPart)mgr.DimXpertPart;
// 1) Datum letters: reset the counter before inserting (earlier attempts leave it at "F")
doc.Extension.SetUserPreferenceString((int)swUserPreferenceStringValue_e.swDetailingNextDatumFeatureLabel, 0, "A");
// 2) Datums first, by hand: select the face, then
var op = dx.GetDimOption(); op.DatumLength = 0.02; op.FeatureSelectorOptions = new int[] { 0 };
dx.InsertDatum(op);
// 3) Auto scheme: preselect the primary and secondary datum faces
var opt = dx.GetAutoDimSchemeOption(); opt.PartType = 1 /*Turned*/; opt.ToleranceType = 1 /*Geometric*/; opt.PatternType = 1 /*Polar*/;
dx.AutoDimensionScheme(opt);   // returns False even when it works: check GetAnnotationCount()
// 4) Edit frames: (Gtol)((Annotation)a.GetDisplayEntity()).GetSpecificAnnotation() -> SetFrameValues2 / SetFrameSymbols2 (see traps)
// 5) New gtol: select a face -> dx.InsertGtol((int)swDimXpertGtolType_e.swDimXpertGtolType_Parallelism)
// 6) Size tolerance of a DimXpert dimension: dim.Tolerance.Type = swTolSYMMETRIC; dim.Tolerance.SetValues(-0.0003, 0.0003) (SetValues2 returns False)
// 7) Move annotations between annotation views: needs DispatchWrapper[] (object[] crashes with RPC_E_SERVERFAULT)
var w = new System.Runtime.InteropServices.DispatchWrapper[src.Length]; /* fill with the annotations */ targetView.MoveAnnotations(w);
// 8) New annotation view aligned with a drawing view: doc.Extension.InsertAnnotationView((int)swStandardViews_e.swLeftView, null, false, null, 0)
// 9) In the drawing: view.ImportAnnotations(false, false, true /*DimXpert*/, false, false)
```

## Traps
- Without datums inserted first, the auto scheme picks and names its own datums, and they may not be the ones the design needs.
- `AutoDimensionScheme` returns False but the scheme is created.
- `DimXpertPart.GetAnnotations` does not list frames grouped with their dimension (⊥ and position with Ⓜ). They still exist: list them with `doc.Extension.GetAnnotations()` + `IsDimXpert()`.
- `ImportAnnotations` only brings the annotations of an annotation view that looks at the part as the drawing view does (not the opposite way). For a section this depends on the side it is placed on: verified on SOLIDWORKS 2026 with the turned flange, the section of the view along the axis placed to its **left** (first angle) took 19 annotations and placed to its right took none, although `ModelToViewTransform` gives both the same rotation (so comparing rotations does not tell). When no placement works, dimension the drawing with model dimensions and drawing datums/frames.
- **An annotation in an annotation view the drawing does not use never reaches the sheet** (verified 10/12/2026, flange: datum A and the flatness frame were in the "top" view, and the drawing used front + section). Move them in the part: `AnnotationView.MoveAnnotations(DispatchWrapper[])` on the target view (`object[]` gives RPC_E_SERVERFAULT), then rebuild and import again. In Jeannot: `sw_dimxpert action=views` lists the views and their annotations, and `views move=['A', …] to='front'` moves them. `sw_drawing annotations` names what stayed out and gives that call. Moved annotations keep their 3D position: on the sheet they land where SOLIDWORKS projects them; check with sw_view. What SOLIDWORKS accepts (verified 11/12/2026 on the disc, axis X): a plane's datum moves only into a view that shows its face **edge-on** (datum A to 'right', not to 'front' looking at the face); linear dimensions and plane frames move; **diameter dimensions and cylinder datums never moved** (`MoveAnnotations` returns True and does nothing). Always read the views again to see what really moved.
- A datum on a cylinder belongs on its size dimension line (ISO 5459): see recipe/dimxpert-datum-on-dimension (leader type Dimension, by hand: no API).
- `Include3DViewAnnotations` must be true in `ImportAnnotations(false, threads, true, false, true)`: with false nothing came in. The imported annotations are only counted after the views are drawn again (zoom to fit, redraw).
- DimXpert frames in the drawing cannot be edited from the drawing: `SetFrameValues2` returns True and changes nothing.
  They also show a decimal point even when the gtol decimal separator is set to comma. For standards that require a decimal comma (e.g. IRAM), replace them with drawing frames. The full semantics stay in the model (MBD).
- Deleting an imported DimXpert datum in the drawing and re-importing brings it back.
- After the part changes and the drawing rebuilds, a DimXpert frame with a leader can lose its attachment point.
- Sketching in a drawing view: coordinates are relative to the model origin in that view, not to the sheet.
- Datum or frame attached to a dimension in the drawing: `SelectByID2(dimName, "DIMENSION", x, y, ...)` with a point on the dimension line. Without the point it is placed loose at x = 0.
- A frame attached to a dimension without a leader is drawn on top of the dimension: `an.SetLeader3(1, 0, true, false, false, false)` and move it.
- Basic (theoretically exact) dimensions of a pattern, such as the bolt circle diameter and the angle, are not created in the drawing view. Add them.
- See also recipe/dimxpert-mmc-dangling (frames with Ⓜ that break).

## Sources
Installed API help: d31566, d30299, d30308, d31582, d31583, d43062, d43063, d21308, d27503 (`sw_docs_read id=...`).
