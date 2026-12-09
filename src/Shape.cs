// Selection by shape: faces and edges found by their geometry (plane with a normal and an offset, cylinder of a diameter
// and an axis, circular edge…) instead of a pick point or a translated name. Used by every `select` list (sw_feature,
// sw_call, sw_dimxpert, sw_drawing).
//   {"face":"plane","normal":"+Z","offset":"35.5mm"}   {"face":"cylinder","diameter":"44.5mm","axis":"Z"}
//   {"edge":"circle","diameter":8}   tie-breaks: "largest" | "smallest" | "nth":2 | "near":[x,y,z] | "all":true
//   in an assembly: "component":"Eje-1" (the geometry is then given in assembly coordinates)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using SolidWorks.Interop.sldworks;

namespace Jeannot
{
    public static class Shape
    {
        public static bool IsShapeSpec(Dictionary<string, object> d) { return d.ContainsKey("face") || d.ContainsKey("edge"); }

        class Cand
        {
            public Entity Ent;
            public string Kind;        // plane, cylinder, cone, sphere, torus, other / line, circle, other
            public double Size;        // diameter (m) of cylinders, spheres, circles; 0 otherwise
            public double[] Dir;       // plane: outward normal; cylinder/cone: axis; circle: axis; line: direction
            public double[] Root;      // a point of the plane / axis / line, circle centre
            public double[] Center;    // middle of the bounding box
            public double Measure;     // area (m²) of faces, length (m) of edges
            public bool Moved;         // geometry transformed to assembly coordinates
        }

        /// Selects the entities that match; returns null, or why nothing (or too much) matched with the candidates listed.
        public static string Select(ModelDoc2 doc, Dictionary<string, object> d, int mark)
        {
            double um; Sw.DocUnit(doc, out um);
            string unit = um == 0.001 ? "mm" : um == 0.0254 ? "in" : um == 1 ? "m" : "u";
            bool face = d.ContainsKey("face");
            string kind = (Convert.ToString(face ? d["face"] : d["edge"], CultureInfo.InvariantCulture) ?? "any").ToLowerInvariant();
            if (kind == "true" || kind == "") kind = "any";
            object o;
            double tol = d.TryGetValue("tol", out o) ? Len(o, um) : 1e-5;

            // where the geometry lives: the part, or one component of an assembly
            Component2 comp = null;
            double[] xf = null;
            IEnumerable<Body2> bodies;
            if (d.TryGetValue("component", out o))
            {
                var asm = doc as AssemblyDoc;
                if (asm == null) return "component= only works in an assembly";
                comp = FindComponent(asm, Convert.ToString(o, CultureInfo.InvariantCulture));
                if (comp == null) return "no component named " + o;
                object info;
                bodies = ((object[])comp.GetBodies3(0, out info) ?? new object[0]).Cast<Body2>();
                var t = comp.Transform2;
                if (t != null) xf = (double[])t.ArrayData;
            }
            else
            {
                if (!(doc is PartDoc)) return "shape selection works in parts; in an assembly add \"component\":\"<name>\"";
                bodies = Sw.Bodies(doc);
            }

            var all = new List<Cand>();
            foreach (var b in bodies)
            {
                if (face) foreach (Face2 f in (object[])b.GetFaces() ?? new object[0]) all.Add(FaceCand(f, xf));
                else foreach (Edge e in (object[])b.GetEdges() ?? new object[0]) all.Add(EdgeCand(e, xf));
            }

            // filters
            var c = all.Where(x => kind == "any" || x.Kind == kind).ToList();
            string why = (face ? "faces" : "edges") + (kind == "any" ? "" : " of type " + kind);
            if (d.TryGetValue("diameter", out o))
            {
                double dia = Len(o, um);
                c = c.Where(x => x.Size > 0 && Math.Abs(x.Size - dia) <= tol).ToList();
                why += ", Ø" + F(dia / um) + unit;
            }
            if (d.TryGetValue("normal", out o) || d.TryGetValue("axis", out o))
            {
                bool normal = d.ContainsKey("normal");
                var v = Vec(normal ? d["normal"] : d["axis"]);
                if (v == null) return "normal/axis is \"+X\", \"-Z\", \"Y\"… or [x,y,z]";
                // a plane's normal is signed (it points out of the material); axes and line directions are not
                c = c.Where(x => x.Dir != null && (normal && x.Kind == "plane" ? Dot(x.Dir, v) > 1 - 1e-6 : Math.Abs(Dot(x.Dir, v)) > 1 - 1e-6)).ToList();
                why += normal ? ", normal " + Show(v) : ", axis " + Show(v);
            }
            if (d.TryGetValue("offset", out o))
            {
                // the plane's coordinate along its normal axis, the axis taken positive (z for +Z and for -Z)
                double off = Len(o, um);
                c = c.Where(x => x.Kind == "plane" && Math.Abs(Dot(x.Root, Positive(x.Dir)) - off) <= tol).ToList();
                why += ", offset " + F(off / um) + unit;
            }
            double[] near = null;
            if (d.TryGetValue("near", out o)) near = Point(o, um);

            if (c.Count == 0) return "no " + why + " found. " + Listing(all.Where(x => kind == "any" || x.Kind == kind).ToList(), near, um, unit, 15);

            // tie-breaks
            List<Cand> pick;
            if (Bool(d, "all")) pick = c;
            else if (near != null) pick = new List<Cand> { c.OrderBy(x => Dist(x, near)).First() };
            else if (Bool(d, "largest")) pick = new List<Cand> { c.OrderByDescending(x => x.Measure).First() };
            else if (Bool(d, "smallest")) pick = new List<Cand> { c.OrderBy(x => x.Measure).First() };
            else if (d.TryGetValue("nth", out o))
            {
                int n = Convert.ToInt32(o, CultureInfo.InvariantCulture);
                var ord = Ordered(c);
                if (n < 1 || n > ord.Count) return "nth=" + n + " but " + ord.Count + " " + why + " match. " + Listing(c, null, um, unit, 15);
                pick = new List<Cand> { ord[n - 1] };
            }
            else if (c.Count == 1) pick = c;
            else return c.Count + " " + why + " match: add near, largest, smallest, nth (order below) or all. " + Listing(c, null, um, unit, 15);

            foreach (var p in pick)
                if (!Select(doc, comp, p.Ent, mark)) return "matched but could not select: " + Describe(p, um, unit);
            return null;
        }

        static bool Select(ModelDoc2 doc, Component2 comp, Entity e, int mark)
        {
            if (comp != null)
            {
                // the component's bodies may give entities in the part's context: take the assembly-context one
                var ctx = comp.GetCorrespondingEntity(e) as Entity;
                if (ctx != null) e = ctx;
            }
            return e.Select4(true, Sw.Data(doc, mark));
        }

        // ------------------------------------------------------------------ candidates
        static Cand FaceCand(Face2 f, double[] xf)
        {
            var c = new Cand { Ent = (Entity)f, Kind = "other" };
            try { c.Measure = f.GetArea(); } catch { }
            var box = f.GetBox() as double[];
            if (box != null) c.Center = new[] { (box[0] + box[3]) / 2, (box[1] + box[4]) / 2, (box[2] + box[5]) / 2 };
            var s = f.GetSurface() as Surface;
            if (s != null)
            {
                if (s.IsPlane())
                {
                    var p = (double[])s.PlaneParams;
                    c.Kind = "plane"; c.Root = new[] { p[3], p[4], p[5] };
                    var n = f.Normal as double[];
                    c.Dir = Unit(n ?? new[] { p[0], p[1], p[2] });
                }
                else if (s.IsCylinder())
                {
                    var p = (double[])s.CylinderParams;
                    c.Kind = "cylinder"; c.Root = new[] { p[0], p[1], p[2] }; c.Dir = Unit(new[] { p[3], p[4], p[5] }); c.Size = 2 * p[6];
                }
                else if (s.IsCone())
                {
                    var p = (double[])s.ConeParams;
                    c.Kind = "cone"; c.Root = new[] { p[0], p[1], p[2] }; c.Dir = Unit(new[] { p[3], p[4], p[5] });
                }
                else if (s.IsSphere())
                {
                    var p = (double[])s.SphereParams;
                    c.Kind = "sphere"; c.Root = new[] { p[0], p[1], p[2] }; c.Size = 2 * p[3];
                }
                else if (s.IsTorus()) c.Kind = "torus";
            }
            Move(c, xf);
            return c;
        }

        static Cand EdgeCand(Edge e, double[] xf)
        {
            var c = new Cand { Ent = (Entity)e, Kind = "other" };
            var cv = e.GetCurve() as Curve;
            var cp = e.GetCurveParams2() as double[];
            if (cp != null)
            {
                c.Center = new[] { (cp[0] + cp[3]) / 2, (cp[1] + cp[4]) / 2, (cp[2] + cp[5]) / 2 };
                try { if (cv != null) c.Measure = cv.GetLength3(cp[6], cp[7]); } catch { }
            }
            if (cv != null)
            {
                if (cv.IsCircle())
                {
                    var p = (double[])cv.CircleParams;
                    c.Kind = "circle"; c.Root = new[] { p[0], p[1], p[2] }; c.Dir = Unit(new[] { p[3], p[4], p[5] }); c.Size = 2 * p[6];
                    c.Center = c.Root;
                }
                else if (cv.IsLine())
                {
                    var p = (double[])cv.LineParams;
                    c.Kind = "line"; c.Root = new[] { p[0], p[1], p[2] }; c.Dir = Unit(new[] { p[3], p[4], p[5] });
                }
            }
            Move(c, xf);
            return c;
        }

        /// Component geometry → assembly coordinates (SOLIDWORKS transform: rotation rows a0..a8, translation a9..a11, scale a12).
        static void Move(Cand c, double[] t)
        {
            if (t == null) return;
            c.Moved = true;
            Func<double[], bool, double[]> tr = (p, point) =>
            {
                if (p == null) return null;
                var s = t.Length > 12 ? t[12] : 1;
                return new[] {
                    (p[0] * t[0] + p[1] * t[3] + p[2] * t[6]) * (point ? s : 1) + (point ? t[9] : 0),
                    (p[0] * t[1] + p[1] * t[4] + p[2] * t[7]) * (point ? s : 1) + (point ? t[10] : 0),
                    (p[0] * t[2] + p[1] * t[5] + p[2] * t[8]) * (point ? s : 1) + (point ? t[11] : 0) };
            };
            c.Root = tr(c.Root, true); c.Center = tr(c.Center, true); c.Dir = tr(c.Dir, false);
        }

        internal static Component2 FindComponent(AssemblyDoc asm, string name)
        {
            var comps = ((object[])asm.GetComponents(false) ?? new object[0]).Cast<Component2>().ToList();
            return comps.FirstOrDefault(x => string.Equals(x.Name2, name, StringComparison.OrdinalIgnoreCase))
                ?? comps.FirstOrDefault(x => x.Name2.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase));
        }

        // ------------------------------------------------------------------ listing
        /// The order used by nth: by centre x, then y, then z (rounded to 0.01 mm so equal positions tie).
        static List<Cand> Ordered(List<Cand> c)
        {
            Func<double, double> r = v => Math.Round(v * 1e5);
            return c.OrderBy(x => x.Center == null ? 0 : r(x.Center[0])).ThenBy(x => x.Center == null ? 0 : r(x.Center[1]))
                    .ThenBy(x => x.Center == null ? 0 : r(x.Center[2])).ToList();
        }

        static string Listing(List<Cand> c, double[] near, double um, string unit, int max)
        {
            var ord = near != null ? c.OrderBy(x => Dist(x, near)).ToList() : Ordered(c);
            var sb = new StringBuilder("Candidates (" + c.Count + (c.Count > max ? ", first " + max : "") + "; nth order):");
            int i = 0;
            foreach (var x in ord.Take(max)) sb.Append("\n  " + (++i) + ". " + Describe(x, um, unit));
            if (c.Count == 0) sb.Append(" none of that type");
            return sb.ToString();
        }

        static string Describe(Cand x, double um, string unit)
        {
            var s = new StringBuilder(x.Kind);
            if (x.Size > 0) s.Append(" Ø" + F(x.Size / um));
            if (x.Kind == "plane") s.Append(" normal " + Show(x.Dir) + " offset " + F(Dot(x.Root, Positive(x.Dir)) / um));
            else if (x.Dir != null) s.Append((x.Kind == "line" ? " dir " : " axis ") + Show(Positive(x.Dir)));
            if (x.Center != null) s.Append(" at (" + F(x.Center[0] / um) + ", " + F(x.Center[1] / um) + ", " + F(x.Center[2] / um) + ")");
            bool isFace = x.Ent is Face2;
            if (x.Measure > 0) s.Append(isFace ? " area " + F(x.Measure / um / um) + " " + unit + "²" : " length " + F(x.Measure / um));
            return s.Append(" " + unit).ToString().Replace(" " + unit + "² " + unit, " " + unit + "²");
        }

        // ------------------------------------------------------------------ small helpers
        /// A length in document units; text with a unit ("20mm") is converted, text without one is document units too.
        internal static double Len(object o, double um)
        {
            var s = o as string;
            double d;
            if (s != null && !double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return (double)Reflect.Convert(o, typeof(double));
            return Convert.ToDouble(s != null ? (object)s.Trim() : o, CultureInfo.InvariantCulture) * um;
        }
        internal static double[] Point(object o, double um)
        {
            var a = ((System.Collections.IEnumerable)o).Cast<object>().Select(x => Len(x, um)).ToArray();
            return a.Length == 3 ? a : null;
        }
        static double[] Vec(object o)
        {
            var s = o as string;
            if (s != null)
            {
                s = s.Trim().ToUpperInvariant();
                double sign = s.StartsWith("-") ? -1 : 1;
                s = s.TrimStart('+', '-');
                if (s == "X") return new[] { sign, 0, 0 };
                if (s == "Y") return new[] { 0, sign, 0 };
                if (s == "Z") return new[] { 0, 0, sign };
                return null;
            }
            var a = ((System.Collections.IEnumerable)o).Cast<object>().Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray();
            return a.Length == 3 ? Unit(a) : null;
        }
        static double[] Unit(double[] v)
        {
            double n = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
            return n == 0 ? v : new[] { v[0] / n, v[1] / n, v[2] / n };
        }
        /// The same line with its largest component positive (axes have no sense).
        static double[] Positive(double[] v)
        {
            if (v == null) return new double[3];
            int k = Math.Abs(v[0]) >= Math.Abs(v[1]) && Math.Abs(v[0]) >= Math.Abs(v[2]) ? 0 : Math.Abs(v[1]) >= Math.Abs(v[2]) ? 1 : 2;
            return v[k] < 0 ? new[] { -v[0], -v[1], -v[2] } : v;
        }
        static double Dot(double[] a, double[] b) { return a == null || b == null ? 0 : a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        static double Dist(Cand c, double[] p)
        {
            // distance to the entity itself; for a component (geometry moved to assembly coordinates) to its centre
            if (!c.Moved)
                try
                {
                    var q = c.Ent is Face2 ? (double[])((Face2)c.Ent).GetClosestPointOn(p[0], p[1], p[2])
                          : c.Ent is Edge ? (double[])((Edge)c.Ent).GetClosestPointOn(p[0], p[1], p[2]) : null;
                    if (q != null) return Math.Sqrt((q[0] - p[0]) * (q[0] - p[0]) + (q[1] - p[1]) * (q[1] - p[1]) + (q[2] - p[2]) * (q[2] - p[2]));
                }
                catch { }
            var m = c.Center ?? new double[3];
            return Math.Sqrt((m[0] - p[0]) * (m[0] - p[0]) + (m[1] - p[1]) * (m[1] - p[1]) + (m[2] - p[2]) * (m[2] - p[2]));
        }
        static bool Bool(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) && o is bool && (bool)o; }
        static string F(double v) { return Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture); }
        static string Show(double[] v)
        {
            if (v == null) return "?";
            string[] ax = { "X", "Y", "Z" };
            for (int k = 0; k < 3; k++) if (Math.Abs(Math.Abs(v[k]) - 1) < 1e-6) return (v[k] > 0 ? "+" : "-") + ax[k];
            return "[" + F(v[0]) + "," + F(v[1]) + "," + F(v[2]) + "]";
        }
    }
}
