// sw_mate: place assembly components with mates instead of fixing them where they landed.
//   insert  a part/assembly file (the first component of the assembly stays fixed: it is the base; later ones float)
//   add     a mate between two references, each one of:
//             {"face":"plane","normal":"+Z","component":"Plate-1"}   shape selection (Shape.cs), assembly coordinates
//             {"plane":"front|top|right|<name>"}                       an assembly base plane (by position, any UI language)
//             {"plane":"top","component":"Bolt-1"}                     a component's base plane
//   list    components (fixed / fully / under-defined) and the mates with their components and errors
//   float | fix   a component;  delete  a mate by name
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
    public static class Mates
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        static readonly Dictionary<string, swMateType_e> Types = new Dictionary<string, swMateType_e>(StringComparer.OrdinalIgnoreCase) {
            { "coincident", swMateType_e.swMateCOINCIDENT }, { "concentric", swMateType_e.swMateCONCENTRIC },
            { "perpendicular", swMateType_e.swMatePERPENDICULAR }, { "parallel", swMateType_e.swMatePARALLEL },
            { "tangent", swMateType_e.swMateTANGENT }, { "distance", swMateType_e.swMateDISTANCE },
            { "angle", swMateType_e.swMateANGLE },
        };

        public static Result Run(string action, Dictionary<string, object> a)
        {
            action = (action ?? "list").ToLowerInvariant();
            var doc = Conn.Doc;
            var asm = doc as AssemblyDoc;
            if (asm == null) return Result.Fail("sw_mate works on the active assembly; " + doc.GetTitle() + " is not one");
            switch (action)
            {
                case "insert": return Insert(doc, asm, a);
                case "add": return Add(doc, asm, a);
                case "list": return Result.Text(List(doc, asm));
                case "float":
                case "fix":
                    {
                        var c = Shape.FindComponent(asm, Str(a, "component") ?? "");
                        if (c == null) return Result.Fail("no component named '" + Str(a, "component") + "'. Components: " + Names(asm));
                        doc.ClearSelection2(true);
                        c.Select4(false, null, false);
                        if (action == "fix") asm.FixComponent(); else asm.UnfixComponent();
                        doc.ClearSelection2(true);
                        return Result.Text(c.Name2 + (c.IsFixed() ? ": fixed" : ": floating") + (action == "fix" && Fixed(asm).Count > 1 ? "\nnote: more than one fixed component; only the base part should be fixed, place the rest with mates" : ""));
                    }
                case "delete":
                    {
                        var name = Str(a, "name");
                        var m = MateFeatures(doc).FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
                        if (m == null) return Result.Fail("no mate named '" + name + "'. Mates: " + string.Join(", ", MateFeatures(doc).Select(f => f.Name)));
                        doc.ClearSelection2(true);
                        m.Select2(false, 0);
                        bool ok = doc.Extension.DeleteSelection2((int)swDeleteSelectionOptions_e.swDelete_Absorbed);
                        doc.EditRebuild3();
                        return ok ? Result.Text("deleted " + name + "\n" + List(doc, asm)) : Result.Fail("could not delete " + name);
                    }
                default: return Result.Fail("action: insert | add | list | float | fix | delete");
            }
        }

        // ------------------------------------------------------------------ insert
        static Result Insert(ModelDoc2 doc, AssemblyDoc asm, Dictionary<string, object> a)
        {
            var path = Config.Resolve(Str(a, "path"));
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return Result.Fail("path: an existing .SLDPRT or .SLDASM file ('" + path + "' not found)");
            var app = Conn.App;
            bool first = ((object[])asm.GetComponents(true) ?? new object[0]).Length == 0;
            bool isAsm = path.EndsWith(".sldasm", StringComparison.OrdinalIgnoreCase);
            // AddComponent5 returns null when the file is not loaded: open it silently first
            if (app.GetOpenDocumentByName(path) == null)
            {
                int e = 0, w = 0;
                app.OpenDoc6(path, isAsm ? (int)swDocumentTypes_e.swDocASSEMBLY : (int)swDocumentTypes_e.swDocPART,
                    (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);
                int er = 0;
                app.ActivateDoc3(doc.GetTitle(), false, (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, ref er);
            }
            double um; Sw.DocUnit(doc, out um);
            double[] at = a.ContainsKey("at") ? Shape.Point(a["at"], um) : new double[] { 0, 0, 0 };
            string cfg = Str(a, "config") ?? "";
            var c = asm.AddComponent5(path, (int)swAddComponentConfigOptions_e.swAddComponentConfigOptions_CurrentSelectedConfig,
                                      "", cfg != "", cfg, at[0], at[1], at[2]);
            if (c == null) return Result.Fail("AddComponent5 returned null for " + path);
            string placed = null;
            if (first && !a.ContainsKey("at"))
            {   // AddComponent5 centres the bounding box on the point: the base part goes origin on origin, planes aligned (as the UI does)
                var mu = (MathUtility)Conn.App.GetMathUtility();
                c.Transform2 = (MathTransform)mu.CreateTransform(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 });
                var t = (double[])c.Transform2.ArrayData;
                placed = Math.Abs(t[9]) + Math.Abs(t[10]) + Math.Abs(t[11]) < 1e-9 ? "its origin and planes on the assembly's" : "WARNING its origin could not be put on the assembly origin";
            }
            doc.EditRebuild3();
            return Result.Text("inserted " + c.Name2 + (cfg != "" ? " (config " + c.ReferencedConfiguration + ")" : "") + ": " + Ground(doc, asm, c, first) +
                (placed != null ? "\n" + placed : "\nits bounding-box centre is at " + string.Join(",", at.Select(v => N(v / um))) + " (document units)"));
        }

        /// The first component of an assembly is the base and stays fixed; every other one floats, to be placed with mates.
        public static string Ground(ModelDoc2 doc, AssemblyDoc asm, Component2 c, bool first)
        {
            doc.ClearSelection2(true);
            c.Select4(false, null, false);
            if (first) { if (!c.IsFixed()) asm.FixComponent(); }
            else if (c.IsFixed()) asm.UnfixComponent();
            doc.ClearSelection2(true);
            return first ? "fixed (first component = the base part)" : "floating: place it with sw_mate add";
        }

        // ------------------------------------------------------------------ add
        static Result Add(ModelDoc2 doc, AssemblyDoc asm, Dictionary<string, object> a)
        {
            string type = Str(a, "type") ?? "coincident";
            swMateType_e mt;
            if (!Types.TryGetValue(type, out mt)) return Result.Fail("type: " + string.Join(" | ", Types.Keys));
            var ra = a.ContainsKey("a") ? a["a"] as Dictionary<string, object> : null;
            var rb = a.ContainsKey("b") ? a["b"] as Dictionary<string, object> : null;
            if (ra == null || rb == null) return Result.Fail("a and b: one reference each, e.g. {\"face\":\"cylinder\",\"diameter\":8,\"component\":\"Bolt-1\"} or {\"plane\":\"top\",\"component\":\"Bolt-1\"} or {\"plane\":\"front\"} (assembly plane)");
            double um; Sw.DocUnit(doc, out um);

            doc.ClearSelection2(true);
            string err = Pick(doc, asm, ra, "a") ?? Pick(doc, asm, rb, "b");
            if (err != null) { doc.ClearSelection2(true); return Result.Fail(err); }

            double dist = 0, ang = 0;
            if (mt == swMateType_e.swMateDISTANCE)
            {
                if (!a.ContainsKey("distance")) return Result.Fail("distance mate: give distance");
                dist = Shape.Len(a["distance"], um);
            }
            if (mt == swMateType_e.swMateANGLE)
            {
                if (!a.ContainsKey("angle")) return Result.Fail("angle mate: give angle (degrees, or '30deg')");
                var s = a["angle"] as string;
                ang = s != null && !s.Trim().All(ch => char.IsDigit(ch) || ch == '.' || ch == '-') ? (double)Reflect.Convert(s, typeof(double))
                    : Convert.ToDouble(a["angle"], Inv) * Math.PI / 180;
            }
            string al = (Str(a, "align") ?? "closest").ToLowerInvariant();
            int align = al.StartsWith("anti") || al == "opposed" ? (int)swMateAlign_e.swMateAlignANTI_ALIGNED
                      : al == "aligned" || al == "same" ? (int)swMateAlign_e.swMateAlignALIGNED : (int)swMateAlign_e.swMateAlignCLOSEST;
            bool flip = Bool(a, "flip");

            // the components that will move: report their state before and after
            int status;
            var mate = asm.AddMate5((int)mt, align, flip, dist, dist, dist, 1, 1, ang, ang, ang, false, Bool(a, "lock_rotation"), 0, out status);
            doc.ClearSelection2(true);
            if (mate == null)
                return Result.Fail("mate not added: " + ((swAddMateError_e)status).ToString().Replace("swAddMateError_", "") + Hint((swAddMateError_e)status, mt));
            var feat = (Feature)mate;
            if (a.ContainsKey("name")) { try { feat.Name = Str(a, "name"); } catch { } }
            doc.EditRebuild3();

            var sb = new StringBuilder();
            // read the errors after the rebuild, from the tree (the new mate's own object may still hold the old state)
            var tree = MateFeatures(doc);
            var fresh = tree.FirstOrDefault(f => f.Name == feat.Name) ?? feat;
            bool warn; int code = fresh.GetErrorCode2(out warn);
            var conflict = tree.Where(f => f.Name != feat.Name).Where(f => { bool w2; return f.GetErrorCode2(out w2) != 0; }).Select(f => f.Name).ToList();
            sb.Append("mate ").Append(feat.Name).Append(": ").Append(type).Append(" ").Append(Describe(mate));
            if (mt == swMateType_e.swMateDISTANCE) sb.Append(" = ").Append(N(dist / um));
            if (mt == swMateType_e.swMateANGLE) sb.Append(" = ").Append(N(ang * 180 / Math.PI)).Append("°");
            sb.Append('\n');
            if (status == (int)swAddMateError_e.swAddMateError_OverDefinedAssembly || code != 0)
                sb.Append("OVER-DEFINED by: mate ").Append(feat.Name).Append(" (").Append(code != 0 ? ((swFeatureError_e)code).ToString() : "conflicts with the existing mates")
                  .Append("): it contradicts or repeats other mates; remove it with sw_mate action=delete name=").Append(feat.Name).Append(" or change it\n")
                  .Append(conflict.Count > 0 ? "in conflict: " + string.Join(", ", conflict) + "\n" : "");
            foreach (var c in Comps(mate)) sb.Append("  ").Append(State(c)).Append('\n');
            return Result.Text(sb.ToString().TrimEnd(), code != 0 && !warn);
        }

        static string Hint(swAddMateError_e e, swMateType_e t)
        {
            switch (e)
            {
                case swAddMateError_e.swAddMateError_IncorrectSelections:
                    return " (these two references cannot take a " + t.ToString().Replace("swMate", "").ToLowerInvariant() + " mate, e.g. concentric needs cylinders, circular edges or axes)";
                case swAddMateError_e.swAddMateError_IncorrectAlignment: return " (try align=aligned, anti_aligned or closest)";
                case swAddMateError_e.swAddMateError_OverDefinedAssembly: return " (it would over-define the assembly: the components are already placed in that direction)";
            }
            return "";
        }

        /// Selects one reference with mark 1 (appending).
        static string Pick(ModelDoc2 doc, AssemblyDoc asm, Dictionary<string, object> d, string which)
        {
            object o;
            if (d.TryGetValue("plane", out o))
            {
                string pn = Convert.ToString(o, Inv);
                Feature pl;
                Component2 comp = null;
                if (d.ContainsKey("component"))
                {
                    comp = Shape.FindComponent(asm, Convert.ToString(d["component"], Inv));
                    if (comp == null) return which + ": no component named '" + d["component"] + "'. Components: " + Names(asm);
                    pl = ComponentPlane(comp, pn);
                }
                else pl = Sw.Plane(doc, pn);
                if (pl == null) return which + ": no plane '" + pn + "'" + (comp != null ? " in " + comp.Name2 : "") + " (front, top, right or a plane name)";
                if (pl.Select2(true, 1)) return null;
                // fallback: by full name in the assembly
                string full = comp == null ? pl.Name : pl.Name + "@" + comp.Name2 + "@" + Path.GetFileNameWithoutExtension(doc.GetTitle());
                return doc.Extension.SelectByID2(full, "PLANE", 0, 0, 0, true, 1, null, 0) ? null : which + ": could not select plane " + full;
            }
            if (Shape.IsShapeSpec(d))
            {
                if (!d.ContainsKey("component")) return which + ": add \"component\":\"<name>\" (components: " + Names(asm) + ")";
                var e = Shape.Select(doc, d, 1);
                return e == null ? null : which + ": " + e;
            }
            return which + ": a reference is {\"face\"|\"edge\":…, \"component\":…} or {\"plane\":…[, \"component\":…]}";
        }

        /// Base plane of a component by its position in the component's tree (0 front, 1 top, 2 right), or by name.
        static Feature ComponentPlane(Component2 comp, string name)
        {
            var planes = new List<Feature>();
            var f = comp.FirstFeature();
            while (f != null && planes.Count < 50)
            {
                if (f.GetTypeName2() == "RefPlane") planes.Add(f);
                f = f.GetNextFeature() as Feature;
            }
            switch ((name ?? "").ToLowerInvariant())
            {
                case "front": case "xy": return planes.Count > 0 ? planes[0] : null;
                case "top": case "xz": return planes.Count > 1 ? planes[1] : null;
                case "right": case "yz": return planes.Count > 2 ? planes[2] : null;
            }
            return planes.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        // ------------------------------------------------------------------ list
        static string List(ModelDoc2 doc, AssemblyDoc asm)
        {
            var sb = new StringBuilder();
            var comps = ((object[])asm.GetComponents(true) ?? new object[0]).Cast<Component2>().Where(c => !c.IsSuppressed()).ToList();
            sb.Append("components (").Append(comps.Count).Append("):\n");
            foreach (var c in comps) sb.Append("  ").Append(State(c)).Append('\n');
            var fx = Fixed(asm);
            if (fx.Count == 0 && comps.Count > 0) sb.Append("note: no fixed component: fix the base part (the first one) with action=fix\n");
            if (fx.Count > 1) sb.Append("note: ").Append(fx.Count).Append(" fixed components (").Append(string.Join(", ", fx)).Append("): only the base part should be fixed; float the others (action=float) and place them with mates\n");
            var mates = MateFeatures(doc);
            sb.Append("mates (").Append(mates.Count).Append("):\n");
            foreach (var f in mates)
            {
                var m = f.GetSpecificFeature2() as Mate2;
                bool w; int code = f.GetErrorCode2(out w);
                sb.Append("  ").Append(f.Name).Append(": ").Append(m == null ? f.GetTypeName2() : ((swMateType_e)m.Type).ToString().Replace("swMate", "").ToLowerInvariant())
                  .Append(m == null ? "" : " " + Describe(m)).Append(f.IsSuppressed() ? " [suppressed]" : "")
                  .Append(code != 0 ? (w ? " WARNING " : " ERROR ") + (swFeatureError_e)code : "").Append('\n');
            }
            return sb.ToString().TrimEnd();
        }

        static List<Feature> MateFeatures(ModelDoc2 doc)
        {
            var r = new List<Feature>();
            foreach (var g in Sw.Features(doc, false).Where(f => f.GetTypeName2() == "MateGroup"))
            {
                var s = g.GetFirstSubFeature() as Feature;
                while (s != null) { if (s.GetSpecificFeature2() is Mate2) r.Add(s); s = s.GetNextSubFeature() as Feature; }
            }
            return r;
        }

        static List<Component2> Comps(Mate2 m)
        {
            var r = new List<Component2>();
            for (int i = 0; i < m.GetMateEntityCount(); i++)
            {
                var c = m.MateEntity(i).ReferenceComponent;
                if (c != null && !c.IsRoot() && !r.Any(x => x.Name2 == c.Name2)) r.Add(c);
            }
            return r;
        }

        static string Describe(Mate2 m)
        {
            var parts = new List<string>();
            for (int i = 0; i < m.GetMateEntityCount(); i++)
            {
                var me = m.MateEntity(i);
                var c = me.ReferenceComponent;
                string kind = ((swSelectType_e)me.ReferenceType2).ToString().Replace("swSel", "").ToLowerInvariant();
                parts.Add((c == null || c.IsRoot() ? "assembly" : c.Name2) + " " + kind);
            }
            return "(" + string.Join(" / ", parts) + ")";
        }

        static string State(Component2 c)
        {
            if (c.IsFixed()) return c.Name2 + ": fixed";
            var s = (swConstrainedStatus_e)c.GetConstrainedStatus();
            return c.Name2 + ": " + (s == swConstrainedStatus_e.swFullyConstrained ? "fully defined"
                : s == swConstrainedStatus_e.swUnderConstrained ? "under-defined (still free to move or rotate)"
                : s == swConstrainedStatus_e.swOverConstrained ? "OVER-DEFINED" : s.ToString().Replace("sw", ""));
        }

        static List<string> Fixed(AssemblyDoc asm)
        {
            return ((object[])asm.GetComponents(true) ?? new object[0]).Cast<Component2>().Where(c => !c.IsSuppressed() && c.IsFixed()).Select(c => c.Name2).ToList();
        }

        static string Names(AssemblyDoc asm)
        {
            return string.Join(", ", ((object[])asm.GetComponents(true) ?? new object[0]).Cast<Component2>().Select(c => c.Name2));
        }

        static string N(double v) { return Math.Round(v, 4).ToString("0.####", Inv); }
        static string Str(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) && v != null ? Convert.ToString(v, Inv) : null; }
        static bool Bool(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) && v is bool && (bool)v; }
    }
}
