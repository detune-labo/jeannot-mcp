// sw_dimxpert: DimXpert on the target part, following the procedure verified in recipe/dimxpert-gtol-api-limits:
// clean → defaults (before the scheme) → datums → auto scheme → size dimensions and limits. Faces are chosen with the
// usual `select` list (shape selection works). Late-bound: the build does not reference the swdimxpert interop.
// Frames the API cannot create or edit without leaving them dangling are not offered: they go on the drawing.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Jeannot
{
    public static class DimXpert
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const int Counterbore = 256, Countersink = 512, CompoundHole = 32768;

        public static Result Run(string action, Dictionary<string, object> a)
        {
            var doc = Conn.Doc;
            if (!(doc is PartDoc)) return Result.Fail("sw_dimxpert works on a part: make it the target with sw_file activate.");
            action = (action ?? "list").ToLowerInvariant();
            double um; Sw.DocUnit(doc, out um);
            var sb = new StringBuilder();
            dynamic dx = Part(doc);
            object o;

            switch (action)
            {
                case "list":
                    return List(doc, dx, um);

                case "clean":
                    {
                        int before = (int)dx.GetAnnotationCount();
                        dx.DeleteAllTolerances();
                        sb.Append("deleted " + before + " annotation(s) and their DimXpert features");
                        // the recipe: fetch DimXpertPart again and save before the next step
                        var path = doc.GetPathName();
                        if (!string.IsNullOrEmpty(path) && Config.CheckWritable(path) == null && !doc.IsOpenedReadOnly())
                        {
                            var r = Model.Save(null, false);
                            sb.Append("\n" + r.Texts[0]);
                        }
                        else sb.Append("\nSAVE the part before the next DimXpert step (inserting right after a clean fails): sw_file save path=…");
                        break;
                    }

                case "defaults":
                    {
                        // values in document units (mm), stored by SOLIDWORKS in meters
                        var names = new[] {
                            new { k = "flatness", p = swUserPreferenceDoubleValue_e.swPartDimXpertGeometricPrimaryTolValue, d = "flatness (primary datum)" },
                            new { k = "perpendicularity", p = swUserPreferenceDoubleValue_e.swPartDimXpertGeometricSecondFeatureSizeTolValue, d = "perpendicularity of a secondary feature of size" },
                            new { k = "secondary_plane", p = swUserPreferenceDoubleValue_e.swPartDimXpertGeometricSecondPlaneFeatureTolValue, d = "secondary plane" },
                            new { k = "tertiary_size", p = swUserPreferenceDoubleValue_e.swPartDimXpertGeometricThirdFeatureSizeTolValue, d = "tertiary feature of size" },
                            new { k = "tertiary_plane", p = swUserPreferenceDoubleValue_e.swPartDimXpertGeometricThirdPlaneFeatureTolValue, d = "tertiary plane" },
                            new { k = "position", p = swUserPreferenceDoubleValue_e.swPartDimXpertGeometricPositionTolValue, d = "position" },
                            new { k = "profile", p = swUserPreferenceDoubleValue_e.swPartDimXpertGeometricSurfaceProfileTolValue, d = "surface profile" },
                            new { k = "runout", p = swUserPreferenceDoubleValue_e.swPartDimXpertGeometricRunoutTolValue, d = "runout" },
                        };
                        bool any = false;
                        foreach (var n in names)
                            if (a.TryGetValue(n.k, out o)) { doc.Extension.SetUserPreferenceDouble((int)n.p, 0, Len(o, um)); any = true; }
                        if (a.TryGetValue("distance", out o))
                        {
                            double v = Len(o, um);
                            doc.Extension.SetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertLocationDistanceTolUpperValue, 0, v);
                            doc.Extension.SetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertLocationDistanceTolLowerValue, 0, -v);
                            any = true;
                        }
                        if (a.TryGetValue("diameter", out o))
                        {
                            double v = Len(o, um);
                            doc.Extension.SetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertSizeDiameterTolUpperValue, 0, v);
                            doc.Extension.SetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertSizeDiameterTolLowerValue, 0, -v);
                            any = true;
                        }
                        sb.Append(any ? "defaults set (they apply to frames and dimensions the next scheme creates):" : "current defaults (give flatness, perpendicularity, position, runout, profile, distance, diameter… in document units):");
                        foreach (var n in names)
                            sb.Append("\n  " + n.k + " = " + F(doc.Extension.GetUserPreferenceDouble((int)n.p, 0) / um) + "  (" + n.d + ")");
                        sb.Append("\n  distance = ±" + F(doc.Extension.GetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertLocationDistanceTolUpperValue, 0) / um));
                        sb.Append("\n  diameter = ±" + F(doc.Extension.GetUserPreferenceDouble((int)swUserPreferenceDoubleValue_e.swPartDimXpertSizeDiameterTolUpperValue, 0) / um));
                        return Result.Text(sb.ToString());
                    }

                case "datum":
                    {
                        var label = Str(a, "label");
                        if (string.IsNullOrEmpty(label)) return Result.Fail("datum needs label (A, B, C…) and select (the face).");
                        var err = Select(doc, a, 1);
                        if (err != null) return Result.Fail(err);
                        doc.Extension.SetUserPreferenceString((int)swUserPreferenceStringValue_e.swDetailingNextDatumFeatureLabel, 0, label);
                        int before = (int)dx.GetAnnotationCount();
                        dynamic op = dx.GetDimOption();
                        SetProp(op, "DatumLength", a.TryGetValue("length", out o) ? Len(o, um) : 0.012);
                        SetProp(op, "FeatureSelectorOptions", new int[] { 0 });
                        bool ok = dx.InsertDatum(op);
                        doc.ClearSelection2(true);
                        int after = (int)dx.GetAnnotationCount();
                        if (after <= before) return Result.Fail("datum " + label + " was not created (InsertDatum " + ok + "). After a clean, save first; the face must be a plane or a feature of size.");
                        sb.Append("datum " + label + " created");
                        break;
                    }

                case "scheme":
                    {
                        if (!a.ContainsKey("select")) return Result.Fail("scheme needs select: the primary datum face (a plane) first, then the secondary (a cylinder on turned parts)…");
                        var err = Select(doc, a, 0);
                        if (err != null) return Result.Fail(err);
                        int before = (int)dx.GetAnnotationCount();
                        // datums placed beforehand are expected; anything else means a scheme already ran
                        int done = ((object[])dx.GetAnnotations() ?? new object[0]).Count(x => TypeName(x) != "Datum");
                        if (done > 0 && !Bool(a, "again"))
                        {
                            doc.ClearSelection2(true);
                            return Result.Fail("the part already has " + done + " DimXpert annotation(s) besides datums: running the scheme again duplicates features. Use action clean first, or again:true.");
                        }
                        dynamic opt = dx.GetAutoDimSchemeOption();
                        string type = (Str(a, "type") ?? "prismatic").ToLowerInvariant();
                        string tol = (Str(a, "tolerance") ?? "geometric").ToLowerInvariant();
                        string pat = (Str(a, "pattern") ?? (type == "turned" ? "polar" : "linear")).ToLowerInvariant();
                        opt.PartType = type == "turned" ? 1 : 0;
                        opt.ToleranceType = tol.StartsWith("plus") ? 0 : 1;
                        opt.PatternType = pat == "polar" ? 1 : 0;
                        int filters = 65535;
                        if (!Bool(a, "compound")) filters &= ~(Counterbore | Countersink | CompoundHole);
                        opt.FeatureFilters = filters;
                        dx.AutoDimensionScheme(opt);     // answers false even when it works: count the annotations
                        doc.ClearSelection2(true);
                        int after = (int)dx.GetAnnotationCount();
                        if (after <= before) return Result.Fail("the scheme created nothing. On turned parts the primary must be a plane and the secondary a cylinder (not a cone; two cylinders give nothing).");
                        sb.Append("scheme (" + type + ", " + tol + ", " + pat + (Bool(a, "compound") ? "" : ", without counterbore/countersink/compound holes: add those with action size") + "): "
                            + (after - before) + " annotation(s) created");
                        break;
                    }

                case "size":
                case "location":
                    {
                        if (a.ContainsKey("select"))
                        {
                            var err = Select(doc, a, 0);
                            if (err != null) return Result.Fail(err);
                            int before = (int)dx.GetAnnotationCount();
                            dynamic op = dx.GetDimOption();
                            SetProp(op, "FeatureSelectorOptions", action == "size" ? new int[] { 0 } : new int[] { 0, 0 });
                            if (action == "size") dx.InsertSizeDimension(op); else dx.InsertLocationDimension(op);   // false even when it works
                            doc.ClearSelection2(true);
                            int after = (int)dx.GetAnnotationCount();
                            if (after <= before) return Result.Fail(action + " dimension not created (select one feature for size, two parallel planes for location).");
                            sb.Append(action + " dimension created");
                        }
                        else if (action == "location") return Result.Fail("location needs select: two parallel plane faces.");
                        if (a.ContainsKey("limits") || a.ContainsKey("dims"))
                        {
                            var r = Limits(doc, dx, a, um);
                            if (r.IsError) return r;
                            if (sb.Length > 0) sb.Append('\n');
                            sb.Append(r.Texts[0]);
                        }
                        if (sb.Length == 0) return Result.Fail("size: select (a feature to dimension) and/or dims:[{nominal|name, limits:[lo,hi]}].");
                        break;
                    }

                case "delete":
                    {
                        var r = Delete(doc, dx, a, um);
                        if (r.IsError) return r;
                        sb.Append(r.Texts[0]);
                        break;
                    }

                case "gtol":
                case "frame":
                    return Result.Fail("Geometric frames are not created or edited in the part: the API leaves them empty or dangling " +
                        "(recipe/dimxpert-gtol-api-limits). Set their values with action defaults before the scheme, delete the ones you do " +
                        "not want, and put the rest on the drawing.");

                default:
                    return Result.Fail("action: list | clean | defaults | datum | scheme | size | location | delete");
            }
            sb.Append('\n').Append(Summary(doc));
            return Result.Text(sb.ToString());
        }

        static dynamic Part(ModelDoc2 doc)
        {
            var cfg = Model.CfgName(doc);
            var mgr = doc.Extension.get_DimXpertManager(cfg, true);
            if (mgr == null) throw new InvalidOperationException("DimXpert is not available for this part (configuration " + cfg + ").");
            return mgr.DimXpertPart;
        }

        static string Select(ModelDoc2 doc, Dictionary<string, object> a, int min)
        {
            object o;
            var spec = a.TryGetValue("select", out o) ? o as object[] : null;
            if (spec == null || spec.Length < min) return "select is a list: [{\"face\":\"plane\",\"normal\":\"-Z\",\"largest\":true}, …]";
            if (spec.Length == 0) return null;
            return Sw.SelectSpec(doc, spec);
        }

        // ------------------------------------------------------------------ list
        static Result List(ModelDoc2 doc, dynamic dx, double um)
        {
            var sb = new StringBuilder();
            var anns = (object[])dx.GetAnnotations() ?? new object[0];
            sb.Append(anns.Length + " DimXpert annotation(s):");
            foreach (dynamic x in anns)
            {
                string line = "\n  " + (string)x.Name + " | " + TypeName(x);
                try
                {
                    dynamic f = x.Feature;
                    line += " | " + ((object)f == null ? "NO FEATURE" : (string)f.Name);
                }
                catch { }
                var an = x.GetDisplayEntity() as Annotation;
                if (an != null)
                {
                    var sp = an.GetSpecificAnnotation();
                    var dd = sp as DisplayDimension;
                    var dt = sp as DatumTag;
                    var g = sp as Gtol;
                    if (dd != null) line += " | " + DimText(dd, um);
                    if (dt != null) line += " | datum " + dt.GetLabel();
                    if (g != null) line += " | " + Frame(g);
                    if (an.IsDangling()) line += " | DANGLING";
                }
                sb.Append(line);
            }
            // frames grouped with a dimension are not in GetAnnotations
            foreach (Annotation an in (object[])doc.Extension.GetAnnotations() ?? new object[0])
            {
                if (!an.IsDimXpert()) continue;
                var g = an.GetSpecificAnnotation() as Gtol;
                if (g == null) continue;
                bool listed = anns.Any(x => { try { return ((dynamic)x).GetDisplayEntity() is Annotation && ((Annotation)((dynamic)x).GetDisplayEntity()).GetName() == an.GetName(); } catch { return false; } });
                if (!listed) sb.Append("\n  " + an.GetName() + " | frame (grouped) | " + Frame(g) + (an.IsDangling() ? " | DANGLING" : ""));
            }
            sb.Append('\n').Append(Summary(doc));
            return Result.Text(sb.ToString());
        }

        static string TypeName(dynamic x)
        {
            try
            {
                int t = System.Convert.ToInt32((object)x.Type);
                var e = InteropType("swDimXpertAnnotationType_e");
                var n = e == null ? null : Enum.GetName(e, t);
                return n == null ? t.ToString() : n.Replace("swDimXpertAnnotationType_", "").Replace("swDimXpert", "");
            }
            catch { return "?"; }
        }

        /// A type of the installed swdimxpert interop (not referenced by the build).
        static Type InteropType(string name)
        {
            foreach (var asm in Interop.Loaded)
            {
                var t = asm.GetType("SolidWorks.Interop.swdimxpert." + name, false);
                if (t != null) return t;
            }
            return null;
        }

        /// Sets a property through the interop interface: the late binder cannot set array-valued properties
        /// such as DimXpertDimensionOption.FeatureSelectorOptions.
        static void SetProp(object com, string name, object value)
        {
            foreach (var iface in new[] { "IDimXpertDimensionOption", "DimXpertDimensionOption", "IDimXpertAutoDimSchemeOption" })
            {
                var t = InteropType(iface);
                var p = t == null ? null : t.GetProperty(name);
                if (p == null || !t.IsInstanceOfType(com)) continue;
                p.SetValue(com, value, null);
                return;
            }
            com.GetType().InvokeMember(name, System.Reflection.BindingFlags.SetProperty, null, com, new[] { value });
        }

        static string DimText(DisplayDimension dd, double um)
        {
            var d = dd.GetDimension2(0);
            if (d == null) return "";
            double nom = d.SystemValue;
            var t = d.Tolerance;
            string s = F(nom / um);
            int tt = t.Type;
            if (tt != (int)swTolType_e.swTolNONE)
            {
                double lo = t.GetMinValue(), hi = t.GetMaxValue();
                s += tt == (int)swTolType_e.swTolLIMIT ? " limits " + F((nom + hi) / um) + "/" + F((nom + lo) / um)
                   : " " + F(lo / um) + "/+" + F(hi / um);
            }
            return s;
        }

        static string Frame(Gtol g)
        {
            var s = new StringBuilder();
            for (short i = 1; i <= g.GetFrameCount(); i++)
            {
                var v = g.GetFrameValues(i) as string[];
                var sy = g.GetFrameSymbols3(i) as string[];
                s.Append("[" + (sy == null ? "" : string.Join(" ", sy.Where(x => !string.IsNullOrEmpty(x)))) + " " + (v == null ? "" : string.Join(" ", v.Where(x => !string.IsNullOrEmpty(x)))) + "]");
            }
            return s.ToString();
        }

        /// One line with the totals and every problem sw_check would report for DimXpert.
        static string Summary(ModelDoc2 doc)
        {
            var sb = new StringBuilder();
            var info = Model.CheckDimXpert(doc, sb);
            return (sb.Length == 0 ? "check: no DimXpert problems" : "check:\n" + sb.ToString().TrimEnd()) + (info == null ? "" : " (" + info + ")");
        }

        // ------------------------------------------------------------------ limits on dimensions
        /// dims: [{"nominal":44.525 | "name":"Diámetro1@", "limits":[44.45,44.60] | "dev":[-0.075,0.075], "style":"limit|bilateral|symmetric"}]
        /// Values in document units. A nominal matches every DimXpert dimension with that value (±0.0005).
        static Result Limits(ModelDoc2 doc, dynamic dx, Dictionary<string, object> a, double um)
        {
            object o;
            var items = a.TryGetValue("dims", out o) ? o as object[] : null;
            if (items == null) return Result.Fail("dims is a list: [{\"nominal\":44.525,\"limits\":[44.45,44.6]}]");
            var anns = ((object[])dx.GetAnnotations() ?? new object[0]).Cast<dynamic>().ToList();
            var dims = new List<KeyValuePair<string, DisplayDimension>>();
            foreach (var x in anns)
            {
                var an = x.GetDisplayEntity() as Annotation;
                var dd = an == null ? null : an.GetSpecificAnnotation() as DisplayDimension;
                if (dd != null) dims.Add(new KeyValuePair<string, DisplayDimension>((string)x.Name, dd));
            }
            var sb = new StringBuilder();
            foreach (var it in items)
            {
                var d = it as Dictionary<string, object>;
                if (d == null) return Result.Fail("each dims item is an object");
                List<KeyValuePair<string, DisplayDimension>> hit;
                string what;
                if (d.TryGetValue("name", out o))
                {
                    var n = Convert.ToString(o, Inv);
                    hit = dims.Where(x => x.Key.StartsWith(n, StringComparison.OrdinalIgnoreCase)).ToList();
                    what = n;
                }
                else if (d.TryGetValue("nominal", out o))
                {
                    double nom = Len(o, um);
                    hit = dims.Where(x => Math.Abs(x.Value.GetDimension2(0).SystemValue - nom) <= 0.0005 * um).ToList();
                    what = F(nom / um);
                }
                else return Result.Fail("each dims item needs nominal or name");
                if (hit.Count == 0)
                    return Result.Fail("no DimXpert dimension " + what + ". Dimensions: " + string.Join(", ", dims.Select(x => x.Key + "=" + F(x.Value.GetDimension2(0).SystemValue / um))));

                double lo, hi;   // deviations in meters
                object lim;
                foreach (var h in hit)
                {
                    var dim = h.Value.GetDimension2(0);
                    double nom = dim.SystemValue;
                    if (d.TryGetValue("limits", out lim)) { var l = Pair(lim, um); lo = l[0] - nom; hi = l[1] - nom; }
                    else if (d.TryGetValue("dev", out lim)) { var l = Pair(lim, um); lo = l[0]; hi = l[1]; }
                    else return Result.Fail("each dims item needs limits:[lo,hi] or dev:[lower,upper]");
                    string style = (d.TryGetValue("style", out o) ? Convert.ToString(o, Inv) : "limit").ToLowerInvariant();
                    int type = style == "symmetric" && Math.Abs(lo + hi) < 1e-12 ? (int)swTolType_e.swTolSYMMETRIC
                             : style == "bilateral" || style == "symmetric" ? (int)swTolType_e.swTolBILAT : (int)swTolType_e.swTolLIMIT;
                    dim.Tolerance.Type = type;
                    dim.Tolerance.SetValues(lo, hi);
                    int dec = d.TryGetValue("decimals", out o) ? Convert.ToInt32(o, Inv) : Decimals(lim, 2);
                    h.Value.SetPrecision3(dec, dec, dec, dec);
                    sb.Append((sb.Length > 0 ? "\n" : "") + h.Key + " " + F(nom / um) + " → " + F((nom + hi) / um) + "/" + F((nom + lo) / um));
                }
            }
            doc.ForceRebuild3(false);
            return Result.Text(sb.ToString());
        }

        // ------------------------------------------------------------------ delete
        /// items: [{"type":"CircularRunout", "not_on":20.065}, {"type":"DistanceBetween","nominal":5.7}, {"name":"Planitud1@"}]
        /// type: a substring of the type `list` shows (English, language neutral); nominal: the dimension's value;
        /// on / not_on: the nominal of a size dimension of the same DimXpert feature (e.g. the runout of the Ø20 bore).
        static Result Delete(ModelDoc2 doc, dynamic dx, Dictionary<string, object> a, double um)
        {
            object o;
            var items = a.TryGetValue("items", out o) ? o as object[] : null;
            if (items == null) return Result.Fail("delete needs items: [{\"type\":\"CircularRunout\",\"not_on\":20.065}, {\"type\":\"DistanceBetween\",\"nominal\":5.7}]");
            var anns = ((object[])dx.GetAnnotations() ?? new object[0]).Cast<dynamic>().ToList();
            Func<dynamic, string> feat = x => { try { dynamic f = x.Feature; return (object)f == null ? "" : (string)f.Name; } catch { return ""; } };
            Func<dynamic, Dimension> dimOf = x =>
            {
                var an = x.GetDisplayEntity() as Annotation;
                var dd = an == null ? null : an.GetSpecificAnnotation() as DisplayDimension;
                return dd == null ? null : dd.GetDimension2(0);
            };
            Func<object, HashSet<string>> featuresWith = v =>
            {
                double nom = Len(v, um);
                return new HashSet<string>((IEnumerable<string>)anns.Where(x => { var d = dimOf(x); return d != null && Math.Abs(d.SystemValue - nom) <= 0.0005 * um; })
                    .Select(x => (string)feat(x)).ToList());
            };
            var drop = new List<dynamic>();
            foreach (var it in items)
            {
                var d = it as Dictionary<string, object>;
                if (d == null) return Result.Fail("each delete item is an object");
                IEnumerable<dynamic> hit = anns;
                if (d.TryGetValue("name", out o)) { var n = Convert.ToString(o, Inv); hit = hit.Where(x => ((string)x.Name).StartsWith(n, StringComparison.OrdinalIgnoreCase)); }
                if (d.TryGetValue("type", out o)) { var t = Convert.ToString(o, Inv); hit = hit.Where(x => TypeName(x).IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0); }
                if (d.TryGetValue("nominal", out o)) { double nom = Len(o, um); hit = hit.Where(x => { var dm = dimOf(x); return dm != null && Math.Abs(dm.SystemValue - nom) <= 0.0005 * um; }); }
                if (d.TryGetValue("on", out o)) { var fs = featuresWith(o); hit = hit.Where(x => fs.Contains(feat(x))); }
                if (d.TryGetValue("not_on", out o)) { var fs = featuresWith(o); hit = hit.Where(x => !fs.Contains(feat(x))); }
                if (d.Count == 0) return Result.Fail("an empty delete item would delete everything: use action clean");
                var l = hit.ToList();
                if (l.Count == 0) return Result.Fail("nothing matches " + string.Join(", ", d.Select(kv => kv.Key + "=" + Convert.ToString(kv.Value, Inv))) + ": nothing deleted. See action list.");
                foreach (var x in l) if (!drop.Any(y => (string)y.Name == (string)x.Name)) drop.Add(x);
            }
            var sb = new StringBuilder();
            foreach (var x in drop)
            {
                string name = x.Name;
                var an = x.GetDisplayEntity() as Annotation;
                doc.ClearSelection2(true);
                bool ok = an != null && an.Select3(false, null) && doc.Extension.DeleteSelection2(0);
                sb.Append((sb.Length > 0 ? "\n" : "") + (ok ? "deleted " : "NOT deleted ") + name + " (" + TypeName(x) + ")");
            }
            doc.ClearSelection2(true);
            doc.ForceRebuild3(false);
            return Result.Text(sb.ToString());
        }

        // ------------------------------------------------------------------ helpers
        /// A length in document units; text with a unit ("0.05mm") is converted, text without one is document units too.
        static double Len(object o, double um)
        {
            var s = o as string;
            double d;
            if (s != null && !double.TryParse(s.Trim(), NumberStyles.Float, Inv, out d)) return (double)Reflect.Convert(o, typeof(double));
            return Convert.ToDouble(s != null ? (object)s.Trim() : o, Inv) * um;
        }
        static double[] Pair(object o, double um)
        {
            var l = ((System.Collections.IEnumerable)o).Cast<object>().Select(x => Len(x, um)).ToArray();
            if (l.Length != 2) throw new ArgumentException("limits/dev are two numbers");
            return new[] { Math.Min(l[0], l[1]), Math.Max(l[0], l[1]) };
        }
        /// Decimals written in the given numbers (44.45 → 2, 20.130 given as 20.13 → 2), at least `min`, at most 4.
        static int Decimals(object o, int min)
        {
            int n = min;
            foreach (var x in ((System.Collections.IEnumerable)o).Cast<object>())
            {
                var s = Convert.ToString(x, Inv);
                int p = s.IndexOf('.');
                if (p >= 0) n = Math.Max(n, s.Length - p - 1);
            }
            return Math.Min(n, 4);
        }
        static string Str(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) && v != null ? Convert.ToString(v, Inv) : null; }
        static bool Bool(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) && v is bool && (bool)v; }
        static string F(double v) { return Math.Round(v, 4).ToString("0.####", Inv); }
    }
}
