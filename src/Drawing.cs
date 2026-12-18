// sw_drawing: the target drawing, built from the procedures verified in recipe/drawings, recipe/assembly-section-hatch,
// recipe/dimxpert-scheme-to-drawing and recipe/dimxpert-drawing-frames-iram. Everything is placed and found by geometry:
// sheet points in mm (outline centres), model points in mm mapped through View.ModelToViewTransform, dimensions by value.
// No translated names: model views by id, drawing views by the names this tool reports.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Jeannot
{
    public static class Drawings
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        static readonly Dictionary<string, int> ViewIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "front", 1 }, { "back", 2 }, { "left", 3 }, { "right", 4 }, { "top", 5 }, { "bottom", 6 },
            { "iso", 7 }, { "isometric", 7 }, { "trimetric", 8 }, { "dimetric", 9 }
        };

        static readonly Dictionary<string, string> Symbols = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "flatness", "FLAT" }, { "straightness", "STRAIGHT" }, { "circularity", "CIRC" }, { "roundness", "CIRC" },
            { "cylindricity", "CYL" }, { "perpendicularity", "PERP" }, { "parallelism", "PARA" }, { "angularity", "ANGULAR" },
            { "position", "POSI" }, { "concentricity", "CONC" }, { "coaxiality", "CONC" }, { "symmetry", "SYMMETRY" },
            { "runout", "SRUN" }, { "circular_runout", "SRUN" }, { "total_runout", "TRUN" },
            { "line_profile", "LPROF" }, { "surface_profile", "SPROF" }
        };

        public static Result Run(string action, Dictionary<string, object> a)
        {
            action = (action ?? "list").ToLowerInvariant();
            if (action == "new") return New(a);
            var doc = Conn.Doc;
            var dwg = doc as DrawingDoc;
            if (dwg == null) return Result.Fail("sw_drawing works on a drawing: action=new, or make one the target with sw_file activate.");
            try { return Act(action, doc, dwg, a); }
            finally { KeepInFront(doc); }
        }

        /// Rebuilding a referenced model (annotations, section) can leave that model in front, and the next tool then acts
        /// on it (seen by the visual regression: a part saved as .SLDDRW, a sheet captured as the 3D part): the drawing is
        /// brought back to the front and stays the target.
        static void KeepInFront(ModelDoc2 doc)
        {
            try
            {
                var front = Conn.App.ActiveDoc as ModelDoc2;
                if (front != null && front.GetTitle() == doc.GetTitle()) return;
                int err = 0;
                Conn.App.ActivateDoc3(doc.GetTitle(), false, 0, ref err);
                Conn.SetCurrent(doc);
            }
            catch { }
        }

        static Result Act(string action, ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            switch (action)
            {
                case "list": return Result.Text(List(doc, dwg));
                case "views": return AddViews(doc, dwg, a, new StringBuilder());
                case "projected": return Projected(doc, dwg, a);
                case "move": return Move(doc, dwg, a);
                case "scale": return Scale(doc, dwg, a);
                case "section": return Section(doc, dwg, a);
                case "nohatch": return NoHatch(doc, dwg, a);
                case "annotations": return Annotations(doc, dwg, a);
                case "centermarks": return CenterMarks(doc, dwg, a);
                case "arrange": return Arrange(doc, dwg, a);
                case "axis": return Axis(doc, dwg, a);
                case "datum": return Datum(doc, dwg, a);
                case "frame": return Frame(doc, dwg, a);
                case "bom": return Bom(doc, dwg, a);
                case "balloons": return Balloons(doc, dwg, a);
                case "title": return Title(doc, dwg, a);
                case "black": return Black(doc, dwg);
                case "note": return Note(doc, dwg, a);
                case "edit": return Edit(doc, dwg, a);
                case "sheet": return SheetOp(doc, dwg, a);
                default: return Result.Fail("action: new | views | projected | move | scale | list | section | nohatch | annotations | arrange | centermarks | axis | datum | frame | bom | balloons | title | black | note | edit");
            }
        }

        // ------------------------------------------------------------------ sheet
        static Result New(Dictionary<string, object> a)
        {
            var app = Conn.App;
            string size = (Str(a, "size") ?? "A3").ToUpperInvariant();
            int paper; double w, h;
            switch (size)
            {
                case "A4": paper = (int)swDwgPaperSizes_e.swDwgPaperA4sizeVertical; w = 0.210; h = 0.297; break;
                case "A3": paper = (int)swDwgPaperSizes_e.swDwgPaperA3size; w = 0.420; h = 0.297; break;
                case "A2": paper = (int)swDwgPaperSizes_e.swDwgPaperA2size; w = 0.594; h = 0.420; break;
                case "A1": paper = (int)swDwgPaperSizes_e.swDwgPaperA1size; w = 0.841; h = 0.594; break;
                case "A0": paper = (int)swDwgPaperSizes_e.swDwgPaperA0size; w = 1.189; h = 0.841; break;
                default: return Result.Fail("size: A4 (portrait) | A3 | A2 | A1 | A0");
            }
            string fmt = Format(app, size, Str(a, "format") ?? "iso");
            if (fmt == null) return Result.Fail("sheet format '" + (Str(a, "format") ?? "iso") + "' for " + size + " not found in " + app.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swFileLocationsSheetFormat) + " (format= a .slddrt path or a suffix such as iso, din, bsi)");
            int num, den;
            if (!ParseScale(Str(a, "scale") ?? "1:1", out num, out den)) return Result.Fail("scale like 1:2 or 2:1");
            bool first = !string.Equals(Str(a, "projection") ?? "first", "third", StringComparison.OrdinalIgnoreCase);
            string tpl = Str(a, "template") ?? Sw.Template(app, swDocumentTypes_e.swDocDRAWING);

            var doc = app.NewDocument(tpl, paper, w, h) as ModelDoc2;
            if (doc == null) return Result.Fail("could not create a drawing from " + tpl);
            var dwg = (DrawingDoc)doc;
            var sh = (Sheet)dwg.GetCurrentSheet();
            dwg.SetupSheet5(sh.GetName(), paper, (int)swDwgTemplates_e.swDwgTemplateCustom, num, den, first, fmt, w, h, "", true);
            sh.SetScale(num, den, true, false);            // SetupSheet5 alone leaves the old scale (recipe/drawings)
            bool lines = Bool(a, "centerlines", true);
            doc.Extension.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swDetailingAutoInsertCenterLines, 0, lines);
            doc.Extension.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swDetailingAutoInsertCenterMarks, 0, lines);
            if (Bool(a, "comma", true))                    // IRAM / ISO: decimal comma in the drawing's frames
                doc.Extension.SetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swGtolDecimalSeparatorType, 0, 1);
            Conn.SetCurrent(doc);

            var sb = new StringBuilder("new drawing " + doc.GetTitle() + "\n");
            if (a.ContainsKey("views") || a.ContainsKey("model"))
            {
                var r = AddViews(doc, dwg, a, sb);
                // views are made with auto scaling off; say so if the sheet still changed scale
                var sp = (double[])sh.GetProperties2();
                if (!r.IsError && Math.Abs(sp[2] / sp[3] - (double)num / den) > 1e-9)
                {
                    sh.SetScale(num, den, true, false);
                    doc.ForceRebuild3(false);
                    r = Result.Text(sb + "WARNING the sheet changed to " + F(sp[2]) + ":" + F(sp[3]) + " with the first view; set back to " + num + ":" + den + " (check the views' places)\n" + List(doc, dwg));
                }
                else if (!r.IsError) r = Result.Text(sb + List(doc, dwg));
                return r;
            }
            sb.Append(List(doc, dwg));
            return Result.Text(sb.ToString());
        }

        static string Format(SldWorks app, string size, string fmt)
        {
            if (fmt.EndsWith(".slddrt", StringComparison.OrdinalIgnoreCase)) { var p = Config.Resolve(fmt); return File.Exists(p) ? p : null; }
            var folders = (app.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swFileLocationsSheetFormat) ?? "").Split(';');
            foreach (var f in folders.Where(x => x.Trim() != ""))
            {
                var p = Path.Combine(f.Trim(), size.ToLowerInvariant() + " - " + fmt.ToLowerInvariant() + ".slddrt");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        static bool ParseScale(string s, out int num, out int den)
        {
            num = 1; den = 1;
            var m = System.Text.RegularExpressions.Regex.Match(s ?? "", @"^\s*(\d+)\s*[:/]\s*(\d+)\s*$");
            if (!m.Success) return false;
            num = int.Parse(m.Groups[1].Value, Inv); den = int.Parse(m.Groups[2].Value, Inv);
            return num > 0 && den > 0;
        }

        // ------------------------------------------------------------------ views
        /// Views at the sheet's scale: SOLIDWORKS' "automatically scale new drawing views" option (on by default) would
        /// rescale the sheet at the first view (1:2, 2:1) and place it at that scale. Off while views are made, then restored.
        static Result AddViews(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a, StringBuilder sb)
        {
            var app = Conn.App;
            bool auto = app.GetUserPreferenceToggle((int)swUserPreferenceToggle_e.swAutomaticScaling3ViewDrawings);
            if (auto) app.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swAutomaticScaling3ViewDrawings, false);
            try { return AddViewsAtScale(doc, dwg, a, sb); }
            finally { if (auto) app.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swAutomaticScaling3ViewDrawings, true); }
        }

        static Result AddViewsAtScale(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a, StringBuilder sb)
        {
            var app = Conn.App;
            string path = Str(a, "model");
            if (path != null) path = Config.Resolve(path);
            else
            {
                var first = Views(dwg).FirstOrDefault();
                var rd = first == null ? null : first.ReferencedDocument as ModelDoc2;
                if (rd == null) return Result.Fail("give model= (the part or assembly to show)");
                path = rd.GetPathName();
            }
            if (!File.Exists(path)) return Result.Fail("model not found: " + path);
            var model = app.GetOpenDocumentByName(path) as ModelDoc2;
            if (model == null)
            {
                int e = 0, w = 0;
                int type = path.EndsWith(".sldasm", StringComparison.OrdinalIgnoreCase) ? (int)swDocumentTypes_e.swDocASSEMBLY : (int)swDocumentTypes_e.swDocPART;
                model = app.OpenDoc6(path, type, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w) as ModelDoc2;
                if (model == null) return Result.Fail("could not open " + path + " (error " + e + ")");
                // a model just opened has not built its DimXpert annotations yet: views made now come without them
                // (2 runs in 3 in the visual regression)
                model.ForceRebuild3(false);
                app.ActivateDoc3(doc.GetTitle(), false, 0, ref e);
            }
            object o;
            if (!a.TryGetValue("views", out o) || o == null) o = new object[] { "front" };
            var items = o as object[] ?? new object[] { o };
            double[] sheet = SheetSize(dwg);
            int i = 0;
            foreach (var it in items)
            {
                i++;
                var d = it as Dictionary<string, object> ?? new Dictionary<string, object> { { "view", it } };
                string name = Str(d, "view") ?? "front";
                if (name.Equals("standard", StringComparison.OrdinalIgnoreCase))
                {
                    var sh = (Sheet)dwg.GetCurrentSheet();
                    bool firstAngle = ((double[])sh.GetProperties2())[4] != 0;
                    var known = new HashSet<string>(Views(dwg).Select(x => x.Name));
                    bool ok = firstAngle ? dwg.Create1stAngleViews2(path) : dwg.Create3rdAngleViews2(path);
                    sb.Append((ok ? "standard views (" : "standard views FAILED (") + (firstAngle ? "first angle" : "third angle") + ")\n");
                    foreach (var nv in Views(dwg).Where(x => !known.Contains(x.Name))) sb.Append("  " + nv.Name + ": " + HiddenLines(nv, Bool(d, "hidden", true)) + "\n");
                    continue;
                }
                int id;
                if (!ViewIds.TryGetValue(name, out id)) return Result.Fail(sb + "view '" + name + "': front | back | left | right | top | bottom | iso | trimetric | dimetric | standard");
                double[] at = Point(d, "at") ?? new[] { sheet[0] * i / (items.Length + 1), sheet[1] * 0.55 };
                var v = dwg.CreateDrawViewFromModelView3(path, Sw.ViewName(model, id), at[0] / 1000, at[1] / 1000, 0);
                if (v == null) { sb.Append("view " + name + ": not created\n"); continue; }
                string sc = Str(d, "scale");
                int num, den;
                if (sc != null && ParseScale(sc, out num, out den)) { v.UseSheetScale = 0; v.ScaleDecimal = (double)num / den; }
                else v.UseSheetScale = 1;
                // IRAM: orthographic views show hidden edges dashed; pictorial (axonometric) views do not
                bool pictorial = name == "iso" || name == "trimetric" || name == "dimetric";
                string hl = HiddenLines(v, Bool(d, "hidden", !pictorial));
                doc.EditRebuild3();
                MoveTo(v, at[0], at[1]);
                sb.Append("created " + Describe(v) + ", " + hl + "\n");
            }
            doc.EditRebuild3();
            sb.Append(Overlaps(dwg));
            return Result.Text(sb.ToString().TrimEnd());
        }

        static Result Projected(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string err;
            var parent = FindView(dwg, a, "from", out err);
            if (parent == null) return Result.Fail(err);
            var at = Point(a, "at");
            if (at == null) return Result.Fail("at=[x,y] (sheet mm): left, right, above or below the parent view gives the direction");
            doc.ClearSelection2(true);
            doc.Extension.SelectByID2(parent.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
            var v = dwg.CreateUnfoldedViewAt3(at[0] / 1000, at[1] / 1000, 0, false);
            doc.ClearSelection2(true);
            if (v == null) return Result.Fail("projected view not created");
            string hl = HiddenLines(v, Bool(a, "hidden", true));
            doc.EditRebuild3();
            MoveTo(v, at[0], at[1]);
            return Result.Text("created " + Describe(v) + ", " + hl + "\n" + Overlaps(dwg));
        }

        static Result Move(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string err;
            var v = FindView(dwg, a, "view", out err);
            if (v == null) return Result.Fail(err);
            var at = Point(a, "at");
            if (at == null) return Result.Fail("at=[x,y]: the new centre of the view (sheet mm)");
            MoveTo(v, at[0], at[1]);
            doc.EditRebuild3();
            var c = Centre(v);
            string note = Math.Abs(c[0] - at[0]) > 0.5 || Math.Abs(c[1] - at[1]) > 0.5 ? " (aligned to its parent: it moves only along the alignment)" : "";
            return Result.Text("moved " + Describe(v) + note + "\n" + Overlaps(dwg));
        }

        static Result Scale(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string sc = Str(a, "scale");
            int num, den;
            if (Str(a, "view") == null)
            {
                if (sc == null || !ParseScale(sc, out num, out den)) return Result.Fail("scale=1:2 (the sheet, or view= one view)");
                ((Sheet)dwg.GetCurrentSheet()).SetScale(num, den, true, false);
                doc.EditRebuild3();
                return Result.Text("sheet scale " + num + ":" + den + "\n" + List(doc, dwg));
            }
            string err;
            var v = FindView(dwg, a, "view", out err);
            if (v == null) return Result.Fail(err);
            var c = Centre(v);
            if (sc == null || sc.Equals("sheet", StringComparison.OrdinalIgnoreCase)) v.UseSheetScale = 1;
            else if (ParseScale(sc, out num, out den)) { v.UseSheetScale = 0; v.ScaleDecimal = (double)num / den; }
            else return Result.Fail("scale=1:2 or sheet");
            doc.EditRebuild3();
            MoveTo(v, c[0], c[1]);
            string note = v.Type == (int)swDrawingViewTypes_e.swDrawingSectionView ? "\na scale change hatches the section again: repeat nohatch if you used it" : "";
            return Result.Text("scaled " + Describe(v) + note + "\n" + Overlaps(dwg));
        }

        // ------------------------------------------------------------------ section and hatching
        static Result Section(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            if (a.ContainsKey("replace")) return ReplaceBySection(doc, dwg, a);
            string err;
            var parent = FindView(dwg, a, "from", out err);
            if (parent == null) return Result.Fail(err);
            var through = Point3(a, "through") ?? new double[] { 0, 0, 0 };
            bool vertical = !string.Equals(Str(a, "line") ?? "vertical", "horizontal", StringComparison.OrdinalIgnoreCase);
            double s = parent.ScaleDecimal;
            var p = ToSheet(parent, through);
            var o = ToSheet(parent, new double[] { 0, 0, 0 });
            var ol = Outline(parent);
            // the view's sketch: its own transform from the sheet (verified: its origin is the view's Position, not the
            // model origin, and its unit is the sheet's; the two coincide only for a part centred on its origin)
            var skT = (double[])((MathTransform)((Sketch)parent.GetSketch()).ModelToSketchTransform).ArrayData;
            Func<double, double> sx = x => (x / 1000 * skT[0] * skT[12] + skT[9]) * 1000, sy = y => (y / 1000 * skT[4] * skT[12] + skT[10]) * 1000;
            double x1, y1, x2, y2;
            if (vertical) { x1 = x2 = sx(p[0]); y1 = sy(ol[1] - 5); y2 = sy(ol[3] + 5); }
            else { y1 = y2 = sy(p[1]); x1 = sx(ol[0] - 5); x2 = sx(ol[2] + 5); }

            var app = Conn.App;
            dwg.ActivateView(parent.Name);
            bool inf = app.GetUserPreferenceToggle((int)swUserPreferenceToggle_e.swSketchInference);
            app.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swSketchInference, false);
            var ln = doc.SketchManager.CreateLine(x1 / 1000, y1 / 1000, 0, x2 / 1000, y2 / 1000, 0);
            app.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swSketchInference, inf);
            if (ln == null) return Result.Fail("could not draw the section line in " + parent.Name);
            doc.ClearSelection2(true);
            ln.Select4(false, null);

            var pc = Centre(parent);
            double pw = ol[2] - ol[0], ph = ol[3] - ol[1];
            var at = Point(a, "at") ?? (vertical ? new[] { pc[0] + pw + 20, pc[1] } : new[] { pc[0], pc[1] - ph - 20 });
            int opt = Bool(a, "flip", false) ? (int)swCreateSectionViewAtOptions_e.swCreateSectionView_ChangeDirection : 0;
            string label = Str(a, "label") ?? "A";
            bool asm = parent.ReferencedDocument is AssemblyDoc;
            // an assembly section given no array of excluded components comes out uncut (verified): give an empty one
            var v = dwg.CreateSectionViewAt5(at[0] / 1000, at[1] / 1000, 0, label, opt, asm ? new object[0] : null, 0);
            if (v == null)
            {
                doc.ClearSelection2(true); ln.Select4(false, null); doc.Extension.DeleteSelection2(0);
                return Result.Fail("section not created (does the line cross the model in " + parent.Name + "? through= is a model point in mm)");
            }
            doc.ClearSelection2(true);
            // IRAM: a section shows no hidden edges (it would inherit its parent's dashed ones)
            string hlSec = HiddenLines(v, Bool(a, "hidden", false));
            string sc = Str(a, "scale");
            int num, den;
            if (sc != null && ParseScale(sc, out num, out den)) { v.UseSheetScale = 0; v.ScaleDecimal = (double)num / den; }
            doc.EditRebuild3();
            MoveTo(v, at[0], at[1]);
            doc.EditRebuild3();
            dwg.EditSheet();
            var dsec = (DrSection)v.GetSection();
            string labelNote = SectionLabelName(doc) + SectionLineFull(doc);
            string scope = asm ? SectionScope(doc, parent, dsec, a) : "";
            string side = ArrowSide(doc, dwg, v, dsec, a.ContainsKey("flip") || Bool(a, "keepdir", false));
            doc.EditRebuild3();
            if (side.Length > 0 && !side.StartsWith("WARNING")) { MoveTo(v, at[0], at[1]); doc.EditRebuild3(); }   // the reversed view is drawn off its place
            string rolling = UnhatchRolling(doc, v);
            Redraw(doc);
            int hatches = ((object[])v.GetFaceHatches() ?? new object[0]).Length;
            return Result.Text("section " + label + "-" + label + ": " + Describe(v) + ", " + hatches + " hatched face(s), " + hlSec + "\n"
                + scope + rolling + side + labelNote
                + (hatches == 0 && !asm ? "WARNING nothing hatched: the cutting line runs along a face or misses the material; give through=[x,y,z] (model mm) inside it\n" : "")
                + Overlaps(dwg));
        }

        /// Section scope (ISO 128-44 §4, IRAM 4507): fasteners, shafts, keys, pins, spokes and ribs are not cut lengthwise.
        /// Fasteners (Toolbox parts or custom property IsFastener=1) are left out by ExcludeFasteners; other components by
        /// exclude=[names]. Adjacent parts get different hatching (auto hatch). SetExcludedComponents takes the parent
        /// view's components as a DispatchWrapper[] (an object[] of the same is refused), and the view is drawn again only after one of its own settings changes.
        static string SectionScope(ModelDoc2 doc, View parent, DrSection sec, Dictionary<string, object> a)
        {
            object o;
            var names = a.TryGetValue("exclude", out o) && o is object[] ? ((object[])o).Select(x => Convert.ToString(x, Inv)).Where(x => !string.IsNullOrEmpty(x)).ToList() : new List<string>();
            var sb = new StringBuilder();
            var hits = new List<Component2>();
            var root = parent.RootDrawingComponent;
            foreach (DrawingComponent dc in root == null ? new object[0] : (object[])root.GetChildren() ?? new object[0])
            {
                var c = dc.Component;
                if (c == null) continue;
                string n = c.Name2.Split('/').Last();
                if (names.Any(x => n.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0)) hits.Add(c);
            }
            if (hits.Count > 0 && !sec.SetExcludedComponents(hits.Select(c => new System.Runtime.InteropServices.DispatchWrapper(c)).ToArray()))
                sb.Append("WARNING the components to leave uncut were not accepted\n");
            var missing = names.Where(x => !hits.Any(c => c.Name2.Split('/').Last().IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            if (missing.Count > 0) sb.Append("WARNING no top-level component matches: " + string.Join(", ", missing) + "\n");
            bool fast = Bool(a, "fasteners", true);
            sec.SetAutoHatch(Bool(a, "autohatch", true));
            sec.ExcludeFasteners = !fast; doc.EditRebuild3();
            sec.ExcludeFasteners = fast; doc.EditRebuild3();
            var ex = (object[])sec.GetExcludedComponents() ?? new object[0];
            sb.Append("not cut: " + (fast ? "fasteners (Toolbox or IsFastener=1)" : "no fasteners")
                + (ex.Length > 0 ? ", " + string.Join(", ", ex.Cast<Component2>().Select(c => c.Name2.Split('/').Last())) : "")
                + "; adjacent parts hatched differently\n");
            if (names.Count == 0)
                sb.Append("  ISO 128-44 / IRAM: shafts, keys, pins and spokes are not cut lengthwise either: exclude=['Shaft','Key'] (names or parts of names)\n");
            return sb.ToString();
        }

        /// First angle (ISO-E): a section lies on the side its arrows point to, like any view; third angle: the other side.
        /// GetArrowInfo gives each arrow as tail point then head point (the head touches the cutting line).
        static string ArrowSide(ModelDoc2 doc, DrawingDoc dwg, View v, DrSection sec, bool keep)
        {
            var ai = (double[])sec.GetArrowInfo();
            if (ai == null || ai.Length < 6) return "";
            bool first = ((double[])((Sheet)dwg.GetCurrentSheet()).GetProperties2())[4] != 0;
            var c = Centre(v);
            double dx = ai[3] - ai[0], dy = ai[4] - ai[1];
            double d = dx * (c[0] / 1000 - ai[3]) + dy * (c[1] / 1000 - ai[4]);
            if (first ? d >= 0 : d <= 0) return "";
            if (keep)
                return "WARNING the arrows point " + (first ? "away from" : "to") + " the section: in " + (first ? "first" : "third")
                    + " angle the section goes on the side the arrows point " + (first ? "to" : "away from") + "; move it there or leave out flip\n";
            sec.SetReversedCutDirection(!sec.GetReversedCutDirection());
            doc.EditRebuild3();
            return "cutting direction set so the arrows point " + (first ? "to the section (first angle)" : "away from the section (third angle)") + "\n";
        }

        /// IRAM 4507: the view of what is left after cutting is a "corte" (a "sección" is only the cut figure): a Spanish
        /// SOLIDWORKS labels it SECCIÓN A-A, so the drawing's section label name becomes CORTE.
        static string SectionLabelName(ModelDoc2 doc)
        {
            try
            {
                if (!(Conn.App.GetCurrentLanguage() ?? "").StartsWith("span", StringComparison.OrdinalIgnoreCase)) return "";
                var ext = doc.Extension;
                int opt = (int)swUserPreferenceOption_e.swDetailingSectionView;
                if (ext.GetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swDetailingSectionViewLabels_Name, 0) == (int)swDetailingViewLabelsName_e.swDetailingViewLabelsName_custom
                    && ext.GetUserPreferenceString((int)swUserPreferenceStringValue_e.swDetailingSectionViewLabels_CustomName, opt) == "CORTE") return "";
                ext.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swDetailingSectionViewLabels_PerStandard, 0, false);
                ext.SetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swDetailingSectionViewLabels_Name, 0, (int)swDetailingViewLabelsName_e.swDetailingViewLabelsName_custom);
                ext.SetUserPreferenceString((int)swUserPreferenceStringValue_e.swDetailingSectionViewLabels_CustomName, opt, "CORTE");
                return "section labels read CORTE A-A (IRAM 4507)\n";
            }
            catch { return ""; }
        }

        /// ISO 128-44 / IRAM 4507: the cutting plane is a thin long-dashed dotted line across the view, thick at its ends and
        /// changes of direction. SOLIDWORKS draws it whole only with the style "standard with connector"; the other styles
        /// leave just the two ends with their arrows (user's catch on the assembly section, 11/12/2026).
        static string SectionLineFull(ModelDoc2 doc)
        {
            try
            {
                var ext = doc.Extension;
                int pref = (int)swUserPreferenceIntegerValue_e.swDetailingSectionViewLineStyleDisplay;
                int want = (int)swDetailingSectionViewLineStyle_e.swDetailingSectionViewLineStyleDisplay_StandardWithConnector;
                if (ext.GetUserPreferenceInteger(pref, 0) == want) return "";
                ext.SetUserPreferenceInteger(pref, 0, want);
                doc.EditRebuild3();
                return "cutting line drawn whole, thin chain line between thick ends (ISO 128-44, IRAM 4507)\n";
            }
            catch { return ""; }
        }

        class HatchOwner { public FaceHatch H; public string Comp; public string Body; public bool Rolling; }

        /// The owner of each hatched face of a section. The face gives no body nor component, but it lies in the model's
        /// (assembly's) space on the cutting plane, and its edges run on faces of the body it cuts: the owner is the body
        /// on whose faces every edge's midpoint lies (verified on a bearing: races and balls told apart).
        static List<HatchOwner> HatchOwners(View v)
        {
            var mu = (MathUtility)Conn.App.GetMathUtility();
            var cands = new List<Tuple<string, Body2, MathTransform, bool, double[]>>();   // component, body, assembly->part, rolling, box
            Action<string, PartDoc, MathTransform> add = (comp, pd, inv) =>
            {
                var roll = RollingBodies(pd);
                foreach (Body2 b in (object[])pd.GetBodies2((int)swBodyType_e.swSolidBody, true) ?? new object[0])
                    cands.Add(Tuple.Create(comp, b, inv, roll.Contains(b.Name), (double[])b.GetBodyBox()));
            };
            var rd = v.ReferencedDocument;
            if (rd is AssemblyDoc)
            {
                foreach (Component2 c in (object[])((AssemblyDoc)rd).GetComponents(false) ?? new object[0])
                {
                    if (c.IsSuppressed()) continue;
                    var pd = c.GetModelDoc2() as PartDoc;
                    if (pd == null) continue;
                    var t = c.Transform2;
                    add(c.Name2.Split('/').Last(), pd, t == null ? null : (MathTransform)t.Inverse());
                }
            }
            else if (rd is PartDoc) add("(part)", (PartDoc)rd, null);
            var res = new List<HatchOwner>();
            foreach (FaceHatch fh in (object[])v.GetFaceHatches() ?? new object[0])
            {
                if (fh == null) continue;
                var ho = new HatchOwner { H = fh };
                res.Add(ho);
                var pts = new List<double[]>();
                foreach (Edge e in (object[])((Face2)fh.Face).GetEdges() ?? new object[0])
                {
                    var sp = (double[])e.GetCurveParams2();
                    var q = (double[])e.GetClosestPointOn((sp[0] + sp[3]) / 2, (sp[1] + sp[4]) / 2, (sp[2] + sp[5]) / 2);
                    if (q != null) pts.Add(new[] { q[0], q[1], q[2] });
                }
                if (pts.Count == 0) continue;
                foreach (var cd in cands)
                {
                    bool all = true;
                    foreach (var p0 in pts)
                    {
                        var p = cd.Item3 == null ? p0 : (double[])((MathPoint)((MathPoint)mu.CreatePoint(p0)).MultiplyTransform(cd.Item3)).ArrayData;
                        var bx = cd.Item5;
                        if (p[0] < bx[0] - 1e-6 || p[1] < bx[1] - 1e-6 || p[2] < bx[2] - 1e-6 || p[0] > bx[3] + 1e-6 || p[1] > bx[4] + 1e-6 || p[2] > bx[5] + 1e-6) { all = false; break; }
                        double best = 1;
                        foreach (Face2 bf in (object[])cd.Item2.GetFaces() ?? new object[0])
                        {
                            var cp = (double[])bf.GetClosestPointOn(p[0], p[1], p[2]);
                            if (cp == null) continue;
                            double d = Math.Sqrt((cp[0] - p[0]) * (cp[0] - p[0]) + (cp[1] - p[1]) * (cp[1] - p[1]) + (cp[2] - p[2]) * (cp[2] - p[2]));
                            if (d < best) best = d;
                            if (best < 1e-7) break;
                        }
                        if (best > 1e-6) { all = false; break; }
                    }
                    if (all) { ho.Comp = cd.Item1; ho.Body = cd.Item2.Name; ho.Rolling = cd.Item4; break; }
                }
            }
            return res;
        }

        /// Bodies of rolling elements in a part: named in its property (sw_toolbox sets it on bearings), or bodies holding 3 or
        /// more balls (sphere centres whose faces cover over half the sphere: a ball, not a socket or a race groove).
        static HashSet<string> RollingBodies(PartDoc pd)
        {
            var set = new HashSet<string>();
            try
            {
                string val, res; bool wasResolved, linkToProp;
                ((ModelDoc2)pd).Extension.get_CustomPropertyManager("").Get6(Toolbox.RollingProperty, false, out val, out res, out wasResolved, out linkToProp);
                foreach (var n in (res ?? "").Split(';')) if (n.Trim().Length > 0) set.Add(n.Trim());
            }
            catch { }
            foreach (Body2 b in (object[])pd.GetBodies2((int)swBodyType_e.swSolidBody, true) ?? new object[0])
            {
                var balls = new Dictionary<string, double>();
                foreach (Face2 f in (object[])b.GetFaces() ?? new object[0])
                {
                    var s = (Surface)f.GetSurface();
                    if (!s.IsSphere()) continue;
                    var sp = (double[])s.SphereParams;
                    string k = Math.Round(sp[0] * 1e5) + "," + Math.Round(sp[1] * 1e5) + "," + Math.Round(sp[2] * 1e5) + "," + Math.Round(sp[3] * 1e5);
                    double ar; balls.TryGetValue(k, out ar);
                    balls[k] = ar + f.GetArea() / (4 * Math.PI * sp[3] * sp[3]);
                }
                if (balls.Count(x => x.Value > 0.5) >= 3) set.Add(b.Name);
            }
            return set;
        }

        static void Unhatch(FaceHatch fh)
        {
            fh.UseMaterialHatch = false;
            fh.HatchScope = 0;
            fh.HatchType = 1;      // none (recipe/assembly-section-hatch: the face leaves GetFaceHatches)
        }

        /// ISO/IRAM: rolling elements (balls, rollers) are not hatched in a section.
        static string UnhatchRolling(ModelDoc2 doc, View v)
        {
            Redraw(doc);
            var hits = HatchOwners(v).Where(h => h.Rolling).ToList();
            if (hits.Count == 0) return "";
            foreach (var h in hits) Unhatch(h.H);
            Redraw(doc);
            return "rolling elements not hatched: " + string.Join(", ", hits.GroupBy(h => h.Comp + " (" + h.Body + ")").Select(g => g.Key + " " + g.Count() + " face(s)")) + "\n";
        }

        static Result NoHatch(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string err;
            var v = FindView(dwg, a, "view", out err);
            if (v == null) return Result.Fail(err);
            object o;
            var comps = a.TryGetValue("components", out o) && o is object[] ? ((object[])o).Select(x => Convert.ToString(x, Inv)).ToList() : new List<string>();
            bool all = Bool(a, "all", false);
            if (comps.Count == 0 && !all) return Result.Fail("components=[names or parts of names] (shafts, keys, fasteners, bearings) or all:true");
            // the hatched faces are only there once the view is drawn; each one's owner is found by geometry (HatchOwners)
            Redraw(doc);
            Func<string, bool> wanted = n => all || comps.Any(c => n.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0);
            var hits = new Dictionary<string, int>();
            var unknown = 0;
            var owners = HatchOwners(v);
            foreach (var h in owners)
            {
                if (h.Comp == null) { if (all) { Unhatch(h.H); unknown++; } continue; }
                if (!wanted(h.Comp)) continue;
                Unhatch(h.H);
                int k; hits.TryGetValue(h.Comp, out k); hits[h.Comp] = k + 1;
            }
            Redraw(doc);
            var sb = new StringBuilder("unhatched in " + v.Name + ": " + (hits.Count == 0 && unknown == 0 ? "nothing matched" : string.Join(", ", hits.Select(h => h.Key + " " + h.Value + " face(s)"))
                + (unknown > 0 ? (hits.Count > 0 ? ", " : "") + unknown + " face(s) of no component found" : "")));
            var here = owners.Where(h => h.Comp != null).Select(h => h.Comp).Distinct().ToList();
            if (hits.Count == 0 && !all)
                sb.Append(" (no hatched component of this view has " + string.Join(" or ", comps.Select(c => "'" + c + "'")) + " in its name; hatched here: "
                    + string.Join(", ", here) + ")");
            var others = here.Where(n => !wanted(n)).ToList();
            if (others.Count > 0) sb.Append("\nstill hatched: " + string.Join(", ", others));
            int lost = owners.Count(h => h.Comp == null);
            if (lost > 0 && !all) sb.Append("\n" + lost + " hatched face(s) whose component was not found: left as they are");
            return Result.Text(sb.ToString());
        }

        // ------------------------------------------------------------------ annotations
        static Result Annotations(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            var views = ViewsArg(dwg, a);
            string source = (Str(a, "source") ?? "dimxpert").ToLowerInvariant();
            var sb = new StringBuilder();
            doc.ForceRebuild3(false);     // without a full rebuild the import brings nothing (recipe/drawings)
            // and drawn after it: a view not drawn since the last rebuild (a section just made) takes no model dimension
            // (null), and the next view takes them instead (the section's 60 and 10 went to the front view)
            Redraw(doc);
            var before = views.ToDictionary(v => v.Name, v => v.GetAnnotationCount());
            var oldDims = new HashSet<string>(views.SelectMany(v => Dims(v)).Select(d => ((Annotation)d.GetAnnotation()).GetName() + "@" + ((Annotation)d.GetAnnotation()).Owner));
            // SOLIDWORKS sometimes inserts nothing into a view that is not drawn yet (a section just made: no error, null),
            // or brings no DimXpert annotation from a model it has not rebuilt: tried again after drawing the views
            // and rebuilding the models, at most twice (the visual regression caught it, 3 runs in 5)
            Func<View, bool> import = v =>
            {
                doc.ClearSelection2(true);
                doc.Extension.SelectByID2(v.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
                bool got;
                if (source == "model")
                {
                    var ins = dwg.InsertModelAnnotations3((int)swImportModelItemsSource_e.swImportModelItemsFromEntireModel,
                        (int)swInsertAnnotation_e.swInsertDimensionsMarkedForDrawing, false, false, false, true) as object[];
                    got = ins != null && ins.Length > 0;
                }
                else
                {
                    v.ImportAnnotations(false, Bool(a, "threads", true), true, Bool(a, "hidden_features", false), true);   // 3rd true: the DimXpert annotation views (false brings none)
                    got = true;   // no answer: whether any came is counted on the sheet
                }
                doc.ClearSelection2(true);
                return got;
            };
            Func<int> dimXpertOnSheet = () => Views(dwg).Sum(v => ((object[])v.GetAnnotations() ?? new object[0]).Cast<Annotation>().Count(x => x.IsDimXpert()));
            Func<int> dimXpertInModels = () => views.Select(v => v.ReferencedDocument as ModelDoc2).Where(m => m != null).Distinct()
                .Sum(m => ((object[])m.Extension.GetAnnotations() ?? new object[0]).Cast<Annotation>().Count(x => x.IsDimXpert()));
            var dbgImport = Bool(a, "debug", false) ? sb : null;
            var empty = views.OrderBy(v => v.Type == (int)swDrawingViewTypes_e.swDrawingSectionView ? 0 : 1).Where(v => !import(v)).ToList();
            if (dbgImport != null) dbgImport.Append("import: empty " + string.Join(", ", empty.Select(v => v.Name)) + "\n");
            for (int retry = 0; retry < 2; retry++)
            {
                Redraw(doc);   // imported annotations are counted only once the views are drawn again (before: 0, and a second import doubled them)
                bool noneFromModel = source != "model" && dimXpertOnSheet() == 0 && dimXpertInModels() > 0;
                if (source == "model" ? empty.Count == 0 : !noneFromModel) break;
                if (noneFromModel)
                {
                    foreach (var m in views.Select(v => v.ReferencedDocument as ModelDoc2).Where(m => m != null).Distinct()) m.ForceRebuild3(false);
                    int ae = 0;
                    Conn.App.ActivateDoc3(doc.GetTitle(), false, 0, ref ae);   // rebuilding a model can leave it the active window
                    empty = views.ToList();
                }
                // SOLIDWORKS finishes the previous insertion on its own time: a moment, then again
                System.Threading.Thread.Sleep(500 * (retry + 1));
                doc.ForceRebuild3(false);
                Redraw(doc);   // after the rebuild: a rebuild after the redraw left the view undrawn again (nothing inserted)
                empty = empty.Where(v => !import(v)).ToList();
                if (dbgImport != null) dbgImport.Append("import retry " + (retry + 1) + ": still empty " + string.Join(", ", empty.Select(v => v.Name)) + "\n");
            }
            // A view can get nothing while the sheet as a whole got some: the end view of a flange, right after its section
            // was made, took none of its annotation view's until a second import (verified 15/12; an agent worked round it by
            // turning the view 90° and back). Each view looking along an annotation view whose annotations are not on the
            // sheet is imported once more, after a full rebuild and redraw.
            if (source != "model")
            {
                Redraw(doc);
                var onSheetNames = new HashSet<string>(Views(dwg).SelectMany(v => ((object[])v.GetAnnotations() ?? new object[0]).Cast<Annotation>())
                    .Where(x => x.IsDimXpert() && !x.IsDangling()).Select(x => x.GetName()));
                var late = views.Where(v =>
                {
                    var m = v.ReferencedDocument as ModelDoc2;
                    if (m == null) return false;
                    return ((object[])m.Extension.AnnotationViews ?? new object[0]).Cast<AnnotationView>().Any(av =>
                    {
                        var q = (double[])av.GetViewRotation();
                        return Direction(v) == Axis(q[2], q[5], q[8]) && ((object[])av.Annotations ?? new object[0]).OfType<Annotation>()
                            .Any(x => x.IsDimXpert() && !onSheetNames.Contains(x.GetName()));
                    });
                }).ToList();
                if (late.Count > 0)
                {
                    System.Threading.Thread.Sleep(1000);
                    doc.ForceRebuild3(false);
                    Redraw(doc);
                    foreach (var v in late) import(v);
                    if (dbgImport != null) dbgImport.Append("import again (annotations of their direction missing): " + string.Join(", ", late.Select(v => v.Name)) + "\n");
                }
            }
            // the imported annotations only show up after the views are drawn again (counted right away: 0)
            Redraw(doc);
            // the dimensions this call brought in
            Func<DisplayDimension, string> key = d => ((Annotation)d.GetAnnotation()).GetName() + "@" + ((Annotation)d.GetAnnotation()).Owner;
            var added = views.SelectMany(v => Dims(v).Select(d => new { V = v, D = d })).Where(x => !oldDims.Contains(key(x.D))).ToList();
            object dl;
            if (added.Count == 0 && (a.ContainsKey("dims") || Bool(a, "basic", false)))
                sb.Append("dims/basic: no dimension was added by this import, nothing filtered\n");
            else if (a.TryGetValue("dims", out dl) && dl is object[])
            {
                // keep only the values asked for (source=model brings every dimension marked for drawings)
                var keep = Nums(dl);
                int removed = 0;
                foreach (var x in added.Where(x => !keep.Any(k => Math.Abs(Val(x.D) - k) < 1e-3)).ToList())
                {
                    doc.ClearSelection2(true);
                    if (((Annotation)x.D.GetAnnotation()).Select3(false, null) && doc.Extension.DeleteSelection2(0)) { removed++; added.Remove(x); }
                }
                doc.ClearSelection2(true);
                var missing = keep.Where(k => !added.Any(x => Math.Abs(Val(x.D) - k) < 1e-3)).ToList();
                sb.Append("dims filter: kept " + string.Join(", ", added.Select(x => F(Val(x.D)))) + ", removed " + removed
                    + (missing.Count > 0 ? "; NOT found: " + string.Join(", ", missing.Select(F)) : "") + "\n");
            }
            else if (source == "model" && added.Count > 0)
            {
                // all the dimensions marked for drawings came: say which and from where, so the unwanted ones can go
                // (an agent wanting one PCD got 9 profile radii and no way to tell them apart)
                var bySrc = added.GroupBy(x => { var fn = x.D.GetDimension2(0).FullName ?? ""; var parts = fn.Split('@'); return parts.Length > 1 ? parts[1] : "?"; }).ToList();
                sb.Append("from the model: " + added.Count + " dimension(s), all those marked for drawings:\n");
                foreach (var g in bySrc)
                    foreach (var gv in g.GroupBy(x => x.V.Name))
                        sb.Append("  " + g.Key + " -> '" + gv.Key + "': " + string.Join(", ", gv.Select(x => F(Val(x.D)))) + "\n");
                sb.Append("  to remove one: action=edit do=delete dim=<value> (view=<name> if several); to bring only some, pass dims:[values] in this call\n");
            }
            if (Bool(a, "basic", false) && added.Count > 0)
            {
                foreach (var x in added) x.D.GetDimension2(0).Tolerance.Type = (int)swTolType_e.swTolBASIC;
                sb.Append("basic: " + string.Join(", ", added.Select(x => F(Val(x.D)))) + "\n");
            }
            // a diameter on a cosmetic thread shows the thread's callout (M42x1,5-6g), not Ø42 ± tolerance
            // every diameter of these views, not only the ones just imported: an agent saw the Ø42 back as 42±0.25 after a
            // second pass (not reproduced 17/12); any later import puts the callout back
            if (Bool(a, "threads", true))
                foreach (var x in views.SelectMany(v => Dims(v).Select(d => new { V = v, D = d })))
                {
                    var m = x.V.ReferencedDocument as ModelDoc2;
                    var callout = m == null ? null : ThreadCallout(m, Val(x.D));
                    if (callout == null) continue;
                    string prefix = x.D.GetText((int)swDimensionTextParts_e.swDimensionTextPrefix) ?? "";
                    if (prefix == callout) continue;   // already shown: SetText(All, …) is read back as the prefix
                    if (prefix.IndexOf("DIAM", StringComparison.OrdinalIgnoreCase) < 0 && prefix.IndexOf("Ø", StringComparison.Ordinal) < 0 && x.D.Type2 != (int)swDimensionType_e.swDiameterDimension) continue;
                    x.D.SetText((int)swDimensionTextParts_e.swDimensionTextAll, callout);
                    sb.Append("thread: the Ø" + F(Val(x.D)) + " in '" + x.V.Name + "' shows " + callout + "\n");
                }
            Redraw(doc);
            foreach (var v in views)
                sb.Append(v.Name + ": " + (v.GetAnnotationCount() - before[v.Name]) + " annotation(s) added, " + v.GetAnnotationCount() + " in all\n");
            sb.Append(HiddenDimsReport(dwg, views));
            sb.Append(DatumReport(dwg, views));
            if (source != "model")
            {
                // DimXpert annotations come only into a view looking along their annotation view: say how many stay out
                var models = views.Select(v => v.ReferencedDocument as ModelDoc2).Where(m => m != null).Distinct().ToList();
                int inModel = models.Sum(m => ((object[])m.Extension.GetAnnotations() ?? new object[0]).Cast<Annotation>().Count(x => x.IsDimXpert()));
                int inDrawing = Views(dwg).Sum(v => ((object[])v.GetAnnotations() ?? new object[0]).Cast<Annotation>().Count(x => x.IsDimXpert() && !x.IsDangling()));   // a dangling one is not shown
                sb.Append("DimXpert: " + inDrawing + " of " + inModel + " model annotations are on this sheet");
                sb.Append("\n");
                if (inDrawing < inModel)
                {
                    // where they are: the model's annotation views and the drawing views, by direction; an imported annotation
                    // keeps its name in the model (TXD1, a detail item), which tells the ones on the sheet (a section looking the
                    // opposite way of its annotation view still took them: by direction alone they were listed as missing)
                    var namesOnSheet = new HashSet<string>(Views(dwg).SelectMany(v => ((object[])v.GetAnnotations() ?? new object[0]).Cast<Annotation>())
                        .Where(x => x.IsDimXpert() && !x.IsDangling()).Select(x => x.GetName()));
                    foreach (var m in models)
                    {
                        int k = 0;
                        double mu; Sw.DocUnit(m, out mu);
                        var avs = ((object[])m.Extension.AnnotationViews ?? new object[0]).Cast<AnnotationView>().ToList();
                        Func<AnnotationView, bool> onSheet = av =>
                        {
                            var q = (double[])av.GetViewRotation();
                            return Views(dwg).Any(v => v.ReferencedDocument is ModelDoc2 && Direction(v) == Axis(q[2], q[5], q[8]));
                        };
                        var usedStd = avs.Where(onSheet).Select(av => { var q = (double[])av.GetViewRotation(); return Sw.ViewAlong(m, q[2], q[5], q[8]); }).FirstOrDefault(s => s != null);
                        foreach (var av in avs)
                        {
                            k++;
                            if (av.AnnotationCount == 0) continue;
                            var r = (double[])av.GetViewRotation();
                            string std = Sw.ViewAlong(m, r[2], r[5], r[8]);
                            var those = ((object[])av.Annotations ?? new object[0]).OfType<Annotation>().Where(x => x.IsDimXpert() && !namesOnSheet.Contains(x.GetName())).ToList();
                            bool shown = onSheet(av) || those.Count == 0;
                            sb.Append("  " + Path.GetFileName(m.GetPathName()) + " annotation view " + k + ": " + av.AnnotationCount + " annotation(s), looks along " + Axis(r[2], r[5], r[8])
                                + ", rotation " + string.Join(" ", r.Take(9).Select(F))
                                + (std == null ? "" : " -> the '" + std + "' standard view of this model looks that way" + (shown ? (those.Count == 0 ? " (all of them on this sheet)" : " (a view on this sheet does)") : ": add one (views:[{view:'" + std + "'}]) or a section along it, and import again"))
                                + "\n");
                            if (those.Count > 0)
                            {
                                foreach (var an in those) sb.Append("    not on the sheet: " + DimXpert.AnnoId(an, mu) + "\n");
                                // another annotation view looks the same way and its annotations did come: the sheet takes that one only
                                var twin = avs.FirstOrDefault(o2 => o2 != av && ((object[])o2.Annotations ?? new object[0]).OfType<Annotation>().Any(x => x.IsDimXpert() && namesOnSheet.Contains(x.GetName()))
                                    && Axis(((double[])o2.GetViewRotation())[2], ((double[])o2.GetViewRotation())[5], ((double[])o2.GetViewRotation())[8]) == Axis(r[2], r[5], r[8]));
                                if (twin != null)
                                    sb.Append("    annotation view " + (avs.IndexOf(twin) + 1) + " looks the same way and its annotations did come: a drawing view takes those of one only. "
                                        + "Move these there in the part: sw_dimxpert action=views move=[" + string.Join(", ", those.Select(x => "'" + x.GetName() + "'")) + "] to='" + (avs.IndexOf(twin) + 1) + "', then import again\n");
                                if (twin == null && onSheet(av) && !Bool(a, "hidden_features", false))
                                    // verified 15/12 (flange, a hub split by a thread undercut): SOLIDWORKS classes some features in
                                    // plain view as hidden and leaves their annotations out; IncludeHiddenFeatureItems brings them
                                    sb.Append("    a view on this sheet looks this way, so SOLIDWORKS may have classed them as hidden features (it does so with\n"
                                        + "    faces in plain view, e.g. a hub split by a groove): import again with hidden_features:true, then check with\n"
                                        + "    sw_view and delete (edit do=delete) the ones on geometry the view really does not show\n");
                                if (twin == null && usedStd != null && those.Count > 0)
                                {
                                    sb.Append("    or move them in the part to a view this sheet uses: sw_dimxpert action=views move=["
                                        + string.Join(", ", those.Select(x => "'" + x.GetName() + "'")) + "] to='" + usedStd + "', then import again\n");
                                }
                            }
                        }
                    }
                    foreach (var v in Views(dwg)) sb.Append("  drawing view '" + v.Name + "' looks along " + Direction(v) + ", rotation " + string.Join(" ", Rot(v).Select(F)) + "\n");
                    sb.Append("  A DimXpert annotation comes only into a drawing view that looks at the model as its annotation view does.\n"
                        + "  A section takes them only on one side of its parent: if a section got none, place it on the other side\n"
                        + "  (first angle: a section of a view along the axis goes to its left) or use flip:true; the reported rotations\n"
                        + "  can be equal for both sides, or move them in the part to a view this sheet uses (sw_dimxpert action=views).\n"
                        + "  Do not draw datums or frames on the drawing instead: they would have no link to the part.\n");
                }
            }
            doc.EditRebuild3();
            sb.Append(Dangling(dwg));
            return Result.Text(sb.ToString().TrimEnd());
        }

/// SOLIDWORKS' auto arrange of the dimensions of each view (spacing in mm, default 6): a first tidy-up, then read it
        /// with sw_view region and move what still collides.
        static Result Arrange(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            object o;
            double gap = a.TryGetValue("gap", out o) ? Convert.ToDouble(o, Inv) : 6;
            var sb = new StringBuilder();
            foreach (var v in ViewsArg(dwg, a))
            {
                var dims = Dims(v);
                if (dims.Count == 0) continue;
                doc.ClearSelection2(true);
                int n = 0;
                foreach (var d in dims) if (((Annotation)d.GetAnnotation()).Select3(n > 0, null)) n++;
                bool ok = doc.Extension.AlignDimensions((int)swAlignDimensionType_e.swAlignDimensionType_AutoArrange, gap / 1000);
                doc.ClearSelection2(true);
                sb.Append(v.Name + ": " + n + " dimension(s) " + (ok ? "arranged" : "NOT arranged") + "\n");
            }
            Redraw(doc);
            foreach (var v in ViewsArg(dwg, a)) sb.Append(Separate(doc, dwg, v));
            foreach (var v in ViewsArg(dwg, a)) sb.Append(LabelBelow(doc, v));
            Redraw(doc);
            var dbg = Bool(a, "debug", false) ? new StringBuilder() : null;
            string clr = ClearDims(doc, dwg, ViewsArg(dwg, a).ToList(), dbg);
            if (dbg != null) sb.Append(dbg);
            foreach (var w in clr.Split('\n').Where(l => l.StartsWith("WARNING ")))
                Progress.Manual(Progress.L("Plano " + doc.GetTitle() + ": reacomodar a mano: ", "Drawing " + doc.GetTitle() + ": arrange by hand: ") + w.Substring(8).Trim(),
                                Progress.L("Jeannot no encontró lugar libre", "Jeannot found no free place"));
            sb.Append(clr.Length > 0 ? clr : "no dimension text touches an edge, another dimension or a note\n");
            sb.Append(Overlaps(dwg));
            sb.Append(DatumReport(dwg, ViewsArg(dwg, a)));
            return Result.Text(sb.Length == 0 ? "no dimensions" : sb.ToString().TrimEnd());
        }

        /// The view's label (SECCIÓN A-A: the view's note with no text of its own) moved below its lowest dimension when
        /// the arranged dimensions cover it. Dimension extents from their display data (lines: 4 header values, then
        /// x1 y1 z1 x2 y2 z2 in sheet metres; texts: x y z).
        static string LabelBelow(ModelDoc2 doc, View v)
        {
            Note label = null;
            double minY = double.MaxValue;
            foreach (Annotation an in (object[])v.GetAnnotations() ?? new object[0])
            {
                if (an == null) continue;
                var n = an.GetSpecificAnnotation() as Note;
                if (n != null) { if (label == null && (n.GetText() ?? "").Trim() == "") label = n; continue; }
                if (an.GetType() != (int)swAnnotationType_e.swDisplayDimension) continue;
                var dd = an.GetDisplayData() as DisplayData;
                if (dd == null) continue;
                for (int i = 0; i < dd.GetLineCount(); i++)
                {
                    var l = dd.GetLineAtIndex3(i) as double[];
                    if (l == null || l.Length < 10) continue;
                    if (Math.Abs(l[4]) + Math.Abs(l[5]) > 1e-6) minY = Math.Min(minY, l[5]);
                    if (Math.Abs(l[7]) + Math.Abs(l[8]) > 1e-6) minY = Math.Min(minY, l[8]);
                }
                for (int i = 0; i < dd.GetTextCount(); i++)
                {
                    var p = dd.GetTextPositionAtIndex(i) as double[];
                    if (p != null && p.Length >= 2 && Math.Abs(p[0]) + Math.Abs(p[1]) > 1e-6) minY = Math.Min(minY, p[1] - 0.004);   // below the text's baseline
                }
            }
            if (label == null || minY == double.MaxValue) return "";
            var e = label.GetExtent() as double[];
            if (e == null) return "";
            var la = (Annotation)label.GetAnnotation();
            var pos = (double[])la.GetPosition();
            double dy = Math.Max(0, e[4] - (minY - 0.004));   // 0: already below the dimensions (still checked below)
            if (dy < 0.0005) dy = 0;                              // tenths of a millimetre: leave it
            double need = Math.Max(0, 0.01 - (e[1] - dy));   // metres the view must go up for the label to fit
            // nor on the title block: the sheet format's texts under the label's new place
            var sheetView = ((DrawingDoc)doc).GetFirstView() as View;
            foreach (Annotation fa in (object[])(sheetView == null ? null : sheetView.GetAnnotations()) ?? new object[0])
            {
                if (fa == null || fa.OwnerType != (int)swAnnotationOwner_e.swAnnotationOwner_DrawingTemplate) continue;
                var fn = fa.GetSpecificAnnotation() as Note;
                var fe = fn == null ? null : fn.GetExtent() as double[];
                if (fe == null || fe[3] < e[0] || fe[0] > e[3]) continue;
                if (fe[4] > e[1] - dy && fe[1] < e[4] - dy) need = Math.Max(need, fe[4] + 0.003 - (e[1] - dy));
            }
            string raised = "";
            if (need > 0)
            {
                raised = RaiseRow((DrawingDoc)doc, v, need * 1000);
                pos = (double[])la.GetPosition();   // the label went up with the view
            }
            if (dy == 0 && raised == "") return "";
            la.SetPosition2(pos[0], pos[1] - dy, pos.Length > 2 ? pos[2] : 0);
            Redraw(doc);
            return raised + (dy > 0 ? v.Name + ": label moved down " + F(dy * 1000) + " mm, below the dimensions\n" : "");
        }

        /// The views on the same row as v (aligned ones share it) moved up by mm, so the alignment stays.
        static string RaiseRow(DrawingDoc dwg, View v, double mm)
        {
            double y = Centre(v)[1];
            var row = Views(dwg).Where(x => Math.Abs(Centre(x)[1] - y) < 0.5).ToList();
            foreach (var x in row) { var c = Centre(x); MoveTo(x, c[0], c[1] + mm); }
            ((ModelDoc2)dwg).EditRebuild3();
            return "raised " + string.Join(", ", row.Select(x => "'" + x.Name + "'")) + " by " + F(mm) + " mm to make room below\n";
        }

        /// The sheet box [x1,y1,x2,y2] (m) of a view's dimensions, from their display data (null without dimensions).
        static double[] DimsBox(View v)
        {
            double x1 = double.MaxValue, y1 = double.MaxValue, x2 = double.MinValue, y2 = double.MinValue;
            Action<double, double> add = (x, y) => { if (Math.Abs(x) + Math.Abs(y) < 1e-6) return; x1 = Math.Min(x1, x); y1 = Math.Min(y1, y); x2 = Math.Max(x2, x); y2 = Math.Max(y2, y); };
            foreach (Annotation an in (object[])v.GetAnnotations() ?? new object[0])
            {
                if (an == null || an.GetType() != (int)swAnnotationType_e.swDisplayDimension) continue;
                var dd = an.GetDisplayData() as DisplayData;
                if (dd == null) continue;
                for (int i = 0; i < dd.GetLineCount(); i++)
                {
                    var l = dd.GetLineAtIndex3(i) as double[];
                    if (l == null || l.Length < 10) continue;
                    add(l[4], l[5]); add(l[7], l[8]);
                }
                for (int i = 0; i < dd.GetTextCount(); i++)
                {
                    var p = dd.GetTextPositionAtIndex(i) as double[];
                    if (p != null && p.Length >= 2) add(p[0], p[1]);
                }
            }
            return x1 == double.MaxValue ? null : new[] { x1, y1, x2, y2 };
        }

        /// Other views that v's dimensions run into are moved away from v (sideways on its row, else up or down) by the
        /// overlap and 8 mm.
        static string Separate(ModelDoc2 doc, DrawingDoc dwg, View v)
        {
            var b = DimsBox(v);
            if (b == null) return "";
            var sb = new StringBuilder();
            var vc = Centre(v);
            foreach (var o in Views(dwg).Where(x => x.Name != v.Name))
            {
                var ol = Outline(o);   // mm
                double bx1 = b[0] * 1000, by1 = b[1] * 1000, bx2 = b[2] * 1000, by2 = b[3] * 1000;
                if (ol[2] < bx1 || ol[0] > bx2 || ol[3] < by1 || ol[1] > by2) continue;
                var oc = Centre(o);
                double dx = 0, dy = 0;
                if (Math.Abs(oc[1] - vc[1]) < 0.5 || Math.Abs(oc[0] - vc[0]) > Math.Abs(oc[1] - vc[1]))
                    dx = oc[0] < vc[0] ? -(ol[2] - bx1 + 8) : (bx2 - ol[0] + 8);
                else
                    dy = oc[1] < vc[1] ? -(ol[3] - by1 + 8) : (by2 - ol[1] + 8);
                // never off the sheet (10 mm margin): what the other view cannot take, this view takes the other way
                var sz = SheetSize(dwg);
                double cdx = Math.Max(10 - ol[0], Math.Min(sz[0] - 10 - ol[2], dx));
                double cdy = Math.Max(10 - ol[1], Math.Min(sz[1] - 10 - ol[3], dy));
                double rx = dx - cdx, ry = dy - cdy;
                MoveTo(o, oc[0] + cdx, oc[1] + cdy);
                // a view aligned to the one moved follows it: put it back, less what it has to take itself
                var nc = Centre(v);
                double tx = vc[0] - rx, ty = vc[1] - ry;
                if (Math.Abs(nc[0] - tx) > 0.01 || Math.Abs(nc[1] - ty) > 0.01) { MoveTo(v, tx, ty); doc.EditRebuild3(); vc = Centre(v); b = DimsBox(v) ?? b; }
                sb.Append("moved '" + o.Name + "' " + F(Math.Abs(cdx + cdy)) + " mm away from the dimensions of '" + v.Name + "'"
                    + (Math.Abs(rx + ry) > 0.01 ? ", and '" + v.Name + "' " + F(Math.Abs(rx + ry)) + " mm the other way (the sheet edge)" : "") + "\n");
            }
            if (sb.Length > 0) doc.EditRebuild3();
            return sb.ToString();
        }

        // ------------------------------------------------------------------ annotations clear of everything else
        /// One annotation as something that takes room on the sheet (mm): its text box and its lines. A frame attached to
        /// a dimension shares the dimension's family: the two sit together and move together.
        class Item { public Annotation A; public View V; public string Family, Id, Kind; public double[] Box; public List<double[]> Lines = new List<double[]>(); public bool Movable; }

        /// The sheet box (mm) of an annotation's text: each text piece is a run of InBoxWidth along its angle from its
        /// position, the text height high (display data, sheet metres). Null when it has no text.
        static double[] TextBox(Annotation an)
        {
            var dd = an.GetDisplayData() as DisplayData;
            if (dd == null) return null;
            double x1 = double.MaxValue, y1 = double.MaxValue, x2 = double.MinValue, y2 = double.MinValue;
            for (int i = 0; i < dd.GetTextCount(); i++)
            {
                var p = dd.GetTextPositionAtIndex(i) as double[];
                if (p == null || p.Length < 2 || Math.Abs(p[0]) + Math.Abs(p[1]) < 1e-9) continue;
                string t = dd.GetTextAtIndex(i) ?? "";
                if (t.Trim() == "") continue;
                double h = dd.GetTextHeightAtIndex(i), w = dd.GetTextInBoxWidthAtIndex(i), ang = dd.GetTextAngleAtIndex(i);
                if (w <= 0) w = h * 0.7 * t.Length;
                double ux = Math.Cos(ang), uy = Math.Sin(ang), nx = -uy, ny = ux;
                foreach (var c in new[] { new[] { 0.0, 0.0 }, new[] { w, 0.0 }, new[] { 0.0, h }, new[] { w, h } })
                {
                    double x = p[0] + c[0] * ux + c[1] * nx, y = p[1] + c[0] * uy + c[1] * ny;
                    x1 = Math.Min(x1, x); y1 = Math.Min(y1, y); x2 = Math.Max(x2, x); y2 = Math.Max(y2, y);
                }
            }
            return x1 == double.MaxValue ? null : new[] { x1 * 1000, y1 * 1000, x2 * 1000, y2 * 1000 };
        }

        /// An annotation's own lines (dimension, extension, leader, frame), sheet mm.
        static List<double[]> AnnoLines(Annotation an)
        {
            var l = new List<double[]>();
            var dd = an.GetDisplayData() as DisplayData;
            if (dd == null) return l;
            for (int i = 0; i < dd.GetLineCount(); i++)
            {
                var s = dd.GetLineAtIndex3(i) as double[];
                if (s == null || s.Length < 10) continue;
                l.Add(new[] { s[4] * 1000, s[5] * 1000, s[7] * 1000, s[8] * 1000 });
            }
            return l;
        }

        /// The drawn edges of a view (hatch left out) as sheet segments in mm, from GetPolylines7.
        static List<double[]> EdgeSegs(View v)
        {
            var segs = new List<double[]>();
            object pl;
            try { v.GetPolylines7(1, out pl); } catch { return segs; }
            var d = pl as double[];
            if (d == null) return segs;
            var t = (double[])((MathTransform)v.ModelToViewTransform).ArrayData;
            // the points come already turned to the view (x, y on the sheet, z depth), unscaled, from the model origin
            Func<int, double[]> at = k => new[] { (t[12] * d[k] + t[9]) * 1000, (t[12] * d[k + 1] + t[10]) * 1000 };
            int i = 0;
            while (i + 1 < d.Length)
            {
                int gs = (int)d[i + 1];
                int npAt = i + 2 + gs + 6;
                if (npAt >= d.Length) break;
                int np = (int)d[npAt], p0 = npAt + 1;
                if (np < 0 || p0 + 3 * np > d.Length) break;
                for (int k = 1; k < np; k++)
                {
                    var a = at(p0 + 3 * (k - 1)); var b = at(p0 + 3 * k);
                    segs.Add(new[] { a[0], a[1], b[0], b[1] });
                }
                i = p0 + 3 * np;
            }
            return segs;
        }

        static bool BoxesMeet(double[] a, double[] b) { return a[0] < b[2] && b[0] < a[2] && a[1] < b[3] && b[1] < a[3]; }

        /// Whether a segment crosses or lies in a box (Liang-Barsky clipping).
        static bool SegHitsBox(double[] s, double[] b)
        {
            double t0 = 0, t1 = 1, dx = s[2] - s[0], dy = s[3] - s[1];
            var p = new[] { -dx, dx, -dy, dy };
            var q = new[] { s[0] - b[0], b[2] - s[0], s[1] - b[1], b[3] - s[1] };
            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(p[i]) < 1e-12) { if (q[i] < 0) return false; continue; }
                double r = q[i] / p[i];
                if (p[i] < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
                else { if (r < t0) return false; if (r < t1) t1 = r; }
            }
            return true;
        }

        static double[] Grow(double[] b, double m) { return new[] { b[0] - m, b[1] - m, b[2] + m, b[3] + m }; }

        /// Every annotation of the sheet (title block included) with its room; the dimensions and frames on their own of the
        /// views given can move (a datum tag never: its triangle marks its feature).
        static List<Item> Items(DrawingDoc dwg, List<View> which)
        {
            var names = new HashSet<string>(which.Select(v => v.Name));
            var l = new List<Item>();
            foreach (var x in Annos(dwg, true))
            {
                if (x.A.Visible == (int)swAnnotationVisibilityState_e.swAnnotationHidden) continue;   // hidden: takes no room
                var it = new Item { A = x.A, V = x.V, Kind = x.Kind, Family = x.V.Name + "|" + x.A.GetName() };
                it.Id = x.A.OwnerType == (int)swAnnotationOwner_e.swAnnotationOwner_DrawingTemplate ? "the title block"
                    : x.Kind + " '" + Shorten(x.Text ?? "", 24) + "' in '" + x.V.Name + "'";
                if (x.Kind == "note")
                {
                    var e = ((Note)x.A.GetSpecificAnnotation()).GetExtent() as double[];
                    if (e == null || e.Length < 6 || Math.Abs(e[3] - e[0]) < 1e-6) continue;
                    it.Box = new[] { e[0] * 1000, e[1] * 1000, e[3] * 1000, e[4] * 1000 };
                }
                else
                {
                    it.Box = TextBox(x.A);
                    it.Lines = AnnoLines(x.A);
                    if (it.Box != null && (x.Kind == "frame" || x.Kind == "datum")) it.Box = Grow(it.Box, 1.2);   // the frame around the text
                }
                if (x.Kind == "frame")
                {
                    // a frame under a dimension belongs to it (attached entity of type dimension)
                    var types = x.A.GetAttachedEntityTypes() as int[];
                    var ents = x.A.GetAttachedEntities3() as object[];
                    for (int i = 0; types != null && ents != null && i < Math.Min(types.Length, ents.Length); i++)
                    {
                        var dd = ents[i] as DisplayDimension;
                        if (types[i] == (int)swSelectType_e.swSelDIMENSIONS && dd != null) it.Family = x.V.Name + "|" + ((Annotation)dd.GetAnnotation()).GetName();
                    }
                }
                it.Movable = names.Contains(x.V.Name) && it.Box != null
                    && (x.Kind == "dimension" || (x.Kind == "frame" && it.Family == x.V.Name + "|" + x.A.GetName()));
                l.Add(it);
            }
            return l;
        }

        /// What a box runs into, other than its own family: an edge, another annotation's text or lines.
        static string HitBy(double[] box, string family, List<Item> items, List<double[]> edges, List<string> edgeOwner, Annotation self = null)
        {
            foreach (var o in items)
            {
                if (o.Family == family)
                {
                    // its own frame: only text on text counts (they sit side by side, joined by lines)
                    if (self != null && o.A != self && o.Box != null && BoxesMeet(Grow(box, -0.3), o.Box)) return o.Id;
                    continue;
                }
                if (o.Box != null && BoxesMeet(box, o.Box)) return o.Id;
                foreach (var s in o.Lines) if (SegHitsBox(s, box)) return o.Id;
            }
            for (int i = 0; i < edges.Count; i++) if (SegHitsBox(edges[i], box)) return edgeOwner[i];
            return null;
        }

        /// Every dimension and loose frame of the views given is kept off the part's edges, the other
        /// annotations (their texts and lines), the other views and the sheet's edge: one that touches any is moved by the
        /// least distance (1 mm steps, up to 40 mm) that clears it, away from its view's centre (straight out for a
        /// diameter or radius, square to the text for the others, then along it); what cannot be cleared is named in a
        /// WARNING.
        static string ClearDims(ModelDoc2 doc, DrawingDoc dwg, List<View> which, StringBuilder dbg = null)
        {
            const double clear = 0.8;   // mm around a text
            var all = Views(dwg);
            var size = SheetSize(dwg);
            var edges = new List<double[]>(); var edgeOwner = new List<string>();
            foreach (var v in all) foreach (var s in EdgeSegs(v)) { edges.Add(s); edgeOwner.Add("the part's edges in '" + v.Name + "'"); }
            var sb = new StringBuilder();
            var items = Items(dwg, which);
            int moved = 0;
            var order = items.Where(x => x.Movable).Select(x => x.Family).Distinct().ToList();
            foreach (var fam in order)
            {
                var it = Items(dwg, which).FirstOrDefault(x => x.Family == fam && x.Movable);
                if (it == null) continue;
                items = Items(dwg, which);
                var v = it.V;
                var vc = Centre(v);
                var others = all.Where(x => x.Name != v.Name).Select(x => Outline(x)).ToList();
                Func<double[], string> hit = b =>
                {
                    if (b[0] < 10 || b[1] < 10 || b[2] > size[0] - 10 || b[3] > size[1] - 10) return "the sheet's edge";
                    foreach (var o in others) if (BoxesMeet(b, o)) return "another view";
                    return HitBy(b, fam, items, edges, edgeOwner);
                };
                var tb = it.Box;
                string what = hit(Grow(tb, clear));
                if (what == null) continue;
                double cx = (tb[0] + tb[2]) / 2 - vc[0], cy = (tb[1] + tb[3]) / 2 - vc[1], cl = Math.Sqrt(cx * cx + cy * cy);
                if (cl < 1e-6) { cx = 0; cy = 1; cl = 1; }
                cx /= cl; cy /= cl;
                var ddata = it.A.GetDisplayData() as DisplayData;
                double ang = ddata != null && ddata.GetTextCount() > 0 ? ddata.GetTextAngleAtIndex(0) : 0;
                double nx = -Math.Sin(ang), ny = Math.Cos(ang);
                if (nx * cx + ny * cy < 0) { nx = -nx; ny = -ny; }
                double ux = Math.Cos(ang), uy = Math.Sin(ang);
                if (ux * cx + uy * cy < 0) { ux = -ux; uy = -uy; }
                var dd = it.A.GetSpecificAnnotation() as DisplayDimension;
                int type = dd == null ? -1 : dd.Type2;
                bool radial = dd == null || type == (int)swDimensionType_e.swDiameterDimension || type == (int)swDimensionType_e.swRadialDimension;
                var dirs = radial ? new[] { new[] { cx, cy }, new[] { nx, ny }, new[] { -nx, -ny } } : new[] { new[] { nx, ny }, new[] { ux, uy }, new[] { -ux, -uy } };
                if (dbg != null) dbg.Append("  " + it.Id + " box " + string.Join(" ", tb.Select(F)) + " hits " + what + "\n");
                // the free places nearest first; each tried for real, as SOLIDWORKS may put the text elsewhere
                // (a dimension's text keeps to its line), and taken back when it lands on something
                var pos = (double[])it.A.GetPosition();
                double[] best = null;
                int tries = 0;
                for (int step = 1; step <= 40 && best == null && tries < 6; step++)
                    foreach (var dv in dirs)
                    {
                        double ox = dv[0] * step, oy = dv[1] * step;
                        if (hit(Grow(new[] { tb[0] + ox, tb[1] + oy, tb[2] + ox, tb[3] + oy }, clear)) != null) continue;
                        tries++;
                        it.A.SetPosition2(pos[0] + ox / 1000, pos[1] + oy / 1000, pos.Length > 2 ? pos[2] : 0);
                        doc.GraphicsRedraw2();
                        var nb = TextBox(it.A);
                        string landed = nb == null ? null : hit(nb);
                        if (dbg != null) dbg.Append("    try " + F(ox) + "," + F(oy) + " -> " + (nb == null ? "?" : string.Join(" ", nb.Select(F))) + (landed == null ? " free" : " hits " + landed) + "\n");
                        if (landed == null) { best = new[] { ox, oy }; break; }
                        it.A.SetPosition2(pos[0], pos[1], pos.Length > 2 ? pos[2] : 0);
                        if (tries >= 6) break;
                    }
                if (best == null) { doc.GraphicsRedraw2(); sb.Append("WARNING " + it.Id + " touches " + what + " and has no free place within 40 mm: move it (action edit)\n"); continue; }
                moved++;
                sb.Append(it.Id + " moved " + F(Math.Sqrt(best[0] * best[0] + best[1] * best[1])) + " mm, off " + what + "\n");
            }
            if (moved > 0) Redraw(doc);
            // where the texts really landed (a dimension's line and its frame follow its text)
            items = Items(dwg, which);
            foreach (var it in items.Where(x => x.Movable || (x.Kind == "frame" && which.Any(v => v.Name == x.V.Name) && x.Box != null)))
            {
                string what = HitBy(it.Box, it.Family, items, edges, edgeOwner, it.A);
                if (what != null && !sb.ToString().Contains("WARNING " + it.Id) && !sb.ToString().Contains("WARNING " + what + " touches " + it.Id))
                    sb.Append("WARNING " + it.Id + " " + (moved > 0 ? "still touches " : "touches ") + what + ": move it (action edit)\n");
            }
            return sb.ToString();
        }


        static string Shorten(string s, int n) { s = s.Replace("\r", "").Replace("\n", " / "); return s.Length <= n ? s : s.Substring(0, n) + "…"; }

        static Result CenterMarks(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            var sb = new StringBuilder();
            foreach (var v in ViewsArg(dwg, a))
            {
                int before = v.GetCenterMarkCount();
                doc.ClearSelection2(true);
                doc.Extension.SelectByID2(v.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
                v.AutoInsertCenterMarks2(1, (int)(swCenterMarkConnectionLine_e.swCenterMark_ShowCircularConnectLines | swCenterMarkConnectionLine_e.swCenterMark_ShowBaseCenterMarkLines),
                    false, false, true, 0.0025, 0.001, true, true, 0);
                doc.ClearSelection2(true);
                sb.Append(v.Name + ": " + (v.GetCenterMarkCount() - before) + " centre mark(s) added\n");
            }
            return Result.Text(sb.ToString().TrimEnd());
        }

        /// A centre line between two drawn edges (the two sides of a bore in a section), each given by a model point.
        static Result Axis(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string err;
            var v = FindView(dwg, a, "view", out err);
            if (v == null) return Result.Fail(err);
            object o;
            var edges = a.TryGetValue("edges", out o) ? o as object[] : null;
            if (edges == null || edges.Length != 2) return Result.Fail("edges=[[x,y,z],[x,y,z]]: a model point (mm) on each of the two drawn edges");
            doc.ClearSelection2(true);
            for (int i = 0; i < 2; i++)
                if (!SelectEdge(doc, dwg, v, Nums(edges[i]), i > 0, out err)) { doc.ClearSelection2(true); return Result.Fail(err); }
            var cl = dwg.InsertCenterLine2();
            doc.ClearSelection2(true);
            return cl == null ? Result.Fail("centre line not created between those edges (parallel lines needed)") : Result.Text("centre line added in " + v.Name);
        }

        // ------------------------------------------------------------------ datums and frames (drawing annotations)
        static Result Datum(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string err;
            var v = FindView(dwg, a, "view", out err);
            if (v == null) return Result.Fail(err);
            string label = Str(a, "label");
            if (string.IsNullOrEmpty(label)) return Result.Fail("label=A");
            var at = Point(a, "at");
            // On a dimension (a feature of size: its axis or median plane is the datum, ISO 5459) the triangle must rest on
            // one of its extension lines, in line with the dimension line, and the box stay outside. SOLIDWORKS puts the
            // triangle at the end of the dimension nearest the point the dimension was picked at, and leaves it there when
            // the box moves: so the end is chosen first (nearest `at`), the dimension picked there, and the box moved
            // only outwards along the dimension line.
            double[] tip = null, u = null;
            DisplayDimension dimOn = null;
            string where = "";
            object o;
            if (a.TryGetValue("dim", out o) && o != null)
            {
                var dd = FindDimArg(v, a, out err);
                if (dd == null) return Result.Fail(err);
                var tips = Tips(dd);
                dimOn = dd;
                if (tips != null)
                {
                    int end = at != null
                        ? (Dist(at, tips[0]) <= Dist(at, tips[1]) ? 0 : 1)
                        : (tips[0][1] > tips[1][1] + 1e-3 || (Math.Abs(tips[0][1] - tips[1][1]) <= 1e-3 && tips[0][0] > tips[1][0]) ? 0 : 1);   // above, else right
                    tip = tips[end];
                    var other = tips[1 - end];
                    double L = Dist(tip, other);
                    u = new[] { (tip[0] - other[0]) / L, (tip[1] - other[1]) / L };
                    // picked exactly at the arrow's tip: the triangle rests where the dimension was picked (1 mm inside put it across the line)
                    if (!PickDimAt(doc, dwg, v, dd, tip[0] / 1000, tip[1] / 1000) && !PickDimAt(doc, dwg, v, dd, (tip[0] - u[0] * 0.1) / 1000, (tip[1] - u[1] * 0.1) / 1000)
                        && !SelectDim(doc, dwg, v, dd, out err))
                        return Result.Fail(err);
                }
                else if (!SelectDim(doc, dwg, v, dd, out err)) return Result.Fail(err);
            }
            else if (!SelectTarget(doc, dwg, v, a, out err)) return Result.Fail(err);
            var t = doc.InsertDatumTag2() as DatumTag;
            if (t == null) { doc.ClearSelection2(true); return Result.Fail("datum not inserted on the selection"); }
            t.SetLabel(label);
            var an = (Annotation)t.GetAnnotation();
            if (tip != null)
            {
                double d = 10;
                if (at != null)
                {
                    double along = (at[0] - tip[0]) * u[0] + (at[1] - tip[1]) * u[1];
                    double side = Math.Abs((at[0] - tip[0]) * -u[1] + (at[1] - tip[1]) * u[0]);
                    if (along > 6) d = along;
                    if (side > 0.5 || along < 6) where = " (box put outside the extension line, in line with the dimension: ISO 5459)";
                }
                an.SetPosition2((tip[0] + u[0] * d) / 1000, (tip[1] + u[1] * d) / 1000, 0);
                // an arrow outside the extension line would point at the triangle from the same side (an hourglass):
                // the dimension's arrows go inside
                if (ArrowOutsideAt(dimOn, tip, u))
                {
                    dimOn.ArrowSide = (int)swDimensionArrowsSide_e.swDimArrowsInside;
                    where += " (the dimension's arrows set inside: the outer one pointed at the triangle)";
                }
            }
            else if (at != null) an.SetPosition2(at[0] / 1000, at[1] / 1000, 0);
            doc.ClearSelection2(true);
            doc.EditRebuild3();
            var pos = (double[])an.GetPosition();
            string on = "";
            if (tip != null)
            {
                var tri = TriangleBase(an);
                on = tri != null && Dist(tri, tip) < 0.3 ? ", triangle on the extension line at " + F(tip[0]) + ", " + F(tip[1])
                    : "\nWARNING the triangle did not land on the dimension's extension line at " + F(tip[0]) + ", " + F(tip[1]) + ": check it zoomed in (sw_view region)";
            }
            // its box must not sit on another annotation's line or text (the part's edges are not checked: in a section
            // GetPolylines7 also gives segments that are not drawn)
            var items = Items(dwg, new List<View> { v });
            var me = items.FirstOrDefault(x => x.V.Name == v.Name && x.A.GetName() == an.GetName());
            if (me != null && me.Box != null)
            {
                string hit = HitBy(me.Box, me.Family, items, new List<double[]>(), new List<string>());
                if (hit != null) on += "\nWARNING the box of datum " + label + " touches " + hit + ": give at= further out" + (tip != null ? " or near the other end of the dimension" : "");
            }
            return Result.Text("datum " + label + " in " + v.Name + " at " + F(pos[0] * 1000) + ", " + F(pos[1] * 1000) + where + on + "\n"
                + DatumReport(dwg, new[] { v }) + Dangling(dwg));
        }

        /// The dimension given by dim= (and nth= when several have that value) in a view.
        static DisplayDimension FindDimArg(View v, Dictionary<string, object> a, out string err)
        {
            err = null;
            object o;
            double val = Convert.ToDouble(a["dim"], Inv);
            var hits = Dims(v).Where(d => Math.Abs(Val(d) - val) < 1e-3).ToList();
            if (hits.Count == 0) { err = "no dimension of " + F(val) + " in " + v.Name + ". There: " + string.Join(", ", Dims(v).Select(d => F(Val(d))).Distinct()); return null; }
            int nth = a.TryGetValue("nth", out o) ? Convert.ToInt32(o, Inv) : 1;
            if (hits.Count > 1 && !a.ContainsKey("nth")) { err = hits.Count + " dimensions of " + F(val) + " in " + v.Name + ": give nth (1.." + hits.Count + ", left to right)"; return null; }
            return hits.OrderBy(d => ((double[])((Annotation)d.GetAnnotation()).GetPosition())[0]).ElementAt(Math.Max(0, Math.Min(hits.Count - 1, nth - 1)));
        }

        /// The dimension selected at a sheet point (m), by name so a neighbour's line cannot take it.
        static bool PickDimAt(ModelDoc2 doc, DrawingDoc dwg, View v, DisplayDimension d, double x, double y)
        {
            dwg.ActivateView(v.Name);
            string nm = null;
            try { nm = d.GetNameForSelection(); } catch { }
            doc.ClearSelection2(true);
            if (string.IsNullOrEmpty(nm) || !doc.Extension.SelectByID2(nm, "DIMENSION", x, y, 0, false, 0, null, 0)) return false;
            var got = ((SelectionMgr)doc.SelectionManager).GetSelectedObject6(1, -1) as DisplayDimension;
            if (got != null && Math.Abs(Val(got) - Val(d)) < 1e-3) return true;
            doc.ClearSelection2(true);
            return false;
        }

        /// The two arrow tips of a linear or diameter dimension (sheet mm): where its dimension line meets its extension
        /// lines. Null for any other shape.
        static double[][] Tips(DisplayDimension d)
        {
            var data = d.GetDisplayData() as DisplayData;
            if (data == null) return null;
            var tips = new List<double[]>();
            for (int i = 0; i < data.GetArrowHeadCount(); i++)
            {
                var h = data.GetArrowHeadAtIndex2(i) as double[];
                if (h == null || h.Length < 2) continue;
                var p = new[] { h[0] * 1000, h[1] * 1000 };
                if (!tips.Any(q => Dist(q, p) < 0.1)) tips.Add(p);
            }
            return tips.Count == 2 && Dist(tips[0], tips[1]) > 0.5 ? tips.ToArray() : null;
        }

        /// Whether the dimension's line runs on past this end (arrows outside): a datum triangle there meets the arrow.
        static bool ArrowOutsideAt(DisplayDimension d, double[] tip, double[] uOut)
        {
            var data = d.GetDisplayData() as DisplayData;
            if (data == null) return false;
            for (int i = 0; i < data.GetLineCount(); i++)
            {
                var l = data.GetLineAtIndex3(i) as double[];
                if (l == null || l.Length < 10) continue;
                var a = new[] { l[4] * 1000, l[5] * 1000 }; var b = new[] { l[7] * 1000, l[8] * 1000 };
                foreach (var pr in new[] { new[] { a, b }, new[] { b, a } })
                    if (Dist(pr[0], tip) < 0.2 && (pr[1][0] - tip[0]) * uOut[0] + (pr[1][1] - tip[1]) * uOut[1] > 0.5
                        && Math.Abs((pr[1][0] - tip[0]) * -uOut[1] + (pr[1][1] - tip[1]) * uOut[0]) < 0.2) return true;
            }
            return false;
        }

        /// The middle of a datum triangle's base (sheet mm): its first two corners.
        static double[] TriangleBase(Annotation an)
        {
            var data = an.GetDisplayData() as DisplayData;
            if (data == null || data.GetTriangleCount() == 0) return null;
            var t = data.GetTriangleAtIndex(0) as double[];
            if (t == null || t.Length < 6) return null;
            return new[] { (t[0] + t[3]) / 2 * 1000, (t[1] + t[4]) / 2 * 1000 };
        }

        static double Dist(double[] p, double[] q) { return Math.Sqrt(Math.Pow(p[0] - q[0], 2) + Math.Pow(p[1] - q[1], 2)); }

        /// ISO 5459 on the drawing, read from what is drawn: a DimXpert datum still on a cylinder's surface (its leader
        /// was not set to the size dimension in the part); a datum triangle on a dimension line but off its extension
        /// lines (floating), or with its box on the inner side; the same datum letter or frame twice (one drawn on the
        /// drawing, one from DimXpert).
        /// A datum or frame drawn on the drawing of a part has no link to the part: it does not follow the model's changes.
        /// Datums and frames belong in the part's DimXpert, imported into the drawing (null for an assembly's view).
        static bool OfPart(View v)
        {
            var m = v.ReferencedDocument as ModelDoc2;
            if (m != null) return m.GetType() == (int)swDocumentTypes_e.swDocPART;
            string n = v.GetReferencedModelName() ?? "";
            return n.EndsWith(".sldprt", StringComparison.OrdinalIgnoreCase);
        }

        internal static string Unlinked(View v, string what)
        {
            if (!OfPart(v)) return "";
            return "WARNING " + what + " in '" + v.Name + "' is drawn on the drawing: no link to the part (it does not follow the model's changes)."
                + " Make it in the part's DimXpert and import it (action annotations), then delete this one: a datum with sw_dimxpert datum"
                + " (on a cylinder, leader Dimension by hand: recipe dimxpert-datum-on-dimension); a frame the API cannot make, by the user"
                + " (sw_progress teach=\"MBD Dimension > Geometric Tolerance on <face>: <symbol> <value> <datums>\"; recipe dimxpert-gtol-api-limits).\n";
        }

        internal static string DatumReport(DrawingDoc dwg, IEnumerable<View> views)
        {
            var sb = new StringBuilder();
            var seen = new Dictionary<string, List<string>>();
            Action<string, string> count = (key, who) => { List<string> l; if (!seen.TryGetValue(key, out l)) seen[key] = l = new List<string>(); l.Add(who); };
            foreach (var v in views)
            {
                var dims = Dims(v).Select(d => new { D = d, T = Tips(d) }).Where(x => x.T != null).ToList();
                foreach (Annotation an in (object[])v.GetAnnotations() ?? new object[0])
                {
                    if (an == null) continue;
                    int type = an.GetType();
                    bool dx = false;
                    try { dx = an.IsDimXpert(); } catch { }
                    string src = dx ? "from DimXpert" : "drawn on the drawing";
                    if (type == (int)swAnnotationType_e.swGTol)
                    {
                        var g = (Gtol)an.GetSpecificAnnotation();
                        var sy = g.GetFrameSymbols3(1) as object[];
                        var vals = (object[])g.GetFrameValues(1) ?? new object[0];
                        string key = (sy != null && sy.Length > 0 ? sy[0] + " " : "") + string.Join(" ", vals.Where(x => x != null && x.ToString() != ""));
                        string fk = Regex.Replace(key.Replace(',', '.'), @"\s+", " ").Trim();
                        count("frame " + fk, v.Name + " " + src);
                        if (!dx) sb.Append(Unlinked(v, "frame " + fk));
                        continue;
                    }
                    if (type != (int)swAnnotationType_e.swDatumTag) continue;
                    string label = ((DatumTag)an.GetSpecificAnnotation()).GetLabel();
                    count("datum " + label, v.Name + " " + src);
                    if (!dx) sb.Append(Unlinked(v, "datum " + label));
                    if (dx)
                    {
                        // the leader "Dimension" can be read on a just-imported datum (no attached entity) but not after the
                        // drawing is opened again (attached to the face like one on the surface): told by where its triangle
                        // is, at the tip of a size dimension of that cylinder (in line with the dimension line, ISO 5459)
                        var tb = TriangleBase(an);
                        var ents = an.GetAttachedEntities3() as object[];
                        foreach (var e in ents ?? new object[0])
                        {
                            var f = e as Face2;
                            var s = f == null ? null : f.GetSurface() as Surface;
                            bool onItsDim = s != null && s.IsCylinder() && tb != null && dims.Any(x =>
                                Math.Abs(Val(x.D) - ((double[])s.CylinderParams)[6] * 2000) < 0.01 && (Dist(tb, x.T[0]) <= 0.3 || Dist(tb, x.T[1]) <= 0.3));
                            if (s != null && s.IsCylinder() && !onItsDim)
                                sb.Append("WARNING datum " + label + " in '" + v.Name + "' sits on the cylinder's surface, not on its size dimension"
                                    + " (ISO 5459: the axis is the datum). In the part: DimXpertManager > edit datum " + label
                                    + " > Leader = Dimension ('Cota'), pick its Ø dimension; no API does it (recipe dimxpert-datum-on-dimension)."
                                    + " Then delete it in this view and import again (action annotations).\n");
                        }
                    }
                    var b = TriangleBase(an);
                    if (b == null) continue;
                    foreach (var x in dims)
                    {
                        var p = x.T[0]; var q = x.T[1];
                        double L = Dist(p, q);
                        double ux = (q[0] - p[0]) / L, uy = (q[1] - p[1]) / L;
                        double along = (b[0] - p[0]) * ux + (b[1] - p[1]) * uy;
                        double off = Math.Abs((b[0] - p[0]) * -uy + (b[1] - p[1]) * ux);
                        if (off > 0.5 || along < -15 || along > L + 15) continue;   // not on this dimension's line
                        string dimName = "dimension " + Val(x.D).ToString(Inv);
                        string redo = dx ? "delete it in this view and import again (action annotations)" : "make it in the part's DimXpert instead (see the warning on its link)";
                        var tip = Dist(b, p) <= Dist(b, q) ? p : q;
                        var oth = tip == p ? q : p;
                        if (Dist(b, tip) > 0.3)
                        {
                            sb.Append("WARNING datum " + label + " in '" + v.Name + "' (" + src + "): its triangle floats on " + dimName + ", "
                                + F(Dist(b, tip)) + " mm off the extension line at " + F(tip[0]) + ", " + F(tip[1]) + " (ISO 5459: it rests on the extension line): " + redo + "\n");
                            break;
                        }
                        double lo = Dist(tip, oth);
                        if (ArrowOutsideAt(x.D, tip, new[] { (tip[0] - oth[0]) / lo, (tip[1] - oth[1]) / lo }))
                            sb.Append("WARNING datum " + label + " in '" + v.Name + "' (" + src + "): " + dimName + " has its arrow outside the extension line"
                                + " where the triangle rests, pointing at it: set the dimension's arrows inside (action datum does it)\n");
                        var pos = an.GetPosition() as double[];
                        if (pos != null)
                        {
                            double ox = tip[0] - oth[0], oy = tip[1] - oth[1];
                            if ((pos[0] * 1000 - tip[0]) * ox + (pos[1] * 1000 - tip[1]) * oy < 0)
                                sb.Append("WARNING datum " + label + " in '" + v.Name + "' (" + src + "): its box is on the inner side of " + dimName
                                    + " and its leader runs along it; the box goes outside the extension line at " + F(tip[0]) + ", " + F(tip[1]) + ": " + redo + "\n");
                        }
                        break;
                    }
                }
            }
            foreach (var kv in seen.Where(k => k.Value.Count > 1))
                sb.Append("WARNING " + kv.Key + " appears " + kv.Value.Count + " times (" + string.Join("; ", kv.Value) + "): keep one, delete the others (action edit)\n");
            return sb.ToString();
        }

        static Result Frame(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string err;
            var v = FindView(dwg, a, "view", out err);
            if (v == null) return Result.Fail(err);
            string sym;
            if (!Symbols.TryGetValue(Str(a, "symbol") ?? "", out sym)) return Result.Fail("symbol: " + string.Join(" | ", Symbols.Keys));
            string tol = Str(a, "tol");
            if (tol == null) return Result.Fail("tol=0.05");
            bool comma = doc.Extension.GetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swGtolDecimalSeparatorType, 0) == 1;
            if (comma) tol = tol.Replace('.', ',');
            object o;
            var datums = a.TryGetValue("datums", out o) && o is object[] ? ((object[])o).Select(x => DatumText(Convert.ToString(x, Inv))).ToList() : new List<string>();
            while (datums.Count < 3) datums.Add("");
            bool hasTarget = a.ContainsKey("dim") || a.ContainsKey("edge");
            if (hasTarget && !SelectTarget(doc, dwg, v, a, out err)) return Result.Fail(err);
            if (!hasTarget) doc.ClearSelection2(true);
            var g = doc.InsertGtol() as Gtol;
            if (g == null) { doc.ClearSelection2(true); return Result.Fail("frame not inserted"); }
            g.SetFrameSymbols2(1, "<IGTOL-" + sym + ">", Bool(a, "diameter", false), Bool(a, "mmc", false) ? "<MOD-MMC>" : "", false, "", "", "", "");
            g.SetFrameValues2(1, tol, "", datums[0], datums[1], datums[2]);
            var an = (Annotation)g.GetAnnotation();
            var at = Point(a, "at");
            if (at != null)
            {
                an.SetPosition2(at[0] / 1000, at[1] / 1000, 0);
                // attached to a dimension it has no leader: away from it, it needs one to say what it controls
                if (a.ContainsKey("dim")) an.SetLeader3((int)swLeaderStyle_e.swSTRAIGHT, 0, true, false, false, false);
            }
            doc.ClearSelection2(true);
            doc.EditRebuild3();
            var vals = (string[])g.GetFrameValues(1);
            // say where it landed: a frame on a dimension without at sits on that dimension's text, and when the
            // dimension could not be picked by its lines it can land loose, even off the sheet
            var p = an.GetPosition() as double[];
            var size = SheetSize(dwg);
            string where = p == null ? "" : " at " + F(p[0] * 1000) + ", " + F(p[1] * 1000);
            string warn = "";
            if (p != null && (p[0] * 1000 < 0 || p[1] * 1000 < 0 || p[0] * 1000 > size[0] || p[1] * 1000 > size[1]))
                warn = "\nWARNING it landed off the sheet: place it with at=[x,y] (sheet mm), or move it with action edit do=move";
            else if (LeaderToOrigin(an))
                warn = "\nWARNING its leader ends at the sheet's 0,0: it is attached to nothing. Delete it (action edit do=delete) and attach it with edge=[x,y,z] or another dim";
            else if (at == null && a.ContainsKey("dim"))
                warn = "\nWARNING without at it sits on its dimension's text: give at=[x,y] (it then gets a leader) or move it with action edit";
            return Result.Text("frame " + Str(a, "symbol") + " " + string.Join(" ", vals.Where(x => !string.IsNullOrEmpty(x))) + " in " + v.Name + where + warn + "\n"
                + Unlinked(v, "frame " + Str(a, "symbol")) + Dangling(dwg));
        }

        // ------------------------------------------------------------------ assembly drawings, title block, colour
        static Result Bom(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string err;
            var v = FindView(dwg, a, "view", out err);
            if (v == null) return Result.Fail(err);
            if (!(v.ReferencedDocument is AssemblyDoc)) return Result.Fail("bom needs a view of an assembly");
            string tpl = Str(a, "template");
            if (tpl == null)
            {
                var app = Conn.App;
                tpl = Path.Combine(Interop.InstallDir ?? "", "lang", app.GetCurrentLanguage(), "bom-" + (Str(a, "kind") ?? "standard") + ".sldbomtbt");
            }
            if (!File.Exists(tpl)) return Result.Fail("BOM template not found: " + tpl + " (kind=standard|material|weight|vendor…, or template=<path>)");
            var size = SheetSize(dwg);
            var at = Point(a, "at");
            var sb = new StringBuilder();
            // one parts list: a second call replaced nothing and put a second table over the views (regression 17/12)
            int replaced = 0;
            foreach (var old in Sw.Features(doc).Where(f => f.GetTypeName2() == "BomFeat").ToList())
            {
                doc.ClearSelection2(true);
                if (old.Select2(false, 0) && doc.Extension.DeleteSelection2(0)) replaced++;
            }
            doc.ClearSelection2(true);
            if (replaced > 0) sb.Append("replaced the parts list already on the sheet" + (replaced > 1 ? " (" + replaced + " tables)" : "") + "\n");
            // without at: ISO 7573 / IRAM, on the title block, as wide, header at the bottom and the items numbered upwards;
            // with at: its top right corner there, header on top
            var tb = at == null ? TitleBlock(dwg) : null;
            bool onBlock = tb != null;
            double x = at != null ? at[0] : onBlock ? tb[1] : size[0] - 10, y = at != null ? at[1] : onBlock ? tb[2] : size[1] - 10;
            var bom = v.InsertBomTable4(false, x / 1000, y / 1000,
                onBlock ? (int)swBOMConfigurationAnchorType_e.swBOMConfigurationAnchor_BottomRight : (int)swBOMConfigurationAnchorType_e.swBOMConfigurationAnchor_TopRight,
                (int)swBomType_e.swBomType_PartsOnly, v.ReferencedConfiguration, tpl, false, (int)swNumberingType_e.swNumberingType_Detailed, false);
            if (bom == null) return Result.Fail("BOM not inserted (template " + Path.GetFileName(tpl) + ")");
            var ta = (TableAnnotation)bom;
            ta.Anchored = false;
            if (onBlock) ta.SetHeader((int)swTableHeaderPosition_e.swTableHeader_Bottom, 1);
            double width = 0, height = 0;
            for (int c = 0; c < ta.ColumnCount; c++) width += ta.GetColumnWidth(c) * 1000;
            for (int r = 0; r < ta.RowCount; r++) height += ta.GetRowHeight(r) * 1000;
            sb.Append("BOM with " + (ta.RowCount - 1) + " row(s), " + ta.ColumnCount + " column(s), "
                + (onBlock ? "on the title block (bottom right at " + F(x) + ", " + F(y) + "), header at the bottom, items numbered upwards (ISO 7573)"
                           : "top right at " + F(x) + ", " + F(y)) + ", " + F(width) + " mm wide"
                + (onBlock && width > tb[1] - tb[0] + 0.5 ? " - WIDER than the title block (" + F(tb[1] - tb[0]) + " mm): narrow the description column" : "")
                + (at == null && !onBlock ? " (no title block found in the sheet format: placed at the top right)" : "") + ":\n");
            // as read on the sheet: the header first, then item 1, 2… (with the header at the bottom the table's rows run upwards)
            var order = Enumerable.Range(0, ta.RowCount).ToList();
            if (onBlock) order.Reverse();
            foreach (int r in order.Take(40))
            {
                var cells = new List<string>();
                // the template's header cells carry formatting codes (<FONT size=3.5>): report the text as it reads
                for (int c = 0; c < ta.ColumnCount; c++)
                    cells.Add(System.Text.RegularExpressions.Regex.Replace(ta.get_DisplayedText(r, c) ?? "", @"</?FONT[^>]*>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
                sb.Append("  " + string.Join(" | ", cells) + "\n");
            }
            // the table against the views: a 12-row list grows up to the end view (its section line, drawn outside the
            // outline, crossed the table): within 3 mm is reported too
            double tx0 = x - width, tx1 = x, ty0 = onBlock ? y : y - height, ty1 = onBlock ? y + height : y;
            sb.Append("table: x " + F(tx0) + ".." + F(tx1) + ", y " + F(ty0) + ".." + F(ty1) + "\n");
            foreach (var w in Views(dwg))
            {
                var o = w.GetOutline() as double[];
                if (o == null) continue;
                double gx = Math.Max(o[0] * 1000 - tx1, tx0 - o[2] * 1000), gy = Math.Max(o[1] * 1000 - ty1, ty0 - o[3] * 1000);
                double gap = Math.Max(gx, gy);
                if (gap < 3)
                    sb.Append("WARNING the parts list " + (gap < 0 ? "overlaps" : "is " + F(gap) + " mm from") + " '" + w.Name + "' (section lines and labels lie outside the view): "
                        + "move the view (action=move) or give the list at=[x,y] (its top right)\n");
            }
            if (ty1 > size[1] - 10) sb.Append("WARNING the parts list goes past the top of the frame\n");
            sb.Append(Overlaps(dwg));
            return Result.Text(sb.ToString().TrimEnd());
        }

        /// The title block in the sheet format, from its lines: {left, right, top} in sheet mm, or null. Its top is the highest
        /// horizontal line that ends at the frame's right edge, starts past the middle of the sheet and is in its lower half
        /// (IRAM / ISO formats: a3 - iso gives 230..410 at 65.2).
        static double[] TitleBlock(DrawingDoc dwg)
        {
            var doc = (ModelDoc2)dwg;
            var size = SheetSize(dwg);
            var lines = new List<double[]>();
            try
            {
                dwg.EditTemplate();
                var sk = doc.SketchManager.ActiveSketch;
                foreach (var l in ((object[])(sk == null ? null : sk.GetSketchSegments()) ?? new object[0]).OfType<SketchLine>())
                {
                    var p = (SketchPoint)l.GetStartPoint2(); var q = (SketchPoint)l.GetEndPoint2();
                    if (Math.Abs(p.Y - q.Y) < 1e-6) lines.Add(new[] { Math.Min(p.X, q.X) * 1000, Math.Max(p.X, q.X) * 1000, p.Y * 1000 });
                }
            }
            catch { }
            finally { dwg.EditSheet(); }
            if (lines.Count == 0) return null;
            // the frames (outer and inner borders): the longest horizontal lines; the title block ends at one of their right edges
            var rights = lines.Where(l => l[1] - l[0] > size[0] * 0.8).Select(l => l[1]).Distinct().ToList();
            var tops = lines.Where(l => rights.Any(r => Math.Abs(l[1] - r) < 0.5) && l[1] - l[0] < size[0] * 0.8 && l[0] > size[0] * 0.4
                && l[1] - l[0] > 40 && l[2] < size[1] / 2).ToList();
            if (tops.Count == 0) return null;
            var top = tops.OrderByDescending(l => l[2]).First();
            return new[] { top[0], top[1], top[2] };
        }

        static Result Balloons(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string err;
            var v = FindView(dwg, a, "view", out err);
            if (v == null) return Result.Fail(err);
            doc.ClearSelection2(true);
            doc.Extension.SelectByID2(v.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
            var opt = dwg.CreateAutoBalloonOptions();
            opt.IgnoreMultiple = true;           // one balloon per component, not per instance
            // the defaults ballooned only 3 of 12 parts of a section (the fasteners): leaders on faces and a square
            // layout around the view balloon every part (verified on SOLIDWORKS 2026)
            opt.LeaderAttachmentToFaces = !Bool(a, "edges", false);
            string lay = (Str(a, "layout") ?? "square").ToLowerInvariant();
            opt.Layout = lay == "circle" ? (int)swBalloonLayoutType_e.swDetailingBalloonLayout_Circle
                : lay == "top" ? (int)swBalloonLayoutType_e.swDetailingBalloonLayout_Top
                : lay == "bottom" ? (int)swBalloonLayoutType_e.swDetailingBalloonLayout_Bottom
                : lay == "right" ? (int)swBalloonLayoutType_e.swDetailingBalloonLayout_Right
                : lay == "left" ? (int)swBalloonLayoutType_e.swDetailingBalloonLayout_Left
                : (int)swBalloonLayoutType_e.swDetailingBalloonLayout_Square;
            var made = dwg.AutoBalloon5(opt) as object[];
            doc.ClearSelection2(true);
            Redraw(doc);
            int n = made == null ? 0 : made.Length;
            // compare with the parts list: a part without a balloon is told
            // (Extension.GetAnnotations does not return tables: the BOM is read from its feature)
            int rows = BomRows(doc);
            return Result.Text(n + " balloon(s) in " + v.Name + " (one per part, numbered as the BOM)"
                + (rows > n ? "; the BOM has " + rows + " rows: the other parts are not visible in this view (balloon them in another view)" : "")
                + "\n" + Dangling(dwg));
        }

        /// Properties of the drawing (the title block's $PRP links) and what each linked field of the format shows now.
        static Result Title(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            object o;
            var sb = new StringBuilder();
            var cpm = doc.Extension.get_CustomPropertyManager("");
            if (a.TryGetValue("properties", out o) && o is Dictionary<string, object>)
                foreach (var kv in (Dictionary<string, object>)o)
                {
                    cpm.Add3(kv.Key, (int)swCustomInfoType_e.swCustomInfoText, Convert.ToString(kv.Value, Inv), (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
                    sb.Append("set " + kv.Key + " = " + kv.Value + "\n");
                }
            doc.ForceRebuild3(false);
            // the format's linked notes live in the sheet view (recipe/iram-title-block)
            var sheetView = dwg.GetFirstView() as View;
            var fields = new List<string>();
            foreach (Note n in (object[])sheetView.GetNotes() ?? new object[0])
            {
                string link = n.PropertyLinkedText ?? "";
                if (link.IndexOf("$PRP", StringComparison.OrdinalIgnoreCase) < 0) continue;
                string text = (n.GetText() ?? "").Trim();
                var m = System.Text.RegularExpressions.Regex.Match(link, "\\$(PRP|PRPSHEET):\"([^\"]+)\"");
                string prop = m.Success ? m.Groups[2].Value + (m.Groups[1].Value.Equals("PRPSHEET", StringComparison.OrdinalIgnoreCase) ? " (of the model)" : "") : link;
                string shown = System.Text.RegularExpressions.Regex.Replace(link, "\\$(PRP|PRPSHEET):\"[^\"]+\"", "").Trim();
                bool empty = text == "" || text == shown;
                fields.Add("  " + prop + " = " + (empty ? "(empty)" : "'" + text + "'"));
            }
            sb.Append("title block fields (property = what the sheet shows):\n" + string.Join("\n", fields.Distinct()));
            sb.Append("\nproperties=<{Title:'…',DrawnBy:'…'}> fills the drawing's; '(of the model)' ones come from the part (Material: recipe/iram-title-block).");
            return Result.Text(sb.ToString());
        }

        /// Every annotation of the sheet in black (DimXpert imports come in their own colour).
        /// A note on the sheet (general notes, material…): text with \n for new lines, at = its top left corner in sheet mm.
        static Result Note(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            var text = Str(a, "text");
            if (string.IsNullOrEmpty(text)) return Result.Fail("note needs text (\\n for new lines) and at:[x,y] (top left, sheet mm)");
            // a client may pass the two characters \ n instead of a line break
            text = text.Replace("\r\n", "\n").Replace("\\n", "\n");
            var at = Point(a, "at");
            dwg.EditSheet();
            doc.ClearSelection2(true);
            var n = doc.InsertNote(text) as Note;
            if (n == null) return Result.Fail("the note was not inserted");
            var an = (Annotation)n.GetAnnotation();
            if (at != null) an.SetPosition2(at[0] / 1000, at[1] / 1000, 0);
            an.Color = 0;
            object wo;
            string wrapped = "";
            if (a.TryGetValue("width", out wo) && wo != null)
            {
                // break the lines at words so that the note is not wider than width (mm), measured on the sheet
                double width = Convert.ToDouble(wo, Inv);
                for (int pass = 0; pass < 4; pass++)
                {
                    Redraw(doc);
                    var ext = n.GetExtent() as double[];
                    if (ext == null) break;
                    double w = (ext[3] - ext[0]) * 1000;
                    if (w <= width + 0.2) break;
                    int longest = text.Split('\n').Max(l => l.Length);
                    int maxChars = Math.Max(8, (int)Math.Floor(longest * width / w) - (pass > 0 ? pass : 0));
                    text = Wrap(Str(a, "text").Replace("\r\n", "\n").Replace("\\n", "\n"), maxChars);
                    n.SetText(text);
                    wrapped = ", wrapped to " + F(width) + " mm";
                }
            }
            doc.ClearSelection2(true);
            Redraw(doc);
            var p = (double[])an.GetPosition();
            var e2 = n.GetExtent() as double[];
            return Result.Text("note " + an.GetName() + " at " + F(p[0] * 1000) + ", " + F(p[1] * 1000) + " (" + text.Split('\n').Length + " line(s)" + wrapped
                + (e2 == null ? "" : ", " + F((e2[3] - e2[0]) * 1000) + " x " + F((e2[4] - e2[1]) * 1000) + " mm") + ")");
        }

        /// The callout of the model's cosmetic thread of this major diameter (mm), or null: read from the thread's circular
        /// edge, or from the callout itself (M42x1,5-6g → 42).
        static string ThreadCallout(ModelDoc2 m, double dia)
        {
            foreach (var f in Sw.Features(m))
            {
                if (f.GetTypeName2() != "CosmeticThread" || f.IsSuppressed()) continue;
                var d = f.GetDefinition() as CosmeticThreadFeatureData;
                if (d == null || string.IsNullOrEmpty(d.ThreadCallout)) continue;
                double major = 0;
                try
                {
                    if (d.AccessSelections(m, null))
                    {
                        var e = d.Edge;
                        var c = e == null ? null : e.GetCurve() as Curve;
                        if (c != null && c.IsCircle()) major = ((double[])c.CircleParams)[6] * 2000;
                        d.ReleaseSelectionAccess();
                    }
                }
                catch { }
                // the start edge can be a chamfer's (Ø40 on an M42): the callout's own size counts too
                double named = 0;
                var mm = Regex.Match(d.ThreadCallout, @"M\s*(\d+(?:[.,]\d+)?)");
                if (mm.Success) named = double.Parse(mm.Groups[1].Value.Replace(',', '.'), Inv);
                if (Math.Abs(major - dia) < 0.01 || Math.Abs(named - dia) < 0.01) return d.ThreadCallout;
            }
            return null;
        }

        // ------------------------------------------------------------------ edit: annotations already on the sheet
        class Anno { public Annotation A; public View V; public string Kind, Text; public double[] P; public DisplayDimension D; }

        /// Every annotation of the current sheet (its own notes and every view's), with a kind and a readable text.
        static List<Anno> Annos(DrawingDoc dwg, bool format = false)
        {
            var l = new List<Anno>();
            var sheetView = dwg.GetFirstView() as View;
            var all = new List<View>();
            if (sheetView != null) all.Add(sheetView);
            all.AddRange(Views(dwg));
            foreach (var v in all)
                foreach (Annotation an in (object[])v.GetAnnotations() ?? new object[0])
                {
                    if (an == null) continue;
                    // the sheet format's own texts (title block, zone letters) only when asked for
                    if (!format && an.OwnerType == (int)swAnnotationOwner_e.swAnnotationOwner_DrawingTemplate) continue;
                    var x = new Anno { A = an, V = v, P = an.GetPosition() as double[] ?? new double[3] };
                    try
                    {
                    var sp = an.GetSpecificAnnotation();
                    switch ((swAnnotationType_e)an.GetType())
                    {
                        case swAnnotationType_e.swDisplayDimension:
                            {
                                var d = (DisplayDimension)sp; x.D = d; x.Kind = "dimension";
                                string over = d.GetText((int)swDimensionTextParts_e.swDimensionTextAll) ?? "";
                                string pre = d.GetText((int)swDimensionTextParts_e.swDimensionTextPrefix) ?? "";
                                string suf = d.GetText((int)swDimensionTextParts_e.swDimensionTextSuffix) ?? "";
                                // a DimXpert size shows its value inside the prefix ("<MOD-DIAM> 20.00"): do not add it twice
                                string raw = over != "" && over != "<DIM>" ? over : pre + (Regex.IsMatch(pre, @"\d") ? "" : "<DIM>") + suf;
                                x.Text = Regex.Replace(raw.Replace("<DIM>", F(Val(d))).Replace("<MOD-DIAM>", "Ø"), @"Ø\s+", "Ø").Trim();
                                var dd = d.GetDimension2(0);
                                var tol = dd == null ? null : dd.Tolerance;
                                if (tol != null && tol.Type == (int)swTolType_e.swTolBASIC) x.Text += " [basic]";
                                break;
                            }
                        case swAnnotationType_e.swGTol:
                            {
                                var g = (Gtol)sp; x.Kind = "frame";
                                var vals = (object[])g.GetFrameValues(1) ?? new object[0];
                                x.Text = (g.GetFrameSymbols3(1) is object[] ? string.Join("", ((object[])g.GetFrameSymbols3(1)).Take(1)) + " " : "") + string.Join(" ", vals.Where(o => o != null && o.ToString() != ""));
                                break;
                            }
                        case swAnnotationType_e.swDatumTag: x.Kind = "datum"; x.Text = ((DatumTag)sp).GetLabel(); break;
                        case swAnnotationType_e.swNote: x.Kind = "note"; x.Text = (((Note)sp).GetText() ?? "").Replace("\r\n", " / ").Replace("\n", " / "); break;
                        default: x.Kind = ((swAnnotationType_e)an.GetType()).ToString().Replace("sw", "").ToLowerInvariant(); x.Text = an.GetName(); break;
                    }
                    }
                    catch (Exception e) { x.Kind = x.Kind ?? "other"; x.Text = (x.Text ?? an.GetName()) + " (unreadable: " + e.GetType().Name + ")"; }
                    l.Add(x);
                }
            return l;
        }

        /// Annotations already on the sheet, found by kind / text / dimension value / view, then listed, moved, deleted,
        /// given another text, or made basic. One target unless all:true; several matches are listed with their nth.
        static Result Edit(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string op = (Str(a, "do") ?? "list").ToLowerInvariant();
            string kind = (Str(a, "kind") ?? "any").ToLowerInvariant();
            string text = Str(a, "match");
            object o;
            var allAnnos = Annos(dwg, Bool(a, "format", false));
            foreach (var g in allAnnos.Where(x => x.D != null).GroupBy(x => x.V.Name))
            {
                int unk;
                var h = HiddenDims(g.First().V, out unk);
                foreach (var x in g) if (h.ContainsKey(x.A.GetName())) x.Text += " [on a hidden face]";
            }
            var hits = allAnnos.AsEnumerable();
            if (kind != "any") hits = hits.Where(x => x.Kind == kind || (kind == "gtol" && x.Kind == "frame"));
            if (!string.IsNullOrEmpty(text)) hits = hits.Where(x => (x.Text ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);
            if (a.TryGetValue("dim", out o) && o != null) { double val = Convert.ToDouble(o, Inv); hits = hits.Where(x => x.D != null && Math.Abs(Val(x.D) - val) < 1e-3); }
            if (a.ContainsKey("view"))
            {
                string err; var v = FindView(dwg, a, "view", out err);
                if (v == null) return Result.Fail(err);
                hits = hits.Where(x => x.V.Name == v.Name);
            }
            // nth: left to right, then top to bottom (as listed)
            var list = hits.OrderBy(x => x.V.Name).ThenBy(x => Math.Round(x.P[0] * 1000)).ThenByDescending(x => x.P[1]).ToList();
            Func<Anno, int, string> line = (x, i) => "  " + (i + 1) + ". " + x.Kind + " '" + x.Text + "' in '" + x.V.Name + "' at " + F(x.P[0] * 1000) + ", " + F(x.P[1] * 1000);
            if (op == "list" || list.Count == 0)
                return Result.Text(list.Count == 0 ? "no annotation matches (kind=" + kind + (text != null ? ", match='" + text + "'" : "") + "). Kinds: dimension, frame, datum, note"
                    : list.Count + " annotation(s):\n" + string.Join("\n", list.Select(line)), op != "list" && list.Count == 0);
            if (a.TryGetValue("nth", out o) && o != null)
            {
                int n = Convert.ToInt32(o, Inv);
                if (n < 1 || n > list.Count) return Result.Fail("nth=" + n + " but " + list.Count + " match:\n" + string.Join("\n", list.Select(line)));
                list = new List<Anno> { list[n - 1] };
            }
            else if (list.Count > 1 && !Bool(a, "all", false))
                return Result.Fail(list.Count + " annotations match: add nth (below), all:true, or a narrower match/kind/view.\n" + string.Join("\n", list.Select(line)));

            var sb = new StringBuilder();
            foreach (var x in list)
            {
                string what = x.Kind + " '" + x.Text + "'";
                switch (op)
                {
                    case "move":
                        {
                            var at = Point(a, "at"); var by = Point(a, "by");
                            if (at == null && by == null) return Result.Fail("move: at:[x,y] (sheet mm) or by:[dx,dy] (mm)");
                            double nx = at != null ? at[0] / 1000 : x.P[0] + by[0] / 1000, ny = at != null ? at[1] / 1000 : x.P[1] + by[1] / 1000;
                            x.A.SetPosition2(nx, ny, x.P.Length > 2 ? x.P[2] : 0);
                            var np = (double[])x.A.GetPosition();
                            sb.Append("moved " + what + " to " + F(np[0] * 1000) + ", " + F(np[1] * 1000) + "\n");
                            break;
                        }
                    case "delete":
                        doc.ClearSelection2(true);
                        bool gone = x.A.Select3(false, null) && doc.Extension.DeleteSelection2(0);
                        if (!gone)
                        {
                            // with the drawing out of sheet editing (after its part was the active document) the delete
                            // returns False on a selected annotation: back to editing the sheet, then again (flange, 11/12)
                            dwg.EditSheet();
                            doc.ClearSelection2(true);
                            gone = x.A.Select3(false, null) && doc.Extension.DeleteSelection2(0);
                        }
                        if (gone) sb.Append("deleted " + what + "\n");
                        else sb.Append("NOT deleted: " + what + "\n");
                        break;
                    case "text":
                        {
                            var t = Str(a, "text");
                            if (t == null) return Result.Fail("text: give text (a dimension shows it instead of its value; <DIM> keeps the value)");
                            t = t.Replace("\\n", "\n");
                            if (x.D != null) x.D.SetText((int)swDimensionTextParts_e.swDimensionTextAll, t);
                            else if (x.Kind == "note") ((Note)x.A.GetSpecificAnnotation()).SetText(t);
                            else return Result.Fail("text works on dimensions and notes, not on a " + x.Kind);
                            sb.Append("text of " + what + " -> '" + t + "'\n");
                            break;
                        }
                    case "basic":
                        {
                            if (x.D == null) return Result.Fail("basic works on dimensions, not on a " + x.Kind);
                            var dim = x.D.GetDimension2(0);
                            dim.Tolerance.Type = (int)swTolType_e.swTolBASIC;
                            sb.Append("basic: " + what + (dim.Tolerance.Type == (int)swTolType_e.swTolBASIC ? "" : " (NOT applied)") + "\n");
                            break;
                        }
                    default: return Result.Fail("do: list | move | delete | text | basic");
                }
            }
            doc.ClearSelection2(true);
            Redraw(doc);
            return Result.Text(sb.ToString() + Dangling(dwg));
        }

        /// A view whose dimensions stand on hidden faces becomes a section looking the same way, in its place (IRAM: what
        /// is inside is shown cut). The cutting line goes in a view at right angles (an existing one, or a projected one made
        /// beside it), the section is checked to look along the replaced view's direction, the old view is deleted and the
        /// model annotations are imported into the section.
        static Result ReplaceBySection(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string err;
            var target = FindView(dwg, a, "replace", out err);
            if (target == null) return Result.Fail(err);
            var tt = (double[])((MathTransform)target.ModelToViewTransform).ArrayData;
            var dir = new[] { tt[2], tt[5], tt[8] };
            Func<View, double[]> ax = v => { var t = (double[])((MathTransform)v.ModelToViewTransform).ArrayData; return new[] { t[0], t[3], t[6], t[1], t[4], t[7] }; };
            Func<double[], int, double> dotX = (q, k) => Math.Abs(q[k] * dir[0] + q[k + 1] * dir[1] + q[k + 2] * dir[2]);
            var sb = new StringBuilder();
            // a parent at right angles: one of its sheet axes is the replaced view's direction
            View parent = Views(dwg).FirstOrDefault(v => v.Name != target.Name && v.Type != (int)swDrawingViewTypes_e.swDrawingSectionView
                && (dotX(ax(v), 0) > 0.999 || dotX(ax(v), 3) > 0.999));
            if (parent == null)
            {
                var c = Centre(target); var ol = Outline(target);
                double side = ol[2] - ol[0] + 60;   // room for the section's diameter dimensions in between
                var at = c[0] - side > 30 ? new[] { c[0] - side, c[1] } : new[] { c[0] + side, c[1] };
                doc.ClearSelection2(true);
                doc.Extension.SelectByID2(target.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
                parent = dwg.CreateUnfoldedViewAt3(at[0] / 1000, at[1] / 1000, 0, false);
                doc.ClearSelection2(true);
                if (parent == null) return Result.Fail("could not project a view at right angles to " + target.Name + " for the cutting line");
                HiddenLines(parent, true);
                doc.EditRebuild3();
                MoveTo(parent, at[0], at[1]);
                sb.Append("made " + Describe(parent) + " for the cutting line\n");
            }
            bool vertical = dotX(ax(parent), 0) > 0.999;
            var tc = Centre(target);
            string targetName = target.Name;
            var args = new Dictionary<string, object>(a);
            args.Remove("replace");
            args["from"] = parent.Name;
            args["line"] = vertical ? "vertical" : "horizontal";
            args["at"] = new object[] { tc[0], tc[1] };
            args["keepdir"] = true;   // the direction is the replaced view's: the arrow side is only checked
            var before = new HashSet<string>(Views(dwg).Select(v => v.Name));
            var r = Section(doc, dwg, args);
            if (r.IsError) return r;
            var sec = Views(dwg).FirstOrDefault(v => !before.Contains(v.Name));
            if (sec == null) return Result.Fail("section not found after creating it");
            var st = (double[])((MathTransform)sec.ModelToViewTransform).ArrayData;
            if (st[2] * dir[0] + st[5] * dir[1] + st[8] * dir[2] < 0)
            {
                // looks the other way: make it again with the direction flipped
                doc.ClearSelection2(true);
                doc.Extension.SelectByID2(sec.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
                doc.Extension.DeleteSelection2((int)swDeleteSelectionOptions_e.swDelete_Absorbed);
                args["flip"] = !Bool(a, "flip", false);
                before = new HashSet<string>(Views(dwg).Select(v => v.Name));
                r = Section(doc, dwg, args);
                if (r.IsError) return r;
                sec = Views(dwg).FirstOrDefault(v => !before.Contains(v.Name));
                if (sec == null) return Result.Fail("flipped section not found");
            }
            // the overlap with the view being replaced is momentary: leave it out
            sb.Append(string.Join("\n", string.Join("\n", r.Texts).Split('\n').Where(l => !(l.StartsWith("WARNING") && l.Contains("'" + targetName + "'")))) + "\n");
            // the replaced view goes (its annotations with it), the section takes its place
            doc.ClearSelection2(true);
            doc.Extension.SelectByID2(targetName, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
            bool gone = doc.Extension.DeleteSelection2((int)swDeleteSelectionOptions_e.swDelete_Absorbed);
            doc.ClearSelection2(true);
            doc.EditRebuild3();
            MoveTo(sec, tc[0], tc[1]);
            sb.Append(gone ? "replaced '" + targetName + "' by '" + sec.Name + "' (looks along " + Direction(sec) + ")\n" : "WARNING '" + targetName + "' NOT deleted\n");
            if (Bool(a, "annotations", true))
            {
                var ar = Annotations(doc, dwg, new Dictionary<string, object> { { "view", sec.Name } });
                sb.Append(string.Join("\n", ar.Texts) + "\n");
                var arr = Arrange(doc, dwg, new Dictionary<string, object> { { "view", sec.Name } });
                sb.Append(string.Join("\n", arr.Texts));
            }
            return Result.Text(sb.ToString().TrimEnd() + "\n" + Overlaps(dwg));
        }

        /// Sheets: list them; delete one or clear it (its views and its own notes, the sheet format stays). Without
        /// confirm:true it only says what would go, so nothing is lost by a wrong name.
        static Result SheetOp(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            string op = (Str(a, "do") ?? "list").ToLowerInvariant();
            var names = ((string[])dwg.GetSheetNames() ?? new string[0]).ToList();
            string current = ((Sheet)dwg.GetCurrentSheet()).GetName();
            Func<string, string> content = n =>
            {
                dwg.ActivateSheet(n);
                var vs = Views(dwg);
                int notes = Annos(dwg).Count(x => x.V == dwg.GetFirstView() as View || x.V.Name == ((View)dwg.GetFirstView()).Name);
                return vs.Count + " view(s)" + (vs.Count > 0 ? " (" + string.Join(", ", vs.Select(v => "'" + v.Name + "'")) + ")" : "") + ", " + notes + " sheet annotation(s)";
            };
            if (op == "list")
            {
                var sb0 = new StringBuilder(names.Count + " sheet(s):\n");
                foreach (var n in names) sb0.Append("  " + n + (n == current ? " [current]" : "") + ": " + content(n) + "\n");
                dwg.ActivateSheet(current);
                return Result.Text(sb0.ToString().TrimEnd());
            }
            if (op != "delete" && op != "clear") return Result.Fail("do: list | delete | clear (with name=, and confirm:true to do it)");
            string name = Str(a, "name") ?? current;
            if (!names.Contains(name)) return Result.Fail("no sheet '" + name + "'. Sheets: " + string.Join(", ", names));
            if (op == "delete" && names.Count == 1) return Result.Fail("'" + name + "' is the only sheet: a drawing keeps one (use do=clear)");
            string what = content(name);
            if (!Bool(a, "confirm", false))
            {
                dwg.ActivateSheet(current);
                return Result.Text("would " + op + " sheet '" + name + "': " + what + (op == "clear" ? " (its sheet format stays)" : "") + ". Nothing done: repeat with confirm:true");
            }
            if (op == "delete")
            {
                // the sheet to delete must not be the active one
                string other = name == current ? names.First(n => n != name) : current;
                dwg.ActivateSheet(other);
                doc.ClearSelection2(true);
                bool sel = doc.Extension.SelectByID2(name, "SHEET", 0, 0, 0, false, 0, null, 0);
                bool del = sel && doc.Extension.DeleteSelection2((int)swDeleteSelectionOptions_e.swDelete_Absorbed);
                doc.ClearSelection2(true);
                var left = ((string[])dwg.GetSheetNames() ?? new string[0]).ToList();
                if (left.Contains(name)) return Result.Fail("sheet '" + name + "' NOT deleted (select " + sel + ", delete " + del + ")");
                return Result.Text("deleted sheet '" + name + "' (" + what + "); sheets now: " + string.Join(", ", left) + ", current '" + other + "'");
            }
            // clear: the views (their annotations go with them), then the sheet's own notes; the format stays
            dwg.ActivateSheet(name);
            foreach (var v in Views(dwg))
            {
                doc.ClearSelection2(true);
                doc.Extension.SelectByID2(v.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
                doc.Extension.DeleteSelection2((int)swDeleteSelectionOptions_e.swDelete_Absorbed);
            }
            foreach (var x in Annos(dwg))
            {
                doc.ClearSelection2(true);
                if (x.A.Select3(false, null)) doc.Extension.DeleteSelection2(0);
            }
            doc.ClearSelection2(true);
            Redraw(doc);
            string after = content(name);
            return Result.Text("cleared sheet '" + name + "' (was " + what + "; now " + after + ", sheet format kept)");
        }

        /// Dimensions of a view that stand on a face the view does not show (IRAM: never dimension what is hidden).
        /// Cylinders seen from the side are judged by their silhouettes, faces seen face-on by the view's visible faces;
        /// planes seen edge-on, chamfers, radii and other surfaces are not judged (unchecked).
        static Dictionary<string, string> HiddenDims(View v, out int unchecked_)
        {
            unchecked_ = 0;
            var res = new Dictionary<string, string>();
            if (v.Type == (int)swDrawingViewTypes_e.swDrawingSectionView) return res;   // a section shows what it cuts
            // a cylinder is often two half faces: judge it by its axis and radius, other faces by area and box
            Func<Face2, string> fk = f =>
            {
                var srf = f.GetSurface() as Surface;
                if (srf != null && srf.IsCylinder())
                {
                    var c = (double[])srf.CylinderParams;
                    double ax = c[3], ay = c[4], az = c[5];
                    if (ax < -1e-9 || (Math.Abs(ax) < 1e-9 && (ay < -1e-9 || (Math.Abs(ay) < 1e-9 && az < 0)))) { ax = -ax; ay = -ay; az = -az; }
                    double d = c[0] * ax + c[1] * ay + c[2] * az;   // the axis point nearest the origin
                    return "C" + string.Join(",", new[] { ax, ay, az, c[0] - d * ax, c[1] - d * ay, c[2] - d * az, c[6] }.Select(q => Math.Round(q * 1e4)));
                }
                var bx = (double[])f.GetBox();
                return Math.Round(f.GetArea() * 1e8) + ":" + string.Join(",", bx.Select(q => Math.Round(q * 1e4)));
            };
            var dc = v.RootDrawingComponent;
            var comp = dc == null ? null : dc.Component;
            var t = (double[])((MathTransform)v.ModelToViewTransform).ArrayData;
            var dir = new[] { t[2], t[5], t[8] };
            var faces = new HashSet<string>(((object[])v.GetVisibleEntities2(comp, (int)swViewEntityType_e.swViewEntityType_Face) ?? new object[0]).OfType<Face2>().Select(fk));
            var sil = new HashSet<string>(((object[])v.GetVisibleEntities2(comp, (int)swViewEntityType_e.swViewEntityType_SilhouetteEdge) ?? new object[0])
                .OfType<SilhouetteEdge>().Select(x => x.GetFace()).Where(f => f != null).Select(fk));

            foreach (Annotation an in (object[])v.GetAnnotations() ?? new object[0])
            {
                if (an == null || an.GetType() != (int)swAnnotationType_e.swDisplayDimension) continue;
                var ents = an.GetAttachedEntities3() as object[];
                bool judged = false, hidden = false;
                foreach (var o in ents ?? new object[0])
                {
                    var f = o as Face2;
                    if (f == null) continue;
                    var srf = (Surface)f.GetSurface();
                    if (srf.IsCylinder())
                    {
                        var p = (double[])srf.CylinderParams;
                        if (Math.Abs(p[3] * dir[0] + p[4] * dir[1] + p[5] * dir[2]) > 0.01) continue;
                        judged = true; if (!sil.Contains(fk(f))) hidden = true;
                    }
                    else if (srf.IsPlane())
                    {
                        var p = (double[])srf.PlaneParams;
                        if (Math.Abs(p[0] * dir[0] + p[1] * dir[1] + p[2] * dir[2]) < 0.99) continue;
                        judged = true; if (!faces.Contains(fk(f))) hidden = true;
                    }
                }
                if (hidden) res[an.GetName()] = "on a hidden face";
                else if (!judged) unchecked_++;
            }
            return res;
        }

        /// The warning lines for dimensions on hidden faces in these views, with the fix IRAM asks for.
        internal static string HiddenDimsReport(DrawingDoc dwg, IEnumerable<View> views)
        {
            // the views' silhouettes are complete only after a full rebuild (right after an import some are missing)
            var md = (ModelDoc2)dwg;
            md.ForceRebuild3(false);
            Redraw(md);
            var sb = new StringBuilder();
            var sections = Views(dwg).Where(x => x.Type == (int)swDrawingViewTypes_e.swDrawingSectionView).Select(x => "'" + x.Name + "'").ToList();
            foreach (var v in views)
            {
                int unk;
                var h = HiddenDims(v, out unk);
                // SOLIDWORKS completes a view's silhouettes a moment after an import: ask again before reporting
                for (int k = 0; k < 3 && h.Count > 0; k++)
                {
                    System.Threading.Thread.Sleep(1000);
                    var h2 = HiddenDims(v, out unk);
                    if (h2.Count == h.Count) break;
                    h = h2;
                }
                if (h.Count == 0) continue;
                var names = new List<string>();
                foreach (Annotation an in (object[])v.GetAnnotations() ?? new object[0])
                    if (an != null && h.ContainsKey(an.GetName())) names.Add(DimLabel((DisplayDimension)an.GetSpecificAnnotation()));
                sb.Append("HIDDEN in '" + v.Name + "' (IRAM: never dimension what the view does not show): " + string.Join(", ", names) + "\n"
                    + (names.Count >= 2
                        ? "  several hidden: show this view cut instead: action=section replace='" + v.Name + "' (a section looking the same way, in its place, with the annotations)\n"
                        : "  dimension it in a section that cuts it" + (sections.Count > 0 ? " (" + string.Join(", ", sections) + ")" : "") + ", then delete it here (action=edit do=delete)\n"));
            }
            return sb.ToString();
        }

        static string DimLabel(DisplayDimension d)
        {
            string pre = d.GetText((int)swDimensionTextParts_e.swDimensionTextPrefix) ?? "";
            string all = d.GetText((int)swDimensionTextParts_e.swDimensionTextAll) ?? "";
            if (all != "" && all != "<DIM>") return all.Replace("<MOD-DIAM>", "Ø");
            return (pre.Contains("DIAM") ? "Ø" : "") + F(Val(d));
        }

        /// Hidden edges dashed (orthographic views) or removed (sections, axonometric views), as IRAM drawings show them.
        static string HiddenLines(View v, bool show)
        {
            int mode = show ? (int)swDisplayMode_e.swHIDDEN_GREYED : (int)swDisplayMode_e.swHIDDEN;
            v.SetDisplayMode4(false, mode, false, false, true);
            bool ok = v.GetDisplayMode2() == mode;
            return (show ? "hidden edges dashed" : "no hidden edges") + (ok ? "" : " (NOT applied: display mode " + v.GetDisplayMode2() + ")");
        }

        /// Each paragraph broken at spaces into lines of at most maxChars; a continuation keeps the paragraph's indent
        /// ("1. Long text" → the next line starts under "Long").
        static string Wrap(string text, int maxChars)
        {
            var outLines = new List<string>();
            foreach (var para in text.Split('\n'))
            {
                var m = Regex.Match(para, @"^(\s*(?:\d+[.)]|[-•])?\s*)");
                string indent = new string(' ', m.Value.Length);
                var cur = new StringBuilder();
                foreach (var word in para.Split(' '))
                {
                    if (cur.Length > 0 && cur.Length + 1 + word.Length > maxChars) { outLines.Add(cur.ToString()); cur.Clear(); cur.Append(indent); }
                    if (cur.Length > 0 && cur.ToString().Trim().Length > 0) cur.Append(' ');
                    cur.Append(word);
                }
                outLines.Add(cur.ToString());
            }
            return string.Join("\n", outLines);
        }

        static Result Black(ModelDoc2 doc, DrawingDoc dwg)
        {
            int n = 0;
            // the sheet's own annotations (notes) are on the sheet view, which Views() leaves out
            var sheetView = dwg.GetFirstView() as View;
            if (sheetView != null)
                foreach (Annotation an in (object[])sheetView.GetAnnotations() ?? new object[0]) { an.Color = 0; n++; }
            foreach (var v in Views(dwg))
                foreach (Annotation an in (object[])v.GetAnnotations() ?? new object[0])
                {
                    an.Color = 0;
                    n++;
                }
            Redraw(doc);
            return Result.Text(n + " annotation(s) set to black");
        }

        /// "C(M)", "CⓂ", "C<MOD-MMC>" → "C<MOD-MMC>": the datum's MMC goes in the value (the DatumMC arguments are ignored).
        static string DatumText(string d)
        {
            d = (d ?? "").Trim();
            if (d.EndsWith("(M)") || d.EndsWith("Ⓜ")) d = d.Substring(0, d.EndsWith("Ⓜ") ? d.Length - 1 : d.Length - 3).Trim() + "<MOD-MMC>";
            return d;
        }

        /// dim=<value mm> (a dimension of the view, picked on its own line and checked), or edge=[x,y,z] (a model point
        /// on a drawn edge).
        static bool SelectTarget(ModelDoc2 doc, DrawingDoc dwg, View v, Dictionary<string, object> a, out string err)
        {
            err = null;
            doc.ClearSelection2(true);
            object o;
            if (a.TryGetValue("dim", out o) && o != null)
            {
                var dd = FindDimArg(v, a, out err);
                return dd != null && SelectDim(doc, dwg, v, dd, out err);
            }
            if (a.TryGetValue("edge", out o) && o is object[])
                return SelectEdge(doc, dwg, v, Nums(o), false, out err);
            err = "give dim=<value> (a dimension of the view) or edge=[x,y,z] (a model point on a drawn edge, mm)";
            return false;
        }

        static bool SelectEdge(ModelDoc2 doc, DrawingDoc dwg, View v, double[] model, bool append, out string err)
        {
            err = null;
            dwg.ActivateView(v.Name);
            var p = ToSheet(v, model);
            bool ok = doc.Extension.SelectByID2("", "EDGE", p[0] / 1000, p[1] / 1000, 0, append, 0, null, 0);
            var sm = (SelectionMgr)doc.SelectionManager;
            int n = sm.GetSelectedObjectCount2(-1);
            if (!ok || n == 0 || sm.GetSelectedObjectType3(n, -1) != (int)swSelectType_e.swSelEDGES)
            {
                err = "no drawn edge at model point [" + string.Join(", ", model.Select(F)) + "] = sheet " + F(p[0]) + ", " + F(p[1]) + " in " + v.Name
                    + (ok ? " (something else was there)" : "") + ". Cylinder silhouettes are not edges: use dim= instead.";
                return false;
            }
            return true;
        }

        /// A point of the dimension's shortest line (picking at its text can hit a neighbour), then the value is checked.
        static bool SelectDim(ModelDoc2 doc, DrawingDoc dwg, View v, DisplayDimension d, out string err)
        {
            err = null;
            dwg.ActivateView(v.Name);
            var pts = new List<double[]>();
            var data = (DisplayData)d.GetDisplayData();
            var lines = new List<double[]>();
            for (int i = 0; i < data.GetLineCount(); i++) lines.Add((double[])data.GetLineAtIndex3(i));
            foreach (var l in lines.OrderBy(l => Math.Sqrt(Math.Pow(l[7] - l[4], 2) + Math.Pow(l[8] - l[5], 2))))
                if (Math.Sqrt(Math.Pow(l[7] - l[4], 2) + Math.Pow(l[8] - l[5], 2)) > 1e-4) pts.Add(new[] { (l[4] + l[7]) / 2, (l[5] + l[8]) / 2 });
            var tp = (double[])((Annotation)d.GetAnnotation()).GetPosition();
            pts.Add(new[] { tp[0], tp[1] });
            var sm = (SelectionMgr)doc.SelectionManager;
            foreach (var p in pts)
            {
                doc.ClearSelection2(true);
                if (!doc.Extension.SelectByID2("", "DIMENSION", p[0], p[1], 0, false, 0, null, 0)) continue;
                var got = sm.GetSelectedObject6(1, -1) as DisplayDimension;
                if (got != null && Math.Abs(Val(got) - Val(d)) < 1e-3) return true;
            }
            // every point lands on another dimension (lines shared with a neighbour): select it by name, still with a
            // point (Annotation.Select3 selects it with no point and a frame or datum then lands loose at the sheet's 0,0)
            string nm = null;
            try { nm = d.GetNameForSelection(); } catch { }
            if (!string.IsNullOrEmpty(nm))
                foreach (var p in pts)
                {
                    doc.ClearSelection2(true);
                    if (!doc.Extension.SelectByID2(nm, "DIMENSION", p[0], p[1], 0, false, 0, null, 0)) continue;
                    var got = sm.GetSelectedObject6(1, -1) as DisplayDimension;
                    if (got != null && Math.Abs(Val(got) - Val(d)) < 1e-3) return true;
                }
            doc.ClearSelection2(true);
            err = "the dimension " + F(Val(d)) + " could not be selected on its lines in " + v.Name;
            return false;
        }

        static List<DisplayDimension> Dims(View v)
        {
            var l = new List<DisplayDimension>();
            for (var d = v.GetFirstDisplayDimension5() as DisplayDimension; d != null; d = d.GetNext5() as DisplayDimension) l.Add(d);
            return l;
        }

        static double Val(DisplayDimension d)
        {
            var dim = d.GetDimension2(0);
            if (dim == null) return double.NaN;
            double v = dim.SystemValue;
            return dim.GetType() == (int)swDimensionParamType_e.swDimensionParamTypeDoubleAngular ? Math.Round(v * 180 / Math.PI, 3) : Math.Round(v * 1000, 3);
        }

        // ------------------------------------------------------------------ listing and checks
        static string List(ModelDoc2 doc, DrawingDoc dwg)
        {
            var sb = new StringBuilder();
            var sh = (Sheet)dwg.GetCurrentSheet();
            var pr = (double[])sh.GetProperties2();
            sb.Append("sheet " + sh.GetName() + ": " + F(pr[5] * 1000) + " x " + F(pr[6] * 1000) + " mm, scale " + pr[2] + ":" + pr[3] + ", "
                + (pr[4] != 0 ? "first angle" : "third angle") + ", format " + Path.GetFileName(sh.GetTemplateName() ?? "") + "\n");
            var sheets = (string[])dwg.GetSheetNames();
            if (sheets != null && sheets.Length > 1) sb.Append("sheets: " + string.Join(", ", sheets) + " (this tool works on the current one)\n");
            var views = Views(dwg);
            if (views.Count == 0) sb.Append("no views: action=views model=… views=[{view:'front',at:[x,y]}]\n");
            int i = 0;
            foreach (var v in views) sb.Append(++i + ". " + Describe(v) + "\n");
            sb.Append(Overlaps(dwg));
            return sb.ToString().TrimEnd();
        }

        static double[] Rot(View v) { return ((double[])((MathTransform)v.ModelToViewTransform).ArrayData).Take(9).ToArray(); }

        /// The model direction the view looks along (its sheet normal in model coordinates).
        static string Direction(View v)
        {
            var t = (double[])((MathTransform)v.ModelToViewTransform).ArrayData;
            return Axis(t[2], t[5], t[8]);
        }

        static string Axis(double x, double y, double z)
        {
            var c = new[] { x, y, z }; var n = new[] { "X", "Y", "Z" };
            for (int i = 0; i < 3; i++) if (Math.Abs(Math.Abs(c[i]) - 1) < 1e-6) return (c[i] > 0 ? "+" : "-") + n[i];
            return "(" + F(x) + ", " + F(y) + ", " + F(z) + ")";
        }

        static string Describe(View v)
        {
            var c = Centre(v); var ol = Outline(v);
            var rd = v.ReferencedDocument as ModelDoc2;
            string type = Enum.GetName(typeof(swDrawingViewTypes_e), v.Type) ?? v.Type.ToString(Inv);
            type = type.Replace("swDrawing", "").Replace("View", "").ToLowerInvariant();
            double s = v.ScaleDecimal;
            string scale = s >= 1 ? F(s) + ":1" : "1:" + F(1 / s);
            var o = rd == null ? null : ToSheet(v, new double[] { 0, 0, 0 });
            return "'" + v.Name + "' " + type + (rd == null ? "" : " of " + Path.GetFileName(rd.GetPathName()) + " [" + v.ReferencedConfiguration + "]")
                + ", scale " + scale + (v.UseSheetScale == 1 ? " (sheet)" : "") + ", centre " + F(c[0]) + ", " + F(c[1]) + ", size " + F(ol[2] - ol[0]) + " x " + F(ol[3] - ol[1])
                + (o == null ? "" : ", model origin at " + F(o[0]) + ", " + F(o[1]) + ", looks along " + Direction(v)) + ", " + v.GetAnnotationCount() + " annotation(s)";
        }

        /// Views that overlap each other or leave the sheet.
        static string Overlaps(DrawingDoc dwg)
        {
            var views = Views(dwg);
            var size = SheetSize(dwg);
            var sb = new StringBuilder();
            for (int i = 0; i < views.Count; i++)
            {
                var a = Outline(views[i]);
                if (a[0] < 0 || a[1] < 0 || a[2] > size[0] || a[3] > size[1]) sb.Append("WARNING '" + views[i].Name + "' goes off the sheet\n");
                for (int j = i + 1; j < views.Count; j++)
                {
                    var b = Outline(views[j]);
                    if (a[0] < b[2] && b[0] < a[2] && a[1] < b[3] && b[1] < a[3]) sb.Append("WARNING '" + views[i].Name + "' and '" + views[j].Name + "' overlap\n");
                }
            }
            return sb.ToString();
        }

        static string Dangling(DrawingDoc dwg)
        {
            int n = 0;
            foreach (var v in Views(dwg))
                foreach (Annotation an in (object[])v.GetAnnotations() ?? new object[0])
                    if (an.IsDangling()) n++;
            return n == 0 ? "no dangling annotations" : "WARNING " + n + " dangling annotation(s): sw_check lists them";
        }

        /// Zoom to fit and draw: some drawing changes (imported annotations) only exist after the views are drawn.
        static void Redraw(ModelDoc2 doc)
        {
            doc.ViewZoomtofit2();
            doc.GraphicsRedraw2();
            var bmp = Path.Combine(Config.TempDir, "redraw.bmp");
            doc.SaveBMP(bmp, 0, 0);
            try { File.Delete(bmp); } catch { }
        }

        // ------------------------------------------------------------------ geometry helpers
        static List<View> Views(DrawingDoc dwg)
        {
            var l = new List<View>();
            var sheetView = dwg.GetFirstView() as View;
            for (var v = sheetView == null ? null : sheetView.GetNextView() as View; v != null; v = v.GetNextView() as View) l.Add(v);
            return l;
        }

        static List<View> ViewsArg(DrawingDoc dwg, Dictionary<string, object> a)
        {
            object o;
            if (!a.TryGetValue("view", out o) || o == null) return Views(dwg);
            string err;
            var v = FindView(dwg, a, "view", out err);
            return v == null ? new List<View>() : new List<View> { v };
        }

        /// By the name this tool reports, or by its number in `list` (1 = first).
        static View FindView(DrawingDoc dwg, Dictionary<string, object> a, string key, out string err)
        {
            err = null;
            var views = Views(dwg);
            object o;
            if (!a.TryGetValue(key, out o) || o == null)
            {
                if (views.Count == 1) return views[0];
                err = key + "= a view (name or number): " + string.Join(", ", views.Select((v, i) => (i + 1) + " '" + v.Name + "'"));
                return null;
            }
            if (o is int || o is double || o is decimal || o is long)
            {
                int i = Convert.ToInt32(o, Inv);
                if (i >= 1 && i <= views.Count) return views[i - 1];
            }
            var s = Convert.ToString(o, Inv);
            var hit = views.FirstOrDefault(v => string.Equals(v.Name, s, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit;
            int n;   // the view's number given as text ("1"), as the schema types it
            if (int.TryParse(s.Trim(), NumberStyles.Integer, Inv, out n) && n >= 1 && n <= views.Count) return views[n - 1];
            err = "no view '" + s + "'. Views: " + string.Join(", ", views.Select((v, i) => (i + 1) + " '" + v.Name + "'"));
            return null;
        }

        /// Data rows of the drawing's parts list (0 if none): from the BOM feature (it may sit under a sheet in the tree).
        static int BomRows(ModelDoc2 doc)
        {
            int rows = 0;
            var stack = new Stack<Feature>();
            for (var f = doc.FirstFeature() as Feature; f != null; f = f.GetNextFeature() as Feature) stack.Push(f);
            while (stack.Count > 0)
            {
                var f = stack.Pop();
                if (f.GetTypeName2() == "BomFeat")
                {
                    var bf = f.GetSpecificFeature2() as BomFeature;
                    foreach (var ta in ((object[])(bf == null ? null : bf.GetTableAnnotations()) ?? new object[0]).OfType<TableAnnotation>())
                        rows = Math.Max(rows, ta.RowCount - 1);     // one header row
                }
                for (var s = f.GetFirstSubFeature() as Feature; s != null; s = s.GetNextSubFeature() as Feature) stack.Push(s);
            }
            return rows;
        }

        /// A leader that ends at the sheet's 0,0: the annotation was attached to a selection without a point (attached to nothing).
        static bool LeaderToOrigin(Annotation an)
        {
            try
            {
                for (int i = 0; i < an.GetLeaderCount(); i++)
                {
                    var pts = an.GetLeaderPointsAtIndex(i) as double[];
                    if (pts == null) continue;
                    for (int k = 0; k + 2 < pts.Length; k += 3)
                        if (Math.Abs(pts[k]) < 1e-5 && Math.Abs(pts[k + 1]) < 1e-5) return true;
                }
            }
            catch { }
            return false;
        }

        static double[] SheetSize(DrawingDoc dwg)
        {
            var pr = (double[])((Sheet)dwg.GetCurrentSheet()).GetProperties2();
            return new[] { pr[5] * 1000, pr[6] * 1000 };
        }

        static double[] Outline(View v) { var o = (double[])v.GetOutline(); return new[] { o[0] * 1000, o[1] * 1000, o[2] * 1000, o[3] * 1000 }; }
        static double[] Centre(View v) { var o = Outline(v); return new[] { (o[0] + o[2]) / 2, (o[1] + o[3]) / 2 }; }

        /// View.Position is not the outline centre: move by the difference (recipe/assembly-section-hatch).
        static void MoveTo(View v, double cx, double cy)
        {
            var c = Centre(v);
            var p = (double[])v.Position;
            v.Position = new[] { p[0] + (cx - c[0]) / 1000, p[1] + (cy - c[1]) / 1000 };
        }

        /// A model point (mm) to sheet mm.
        static double[] ToSheet(View v, double[] mm)
        {
            var mu = (MathUtility)Conn.App.GetMathUtility();
            var p = (MathPoint)mu.CreatePoint(new double[] { mm[0] / 1000, mm[1] / 1000, mm[2] / 1000 });
            var r = (double[])((MathPoint)p.MultiplyTransform((MathTransform)v.ModelToViewTransform)).ArrayData;
            return new[] { r[0] * 1000, r[1] * 1000 };
        }

        // ------------------------------------------------------------------ arguments
        static string Str(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) && v != null ? Convert.ToString(v, Inv) : null; }
        static bool Bool(Dictionary<string, object> a, string k, bool def) { object v; return a.TryGetValue(k, out v) && v is bool ? (bool)v : def; }
        static double[] Nums(object o) { var arr = o as object[]; return arr == null ? new double[0] : arr.Select(x => Convert.ToDouble(x, Inv)).ToArray(); }
        static double[] Point(Dictionary<string, object> a, string k) { object o; if (!a.TryGetValue(k, out o)) return null; var n = Nums(o); return n.Length >= 2 ? n : null; }
        static double[] Point3(Dictionary<string, object> a, string k) { object o; if (!a.TryGetValue(k, out o)) return null; var n = Nums(o); return n.Length >= 3 ? n : null; }
        static string F(double v) { return Math.Round(v, 2).ToString(Inv); }
    }
}
