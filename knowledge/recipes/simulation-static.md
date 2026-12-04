# Static study with SOLIDWORKS Simulation (add-in, fixture, pressure, mesh, run, results)
Status: verified on SOLIDWORKS 2026 (34.0). Keywords / ES: simulación, estudio estático, sujeción fija, presión, malla, von Mises, desplazamiento.

## 1. Load the add-in (it is often installed but off)
- `sw_addin` lists the add-ins with `[on]/[off]`; `sw_addin {"load":"Simulation"}` loads it. In scripts: `Sw.AddIn(swApp, "Simulation")`.
- Traps:
  - `ISldWorks.LoadAddIn` only accepts the **DLL path** (or `"MBD"`). With a GUID, ProgID or title it returns `swFileNotFound`, which looks like "not installed".
  - Simulation is COM-registered (ProgID `SldWorks.Simulation`, version-specific `SldWorks.Simulation.<SW major − 15>`, i.e. `.19` on 2026) but it appears in **none** of the registry `AddIns` keys. Its DLL is `<install>\Simulation\cosworks.dll`.
  - `GetAddInObject` returns null until the add-in is loaded.

## 2. Static study (C#, `sw_run`)
```csharp
var cw = ((SolidWorks.Interop.cosworks.CwAddincallback)Sw.AddIn(swApp, "Simulation")).CosmosWorks;
var sdoc = cw.ActiveDoc;                       // the active part/assembly
int err;
var study = sdoc.StudyManager.CreateNewStudy3("Static 1",
    (int)SolidWorks.Interop.cosworks.swsAnalysisStudyType_e.swsAnalysisStudyTypeStatic, 0, out err);   // 0 = solid mesh
// Material: assign it to the part (PartDoc.SetMaterialPropertyName2) and Simulation uses it;
// or per body: study.SolidManager.GetComponentAt(0, out err).GetSolidBodyAt(0, out err).SetLibraryMaterial(lib, name).
var lr = study.LoadsAndRestraintsManager;
lr.AddRestraint((int)SolidWorks.Interop.cosworks.swsRestraintType_e.swsRestraintTypeFixed, new object[] { fixedFace }, null, out err);
var pr = lr.AddPressure((int)SolidWorks.Interop.cosworks.swsPressureType_e.swsPressureTypeNormal, new object[] { loadedFace }, null, out err);
pr.PressureBeginEdit(); pr.Value = 1e5; pr.PressureEndEdit();   // Pa (see traps)
study.CreateMesh((int)SolidWorks.Interop.cosworks.swsLinearUnit_e.swsLinearUnitMillimeters, 2.5, 0.125);   // element size, tolerance
int run = study.RunAnalysis();                 // 0 = OK
var r = study.Results;
var vm = (object[])r.GetMinMaxStress((int)SolidWorks.Interop.cosworks.swsStressComponent_e.swsStressComponentVON, 0, 1, null,
    (int)SolidWorks.Interop.cosworks.swsStrengthUnit_e.swsStrengthUnitNewtonPerSquareMillimeter, out err);
var u = (object[])r.GetMinMaxDisplacement((int)SolidWorks.Interop.cosworks.swsDisplacementComponent_e.swsDisplacementComponentURES, 1, null,
    (int)SolidWorks.Interop.cosworks.swsLinearUnit_e.swsLinearUnitMillimeters, out err);
// both return [nodeOfMin, min, nodeOfMax, max]
```
Pick faces by geometry (`Face2.Normal`, `Face2.GetBox()`), not by names or screen points.

## Traps
- **Pressure units:** setting `Unit` to N/mm² and `Value = 0.1` produced results 10⁶ times too small. The value was taken as Pa. Give the value in **Pa** and keep `Unit = 0`.
- Always check the results against a hand calculation. Test case: a cantilever 100 × 20 × 10 mm in AISI 1020, fixed end, 0.1 MPa on the 20 mm face, w = 2 N/mm.
  - Beam theory: δ = wL⁴/8EI = 0.0750 mm, σ = 30.0 MPa.
  - Simulation, 2.5 mm mesh: URES 0.0748 mm, von Mises max 30.4 MPa.
- Stress at the fixed edge is a singularity. Refining the mesh makes it grow, so judge it with displacements and nominal sections.

## Sources
Installed API help: "Accessing SOLIDWORKS Add-in Objects" (programming guide), ISldWorks::LoadAddIn / GetAddInObject,
ICWStudyManager::CreateNewStudy3, ICWLoadsAndRestraintsManager::AddRestraint / AddPressure, ICWStudy::CreateMesh / RunAnalysis,
ICWResults::GetMinMaxStress / GetMinMaxDisplacement.
