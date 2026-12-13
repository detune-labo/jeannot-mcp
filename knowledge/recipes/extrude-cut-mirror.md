# Extrude, cut, mirror features and bodies
Status: verified on SOLIDWORKS 2026 (34.0.0)
Keywords / ES: extruir saliente, corte extruido, simetría de operaciones, simetría de cuerpos, cuerpos.

## Boss extrude — IFeatureManager.FeatureExtrusion3 (23 args)
With sw_call only the relevant ones are needed (the rest default to 0/false and are listed):
```json
{"target":"doc/FeatureManager","method":"FeatureExtrusion3","select":[{"name":"Profile"}],
 "args":{"Sd":true,"T1":"swEndCondMidPlane","D1":"12mm","Merge":true,"UseFeatScope":true,"UseAutoSelect":true}}
```
C#: `fm.FeatureExtrusion3(true,false,false,(int)swEndConditions_e.swEndCondBlind,0, depth,0, false,false,false,false,0,0, false,false,false,false, true,true,true, 0,0,false)`.
- A profile with an outer loop and inner circles gives the body with its holes in one feature.

## Cut extrude — IFeatureManager.FeatureCut4 (27 args)
- `NormalCut` (18th) only for sheet metal. If the cut returns null it is usually the direction: `Flip = true` (2nd argument).
- `T1 = swEndCondThroughAll` for through cuts; `swEndCondThroughAllBoth` for both sides.

## Mirror — IFeatureManager.InsertMirrorFeature2
- Features: select them with mark 1, the plane/face with mark 2, then `InsertMirrorFeature2(false,false,false,false, swFeatureScope_AllBodies)`.
- Bodies: select bodies with mark 256 (`Body2.Select2(true, selData)`), plane mark 2, first argument `true`.

## Patterns
- `sw_feature type=swFmLPattern` / `swFmCirPattern`: select the direction edge/axis (mark 1) and the features (mark 4), then set
  `D1Spacing`, `D1TotalInstances`… on the definition. Inspect a manual pattern with `sw_inspect target=def:LPattern1` to see every property.

## Sources
- Installed API help: IFeatureManager::FeatureExtrusion3, FeatureCut4, InsertMirrorFeature2, ILinearPatternFeatureData,
  swEndConditions_e, swStartConditions_e.
