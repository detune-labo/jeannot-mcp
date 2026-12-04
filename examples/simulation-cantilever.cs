// Static study of a cantilever, checked against beam theory (needs a license that includes SOLIDWORKS Simulation).
// Run on a new part: bin\jeannot.exe --run examples\simulation-cantilever.cs
// Bar 100 x 20 x 10 mm, AISI 1020, fixed at x = 0, 0.1 MPa on the top face (w = 2 N/mm).
// Beam theory: deflection wL^4/8EI = 0.0750 mm, bending stress 6M/bh^2 = 30.0 MPa.
var sm = doc.SketchManager;
Sw.Plane(doc, "front").Select2(false, 0);
sm.InsertSketch(true);
using (new Sw.Quiet(swApp)) sm.CreateCornerRectangle(0, 0, 0, Sw.Mm(20), Sw.Mm(10), 0);
sm.InsertSketch(true);
doc.FeatureManager.FeatureExtrusion3(true, false, false, 0, 0, Sw.Mm(100), 0, false, false, false, false, 0, 0,
    false, false, false, false, true, true, true, 0, 0, false);
((PartDoc)doc).SetMaterialPropertyName2("", "SOLIDWORKS Materials", "AISI 1020");

// Faces by geometry: the extrusion runs along the front plane normal.
var body = Sw.Bodies(doc)[0];
var box = (double[])body.GetBodyBox();
int ax = 0; for (int i = 1; i < 3; i++) if (box[i + 3] - box[i] > box[ax + 3] - box[ax]) ax = i;        // length axis
int th = -1; for (int i = 0; i < 3; i++) if (i != ax && Math.Abs(box[i + 3] - box[i] - 0.010) < 1e-6) th = i; // 10 mm axis
Face2 fixedFace = null, topFace = null;
foreach (Face2 f in (object[])body.GetFaces())
{
    var n = (double[])f.Normal; var b = (double[])f.GetBox();
    if (Math.Abs(Math.Abs(n[ax]) - 1) < 1e-6 && Math.Abs(b[ax] - box[ax]) < 1e-6) fixedFace = f;
    if (Math.Abs(n[th] - 1) < 1e-6) topFace = f;
}

var cw = ((SolidWorks.Interop.cosworks.CwAddincallback)Sw.AddIn(swApp, "Simulation")).CosmosWorks;
int err;
var study = cw.ActiveDoc.StudyManager.CreateNewStudy3("Cantilever", (int)SolidWorks.Interop.cosworks.swsAnalysisStudyType_e.swsAnalysisStudyTypeStatic, 0, out err);
var lr = study.LoadsAndRestraintsManager;
lr.AddRestraint((int)SolidWorks.Interop.cosworks.swsRestraintType_e.swsRestraintTypeFixed, new object[] { fixedFace }, null, out err);
var pr = lr.AddPressure((int)SolidWorks.Interop.cosworks.swsPressureType_e.swsPressureTypeNormal, new object[] { topFace }, null, out err);
pr.PressureBeginEdit(); pr.Value = 1e5; pr.PressureEndEdit();                        // Pa
study.CreateMesh((int)SolidWorks.Interop.cosworks.swsLinearUnit_e.swsLinearUnitMillimeters, 2.5, 0.125);
P("run " + study.RunAnalysis());
var u = (object[])study.Results.GetMinMaxDisplacement((int)SolidWorks.Interop.cosworks.swsDisplacementComponent_e.swsDisplacementComponentURES, 1, null,
    (int)SolidWorks.Interop.cosworks.swsLinearUnit_e.swsLinearUnitMillimeters, out err);
var s = (object[])study.Results.GetMinMaxStress((int)SolidWorks.Interop.cosworks.swsStressComponent_e.swsStressComponentVON, 0, 1, null,
    (int)SolidWorks.Interop.cosworks.swsStrengthUnit_e.swsStrengthUnitNewtonPerSquareMillimeter, out err);
P(string.Format(System.Globalization.CultureInfo.InvariantCulture, "URES max {0:0.0000} mm (theory 0.0750) | von Mises max {1:0.0} MPa (theory 30.0)",
    System.Convert.ToDouble(u[3]), System.Convert.ToDouble(s[3])));
