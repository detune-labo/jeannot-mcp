# Title block (IRAM 4508 / ISO 7200) filled through custom properties
Status: verified on SOLIDWORKS 2026 (34.0), Spanish UI, A3 ISO sheet format. Keywords / ES: rótulo, cuadro de rotulación, IRAM 4508, formato de hoja, propiedades personalizadas, material, escala.

## Purpose
Fill the title block of a drawing without editing the sheet format: its notes are linked to custom properties.
SOLIDWORKS ships no IRAM format; the ISO A3 format of the installation follows ISO 7200, equivalent to IRAM 4508
(name, number, material, scale, projection, author, date, revision).

## See what the format links
The notes of the sheet format are in the sheet view (first item of each sheet in `DrawingDoc.GetViews()`), mixed with the
sheet's own notes. `GetText()` gives the resolved text ("ESCALA:1:2"); `PropertyLinkedText` gives the link
(`ESCALA:$PRP:"SW-Sheet Scale"`). List the linked ones with their position (sheet mm):
```csharp
foreach (object[] sheet in (object[])((DrawingDoc)doc).GetViews())
    foreach (Note n in (object[])((View)sheet[0]).GetNotes() ?? new object[0])
        if (n.PropertyLinkedText.Contains("$PRP"))
        { var p = (double[])n.GetTextPoint2(); P(Math.Round(p[0]*1000) + "," + Math.Round(p[1]*1000) + " : " + n.PropertyLinkedText + " => " + n.GetText()); }
```
In the A3 ISO format of a Spanish install the links were:
- `$PRP:"..."`: properties of the **drawing**, e.g. `DrawnBy`, `DrawnDate`, `CheckedBy`, `EngineeringApproval`,
  `QAApproval`, `Revision`, and the sheet scale `$PRP:"SW-Sheet Scale"`;
- `$PRPSHEET:"..."`: properties of the **model shown in the sheet**, e.g. `Material`, `Finish`, `Weight`.

## Fill it
```csharp
var cpm = doc.Extension.get_CustomPropertyManager("");           // drawing
cpm.Add3("Title", (int)swCustomInfoType_e.swCustomInfoText, "BRIDA", (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
cpm.Add3("DrawnBy", (int)swCustomInfoType_e.swCustomInfoText, "<author>", (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
// Revision, DrawnDate, COMPANYNAME… the same way
```
Material and weight come from the **part**: set the material on the part (recipe/material-properties) and, if the part
has no `Material` property, add it there linked to the material: value `"SW-Material@<part file>"` with the quotes
(`Get6` then resolves it to the material name, e.g. `"SW-Material@Brida.SLDPRT"` → `AISI 1020`).
The linked value is the **library name**: when it carries a suffix ("6061-T6 (SS)") or differs from the designation the
user wrote ("Acero SAE 1020" against the library's "AISI 1020"), write the designation as plain text in the part's
`Material` property instead of the link.
`doc.ForceRebuild3(false)` and check with `sw_view region=[...]` on the title block.

## Traps
- Property names are the ones in the note text, case included; the format's own names may be English in a localized install.
- An empty property shows nothing, not an error: read the title block back with `sw_view` before exporting.
- `sw_measure` on a drawing lists its properties and sheets.
