# TolAnalyst (tolerance stack-up of an assembly): what Jeannot can and cannot do
Seen on SOLIDWORKS 2026 (34.0). Keywords / ES: análisis de tolerancias, cadena de cotas, apilamiento, peor caso, RSS.

## The add-in
"SOLIDWORKS TolAnalyst" (`SwAddinTolAnalyst.dll`) is installed with SOLIDWORKS Premium and is often off.
`sw_addin load=TolAnalyst` loads it, and SOLIDWORKS then returns an add-in object (`Sw.AddIn(swApp, "TolAnalyst")`).
That object has **no documented API**: the installed API help has no TolAnalyst pages, only the user help
(`sw_docs_search query="TolAnalyst" scope=ui`: overview, creating a study, analyzing the results). Explore it with
`sw_inspect` if needed, but do not build on undocumented members.

## What works
1. **Prepare the parts** with DimXpert: datums and tolerances on every feature in the chain (TolAnalyst reads them).
   `sw_check` confirms that no DimXpert annotation dangles.
2. **Let the user create the study**: `sw_progress teach="Create a TolAnalyst study: measurement from <face> to <face>,
   assembly sequence <parts>, constraints"`. The call waits and returns what the journal recorded.
3. **Compute the chain yourself** as a check, or when the study cannot be made:
   - list the dimensions of the loop with their sign (+ when they open the gap, − when they close it);
   - nominal gap = Σ signed nominals;
   - worst case: ± Σ |tolerance_i| (half-ranges of each dimension);
   - statistical (RSS): ± √(Σ tolerance_i²), valid with many independent, centered dimensions;
   - with limit dimensions, use the mean value and half the range.
   Report the minimum and maximum gap and which dimension contributes most (largest tolerance_i² share).

## Report
Write the chain as a table (dimension, nominal, ±tol, sign, source part) next to the result, so the user can check every
contribution against the drawing.
