# DimXpert turned part to an IRAM/ISO drawing: separate bore sizes, frames attached to dimension lines, datum tags that do not flip
Status: verified on SOLIDWORKS 2026 (34.0), Spanish UI, flange with a stepped bore. Keywords / ES: DimXpert, refrentado, agujero compuesto, marco de tolerancia en plano, coma decimal IRAM, dato B, cota límite.
See also recipe/dimxpert-gtol-api-limits (what survives a reopen).

## Model (DimXpert)
- The turned auto scheme recognizes a stepped bore Ø36→Ø20 as a **counterbore compound hole**: ONE callout where Ø, depth
  and through-Ø share one tolerance (setting one overwrites the others). Fix: delete the callout (deleting one item deletes
  the three), then select each cylindrical face and `dx.InsertSizeDimension(op)` with `op.FeatureSelectorOptions = new int[]{0}`.
  It returns False but creates the diameter on that cylinder.
- `InsertLocationDimension` between the pilot end face and the bottom of that bore gives an **angle (90°/270°)** on the
  compound hole. Delete it and put the depth on the drawing.
- `dx.InsertGtol(Position)` on the thread cylinder worked (not dangling, feature = the cylinder), but `SetFrameSymbols2` is
  ignored (no Ⓜ) and "B<MOD-MMC>" is stripped.
- `SetFrameValues2` on a DimXpert frame stores the number ×1000 (`IDimXpertTolerance.Tolerance` = 100 for "0.1"), also on auto
  frames: the text is right, the MBD value is wrong. Set the defaults before the scheme instead.
- Pick a plane face for a frame away from holes: a point at r = 40 on a flange with holes on PCD 86 hit the hole pattern.
- Limit tolerances: `Tolerance.Type = swTolLIMIT` + `SetValues(lo, hi)` + `SetPrecision3(2,2,2,2)` **in the part**.
  A symmetric ±0.065 at 2 decimals displays ±0.07: use limits.

## Drawing
- `View.ImportAnnotations(false,false,true,false,false)` brought the sizes, datums B and C and some frames. Missing: plane
  datum A, flatness, parallelism (other annotation-view direction). Two frames landed at random sheet points.
- IRAM decimal comma: `SetUserPreferenceInteger(swGtolDecimalSeparatorType, 0, 1)` affects drawing frames only. Imported
  DimXpert frames keep the point: delete them and use drawing frames (`doc.InsertGtol()`,
  `SetFrameSymbols2(1, sym, dia, "<MOD-MMC>", ...)`, `SetFrameValues2(1, "0,08", "", "A", "C<MOD-MMC>", "")`).
  The datum MMC goes in the value string (the DatumMC arguments are ignored).
- **Frame attached to a dimension:** `Annotation.Select3` + `InsertGtol` gives a leader to the sheet origin. Use
  `SelectByID2("", "DIMENSION", x, y, 0, …)` with a point ON a dimension line instead. The lines come from
  `DisplayDimension.GetDisplayData()` → `GetLineAtIndex3(i)`: `[?,?,?,?, x1,y1,z1, x2,y2,z2]` in sheet meters. Diameter
  dimensions with the arrows outside have no line between the arrows: pick a point on the outer stubs.
  Diameters stacked side by side in a section share arrow stubs: the shortest line of the Ø31,7 picked the Ø35,75.
  Picking at the dimension text (`Annotation.GetPosition()`) selected the right one. Always compare the selected
  dimension's value with the one you meant before `InsertGtol`.
- An imported datum tag on a diameter dimension **flips side at each rebuild**. Delete it in the drawing (the model datum
  stays) and insert `doc.InsertDatumTag2()` with the dimension selected at a line point, then `SetLabel("B")`.
- Bolt circle: select two opposite hole edges, `AddDimension2`, prefix `<MOD-DIAM>`, `Tolerance.Type = swTolBASIC`.

## Traps
- After editing DimXpert dimensions and datums from the drawing, the part reached a state where every native save failed
  (error 1, a 0-byte file was written) and `ForceRebuild3` threw RPC_E_SERVERFAULT; STEP export still worked. Recovery: close
  without saving, reopen, redo the edits **in the part** and save after each step.
- SOLIDWORKS keeps handles on files of failed saves until it exits, and a PDF open in a viewer makes the next export fail with
  swGenericSaveError: `sw_file save` names the cause.
