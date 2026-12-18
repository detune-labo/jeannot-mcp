# Toolbox standard parts (bearings, bolts, nuts, washers, keys) as workspace copies of the Toolbox masters
Status: verified on SOLIDWORKS 2026 (34.0). Keywords / ES: Toolbox, piezas normalizadas, rodamiento, tornillo, tuerca, arandela, chaveta, maestro.

## First: is Toolbox on?
`sw_addin` lists "SOLIDWORKS Toolbox Library" and "SOLIDWORKS Toolbox Utilities" (registered under HKLM Classes\CLSID with a
path relative to the install folder; older Jeannot versions did not find them). `[on]` = loaded. If it is off:
`sw_addin load="SOLIDWORKS Toolbox Library"` (+ `startup:true` to load it at every start).
The Toolbox API only covers the library administration and PDM: it cannot insert "a bolt of size X". Smart Fasteners have no API.
So, with or without the add-in, a part of a given size is made from its master, or the user drags it in (`sw_progress teach=`).

## Where
- `swApp.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swHoleWizardToolBoxFolder)` gives the language
  folder of the Toolbox data, e.g. `C:\SOLIDWORKS Data (2)\lang\english` (the data folder name varies between installations).
- Size tables: `swbrowser.sldedb` (SQLite) in that language folder: query the size rows of the part for the parameter values.
- Masters: two levels up, `<data folder>\browser\<standard>\<category>\...\*.sldprt`.

## With Jeannot 0.3.0 or later: `sw_toolbox`
`sw_toolbox action=browse query=6005` → `action=sizes standard=ISO part=…` → `action=make … size=… Length=…`
(guide/usage section 1e). It does every step below: values from the size tables, one configuration per size in one
workspace copy per type, master never saved, rebuild check, optional insertion into an assembly.

## Tested procedure by hand (C# 5, sw_run), for older versions or a master the tool cannot drive
1. `swApp.OpenDoc6(master, swDocPART, swOpenDocOptions_ReadOnly | Silent, "", ref e, ref w)`.
2. For each driving dimension: `((Dimension)doc.Parameter("D1@<sketch>")).SetSystemValue3(value_m, swSetValue_InThisConfiguration, null)`.
   Sketch names are translated: read them with `sw_tree`, do not guess "Sketch1".
3. `doc.EditRebuild3()`; save a copy in the workspace with `Extension.SaveAs(dest, 0, swSaveAsOptions_Copy | Silent, ...)`.
4. Close the master without saving. Open the copy and set `ToolboxPartType = 0` (a normal part), so it never edits the master.
5. Open the copy with OpenDoc6 before `AddComponent5` in an assembly.

## Traps
- **Never save the master.** Open it read-only.
- Some masters are driven by equations: check the equations first.
- **A size that does not rebuild (`SKETCH NoSolution` in the head sketch, box still at the master's default size)
  while the same make worked before:** seen 17/12 after a long SOLIDWORKS session, on ISO 4014: even 36 -> 30 across
  flats failed, by hand too, and the equation-driven dimensions kept their old values. Restarting SOLIDWORKS cleared it
  (integration 174/174 again). Before suspecting the master or the tool, close the documents and ask the user to restart
  SOLIDWORKS.
