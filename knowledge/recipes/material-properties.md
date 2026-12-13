# Material and custom properties
Status: verified on SOLIDWORKS 2026 (34.0.0)
Keywords / ES: material, asignar material, propiedades personalizadas, densidad, masa.

## Material
```csharp
((PartDoc)doc).SetMaterialPropertyName2("", "SOLIDWORKS Materials", "Plain Carbon Steel");
string db; string name = ((PartDoc)doc).GetMaterialPropertyName2("", out db);
```
- Database `"SOLIDWORKS Materials"`. English names are accepted in any UI language; the part then shows the localized name
  (es: "Plain Carbon Steel" → "Acero al carbono no aleado"). "AISI 1020" keeps its name.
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
