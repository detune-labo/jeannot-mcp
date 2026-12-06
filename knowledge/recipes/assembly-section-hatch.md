# Assembly section view on a drawing: unhatch shafts and standard parts, scale, move views, datums, BOM and balloons
Status: verified on SOLIDWORKS 2026 (34.0). Keywords / ES: vista de sección de ensamblaje, rayado, sin rayado, ejes y tornillería, lista de materiales, globos.

## Purpose
A clean assembly section when `CreateSectionViewAt5` ignores the components to exclude (shafts, keys, fasteners, bearings
must not be hatched in a section).

## Tested code (C# 5, sw_run)
- Section: select a sketch line in the parent view, then `DrawingDoc.CreateSectionViewAt5(x, y, 0, "A", options, null, 0)`
  (options: 1 = NotAligned, 4 = ChangeDirection). The excluded components are ignored (`GetExcludedComponents` = 0).
- Remove the hatch per face: loop over `View.GetFaceHatches()`; for each FaceHatch whose face belongs to a shaft, key,
  fastener or bearing:
  ```csharp
  fh.UseMaterialHatch = false;
  fh.HatchScope = 0;
  fh.HatchType = 1;   // None
  ```
  The face leaves `GetFaceHatches`, although reading `HatchType` back still gives 2.
- Scale: the section inherits the parent's scale. Set `UseSheetScale = 0; ScaleDecimal = s`. A scale change regenerates the
  hatching: apply the hatch removal again afterwards.
- Move a view by its outline centre (`View.Position` is not the outline centre):
  `ol = GetOutline(); p = Position; Position = { p[0] + (cx - (ol[0] + ol[2]) / 2), p[1] + (cy - (ol[1] + ol[3]) / 2) }`.
- Model to sheet coordinates: multiply a MathPoint by `View.ModelToViewTransform`.
- Datum tags: attached to a selected dimension, a tag jumps to x = 0. Select a model EDGE by sheet coordinates in the view
  instead, then `InsertDatumTag2`. Cylinder silhouettes are not selectable as EDGE: attach Gtol frames to the dimension
  (`Annotation.Select3`).
- Gtol symbols: `<GTOL-SRUN>` = circular runout, `<GTOL-TRUN>` = total runout (`<GTOL-CRUN>` is invalid).
- BOM: `InsertBomTable4` with the template `bom-material.sldbomtbt`; `TableAnnotation.Anchored = false` to move it.
- Balloons: `CreateBalloonOptions` + `InsertBOMBalloon2` with an edge of the component selected.
- PDF of every sheet: `sw_file save path=x.pdf` does it (it passes `ExportPdfData.SetSheets(swExportData_ExportAllSheets, sheetNames)`).

## Check
`sw_check` on the drawing reports dangling annotations on every sheet; `sw_view region=[...]` to read the hatching up close.
