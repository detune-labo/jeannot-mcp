// Tools that talk to the running SOLIDWORKS: status, scripts, commands, sketches, tree, checks, measuring,
// screenshots, selection, journal, files and learned recipes.
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CSharp;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Jeannot
{
    public static class Model
    {
        static string N(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        // ------------------------------------------------------------------ sw_status
        public static Result Status()
        {
            var sb = new StringBuilder();
            var app = Conn.App;
            sb.Append("SOLIDWORKS ").Append(app.RevisionNumber()).Append(" | jeannot ").Append(Program.Version).Append('\n');
            var active = Conn.DocOrNull;
            var docs = (object[])app.GetDocuments() ?? new object[0];
            var hiddenDocs = new List<string>();
            foreach (ModelDoc2 d in docs)
            {
                if (!d.Visible && !(active != null && d.GetTitle() == active.GetTitle())) { hiddenDocs.Add(d.GetTitle()); continue; }
                sb.Append(active != null && d.GetTitle() == active.GetTitle() ? "* " : "  ").Append(d.GetTitle())
                  .Append(" [").Append(((swDocumentTypes_e)d.GetType()).ToString().Replace("swDoc", "").ToLowerInvariant()).Append("]")
                  .Append(d.GetSaveFlag() ? " modified" : "").Append(d.IsOpenedReadOnly() ? " read-only" : "")
                  .Append(string.IsNullOrEmpty(d.GetPathName()) ? "" : "  " + d.GetPathName()).Append('\n');
            }
            if (docs.Length == 0) sb.Append("(no documents open)\n");
            else
            {
                if (hiddenDocs.Count > 0) sb.Append("  loaded without a window (assembly references; sw_file activate opens one): ").Append(string.Join(", ", hiddenDocs.Take(40)))
                                            .Append(hiddenDocs.Count > 40 ? " … " + (hiddenDocs.Count - 40) + " more" : "").Append('\n');
                sb.Append("* = target of the tools (sw_file new / open / activate change it)\n");
            }
            if (active != null) { double m; sb.Append("units: ").Append(Sw.DocUnit(active, out m)).Append('\n'); }
            if (active != null && active.GetType() != (int)swDocumentTypes_e.swDocDRAWING)
            {
                string or = null; try { or = Sw.Orientation(active); } catch { }
                if (or != null) sb.Append(or).Append('\n');
            }
            sb.Append("workspace: ").Append(Config.Workspace).Append(Config.ReadOnly.Length > 0 ? " | read-only: " + string.Join("; ", Config.ReadOnly) : "").Append('\n');
                        sb.Append(Docs.StatusLine()).Append('\n');
            sb.Append("config: ").Append(Config.Source).Append(Config.Problem == null ? "" : " | " + Config.Problem);
            if (Sw.State.Count > 0) sb.Append("\nsaved objects: ").Append(string.Join(", ", Sw.State.Keys.Select(k => "$" + k)));
            return Result.Text(sb.ToString());
        }

        // ------------------------------------------------------------------ sw_addin
        public static Result AddIn(string load, string unload, bool? startup)
        {
            var app = Conn.App;
            string key = load ?? unload;
            if (key == null)
            {
                var sb = new StringBuilder();
                var mods = Sw.LoadedModules();
                foreach (var x in Sw.AddIns(app))
                    sb.Append(x.BuiltIn ? "[?]   " : Sw.AddInLoaded(app, x) ? "[on]  " : Sw.AddInDllLoaded(x, mods) ? "[dll] " : "[off] ").Append(x.Title ?? "?").Append(Sw.AddInStartup(x) ? "  (starts with SOLIDWORKS)" : "")
                      .Append(x.ProgId != null ? "  progid " + x.ProgId : "").Append("  {").Append(x.Guid).Append("}\n");
                sb.Append("[on] = loaded (SOLIDWORKS returns its add-in object); [dll] = its DLL is in memory but no object (loaded without API, or unloaded this session); [?] = built into SOLIDWORKS, its state cannot be read (load it when needed: loading twice is harmless). Load with sw_addin {load:'<title>'} (+ startup:true to load it ");
                sb.Append("at every start); in scripts Sw.AddIn(swApp, \"<title>\") returns its API object, if it has one.");
                return Result.Text(sb.ToString());
            }
            var a = Sw.FindAddIn(app, key);
            if (a == null) return Result.Fail("No add-in matches '" + key + "'. Call sw_addin without arguments to list them.");
            string start = "";
            if (startup.HasValue) { Sw.SetAddInStartup(a, startup.Value); start = startup.Value ? " | starts with SOLIDWORKS from now on" : " | no longer starts with SOLIDWORKS"; }
            if (unload != null)
            {
                int u = app.UnloadAddIn(a.Path);
                return Result.Text("UnloadAddIn " + a.Title + ": " + (u == 0 ? "ok" : "code " + u) + (Sw.AddInLoaded(app, a) ? " | still loaded" : " | unloaded") + start, u != 0);
            }
            if (Sw.AddInLoaded(app, a)) return Result.Text(a.Title + " already loaded" + start);
            if (!a.BuiltIn && !File.Exists(a.Path)) return Result.Fail("The DLL of " + a.Title + " does not exist: " + a.Path + " (repair the installation, or activate it in Tools > Add-Ins).");
            var st = (swLoadAddinError_e)app.LoadAddIn(a.Path);
            bool obj = Sw.AddInLoaded(app, a), ok = obj || st == swLoadAddinError_e.swSuccess;
            string what = !ok ? "not loaded: " + st + " (license, or not available in this installation; try Tools > Add-Ins)"
                        : obj ? "loaded | API object available (Sw.AddIn in scripts)" : "loaded (LoadAddIn: success); it exposes no API object";
            bool loaded = ok;
            return Result.Text(a.Title + ": " + what + " | " + a.Path + start, !loaded);
        }

        // ------------------------------------------------------------------ sw_run
        const string Prefix =
            "using System; using System.Collections.Generic; using System.Linq; using System.IO; using System.Text;\n" +
            "using System.Runtime.InteropServices; using SolidWorks.Interop.sldworks; using SolidWorks.Interop.swconst; using Jeannot;\n" +
            "public static class Script {\n" +
            "  public static void Run(SldWorks swApp, ModelDoc2 doc, TextWriter output) {\n" +
            "    Action<object> P = x => output.WriteLine(x is string ? (string)x : Jeannot.Reflect.Format(x, 50));\n";
        static readonly Dictionary<string, MethodInfo> Cache = new Dictionary<string, MethodInfo>();

        public static Result Run(string code, string file, int max)
        {
            if (!string.IsNullOrEmpty(file))
            {
                file = Config.Resolve(file);
                if (!File.Exists(file)) return Result.Fail("No such script: " + file);
                code = File.ReadAllText(file, Encoding.UTF8);
            }
            if (string.IsNullOrWhiteSpace(code)) return Result.Fail("Give code or file.");
            bool full = code.Contains("static void Run(");
            // A full class gets the same usings as a body (Jeannot.Sw, the interop namespaces) on one extra first line;
            // a repeated using is only warning CS0105.
            string src = full ? FullPrefix + code : Prefix + code + "\n  }\n}\n";
            int offset = Offset(code);
            string hash;
            using (var sha = SHA1.Create()) hash = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(src)));
            MethodInfo run;
            if (!Cache.TryGetValue(hash, out run))
            {
                var prov = new CSharpCodeProvider(new Dictionary<string, string> { { "CompilerVersion", "v4.0" } });
                var par = new CompilerParameters { GenerateInMemory = true, GenerateExecutable = false, IncludeDebugInformation = true };
                par.ReferencedAssemblies.AddRange(new[] { "System.dll", "System.Core.dll", "System.Drawing.dll", "System.Xml.dll", "System.Xml.Linq.dll",
                    "System.Windows.Forms.dll", "Microsoft.CSharp.dll", "Microsoft.VisualBasic.dll", Assembly.GetExecutingAssembly().Location });
                par.ReferencedAssemblies.AddRange(Interop.Assemblies().ToArray());
                var res = prov.CompileAssemblyFromSource(par, src);
                if (res.Errors.HasErrors)
                {
                    var errs = res.Errors.Cast<CompilerError>().Where(e => !e.IsWarning).ToList();
                    return Result.Fail("Compile errors (C# 5: no $\"\", ?., nameof, =>members; helpers: Jeannot.Sw):\n" + string.Join("\n",
                        errs.Take(6).Select(e => "  line " + (e.Line - offset) + ": " + e.ErrorNumber + " " + e.ErrorText)) +
                        (errs.Count > 6 ? "\n  … " + (errs.Count - 6) + " more" : ""));
                }
                run = res.CompiledAssembly.GetTypes().Select(t => t.GetMethod("Run", BindingFlags.Public | BindingFlags.Static))
                    .FirstOrDefault(m => m != null && m.GetParameters().Length == 3);
                if (run == null) return Result.Fail("A full file needs: public static class X { public static void Run(SldWorks swApp, ModelDoc2 doc, TextWriter output) {…} }");
                Cache[hash] = run;
            }
            var app = Conn.App;
            var output = new StringWriter();
            var clock = Stopwatch.StartNew();
            var target = Conn.DocOrNull;
            string docTag = target == null ? "no document" : "doc: " + target.GetTitle();
            try { run.Invoke(null, new object[] { app, target, output }); }
            catch (TargetInvocationException e)
            {
                var ie = e.InnerException ?? e;
                var at = (ie.StackTrace ?? "").Split('\n').FirstOrDefault(l => l.Contains(".Run(")) ?? "";
                var ln = System.Text.RegularExpressions.Regex.Match(at, @":\D*(\d+)\s*$");
                if (ln.Success) at = "at script line " + (int.Parse(ln.Groups[1].Value) - Offset(code));
                return Result.Fail(Cap(output.ToString(), max) + "\nException: " + ie.GetType().Name + ": " + ie.Message + (at.Length > 0 ? "\n" + at.Trim() : "") + "\n[" + docTag + "]");
            }
            var text = output.ToString();
            return Result.Text((text.Length > 0 ? Cap(text, max) : "(no output)") + string.Format(CultureInfo.InvariantCulture, " [{0:0.0}s | {1}]", clock.Elapsed.TotalSeconds, docTag));
        }

        const string FullPrefix = "using System; using System.IO; using System.Linq; using SolidWorks.Interop.sldworks; using SolidWorks.Interop.swconst; using Jeannot;\n";
        static int Offset(string code) { return code.Contains("static void Run(") ? 1 : Prefix.Split('\n').Length - 1; }

        static string Cap(string s, int max)
        {
            max = max <= 0 ? 6000 : max;
            return s.Length <= max ? s.TrimEnd() : s.Substring(0, max) + "\n… [" + (s.Length - max) + " more chars; raise max]";
        }

        // ------------------------------------------------------------------ sw_command
        public static Result Command(string command, string macro, string module, string procedure)
        {
            var app = Conn.App;
            if (!string.IsNullOrEmpty(macro))
            {
                macro = Config.Resolve(macro);
                int err;
                bool ok = app.RunMacro2(macro, module ?? "", procedure ?? "main", (int)swRunMacroOption_e.swRunMacroUnloadAfterRun, out err);
                return Result.Text((ok ? "macro ran: " : "macro failed (" + (swRunMacroError_e)err + "): ") + macro, !ok);
            }
            if (string.IsNullOrEmpty(command)) return Result.Fail("Give command (swCommands_e name or number) or macro.");
            int id;
            if (!int.TryParse(command, out id))
            {
                var t = Reflect.FindType("swCommands_e");
                if (t == null) return Result.Fail("swCommands_e not found (SolidWorks.Interop.swcommands.dll).");
                var name = command.StartsWith("swCommands_") ? command : "swCommands_" + command;
                var match = Enum.GetNames(t).FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (match == null) return Result.Fail("Unknown command. Search: sw_api_reflect name=swCommands_e filter=<word>");
                id = Convert.ToInt32(Enum.Parse(t, match));
            }
            bool r = app.RunCommand(id, "");
            return Result.Text(r ? "command " + command + " started (a PropertyManager may now be waiting for the user)" : "RunCommand returned false (command not available in this context)", !r);
        }

        // ------------------------------------------------------------------ sw_sketch
        class Ent { public object Seg; public object[] Parts; public double[] C; public Sketch Sk; public SketchPoint Center; public object[] Diagonals; }

        public static Result Sketch(Dictionary<string, object> a)
        {
            var app = Conn.App;
            var doc = Conn.Doc;
            var sm = doc.SketchManager;
            object o;
            double unitM;
            string unit = a.TryGetValue("units", out o) ? (string)o : Sw.DocUnit(doc, out unitM);
            Sw.DocUnit(doc, out unitM);
            if (unit == "mm") unitM = 0.001; else if (unit == "in") unitM = 0.0254; else if (unit == "m") unitM = 1;
            Func<object, double> L = v => v is string ? Sw.U((string)v) : Convert.ToDouble(v, CultureInfo.InvariantCulture) * unitM;
            var sb = new StringBuilder();
            using (new Sw.Quiet(app))
            {
                bool created = false;
                // A sketch still open (close=false, or a failure that left it) would take entities meant for a new sketch
                if (sm.ActiveSketch != null && (a.ContainsKey("plane") || a.ContainsKey("face")))
                {
                    var open = Sw.ActiveSketch(doc);
                    return Result.Fail("Sketch " + (open != null ? open.Name : "?") + " is still open, so these entities would go into it, not into a new sketch. "
                        + "To add to it, repeat without plane/face; to close it first, call sw_sketch with no plane, face or entities.");
                }
                // Open the sketch
                if (sm.ActiveSketch == null)
                {
                    doc.ClearSelection2(true);
                    if (a.TryGetValue("edit", out o))
                    {
                        var f = Sw.Feature(doc, (string)o);
                        if (f == null || !f.Select2(false, 0)) return Result.Fail("No sketch named " + o);
                        doc.EditSketch();
                    }
                    else
                    {
                        string faceError = null;
                        Func<bool> select = () =>
                        {
                            object fo, po;
                            if (a.TryGetValue("face", out fo))
                            {
                                // a face by shape: {"face":"plane",...} or [{"face":"plane",...}]
                                var arr = fo as object[];
                                var shape = fo as Dictionary<string, object> ?? (arr != null && arr.Length == 1 ? arr[0] as Dictionary<string, object> : null);
                                if (shape != null)
                                {
                                    faceError = Sw.SelectSpec(doc, new object[] { shape });
                                    return faceError == null;
                                }
                                var p = ((System.Collections.IEnumerable)fo).Cast<object>().Select(x => L(x)).ToArray();
                                var face = Sw.PickAt(doc, "FACE", p[0], p[1], p[2]);
                                return face != null ? Sw.Select(doc, face) : Sw.SelAt(doc, "FACE", p[0], p[1], p[2]);
                            }
                            var pl = Sw.Plane(doc, a.TryGetValue("plane", out po) ? (string)po : "front");
                            return pl != null && pl.Select2(false, 0);
                        };
                        if (!select()) return Result.Fail("Could not select the sketch plane/face." + (faceError != null ? " " + faceError : ""));
                        sm.InsertSketch(true);
                        // After a sketch was closed, SOLIDWORKS sometimes swallows the first InsertSketch: retry once.
                        if (sm.ActiveSketch == null && select()) sm.InsertSketch(true);
                        created = sm.ActiveSketch != null;
                    }
                }
                var sketchFeat = Sw.ActiveSketch(doc);
                if (sketchFeat == null) return Result.Fail("No active sketch.");
                var sketch = (Sketch)sketchFeat.GetSpecificFeature2();
                bool addToDb = sm.AddToDB;
                sm.AddToDB = true;
                var ents = new Dictionary<string, Ent>(StringComparer.OrdinalIgnoreCase);
                var dimsMade = new List<Dimension>();
                var dimsOn = new List<string>();
                string breaker = null;   // the first relation or dimension after which the sketch was over-defined
                try
                {
                    // Entities (sketch coordinates)
                    if (a.TryGetValue("entities", out o))
                        foreach (Dictionary<string, object> e in (object[])o)
                        {
                            string id = e.ContainsKey("id") ? (string)e["id"] : "e" + ents.Count;
                            string kind = e.Keys.First(k => k != "id" && k != "construction");
                            int pointsBefore = ((object[])sketch.GetSketchPoints2() ?? new object[0]).Length;
                            var v = ((object[])e[kind]).Select(x => L(x)).ToArray();
                            object seg = null; object[] parts = null;
                            switch (kind)
                            {
                                case "line": seg = sm.CreateLine(v[0], v[1], 0, v[2], v[3], 0); break;
                                case "cline": seg = sm.CreateCenterLine(v[0], v[1], 0, v[2], v[3], 0); break;
                                case "circle": seg = sm.CreateCircleByRadius(v[0], v[1], 0, v[2]); break;
                                case "arc": seg = sm.CreateArc(v[0], v[1], 0, v[2], v[3], 0, v[4], v[5], 0, (short)(((object[])e[kind]).Length > 6 && Convert.ToInt32(((object[])e[kind])[6]) < 0 ? -1 : 1)); break;
                                case "arc3": seg = sm.Create3PointArc(v[0], v[1], 0, v[2], v[3], 0, v[4], v[5], 0); break;
                                case "point": seg = sm.CreatePoint(v[0], v[1], 0); break;
                                case "rect": parts = (object[])sm.CreateCornerRectangle(v[0], v[1], 0, v[2], v[3], 0); break;
                                case "crect": parts = (object[])sm.CreateCenterRectangle(v[0], v[1], 0, v[2], v[3], 0); break;
                                case "polygon": parts = (object[])sm.CreatePolygon(v[0], v[1], 0, v[2], v[3], 0, (int)Convert.ToDouble(((object[])e[kind])[4]), true); break;
                                case "spline":
                                    var pts = new List<double>();
                                    for (int i = 0; i + 1 < v.Length; i += 2) { pts.Add(v[i]); pts.Add(v[i + 1]); pts.Add(0); }
                                    seg = sm.CreateSpline2(pts.ToArray(), true); break;
                                default: return Abort(doc, sketchFeat, created, "Unknown entity '" + kind + "'. Use line, cline, circle, arc [cx,cy,x1,y1,x2,y2,dir], arc3, point, rect, crect, polygon [cx,cy,vx,vy,n], spline. Others: sw_call on doc/SketchManager.");
                            }
                            if (seg == null && parts == null) return Abort(doc, sketchFeat, created, "Could not create " + id + " (" + kind + ").");
                            object[] diagonals = null;
                            SketchPoint center = null;
                            if (parts != null)
                            {
                                diagonals = parts.Where(x => x is SketchSegment && ((SketchSegment)x).ConstructionGeometry).ToArray();
                                parts = parts.Where(x => x is SketchSegment && !((SketchSegment)x).ConstructionGeometry).ToArray();
                                // The center point created with a center rectangle / polygon (new points only: other entities may share the spot)
                                center = ((object[])sketch.GetSketchPoints2() ?? new object[0]).Skip(pointsBefore).Cast<SketchPoint>()
                                    .OrderBy(q => Math.Abs(q.X - v[0]) + Math.Abs(q.Y - v[1])).FirstOrDefault(q => Math.Abs(q.X - v[0]) + Math.Abs(q.Y - v[1]) < 1e-7);
                                // With AddToDB on, SOLIDWORKS may skip the diagonals and the center point: build them.
                                if (kind == "crect" && diagonals.Length < 2)
                                {
                                    var corners = parts.Cast<SketchLine>().Select(l => (SketchPoint)l.GetStartPoint2()).ToArray();
                                    var made = new List<object>();
                                    foreach (var c0 in corners.Take(2))
                                    {
                                        var c1 = corners.OrderByDescending(q => Math.Abs(q.X - c0.X) + Math.Abs(q.Y - c0.Y)).First();
                                        var dg = (SketchSegment)sm.CreateLine(c0.X, c0.Y, 0, c1.X, c1.Y, 0);
                                        dg.ConstructionGeometry = true;
                                        Merge(doc, (SketchPoint)((SketchLine)dg).GetStartPoint2(), c0);
                                        Merge(doc, (SketchPoint)((SketchLine)dg).GetEndPoint2(), c1);
                                        made.Add(dg);
                                    }
                                    diagonals = made.ToArray();
                                }
                                if (kind == "crect" && center == null) center = (SketchPoint)sm.CreatePoint(v[0], v[1], 0);
                                // Rectangle sides in a fixed order whatever corner SOLIDWORKS starts from: bottom, right, top, left.
                                if ((kind == "rect" || kind == "crect") && parts.Length == 4) parts = SidesInOrder(parts);
                            }
                            if (e.ContainsKey("construction") && seg is SketchSegment) ((SketchSegment)seg).ConstructionGeometry = true;
                            ents[id] = new Ent { Seg = seg, Parts = parts, Sk = sketch, Center = center, Diagonals = kind == "crect" ? diagonals : null, C = (kind == "crect" || kind == "polygon" || kind == "circle") ? new[] { v[0], v[1] } : null };
                        }
                    sm.AddToDB = addToDb;
                    // Rectangles and polygons come with no relations when AddToDB is on: rectangles get H/V back.
                    foreach (var kv in ents.Where(x => x.Value.Parts != null && x.Value.Parts.Length == 4))
                        for (int i = 0; i < 4; i++)
                        {
                            var line = kv.Value.Parts[i] as SketchLine;
                            if (line == null) continue;
                            var s = (SketchPoint)line.GetStartPoint2(); var en = (SketchPoint)line.GetEndPoint2();
                            doc.ClearSelection2(true);
                            ((SketchSegment)line).Select4(false, null);
                            doc.SketchAddConstraints(Math.Abs(s.Y - en.Y) < Math.Abs(s.X - en.X) ? "sgHORIZONTAL2D" : "sgVERTICAL2D");
                        }
                    // Center rectangles: tie the center point to the middle of both construction diagonals.
                    foreach (var kv in ents.Where(x => x.Value.Center != null && x.Value.Diagonals != null))
                        foreach (SketchSegment dg in kv.Value.Diagonals)
                        {
                            doc.ClearSelection2(true);
                            kv.Value.Center.Select4(false, null);
                            dg.Select4(true, null);
                            doc.SketchAddConstraints("sgATMIDDLE");
                        }
                    // Relations: ["horizontal","l1"], ["coincident","l1.end","origin"], ["sgTANGENT","l1","a1"]
                    if (a.TryGetValue("relations", out o))
                        foreach (object[] r in (object[])o)
                        {
                            doc.ClearSelection2(true);
                            for (int i = 1; i < r.Length; i++)
                                if (!SelectRef(doc, ents, (string)r[i])) return Abort(doc, sketchFeat, created, Fmt(sb, "Cannot select '" + r[i] + "' for " + r[0]));
                            string rel = Rel((string)r[0]);
                            string on = string.Join(",", r.Skip(1).Cast<string>());
                            // Horizontal / vertical between points (center to origin...) is the POINTS form of the relation.
                            bool allPoints = r.Length > 2;
                            for (int i = 1; i < r.Length; i++) allPoints &= (string)r[i] == "origin" || RefObj(ents, (string)r[i]) is SketchPoint;
                            if (allPoints && (rel == "sgHORIZONTAL2D" || rel == "sgVERTICAL2D")) rel = rel.Replace("2D", "POINTS2D");
                            int relsBefore = RelCount(sketch);
                            doc.SketchAddConstraints(rel);
                            // SketchAddConstraints says nothing when it refuses: tell the caller why, when it can be known.
                            if (rel != "sgMERGEPOINTS" && RelCount(sketch) <= relsBefore)
                            {
                                if (rel == "sgCOINCIDENT" && allPoints && SamePoint(app, sketch, ents, r.Skip(1).Cast<string>().ToArray()))
                                    sb.Append("note: ").Append(on).Append(" are already coincident (same point): relation not needed\n");
                                else
                                    sb.Append("warning: relation ").Append(rel).Append(" on ").Append(on).Append(" was not added: SOLIDWORKS refused it (already implied by other relations, or not valid for these entities)\n");
                            }
                            else Breaks(sketch, ref breaker, "relation " + rel + " on " + on);
                        }
                    // Dimensions: {"of":["l1"],"value":50,"name":"W","at":[x,y],"dir":"h|v"}
                    if (a.TryGetValue("dims", out o))
                    {
                        var inv = (MathTransform)((MathTransform)sketch.ModelToSketchTransform).Inverse();
                        var mu = (MathUtility)app.GetMathUtility();
                        foreach (Dictionary<string, object> d in (object[])o)
                        {
                            doc.ClearSelection2(true);
                            var refs = ((object[])d["of"]).Cast<string>().ToArray();
                            foreach (var r in refs) if (!SelectRef(doc, ents, r)) return Abort(doc, sketchFeat, created, Fmt(sb, "Cannot select '" + r + "' for a dimension"));
                            string dir = d.ContainsKey("dir") ? (string)d["dir"] : "";
                            double[] at = d.ContainsKey("at") ? ((object[])d["at"]).Select(x => L(x)).ToArray() : refs.Length == 2 ? Between(ents, refs, dir) : Near(ents, refs[0]);
                            var pm = (double[])((MathPoint)((MathPoint)mu.CreatePoint(new[] { at[0], at[1], 0.0 })).MultiplyTransform(inv)).ArrayData;
                            var dd = (dir == "h" ? doc.AddHorizontalDimension2(pm[0], pm[1], pm[2]) : dir == "v" ? doc.AddVerticalDimension2(pm[0], pm[1], pm[2])
                                     : doc.AddDimension2(pm[0], pm[1], pm[2])) as DisplayDimension;
                            if (dd == null) return Abort(doc, sketchFeat, created, Fmt(sb, "Dimension on " + string.Join(",", refs) + " failed (wrong pair? already defined?)."));
                            var dim = dd.GetDimension2(0);
                            if (d.ContainsKey("value"))
                            {
                                double val = d["value"] is string ? Sw.U((string)d["value"]) : Convert.ToDouble(d["value"], CultureInfo.InvariantCulture) * (dim.GetType() == (int)swDimensionParamType_e.swDimensionParamTypeDoubleAngular ? Math.PI / 180 : unitM);
                                dim.SetSystemValue3(val, (int)swSetValueInConfiguration_e.swSetValue_InThisConfiguration, null);
                            }
                            if (d.ContainsKey("name")) dim.Name = (string)d["name"];
                            dimsMade.Add(dim);   // reported after the sketch gets its name: FullName carries it
                            dimsOn.Add(string.Join(",", refs));
                            Breaks(sketch, ref breaker, "dimension on " + string.Join(",", refs));
                        }
                    }
                }
                catch (Exception ex)
                {
                    var inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                    sm.AddToDB = addToDb;
                    return Abort(doc, sketchFeat, created, Fmt(sb, inner.GetType().Name + ": " + inner.Message));
                }
                finally { sm.AddToDB = addToDb; doc.ClearSelection2(true); }
                bool close = !a.TryGetValue("close", out o) || (o is bool && (bool)o);
                // EditRebuild3 exits the sketch: rebuild only when it is closed anyway (the solver keeps the status live).
                if (close) doc.EditRebuild3();
                var status = (swConstrainedStatus_e)sketch.GetConstrainedStatus();
                if (a.TryGetValue("name", out o)) sketchFeat.Name = (string)o;
                sb.Insert(0, sketchFeat.Name + ": " + status.ToString().Replace("sw", "") + ", " + ents.Count + " entities | " + Axes(app, sketch) + "\n");
                for (int di = 0; di < dimsMade.Count; di++)
                {
                    var dim = dimsMade[di];
                    sb.Append("dim ").Append(dim.FullName).Append(" = ").Append(N(dim.SystemValue / (dim.GetType() == (int)swDimensionParamType_e.swDimensionParamTypeDoubleAngular ? Math.PI / 180 : unitM)));
                    // SOLIDWORKS turns a dimension that would over-define the sketch into a driven (reference) one without saying so
                    if (dim.DrivenState == (int)swDimensionDrivenState_e.swDimensionDriven)
                        sb.Append("  <- driven (reference): the dimension on ").Append(dimsOn[di]).Append(" would have over-defined the sketch, so it does not control it: remove it or a relation it duplicates");
                    sb.Append('\n');
                }
                if (status == swConstrainedStatus_e.swOverConstrained || status == swConstrainedStatus_e.swNoSolution)
                {
                    if (breaker != null) sb.Append("over-defined by: ").Append(breaker).Append(" (the sketch was not over-defined before it: remove or change this one)\n");
                    var rels = (object[])sketch.RelationManager.GetRelations((int)swSketchRelationFilterType_e.swOverDefining);
                    if (rels != null) sb.Append("in conflict: ").Append(string.Join(", ", rels.Cast<SketchRelation>().Select(r => ((swConstraintType_e)r.GetRelationType()).ToString()))).Append('\n');
                }
                if (close) { sm.InsertSketch(true); sb.Append("closed: ").Append(sketchFeat.Name); }
                else sb.Append("still editing ").Append(sketchFeat.Name);
                foreach (var kv in ents) Sw.State["sk." + kv.Key] = kv.Value.Seg ?? kv.Value.Parts;
                return Result.Text(sb.ToString(), status == swConstrainedStatus_e.swOverConstrained || status == swConstrainedStatus_e.swNoSolution);
            }
        }

        static string Fmt(StringBuilder sb, string s) { return sb + s; }

        /// Where the sketch axes point in the model, e.g. "sketch X = model +Y, sketch Y = model +Z".
        static string Axes(SldWorks app, Sketch sketch)
        {
            var inv = (MathTransform)((MathTransform)sketch.ModelToSketchTransform).Inverse();
            var mu = (MathUtility)app.GetMathUtility();
            Func<double[], string> dir = v =>
            {
                var w = (double[])((MathVector)((MathVector)mu.CreateVector(v)).MultiplyTransform(inv)).ArrayData;
                int k = 0; for (int i = 1; i < 3; i++) if (Math.Abs(w[i]) > Math.Abs(w[k])) k = i;
                return Math.Abs(Math.Abs(w[k]) - 1) < 1e-6 ? "model " + (w[k] > 0 ? "+" : "-") + "XYZ"[k]
                     : string.Format(CultureInfo.InvariantCulture, "model ({0:0.###},{1:0.###},{2:0.###})", w[0], w[1], w[2]);
            };
            return "sketch X = " + dir(new[] { 1.0, 0, 0 }) + ", sketch Y = " + dir(new[] { 0, 1.0, 0 });
        }

        /// A failed sw_sketch must not leave a half-made sketch behind: exit and delete the sketch it created.
        static Result Abort(ModelDoc2 doc, Feature sketchFeat, bool created, string msg)
        {
            if (!created) return Result.Fail(msg + " (sketch left open for editing)");
            string name = sketchFeat.Name;
            doc.SketchManager.InsertSketch(true);
            doc.ClearSelection2(true);
            bool deleted = sketchFeat.Select2(false, 0) && doc.Extension.DeleteSelection2((int)swDeleteSelectionOptions_e.swDelete_Absorbed);
            return Result.Fail(msg + (deleted ? " | the new sketch " + name + " was deleted: fix and retry" : " | could not delete the partial sketch " + name));
        }

        /// Remembers what was just added if it is what made the sketch over-defined (the solver status is live while editing).
        static void Breaks(Sketch sk, ref string breaker, string what)
        {
            if (breaker != null) return;
            var st = (swConstrainedStatus_e)sk.GetConstrainedStatus();
            if (st == swConstrainedStatus_e.swOverConstrained || st == swConstrainedStatus_e.swNoSolution) breaker = what;
        }

        /// True when the point references are already one point (e.g. a line's end and the next line's start).
        static bool SamePoint(SldWorks app, Sketch sk, Dictionary<string, Ent> ents, string[] refs)
        {
            var pts = new List<double[]>();
            foreach (var r in refs)
            {
                if (r == "origin")
                {
                    var mu = (MathUtility)app.GetMathUtility();
                    var p = (MathPoint)((MathPoint)mu.CreatePoint(new[] { 0.0, 0, 0 })).MultiplyTransform((MathTransform)sk.ModelToSketchTransform);
                    var d = (double[])p.ArrayData;
                    pts.Add(new[] { d[0], d[1] });
                }
                else
                {
                    var sp = RefObj(ents, r) as SketchPoint;
                    if (sp == null) return false;
                    pts.Add(new[] { sp.X, sp.Y });
                }
            }
            return pts.All(p => Math.Abs(p[0] - pts[0][0]) < 1e-9 && Math.Abs(p[1] - pts[0][1]) < 1e-9);
        }

        static int RelCount(Sketch sk)
        {
            var rels = (object[])sk.RelationManager.GetRelations((int)swSketchRelationFilterType_e.swAll);
            return rels == null ? 0 : rels.Length;
        }

        static double[] Mid(SketchLine l)
        {
            var s = (SketchPoint)l.GetStartPoint2(); var e = (SketchPoint)l.GetEndPoint2();
            return new[] { (s.X + e.X) / 2, (s.Y + e.Y) / 2 };
        }

        /// The four sides of a rectangle as bottom, right, top, left (by the middle of each side, in sketch coordinates).
        static object[] SidesInOrder(object[] sides)
        {
            var ls = sides.Cast<SketchLine>().ToList();
            var r = new object[4];
            Func<Func<SketchLine, double>, bool, SketchLine> pick = (key, max) =>
            {
                var hit = max ? ls.OrderByDescending(key).First() : ls.OrderBy(key).First();
                ls.Remove(hit);
                return hit;
            };
            r[0] = pick(l => Mid(l)[1], false);   // bottom: lowest middle
            r[2] = pick(l => Mid(l)[1], true);    // top
            r[1] = pick(l => Mid(l)[0], true);    // right
            r[3] = ls[0];                         // left
            return r;
        }

        static void Merge(ModelDoc2 doc, SketchPoint a, SketchPoint b)
        {
            doc.ClearSelection2(true);
            a.Select4(false, null);
            b.Select4(true, null);
            doc.SketchAddConstraints("sgMERGEPOINTS");
        }

        static string Rel(string r)
        {
            if (r.StartsWith("sg")) return r;
            switch (r.ToLowerInvariant())
            {
                case "horizontal": return "sgHORIZONTAL2D";
                case "vertical": return "sgVERTICAL2D";
                case "horizontalpoints": return "sgHORIZONTALPOINTS2D";
                case "verticalpoints": return "sgVERTICALPOINTS2D";
                case "coincident": return "sgCOINCIDENT";
                case "merge": return "sgMERGEPOINTS";
                case "tangent": return "sgTANGENT";
                case "equal": return "sgSAMELENGTH";
                case "concentric": return "sgCONCENTRIC";
                case "coradial": return "sgCORADIAL";
                case "parallel": return "sgPARALLEL";
                case "perpendicular": return "sgPERPENDICULAR";
                case "midpoint": return "sgATMIDDLE";
                case "collinear": return "sgCOLINEAR";
                case "symmetric": return "sgSYMMETRIC";
                case "fix": return "sgFIXED";
                case "pierce": return "sgATPIERCE";
            }
            return r;
        }

        /// id | id.start | id.end | id.center | id.N (side of a rect/polygon; rect: 0 bottom, 1 right, 2 top, 3 left) | id.bottom|right|top|left | origin | $saved
        static bool SelectRef(ModelDoc2 doc, Dictionary<string, Ent> ents, string r)
        {
            if (r == "origin") return Sw.SelectOrigin(doc, true, 0);
            if (r.StartsWith("$")) { object v; try { v = Reflect.Resolve(r); } catch { return false; } return Sw.Select(doc, v, true, 0); }
            var o = RefObj(ents, r);
            if (o == null) return Sw.Sel(doc, r, "", true) || Sw.Sel(doc, r, "EXTSKETCHSEGMENT", true) || Sw.Sel(doc, r, "EDGE", true);
            return Sw.Select(doc, o, true, 0);
        }

        static object RefObj(Dictionary<string, Ent> ents, string r)
        {
            var parts = r.Split('.');
            Ent e;
            if (!ents.TryGetValue(parts[0], out e)) return null;
            object seg = e.Seg;
            if (parts.Length == 1) return seg ?? (e.Parts != null && e.Parts.Length > 0 ? e.Parts[0] : null);
            int n = Array.IndexOf(new[] { "bottom", "right", "top", "left" }, parts[1].ToLowerInvariant());
            if (n >= 0 || int.TryParse(parts[1], out n)) return e.Parts != null && n < e.Parts.Length ? e.Parts[n] : null;
            var line = seg as SketchLine; var arc = seg as SketchArc;
            switch (parts[1])
            {
                case "start": return line != null ? line.GetStartPoint2() : arc != null ? arc.GetStartPoint2() : null;
                case "end": return line != null ? line.GetEndPoint2() : arc != null ? arc.GetEndPoint2() : null;
                case "center":
                    if (arc != null) return arc.GetCenterPoint2();
                    if (e.Center != null) return e.Center;
                    if (e.C != null && e.Sk != null)
                        return ((object[])e.Sk.GetSketchPoints2() ?? new object[0]).Cast<SketchPoint>()
                            .OrderBy(q => Math.Abs(q.X - e.C[0]) + Math.Abs(q.Y - e.C[1])).FirstOrDefault(q => Math.Abs(q.X - e.C[0]) + Math.Abs(q.Y - e.C[1]) < 1e-7);
                    return null;
            }
            return null;
        }

        /// Default spot for a dimension between two references: the middle of their anchors, moved off the measured line
        /// (h: 6 mm up, v: 6 mm right) so that several such dimensions do not land on top of each other.
        static double[] Between(Dictionary<string, Ent> ents, string[] refs, string dir)
        {
            var p = refs.Select(r => Anchor(ents, r)).ToArray();
            if (p[0] == null || p[1] == null) return Near(ents, refs[0]);
            double mx = (p[0][0] + p[1][0]) / 2, my = (p[0][1] + p[1][1]) / 2;
            if (dir == "h") return new[] { mx, Math.Max(p[0][1], p[1][1]) + 0.006 };
            if (dir == "v") return new[] { Math.Max(p[0][0], p[1][0]) + 0.006, my };
            return new[] { mx + 0.004, my + 0.004 };
        }

        static double[] Anchor(Dictionary<string, Ent> ents, string r)
        {
            if (r == "origin") return new[] { 0.0, 0.0 };
            var o = RefObj(ents, r);
            var p = o as SketchPoint;
            if (p != null) return new[] { p.X, p.Y };
            if (o is SketchLine) return Mid((SketchLine)o);
            var arc = o as SketchArc;
            if (arc != null) { var c = (SketchPoint)arc.GetCenterPoint2(); return new[] { c.X, c.Y }; }
            return null;
        }

        static double[] Near(Dictionary<string, Ent> ents, string r)
        {
            var o = RefObj(ents, r);
            var p = o as SketchPoint;
            if (p != null) return new[] { p.X + 0.005, p.Y + 0.005 };
            var line = o as SketchLine;
            if (line != null)
            {
                var m = Mid(line);
                // A side of a rectangle / polygon: put the dimension outside the shape, 8 mm away from the side.
                Ent owner;
                if (ents.TryGetValue(r.Split('.')[0], out owner) && owner.Parts != null && owner.Parts.Length > 2)
                {
                    var mids = owner.Parts.OfType<SketchLine>().Select(Mid).ToArray();
                    double cx = mids.Average(q => q[0]), cy = mids.Average(q => q[1]);
                    double dx = m[0] - cx, dy = m[1] - cy, len = Math.Sqrt(dx * dx + dy * dy);
                    if (len > 1e-9) return new[] { m[0] + dx / len * 0.008, m[1] + dy / len * 0.008 };
                }
                return new[] { m[0] + 0.006, m[1] + 0.006 };
            }
            var arc = o as SketchArc;
            if (arc != null) { var c = (SketchPoint)arc.GetCenterPoint2(); var rr = arc.GetRadius(); return new[] { c.X + rr * 1.2, c.Y + rr * 1.2 }; }
            return new[] { 0.01, 0.01 };
        }

        // ------------------------------------------------------------------ sw_tree
        public static Result Tree(bool sub, string filter, int limit)
        {
            var doc = Conn.Doc;
            limit = limit <= 0 ? 200 : limit;
            var cfgName = CfgName(doc);
            var sb = new StringBuilder(doc.GetTitle() + (cfgName == null ? "" : " | config " + cfgName) + "\n");
            int n = 0, errs = 0;
            var f = (Feature)doc.FirstFeature();
            while (f != null)
            {
                Line(sb, f, 0, filter, ref n, ref errs, limit);
                if (sub)
                {
                    var s = (Feature)f.GetFirstSubFeature();
                    while (s != null) { Line(sb, s, 1, filter, ref n, ref errs, limit); s = (Feature)s.GetNextSubFeature(); }
                }
                f = (Feature)f.GetNextFeature();
            }
            if (n > limit) sb.Append("… ").Append(n - limit).Append(" more\n");
            sb.Append(n).Append(" features, ").Append(errs).Append(" with errors/warnings");
            return Result.Text(sb.ToString());
        }

        static readonly HashSet<string> Folders = new HashSet<string> { "HistoryFolder", "SensorFolder", "DetailCabinet", "SelectionSetFolder", "DocsFolder",
            "EqnFolder", "MaterialFolder", "CommentsFolder", "FavoriteFolder", "MateReferenceGroupFolder", "SurfaceBodyFolder", "SolidBodyFolder",
            "BlockFolder", "AnnotationViewFolder", "LiveSectionFolder", "MarkupFolder", "EnvFolder", "InkMarkupFolder", "DisplayStateFolder" };

        static void Line(StringBuilder sb, Feature f, int level, string filter, ref int n, ref int errs, int limit)
        {
            var t = f.GetTypeName2();
            if (level == 0 && Folders.Contains(t)) return;
            if (filter != null && t.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 && f.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) return;
            bool warn; int code = f.GetErrorCode2(out warn);
            if (code != 0) errs++;
            if (++n > limit) return;
            bool supp = false; try { supp = f.IsSuppressed(); } catch { }
            sb.Append(level > 0 ? "  · " : "").Append(f.Name).Append(" [").Append(t).Append(']').Append(supp ? " suppressed" : "")
              .Append(code != 0 ? (warn ? " WARNING " : " ERROR ") + (swFeatureError_e)code : "").Append('\n');
        }

        // ------------------------------------------------------------------ sw_check
        /// A feature pattern whose instances run into each other (8 holes with EqualSpacing and Spacing=45deg, read as the total
        /// angle, end up 6.4 deg apart): the instances sit closer than the seed's size along the line between them, AND the
        /// pattern does not have seed faces x (instances - 1) faces (overlapping cuts split or merge faces). Both, so a pattern
        /// that merely cuts through other features is not reported. Null when fine or not readable.
        internal static string PatternOverlap(Feature f)
        {
            try
            {
                var def = f.GetDefinition();
                var cp = def as CircularPatternFeatureData; var lp = def as LinearPatternFeatureData;
                if (cp == null && lp == null) return null;
                int n = cp != null ? cp.TotalInstances : lp.D1TotalInstances * Math.Max(1, lp.D2TotalInstances);
                int skipped = cp != null ? cp.GetSkippedItemCount() : lp.GetSkippedItemCount();
                var seeds = (cp != null ? cp.PatternFeatureArray : lp.PatternFeatureArray) as object[];
                if (n < 2 || seeds == null || seeds.Length == 0) return null;
                double[] lo = { double.MaxValue, double.MaxValue, double.MaxValue }, hi = { double.MinValue, double.MinValue, double.MinValue };
                int seedFaces = 0;
                foreach (Feature s in seeds.OfType<Feature>())
                    foreach (Face2 fc in ((object[])s.GetFaces() ?? new object[0]).OfType<Face2>())
                    {
                        seedFaces++;
                        var b = fc.GetBox() as double[]; if (b == null) continue;
                        for (int k = 0; k < 3; k++) { lo[k] = Math.Min(lo[k], b[k]); hi[k] = Math.Max(hi[k], b[k + 3]); }
                    }
                if (seedFaces == 0 || lo[0] > hi[0]) return null;
                if (f.GetFaceCount() == seedFaces * (n - 1 - skipped)) return null;
                var c = new[] { (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2 };
                var h = new[] { (hi[0] - lo[0]) / 2, (hi[1] - lo[1]) / 2, (hi[2] - lo[2]) / 2 };
                var pts = new List<double[]>();
                for (int i = 0; i < n; i++)
                {
                    var tr = cp != null ? cp.GetTransform(i) : lp.GetTransform(i);
                    var a = tr == null ? null : tr.ArrayData as double[];
                    if (a == null || a.Length < 12) { if (i == 0) pts.Add(c); continue; }
                    pts.Add(new[] { c[0] * a[0] + c[1] * a[3] + c[2] * a[6] + a[9], c[0] * a[1] + c[1] * a[4] + c[2] * a[7] + a[10], c[0] * a[2] + c[1] * a[5] + c[2] * a[8] + a[11] });
                }
                double worst = double.MaxValue, need = 0;
                for (int i = 0; i < pts.Count; i++)
                    for (int j = i + 1; j < pts.Count; j++)
                    {
                        var u = new[] { pts[j][0] - pts[i][0], pts[j][1] - pts[i][1], pts[j][2] - pts[i][2] };
                        double d = Math.Sqrt(u[0] * u[0] + u[1] * u[1] + u[2] * u[2]);
                        double width = d < 1e-9 ? 2 * Math.Max(h[0], Math.Max(h[1], h[2])) : 2 * (Math.Abs(u[0]) * h[0] + Math.Abs(u[1]) * h[1] + Math.Abs(u[2]) * h[2]) / d;
                        if (d < width * 0.98 && d < worst) { worst = d; need = width; }
                    }
                if (worst == double.MaxValue) return null;
                var sbw = new StringBuilder("warning: ").Append(f.Name).Append(" [").Append(f.GetTypeName2()).Append("] instances overlap: ")
                    .Append(n).Append(" instances, nearest two ").Append((worst * 1000).ToString("0.##", CultureInfo.InvariantCulture))
                    .Append(" mm apart, the seed is ").Append((need * 1000).ToString("0.##", CultureInfo.InvariantCulture)).Append(" mm wide that way");
                if (cp != null)
                    sbw.Append(cp.EqualSpacing
                        ? "; with EqualSpacing, Spacing is the TOTAL angle (" + (cp.Spacing * 180 / Math.PI).ToString("0.##", CultureInfo.InvariantCulture) + " deg now; 360deg for a full circle)"
                        : "; Spacing is the angle between instances (" + (cp.Spacing * 180 / Math.PI).ToString("0.##", CultureInfo.InvariantCulture) + " deg now)");
                return sbw.ToString();
            }
            catch { return null; }
        }

        public static Result Check(bool unfold, bool interference, int limit = 0)
        {
            var doc = Conn.Doc;
            var sb = new StringBuilder();
            int type = doc.GetType();
            // Sketches that SOLIDWORKS generates inside flat patterns (bend lines, bounding box) are never fully defined: skip them.
            var generated = new HashSet<string>();
            foreach (var top in Sw.Features(doc, false).Where(x => x.GetTypeName2() == "FlatPattern"))
            {
                var s = (Feature)top.GetFirstSubFeature();
                while (s != null) { generated.Add(s.Name); s = (Feature)s.GetNextSubFeature(); }
            }
            // sketches a Toolbox master leaves under-defined (recorded by sw_toolbox when it copied the master): not the user's
            var inherited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string masterFile = null;
            if (type == (int)swDocumentTypes_e.swDocPART)
                try
                {
                    var fpm = doc.Extension.get_CustomPropertyManager("");
                    string v, rv; bool wr;
                    fpm.Get6(Toolbox.MasterProperty, false, out v, out rv, out wr, out wr);
                    masterFile = string.IsNullOrEmpty(v) ? null : v;
                    fpm.Get6(Toolbox.MasterSketchesProperty, false, out v, out rv, out wr, out wr);
                    if (!string.IsNullOrEmpty(v)) foreach (var n in v.Split(';')) inherited.Add(n.Trim());
                }
                catch { }
            var fromMaster = new List<string>();
            foreach (var f in Sw.Features(doc).Where(x => !generated.Contains(x.Name)))
            {
                bool warn; int code = f.GetErrorCode2(out warn);
                if (code != 0) sb.Append(warn ? "warning: " : "ERROR: ").Append(f.Name).Append(" [").Append(f.GetTypeName2()).Append("] ").Append((swFeatureError_e)code).Append('\n');
                var t = f.GetTypeName2();
                if (t == "CirPattern" || t == "LPattern") { var ov = PatternOverlap(f); if (ov != null) sb.Append(ov).Append('\n'); }
                if ((t == "ProfileFeature" || t == "3DProfileFeature") && type != (int)swDocumentTypes_e.swDocDRAWING)
                {
                    var sk = f.GetSpecificFeature2() as Sketch;
                    if (sk == null) continue;
                    var st = (swConstrainedStatus_e)sk.GetConstrainedStatus();
                    if (st == swConstrainedStatus_e.swFullyConstrained) continue;
                    if (st == swConstrainedStatus_e.swUnderConstrained && inherited.Contains(f.Name)) { fromMaster.Add(f.Name); continue; }
                    sb.Append(st == swConstrainedStatus_e.swUnderConstrained ? "under-defined sketch: " : "SKETCH " + st.ToString().Replace("sw", "") + ": ").Append(f.Name);
                    if (st == swConstrainedStatus_e.swOverConstrained)
                    {
                        var rels = (object[])sk.RelationManager.GetRelations((int)swSketchRelationFilterType_e.swOverDefining);
                        if (rels != null) sb.Append(" (").Append(string.Join(", ", rels.Cast<SketchRelation>().Select(r => ((swConstraintType_e)r.GetRelationType()).ToString().Replace("swConstraintType_", "")))).Append(")");
                    }
                    sb.Append('\n');
                }
            }
            if (unfold && type == (int)swDocumentTypes_e.swDocPART)
                foreach (var fp in Sw.Features(doc, false).Where(x => x.GetTypeName2() == "FlatPattern").ToList())
                {
                    bool was = fp.IsSuppressed();
                    fp.SetSuppression2((int)swFeatureSuppressionAction_e.swUnSuppressFeature, (int)swInConfigurationOpts_e.swThisConfiguration, null);
                    doc.ForceRebuild3(false);
                    bool w; int err = fp.GetErrorCode2(out w);
                    sb.Append(err == 0 ? "unfolds: " : "DOES NOT UNFOLD: ").Append(fp.Name).Append(err == 0 ? "" : " " + (swFeatureError_e)err).Append('\n');
                    if (was) fp.SetSuppression2((int)swFeatureSuppressionAction_e.swSuppressFeature, (int)swInConfigurationOpts_e.swThisConfiguration, null);
                    doc.ForceRebuild3(false);
                }
            if (type == (int)swDocumentTypes_e.swDocASSEMBLY)
            {
                var asm = (AssemblyDoc)doc;
                var comps = (object[])asm.GetComponents(true) ?? new object[0];
                int under = 0, fixedN = 0;
                foreach (Component2 c in comps)
                {
                    if (c.IsSuppressed()) continue;
                    if (c.IsFixed()) { fixedN++; continue; }
                    if (c.GetConstrainedStatus() == (int)swConstrainedStatus_e.swUnderConstrained) under++;
                }
                sb.Append("components: ").Append(comps.Length).Append(", fixed ").Append(fixedN).Append(", under-defined ").Append(under).Append('\n');
                if (fixedN == 0 && comps.Length > 0) sb.Append("no fixed component: fix the base part\n");
                if (interference)
                {
                    var idm = asm.InterferenceDetectionManager;
                    idm.TreatCoincidenceAsInterference = false;
                    // Fasteners (Toolbox bolts, nuts…): the nut's hole is modelled at the tap-drill size, so a nut on a bolt always
                    // "interferes" along the thread. SOLIDWORKS flags these as fastener interferences: report them apart.
                    idm.CreateFastenersFolder = true;
                    var all = ((object[])idm.GetInterferences() ?? new object[0]).Cast<IInterference>().ToList();
                    Func<IEnumerable<IInterference>, List<Tuple<string, double, int>>> group = list => list
                        .Select(i => new { Key = string.Join(" × ", ((object[])i.Components).Cast<Component2>().Select(c => c.Name2).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)), Vol = i.Volume * 1e9 })
                        .GroupBy(x => x.Key).Select(g => Tuple.Create(g.Key, g.Sum(x => x.Vol), g.Count()))
                        .OrderByDescending(x => x.Item2).ToList();
                    // One line per pair of components (largest volume first): a bolt through a plate is one problem, not six.
                    var pairs = group(all.Where(i => !i.IsFastener));
                    var fasteners = group(all.Where(i => i.IsFastener));
                    int k = all.Count(i => !i.IsFastener);
                    int max = limit <= 0 ? 20 : limit;
                    if (k == 0) sb.Append("no interferences\n");
                    else
                    {
                        sb.Append(k).Append(" INTERFERENCE(S) between ").Append(pairs.Count).Append(" pair(s) of components\n");
                        foreach (var p in pairs.Take(max))
                            sb.Append("  ").Append(p.Item1).Append(" vol ").Append(N(p.Item2)).Append(" mm³").Append(p.Item3 > 1 ? " (" + p.Item3 + " regions)" : "").Append('\n');
                        if (pairs.Count > max) sb.Append("  … ").Append(pairs.Count - max).Append(" more pair(s) (raise limit)\n");
                    }
                    if (fasteners.Count > 0)
                    {
                        sb.Append("fastener interferences (thread overlap of mated fasteners, expected): ").Append(fasteners.Count).Append(" pair(s)\n");
                        foreach (var p in fasteners.Take(max))
                            sb.Append("  ").Append(p.Item1).Append(" vol ").Append(N(p.Item2)).Append(" mm³\n");
                        if (fasteners.Count > max) sb.Append("  … ").Append(fasteners.Count - max).Append(" more\n");
                    }
                    idm.Done();
                }
            }
            if (type == (int)swDocumentTypes_e.swDocDRAWING)
            {
                // Every sheet, not only the active one: GetViews gives, per sheet, the sheet view followed by its views.
                int views = 0;
                foreach (object[] sheet in (object[])((DrawingDoc)doc).GetViews() ?? new object[0])
                {
                    if (sheet == null || sheet.Length == 0) continue;
                    string sheetName = ((View)sheet[0]).Name;
                    int dangling = 0;
                    foreach (View v in sheet)
                    {
                        if (v != sheet[0]) views++;
                        var anns = (object[])v.GetAnnotations();
                        if (anns != null) dangling += anns.Cast<Annotation>().Count(x => x.IsDangling());
                    }
                    if (dangling > 0) sb.Append(dangling).Append(" DANGLING annotation(s) on sheet ").Append(sheetName).Append('\n');
                    try { sb.Append(Drawings.HiddenDimsReport((DrawingDoc)doc, sheet.Skip(1).Cast<View>())); }
                    catch (Exception e) { sb.Append("hidden-face check skipped on sheet " + sheetName + ": " + e.Message + "\n"); }
                    try { sb.Append(Drawings.DatumReport((DrawingDoc)doc, sheet.Skip(1).Cast<View>())); }
                    catch (Exception e) { sb.Append("datum check skipped on sheet " + sheetName + ": " + e.Message + "\n"); }
                }
                if (views == 0) sb.Append("drawing has no model views\n");
            }
            string dxInfo = type == (int)swDocumentTypes_e.swDocPART ? CheckDimXpert(doc, sb) : null;
            int ww = doc.Extension.GetWhatsWrongCount();
            if (ww > 0 && sb.Length == 0) sb.Append("What's Wrong lists ").Append(ww).Append(" item(s)\n");
            if (fromMaster.Count > 0)
            {
                string line = "not counted: under-defined sketch(es) " + string.Join(", ", fromMaster) + " come from the Toolbox master " + masterFile + " (not modelled here)";
                if (sb.Length == 0) return Result.Text("OK: no problems found\n" + line + (dxInfo == null ? "" : "\n" + dxInfo));
                sb.Append(line).Append('\n');
            }
            return Result.Text(sb.Length == 0 ? "OK: no problems found" + (dxInfo == null ? "" : " (" + dxInfo + ")") : sb.ToString().TrimEnd() + (dxInfo == null ? "" : "\n" + dxInfo));
        }

        internal static string CfgName(ModelDoc2 doc)
        {
            var c = doc.GetActiveConfiguration() as Configuration;   // drawings have none
            return c == null ? null : c.Name;
        }

        /// DimXpert problems that the FeatureManager does not show: annotations that lost their feature or dangle,
        /// features that carry nothing, and features defined twice on the same faces (a repeated auto scheme).
        /// Returns a summary, or null without DimXpert.
        internal static string CheckDimXpert(ModelDoc2 doc, StringBuilder sb)
        {
            try
            {
                var cfg = CfgName(doc);
                var mgr = cfg == null ? null : doc.Extension.get_DimXpertManager(cfg, false);
                if (mgr == null) return null;
                var dxp = mgr.DimXpertPart as SolidWorks.Interop.swdimxpert.DimXpertPart;
                if (dxp == null) return null;
                var anns = (object[])dxp.GetAnnotations() ?? new object[0];
                var feats = (object[])dxp.GetFeatures() ?? new object[0];
                if (anns.Length == 0 && feats.Length == 0) return null;
                var unlinked = new List<string>();
                foreach (SolidWorks.Interop.swdimxpert.DimXpertAnnotation a in anns) if (a.Feature == null) unlinked.Add(a.Name);
                if (unlinked.Count > 0) sb.Append("DimXpert: ").Append(unlinked.Count).Append(" annotation(s) without a feature (dangling, red arrow in the DimXpert tree): ").Append(string.Join(", ", unlinked.Take(10))).Append('\n');
                int dangling = ((object[])doc.Extension.GetAnnotations() ?? new object[0]).Cast<Annotation>().Count(x => x.IsDangling());
                if (dangling > 0) sb.Append(dangling).Append(" DANGLING model annotation(s) (a frame lost its datum or feature: fix or delete it)\n");
                // GetAppliedFeatures gives the feature a member belongs to (hole → pattern): members are covered by it.
                var bare = new List<string>();
                var byFaces = new Dictionary<string, List<string>>();
                foreach (SolidWorks.Interop.swdimxpert.DimXpertFeature ft in feats)
                {
                    string name = ft.Name;
                    if (ft.GetAppliedAnnotationCount() == 0 && ft.GetAppliedFeatureCount() == 0) bare.Add(name);
                    var faces = ((object[])ft.GetFaces() ?? new object[0]).Cast<Face2>()
                        .Select(fc => { var b = (double[])fc.GetBox(); return string.Join(",", b.Select(x => Math.Round(x * 1e5))) + "/" + Math.Round(fc.GetArea() * 1e8); })
                        .OrderBy(x => x).ToArray();
                    if (faces.Length == 0) continue;
                    var key = (int)ft.Type + "|" + string.Join(";", faces);
                    List<string> l;
                    if (!byFaces.TryGetValue(key, out l)) byFaces[key] = l = new List<string>();
                    l.Add(name);
                }
                foreach (var d in byFaces.Values.Where(x => x.Count > 1))
                    sb.Append("DimXpert: duplicated feature on the same faces: ").Append(string.Join(" = ", d)).Append(" (auto scheme run twice?)\n");
                if (bare.Count > 0) sb.Append("DimXpert: ").Append(bare.Count).Append(" feature(s) with no annotation: ").Append(string.Join(", ", bare.Take(10))).Append('\n');
                return "DimXpert: " + anns.Length + " annotation(s) on " + feats.Length + " feature(s) checked";
            }
            catch (Exception e) { return "DimXpert not checked: " + e.Message; }
        }

        // ------------------------------------------------------------------ sw_measure
        public static Result Measure(bool bodies)
        {
            var doc = Conn.Doc;
            var sb = new StringBuilder();
            int type = doc.GetType();
            double um; string u = Sw.DocUnit(doc, out um);
            var cfgs = (string[])doc.GetConfigurationNames() ?? new string[0];
            var cfgName = CfgName(doc);
            sb.Append(doc.GetTitle());
            if (cfgName != null) sb.Append(" | config ").Append(cfgName).Append(cfgs.Length > 1 ? " (of " + string.Join(", ", cfgs) + ")" : "");
            else if (type == (int)swDocumentTypes_e.swDocDRAWING)
            {
                var sheets = (string[])((DrawingDoc)doc).GetSheetNames() ?? new string[0];
                sb.Append(" | drawing, ").Append(sheets.Length).Append(" sheet(s): ").Append(string.Join(", ", sheets));
            }
            sb.Append('\n');
            if (type != (int)swDocumentTypes_e.swDocDRAWING)
            {
                var mp = (MassProperty)doc.Extension.CreateMassProperty();
                if (mp != null) sb.Append("mass ").Append(N(mp.Mass)).Append(" kg | volume ").Append(N(mp.Volume * 1e9)).Append(" mm³ | area ").Append(N(mp.SurfaceArea * 1e6)).Append(" mm²\n");
                var b = Sw.BoxMm(doc);
                sb.Append("box ").Append(N(b[0])).Append(" × ").Append(N(b[1])).Append(" × ").Append(N(b[2])).Append(" mm");
                if (u != "mm") sb.Append(" = ").Append(N(b[0] / 1000 / um)).Append(" × ").Append(N(b[1] / 1000 / um)).Append(" × ").Append(N(b[2] / 1000 / um)).Append(' ').Append(u);
                sb.Append("  (X ").Append(N(b[3])).Append("..").Append(N(b[6])).Append(" Y ").Append(N(b[4])).Append("..").Append(N(b[7])).Append(" Z ").Append(N(b[5])).Append("..").Append(N(b[8])).Append(")\n");
                { string or = null; try { or = Sw.Orientation(doc); } catch { } if (or != null) sb.Append(or).Append('\n'); }
            }
            if (type == (int)swDocumentTypes_e.swDocPART)
            {
                string db; string mat = ((PartDoc)doc).GetMaterialPropertyName2("", out db);
                var bs = Sw.Bodies(doc);
                sb.Append("material ").Append(string.IsNullOrEmpty(mat) ? "(none)" : mat).Append(" | solid bodies ").Append(bs.Length).Append('\n');
                if (bodies)
                    foreach (var b in bs)
                    {
                        var c = (double[])b.GetBodyBox();
                        sb.Append("  ").Append(b.Name).Append(": ").Append(N((c[3] - c[0]) * 1000)).Append(" × ").Append(N((c[4] - c[1]) * 1000)).Append(" × ").Append(N((c[5] - c[2]) * 1000)).Append(" mm\n");
                    }
            }
            foreach (var cfg in cfgName == null ? new[] { "" } : new[] { "", cfgName })
            {
                var cpm = doc.Extension.get_CustomPropertyManager(cfg);
                var names = (string[])cpm.GetNames();
                if (names == null || names.Length == 0) continue;
                sb.Append(cfg == "" ? "properties: " : "config properties: ");
                sb.Append(string.Join(" | ", names.Select(n => { string v, r; bool res, link; cpm.Get6(n, false, out v, out r, out res, out link); return n + "=" + (r != v && !string.IsNullOrEmpty(r) ? r : v); }))).Append('\n');
            }
            return Result.Text(sb.ToString().TrimEnd());
        }

        // ------------------------------------------------------------------ sw_view
        static readonly Dictionary<string, int> ViewIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) {
            { "front", 1 }, { "back", 2 }, { "left", 3 }, { "right", 4 }, { "top", 5 }, { "bottom", 6 }, { "iso", 7 }, { "isometric", 7 },
            { "trimetric", 8 }, { "dimetric", 9 }, { "normal", 10 } };

        public static Result View(string view, int width, string path, bool clean, double[] region = null)
        {
            var doc = Conn.Doc;
            width = width <= 0 ? 800 : Math.Min(width, 1600);
            view = string.IsNullOrEmpty(view) ? "iso" : view;
            bool drawing = doc.GetType() == (int)swDocumentTypes_e.swDocDRAWING;
            var ext = doc.Extension;
            int none = (int)swUserPreferenceOption_e.swDetailingNoOptionSpecified;
            int[] toggles = { (int)swUserPreferenceToggle_e.swDisplaySketches, (int)swUserPreferenceToggle_e.swDisplayPlanes,
                              (int)swUserPreferenceToggle_e.swDisplayOrigins, (int)swUserPreferenceToggle_e.swDisplayAxes };
            var before = toggles.Select(t => ext.GetUserPreferenceToggle(t, none)).ToArray();
            Bitmap final;
            try
            {
                if (clean && !drawing) foreach (var t in toggles) ext.SetUserPreferenceToggle(t, none, false);
                doc.ClearSelection2(true);
                // SaveBMP renders off screen: windows over SOLIDWORKS (the progress window) never show in it, so nothing is hidden
                if (view == "grid" && !drawing)
                {
                    // Fixed 2x2 cells, each view scaled to fit its cell (views have very different aspect ratios)
                    var names = new[] { "iso", "front", "top", "right" };
                    var shots = names.Select(v => Shot(doc, v, 1600)).ToArray();
                    if (shots.Any(x => x == null)) final = null;
                    else
                    {
                        int cw = width / 2, ch = width * 3 / 8;
                        final = new Bitmap(cw * 2, ch * 2);
                        using (var g = Graphics.FromImage(final))
                        {
                            g.Clear(Color.White);
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            for (int i = 0; i < 4; i++)
                            {
                                double k = Math.Min((double)(cw - 8) / shots[i].Width, (double)(ch - 18) / shots[i].Height);
                                int sw = (int)(shots[i].Width * k), sh = (int)(shots[i].Height * k);
                                g.DrawImage(shots[i], (i % 2) * cw + (cw - sw) / 2, (i / 2) * ch + 14 + (ch - 14 - sh) / 2, sw, sh);
                                g.DrawString(names[i], SystemFonts.DefaultFont, Brushes.DimGray, (i % 2) * cw + 3, (i / 2) * ch + 1);
                                g.DrawRectangle(Pens.Gainsboro, (i % 2) * cw, (i / 2) * ch, cw - 1, ch - 1);
                            }
                        }
                    }
                    foreach (var x in shots) if (x != null) x.Dispose();
                }
                else final = Shot(doc, drawing ? "current" : view, width, drawing ? region : null);
            }
            finally
            {
                if (clean && !drawing) for (int i = 0; i < toggles.Length; i++) ext.SetUserPreferenceToggle(toggles[i], none, before[i]);
                doc.GraphicsRedraw2();
            }
            if (final == null) return Result.Fail("SaveBMP failed (is the SOLIDWORKS window minimized?).");
            string target;
            if (!string.IsNullOrEmpty(path))
            {
                target = Config.Resolve(path);
                var err = Config.CheckWritable(target);
                if (err != null) return Result.Fail(err);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
            }
            else target = Path.Combine(Config.TempDir, "view_" + DateTime.Now.ToString("HHmmss_fff") + ".png");
            final.Save(target, ImageFormat.Png);
            final.Dispose();
            var r = Result.Text(doc.GetTitle() + " — " + (drawing ? (region != null ? "sheet region" : "sheet") : view) + (string.IsNullOrEmpty(path) ? "" : " → " + target));
            r.Images.Add(target);
            return r;
        }

        static Bitmap Shot(ModelDoc2 doc, string view, int width, double[] region = null)
        {
            int id;
            if (view != "current")
            {
                if (ViewIds.TryGetValue(view, out id)) doc.ShowNamedView2("", id); else doc.ShowNamedView2(view, -1);
            }
            // Drawings: zoom to a sheet region (mm) to read details; otherwise fit everything.
            if (region != null && region.Length == 4) doc.ViewZoomTo2(region[0] / 1000, region[1] / 1000, 0, region[2] / 1000, region[3] / 1000, 0);
            else doc.ViewZoomtofit2();
            doc.GraphicsRedraw2();
            var bmp = Path.Combine(Config.TempDir, "shot_" + Guid.NewGuid().ToString("N") + ".bmp");
            // Rendered at a fixed width with the window's proportions (same framing as on screen): the picture no longer
            // depends on the window's size in pixels or on the Windows display scale (both changed the visual regression's
            // pictures after a restart). Falls back to the window size when the view does not tell its size.
            int rw = 0, rh = 0;
            try
            {
                var mv = doc.ActiveView as ModelView;
                if (mv != null && mv.FrameWidth > 50 && mv.FrameHeight > 50) { rw = 2400; rh = (int)Math.Round(2400.0 * mv.FrameHeight / mv.FrameWidth); }
            }
            catch { }
            if (!doc.SaveBMP(bmp, rw, rh) && (rw == 0 || !doc.SaveBMP(bmp, 0, 0))) return null;
            Bitmap result;
            using (var img = new Bitmap(bmp))
            {
                var crop = Crop(img);
                double k = Math.Min(1.0, (double)width / crop.Width);
                result = new Bitmap(Math.Max(1, (int)(crop.Width * k)), Math.Max(1, (int)(crop.Height * k)));
                using (var g = Graphics.FromImage(result))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(img, new Rectangle(0, 0, result.Width, result.Height), crop, GraphicsUnit.Pixel);
                }
            }
            try { File.Delete(bmp); } catch { }
            return result;
        }

        /// Trims the uniform background around the model (sampled at the corners), keeping a small margin.
        static Rectangle Crop(Bitmap img)
        {
            int w = img.Width, h = img.Height;
            var data = img.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new int[w * h];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
            img.UnlockBits(data);
            // SOLIDWORKS backgrounds are gradients/images, so detect the model instead: dark edge lines or saturated colors.
            Func<int, bool> model = c =>
            {
                int r = (c >> 16) & 255, g = (c >> 8) & 255, bl = c & 255;
                int mx = Math.Max(r, Math.Max(g, bl)), mn = Math.Min(r, Math.Min(g, bl));
                return (r * 299 + g * 587 + bl * 114) / 1000 < 110 || mx - mn > 60;
            };
            int x0 = w, y0 = h, x1 = -1, y1 = -1;
            for (int y = 0; y < h; y += 2)
                for (int x = 0; x < w; x += 2)
                    if (model(px[y * w + x])) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            if (x1 < 0) return new Rectangle(0, 0, w, h);
            int m = 12;
            x0 = Math.Max(0, x0 - m); y0 = Math.Max(0, y0 - m); x1 = Math.Min(w - 1, x1 + m); y1 = Math.Min(h - 1, y1 + m);
            return new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }

        // ------------------------------------------------------------------ sw_selection
        public static Result Selection()
        {
            var doc = Conn.Doc;
            var sm = (SelectionMgr)doc.SelectionManager;
            int n = sm.GetSelectedObjectCount2(-1);
            if (n == 0) return Result.Text("Nothing selected. Ask the user to select in SOLIDWORKS, then call again.");
            var sb = new StringBuilder(n + " selected\n");
            for (int i = 1; i <= n; i++)
            {
                var o = sm.GetSelectedObject6(i, -1);
                var type = (swSelectType_e)sm.GetSelectedObjectType3(i, -1);
                int mark = sm.GetSelectedObjectMark(i);
                string name, objType; int t;
                bool hasId = sm.GetSelectByIdSpecification(o, out name, out objType, out t);
                var pt = sm.GetSelectionPoint2(i, -1) as double[];
                Sw.State["sel" + i] = o;
                sb.Append('$').Append("sel").Append(i).Append(' ').Append(type.ToString().Replace("swSel", "")).Append(mark != 0 ? " mark " + mark : "");
                if (hasId && !string.IsNullOrEmpty(name)) sb.Append(" | SelectByID2(\"").Append(name).Append("\", \"").Append(objType).Append("\")");
                if (pt != null && (pt[0] != 0 || pt[1] != 0 || pt[2] != 0)) sb.Append(" | at ").Append(N(pt[0] * 1000)).Append(", ").Append(N(pt[1] * 1000)).Append(", ").Append(N(pt[2] * 1000)).Append(" mm");
                try
                {
                    var face = o as Face2;
                    if (face != null)
                    {
                        sb.Append(" | area ").Append(N(face.GetArea() * 1e6)).Append(" mm²");
                        var surf = (Surface)face.GetSurface();
                        sb.Append(surf.IsPlane() ? " plane" : surf.IsCylinder() ? " cylinder r=" + N(((double[])surf.CylinderParams)[6] * 1000) : surf.IsCone() ? " cone" : surf.IsSphere() ? " sphere" : " surface");
                        if (surf.IsPlane()) { var nn = (double[])face.Normal; sb.Append(" normal (").Append(N(nn[0])).Append(", ").Append(N(nn[1])).Append(", ").Append(N(nn[2])).Append(")"); }
                    }
                    var edge = o as Edge;
                    if (edge != null)
                    {
                        var c = (Curve)edge.GetCurve();
                        var p = (CurveParamData)edge.GetCurveParams3();
                        sb.Append(c.IsLine() ? " line" : c.IsCircle() ? " circle r=" + N(((double[])c.CircleParams)[6] * 1000) : " curve")
                          .Append(" length ").Append(N(c.GetLength3(p.UMinValue, p.UMaxValue) * 1000)).Append(" mm");
                    }
                    var comp = o as Component2;
                    if (comp != null) sb.Append(" | component ").Append(comp.Name2).Append(" ").Append(comp.GetPathName());
                    var f = o as Feature;
                    if (f != null) sb.Append(" | feature ").Append(f.Name).Append(" [").Append(f.GetTypeName2()).Append("]");
                }
                catch { }
                sb.Append('\n');
            }
            sb.Append("(use $selN in sw_call / sw_inspect / selections)");
            return Result.Text(sb.ToString());
        }

        // ------------------------------------------------------------------ sw_journal
        static long journalMark = -1;
        static readonly string[] JournalNoise = { "RotateAboutCenter", "myModelView", "ActiveView", "RollBy", "TranslateBy", "ZoomByFactor", "ViewZoom", "GraphicsRedraw", "Set swModelView", "Dim swModelView", "' Roll View", "' Zoom", "' Rotate", "' Pan" };

        static string MarkFile { get { return Path.Combine(Config.DataDir, "journal.mark"); } }

        /// file: read a recorded macro instead (.swb text VBA, or VSTA .vb/.cs) — Tools > Macro > Record, then save as .swb.
        public static Result Journal(int lines, bool mark, bool sinceMark, bool raw, string macro)
        {
            string file;
            if (!string.IsNullOrEmpty(macro))
            {
                file = Config.Resolve(macro);
                if (!File.Exists(file)) return Result.Fail("No such macro file: " + file);
                if (file.EndsWith(".swp", StringComparison.OrdinalIgnoreCase)) return Result.Fail(".swp is binary VBA: re-save the recording as .swb (text) in the macro dialog.");
            }
            else
            {
                var root = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "SOLIDWORKS");
                file = Directory.Exists(root) ? Directory.GetFiles(root, "swxJRNL.swj", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTime).FirstOrDefault() : null;
                if (file == null) return Result.Fail("Journal (swxJRNL.swj) not found under " + root);
            }
            if (journalMark < 0 && File.Exists(MarkFile)) long.TryParse(File.ReadAllText(MarkFile), out journalMark);
            string text;
            long len;
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                len = fs.Length;
                long from = string.IsNullOrEmpty(macro) && sinceMark && journalMark >= 0 && journalMark <= len ? journalMark : 0;
                fs.Seek(from, SeekOrigin.Begin);
                using (var r = new StreamReader(fs, Encoding.Default)) text = r.ReadToEnd();
            }
            if (mark)
            {
                journalMark = len;
                File.WriteAllText(MarkFile, len.ToString(CultureInfo.InvariantCulture));
                return Result.Text("Journal marked at " + len + " bytes. Ask the user to do the action, then call sw_journal since_mark=true.");
            }
            var all = text.Replace("\r", "").Split('\n').Where(l => raw || (l.Trim().Length > 0 && !JournalNoise.Any(x => l.Contains(x)))).ToList();
            lines = lines <= 0 ? 60 : lines;
            var tail = all.Skip(Math.Max(0, all.Count - lines)).ToList();
            return Result.Text(Path.GetFileName(file) + " (" + File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm") + "; VBA API calls; view noise removed)\n" +
                (tail.Count == 0 ? "(nothing new. SOLIDWORKS writes the journal in blocks; if it stays empty, ask the user to record a macro " +
                 "(Tools > Macro > Record), save it as .swb and pass it as macro=)" : string.Join("\n", tail)));
        }

        // ------------------------------------------------------------------ sw_learn
        public static Result Learn(string name, string title, string body, string tags)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(body)) return Result.Fail("Give name (kebab-case) and body (markdown: purpose, tested code, traps, source).");
            name = new string(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
            string rev = "?";
            try { rev = Conn.App.RevisionNumber(); } catch { }
            var file = Path.Combine(Config.UserRecipesDir, name + ".md");
            var md = "# " + (string.IsNullOrEmpty(title) ? name : title) + "\n" +
                     "Status: verified on SOLIDWORKS " + rev + " (" + DateTime.Now.ToString("yyyy-MM-dd") + ")" + (string.IsNullOrEmpty(tags) ? "" : " | tags: " + tags) + "\n\n" + body.Trim() + "\n";
            bool existed = File.Exists(file);
            File.WriteAllText(file, md, new UTF8Encoding(false));
            return Result.Text((existed ? "Updated" : "Saved") + " recipe/" + name + " → " + file + " (found by sw_docs_search scope=recipe)");
        }

        // ------------------------------------------------------------------ sw_file
        public static Result File_(string action, string path, bool readOnly, bool copy, bool all, string kind, string units, bool discard = false, SaveOpts so = null)
        {
            var app = Conn.App;
            switch ((action ?? "").ToLowerInvariant())
            {
                case "new":
                    var d = Sw.New(app, kind ?? "part", units);
                    if (d != null) Conn.SetCurrent(d);
                    if (d == null) return Result.Fail("NewDocument failed (check the default template in Tools > Options > Default Templates).");
                    {
                        int us = d.Extension.GetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swUnitSystem, 0);
                        string un = us == (int)swUnitSystem_e.swUnitSystem_MMGS ? "MMGS" : us == (int)swUnitSystem_e.swUnitSystem_IPS ? "IPS"
                                  : us == (int)swUnitSystem_e.swUnitSystem_MKS ? "MKS" : us == (int)swUnitSystem_e.swUnitSystem_CGS ? "CGS" : "custom";
                        string note = units == null && un != "MMGS"
                            ? "\nNOTE: the template is " + un + ", not MMGS (mm). Confirm with the user that this is intended, or create it again with units=mm; do not change it silently."
                            : "";
                        return Result.Text("new " + (kind ?? "part") + ": " + d.GetTitle() + " (units " + un + ")" + note);
                    }
                case "open": return Open(app, Config.Resolve(path), readOnly);
                case "info": return Info(app, Config.Resolve(path));
                case "save": return Save(path, copy, so);
                case "close":
                    {
                        // a document loaded only as an assembly's reference (no window) or read-only is flagged modified by a
                        // rebuild alone: closing it loses nothing of the user's. One with a window and unsaved changes, or never
                        // saved, does: it closes only with discard:true.
                        var open = ((object[])app.GetDocuments() ?? new object[0]).Cast<ModelDoc2>().ToList();
                        List<ModelDoc2> docs;
                        if (all) docs = open;
                        else if (!string.IsNullOrEmpty(path))
                        {   // path names the document to close (before, it was ignored and the active one was closed)
                            var target = FindDoc(open, path);
                            if (target == null) return Result.Fail("No open document matches '" + path + "'. Open: " + string.Join(", ", open.Select(x => x.GetTitle())));
                            docs = new List<ModelDoc2> { target };
                        }
                        else docs = new List<ModelDoc2> { Conn.Doc };
                        if (docs.Count == 0 || docs[0] == null) return Result.Text("no document open");
                        Func<ModelDoc2, bool> rebuiltOnly = x => x.IsOpenedReadOnly() || (!x.Visible && !string.IsNullOrEmpty(x.GetPathName()));
                        var changed = docs.Where(x => (x.GetSaveFlag() || string.IsNullOrEmpty(x.GetPathName())) && !rebuiltOnly(x)).Select(x => x.GetTitle()).ToList();
                        var rebuilt = docs.Where(x => x.GetSaveFlag() && rebuiltOnly(x)).Select(x => x.GetTitle()).ToList();
                        if (changed.Count > 0 && !discard)
                            return Result.Fail("NOT closed: unsaved changes (or never saved) in " + string.Join(", ", changed)
                                + ". Save them (sw_file save) or close with discard:true to lose them.");
                        string title0 = docs[0].GetTitle();
                        string path0 = docs[0].GetPathName();
                        if (all) app.CloseAllDocuments(true);
                        else
                        {
                            app.CloseDoc(string.IsNullOrEmpty(path0) ? title0 : path0);
                            var still = ((object[])app.GetDocuments() ?? new object[0]).Cast<ModelDoc2>()
                                .Any(x => string.IsNullOrEmpty(path0) ? x.GetTitle() == title0 : string.Equals(x.GetPathName(), path0, StringComparison.OrdinalIgnoreCase));
                            if (still) app.CloseDoc(title0);
                        }
                        return Result.Text("closed " + (all ? "all documents" : title0)
                            + (changed.Count > 0 ? "; changes discarded (discard:true) in: " + string.Join(", ", changed) : "")
                            + (rebuilt.Count > 0 ? "; only rebuilt, not saved (references or read-only): " + string.Join(", ", rebuilt) : "")
                            + (changed.Count == 0 && rebuilt.Count == 0 ? " (nothing unsaved)" : ""));
                    }
                case "activate": return Activate(app, path);
            }
            return Result.Fail("action must be new, open, save, close or activate");
        }

        /// Makes an open document the target of the tools: by title, full path or file name. A document loaded only as a
        /// reference of an assembly has no window: it gets one (OpenDoc6) before being brought to the front.
        /// An open document by full path, file name (with extension: a part and its drawing share the title) or title.
        static ModelDoc2 FindDoc(List<ModelDoc2> docs, string key)
        {
            string k = key.Trim();
            Func<ModelDoc2, bool> byTitle = x => string.Equals(x.GetTitle(), k, StringComparison.OrdinalIgnoreCase) ||
                                                 string.Equals(Path.GetFileNameWithoutExtension(x.GetTitle()), Path.GetFileNameWithoutExtension(k), StringComparison.OrdinalIgnoreCase) && Path.GetExtension(k).Length == 0;
            string full = null;
            try { full = Config.Resolve(k); } catch { }
            return docs.FirstOrDefault(x => full != null && string.Equals(x.GetPathName(), full, StringComparison.OrdinalIgnoreCase))
                ?? docs.FirstOrDefault(x => string.Equals(Path.GetFileName(x.GetPathName()), Path.GetFileName(k), StringComparison.OrdinalIgnoreCase))
                ?? docs.FirstOrDefault(byTitle);
        }

        static Result Activate(SldWorks app, string key)
        {
            if (string.IsNullOrEmpty(key)) return Result.Fail("Give path: the title, full path or file name of an open document.");
            var docs = ((object[])app.GetDocuments() ?? new object[0]).Cast<ModelDoc2>().ToList();
            var doc = FindDoc(docs, key);
            if (doc == null) return Result.Fail("No open document matches '" + key + "'. Open: " + string.Join(", ", docs.Select(x => x.GetTitle())));
            string note = "";
            if (!doc.Visible && !string.IsNullOrEmpty(doc.GetPathName()))
            {
                int oe = 0, ow = 0;
                var opened = app.OpenDoc6(doc.GetPathName(), doc.GetType(), (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref oe, ref ow);
                if (opened != null) { doc = opened; note = " (it was loaded only as a reference: opened in its own window)"; }
            }
            if (doc.IsOpenedReadOnly()) note += " [read-only]";
            else if (docs.Any(x => x.IsOpenedReadOnly()))
                note += " | writable, although an open document is read-only (a reference of a read-only assembly is not): do not save it unless intended";
            int e = 0;
            app.ActivateDoc3(doc.GetTitle(), false, (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, ref e);
            Conn.SetCurrent(doc);
            var front = app.ActiveDoc as ModelDoc2;
            if (front == null || front.GetTitle() != doc.GetTitle())
                note += " | SOLIDWORKS keeps " + (front == null ? "no document" : front.GetTitle()) + " in front; the tools act on " + doc.GetTitle() + " anyway";
            return Result.Text("active: " + doc.GetTitle() + note);
        }

        static Result Open(SldWorks app, string path, bool readOnly)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return Result.Fail("No such file: " + path);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            int err = 0, warn = 0;
            ModelDoc2 doc;
            bool native = ext == ".sldprt" || ext == ".sldasm" || ext == ".slddrw";
            if (!native)
            {
                var imp = app.GetImportFileData(path);
                doc = (ModelDoc2)app.LoadFile4(path, "r", imp, ref err);
            }
            else
            {
                int type = ext == ".sldasm" ? (int)swDocumentTypes_e.swDocASSEMBLY : ext == ".slddrw" ? (int)swDocumentTypes_e.swDocDRAWING : (int)swDocumentTypes_e.swDocPART;
                int op = (int)swOpenDocOptions_e.swOpenDocOptions_Silent;
                bool ro = readOnly || Config.IsReadOnly(path);
                if (ro) op |= (int)swOpenDocOptions_e.swOpenDocOptions_ReadOnly;
                doc = app.OpenDoc6(path, type, op, "", ref err, ref warn);
            }
            if (doc == null && (err & (int)swFileLoadError_e.swFileWithSameTitleAlreadyOpen) != 0)
            {
                // SOLIDWORKS opens one document per file name: say which one is in the way (also a component of an open assembly)
                string name = Path.GetFileName(path), other = null;
                foreach (ModelDoc2 d in (object[])app.GetDocuments() ?? new object[0])
                    if (string.Equals(Path.GetFileName(d.GetPathName()), name, StringComparison.OrdinalIgnoreCase)) { other = d.GetPathName(); break; }
                return Result.Fail("Could not open " + path + ": a document with the same file name is already open"
                    + (other != null ? " from " + other : "") + " (SOLIDWORKS opens one document per file name, also when it is only loaded as a component of an open assembly). "
                    + "Close it first (sw_file close path=<it>, or close all), or work on that one.");
            }
            if (doc == null) return Result.Fail("Could not open (error " + Flags(typeof(swFileLoadError_e), err) + "): " + path + VersionNote(app, path));
            app.ActivateDoc3(doc.GetTitle(), false, (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, ref err);
            Conn.SetCurrent(doc);
            bool future = false;
            try { future = doc.Extension.IsFutureVersion(); } catch { }
            return Result.Text("opened " + doc.GetTitle() + (doc.IsOpenedReadOnly() ? " [read-only]" : "")
                + (future ? " [saved with a newer SOLIDWORKS" + VersionNote(app, path) + ": view only, it cannot be rebuilt, changed or saved here]" : "")
                + (warn != 0 ? " (warnings: " + Flags(typeof(swFileLoadWarning_e), warn) + ")" : ""));
        }

        /// File format version of a file on disk, from its version history (no opening): format 19000 = SOLIDWORKS 2026.
        static int FileFormat(SldWorks app, string path)
        {
            try
            {
                var h = app.VersionHistory(path) as object[];
                if (h == null || h.Length == 0) return 0;
                int best = 0;
                foreach (var x in h)
                {
                    var t = Convert.ToString(x, CultureInfo.InvariantCulture);
                    int b = t.IndexOf('[');
                    int n;
                    if (int.TryParse(b > 0 ? t.Substring(0, b) : t, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > best) best = n;
                }
                return best;
            }
            catch { return 0; }
        }

        static string Year(int format) { return format >= 1000 ? "~" + (2007 + format / 1000).ToString(CultureInfo.InvariantCulture) : "?"; }

        static string VersionNote(SldWorks app, string path)
        {
            int f = FileFormat(app, path), mine = app.GetLatestSupportedFileVersion();
            if (f == 0) return "";
            return f > mine ? " (file format " + f + ", SOLIDWORKS " + Year(f) + "; this one reads up to " + mine + ", " + Year(mine) + ")" : "";
        }

        /// What a file is before opening it: format version against the installed SOLIDWORKS, type, and the files it needs.
        static Result Info(SldWorks app, string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return Result.Fail("No such file: " + path);
            var sb = new StringBuilder();
            var fi = new FileInfo(path);
            sb.Append(Path.GetFileName(path) + ": " + fi.Length.ToString(CultureInfo.InvariantCulture) + " bytes, modified "
                + fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + (Config.IsReadOnly(path) ? " [read-only folder]" : "") + "\n");
            int f = FileFormat(app, path), mine = app.GetLatestSupportedFileVersion();
            if (f == 0) sb.Append("version: not a SOLIDWORKS file, or its history could not be read\n");
            else sb.Append("version: file format " + f + " (SOLIDWORKS " + Year(f) + "); installed reads up to " + mine + " (" + Year(mine) + ")"
                + (f > mine ? ": NEWER, it opens view only (no rebuild, no checks that need one)" : ": opens normally") + "\n");
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".sldasm" || ext == ".slddrw")
            {
                var deps = app.GetDocumentDependencies2(path, true, true, false) as object[];
                var missing = new List<string>();
                int count = 0;
                for (int i = 0; deps != null && i + 1 < deps.Length; i += 2)
                {
                    var dp = Convert.ToString(deps[i + 1], CultureInfo.InvariantCulture);
                    count++;
                    // a reference is also looked for next to the file, as SOLIDWORKS does
                    var near = Path.Combine(Path.GetDirectoryName(path), Path.GetFileName(dp));
                    if (!File.Exists(dp) && !File.Exists(near)) missing.Add(dp);
                }
                sb.Append("references: " + count + (missing.Count > 0 ? ", MISSING " + missing.Count + ": " + string.Join("; ", missing) : ", all found") + "\n");
            }
            return Result.Text(sb.ToString().TrimEnd());
        }

        /// Options of sw_file save. System options changed for one export are restored after it.
        public class SaveOpts
        {
            public int Version;          // native save as a previous release: year (2025) or major code (18000)
            public int StepAp;           // 203 | 214 (0 = the current system option)
            public string Stl;           // coarse | fine (null = current)
            public bool Flat;            // .dxf/.dwg of a sheet-metal part: the flat pattern
            public bool BendLines = true;
            public bool Verify = true;   // neutral 3D: reopen and compare the volume; PDF: count pages
        }

        static readonly string[] Neutral3D = { ".step", ".stp", ".igs", ".iges", ".x_t", ".x_b", ".sat" };

        /// Native extensions save the document; anything else (.step .pdf .dxf .stl .igs .x_t .3mf .jpg…) exports a copy.
        internal static Result Save(string path, bool copy, SaveOpts so = null)
        {
            so = so ?? new SaveOpts();
            var doc = Conn.Doc;
            if (so.Version != 0) return SavePrevious(doc, path, so.Version);
            if (string.IsNullOrEmpty(path))
            {
                var cur = doc.GetPathName();
                if (string.IsNullOrEmpty(cur)) return Result.Fail("Document was never saved: give path.");
                path = cur;
            }
            path = Config.Resolve(path);
            var err0 = Config.CheckWritable(path);
            if (err0 != null) return Result.Fail(err0);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string ext = Path.GetExtension(path).ToLowerInvariant();
            bool native = ext == ".sldprt" || ext == ".sldasm" || ext == ".slddrw" || ext == ".sldlfp" || ext == ".sldftp" || ext == ".prtdot" || ext == ".asmdot" || ext == ".drwdot";
            int op = (int)swSaveAsOptions_e.swSaveAsOptions_Silent;
            if (copy || !native) op |= (int)swSaveAsOptions_e.swSaveAsOptions_Copy;
            int e = 0, w = 0;
            object export = null;
            bool allSheets = false;
            if (ext == ".pdf" && doc.GetType() == (int)swDocumentTypes_e.swDocDRAWING)
            {
                // Without export data SOLIDWORKS writes only the active sheet (or what the last manual export chose).
                var pdf = Conn.App.GetExportFileData((int)swExportDataFileType_e.swExportPdfData) as ExportPdfData;
                // SetSheets answers false with a null list even though it works: give the names.
                if (pdf != null) { pdf.SetSheets((int)swExportDataSheetsToExport_e.swExportData_ExportAllSheets, ((DrawingDoc)doc).GetSheetNames()); export = pdf; allSheets = true; }
            }
            var app = Conn.App;
            var part = doc as PartDoc;
            bool dxf = ext == ".dxf" || ext == ".dwg";
            if (so.Flat && !(dxf && part != null))
                return Result.Fail("flat:true exports the flat pattern of a sheet-metal part to .dxf/.dwg.");
            if (so.Flat)
            {   // ExportToDWG2 unfolds by itself (the Flat-Pattern may stay suppressed). Bit 1 geometry, bit 3 bend lines.
                string model = doc.GetPathName();
                if (string.IsNullOrEmpty(model)) return Result.Fail("Save the part first (flat pattern export needs its file name).");
                int smo = 1 + (so.BendLines ? 4 : 0);
                if (!part.ExportToDWG2(path, model, (int)swExportToDWG_e.swExportToDWG_ExportSheetMetal, true, new double[12], false, false, smo, null))
                    return Result.Fail("flat pattern export failed: is it a sheet-metal part (sw_check unfold=true)? " + path);
                return Result.Text("exported flat pattern " + path + (so.BendLines ? " (outline + bend lines, all on layer 0; bend lines: flat:true bend_lines:false to leave them out)" : " (outline only)") + DxfInfo(path));
            }

            // per-export system options, restored afterwards
            var restore = new List<Action>();
            var used = new List<string>();
            if (ext == ".step" || ext == ".stp")
            {
                if (so.StepAp == 242)
                    return Result.Fail("STEP AP242 is not written by Save As here (swStepAP 242 is accepted but gives an AP203 file): it needs the SOLIDWORKS MBD add-in, Publish STEP 242 File (MBD toolbar). Use step_ap 203 or 214.");
                if (so.StepAp != 0 && so.StepAp != 203 && so.StepAp != 214) return Result.Fail("step_ap: 203 or 214.");
                int ap0 = app.GetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swStepAP);
                if (so.StepAp != 0 && so.StepAp != ap0)
                {
                    app.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swStepAP, so.StepAp);
                    restore.Add(() => app.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swStepAP, ap0));
                }
                used.Add("STEP AP" + (so.StepAp != 0 ? so.StepAp : ap0));
            }
            if (ext == ".stl")
            {
                int q0 = app.GetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swSTLQuality);
                int q = so.Stl == "coarse" ? (int)swSTLQuality_e.swSTLQuality_Coarse : so.Stl == "fine" ? (int)swSTLQuality_e.swSTLQuality_Fine : q0;
                if (so.Stl != null && so.Stl != "coarse" && so.Stl != "fine") return Result.Fail("stl: coarse or fine.");
                if (q != q0)
                {
                    app.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swSTLQuality, q);
                    restore.Add(() => app.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swSTLQuality, q0));
                }
                int u = app.GetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swExportStlUnits);
                bool bin = app.GetUserPreferenceToggle((int)swUserPreferenceToggle_e.swSTLBinaryFormat);
                used.Add("STL " + (bin ? "binary" : "ASCII") + ", units " + Enum.GetName(typeof(swLengthUnit_e), u)
                         + ", quality " + (q == 1 ? "coarse" : q == 2 ? "fine" : "custom (deviation " + (app.GetUserPreferenceDoubleValue((int)swUserPreferenceDoubleValue_e.swSTLDeviation) * 1000).ToString("0.###", CultureInfo.InvariantCulture) + " mm)")
                         + (u != (int)swLengthUnit_e.swMM ? " — WARNING not mm (Tools > Options > Export > STL)" : ""));
            }
            bool ok;
            try { ok = doc.Extension.SaveAs(path, (int)swSaveAsVersion_e.swSaveAsCurrentVersion, op, export, ref e, ref w); }
            finally { foreach (var r in restore) r(); }
            if (ok)
            {
                int sheets = allSheets ? ((string[])((DrawingDoc)doc).GetSheetNames() ?? new string[0]).Length : 0;
                var sb = new StringBuilder((native && !copy ? "saved " : "exported ") + path + (sheets > 0 ? " (" + sheets + " sheet(s))" : "") + (w != 0 ? " (warnings " + Flags(typeof(swFileSaveWarning_e), w) + ")" : ""));
                if (used.Count > 0) sb.Append("\noptions: " + string.Join("; ", used));
                if (so.Verify && allSheets)
                {
                    int pages = PdfPages(path);
                    sb.Append(pages == sheets ? "\nverified: the PDF has " + pages + " page(s), one per sheet" : "\nWARNING the PDF has " + pages + " page(s) for " + sheets + " sheet(s)");
                }
                if (so.Verify && Neutral3D.Contains(ext) && part != null) sb.Append("\n" + VerifyNeutral(app, doc, path));
                if (dxf && part != null && !so.Flat && FlatPatternOf(doc) != null)
                    sb.Append("\nNOTE this is a sheet-metal part: for the blank (laser, waterjet, punch) export the flat pattern with flat:true.");
                if (ext == ".dxf") sb.Append(DxfInfo(path));
                return Result.Text(sb.ToString());
            }
            return Result.Fail("save failed (" + Flags(typeof(swFileSaveError_e), e) + "): " + path + SaveDiagnosis(path, ext, native));
        }

        /// SOLIDWORKS 2024+ saves a part as one of the previous releases (IAdvancedSaveAsOptions). Always as a copy under
        /// another name: without ModifyItemsNameAndPath SaveAs3 ignores the path and overwrites the open file in the old
        /// version. A release it cannot write is answered "ok" with a current-version file: the version is read back.
        static Result SavePrevious(ModelDoc2 doc, string path, int version)
        {
            var app = Conn.App;
            if (doc.GetType() != (int)swDocumentTypes_e.swDocPART)
                return Result.Fail("version: parts only for now (assemblies and drawings save their references too). Send STEP or Parasolid otherwise.");
            if (string.IsNullOrEmpty(path)) return Result.Fail("version: give path, a new name for the copy (e.g. Part_2025.SLDPRT).");
            path = Config.Resolve(path);
            var err0 = Config.CheckWritable(path);
            if (err0 != null) return Result.Fail(err0);
            if (!path.EndsWith(".sldprt", StringComparison.OrdinalIgnoreCase)) return Result.Fail("version: the copy is a .SLDPRT.");
            if (string.Equals(Path.GetFullPath(path), doc.GetPathName(), StringComparison.OrdinalIgnoreCase))
                return Result.Fail("version: give another name; the open file is not overwritten in an older version.");
            int cur = 1992 + int.Parse(app.RevisionNumber().Split('.')[0], CultureInfo.InvariantCulture);   // 34 -> 2026
            int year = version > 3000 ? version / 1000 + 2007 : version;
            int code = (year - 2007) * 1000;                                                                   // 2025 -> 18000
            if (year >= cur || year < 2013) return Result.Fail("version: a release before " + cur + " (this SOLIDWORKS saves back to the two previous ones).");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var adv = (AdvancedSaveAsOptions)doc.Extension.GetAdvancedSaveAsOptions(0);
            adv.SaveAllAsCopy = true;
            object ids, names, paths;
            adv.GetItemsNameAndPath(out ids, out names, out paths);
            adv.ModifyItemsNameAndPath(ids, new[] { Path.GetFileName(path) }, new[] { Path.GetDirectoryName(path) });
            adv.SaveAsPreviousVersion = code;
            int e = 0, w = 0;
            bool ok = doc.Extension.SaveAs3(path, (int)swSaveAsVersion_e.swSaveAsCurrentVersion, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, adv, ref e, ref w);
            if (!ok || !File.Exists(path)) return Result.Fail("save as " + year + " failed (" + Flags(typeof(swFileSaveError_e), e) + "): " + path + " (an item not supported by that release? Do it by hand: File > Save As shows the Previous Release Check)");
            var hist = app.VersionHistory(path) as Array;
            string last = hist == null || hist.Length == 0 ? "" : Convert.ToString(hist.GetValue(hist.Length - 1), CultureInfo.InvariantCulture);
            if (!last.StartsWith(code + "[", StringComparison.Ordinal))
            {
                try { File.Delete(path); } catch { }
                return Result.Fail("SOLIDWORKS answered ok but the file is not in " + year + " (version " + last + "): this release cannot write it. Deleted. Send STEP or Parasolid and say the feature tree is lost.");
            }
            return Result.Text("saved a copy for SOLIDWORKS " + year + ": " + path + " (version read back: " + code + "; the open document is still " + doc.GetTitle() + ")");
        }

        /// Reopens an exported neutral 3D file and compares solids and volume with the part.
        static string VerifyNeutral(SldWorks app, ModelDoc2 doc, string path)
        {
            string title = doc.GetTitle();
            try
            {
                double v0 = ((MassProperty)doc.Extension.CreateMassProperty()).Volume;
                int n0 = (((PartDoc)doc).GetBodies2((int)swBodyType_e.swSolidBody, true) as object[] ?? new object[0]).Length;
                int err = 0;
                var m = app.LoadFile4(path, "r", app.GetImportFileData(path), ref err) as ModelDoc2;
                if (m == null) return "WARNING could not reopen the exported file to check it (error " + err + ")";
                double v1 = 0; int n1 = 0;
                try
                {
                    var mp = m.Extension.CreateMassProperty() as MassProperty;
                    if (mp != null) v1 = mp.Volume;
                    var pd = m as PartDoc;
                    if (pd != null) n1 = (pd.GetBodies2((int)swBodyType_e.swSolidBody, true) as object[] ?? new object[0]).Length;
                }
                finally { app.CloseDoc(m.GetTitle()); int ae = 0; app.ActivateDoc3(title, false, 0, ref ae); }
                bool same = n1 == n0 && Math.Abs(v1 - v0) <= Math.Max(1e-12, v0 * 0.001);
                return (same ? "verified: " : "WARNING after reopening: ") + n1 + " solid(s), volume " + (v1 * 1e9).ToString("0.#", CultureInfo.InvariantCulture)
                       + " mm³ (part: " + n0 + ", " + (v0 * 1e9).ToString("0.#", CultureInfo.InvariantCulture) + " mm³)"
                       + (same ? "" : " — open it and run Import Diagnostics; surfaces or gaps are not a solid");
            }
            catch (Exception ex) { return "WARNING could not check the export: " + ex.Message; }
        }

        static int PdfPages(string path)
        {
            try { return System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(path, Encoding.GetEncoding(28591)), @"/Type\s*/Page(?![s\w])").Count; }
            catch { return -1; }
        }

        /// Size and entity count of a DXF, from its header and ENTITIES section (drawing units, usually mm).
        static string DxfInfo(string path)
        {
            try
            {
                var L = File.ReadAllLines(path, Encoding.GetEncoding(28591)).Select(s => s.Trim()).ToArray();
                Func<string, string> pt = h => { int i = Array.IndexOf(L, h); return i < 0 || i + 4 >= L.Length ? "?" : L[i + 2] + "," + L[i + 4]; };
                int ents = 0; bool inE = false;
                for (int i = 0; i + 1 < L.Length; i += 2)
                {
                    if (L[i] == "2" && L[i + 1] == "ENTITIES") inE = true;
                    else if (inE && L[i] == "0") { if (L[i + 1] == "ENDSEC") break; ents++; }
                }
                return "\nDXF: " + ents + " entities, extents " + pt("$EXTMIN") + " to " + pt("$EXTMAX");
            }
            catch { return ""; }
        }

        static Feature FlatPatternOf(ModelDoc2 doc)
        {
            for (var f = doc.FirstFeature() as Feature; f != null; f = f.GetNextFeature() as Feature)
                if (f.GetTypeName2() == "FlatPattern") return f;
            return null;
        }

        /// The names of all bits set in a flags code, e.g. "swFileLockError | swGenericSaveError".
        static string Flags(Type enumType, int code)
        {
            var names = Enum.GetValues(enumType).Cast<object>().Select(x => System.Convert.ToInt32(x)).Distinct()
                .Where(b => b != 0 && (code & b) == b).Select(b => Enum.GetName(enumType, b)).ToList();
            return names.Count == 0 ? code.ToString(CultureInfo.InvariantCulture) : string.Join(" | ", names);
        }

        /// Why a save could fail, from what the file system says.
        static string SaveDiagnosis(string path, string ext, bool native)
        {
            var why = new List<string>();
            if (path.Length >= 260) why.Add("the path has " + path.Length + " characters (limit 259): use a shorter folder or name");
            if (File.Exists(path))
            {
                if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0) why.Add("the file is marked read-only");
                try { using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
                catch (IOException) { why.Add("the file is open in another program (a PDF viewer, Excel, another SOLIDWORKS window…): close it and retry"); }
                catch (UnauthorizedAccessException) { why.Add("no permission to write the file"); }
            }
            var known = new[] { ".pdf", ".step", ".stp", ".igs", ".iges", ".x_t", ".x_b", ".sat", ".stl", ".3mf", ".dxf", ".dwg", ".jpg", ".png", ".tif", ".edrw", ".eprt", ".easm", ".3dxml", ".obj", ".ply", ".wrl", ".vda", ".ifc", ".glb", ".gltf", ".html" };
            if (!native && !known.Contains(ext)) why.Add("'" + ext + "' may not be an export format of this document type");
            if ((ext == ".dxf" || ext == ".dwg") && Conn.Doc is PartDoc)
                why.Add("a part goes to DXF/DWG only as its sheet-metal flat pattern (flat:true) or through a drawing of it");
            if (why.Count == 0) why.Add("the file system shows nothing wrong: look for a [dialog] line, or save the document natively first");
            return "\n  - " + string.Join("\n  - ", why);
        }
    }
}
