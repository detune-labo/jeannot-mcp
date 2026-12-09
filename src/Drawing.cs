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
                default: return Result.Fail("action: new | views | projected | move | scale | list | section | nohatch | annotations | arrange | centermarks | axis | datum | frame | bom | balloons | title | black | note");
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
                // the first view can rescale the sheet (auto scale on view creation): the scale asked for wins
                if (a.ContainsKey("scale"))
                {
                    sh.SetScale(num, den, true, false);
                    doc.ForceRebuild3(false);
                    if (!r.IsError) r = Result.Text(sb + "sheet scale " + num + ":" + den + "\n" + List(doc, dwg));
                }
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
        static Result AddViews(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a, StringBuilder sb)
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
                    bool ok = firstAngle ? dwg.Create1stAngleViews2(path) : dwg.Create3rdAngleViews2(path);
                    sb.Append((ok ? "standard views (" : "standard views FAILED (") + (firstAngle ? "first angle" : "third angle") + ")\n");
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
                doc.EditRebuild3();
                MoveTo(v, at[0], at[1]);
                sb.Append("created " + Describe(v) + "\n");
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
            doc.EditRebuild3();
            MoveTo(v, at[0], at[1]);
            return Result.Text("created " + Describe(v) + "\n" + Overlaps(dwg));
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
            string err;
            var parent = FindView(dwg, a, "from", out err);
            if (parent == null) return Result.Fail(err);
            var through = Point3(a, "through") ?? new double[] { 0, 0, 0 };
            bool vertical = !string.Equals(Str(a, "line") ?? "vertical", "horizontal", StringComparison.OrdinalIgnoreCase);
            double s = parent.ScaleDecimal;
            var p = ToSheet(parent, through);
            var o = ToSheet(parent, new double[] { 0, 0, 0 });
            var ol = Outline(parent);
            // the view's sketch: model units, from the model origin, along the view's axes (verified)
            Func<double, double> sx = x => (x - o[0]) / s, sy = y => (y - o[1]) / s;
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
            var v = dwg.CreateSectionViewAt5(at[0] / 1000, at[1] / 1000, 0, label, opt, null, 0);
            if (v == null)
            {
                doc.ClearSelection2(true); ln.Select4(false, null); doc.Extension.DeleteSelection2(0);
                return Result.Fail("section not created (does the line cross the model in " + parent.Name + "? through= is a model point in mm)");
            }
            doc.ClearSelection2(true);
            string sc = Str(a, "scale");
            int num, den;
            if (sc != null && ParseScale(sc, out num, out den)) { v.UseSheetScale = 0; v.ScaleDecimal = (double)num / den; }
            doc.EditRebuild3();
            MoveTo(v, at[0], at[1]);
            doc.EditRebuild3();
            int hatches = ((object[])v.GetFaceHatches() ?? new object[0]).Length;
            return Result.Text("section " + label + "-" + label + ": " + Describe(v) + ", " + hatches + " hatched face(s)\n" + Overlaps(dwg));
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
            // the hatched faces are only there once the view is drawn; their component is not given (GetComponent is null and
            // IsSame fails across the section): a hatched face belongs to the component with a visible face of the same area
            Redraw(doc);
            var areas = new List<KeyValuePair<string, double>>();
            foreach (Component2 c in (object[])v.GetVisibleComponents() ?? new object[0])
                foreach (Face2 f in (object[])v.GetVisibleEntities2(c, (int)swViewEntityType_e.swViewEntityType_Face) ?? new object[0])
                    areas.Add(new KeyValuePair<string, double>(c.Name2.Split('/').Last(), f.GetArea()));
            bool isPart = !(v.ReferencedDocument is AssemblyDoc);
            Func<FaceHatch, List<string>> owners = fh =>
            {
                if (isPart) return new List<string> { "(part)" };
                double ar = fh.Face.GetArea();
                return areas.Where(x => Math.Abs(x.Value - ar) <= 1e-9 + 1e-6 * ar).Select(x => x.Key).Distinct().ToList();
            };
            Func<string, bool> wanted = n => all || comps.Any(c => n.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0);
            var hits = new Dictionary<string, int>();
            var unsure = new List<string>();
            foreach (FaceHatch fh in (object[])v.GetFaceHatches() ?? new object[0])
            {
                if (fh == null) continue;
                var who = owners(fh);
                if (who.Count == 0 || !who.Any(wanted)) continue;
                if (!who.All(wanted)) { unsure.Add(string.Join(" or ", who)); continue; }
                fh.UseMaterialHatch = false;
                fh.HatchScope = 0;
                fh.HatchType = 1;      // none (recipe/assembly-section-hatch: the face leaves GetFaceHatches)
                var n = who[0];
                int k; hits.TryGetValue(n, out k); hits[n] = k + 1;
            }
            Redraw(doc);
            var sb = new StringBuilder("unhatched in " + v.Name + ": " + (hits.Count == 0 ? "nothing matched" : string.Join(", ", hits.Select(h => h.Key + " " + h.Value + " face(s)"))));
            if (hits.Count == 0 && unsure.Count == 0 && !all)
                sb.Append(" (no component of this view has " + string.Join(" or ", comps.Select(c => "'" + c + "'")) + " in its name; components here: "
                    + string.Join(", ", areas.Select(x => x.Key).Distinct()) + ")");
            if (unsure.Count > 0) sb.Append("\nleft hatched, the face could belong to: " + string.Join("; ", unsure.Distinct()));
            var others = ((object[])v.GetFaceHatches() ?? new object[0]).Cast<FaceHatch>().Where(x => x != null).SelectMany(owners).Distinct().ToList();
            if (others.Count > 0) sb.Append("\nstill hatched: " + string.Join(", ", others));
            return Result.Text(sb.ToString());
        }

        // ------------------------------------------------------------------ annotations
        static Result Annotations(ModelDoc2 doc, DrawingDoc dwg, Dictionary<string, object> a)
        {
            var views = ViewsArg(dwg, a);
            string source = (Str(a, "source") ?? "dimxpert").ToLowerInvariant();
            var sb = new StringBuilder();
            doc.ForceRebuild3(false);     // without a full rebuild the import brings nothing (recipe/drawings)
            var before = views.ToDictionary(v => v.Name, v => v.GetAnnotationCount());
            foreach (var v in views)
            {
                doc.ClearSelection2(true);
                doc.Extension.SelectByID2(v.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
                if (source == "model")
                    dwg.InsertModelAnnotations3((int)swImportModelItemsSource_e.swImportModelItemsFromEntireModel,
                        (int)swInsertAnnotation_e.swInsertDimensionsMarkedForDrawing, false, false, false, true);
                else
                    v.ImportAnnotations(false, Bool(a, "threads", true), true, false, true);   // true: the DimXpert annotation views (false brings none)
                doc.ClearSelection2(true);
            }
            // the imported annotations only show up after the views are drawn again (counted right away: 0)
            Redraw(doc);
            foreach (var v in views)
                sb.Append(v.Name + ": " + (v.GetAnnotationCount() - before[v.Name]) + " annotation(s) added, " + v.GetAnnotationCount() + " in all\n");
            if (source != "model")
            {
                // DimXpert annotations come only into a view looking along their annotation view: say how many stay out
                var models = views.Select(v => v.ReferencedDocument as ModelDoc2).Where(m => m != null).Distinct().ToList();
                int inModel = models.Sum(m => ((object[])m.Extension.GetAnnotations() ?? new object[0]).Cast<Annotation>().Count(x => x.IsDimXpert()));
                int inDrawing = Views(dwg).Sum(v => ((object[])v.GetAnnotations() ?? new object[0]).Cast<Annotation>().Count(x => x.IsDimXpert()));
                sb.Append("DimXpert: " + inDrawing + " of " + inModel + " model annotations are on this sheet");
                sb.Append("\n");
                if (inDrawing < inModel)
                {
                    // where they are: the model's annotation views and the drawing views, by direction
                    foreach (var m in models)
                    {
                        int k = 0;
                        foreach (AnnotationView av in (object[])m.Extension.AnnotationViews ?? new object[0])
                        {
                            k++;
                            if (av.AnnotationCount == 0) continue;
                            var r = (double[])av.GetViewRotation();
                            string std = Sw.ViewAlong(m, r[2], r[5], r[8]);
                            bool shown = Views(dwg).Any(v => v.ReferencedDocument is ModelDoc2 && Direction(v) == Axis(r[2], r[5], r[8]));
                            sb.Append("  " + Path.GetFileName(m.GetPathName()) + " annotation view " + k + ": " + av.AnnotationCount + " annotation(s), looks along " + Axis(r[2], r[5], r[8])
                                + ", rotation " + string.Join(" ", r.Take(9).Select(F))
                                + (std == null ? "" : " -> the '" + std + "' standard view of this model looks that way" + (shown ? " (a view on this sheet does)" : ": add one (views:[{view:'" + std + "'}]) or a section along it, and import again"))
                                + "\n");
                        }
                    }
                    foreach (var v in Views(dwg)) sb.Append("  drawing view '" + v.Name + "' looks along " + Direction(v) + ", rotation " + string.Join(" ", Rot(v).Select(F)) + "\n");
                    sb.Append("  A DimXpert annotation comes only into a drawing view that looks at the model as its annotation view does.\n"
                        + "  A section takes them only on one side of its parent: if a section got none, place it on the other side\n"
                        + "  (first angle: a section of a view along the axis goes to its left) or use flip:true; the reported rotations\n"
                        + "  can be equal for both sides. Otherwise dimension with source=model and put datums and frames on the drawing\n"
                        + "  (action datum / frame); the tolerances stay in the model (guide/usage, sw_drawing).\n");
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
            sb.Append(Overlaps(dwg));
            return Result.Text(sb.Length == 0 ? "no dimensions" : sb.ToString().TrimEnd());
        }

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
            if (!SelectTarget(doc, dwg, v, a, out err)) return Result.Fail(err);
            var t = doc.InsertDatumTag2() as DatumTag;
            if (t == null) { doc.ClearSelection2(true); return Result.Fail("datum not inserted on the selection"); }
            t.SetLabel(label);
            var an = (Annotation)t.GetAnnotation();
            var at = Point(a, "at");
            if (at != null) an.SetPosition2(at[0] / 1000, at[1] / 1000, 0);
            doc.ClearSelection2(true);
            doc.EditRebuild3();
            var pos = (double[])an.GetPosition();
            return Result.Text("datum " + label + " in " + v.Name + " at " + F(pos[0] * 1000) + ", " + F(pos[1] * 1000) + "\n" + Dangling(dwg));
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
            return Result.Text("frame " + Str(a, "symbol") + " " + string.Join(" ", vals.Where(x => !string.IsNullOrEmpty(x))) + " in " + v.Name + "\n" + Dangling(dwg));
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
            // without at: the top right corner of the table at the sheet's top right, inside the border
            double x = at != null ? at[0] : size[0] - 10, y = at != null ? at[1] : size[1] - 10;
            var bom = v.InsertBomTable4(false, x / 1000, y / 1000, (int)swBOMConfigurationAnchorType_e.swBOMConfigurationAnchor_TopRight,
                (int)swBomType_e.swBomType_PartsOnly, v.ReferencedConfiguration, tpl, false, (int)swNumberingType_e.swNumberingType_Detailed, false);
            if (bom == null) return Result.Fail("BOM not inserted (template " + Path.GetFileName(tpl) + ")");
            var ta = (TableAnnotation)bom;
            ta.Anchored = false;
            var sb = new StringBuilder("BOM with " + (ta.RowCount - 1) + " row(s), " + ta.ColumnCount + " column(s), top right at " + F(x) + ", " + F(y) + ":\n");
            for (int r = 0; r < ta.RowCount && r < 40; r++)
            {
                var cells = new List<string>();
                // the template's header cells carry formatting codes (<FONT size=3.5>): report the text as it reads
                for (int c = 0; c < ta.ColumnCount; c++)
                    cells.Add(System.Text.RegularExpressions.Regex.Replace(ta.get_DisplayedText(r, c) ?? "", @"</?FONT[^>]*>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
                sb.Append("  " + string.Join(" | ", cells) + "\n");
            }
            sb.Append(Overlaps(dwg));
            return Result.Text(sb.ToString().TrimEnd());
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
            int rows = 0;
            var bom = (doc.Extension.GetAnnotations() as object[] ?? new object[0]).Cast<Annotation>()
                .Select(x => x.GetSpecificAnnotation() as TableAnnotation).FirstOrDefault(t => t != null && t.Type == (int)swTableAnnotationType_e.swTableAnnotation_BillOfMaterials);
            if (bom != null) rows = bom.RowCount - 1;     // one header row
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
            doc.ClearSelection2(true);
            Redraw(doc);
            var p = (double[])an.GetPosition();
            return Result.Text("note " + an.GetName() + " at " + F(p[0] * 1000) + ", " + F(p[1] * 1000) + " (" + text.Split('\n').Length + " line(s))");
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
                double val = Convert.ToDouble(o, Inv);
                var hits = Dims(v).Where(d => Math.Abs(Val(d) - val) < 1e-3).ToList();
                if (hits.Count == 0) { err = "no dimension of " + F(val) + " in " + v.Name + ". There: " + string.Join(", ", Dims(v).Select(d => F(Val(d))).Distinct()); return false; }
                int nth = a.TryGetValue("nth", out o) ? Convert.ToInt32(o, Inv) : 1;
                if (hits.Count > 1 && !a.ContainsKey("nth")) { err = hits.Count + " dimensions of " + F(val) + " in " + v.Name + ": give nth (1.." + hits.Count + ", left to right)"; return false; }
                var dd = hits.OrderBy(d => ((double[])((Annotation)d.GetAnnotation()).GetPosition())[0]).ElementAt(Math.Max(0, Math.Min(hits.Count - 1, nth - 1)));
                return SelectDim(doc, dwg, v, dd, out err);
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
            // every point lands on another dimension (lines shared with a neighbour): select the annotation itself
            doc.ClearSelection2(true);
            if (((Annotation)d.GetAnnotation()).Select3(false, null))
            {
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
