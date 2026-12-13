# API basics: units, connection, templates, views, dimensions input, C# 5
Status: verified on SOLIDWORKS 2026 (34.0.0), Spanish UI
Keywords / ES: conceptos básicos de la API, unidades, metros, radianes, plantillas, conexión, C# 5, ingreso de cotas.

## Rules
- **Units are always meters and radians** in the API, whatever the document units. `Sw.Mm(x)`, `Sw.In(x)`, `Sw.Deg(x)`, `Sw.U("20mm")`.
- **Templates:** `Sw.New(swApp, "part", "mm")` uses the default template from Tools > Options > Default Templates
  (`swDefaultTemplatePart/Assembly/Drawing`). Template orientation varies: some company templates have the Front plane normal to X.
  Always check with `sw_view view=grid` (or the normal of the plane) before reasoning about "up".
- **Base planes by position** (`Sw.Plane(doc, 0|1|2)` = Front, Top, Right) — names are localized
  (es: Alzado, Planta, Vista lateral; de: Ebene vorne…).
- **Named views:** `ShowNamedView2("*Front", -1)` fails in non-English UIs. Use the `swStandardViews_e` id: `ShowNamedView2("", 1)`
  front … `7` isometric.
- **Before adding dimensions from code** turn off `swInputDimValOnCreate`, otherwise the Modify dialog blocks the call
  (`Sw.Quiet` does it and restores it).
- **Selection marks:** operations that take several kinds of input distinguish them by mark (`SelectData.Mark` or the 2nd argument
  of `Feature.Select2`). The method's help page lists them under Remarks.
- **C# 5** (the compiler shipped with Windows): no `$"..."`, `?.`, `nameof`, expression-bodied members or `out var`.
- **Connection:** `Marshal.GetActiveObject("SldWorks.Application")`; when Jeannot starts SOLIDWORKS it sets `Visible = true` and
  `UserControl = true` so it stays open afterwards.
- **Rebuild check:** `doc.Extension.GetWhatsWrongCount()`; `GetWhatsWrong(out…)` returns true when it ran, not when there are errors.

## Sources
- Installed API help: ISldWorks::UserControl, IModelDoc2::ShowNamedView2, swStandardViews_e, swUserPreferenceToggle_e,
  IModelDocExtension::GetWhatsWrongCount (https://help.solidworks.com/2026/english/api/sldworksapi/).
