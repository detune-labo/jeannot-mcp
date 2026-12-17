# Hole Wizard holes (clearance, drilled, counterbore, tapped)
Status: verified on SOLIDWORKS 2026 (34.0.0)
Keywords / ES: asistente para taladro, taladro de margen, taladro pasante, por todo, refrentado, avellanado, roscado, agujero.

## With sw_feature (one hole)
`sw_feature type=swFmHoleWzd select=[{type:'FACE', at:[x,y,z]}] calls=[{method:'InitializeHole', args:[2,8,144,'M8',1]}]`
puts the hole at the point given: on a planar face Jeannot selects the face by a ray landing on that point, so SOLIDWORKS
keeps it as the hole location (a face chosen by shape has no pick point: on a ring face the hole fell in the bore and
CreateFeature returned null). Check the location with the point of its location sketch. For several holes, add points to
that sketch (below) or pattern the hole (`swFmCirPattern`: the hole mark 4, the axis mark 1; with EqualSpacing, Spacing is
the TOTAL angle: 360deg for a full circle).

## Plain hole through all (clearance / drilled): use the definition, not HoleWizard5
```csharp
var fm = doc.FeatureManager;
var d = (WizardHoleFeatureData2)fm.CreateDefinition((int)swFeatureNameID_e.swFmHoleWzd);
d.InitializeHole((int)swWzdGeneralHoleTypes_e.swWzdHole,                          // 2
                 (int)swWzdHoleStandards_e.swStandardISO,                         // 8
                 (int)swWzdHoleStandardFastenerTypes_e.swStandardISOScrewClearances, // 144 ("Taladro de margen")
                 "M10", (int)swEndConditions_e.swEndCondThroughAll);              // 1
doc.ClearSelection2(true);
doc.Extension.SelectByRay(x, y, zAbove, 0, 0, -1, 0.0005, (int)swSelectType_e.swSelFACES, false, 0, 0); // face + location
Feature hole = fm.CreateFeature(d);   // "Taladro de margen para M10"; definition Type = swHoleThru (25), Ø11 normal fit
```
- **`HoleWizard5` returns null for a plain hole (`swWzdHole`) with `swEndCondThroughAll`**, whatever the diameter, depth,
  screw fit or drill angle (verified 15/12, 2026). The same call with `swEndCondBlind` works, and counterbore through all works.
  Changing a blind hole's `EndCondition` to through all afterwards leaves an inconsistent definition (Type stays
  swHoleBlind 22): do not use it.
- Blind plain hole: `HoleWizard5(2, 8, 144, "M10", 0, 0.011, depth, -1, 1 /*screw fit normal*/, 2.0594885 /*118°*/,
  -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, "", false, true, true, true, true, false)`, or the definition above with EndType 0.
- Counterbore: `HoleWizard5(0, 8, 139 /*ISO socket head cap*/, "M10", 1, …, -1 × 12, "", false, true, true, true, true, false)`.
- Value1..Value12 differ by hole type; the table is in the help: `sw_docs_read id=<HoleWizard5> section="Regular Holes and Straight Slots"`
  (and Counterbore…, Countersink…, Tap…). -1 = use the standard value.
- Sizes are the names shown in the dialog ("M10" for clearance and counterbore holes). Fastener types: `sw_api_reflect
  name=swWzdHoleStandardFastenerTypes_e`; check one made by hand with `GetDefinition()` (Type, Standard2, FastenerType2,
  FastenerSize, EndCondition).

## Location and several holes
- The pick point of the selected face becomes a point in the hole's **location sketch** (first sub-feature,
  `hole.GetFirstSubFeature()`); it is under-defined. Selecting two points on the same face still gives one hole.
- More holes of the same size: edit that sketch (`sk.Select2`, `doc.EditSketch()`), add points (`SketchManager.CreatePoint`),
  close it (`InsertSketch(true)`) and rebuild; every point is a hole of the same feature (verified).
- Then dimension every point to datums/edges or a pattern and check it is fully defined (recipe/sketch-fully-defined).
  On the drawing every hole must be located: a hole without its position dimensions is an unlocated hole.

## Sources
- Installed API help: IFeatureManager::HoleWizard5 (Remarks: hole types and Value1..12), IWizardHoleFeatureData2::InitializeHole,
  IFeatureManager::CreateDefinition / CreateFeature.
- Verified 15/12 on a 100×60×12 block, compared with a clearance hole made by hand in the Spanish UI.
