# Configurations: per-configuration values, design tables, export per configuration
Status: verified on SOLIDWORKS 2026 (34.0.0)
Keywords / ES: configuraciones, tabla de diseño, familia de piezas, variantes, valores por configuración, exportar.

## Per-configuration values through the API (reliable)
```csharp
var cm = doc.ConfigurationManager;
cm.AddConfiguration2("Size-12", "comment", "", 0, "", "", true);
var only = new[] { "Size-12" };
((Dimension)doc.Parameter("A@Profile")).SetSystemValue3(0.0524, (int)swSetValueInConfiguration_e.swSetValue_InSpecificConfigurations, only);
doc.Extension.get_CustomPropertyManager("Size-12").Add3("Description", (int)swCustomInfoType_e.swCustomInfoText, "…", 1);
doc.ShowConfiguration2("Size-12"); doc.ForceRebuild3(false);
```
SOLIDWORKS lists the values that change per configuration in its native configuration table (no Excel needed).

## Excel design table — trap
- `IModelDoc2::InsertFamilyTableOpen(xlsx)` uses the running Excel. With an **unlicensed / reduced-functionality Excel** it returns
  true but reads only column A: `IDesignTable.LastError = swDTblTableIsEmpty (24)`; `EditTable2` + `SetEntryText` write nothing.
  It can also hang SOLIDWORKS waiting for Excel. Use per-configuration values instead and keep the .xlsx for manual insertion.
- Layout (user help "Preparing the Microsoft Excel File"): parameters in row 2 from B2 (`Dim@Sketch`, `Dim@Feature`, `$PRP@Property`),
  configuration names in column A from A3, values below. No empty header cells in between.

## Checks per configuration
- `ShowConfiguration2` + `ForceRebuild3`, then `GetWhatsWrongCount()` and `GetPartBox(true)`.

## STEP per configuration
`ShowConfiguration2(cfg)` then `SaveAs(path.step, …, swSaveAsOptions_Silent | swSaveAsOptions_Copy)` — exports the active configuration
(or `sw_file action=save path=X.step copy=true`).

## Sources
- Installed API help: IModelDoc2::InsertFamilyTableOpen, IDesignTable, swDesignTableErrors_e, IConfigurationManager::AddConfiguration2,
  IDimension::SetSystemValue3.
- User help: https://help.solidworks.com/2021/english/swconnected/swdotworks/t_preparing_excel_file.htm
