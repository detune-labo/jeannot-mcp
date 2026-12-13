# Sheet metal: base flange (open/closed profile), multibody, normal cuts, unfolding check
Status: verified on SOLIDWORKS 2026 (34.0.0) — 5-body part, all bodies unfold
Keywords / ES: chapa metálica, brida base, perfil abierto, perfil cerrado, cuerpos múltiples, corte normal, desplegar.

## Base flange (2026 API: CreateDefinition + CreateFeature)
`InsertSheetMetalBaseFlange2` is superseded. With sw_feature:
```json
{"type":"swFmBaseFlange","select":[{"name":"Profile"}],
 "calls":[{"method":"GetCustomBendAllowance","save":"cba"}],
 "set":{"D1EndConditionType":"swEndCondBlind","D1EndConditionDistance":"300mm","OverrideDefaultSheetMetalParameters":true,
        "Thickness":"1.6mm","BendRadius":"1.6mm","ReverseThickness":true}}
```
In C# (official example "Create Base Flange Feature (C#)"):
```csharp
sketch.Select2(false, 0);
var bf = (BaseFlangeFeatureData)doc.FeatureManager.CreateDefinition((int)swFeatureNameID_e.swFmBaseFlange);
var cba = (CustomBendAllowance)bf.GetCustomBendAllowance();
cba.Type = (int)swBendAllowanceTypes_e.swBendAllowanceKFactor; cba.KFactor = 0.5;
bf.D1EndConditionType = (int)swEndConditions_e.swEndCondBlind;
bf.D1EndConditionDistance = depth;        // open profile: length of the sheet. Closed profile: ignored (flat plate)
bf.ReverseDirection = false;              // side the depth grows to
bf.OverrideDefaultSheetMetalParameters = true;
bf.Thickness = 0.0016; bf.BendRadius = 0.0016;
bf.ReverseThickness = true;               // side of the thickness relative to the sketch line
bf.Initialize(false, false, cba, false, (int)swSheetMetalReliefTypes_e.swSheetMetalReliefRectangular, true, 0.5, 0, 0);
var f = doc.FeatureManager.CreateFeature(bf);
```
- An **open profile with arcs and sharp corners** gives one rolled sheet with bends that unfolds — one part instead of several welded ones.
- Sketching the **inner face** with `ReverseThickness = true` gave exact results; sketching the outer face with the thickness inwards
  shifted a flange by one thickness at the bend.
- Always verify with the body box (`Body2.GetBodyBox()`); if the side is wrong, delete and retry with ReverseDirection/ReverseThickness flipped.

## Multibody
- Every new base flange creates **another sheet-metal body** (its own Sheet-Metal, Flat-Pattern and cut-list folder).
- Mirror bodies: bodies mark 256 + plane mark 2 → `InsertMirrorFeature2(true, false, false, false, swFeatureScope_AllBodies)`.

## Cuts
- `FeatureCut4(..., NormalCut = true (18th), ...)`: cut normal to the sheet (what a laser/punch can make on the blank).
- Window on a rolled zone: sketch on a perpendicular plane, blind cut that crosses only one side.

## Traps
1. **The flat pattern is always the last feature** of a sheet-metal part: take the new sketch with `Sw.ActiveSketch(doc)` before
   `InsertSketch(true)`, never "the last feature".
2. Sketching on a plane that contains model faces adds coincidences with their edges (over-defined, distorted): sketch with inference
   off (`sw_sketch` / `Sw.Quiet`) and tie to the origin explicitly.
3. Offset planes (`InsertRefPlane(swRefPlaneReferenceConstraint_Distance, d, …)`) may land on the negative side: read the plane
   origin (`RefPlane.Transform.ArrayData[9..11]`) and redo with `| OptionFlip`.

## Manufacturability check
`sw_check unfold=true` unsuppresses each Flat-Pattern, rebuilds, reports whether it unfolds, and restores it.
If a sheet does not unfold it cannot be cut from a blank: redesign.

## Sources
- Installed API help: "Create Base Flange Feature Example (C#)", IBaseFlangeFeatureData, IFeatureManager::CreateDefinition / CreateFeature,
  IFeatureManager::InsertMirrorFeature2 (marks: features 1, faces 128, bodies 256, plane 2), ISketchRelationManager::GetRelations.
