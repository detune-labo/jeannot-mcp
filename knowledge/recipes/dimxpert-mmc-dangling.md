# DimXpert: frames with Ⓜ become dangling (error in the tree) when the feature loses its size tolerance or its symbols are edited
Status: verified on SOLIDWORKS 2026 (34.0). Keywords / ES: DimXpert, máximo material, MMC, marco colgado, error en el árbol, tolerancia de posición.

## Symptom
In the DimXpertManager a cylinder or a pattern shows a red arrow.
- `Annotation.IsDangling()` is true on its frame (⊥ or position with `<MOD-MMC>`).
- The frame disappears from `DimXpertPart.GetAnnotations()`.

## Verified causes
1. **The feature's size dimension was set to `swTolNONE`.** Ⓜ/Ⓛ require a size tolerance, so DimXpert invalidates the frame. Restoring the tolerance brings the frame back at once: `Tolerance.Type = swTolSYMMETRIC; SetValues(-x, x)`.
2. **`Gtol.SetFrameSymbols2` on a DimXpert frame grouped with its dimension** (⊥ and position) unlinks it.
3. **`dx.InsertGtol` on a cylinder** returns an empty, dangling frame. On a plane it works, with two problems:
   - `SetFrameValues2` with a decimal comma ("0,05") makes it dangle; with a point ("0.05") it does not.
   - The stored number is ×1000 (text "0.05" → Tolerance = 50). With "0.00005" the number is right but the text looks wrong.
4. **`SetFrameValues2` on grouped frames** does nothing (returns True).
5. **Running AutoDimensionScheme again on an existing scheme** duplicates features: another hole pattern on the same holes and another Ø dimension.

## Doing it right
Set the default values **before** the scheme, so frames are born with the right values and need no editing. Then regenerate.
The values are `swUserPreferenceDoubleValue_e` in meters:
```csharp
var ex = doc.Extension;
ex.SetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertGeometricPrimaryTolValue, 0, 0.00003);  // primary (flatness)
ex.SetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertGeometricSecondFeatureSizeTolValue, 0, 0.00005);  // secondary, of size (⊥)
ex.SetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertGeometricPositionTolValue, 0, 0.0003);   // position
ex.SetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertGeometricRunoutTolValue, 0, 0.0001);   // runout
ex.SetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertLocationDistanceTolUpperValue, 0, 0.0003); ex.SetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertLocationDistanceTolLowerValue, 0, -0.0003);  // distances ±
dx.DeleteAllTolerances(); /* datums with InsertDatum */ dx.AutoDimensionScheme(opt);
```
All DimXpert defaults: `sw_api_reflect name=swUserPreferenceDoubleValue_e filter=DimXpert`.

After that, these are the only safe edits:
- `SetFrameValues2` on runout and flatness (frames not grouped);
- deleting annotations;
- changing the tolerances of dimensions that do not carry Ⓜ.

Features controlled with Ⓜ must keep a size tolerance, also on the drawing.

Check with `an.IsDangling()` on every annotation.
Regenerating the scheme in the part drops the DimXpert dimensions imported into the drawing. Delete the dangling ones there and call `View.ImportAnnotations` again.

## Sources
Installed API help: IDimXpertPart (AutoDimensionScheme, InsertDatum, InsertGtol, DeleteAllTolerances), IGtol::SetFrameValues2 / SetFrameSymbols2,
IAnnotation::IsDangling, swUserPreferenceDoubleValue_e.
