# Assemblies: insert components, fix the base, mates chosen by geometry, interference check
Status: verified on SOLIDWORKS 2026 (34.0.0)
Keywords / ES: ensamblaje, insertar componentes, relaciones de posición, coincidente, concéntrica, componente fijo, interferencias.

**Use the tool first:** `sw_mate` (insert / add / list / delete; guide/usage §1e2) does all of this without code. The
API below is for what it does not cover (gear, cam, screw mates…).

Only the base part (the first component) is fixed; every other component is placed with mates, never fixed where it landed.

## Insert
```csharp
int e = 0, w = 0;
swApp.OpenDoc6(partPath, (int)swDocumentTypes_e.swDocPART, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w); // must be loaded first
var asmDoc = Sw.New(swApp, "assembly", "mm");
var asm = (AssemblyDoc)asmDoc;
var c = asm.AddComponent5(partPath, (int)swAddComponentConfigOptions_e.swAddComponentConfigOptions_CurrentSelectedConfig, "", false, "", x, y, z);
if (!c.IsFixed()) { c.Select4(false, null, false); asm.FixComponent(); }   // the base component must be fixed
```
- **`AddComponent5` returns null if the document is not loaded in memory**: open it first (it can stay invisible).
- The insertion point is where the component's **bounding-box center** lands, not its origin.
- The first component inserted through the API may already be fixed; check `IsFixed()`.

## Mates — select faces by geometry, not by pick points
Pick points (`SelectByID2("", "FACE", x, y, z…)`) depend on where the component landed. Find the face on the component's body:
```csharp
Func<Component2, Func<Face2, bool>, Face2> face = (comp, test) => {
    foreach (Body2 b in (object[])comp.GetBodies2((int)swBodyType_e.swSolidBody))
        foreach (Face2 f in (object[])b.GetFaces()) if (test(f)) return f;
    return null; };
Func<Face2, double> radius = f => { var s = (Surface)f.GetSurface(); return s.IsCylinder() ? ((double[])s.CylinderParams)[6] : -1; };
var hole = face(plate, f => Math.Abs(radius(f) - 0.010) < 1e-6);
var pin  = face(bolt,  f => Math.Abs(radius(f) - 0.0099) < 1e-6);
asmDoc.ClearSelection2(true);
Sw.Select(asmDoc, hole, false, 1); Sw.Select(asmDoc, pin, true, 1);
int err;
var mate = asm.AddMate5((int)swMateType_e.swMateCONCENTRIC, (int)swMateAlign_e.swMateAlignALIGNED, false,
    0, 0, 0, 0, 0, 0, 0, 0, false, false, 0, out err);          // err: swAddMateError_e
```
- Faces from `Component2.GetBodies2` are already in assembly context (selectable directly).
- Planar faces: test `Face2.Normal` (component-local direction).
- Gear / rack / cam / screw mates: `AddMate5` with the mate type and `GearRatioNumerator/Denominator`, or `CreateMateData(type)` →
  `*MateFeatureData` → `CreateMate` (`sw_api_reflect name=IGearMateFeatureData`).

## Check
`sw_check interference=true`: fixed/under-defined component counts and interferences (coincident faces are not counted).
Fasteners: a Toolbox nut's hole is the tap-drill size, so a nut on its bolt overlaps along the thread. With
`IInterferenceDetectionMgr.CreateFastenersFolder = true`, `IInterference.IsFastener` marks those; `sw_check` lists them apart.
A rotating part legitimately stays under-defined (one free rotation).

## Sources
- Installed API help: IAssemblyDoc::AddComponent5, FixComponent, AddMate5, swMateType_e, swAddMateError_e, IInterferenceDetectionMgr.
