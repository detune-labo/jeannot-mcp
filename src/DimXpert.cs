// sw_dimxpert: DimXpert on the target part, following the procedure verified in recipe/dimxpert-gtol-api-limits:
// clean → defaults (before the scheme) → datums → auto scheme → size dimensions and limits. Faces are chosen with the
// usual `select` list (shape selection works). Typed against the swdimxpert interop of the installation (resolved at run time).
// Frames the API cannot create or edit without leaving them dangling are not offered: they go on the drawing.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using DX = SolidWorks.Interop.swdimxpert;

namespace Jeannot
{
    public static class DimXpert
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const int Counterbore = 256, Countersink = 512, CompoundHole = 32768;

        /// The datums of the part on a cylindrical face (label → the DimXpert size dimension of that face, as "Ø20.07", or "").
        static Dictionary<string, string> CylinderDatums(ModelDoc2 doc)
        {
            var r = new Dictionary<string, string>();
            var anns = ((object[])doc.Extension.GetAnnotations() ?? new object[0]).Cast<Annotation>().ToList();
            foreach (var an in anns.Where(x => x.GetType() == (int)swAnnotationType_e.swDatumTag))
            {
                var face = ((object[])an.GetAttachedEntities3() ?? new object[0]).OfType<Face2>().FirstOrDefault();
                if (face == null) continue;
                var surf = face.GetSurface() as Surface;
                if (surf == null || !surf.IsCylinder()) continue;
                string size = "";
                foreach (var d in anns.Where(x => x.GetType() == (int)swAnnotationType_e.swDisplayDimension && x.IsDimXpert()))
                {
                    var ents = (object[])d.GetAttachedEntities3() ?? new object[0];
                    if (!ents.OfType<Face2>().Any(f => Conn.App.IsSame(f, face) == (int)swObjectEquality.swObjectSame)) continue;
                    var dd = d.GetSpecificAnnotation() as DisplayDimension;
                    if (dd == null || dd.Type2 != (int)swDimensionType_e.swDiameterDimension) continue;
                    size = "Ø" + (dd.GetDimension2(0).SystemValue * 1000).ToString("0.###", Inv);
                    break;
                }
                r[((DatumTag)an.GetSpecificAnnotation()).GetLabel()] = size;
            }
            return r;
        }

        /// ISO 5459: the datum of a feature of size (a cylinder: its axis) sits on that feature's size dimension line. DimXpert
        /// does that with the datum's leader type "Dimension", which the API cannot set (tested 10/12/2026: InsertDatum with the
        /// dimension selected, SetAttachedEntities, the macro recorder: none does it): the agent asks the user, in teach mode.
        static string LeaderHint(ModelDoc2 doc, List<string> before)
        {
            var sb = new StringBuilder();
            foreach (var kv in CylinderDatums(doc).Where(x => !before.Contains(x.Key)))
            {
                string dim = kv.Value.Length > 0 ? kv.Value : null;
                sb.Append("\ndatum " + kv.Key + " is on a cylinder: ISO 5459 puts its triangle on the line of " + (dim ?? "its diameter (add a size dimension first: action size)") +
                    " (its axis is the datum), set with the leader type Dimension, which the API cannot set. Ask the user: sw_progress teach=\"" +
                    Progress.L("En el árbol DimXpert, editá el datum " + kv.Key + ": Directriz = Cota, elegí la cota " + (dim ?? "de su diámetro") + " y aceptá.",
                               "In the DimXpert tree, edit datum " + kv.Key + ": Leader = Dimension, pick the " + (dim ?? "diameter") + " dimension, OK.") +
                    "\" (with no reaction within 20 s it goes to the report as a correction by hand). Check it on a drawing afterwards.");
            }
            return sb.ToString();
        }

        public static Result Run(string action, Dictionary<string, object> a)
        {
            var doc = Conn.Doc;
            if (!(doc is PartDoc)) return Result.Fail("sw_dimxpert works on a part: make it the target with sw_file activate.");
            action = (action ?? "list").ToLowerInvariant();
            double um; Sw.DocUnit(doc, out um);
            var sb = new StringBuilder();
            DX.DimXpertPart dx = Part(doc);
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
                        // Ⓜ: the scheme puts it on frames of features of size (perpendicularity of a bore, datum references) and on
                        // positions unless these are off: the drawing then shows modifiers nobody asked for
                        var toggles = new[] {
                            new { k = "mmc", p = swUserPreferenceToggle_e.swPartDimXpertGeometricApplyMMC, d = "Ⓜ on features of size and their datum references" },
                            new { k = "position_mmc", p = swUserPreferenceToggle_e.swPartDimXpertGeometricPositionAtMMC, d = "Ⓜ on position tolerances" },
                        };
                        foreach (var n in toggles)
                            if (a.TryGetValue(n.k, out o) && o is bool) { doc.Extension.SetUserPreferenceToggle((int)n.p, 0, (bool)o); any = true; }
                        sb.Append(any ? "defaults set (they apply to frames and dimensions the next scheme creates):" : "current defaults (give flatness, perpendicularity, position, runout, profile, distance, diameter… in document units; mmc, position_mmc true|false):");
                        foreach (var n in names)
                            sb.Append("\n  " + n.k + " = " + F(doc.Extension.GetUserPreferenceDouble((int)n.p, 0) / um) + "  (" + n.d + ")");
                        foreach (var n in toggles)
                            sb.Append("\n  " + n.k + " = " + (doc.Extension.GetUserPreferenceToggle((int)n.p, 0) ? "true" : "false") + "  (" + n.d + ")");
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
                        var datumsBefore = CylinderDatums(doc).Keys.ToList();
                        doc.Extension.SetUserPreferenceString((int)swUserPreferenceStringValue_e.swDetailingNextDatumFeatureLabel, 0, label);
                        int before = (int)dx.GetAnnotationCount();
                        DX.DimXpertDimensionOption op = dx.GetDimOption();
                        op.DatumLength = a.TryGetValue("length", out o) ? Len(o, um) : 0.012;
                        op.FeatureSelectorOptions = new int[] { 0 };
                        bool ok = dx.InsertDatum(op);
                        doc.ClearSelection2(true);
                        int after = (int)dx.GetAnnotationCount();
                        if (after <= before) return Result.Fail("datum " + label + " was not created (InsertDatum " + ok + "). After a clean, save first; the face must be a plane or a feature of size.");
                        sb.Append("datum " + label + " created");
                        sb.Append(LeaderHint(doc, datumsBefore));
                        break;
                    }

                case "scheme":
                    {
                        if (!a.ContainsKey("select")) return Result.Fail("scheme needs select: the primary datum face (a plane) first, then the secondary (a cylinder on turned parts)…");
                        var err = Select(doc, a, 0);
                        if (err != null) return Result.Fail(err);
                        int before = (int)dx.GetAnnotationCount();
                        var cylBefore = CylinderDatums(doc).Keys.ToList();
                        // datums placed beforehand are expected; anything else means a scheme already ran
                        int done = ((object[])dx.GetAnnotations() ?? new object[0]).Count(x => TypeName(x) != "Datum");
                        if (done > 0 && !Bool(a, "again"))
                        {
                            doc.ClearSelection2(true);
                            return Result.Fail("the part already has " + done + " DimXpert annotation(s) besides datums: running the scheme again duplicates features. Use action clean first, or again:true.");
                        }
                        DX.DimXpertAutoDimSchemeOption opt = dx.GetAutoDimSchemeOption();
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
                        sb.Append(LeaderHint(doc, cylBefore));
                        // mmc=false does not always keep Ⓜ off: a flange's bore (chamfered at both ends, datum B on it before
                        // the scheme) got one (15/12); a plain revolved or extruded ring, with or without datum B first, did not.
                        // Cause not isolated: say so, since the frame cannot be edited by API
                        if (!doc.Extension.GetUserPreferenceToggle((int)swUserPreferenceToggle_e.swPartDimXpertGeometricApplyMMC, 0))
                        {
                            var stray = ((object[])dx.GetAnnotations() ?? new object[0]).Cast<DX.DimXpertAnnotation>().Where(x =>
                            {
                                var g = (x.GetDisplayEntity() as Annotation) == null ? null : ((Annotation)x.GetDisplayEntity()).GetSpecificAnnotation() as Gtol;
                                return g != null && TypeName(x) != "GeoTol_Position" && Frame(g).Contains("MOD-MMC");
                            }).ToList();
                            if (stray.Count > 0)
                                sb.Append("\nWARNING Ⓜ although mmc=false on " + string.Join(", ", stray.Select(x => x.Name))
                                    + ": SOLIDWORKS added it anyway (seen on a chamfered bore; cause not isolated). Frames cannot be edited by API:"
                                    + " leave it as a correction by hand (sw_progress teach=\"DimXpert: editá el marco y quitá la Ⓜ\" or manual=) and say so in the report.");
                        }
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
                            DX.DimXpertDimensionOption op = dx.GetDimOption();
                            op.FeatureSelectorOptions = action == "size" ? new int[] { 0 } : new int[] { 0, 0 };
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

                case "views":
                    return Views(doc, a, um);

                case "gtol":
                case "frame":
                    return Result.Fail("Geometric frames are not created or edited in the part: the API leaves them empty or dangling, or " +
                        "does not keep the change (recipe/dimxpert-gtol-api-limits, retested 11/12/2026). Set their values with action defaults " +
                        "before the scheme and delete the ones you do not want. A frame the scheme does not make: ask the user to add it by hand " +
                        "(sw_progress teach=\"MBD Dimension > Geometric Tolerance on <face>: <symbol> <value> <datums>\"; with no answer it is left " +
                        "as a correction by hand). Never draw it on the drawing instead: it would have no link to the part.");

                default:
                    return Result.Fail("action: list | clean | defaults | datum | scheme | size | location | delete | views");
            }
            sb.Append('\n').Append(Summary(doc));
            return Result.Text(sb.ToString());
        }

        // ------------------------------------------------------------------ annotation views
        /// One annotation, as the views action names it: datum A, frame ⌖ Ø0.14 A C, size Ø20.07…, and its name.
        public static string AnnoId(Annotation an, double um)
        {
            string s;
            var dt = an.GetSpecificAnnotation() as DatumTag;
            var g = an.GetSpecificAnnotation() as Gtol;
            var dd = an.GetSpecificAnnotation() as DisplayDimension;
            if (dt != null) s = "datum " + dt.GetLabel();
            else if (g != null) s = "frame " + Frame(g);
            else if (dd != null) s = "dimension " + DimText(dd, um);
            else s = "annotation";
            return s + " (" + an.GetName() + ")";
        }

        static string AxisName(double x, double y, double z)
        {
            if (Math.Abs(x) > 0.99) return x > 0 ? "+X" : "-X";
            if (Math.Abs(y) > 0.99) return y > 0 ? "+Y" : "-Y";
            if (Math.Abs(z) > 0.99) return z > 0 ? "+Z" : "-Z";
            return F(x) + "," + F(y) + "," + F(z);
        }

        /// The part's annotation views with their DimXpert annotations; move:[datum labels, names or text] to:'front' (a standard
        /// view or the view number) moves them there. A drawing view takes a DimXpert annotation only from the annotation view that
        /// looks at the model as it does: an annotation in a view the drawing does not use never reaches the sheet.
        static Result Views(ModelDoc2 doc, Dictionary<string, object> a, double um)
        {
            var avs = ((object[])doc.Extension.AnnotationViews ?? new object[0]).Cast<AnnotationView>().ToList();
            Func<AnnotationView, string> std = av =>
            {
                var r = (double[])av.GetViewRotation();
                return Sw.ViewAlong(doc, r[2], r[5], r[8]);
            };
            Func<AnnotationView, List<Annotation>> anns = av => ((object[])av.Annotations ?? new object[0]).OfType<Annotation>().Where(x => x.IsDimXpert()).ToList();
            var sb = new StringBuilder();
            object o;
            var move = a.TryGetValue("move", out o) ? (o as object[] ?? new[] { o }).Select(x => System.Convert.ToString(x, Inv).Trim()).Where(x => x.Length > 0).ToList() : null;
            if (move != null && move.Count > 0)
            {
                var to = Str(a, "to");
                if (string.IsNullOrEmpty(to)) return Result.Fail("views move needs to: a standard view ('front', 'top', 'right'…) or the annotation view's number from action views.");
                int n;
                // several annotation views can look the same way (turned about it): a drawing view takes the annotations of one
                // of them only (verified 17/12: datum A and flatness, moved by direction into the first one, never reached the
                // section, which took the 16 of the other): by name, the one holding most annotations
                var same = avs.Where(av => string.Equals(std(av), to, StringComparison.OrdinalIgnoreCase)).ToList();
                AnnotationView target = int.TryParse(to, out n) && n >= 1 && n <= avs.Count ? avs[n - 1]
                    : same.OrderByDescending(av => anns(av).Count).FirstOrDefault();
                if (same.Count > 1 && !(int.TryParse(to, out n)))
                    sb.Append("annotation views " + string.Join(" and ", same.Select(av => (avs.IndexOf(av) + 1).ToString())) + " all look as '" + to
                        + "': into view " + (avs.IndexOf(target) + 1) + ", the one with most annotations (a drawing view takes those of one only)\n");
                if (target == null) return Result.Fail("no annotation view looks as '" + to + "' does: see action views (the part's annotation views and where they look).");
                var picked = new List<Annotation>(); var missing = new List<string>();
                var all = avs.Where(av => av != target).SelectMany(anns).ToList();
                foreach (var m in move)
                {
                    // an exact name wins: 'Elemento de detalle1' must not also take 'Elemento de detalle12' by its text
                    var exact = all.Where(an => string.Equals(an.GetName(), m, StringComparison.OrdinalIgnoreCase)).ToList();
                    var hit = exact.Count > 0 ? exact : all.Where(an =>
                    {
                        var dt = an.GetSpecificAnnotation() as DatumTag;
                        if (dt != null && string.Equals(dt.GetLabel(), m, StringComparison.OrdinalIgnoreCase)) return true;
                        if (string.Equals(an.GetName(), m, StringComparison.OrdinalIgnoreCase)) return true;
                        // part of the text (GTOL-FLAT, Ø20.07…) only from 3 characters: "A" is a datum label
                        return m.Length >= 3 && AnnoId(an, um).IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0;
                    }).ToList();
                    if (hit.Count == 0) missing.Add(m);
                    foreach (var h in hit) if (!picked.Contains(h)) picked.Add(h);
                }
                if (picked.Count == 0) return Result.Fail("nothing to move: " + string.Join(", ", missing) + " is in no other annotation view (see action views).");
                // object[] gives RPC_E_SERVERFAULT: the annotations go as dispatch pointers
                var arr = picked.Select(x => new System.Runtime.InteropServices.DispatchWrapper(x)).ToArray();
                bool ok = target.MoveAnnotations(arr);
                doc.ForceRebuild3(false);
                int idx = avs.IndexOf(target) + 1;
                var now = anns(target);
                var movedList = picked.Where(p => now.Any(x => x.GetName() == p.GetName())).ToList();
                var stayed = picked.Where(p => !movedList.Contains(p)).ToList();
                const string why = "SOLIDWORKS moves a plane's datum only into a view that shows its face edge-on, and kept diameter dimensions and " +
                    "cylinder datums in their view in every test (MoveAnnotations answers true and does nothing)";
                if (movedList.Count == 0) return Result.Fail("nothing moved to annotation view " + idx + " (MoveAnnotations " + ok + "): " + why + ". Pick another view (action views).");
                sb.Append("moved " + movedList.Count + " of " + picked.Count + " to annotation view " + idx + (std(target) == null ? "" : " ('" + std(target) + "')") + ": "
                    + string.Join(", ", movedList.Select(p => AnnoId(p, um))));
                if (stayed.Count > 0) sb.Append("\nNOT moved: " + string.Join(", ", stayed.Select(p => AnnoId(p, um))) + " (" + why + ")");
                if (missing.Count > 0) sb.Append("\nnot found: " + string.Join(", ", missing));
                sb.Append("\nThey keep their place in the model: on the drawing they come where SOLIDWORKS projects them; check with sw_view.\n\n");
            }
            int k = 0;
            foreach (var av in avs)
            {
                k++;
                var list = anns(av);
                var r = (double[])av.GetViewRotation();
                sb.Append("annotation view " + k + ": looks along " + AxisName(r[2], r[5], r[8]) + (std(av) == null ? "" : " = '" + std(av) + "' view")
                    + ", " + list.Count + " DimXpert annotation(s)" + (av.IsShown() ? "" : ", hidden") + "\n");
                foreach (var an in list) sb.Append("  " + AnnoId(an, um) + "\n");
            }
            var dup = avs.Where(av => anns(av).Count > 0).GroupBy(av => { var r = (double[])av.GetViewRotation(); return AxisName(r[2], r[5], r[8]); }).Where(g => g.Count() > 1).ToList();
            foreach (var g in dup)
            {
                var main = g.OrderByDescending(av => anns(av).Count).First();
                sb.Append("WARNING annotation views " + string.Join(" and ", g.Select(av => (avs.IndexOf(av) + 1).ToString())) + " both look along " + g.Key
                    + " (turned about it): a drawing view takes the annotations of only one of them. Gather them into one: move=[…] to='" + (avs.IndexOf(main) + 1) + "'.\n");
            }
            sb.Append("A drawing view takes DimXpert annotations only from the annotation view that looks as it does (a section: as its parent).");
            return Result.Text(sb.ToString());
        }

        static DX.DimXpertPart Part(ModelDoc2 doc)
        {
            var cfg = Model.CfgName(doc);
            var mgr = doc.Extension.get_DimXpertManager(cfg, true);
            if (mgr == null) throw new InvalidOperationException("DimXpert is not available for this part (configuration " + cfg + ").");
            return (DX.DimXpertPart)mgr.DimXpertPart;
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
        /// Where a DimXpert feature's faces are, in model doc units: two features of one size (a hub split by a groove gives
        /// two Ø40, each with its own runout) are told apart only by this. The bounding box of its faces, per axis.
        static string Extent(DX.DimXpertFeature f, double um)
        {
            try
            {
                var faces = f.GetFaces() as object[];
                if (faces == null || faces.Length == 0) return "";
                double[] b = null;
                foreach (Face2 fc in faces.OfType<Face2>())
                {
                    var q = (double[])fc.GetBox();
                    if (q == null) continue;
                    if (b == null) b = (double[])q.Clone();
                    else for (int i = 0; i < 3; i++) { b[i] = Math.Min(b[i], q[i]); b[i + 3] = Math.Max(b[i + 3], q[i + 3]); }
                }
                if (b == null) return "";
                Func<int, string> ax = i => "XYZ"[i] + " " + F(b[i] / um) + ".." + F(b[i + 3] / um);
                return " (" + faces.Length + " face" + (faces.Length > 1 ? "s" : "") + ", " + ax(0) + " " + ax(1) + " " + ax(2) + ")";
            }
            catch { return ""; }
        }

        static Result List(ModelDoc2 doc, DX.DimXpertPart dx, double um)
        {
            var sb = new StringBuilder();
            var anns = (object[])dx.GetAnnotations() ?? new object[0];
            sb.Append(anns.Length + " DimXpert annotation(s):");
            foreach (DX.DimXpertAnnotation x in anns)
            {
                string line = "\n  " + x.Name + " | " + TypeName(x);
                try
                {
                    var f = x.Feature;
                    line += " | " + (f == null ? "NO FEATURE" : f.Name + Extent(f, um));
                }
                catch { }
                var an = x.GetDisplayEntity() as Annotation;
                if (an != null)
                {
                    var sp = an.GetSpecificAnnotation();
                    var dd = sp as DisplayDimension;
                    var dt = sp as DatumTag;
                    var g = sp as Gtol;
                    if (dd != null) line += " | " + (DxText(x, dd) ?? DimText(dd, um));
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
                bool listed = anns.Any(x => { try { var de = ((DX.DimXpertAnnotation)x).GetDisplayEntity() as Annotation; return de != null && de.GetName() == an.GetName(); } catch { return false; } });
                if (!listed) sb.Append("\n  " + an.GetName() + " | frame (grouped) | " + Frame(g) + (an.IsDangling() ? " | DANGLING" : ""));
            }
            sb.Append('\n').Append(Summary(doc));
            return Result.Text(sb.ToString());
        }

        /// The annotation's type as `list` shows it (English enum name, language neutral): Datum, GeoTol_CircularRunout…
        static string TypeName(object o)
        {
            var x = o as DX.DimXpertAnnotation;
            if (x == null) return "?";
            try { return x.Type.ToString().Replace("swDimXpertAnnotationType_", "").Replace("swDimXpert", ""); }
            catch { return "?"; }
        }

        /// Value of an angular DimXpert dimension (radians in the API: before, 90° was listed as 1570.7963) or of one whose
        /// display dimension is a placeholder (chamfer dimensions carry 1e-7): read from the DimXpert annotation.
        /// Linear values come in document units. Null: use the display dimension.
        static string DxText(DX.DimXpertAnnotation x, DisplayDimension dd)
        {
            try
            {
                var t = x as DX.DimXpertDimensionTolerance;
                if (t == null) return null;
                var ch = x as DX.DimXpertChamferDimTol;
                bool ang = x.Type.ToString().IndexOf("Angle", StringComparison.OrdinalIgnoreCase) >= 0
                        || (ch != null && ch.ChamferType == DX.swDimXpertChamferDimensionType_e.swDimXpertChamferDimensionType_Angle);
                var d0 = dd.GetDimension2(0);
                bool placeholder = d0 == null || Math.Abs(d0.SystemValue) < 1e-6;
                if (!ang && !placeholder) return null;
                double k = ang ? 180 / Math.PI : 1;
                string unit = ang ? "°" : "";
                double nom = t.GetNominalValue(), up = 0, lo = 0;
                string s = F(nom * k) + unit;
                if (t.GetUpperAndLowerLimit(ref up, ref lo) && (Math.Abs(up - nom) > 1e-12 || Math.Abs(nom - lo) > 1e-12))
                    s += t.DimensionType == DX.swDimXpertDimensionToleranceType_e.swDimXpertDimTolType_LimitDimension
                        ? " limits " + F(up * k) + unit + "/" + F(lo * k) + unit
                        : " " + F((lo - nom) * k) + "/+" + F((up - nom) * k) + unit;
                return s;
            }
            catch { return null; }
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
        static Result Limits(ModelDoc2 doc, DX.DimXpertPart dx, Dictionary<string, object> a, double um)
        {
            object o;
            var items = a.TryGetValue("dims", out o) ? o as object[] : null;
            if (items == null) return Result.Fail("dims is a list: [{\"nominal\":44.525,\"limits\":[44.45,44.6]}]");
            var anns = ((object[])dx.GetAnnotations() ?? new object[0]).Cast<DX.DimXpertAnnotation>().ToList();
            var dims = new List<KeyValuePair<string, DisplayDimension>>();
            foreach (var x in anns)
            {
                var an = x.GetDisplayEntity() as Annotation;
                var dd = an == null ? null : an.GetSpecificAnnotation() as DisplayDimension;
                if (dd != null) dims.Add(new KeyValuePair<string, DisplayDimension>(x.Name, dd));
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
        static Result Delete(ModelDoc2 doc, DX.DimXpertPart dx, Dictionary<string, object> a, double um)
        {
            object o;
            var items = a.TryGetValue("items", out o) ? o as object[] : null;
            if (items == null) return Result.Fail("delete needs items: [{\"type\":\"CircularRunout\",\"not_on\":20.065}, {\"type\":\"DistanceBetween\",\"nominal\":5.7}]");
            var anns = ((object[])dx.GetAnnotations() ?? new object[0]).Cast<DX.DimXpertAnnotation>().ToList();
            Func<DX.DimXpertAnnotation, string> feat = x => { try { var f = x.Feature; return f == null ? "" : f.Name; } catch { return ""; } };
            Func<DX.DimXpertAnnotation, Dimension> dimOf = x =>
            {
                var an = x.GetDisplayEntity() as Annotation;
                var dd = an == null ? null : an.GetSpecificAnnotation() as DisplayDimension;
                return dd == null ? null : dd.GetDimension2(0);
            };
            Func<object, HashSet<string>> featuresWith = v =>
            {
                double nom = Len(v, um);
                return new HashSet<string>(anns.Where(x => { var d = dimOf(x); return d != null && Math.Abs(d.SystemValue - nom) <= 0.0005 * um; })
                    .Select(x => feat(x)));
            };
            var drop = new List<DX.DimXpertAnnotation>();
            foreach (var it in items)
            {
                var d = it as Dictionary<string, object>;
                if (d == null) return Result.Fail("each delete item is an object");
                IEnumerable<DX.DimXpertAnnotation> hit = anns;
                if (d.TryGetValue("name", out o)) { var n = Convert.ToString(o, Inv); hit = hit.Where(x => x.Name.StartsWith(n, StringComparison.OrdinalIgnoreCase)); }
                if (d.TryGetValue("type", out o)) { var t = Convert.ToString(o, Inv); hit = hit.Where(x => TypeName(x).IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0); }
                if (d.TryGetValue("nominal", out o)) { double nom = Len(o, um); hit = hit.Where(x => { var dm = dimOf(x); return dm != null && Math.Abs(dm.SystemValue - nom) <= 0.0005 * um; }); }
                if (d.TryGetValue("on", out o)) { var fs = featuresWith(o); hit = hit.Where(x => fs.Contains(feat(x))); }
                if (d.TryGetValue("not_on", out o)) { var fs = featuresWith(o); hit = hit.Where(x => !fs.Contains(feat(x))); }
                if (d.Count == 0) return Result.Fail("an empty delete item would delete everything: use action clean");
                var l = hit.ToList();
                if (l.Count == 0) return Result.Fail("nothing matches " + string.Join(", ", d.Select(kv => kv.Key + "=" + Convert.ToString(kv.Value, Inv))) + ": nothing deleted. See action list.");
                foreach (var x in l) if (!drop.Any(y => y.Name == x.Name)) drop.Add(x);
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
