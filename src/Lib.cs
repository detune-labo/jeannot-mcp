// Sw: small, generic helper library available to sw_run scripts (and used by the tools themselves).
// Everything here is language-neutral: planes and the origin are found by position/type, never by localized names.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Jeannot
{
    public static class Sw
    {
        /// Objects kept between tool calls ($name in sw_call / sw_inspect, Sw.State["name"] in scripts).
        public static readonly Dictionary<string, object> State = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ units (API works in meters and radians)
        public static double Mm(double v) { return v / 1000.0; }
        public static double In(double v) { return v * 0.0254; }
        public static double Deg(double v) { return v * Math.PI / 180.0; }
        /// "20mm", "1.5in", "30deg" or a plain SI number.
        public static double U(string s) { double v; if (!Reflect.TryUnits(s, out v)) throw new ArgumentException("Bad value " + s); return v; }

        // ------------------------------------------------------------------ documents
        public static string Template(SldWorks app, swDocumentTypes_e type)
        {
            var pref = type == swDocumentTypes_e.swDocASSEMBLY ? swUserPreferenceStringValue_e.swDefaultTemplateAssembly
                     : type == swDocumentTypes_e.swDocDRAWING ? swUserPreferenceStringValue_e.swDefaultTemplateDrawing
                     : swUserPreferenceStringValue_e.swDefaultTemplatePart;
            return app.GetUserPreferenceStringValue((int)pref);
        }

        /// kind: part | assembly | drawing. units: mm | in | null (template default).
        public static ModelDoc2 New(SldWorks app, string kind, string units = null)
        {
            var t = kind == "assembly" ? swDocumentTypes_e.swDocASSEMBLY : kind == "drawing" ? swDocumentTypes_e.swDocDRAWING : swDocumentTypes_e.swDocPART;
            var doc = (ModelDoc2)app.NewDocument(Template(app, t), 0, 0, 0);
            if (doc != null && units != null) Units(doc, units);
            return doc;
        }

        public static void Units(ModelDoc2 doc, string u)
        {
            int sys = u == "in" || u == "ips" ? (int)swUnitSystem_e.swUnitSystem_IPS : u == "cgs" ? (int)swUnitSystem_e.swUnitSystem_CGS
                    : u == "m" || u == "mks" ? (int)swUnitSystem_e.swUnitSystem_MKS : (int)swUnitSystem_e.swUnitSystem_MMGS;
            doc.Extension.SetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swUnitSystem, 0, sys);
        }

        // ------------------------------------------------------------------ materials
        /// Assigns a material from the installed databases and reads it back. SetMaterialPropertyName2 only accepts the
        /// name in the UI language and keeps the previous material, without error, for any other: an English name is
        /// translated through the English database (same matid), and a name not found fails with the closest names.
        /// Returns the name applied. config "" = all configurations.
        public static string Material(ModelDoc2 doc, string name, string config = "")
        {
            var part = doc as PartDoc;
            if (part == null) throw new InvalidOperationException("Material: the active document is not a part.");
            var app = Conn.App;
            string lang = app.GetCurrentLanguage() ?? "english";
            var dbs = MaterialNames(lang);
            var hit = dbs.FirstOrDefault(m => m.Item3.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (hit == null && !lang.Equals("english", StringComparison.OrdinalIgnoreCase))
            {
                var en = MaterialNames("english").FirstOrDefault(m => m.Item3.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (en != null) hit = dbs.FirstOrDefault(m => m.Item1 == en.Item1 && m.Item2 == en.Item2);
            }
            if (hit == null)
            {
                var words = name.ToLowerInvariant().Split(new[] { ' ', ',', '-' }, StringSplitOptions.RemoveEmptyEntries);
                var close = dbs.Concat(lang.Equals("english", StringComparison.OrdinalIgnoreCase) ? new List<Tuple<string, string, string>>() : MaterialNames("english"))
                    .Select(m => new { m, s = words.Count(w => m.Item3.ToLowerInvariant().Contains(w)) })
                    .Where(x => x.s > 0).OrderByDescending(x => x.s).Take(8).Select(x => "'" + x.m.Item3 + "'");
                throw new ArgumentException("Material '" + name + "' is not in the installed databases. Closest: " + string.Join(", ", close)
                    + ". Never substitute one silently: ask the user or report it as an assumption.");
            }
            part.SetMaterialPropertyName2(config, hit.Item1, hit.Item3);
            string db; var got = part.GetMaterialPropertyName2(config, out db);
            if (!string.Equals(got, hit.Item3, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Material '" + hit.Item3 + "' (" + hit.Item1 + ") was not applied: the part still has '" + got + "'.");
            return got + " (" + db + ")";
        }

        /// (database, matid, name) of every material in lang\LANGUAGE\sldmaterials\*.sldmat (UTF-16 XML).
        public static List<Tuple<string, string, string>> MaterialNames(string language)
        {
            var list = new List<Tuple<string, string, string>>();
            var dir = System.IO.Path.Combine(Interop.InstallDir ?? "", "lang", language, "sldmaterials");
            if (!System.IO.Directory.Exists(dir)) return list;
            foreach (var f in System.IO.Directory.GetFiles(dir, "*.sldmat"))
            {
                try
                {
                    var x = new System.Xml.XmlDocument();
                    x.Load(f);
                    var dbName = System.IO.Path.GetFileNameWithoutExtension(f);
                    int i = 0;   // the databases of every language list the same materials in the same order
                    foreach (System.Xml.XmlElement m in x.GetElementsByTagName("material"))
                        list.Add(Tuple.Create(dbName, "#" + (i++) + ":" + m.GetAttribute("matid"), m.GetAttribute("name")));
                }
                catch { }
            }
            return list;
        }

        /// Length unit of the document: "mm", "in", "cm" or "m", and its size in meters.
        public static string DocUnit(ModelDoc2 doc, out double meters)
        {
            int u = doc.Extension.GetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swUnitsLinear, 0);
            switch (u)
            {
                case (int)swLengthUnit_e.swINCHES: meters = 0.0254; return "in";
                case (int)swLengthUnit_e.swFEET: meters = 0.3048; return "ft";
                case (int)swLengthUnit_e.swCM: meters = 0.01; return "cm";
                case (int)swLengthUnit_e.swMETER: meters = 1; return "m";
                default: meters = 0.001; return "mm";
            }
        }

        // ------------------------------------------------------------------ features
        /// Every feature, including sub-features (sketches under extrusions, etc.).
        public static IEnumerable<Feature> Features(ModelDoc2 doc, bool sub = true)
        {
            var f = (Feature)doc.FirstFeature();
            while (f != null)
            {
                yield return f;
                if (sub)
                {
                    var s = (Feature)f.GetFirstSubFeature();
                    while (s != null) { yield return s; s = (Feature)s.GetNextSubFeature(); }
                }
                f = (Feature)f.GetNextFeature();
            }
        }

        public static Feature Feature(ModelDoc2 doc, string name)
        {
            return Features(doc).FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        // ------------------------------------------------------------------ orientation
        /// The direction each standard view looks along in this model: the normal of its base plane (front, top, right)
        /// or the opposite one (back, bottom, left). Templates differ: with "Z up" the front view may look along +X.
        public static Dictionary<string, double[]> StandardViews(ModelDoc2 doc)
        {
            var r = new Dictionary<string, double[]>();
            var names = new[] { "front", "top", "right" };
            var opposite = new[] { "back", "bottom", "left" };
            for (int i = 0; i < 3; i++)
            {
                var f = Plane(doc, i);
                var rp = f == null ? null : f.GetSpecificFeature2() as RefPlane;
                if (rp == null) return null;
                var t = (double[])rp.Transform.ArrayData;
                r[names[i]] = new[] { t[6], t[7], t[8] };
                r[opposite[i]] = new[] { -t[6], -t[7], -t[8] };
            }
            return r;
        }

        /// "+X", "-Z"… or the vector.
        public static string AxisName(double x, double y, double z)
        {
            var c = new[] { x, y, z }; var n = new[] { "X", "Y", "Z" };
            for (int i = 0; i < 3; i++) if (Math.Abs(Math.Abs(c[i]) - 1) < 1e-6) return (c[i] > 0 ? "+" : "-") + n[i];
            return "(" + string.Join(", ", c.Select(v => Math.Round(v, 4).ToString(CultureInfo.InvariantCulture))) + ")";
        }

        /// The standard view that looks along a direction, or null.
        public static string ViewAlong(ModelDoc2 doc, double x, double y, double z)
        {
            var sv = StandardViews(doc);
            if (sv == null) return null;
            foreach (var kv in sv)
                if (kv.Value[0] * x + kv.Value[1] * y + kv.Value[2] * z > 1 - 1e-6) return kv.Key;
            return null;
        }

        /// One line for parts and assemblies: the up axis of the views and where the standard views look.
        public static string Orientation(ModelDoc2 doc)
        {
            var sv = StandardViews(doc);
            if (sv == null) return null;
            string up = null;
            try { var mv = doc.ActiveView as ModelView; if (mv != null) up = mv.UpAxisFlyout == 1 ? "Z up" : "Y up"; } catch { }
            Func<string, string> a = k => AxisName(sv[k][0], sv[k][1], sv[k][2]);
            bool classic = a("front") == "+Z" && a("top") == "+Y" && a("right") == "+X";
            return "orientation: " + (up ?? "?") + " | standard views look along: front " + a("front") + ", top " + a("top") + ", right " + a("right")
                + (classic ? "" : " (not the Y-up planes front +Z / top +Y / right +X: a drawing's front view shows this model along " + a("front")
                   + "; DimXpert annotations go only into the view that looks as they do)");
        }

        /// Base plane by position: 0 = Front, 1 = Top, 2 = Right (whatever the UI language).
        public static Feature Plane(ModelDoc2 doc, int i)
        {
            return Features(doc, false).Where(f => f.GetTypeName2() == "RefPlane").Skip(i).FirstOrDefault();
        }

        public static Feature Plane(ModelDoc2 doc, string name)
        {
            switch ((name ?? "").ToLowerInvariant())
            {
                case "front": case "xy": return Plane(doc, 0);
                case "top": case "xz": return Plane(doc, 1);
                case "right": case "yz": return Plane(doc, 2);
            }
            return Feature(doc, name);
        }

        /// The sketch feature being edited (take it BEFORE closing the sketch: the last feature of a sheet metal part
        /// is always the flat pattern, not the new sketch).
        public static Feature ActiveSketch(ModelDoc2 doc) { return doc.SketchManager.ActiveSketch as Feature; }

        // ------------------------------------------------------------------ selection
        public static SelectData Data(ModelDoc2 doc, int mark)
        {
            var sd = (SelectData)((SelectionMgr)doc.SelectionManager).CreateSelectData();
            sd.Mark = mark;
            return sd;
        }

        public static bool Sel(ModelDoc2 doc, string name, string type, bool append = false, int mark = 0)
        {
            return doc.Extension.SelectByID2(name, type, 0, 0, 0, append, mark, null, 0);
        }

        /// Select by type at a model point (meters): type FACE, EDGE, VERTEX, COMPONENT…
        public static bool SelAt(ModelDoc2 doc, string type, double x, double y, double z, bool append = false, int mark = 0)
        {
            return doc.Extension.SelectByID2("", type, x, y, z, append, mark, null, 0);
        }

        /// The face / edge / vertex of a part's solid bodies nearest to a model point (meters), within 1 mm.
        /// More reliable than SelectByID2 by point, which depends on the view and often misses edges and faces.
        public static Entity PickAt(ModelDoc2 doc, string type, double x, double y, double z)
        {
            var part = doc as PartDoc;
            string t = (type ?? "").ToUpperInvariant();
            if (part == null || (t != "" && t != "FACE" && t != "EDGE" && t != "VERTEX")) return null;
            Entity best = null; double bestD = 0.001;
            Action<Entity, double[]> consider = (e, q) =>
            {
                if (q == null) return;
                double d = Math.Sqrt((q[0] - x) * (q[0] - x) + (q[1] - y) * (q[1] - y) + (q[2] - z) * (q[2] - z));
                // prefer vertices, then edges, then faces when equally close (a point on an edge also lies on its faces)
                if (d < bestD - 1e-9) { best = e; bestD = d; }
            };
            foreach (var b in Bodies(doc))
            {
                if (t == "" || t == "VERTEX")
                    foreach (Vertex v in (object[])b.GetVertices() ?? new object[0]) consider((Entity)v, (double[])v.GetPoint());
                if (best != null && t == "") return best;
                if (t == "" || t == "EDGE")
                    foreach (Edge e in (object[])b.GetEdges() ?? new object[0]) consider((Entity)e, (double[])e.GetClosestPointOn(x, y, z));
                if (best != null && t == "") return best;
                if (t == "" || t == "FACE")
                    foreach (Face2 f in (object[])b.GetFaces() ?? new object[0]) consider((Entity)f, (double[])f.GetClosestPointOn(x, y, z));
            }
            return best;
        }

        /// Select any object (feature, entity, sketch segment/point, component, body…).
        public static bool Select(ModelDoc2 doc, object o, bool append = false, int mark = 0)
        {
            if (o == null) return false;
            if (o is Feature) return ((Feature)o).Select2(append, mark);
            if (o is Body2) return ((Body2)o).Select2(append, Data(doc, mark));
            if (o is SketchSegment) return ((SketchSegment)o).Select4(append, Data(doc, mark));
            if (o is SketchPoint) return ((SketchPoint)o).Select4(append, Data(doc, mark));
            if (o is Component2) return ((Component2)o).Select4(append, Data(doc, mark), false);
            if (o is Entity) return ((Entity)o).Select4(append, Data(doc, mark));
            if (o is Feature) return ((Feature)o).Select2(append, mark);
            return false;
        }

        /// The origin point of the part/assembly (for sketch relations), found by type, not by its localized name.
        public static bool SelectOrigin(ModelDoc2 doc, bool append = false, int mark = 0)
        {
            foreach (var n in new[] { "Point1@Origin", "Point1@Origen", "Point1@Ursprung", "Point1@Origine" })
                if (doc.Extension.SelectByID2(n, "EXTSKETCHPOINT", 0, 0, 0, append, mark, null, 0)) return true;
            var org = Features(doc, false).FirstOrDefault(f => f.GetTypeName2() == "OriginProfileFeature");
            if (org == null) return false;
            return doc.Extension.SelectByID2("Point1@" + org.Name, "EXTSKETCHPOINT", 0, 0, 0, append, mark, null, 0);
        }

        /// JSON selection list used by sw_feature / sw_call / sw_sketch:
        ///   {"name":"Sketch1","type":"SKETCH"} · {"type":"FACE","at":["10mm",0,"5mm"]} · {"ref":"$edge"} · {"origin":true}
        ///   optional "mark" (int) on each item. Returns an error message or null.
        /// A planar face selected WITH its pick point, by a ray that lands on p: Entity.Select4 keeps no point, and features that
        /// use it (Hole Wizard puts the hole there) failed or went to an arbitrary place. False: not a planar face, or the ray
        /// did not land on p (the caller then selects the entity without a point).
        static bool SelectFaceAtPoint(ModelDoc2 doc, Face2 face, double[] p, int mark)
        {
            if (face == null) return false;
            try
            {
                var n = face.Normal as double[];
                if (n == null || n.Length < 3 || Math.Abs(n[0]) + Math.Abs(n[1]) + Math.Abs(n[2]) < 1e-9) return false;
                var sm = (SelectionMgr)doc.SelectionManager;
                int before = sm.GetSelectedObjectCount2(-1);
                const double up = 0.001;
                if (!doc.Extension.SelectByRay(p[0] + n[0] * up, p[1] + n[1] * up, p[2] + n[2] * up, -n[0], -n[1], -n[2], 0.0001,
                                               (int)swSelectType_e.swSelFACES, true, mark, 0)) return false;
                int now = sm.GetSelectedObjectCount2(-1);
                var q = sm.GetSelectionPoint2(now, -1) as double[];
                bool there = now > before && q != null && Math.Abs(q[0] - p[0]) + Math.Abs(q[1] - p[1]) + Math.Abs(q[2] - p[2]) < 1e-5;
                if (!there && now > before) sm.DeSelect2(now, -1);
                return there;
            }
            catch { return false; }
        }

        public static string SelectSpec(ModelDoc2 doc, object[] spec, bool append = false)
        {
            if (!append) doc.ClearSelection2(true);
            int i = 0;
            foreach (var item in spec)
            {
                var d = item as Dictionary<string, object>;
                if (d == null) return "selection item " + i + " is not an object";
                object o;
                int mark = d.TryGetValue("mark", out o) ? Convert.ToInt32(o, CultureInfo.InvariantCulture) : 0;
                string type = d.TryGetValue("type", out o) ? (string)o : "";
                bool ok;
                if (Shape.IsShapeSpec(d))
                {
                    var err = Shape.Select(doc, d, mark);
                    if (err != null) return "selection item " + i + ": " + err;
                    ok = true;
                }
                else if (d.ContainsKey("origin")) ok = SelectOrigin(doc, true, mark);
                else if (d.TryGetValue("ref", out o)) ok = Select(doc, Reflect.Resolve((string)o), true, mark);
                else if (d.TryGetValue("at", out o))
                {
                    // Bare numbers are in document units ("20mm" style strings also work).
                    double um; DocUnit(doc, out um);
                    var p = ((System.Collections.IEnumerable)o).Cast<object>()
                        .Select(x => x is string ? (double)Reflect.Convert(x, typeof(double)) : Convert.ToDouble(x, CultureInfo.InvariantCulture) * um).ToArray();
                    var hit = PickAt(doc, type, p[0], p[1], p[2]);
                    ok = hit != null ? (SelectFaceAtPoint(doc, hit as Face2, p, mark) || Select(doc, hit, true, mark)) : SelAt(doc, type, p[0], p[1], p[2], true, mark);
                    // a sketch entity outside sketch edit is EXTSKETCHSEGMENT / EXTSKETCHPOINT for SelectByID2
                    if (!ok && (type == "SKETCHSEGMENT" || type == "SKETCHPOINT")) ok = SelAt(doc, "EXT" + type, p[0], p[1], p[2], true, mark);
                    // selection by point reads the graphics: right after a sketch closes they may not be drawn yet
                    if (!ok && hit == null) { doc.GraphicsRedraw2(); ok = SelAt(doc, type, p[0], p[1], p[2], true, mark); }
                }
                else if (d.TryGetValue("name", out o))
                {
                    var name = (string)o;
                    var f = Feature(doc, name);
                    ok = (type == "" && f != null) ? f.Select2(true, mark) : Sel(doc, name, type, true, mark);
                    if (!ok && f != null) ok = f.Select2(true, mark);
                }
                else return "selection item " + i + " needs name, at, ref, origin, face or edge";
                if (!ok) return "could not select item " + i + ": " + Program.Json.Serialize(d);
                i++;
            }
            return null;
        }

        // ------------------------------------------------------------------ sketching
        /// Turns off inference from the model and dimension-value prompts; restores them on Dispose.
        public sealed class Quiet : IDisposable
        {
            readonly SldWorks app; readonly bool infer, input;
            public Quiet(SldWorks app)
            {
                this.app = app;
                infer = app.GetUserPreferenceToggle((int)swUserPreferenceToggle_e.swSketchInferFromModel);
                input = app.GetUserPreferenceToggle((int)swUserPreferenceToggle_e.swInputDimValOnCreate);
                app.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swSketchInferFromModel, false);
                app.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swInputDimValOnCreate, false);
            }
            public void Dispose()
            {
                app.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swSketchInferFromModel, infer);
                app.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swInputDimValOnCreate, input);
            }
        }

        /// Model point (meters) -> active sketch coordinates (needed for sketches on faces / non-base planes).
        public static double[] ToSketch(SldWorks app, ModelDoc2 doc, double x, double y, double z)
        {
            var sk = (Sketch)doc.SketchManager.ActiveSketch;
            var mu = (MathUtility)app.GetMathUtility();
            var p = (MathPoint)mu.CreatePoint(new[] { x, y, z });
            p = (MathPoint)p.MultiplyTransform((MathTransform)sk.ModelToSketchTransform);
            return (double[])p.ArrayData;
        }

        /// Adds a dimension to the current selection at (x, y) of the sketch, sets its value (SI) and optional name.
        public static Dimension Dim(ModelDoc2 doc, double x, double y, double value, string name = null)
        {
            var dd = doc.AddDimension2(x, y, 0) as DisplayDimension;
            if (dd == null) return null;
            var d = dd.GetDimension2(0);
            d.SetSystemValue3(value, (int)swSetValueInConfiguration_e.swSetValue_InThisConfiguration, null);
            if (!string.IsNullOrEmpty(name)) d.Name = name;
            return d;
        }

        /// Localized model view name ("*Isometric", "*Isométrica"…) by swStandardViews_e id (1 front … 7 iso, 8 trimetric, 9 dimetric).
        /// Needed by CreateDrawViewFromModelView3, which only takes names.
        public static string ViewName(ModelDoc2 model, int id)
        {
            var names = (string[])model.GetModelViewNames();
            return names != null && id >= 0 && id < names.Length ? names[id] : null;
        }

        // ------------------------------------------------------------------ measuring
        /// Bounding box of a part in mm: {dx, dy, dz, xmin, ymin, zmin, xmax, ymax, zmax}.
        public static double[] BoxMm(ModelDoc2 doc)
        {
            var c = doc is AssemblyDoc ? (double[])((AssemblyDoc)doc).GetBox(0) : (double[])((PartDoc)doc).GetPartBox(true);
            return new[] { (c[3] - c[0]) * 1000, (c[4] - c[1]) * 1000, (c[5] - c[2]) * 1000,
                           c[0] * 1000, c[1] * 1000, c[2] * 1000, c[3] * 1000, c[4] * 1000, c[5] * 1000 };
        }

        public static Body2[] Bodies(ModelDoc2 doc)
        {
            var o = (object[])((PartDoc)doc).GetBodies2((int)swBodyType_e.swSolidBody, true);
            return o == null ? new Body2[0] : o.Cast<Body2>().ToArray();
        }
            // ------------------------------------------------------------------ add-ins
        // ISldWorks.LoadAddIn only accepts the add-in DLL path (or "MBD"); GetAddInObject accepts a GUID or ProgID.
        // The catalogue is read from the registry: the AddIns keys, AddInsStartup and well-known API ProgIDs
        // (SOLIDWORKS Simulation is COM-registered but listed in none of the AddIns keys), plus the built-in add-ins that are
        // only registered as COM classes with a path relative to the program folder (Toolbox).
        public class AddInInfo
        {
            public string Title, Guid, Path, ProgId;
            /// Built into SOLIDWORKS and loaded by name (LoadAddIn("MBD")): no DLL of its own, no add-in object, so its state
            /// cannot be read; its start-up flag lives in its own key (StartupKey, StartupValue) instead of AddInsStartup.
            public bool BuiltIn;
            public string StartupKey, StartupValue;
        }

        static readonly string[] KnownProgIds = { "SldWorks.Simulation", "FeatureWorks.FeatureWorksApp", "SWDesignChecker.SWDesignCheck", "Inspection.ExtSwAddin" };
        static readonly string[][] KnownGuids = {
            new[] { "ED783340-D5DB-11D4-BD5A-00C04F019809", "SOLIDWORKS Toolbox Library" },     // .\toolbox\swbrowser.dll
            new[] { "ED78333F-D5DB-11D4-BD5A-00C04F019809", "SOLIDWORKS Toolbox Utilities" },   // .\toolbox\swtoolbox.dll
            new[] { "AAA617DC-B47F-4C15-94D4-268597EF8534", "SOLIDWORKS Motion" } };            // cmotionsw.dll: a COM class only, in no AddIns key

        public static List<AddInInfo> AddIns(SldWorks app)
        {
            var list = new List<AddInInfo>();
            Action<string, string, string> add = (guid, title, progId) =>
            {
                guid = guid.Trim('{', '}').ToUpperInvariant();
                var cur = list.FirstOrDefault(x => x.Guid == guid);
                if (cur == null) { cur = new AddInInfo { Guid = guid, Path = DllOf(guid) }; list.Add(cur); }
                if (string.IsNullOrEmpty(cur.Title) && !string.IsNullOrEmpty(title)) cur.Title = title;
                if (progId != null) cur.ProgId = progId;
            };
            string major = app.RevisionNumber().Split('.')[0];
            int year = 0; int.TryParse(major, out year); year += 1992;   // 34 -> 2026
            foreach (var root in new[] { @"SOFTWARE\SolidWorks\SOLIDWORKS " + year + @"\AddIns", @"SOFTWARE\SolidWorks\AddIns" })
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(root))
                    if (k != null) foreach (var g in k.GetSubKeyNames()) using (var s = k.OpenSubKey(g)) add(g, s == null ? null : s.GetValue("Title") as string, null);
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"SOFTWARE\SolidWorks\AddInsStartup"))
                if (k != null) foreach (var g in k.GetSubKeyNames()) add(g, ClassName(g), null);
            foreach (var pid in KnownProgIds)
            {
                var g = GuidOfProgId(pid);
                if (g != null) add(g, pid.Split('.')[1], pid);
            }
            foreach (var kg in KnownGuids) if (ClassName(kg[0]) != null) add(kg[0], kg[1], null);
            // Built-in add-ins of the program (Routing, Utilities, FeatureWorks...) are registered under Applications,
            // next to the file translators, which are not add-ins.
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\SolidWorks\Applications"))
                if (k != null) foreach (var name in k.GetSubKeyNames())
                {
                    if (TranslatorKey(name)) continue;
                    using (var s = k.OpenSubKey(name))
                    {
                        var g = s == null ? null : s.GetValue("CLSID") as string;
                        if (!string.IsNullOrEmpty(g)) add(g, name, null);
                    }
                }
            // Registered under a class name only ("FuncFeatApp Class"): say which DLL it is, so it can be matched with Tools > Add-Ins.
            foreach (var x in list)
                if (x.Title != null && x.Path != null && x.Title.EndsWith(" Class", StringComparison.Ordinal))
                    x.Title = x.Title + " (" + System.IO.Path.GetFileName(x.Path) + ")";
            list = list.Where(x => x.Path != null).ToList();
            // MBD is part of SOLIDWORKS: loaded by name, its start-up flag in HKCU\SOFTWARE\SolidWorks\SOLIDWORKS <year>\MBD.
            list.Add(new AddInInfo { Title = "SOLIDWORKS MBD", Guid = "MBD", Path = "MBD", BuiltIn = true,
                StartupKey = @"SOFTWARE\SolidWorks\SOLIDWORKS " + year + @"\MBD", StartupValue = "LoadedAtStartup" });
            return list.OrderBy(x => x.Title).ToList();
        }

        /// Applications entries that are import/export translators (SldTrans, SldUg, DXF3D, Inventor, Pro/E...), not add-ins.
        static bool TranslatorKey(string name)
        {
            string n = name.ToUpperInvariant();
            foreach (var t in new[] { "SLDTRANS", "SLDUG", "DXF3D", "HCG", "HSF", "INVENTOR", "JPEG", "MDT", "PRO/E", "SOLIDWORKS SE" })
                if (n.Contains(t)) return true;
            return false;
        }

        static string GuidOfProgId(string progId)
        {
            using (var k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(progId + @"\CLSID"))
                return k == null ? null : (k.GetValue("") as string ?? "").Trim('{', '}').ToUpperInvariant();
        }

        static string ClassName(string guid)
        {
            using (var k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@"CLSID\{" + guid.Trim('{', '}') + "}"))
                return k == null ? null : k.GetValue("") as string;
        }

        /// DLL of a COM class: InprocServer32, or its CodeBase for .NET add-ins (served by mscoree.dll).
        static string DllOf(string guid)
        {
            using (var k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@"CLSID\{" + guid.Trim('{', '}') + @"}\InprocServer32"))
            {
                if (k == null) return null;
                var path = k.GetValue("") as string;
                if (path != null && path.EndsWith("mscoree.dll", StringComparison.OrdinalIgnoreCase))
                {
                    var cb = k.GetValue("CodeBase") as string;
                    if (cb == null) foreach (var v in k.GetSubKeyNames()) using (var s = k.OpenSubKey(v)) { cb = s.GetValue("CodeBase") as string; if (cb != null) break; }
                    path = cb == null ? null : new Uri(cb).LocalPath;
                }
                if (string.IsNullOrEmpty(path)) return null;
                path = System.Environment.ExpandEnvironmentVariables(path);
                // built-in add-ins (Toolbox) are registered relative to the SOLIDWORKS program folder: ".\toolbox\swbrowser.dll"
                if (!System.IO.Path.IsPathRooted(path) && Interop.InstallDir != null) path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Interop.InstallDir, path));
                return path;
            }
        }

        /// Find an add-in by title (substring), ProgID, GUID or DLL path.
        public static AddInInfo FindAddIn(SldWorks app, string key)
        {
            var all = AddIns(app);
            string k = key.Trim().Trim('{', '}');
            return all.FirstOrDefault(x => string.Equals(x.Guid, k, StringComparison.OrdinalIgnoreCase))
                ?? all.FirstOrDefault(x => x.ProgId != null && key.StartsWith(x.ProgId, StringComparison.OrdinalIgnoreCase))
                ?? all.FirstOrDefault(x => string.Equals(x.Path, key, StringComparison.OrdinalIgnoreCase))
                ?? all.FirstOrDefault(x => string.Equals(x.Title, key, StringComparison.OrdinalIgnoreCase))
                ?? all.FirstOrDefault(x => x.Title != null && x.Title.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
                ?? (GuidOfProgId(key) != null ? new AddInInfo { Title = key, ProgId = key, Guid = GuidOfProgId(key), Path = DllOf(GuidOfProgId(key)) } : null);
        }

        /// Loaded = SOLIDWORKS returns its add-in object (Toolbox, TolAnalyst, Simulation… all do).
        public static bool AddInLoaded(SldWorks app, AddInInfo a) { return !a.BuiltIn && app.GetAddInObject("{" + a.Guid + "}") != null; }

        /// Its DLL is mapped in the SOLIDWORKS process. A DLL stays mapped after UnloadAddIn: alone, this does not mean "loaded".
        public static bool AddInDllLoaded(AddInInfo a, HashSet<string> modules)
        {
            return a.Path != null && !a.BuiltIn && modules.Contains(System.IO.Path.GetFileName(a.Path).ToLowerInvariant());
        }

        /// File names (lower case) of the DLLs loaded in the SOLIDWORKS process. Module paths can be 8.3 short names: compare by name.
        public static HashSet<string> LoadedModules()
        {
            var set = new HashSet<string>();
            try
            {
                foreach (var p in System.Diagnostics.Process.GetProcessesByName("SLDWORKS"))
                    foreach (System.Diagnostics.ProcessModule m in p.Modules) set.Add(m.ModuleName.ToLowerInvariant());
            }
            catch { }
            return set;
        }

        /// The add-in starts with SOLIDWORKS (HKCU\SOFTWARE\SolidWorks\AddInsStartup\{guid} = 1).
        public static bool AddInStartup(AddInInfo a)
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(a.StartupKey ?? @"SOFTWARE\SolidWorks\AddInsStartup\{" + a.Guid + "}"))
            {
                if (k == null) return false;
                var v = k.GetValue(a.StartupValue ?? "");
                return v != null && System.Convert.ToInt32(v) == 1;
            }
        }

        public static void SetAddInStartup(AddInInfo a, bool on)
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(a.StartupKey ?? @"SOFTWARE\SolidWorks\AddInsStartup\{" + a.Guid + "}"))
                k.SetValue(a.StartupValue ?? "", on ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
        }

        /// The add-in's API object, loading the add-in first if needed (e.g. Sw.AddIn(swApp, "Simulation") -> CwAddincallback).
        public static object AddIn(SldWorks app, string key)
        {
            var a = FindAddIn(app, key);
            if (a == null) throw new ArgumentException("No add-in matches '" + key + "'. List them with sw_addin.");
            var o = app.GetAddInObject("{" + a.Guid + "}");
            if (o != null) return o;
            int st = app.LoadAddIn(a.Path);
            if (st != (int)swLoadAddinError_e.swSuccess) throw new InvalidOperationException("LoadAddIn(" + a.Path + "): " + (swLoadAddinError_e)st + " (license or add-in not available?)");
            return app.GetAddInObject("{" + a.Guid + "}");
        }
    }
}
