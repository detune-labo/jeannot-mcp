# Drawings: standard views, model dimensions, BOM, balloons, PDF
With Jeannot 0.3.0 or later use `sw_drawing` (guide/usage section 1f): it does all of this by geometry. The code below is
the verified API underneath, for what the tool does not cover.
Status: verified on SOLIDWORKS 2026 (34.0.0), Spanish UI
Keywords / ES: dibujo, plano, vistas estándar, vista de modelo, cotas del modelo, lista de materiales, globos, exportar PDF.

```csharp
int e = 0, w = 0;
swApp.OpenDoc6(modelPath, type, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);   // model must be loaded
var dwgDoc = Sw.New(swApp, "drawing");
var dwg = (DrawingDoc)dwgDoc;
dwg.Create1stAngleViews2(modelPath);                       // or Create3rdAngleViews2 (ASME)
dwg.InsertModelAnnotations3((int)swImportModelItemsSource_e.swImportModelItemsFromEntireModel,
    (int)swInsertAnnotation_e.swInsertDimensionsMarkedForDrawing, true, false, false, true);
// single view from a named model view: names are LOCALIZED ("*Isométrica"); get them by id
var v = dwg.CreateDrawViewFromModelView3(asmPath, Sw.ViewName(asmModel, 7), 0.15, 0.15, 0);   // 7 = isometric
// bill of materials on a view (template from <install>\lang\<language>\bom-standard.sldbomtbt)
var bom = v.InsertBomTable4(false, 0.30, 0.20, (int)swBOMConfigurationAnchorType_e.swBOMConfigurationAnchor_TopRight,
    (int)swBomType_e.swBomType_PartsOnly, "", bomTemplate, false, (int)swNumberingType_e.swNumberingType_Detailed, false);
dwgDoc.Extension.SelectByID2(v.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
dwg.AutoBalloon5(dwg.CreateAutoBalloonOptions());
dwgDoc.Extension.SaveAs(path + ".PDF", 0, (int)(swSaveAsOptions_e.swSaveAsOptions_Silent | swSaveAsOptions_e.swSaveAsOptions_Copy), null, ref e, ref w);
```

## Traps
- `Create1stAngleViews2` / `CreateDrawViewFromModelView3` return false/null if the model is not loaded.
- `CreateDrawViewFromModelView3("…", "*Isometric")` fails in a non-English UI: use `Sw.ViewName(model, id)`.
- `InsertModelAnnotations3(..., AllViews = true, ...)` repeats the same dimension in several views (seen: Ø20 three times).
  For a production drawing insert per view (select the view, `AllViews = false`) and delete duplicates, then arrange
  (guide/drafting-dimensioning: each feature dimensioned once, in the view where it is clearest).
- Place the BOM away from the views (anchor to the sheet corner) and check with `sw_view view=current`.
- `sw_check` on a drawing reports dangling annotations.
- `SetupSheet5(..., scale1, scale2, ...)` did not change the sheet scale (the title block kept 1:2 while the views were 1:1):
  call `Sheet.SetScale(1, 1, true, false)` afterwards and read it back with `Sheet.GetProperties2()`.
- `View.ImportAnnotations(...)` right after creating the views imports nothing (0 annotations, no error). Rebuild
  (`EditRebuild3`), select the view and import again: then the DimXpert sizes, datums and frames come in.

## Sources
- Installed API help: IDrawingDoc::Create1stAngleViews2, CreateDrawViewFromModelView3, InsertModelAnnotations3, AutoBalloon5,
  IView::InsertBomTable4, IModelDoc2::GetModelViewNames.
