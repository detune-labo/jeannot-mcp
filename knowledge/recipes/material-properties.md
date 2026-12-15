# Material and custom properties
Status: verified on SOLIDWORKS 2026 (34.0.0)
Keywords / ES: material, asignar material, propiedades personalizadas, densidad, masa.

## Material
```csharp
string applied = Sw.Material(doc, "AISI 1045 Steel, cold drawn");   // English or UI-language name; checked; throws if not applied
// or through the tool: sw_call method=SetMaterialPropertyName2 args={ConfigName:"", Database:"SOLIDWORKS Materials", Name:"..."}
```
- `SetMaterialPropertyName2` only accepts the name **in the UI language** (es: "AISI 1045 Acero estirado en frío"). Any other
  name, English included, **keeps the previous material and reports nothing** (verified 15/12 on 2026 in Spanish).
- `Sw.Material` (and `sw_call SetMaterialPropertyName2`, which goes through it) finds the name in the installed databases
  (`lang\<language>\sldmaterials\*.sldmat`), translates an English name through the English database (same position and
  matid), applies it, reads it back, and fails with the closest names when the material does not exist.
- A trade or national designation that is not in the database (SAE 1045, IRAM-IAS U500-…, F-114) is not substituted silently:
  ask, or use the equivalent and report it as an assumption; put the designation the drawing must show in a custom property.
- First argument = configuration ("" = all/active).

## Custom properties
```csharp
var cpm = doc.Extension.get_CustomPropertyManager("");          // "" = file; a config name = configuration-specific
cpm.Add3("Description", (int)swCustomInfoType_e.swCustomInfoText, "Bracket", (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
cpm.Add3("Material", (int)swCustomInfoType_e.swCustomInfoText, "\"SW-Material@Part1.SLDPRT\"", (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
string val, resolved; bool wasResolved, linked; cpm.Get6("Material", false, out val, out resolved, out wasResolved, out linked);
```
- Linked values (`"SW-Material@file"`, `"SW-Mass@file"`) contain the **file name**: write them after saving with the final name.

## Saving
- `doc.Extension.SaveAs(path, swSaveAsCurrentVersion, swSaveAsOptions_Silent, null, ref err, ref warn)`.
  SOLIDWORKS cannot save to an older version: share STEP/Parasolid with users of older releases.

## Sources
- Installed API help: IPartDoc::SetMaterialPropertyName2, ICustomPropertyManager::Add3 / Get6, IModelDocExtension::SaveAs.
