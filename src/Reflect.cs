// Universal discovery and control by reflection over the interop assemblies of the installation:
//   sw_api_reflect  exact signatures, members and enum values of any API type (no help page needed)
//   sw_inspect      live object: real COM type and property values (selection, feature, definition, component…)
//   sw_call         call any method / set any property of any reachable object, with named JSON arguments
//   sw_feature      create or modify any feature through its *FeatureData object
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Jeannot
{
    public static class Reflect
    {
        // ------------------------------------------------------------------ type catalogue
        static Dictionary<string, Type> types;
        static Dictionary<string, KeyValuePair<Type, int>> enumMembers;

        static Dictionary<string, Type> Types
        {
            get
            {
                if (types != null) return types;
                var t = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
                var e = new Dictionary<string, KeyValuePair<Type, int>>(StringComparer.OrdinalIgnoreCase);
                foreach (var a in Interop.Loaded)
                {
                    Type[] all;
                    try { all = a.GetExportedTypes(); } catch (ReflectionTypeLoadException x) { all = x.Types.Where(y => y != null).ToArray(); }
                    foreach (var ty in all)
                    {
                        if (!t.ContainsKey(ty.Name)) t[ty.Name] = ty;
                        if (ty.IsEnum)
                            foreach (var n in Enum.GetNames(ty))
                                if (!e.ContainsKey(n)) e[n] = new KeyValuePair<Type, int>(ty, System.Convert.ToInt32(Enum.Parse(ty, n)));
                    }
                }
                enumMembers = e;
                return types = t;
            }
        }

        /// "IFeatureManager", "FeatureManager" or "swEndConditions_e". Prefers the I-interface (it carries the members).
        public static Type FindType(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Type t;
            if (!name.StartsWith("I") || !Types.ContainsKey(name))
                if (Types.TryGetValue("I" + name, out t) && t.IsInterface) return t;
            return Types.TryGetValue(name, out t) ? t : null;
        }

        static IEnumerable<Type> WithBases(Type t)
        {
            yield return t;
            foreach (var i in t.GetInterfaces()) yield return i;
        }

        static IEnumerable<MethodInfo> Methods(Type t)
        {
            return WithBases(t).SelectMany(x => x.GetMethods()).Where(m => !m.IsSpecialName);
        }

        static IEnumerable<PropertyInfo> Props(Type t)
        {
            return WithBases(t).SelectMany(x => x.GetProperties());
        }

        public static string Short(Type t)
        {
            if (t == null) return "void";
            if (t.IsByRef) return Short(t.GetElementType());
            if (t.IsArray) return Short(t.GetElementType()) + "[]";
            switch (t.FullName)
            {
                case "System.Void": return "void";
                case "System.Object": return "object";
                case "System.String": return "string";
                case "System.Int32": return "int";
                case "System.Int16": return "short";
                case "System.Double": return "double";
                case "System.Boolean": return "bool";
            }
            return t.Name;
        }

        public static string Signature(MethodInfo m)
        {
            return Short(m.ReturnType) + " " + m.Name + "(" + string.Join(", ", m.GetParameters().Select(p =>
                (p.IsOut ? "out " : p.ParameterType.IsByRef ? "ref " : "") + Short(p.ParameterType) + " " + p.Name)) + ")";
        }

        static string PropSig(PropertyInfo p)
        {
            var idx = p.GetIndexParameters();
            return Short(p.PropertyType) + " " + p.Name + (idx.Length > 0 ? "[" + string.Join(", ", idx.Select(i => Short(i.ParameterType) + " " + i.Name)) + "]" : "") +
                   " {" + (p.CanRead ? " get;" : "") + (p.CanWrite ? " set;" : "") + " }";
        }

        // ------------------------------------------------------------------ sw_api_reflect
        public static Result ApiReflect(string query, string filter, int limit)
        {
            if (string.IsNullOrWhiteSpace(query)) return Result.Fail("Missing name.");
            if (Interop.Loaded.Count == 0) return Result.Fail("No interop assemblies found in the SOLIDWORKS installation.");
            limit = limit <= 0 ? 60 : limit;
            var sb = new StringBuilder();
            string typeName = query, member = null;
            int dot = query.LastIndexOf('.');
            if (dot > 0) { typeName = query.Substring(0, dot); member = query.Substring(dot + 1); }
            var t = FindType(typeName);
            if (t != null && member != null)
            {
                foreach (var m in Methods(t).Where(x => x.Name.Equals(member, StringComparison.OrdinalIgnoreCase)).Distinct())
                    sb.Append(Signature(m)).Append('\n');
                foreach (var p in Props(t).Where(x => x.Name.Equals(member, StringComparison.OrdinalIgnoreCase)).Distinct())
                    sb.Append(PropSig(p)).Append('\n');
                if (sb.Length == 0) return Result.Fail(t.Name + " has no member " + member + ". Try sw_api_reflect name=" + t.Name + " filter=" + member);
                sb.Append("(docs: sw_docs_search \"" + member + " " + t.Name + "\" scope=api)");
                return Result.Text(sb.ToString());
            }
            if (t != null && dot < 0)
            {
                if (t.IsEnum)
                {
                    sb.Append("enum ").Append(t.Name).Append(" (").Append(t.Assembly.GetName().Name).Append(")\n");
                    foreach (var n in Enum.GetNames(t).Where(x => filter == null || x.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).Take(limit * 3))
                        sb.Append(n).Append(" = ").Append(System.Convert.ToInt64(Enum.Parse(t, n))).Append('\n');
                    return Result.Text(sb.ToString());
                }
                var ms = Methods(t).Where(m => filter == null || m.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                    .GroupBy(m => Signature(m)).Select(g => g.First()).OrderBy(m => m.Name).ToList();
                var ps = Props(t).Where(p => filter == null || p.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                    .GroupBy(p => p.Name).Select(g => g.First()).OrderBy(p => p.Name).ToList();
                sb.Append(t.IsInterface ? "interface " : "class ").Append(t.Name).Append(" (").Append(t.Assembly.GetName().Name).Append("): ")
                  .Append(ms.Count).Append(" methods, ").Append(ps.Count).Append(" properties").Append(filter != null ? " matching '" + filter + "'" : "").Append('\n');
                int k = 0;
                foreach (var p in ps) { if (k++ >= limit) break; sb.Append("  ").Append(PropSig(p)).Append('\n'); }
                foreach (var m in ms) { if (k++ >= limit) break; sb.Append("  ").Append(Signature(m)).Append('\n'); }
                if (k >= limit) sb.Append("… more: use filter= or raise limit\n");
                return Result.Text(sb.ToString());
            }
            // Fuzzy: type names, then member names across every type.
            var q = query.ToLowerInvariant();
            var tl = Types.Values.Where(x => x.Name.ToLowerInvariant().Contains(q)).Select(x => x.Name).Distinct().OrderBy(x => x.Length).Take(20).ToList();
            if (tl.Count > 0) sb.Append("types: ").Append(string.Join(", ", tl)).Append('\n');
            var en = Types.Count > 0 ? enumMembers.Keys.Where(x => x.ToLowerInvariant().Contains(q)).OrderBy(x => x.Length).Take(15).Select(x => x + "=" + enumMembers[x].Value + " (" + enumMembers[x].Key.Name + ")").ToList() : new List<string>();
            if (en.Count > 0) sb.Append("enum values: ").Append(string.Join(", ", en)).Append('\n');
            var mem = Types.Values.Where(x => x.IsInterface && x.Name.StartsWith("I"))
                .SelectMany(x => x.GetMethods().Where(m => !m.IsSpecialName).Select(m => x.Name + "." + m.Name)
                    .Concat(x.GetProperties().Select(p => x.Name + "." + p.Name)))
                .Where(x => x.Substring(x.IndexOf('.') + 1).ToLowerInvariant().Contains(q)).Distinct()
                .OrderBy(x => x.Length).Take(30).ToList();
            if (mem.Count > 0) sb.Append("members: ").Append(string.Join(", ", mem)).Append('\n');
            if (sb.Length == 0) return Result.Fail("Nothing named like '" + query + "' in the interop assemblies. Try sw_docs_search.");
            return Result.Text(sb.ToString());
        }

        // ------------------------------------------------------------------ object resolution
        /// Base: app | doc | sel[:N] | feature:NAME | def:NAME | sketch:NAME | component:NAME | $key
        /// then "/Member/Member()" segments (property get or zero-argument method), e.g. "doc/FeatureManager".
        public static object Resolve(string target)
        {
            if (string.IsNullOrEmpty(target) || target == "doc") return Conn.Doc;
            var parts = target.Split('/');
            object o = Base(parts[0].Trim());
            for (int i = 1; i < parts.Length; i++)
            {
                if (o == null) throw new InvalidOperationException("'" + string.Join("/", parts.Take(i)) + "' is null.");
                o = Get(o, parts[i].Trim().TrimEnd(')').TrimEnd('('));
            }
            return o;
        }

        static object Base(string b)
        {
            if (b == "app") return Conn.App;
            if (b == "doc") return Conn.Doc;
            if (b.StartsWith("$")) { object v; if (!Sw.State.TryGetValue(b.Substring(1), out v)) throw new InvalidOperationException("No saved object " + b + ". Saved: " + string.Join(", ", Sw.State.Keys.Select(k => "$" + k))); return v; }
            if (b == "sel" || b.StartsWith("sel:"))
            {
                int n = b.Length > 4 ? int.Parse(b.Substring(4)) : 1;
                var sm = (SelectionMgr)Conn.Doc.SelectionManager;
                if (sm.GetSelectedObjectCount2(-1) < n) throw new InvalidOperationException("Selection has " + sm.GetSelectedObjectCount2(-1) + " item(s).");
                return sm.GetSelectedObject6(n, -1);
            }
            int c = b.IndexOf(':');
            if (c > 0)
            {
                var kind = b.Substring(0, c);
                var name = b.Substring(c + 1);
                var doc = Conn.Doc;
                if (kind == "feature" || kind == "def" || kind == "sketch")
                {
                    var f = Sw.Feature(doc, name);
                    if (f == null) throw new InvalidOperationException("No feature named '" + name + "'.");
                    return kind == "feature" ? f : kind == "def" ? f.GetDefinition() : f.GetSpecificFeature2();
                }
                if (kind == "component")
                {
                    var asm = doc as AssemblyDoc;
                    if (asm == null) throw new InvalidOperationException("Active document is not an assembly.");
                    var comp = asm.GetComponentByName(name);
                    if (comp == null) throw new InvalidOperationException("No component '" + name + "' (use the instance name, e.g. 'Gear-1').");
                    return comp;
                }
            }
            throw new InvalidOperationException("Unknown target '" + b + "'. Use app, doc, sel[:N], feature:NAME, def:NAME, sketch:NAME, component:NAME or $saved.");
        }

        /// Name of the interop interface that best describes a COM object (e.g. "IFeature").
        public static string ComName(object o)
        {
            if (o == null) return "null";
            if (!Marshal.IsComObject(o)) return o.GetType().Name;
            var t = ComType(o, null);
            return t != null ? t.Name : "__ComObject";
        }

        static List<Type> comInterfaces;
        static List<Type> ComInterfaces
        {
            get
            {
                if (comInterfaces != null) return comInterfaces;
                comInterfaces = Types.Values.Distinct()
                    .Where(t => t.IsInterface && t.IsImport && t.Name.StartsWith("I") && t.GetCustomAttributes(typeof(GuidAttribute), false).Length > 0)
                    .ToList();
                return comInterfaces;
            }
        }

        /// Every interop interface the object answers to (QueryInterface over all known IIDs).
        public static List<Type> Supported(object o)
        {
            var list = new List<Type>();
            if (o == null || !Marshal.IsComObject(o)) return list;
            IntPtr unk = Marshal.GetIUnknownForObject(o);
            try
            {
                foreach (var t in ComInterfaces)
                {
                    Guid iid = t.GUID;
                    IntPtr p;
                    if (Marshal.QueryInterface(unk, ref iid, out p) == 0) { Marshal.Release(p); list.Add(t); }
                }
            }
            finally { Marshal.Release(unk); }
            return list;
        }

        /// IDispatch type info usually fails for SOLIDWORKS objects, so the type is found by QueryInterface:
        /// the supported interface with the most members is the most specific one (IFace2 over IEntity…).
        public static Type ComType(object o, string asType)
        {
            if (!string.IsNullOrEmpty(asType)) return FindType(asType);
            if (o == null) return null;
            if (!Marshal.IsComObject(o)) return o.GetType();
            try
            {
                var n = Microsoft.VisualBasic.Information.TypeName(o);
                if (n != null && n != "__ComObject" && n != "_ComObject") { var t = FindType(n); if (t != null) return t; }
            }
            catch { }
            return Supported(o).OrderByDescending(t => t.GetMembers().Length).FirstOrDefault();
        }

        static object Get(object o, string member)
        {
            var t = ComType(o, null);
            if (t != null)
            {
                var p = Props(t).FirstOrDefault(x => x.Name.Equals(member, StringComparison.OrdinalIgnoreCase) && x.GetIndexParameters().Length == 0);
                if (p != null) return p.GetValue(o, null);
                var m = Methods(t).FirstOrDefault(x => x.Name.Equals(member, StringComparison.OrdinalIgnoreCase) && x.GetParameters().Length == 0);
                if (m != null) return m.Invoke(o, null);
            }
            // Late binding through IDispatch as a last resort
            return o.GetType().InvokeMember(member, BindingFlags.GetProperty | BindingFlags.InvokeMethod, null, o, null);
        }

        // ------------------------------------------------------------------ formatting
        public static string Format(object v, int max = 12)
        {
            if (v == null) return "null";
            if (v is string) { var s = (string)v; return "\"" + (s.Length > 120 ? s.Substring(0, 120) + "…" : s) + "\""; }
            if (v is double) return ((double)v).ToString("G6", CultureInfo.InvariantCulture);
            if (v is float) return ((float)v).ToString("G6", CultureInfo.InvariantCulture);
            if (v is bool) return (bool)v ? "true" : "false";
            if (v is Array)
            {
                var a = (Array)v;
                var items = a.Cast<object>().Take(max).Select(x => Format(x, 3));
                return "[" + string.Join(", ", items) + (a.Length > max ? ", … (" + a.Length + ")" : "") + "]";
            }
            if (Marshal.IsComObject(v)) return "<" + ComName(v) + ">";
            if (v is IConvertible) return System.Convert.ToString(v, CultureInfo.InvariantCulture);
            return "<" + v.GetType().Name + ">";
        }

        // ------------------------------------------------------------------ sw_inspect
        public static Result Inspect(string target, string asType, string filter, bool methods, string save, int limit)
        {
            var o = Resolve(target);
            if (o == null) return Result.Text(target + " = null");
            if (!string.IsNullOrEmpty(save)) Sw.State[save.TrimStart('$')] = o;
            limit = limit <= 0 ? 60 : limit;
            var t = ComType(o, asType);
            var sb = new StringBuilder();
            sb.Append(target).Append(" : ").Append(ComName(o)).Append(t != null && t.Name != ComName(o) ? " (as " + t.Name + ")" : "").Append('\n');
            if (t == null) { sb.Append("No interop type found; pass as=<InterfaceName>."); return Result.Text(sb.ToString()); }
            if (!Marshal.IsComObject(o) && !(o is Array)) { sb.Append("value: ").Append(Format(o, 40)); return Result.Text(sb.ToString()); }
            int k = 0;
            foreach (var p in Props(t).GroupBy(x => x.Name).Select(g => g.First()).OrderBy(x => x.Name))
            {
                if (filter != null && p.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (k++ >= limit) { sb.Append("… more: filter= or limit=\n"); break; }
                if (!p.CanRead || p.GetIndexParameters().Length > 0) { sb.Append("  ").Append(PropSig(p)).Append('\n'); continue; }
                string val;
                try { val = Format(p.GetValue(o, null)); }
                catch (Exception e) { var ie = e.InnerException ?? e; val = "(" + ie.GetType().Name + ")"; }
                sb.Append("  ").Append(p.Name).Append(" = ").Append(val).Append(p.CanWrite ? "" : "  (read-only)").Append('\n');
            }
            if (methods)
            {
                var ms = Methods(t).Where(m => filter == null || m.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                    .Select(m => m.Name).Distinct().OrderBy(x => x).ToList();
                sb.Append("methods (").Append(ms.Count).Append("): ").Append(string.Join(", ", ms.Take(limit * 2))).Append('\n');
                sb.Append("(signature: sw_api_reflect name=").Append(t.Name).Append(".<Method>)\n");
            }
            if (!string.IsNullOrEmpty(save)) sb.Append("saved as $").Append(save.TrimStart('$')).Append('\n');
            return Result.Text(sb.ToString());
        }

        // ------------------------------------------------------------------ argument conversion
        static readonly Regex Unit = new Regex(@"^\s*(-?[0-9]*\.?[0-9]+(?:[eE][-+]?[0-9]+)?)\s*(mm|cm|m|in|inch|ft|deg|rad|°)?\s*$", RegexOptions.Compiled);

        /// "20mm" -> 0.02, "1.5in" -> 0.0381, "30deg" -> 0.5236. Plain numbers are taken as SI (meters, radians).
        public static bool TryUnits(string s, out double v)
        {
            v = 0;
            var m = Unit.Match(s ?? "");
            if (!m.Success) return false;
            v = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            switch (m.Groups[2].Value)
            {
                case "mm": v /= 1000; break;
                case "cm": v /= 100; break;
                case "in": case "inch": v *= 0.0254; break;
                case "ft": v *= 0.3048; break;
                case "deg": case "°": v *= Math.PI / 180; break;
            }
            return true;
        }

        static int EnumValue(string s)
        {
            int total = 0;
            foreach (var part in s.Split('|').Select(x => x.Trim()))
            {
                int n;
                if (int.TryParse(part, out n)) { total |= n; continue; }
                var dummy = Types;
                KeyValuePair<Type, int> e;
                if (!enumMembers.TryGetValue(part, out e)) throw new ArgumentException("Unknown enum value '" + part + "' (sw_api_reflect name=" + part + ").");
                total |= e.Value;
            }
            return total;
        }

        public static object Convert(object j, Type t)
        {
            if (t.IsByRef) t = t.GetElementType();
            if (j == null) return t.IsValueType ? Activator.CreateInstance(t) : null;
            var s = j as string;
            if (s != null && (s.StartsWith("$") || s.StartsWith("feature:") || s.StartsWith("component:") || s.StartsWith("sel") || s == "doc" || s == "app")
                && (t == typeof(object) || t.IsInterface)) return Resolve(s);
            if (t == typeof(double) || t == typeof(float))
            {
                double v;
                if (s != null) { if (!TryUnits(s, out v)) throw new ArgumentException("Not a number: '" + s + "'"); }
                else v = System.Convert.ToDouble(j, CultureInfo.InvariantCulture);
                return t == typeof(float) ? (object)(float)v : v;
            }
            if (t == typeof(int) || t == typeof(short) || t == typeof(long) || t.IsEnum)
            {
                long v = s != null ? EnumValue(s) : System.Convert.ToInt64(j, CultureInfo.InvariantCulture);
                if (t.IsEnum) return Enum.ToObject(t, v);
                return System.Convert.ChangeType(v, t, CultureInfo.InvariantCulture);
            }
            if (t == typeof(bool)) return s != null ? s.Equals("true", StringComparison.OrdinalIgnoreCase) : System.Convert.ToBoolean(j);
            if (t == typeof(string)) return s ?? System.Convert.ToString(j, CultureInfo.InvariantCulture);
            var arr = j as object[];
            if (arr == null && j is System.Collections.ArrayList) arr = ((System.Collections.ArrayList)j).ToArray();
            if (arr != null)
            {
                if (t.IsArray) { var et = t.GetElementType(); var a = Array.CreateInstance(et, arr.Length); for (int i = 0; i < arr.Length; i++) a.SetValue(Convert(arr[i], et), i); return a; }
                // VARIANT: numbers -> double[], strings that name objects -> object[], other strings -> string[], ints marked "int:" -> int[]
                if (arr.All(x => x is string && ((string)x).StartsWith("$") || x is string && ((string)x).Contains(":"))) return arr.Select(x => Resolve((string)x)).ToArray();
                if (arr.All(x => x is string && !TryUnits((string)x, out dummyD))) return arr.Cast<string>().ToArray();
                return arr.Select(x => (double)Convert(x, typeof(double))).ToArray();
            }
            if (t == typeof(object))
            {
                if (s != null) { double v; return TryUnits(s, out v) ? (object)v : s; }
                return j is decimal ? (object)System.Convert.ToDouble(j) : j;
            }
            throw new ArgumentException("Cannot convert " + Format(j) + " to " + Short(t));
        }
        static double dummyD;

        // ------------------------------------------------------------------ sw_call
        /// Calls method (or sets properties) on the object at target. args are matched to parameter names (case-insensitive).
        public static Result Call(string target, string method, Dictionary<string, object> args, Dictionary<string, object> set, string save, string asType)
        {
            var o = Resolve(target);
            if (o == null) return Result.Fail(target + " is null.");
            var t = ComType(o, asType);
            if (t == null) return Result.Fail("Cannot find the interop type of " + target + " (" + ComName(o) + "); pass as=<Interface>.");
            var sb = new StringBuilder();
            if (set != null)
                foreach (var kv in set)
                {
                    var p = Props(t).FirstOrDefault(x => x.Name.Equals(kv.Key, StringComparison.OrdinalIgnoreCase) && x.CanWrite);
                    if (p == null) return Result.Fail(t.Name + " has no writable property " + kv.Key + ".");
                    p.SetValue(o, Convert(kv.Value, p.PropertyType), null);
                    sb.Append(p.Name).Append(" = ").Append(Format(p.GetValue(o, null))).Append('\n');
                }
            if (string.IsNullOrEmpty(method)) return Result.Text(sb.Length > 0 ? sb.ToString() : "Nothing to do: give method or set.");
            args = args ?? new Dictionary<string, object>();
            var cands = Methods(t).Where(m => m.Name.Equals(method, StringComparison.OrdinalIgnoreCase)).GroupBy(Signature).Select(g => g.First()).ToList();
            if (cands.Count == 0)
            {
                var prop = Props(t).FirstOrDefault(x => x.Name.Equals(method, StringComparison.OrdinalIgnoreCase));
                if (prop != null && prop.CanRead && prop.GetIndexParameters().Length == 0) return Finish(sb, prop.GetValue(o, null), save, null, null);
                return Result.Fail(t.Name + " has no method " + method + ". Try sw_api_reflect name=" + t.Name + " filter=" + method);
            }
            var keys = new HashSet<string>(args.Keys, StringComparer.OrdinalIgnoreCase);
            var mi = cands.OrderBy(m => m.GetParameters().Count(p => !keys.Contains(p.Name) && !p.IsOut)).ThenBy(m => m.GetParameters().Length).First();
            var ps = mi.GetParameters();
            var missing = ps.Where(p => !keys.Contains(p.Name) && !p.IsOut && !p.IsOptional).Select(p => p.Name).ToList();
            var unknown = keys.Where(k => !ps.Any(p => p.Name.Equals(k, StringComparison.OrdinalIgnoreCase))).ToList();
            // Unknown names are an error; missing ones get 0 / false / "" / null and are reported, so long
            // signatures (FeatureExtrusion3 has 23 parameters) only need the arguments that matter.
            if (unknown.Count > 0 || (missing.Count > 0 && args.Count == 0 && ps.Length > 0))
                return Result.Fail((unknown.Count > 0 ? "Unknown: " + string.Join(", ", unknown) + ". " : "Give args. ") + "Signature: " + Signature(mi));
            if (missing.Count > 0) sb.Append("defaulted: ").Append(string.Join(", ", missing)).Append(" | ");
            var values = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                var key = args.Keys.FirstOrDefault(k => k.Equals(ps[i].Name, StringComparison.OrdinalIgnoreCase));
                if (key != null) values[i] = Convert(args[key], ps[i].ParameterType);
                else if (ps[i].IsOptional && ps[i].DefaultValue != DBNull.Value) values[i] = ps[i].DefaultValue;
                else values[i] = ps[i].ParameterType == typeof(string) ? "" : Convert(null, ps[i].ParameterType);
            }
            object ret;
            try { ret = mi.Invoke(o, values); }
            catch (TargetInvocationException e) { var ie = e.InnerException ?? e; return Result.Fail(mi.Name + " threw " + ie.GetType().Name + ": " + ie.Message); }
            var outs = ps.Where(p => p.ParameterType.IsByRef).Select(p => p.Name + "=" + Format(values[Array.IndexOf(ps, p)])).ToList();
            return Finish(sb, ret, save, mi, outs);
        }

        /// args given as a list ([0] instead of {FilletType:0}): name them after the parameters, in order,
        /// of the overload with that many inputs. Anything else (or no match) stays null.
        public static Dictionary<string, object> Positional(string target, string method, object list)
        {
            var arr = list as System.Collections.IList;
            if (arr == null || string.IsNullOrEmpty(method)) return null;
            object o; try { o = Resolve(target); } catch { return null; }
            var t = o == null ? null : ComType(o, null);
            if (t == null) return null;
            var mi = Methods(t).Where(m => m.Name.Equals(method, StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault(m => m.GetParameters().Count(p => !p.IsOut) == arr.Count)
                ?? Methods(t).Where(m => m.Name.Equals(method, StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault(m => m.GetParameters().Count(p => !p.IsOut) >= arr.Count);
            if (mi == null) return null;
            var d = new Dictionary<string, object>();
            int i = 0;
            foreach (var p in mi.GetParameters().Where(p => !p.IsOut)) { if (i >= arr.Count) break; d[p.Name] = arr[i++]; }
            return d;
        }

        static Result Finish(StringBuilder sb, object ret, string save, MethodInfo mi, List<string> outs)
        {
            sb.Append(mi != null && mi.ReturnType == typeof(void) ? "ok" : "-> " + Format(ret, 20));
            var feat = ret as Feature;
            if (feat != null) { bool w; int ec = feat.GetErrorCode2(out w); sb.Append(" ").Append(feat.Name).Append(" [").Append(feat.GetTypeName2()).Append("]").Append(ec != 0 ? (w ? " WARNING " : " ERROR ") + (swFeatureError_e)ec : ""); }
            if (outs != null && outs.Count > 0) sb.Append("  out: ").Append(string.Join(", ", outs));
            if (ret != null && (Marshal.IsComObject(ret) || ret is Array))
            {
                Sw.State["last"] = ret;
                if (!string.IsNullOrEmpty(save)) Sw.State[save.TrimStart('$')] = ret;
                sb.Append("  (saved as $").Append(string.IsNullOrEmpty(save) ? "last" : save.TrimStart('$')).Append(")");
            }
            return Result.Text(sb.ToString(), false) ;
        }

        // ------------------------------------------------------------------ sw_feature
        /// Create: type (swFeatureNameID_e name, e.g. "swFmFillet" or "Fillet"), optional select, set, calls.
        /// Modify: modify = feature name; set/calls apply to its definition, then ModifyDefinition.
        public static Result Feature(string type, string modify, object[] select, Dictionary<string, object> set, object[] calls, string name)
        {
            var doc = Conn.Doc;
            var fm = doc.FeatureManager;
            object def;
            Feature existing = null;
            if (!string.IsNullOrEmpty(modify))
            {
                existing = Sw.Feature(doc, modify);
                if (existing == null) return Result.Fail("No feature named '" + modify + "'.");
                def = existing.GetDefinition();
                if (def == null) return Result.Fail(modify + " has no definition object (use sw_call on feature:" + modify + ").");
                var acc = Methods(ComType(def, null)).FirstOrDefault(m => m.Name == "AccessSelections");
                if (acc != null) acc.Invoke(def, new object[] { doc, null });
            }
            else
            {
                if (string.IsNullOrEmpty(type)) return Result.Fail("Give type (swFeatureNameID_e, e.g. swFmFillet) or modify.");
                var enumName = type.StartsWith("sw") ? type : "swFm" + type;
                int id;
                try { id = EnumValue(enumName); } catch { return Result.Fail("Unknown feature type " + enumName + ". List: sw_api_reflect name=swFeatureNameID_e filter=<word>"); }
                if (enumName == "swFmHoleWzd" && !(select ?? new object[0]).OfType<Dictionary<string, object>>().Any(s => s.ContainsKey("at")))
                    return Result.Fail("Hole Wizard puts the hole where the face is picked: select it at the hole centre, "
                        + "select=[{type:'FACE', at:[x,y,z]}] with the point on the face (model coordinates, see sw_status for the axes). "
                        + "A face chosen by shape has no pick point (on a ring face it falls in the bore and CreateFeature returns null). "
                        + "More holes: points in its location sketch (recipe/hole-wizard).");
                if (enumName == "swFmRevolution" || enumName == "swFmRevCut") return Revolve(doc, enumName == "swFmRevCut", select, set, name);
                if (enumName == "swFmCosmeticThread") return CosmeticThread(doc, select, set, name);
                if (select != null) { var e = Sw.SelectSpec(doc, select); if (e != null) return Result.Fail(e); }
                def = fm.CreateDefinition(id);
                if (def == null) return Result.Fail("CreateDefinition(" + enumName + ") returned null: this type is created with an Insert*/Feature* method instead. " +
                    (enumName.IndexOf("Chamfer", StringComparison.OrdinalIgnoreCase) >= 0
                        ? "Chamfer: sw_call target=doc/FeatureManager method=InsertFeatureChamfer select=<edges> args={Options:0, ChamferType:'swChamferAngleDistance', Width:'1mm', Angle:'45deg'}. "
                        : "Find it with sw_docs_search scope=api and call it with sw_call target=doc/FeatureManager. "));
            }
            var t = ComType(def, null);
            var sb = new StringBuilder("definition: " + (t == null ? ComName(def) : t.Name) + "\n");
            Sw.State["def"] = def;
            if (calls != null)
                foreach (Dictionary<string, object> c in calls)
                {
                    object m, a, sv;
                    c.TryGetValue("method", out m); c.TryGetValue("args", out a); c.TryGetValue("save", out sv);
                    var r = Call("$def", (string)m, a as Dictionary<string, object> ?? Positional("$def", (string)m, a), null, sv as string, null);
                    sb.Append((string)m).Append(": ").Append(r.Texts[0]).Append('\n');
                    if (r.IsError) { if (existing != null) Release(existing, def, doc); return Result.Fail(sb.ToString()); }
                }
            if (set != null)
            {
                var r = Call("$def", null, null, set, null, null);
                if (r.IsError) { if (existing != null) Release(existing, def, doc); return Result.Fail(sb + r.Texts[0]); }
                sb.Append(r.Texts[0].TrimEnd()).Append('\n');
            }
            Feature f;
            if (existing != null)
            {
                bool ok = existing.ModifyDefinition(def, doc, null);
                if (!ok) { Release(existing, def, doc); return Result.Fail(sb + "ModifyDefinition returned false."); }
                f = existing;
            }
            else
            {
                f = (Feature)fm.CreateFeature(def);
                if (f == null) return Result.Fail(sb + "CreateFeature returned null. " + (t != null && t.Name.Contains("WizardHole")
                    ? "Hole Wizard: the picked point must lie on the face (not in a bore or off the part; check the axes with sw_status) and the size must exist for that standard and type (recipe/hole-wizard)."
                    : "Check the selections (sw_selection) and required properties (sw_docs_search the *FeatureData interface)."));
            }
            if (!string.IsNullOrEmpty(name)) f.Name = name;
            bool warn; int err = f.GetErrorCode2(out warn);
            sb.Append(existing != null ? "modified: " : "created: ").Append(f.Name).Append(" [").Append(f.GetTypeName2()).Append("]")
              .Append(err != 0 ? (warn ? " WARNING " : " ERROR ") + (swFeatureError_e)err : "");
            var cpd = f.GetDefinition() as CircularPatternFeatureData;
            if (cpd != null && cpd.TotalInstances > 1)
            {
                double tot = cpd.Spacing * 180 / Math.PI, step = cpd.EqualSpacing ? (Math.Abs(tot - 360) < 1e-6 ? tot / cpd.TotalInstances : tot / (cpd.TotalInstances - 1)) : tot;
                sb.Append("\npattern: ").Append(cpd.TotalInstances).Append(" instances ").Append(step.ToString("0.###", CultureInfo.InvariantCulture)).Append(" deg apart")
                  .Append(cpd.EqualSpacing ? " (EqualSpacing: Spacing " + tot.ToString("0.###", CultureInfo.InvariantCulture) + " deg is the total angle)" : "");
            }
            if (f.GetTypeName2() == "CirPattern" || f.GetTypeName2() == "LPattern") { var ov = Model.PatternOverlap(f); if (ov != null) sb.Append('\n').Append(ov); }
            doc.ClearSelection2(true);
            return Result.Text(sb.ToString(), err != 0 && !warn);
        }

        /// Values of sw_feature 'set' for the features built with a dedicated method (revolve, cosmetic thread): known keys only.
        static string SetKeys(Dictionary<string, object> set, params string[] known)
        {
            if (set == null) return null;
            var bad = set.Keys.Where(k => !known.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
            return bad.Count == 0 ? null : "Unknown set key(s) " + string.Join(", ", bad) + ". This type takes: " + string.Join(", ", known) + ".";
        }
        static object SetVal(Dictionary<string, object> set, string key)
        {
            if (set == null) return null;
            var k = set.Keys.FirstOrDefault(x => x.Equals(key, StringComparison.OrdinalIgnoreCase));
            return k == null ? null : set[k];
        }
        static double SetNum(Dictionary<string, object> set, string key, double dflt)
        {
            var v = SetVal(set, key); return v == null ? dflt : (double)Convert(v, typeof(double));
        }
        static bool SetBool(Dictionary<string, object> set, string key, bool dflt)
        {
            var v = SetVal(set, key); return v == null ? dflt : (bool)Convert(v, typeof(bool));
        }
        static string Mm(double m) { return (m * 1000).ToString("0.###", CultureInfo.InvariantCulture); }

        /// Revolve boss or cut: FeatureRevolve2 (CreateDefinition does not build revolves). Sketch mark 0; axis mark 4, or else
        /// the sketch's only centerline.
        static Result Revolve(ModelDoc2 doc, bool cut, object[] select, Dictionary<string, object> set, string name)
        {
            var bad = SetKeys(set, "Angle", "Angle2", "MidPlane", "ReverseDir", "Thin", "Merge");
            if (bad != null) return Result.Fail(bad + " Angle: '360deg' default; Angle2: second direction; MidPlane: true = Angle split both ways; Thin: wall thickness for a thin revolve.");
            if (select == null || select.Length == 0)
                return Result.Fail("Select the sketch: select=[{name:'Croquis1', type:'SKETCH'}]. Axis: the sketch's only centerline, or add an item with mark 4 (centerline, line, edge or axis).");
            // the axis first: selecting a segment of the sketch after the sketch itself replaces the sketch's selection
            Func<object, bool> isAxis = x => { var dx = x as Dictionary<string, object>; object mo; return dx != null && dx.TryGetValue("mark", out mo) && (System.Convert.ToInt32(mo) == 4 || System.Convert.ToInt32(mo) == 16); };
            var e = Sw.SelectSpec(doc, select.Where(isAxis).Concat(select.Where(x => !isAxis(x))).ToArray()); if (e != null) return Result.Fail(e);
            var sm = (SelectionMgr)doc.SelectionManager;
            Sketch sk = null; bool axis = false;
            for (int i = 1; i <= sm.GetSelectedObjectCount2(-1); i++)
            {
                int mk = sm.GetSelectedObjectMark(i);
                if (mk == 4 || mk == 16) { axis = true; continue; }
                var o = sm.GetSelectedObject6(i, -1);
                var f0 = o as Feature;
                if (sk == null && f0 != null) sk = f0.GetSpecificFeature2() as Sketch;
                if (sk == null) sk = o as Sketch;
            }
            if (sk == null) return Result.Fail("No sketch among the selections (mark 0): {name:'Croquis1', type:'SKETCH'}.");
            string axisText = "the selected axis";
            if (!axis)
            {
                var cl = ((object[])sk.GetSketchSegments() ?? new object[0]).OfType<SketchSegment>()
                    .Where(x => x.ConstructionGeometry && x.GetType() == (int)swSketchSegments_e.swSketchLINE).ToList();
                if (cl.Count != 1)
                    return Result.Fail(cl.Count == 0
                        ? "No axis: draw a centerline in the sketch (a construction line) or select an axis, line or edge with mark 4."
                        : cl.Count + " centerlines in the sketch: select the axis with mark 4, e.g. {type:'EXTSKETCHSEGMENT', at:[x,y,z], mark:4} (a point on it, model coordinates).");
                if (!cl[0].Select4(true, Sw.Data(doc, 4))) return Result.Fail("Could not select the sketch centerline as the axis: select it with mark 4.");
                axisText = "the sketch centerline";
            }
            double angle = SetNum(set, "Angle", 2 * Math.PI), angle2 = SetNum(set, "Angle2", 0), thin = SetNum(set, "Thin", 0);
            bool mid = SetBool(set, "MidPlane", false);
            var f = doc.FeatureManager.FeatureRevolve2(angle2 <= 0, true, thin > 0, cut, SetBool(set, "ReverseDir", false), false,
                mid ? (int)swEndConditions_e.swEndCondMidPlane : (int)swEndConditions_e.swEndCondBlind, (int)swEndConditions_e.swEndCondBlind,
                angle, angle2, false, false, 0, 0, 0, thin, 0, SetBool(set, "Merge", true), false, true);
            doc.ClearSelection2(true);
            // a revolve that fails leaves its sketch open for editing: close it, or the next sw_sketch would draw into it
            if (f == null && doc.SketchManager.ActiveSketch != null) doc.SketchManager.InsertSketch(true);
            if (f == null) return Result.Fail("FeatureRevolve2 returned null. The profile must be closed (or Thin given), lie wholly on one side of the axis "
                + "and the axis must be in the sketch plane; sw_check shows the sketch state. " + (cut ? "A cut needs a body to cut. " : ""));
            if (!string.IsNullOrEmpty(name)) f.Name = name;
            bool warn; int err = f.GetErrorCode2(out warn);
            return Result.Text("created: " + f.Name + " [" + f.GetTypeName2() + "] " + (angle * 180 / Math.PI).ToString("0.###", CultureInfo.InvariantCulture) + " deg"
                + (angle2 > 0 ? " + " + (angle2 * 180 / Math.PI).ToString("0.###", CultureInfo.InvariantCulture) + " deg" : mid ? " mid-plane" : "")
                + " about " + axisText + (err != 0 ? (warn ? " WARNING " : " ERROR ") + (swFeatureError_e)err : ""), err != 0 && !warn);
        }

        /// Cosmetic thread on a circular edge: InsertCosmeticThread3. Reports the diameter of the edge it went on, read back
        /// from the feature (ICosmeticThreadFeatureData.Edge is null unless AccessSelections is called first).
        static Result CosmeticThread(ModelDoc2 doc, object[] select, Dictionary<string, object> set, string name)
        {
            var bad = SetKeys(set, "Diameter", "Length", "End", "Note");
            if (bad != null || SetVal(set, "Diameter") == null)
                return Result.Fail((bad ?? "") + " Cosmetic thread: select=[the circular edge where it starts, e.g. {edge:'circle', diameter:'42mm', near:[x,y,z]}], "
                    + "set={Diameter:'<minor dia for an external thread, major for a tapped hole>', Length:'25mm' | End:'through'|'next', Note:'M42x1,5-6g'}.");
            if (select == null || select.Length == 0) return Result.Fail("Select the circular edge where the thread starts.");
            var e = Sw.SelectSpec(doc, select); if (e != null) return Result.Fail(e);
            var sm = (SelectionMgr)doc.SelectionManager;
            var edge = sm.GetSelectedObjectCount2(-1) == 1 ? sm.GetSelectedObject6(1, -1) as Edge : null;
            var curve = edge == null ? null : edge.GetCurve() as Curve;
            if (curve == null || !curve.IsCircle()) { doc.ClearSelection2(true); return Result.Fail("Select exactly one circular edge (the thread start)."); }
            double edgeDia = 2 * ((double[])curve.CircleParams)[6];
            string end = (SetVal(set, "End") as string ?? "").ToLowerInvariant();
            int endType = end == "through" ? (int)swCosmeticEndConditions_e.swEndConditionThrough
                : end == "next" ? (int)swCosmeticEndConditions_e.swEndConditionBlindUptoNext : (int)swCosmeticEndConditions_e.swEndConditionBlind;
            double len = SetNum(set, "Length", 0);
            if (endType == (int)swCosmeticEndConditions_e.swEndConditionBlind && len <= 0)
            { doc.ClearSelection2(true); return Result.Fail("Give Length (blind) or End:'through'|'next'."); }
            double dia = SetNum(set, "Diameter", 0);
            string note = SetVal(set, "Note") as string ?? "";
            var f = doc.FeatureManager.InsertCosmeticThread3((int)swCosmeticStandardType_e.swStandardType_StandardNone, "", "", dia, endType, len, note);
            doc.ClearSelection2(true);
            if (f == null) return Result.Fail("InsertCosmeticThread3 returned null: the edge must be the circular edge of a cylindrical face or hole.");
            if (!string.IsNullOrEmpty(name)) f.Name = name;
            var sb = new StringBuilder("created: " + f.Name + " [" + f.GetTypeName2() + "] Ø" + Mm(dia) + (note != "" ? " note '" + note + "'" : "")
                + (endType == (int)swCosmeticEndConditions_e.swEndConditionBlind ? " length " + Mm(len) : " " + end) + "\nstarts on the Ø" + Mm(edgeDia) + " edge");
            try
            {
                var cd = (CosmeticThreadFeatureData)f.GetDefinition();
                cd.AccessSelections(doc, null);
                var ce = cd.Edge; var cc = ce == null ? null : ce.GetCurve() as Curve;
                if (cc != null && cc.IsCircle() && Math.Abs(2 * ((double[])cc.CircleParams)[6] - edgeDia) > 1e-6)
                    sb.Append(" (the feature reads Ø" + Mm(2 * ((double[])cc.CircleParams)[6]) + ")");
                cd.ReleaseSelectionAccess();
            }
            catch { }
            if (Math.Abs(dia - edgeDia) > edgeDia * 0.2) sb.Append("\nNOTE the thread diameter is far from the edge's: check the edge (sw_view) or the diameter.");
            bool warn; int err = f.GetErrorCode2(out warn);
            if (err != 0) sb.Append(warn ? " WARNING " : " ERROR ").Append((swFeatureError_e)err);
            return Result.Text(sb.ToString(), err != 0 && !warn);
        }

        static void Release(Feature f, object def, ModelDoc2 doc)
        {
            var rel = Methods(ComType(def, null)).FirstOrDefault(m => m.Name == "ReleaseSelectionAccess");
            if (rel != null) try { rel.Invoke(def, null); } catch { }
        }
    }
}
