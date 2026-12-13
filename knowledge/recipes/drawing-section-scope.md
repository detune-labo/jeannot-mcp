# Assembly section view: section scope (shafts, keys, fasteners not cut), auto hatch, arrow side, label
Status: verified on SOLIDWORKS 2026 (34.0), Spanish UI, 09/12/2026. Keywords / ES: alcance de sección, excluir componentes, corte de conjunto, no se cortan, rayado automático, sentido de las flechas, CORTE A-A.

## Purpose
Assembly sections where shafts, keys and fasteners stay whole (ISO 128-44 / IRAM 4507: not cut lengthwise), adjacent parts
are hatched differently and the arrows point the right way for the projection method. Criteria: guide/drafting-views-sections,
"Sections and cuts".

With Jeannot 0.3.1 or later this is `sw_drawing section` (`exclude=`, `fasteners`, `autohatch`): use the tool; the code
below is what it does, for other cases.

## Tested code (C# 5, sw_run)
```csharp
// after drawing the cutting line in the parent view and selecting it
var sv = dwg.CreateSectionViewAt5(x, y, 0, "A", 0, new object[0], 0); // NOT null: an assembly section made with null comes out uncut
dwg.EditSheet();
var sec = (DrSection)sv.GetSection();
var list = new List<System.Runtime.InteropServices.DispatchWrapper>();
foreach (DrawingComponent dc in (object[])parentView.RootDrawingComponent.GetChildren())
    if (dc.Component.Name2.StartsWith("Shaft")) list.Add(new System.Runtime.InteropServices.DispatchWrapper(dc.Component));
sec.SetExcludedComponents(list.ToArray());   // typed DispatchWrapper[]; an object[] returns False
sec.SetAutoHatch(true);
sec.ExcludeFasteners = false; doc.EditRebuild3();  // the view is redrawn only when one of its own settings changes
sec.ExcludeFasteners = true;  doc.EditRebuild3();
```
- Arrow side: `sec.GetArrowInfo()` = per arrow tail x,y,z then head x,y,z (m; the head touches the cutting line).
  First angle (ISO-E): the arrows point to where the section lies, i.e. (head - tail)·(sectionCentre - head) > 0; otherwise
  `sec.SetReversedCutDirection(!sec.GetReversedCutDirection())`, rebuild and move the view back to its place.
- Label "CORTE A-A" (IRAM 4507; a Spanish SOLIDWORKS writes "SECCIÓN"): document toggle
  `swDetailingSectionViewLabels_PerStandard = false`, integer `swDetailingSectionViewLabels_Name = swDetailingViewLabelsName_custom`,
  string `swDetailingSectionViewLabels_CustomName` (option `swDetailingSectionView`) = "CORTE".

## Traps
- `ExcludeFasteners` only knows Toolbox parts or parts with the custom property `IsFastener=1`; workspace copies of Toolbox
  masters (recipe/toolbox-parts-from-master, `ToolboxPartType=0`) need `IsFastener=1`.
- `SetDontCutAllInstances` wants the old Component type and returns False: not useful.
- `ISectionViewData` is for 3D section views in the model, not for drawings.
- If the scope cannot be used (an older section made with `null`), recipe/assembly-section-hatch removes the hatch face by face.

## Check
`sw_view region=[...]` on the section: excluded parts whole, no hidden edges, arrows towards the section, label CORTE A-A.
