// sw_toolbox: Toolbox standard parts without the Toolbox add-in UI. The size tables are read from the Toolbox database
// (swbrowser.sldedb, SQLite) with Windows' own SQLite (winsqlite3.dll), read-only and without locking it. A part type is
// copied once from its master into the workspace; each size is a configuration of that copy (the master is never saved).
// The database's configuration tables say which master dimension takes which column:
//   Grid_Item_Number | Grid_Item_Name | Dimension (e.g. Length@BodySke) | AltDataSource (+TABLE) | ValueList ({[COLUMN]} or
//   a literal) | RelationField ([Col=Controller@MainColumn][Col=<Grid10>] filters on the AltDataSource rows)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Jeannot
{
    // ---------------------------------------------------------------------- SQLite (Windows' winsqlite3.dll)
    sealed class Sqlite : IDisposable
    {
        const string Dll = "winsqlite3.dll";
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_prepare16_v2(IntPtr db, [MarshalAs(UnmanagedType.LPWStr)] string sql, int nByte, out IntPtr stmt, IntPtr tail);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_bind_text16(IntPtr stmt, int index, [MarshalAs(UnmanagedType.LPWStr)] string value, int nByte, IntPtr destructor);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_name16(IntPtr stmt, int i);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int i);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr sqlite3_errmsg16(IntPtr db);

        IntPtr db;

        /// Read-only and immutable: SQLite neither locks the file nor writes a journal next to it.
        public Sqlite(string path)
        {
            var uri = new Uri(path).AbsoluteUri + "?mode=ro&immutable=1";
            int rc = sqlite3_open_v2(Encoding.UTF8.GetBytes(uri + "\0"), out db, 0x01 | 0x40, IntPtr.Zero);   // READONLY | URI
            if (rc != 0) throw new IOException("cannot open the Toolbox database " + path + " (SQLite " + rc + ")");
        }

        public List<Dictionary<string, string>> Query(string sql, params string[] args)
        {
            IntPtr st;
            if (sqlite3_prepare16_v2(db, sql, -1, out st, IntPtr.Zero) != 0)
                throw new IOException("SQLite: " + Marshal.PtrToStringUni(sqlite3_errmsg16(db)) + " in " + sql);
            var rows = new List<Dictionary<string, string>>();
            try
            {
                for (int i = 0; i < args.Length; i++) sqlite3_bind_text16(st, i + 1, args[i], -1, new IntPtr(-1));   // SQLITE_TRANSIENT
                int n = sqlite3_column_count(st);
                var names = new string[n];
                for (int i = 0; i < n; i++) names[i] = Marshal.PtrToStringUni(sqlite3_column_name16(st, i));
                while (sqlite3_step(st) == 100)
                {
                    var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < n; i++)
                    {
                        var p = sqlite3_column_text16(st, i);
                        r[names[i]] = p == IntPtr.Zero ? null : Marshal.PtrToStringUni(p);
                    }
                    rows.Add(r);
                }
            }
            finally { sqlite3_finalize(st); }
            return rows;
        }

        public void Dispose() { if (db != IntPtr.Zero) { sqlite3_close_v2(db); db = IntPtr.Zero; } }
    }

    // ---------------------------------------------------------------------- the tool
    public static class Toolbox
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static Result Run(string action, Dictionary<string, object> a)
        {
            action = (action ?? "browse").ToLowerInvariant();
            string lang = Conn.App.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swHoleWizardToolBoxFolder);
            if (string.IsNullOrEmpty(lang) || !Directory.Exists(lang))
                return Result.Fail("Toolbox data folder not found (Options > Hole Wizard/Toolbox): '" + lang + "'.");
            var dbPath = Path.Combine(lang, "swbrowser.sldedb");
            if (!File.Exists(dbPath)) return Result.Fail("No Toolbox database in " + lang);
            var browser = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(lang.TrimEnd('\\'))), "browser");

            using (var db = new Sqlite(dbPath))
            {
                switch (action)
                {
                    case "browse": return Browse(db, Str(a, "standard"), Str(a, "query"));
                    case "sizes":
                    case "make":
                        {
                            string err;
                            var t = PartType.Find(db, Str(a, "standard"), Str(a, "part"), out err);
                            if (t == null) return Result.Fail(err);
                            return action == "sizes" ? Sizes(t, Str(a, "size"), a) : Make(t, a, browser);
                        }
                    default: return Result.Fail("action: browse | sizes | make");
                }
            }
        }

        // ------------------------------------------------------------------ browse
        static Result Browse(Sqlite db, string standard, string query)
        {
            var sb = new StringBuilder();
            var stds = db.Query("select Name, TableNamePrefix, CategoryID, TypeID from Standards where Installed = 1 and enabled = 1 order by OrderID");
            if (string.IsNullOrEmpty(standard))
            {
                if (!string.IsNullOrEmpty(query))
                {
                    foreach (var s in stds) Search(db, s, query, sb);
                    return Result.Text(sb.Length == 0 ? "nothing matches '" + query + "'" : sb.ToString().TrimEnd());
                }
                sb.Append("Toolbox standards: " + string.Join(", ", stds.Select(s => s["Name"])));
                sb.Append("\nNext: standard=ISO (categories and types), or query=4014 (search every standard).");
                return Result.Text(sb.ToString());
            }
            var std = stds.FirstOrDefault(s => string.Equals(s["Name"], standard, StringComparison.OrdinalIgnoreCase));
            if (std == null) return Result.Fail("no standard " + standard + ". Standards: " + string.Join(", ", stds.Select(s => s["Name"])));
            if (!string.IsNullOrEmpty(query)) { Search(db, std, query, sb); return Result.Text(sb.Length == 0 ? "nothing matches '" + query + "' in " + standard : sb.ToString().TrimEnd()); }
            var cats = db.Query("select Name, TypeID from \"" + std["CategoryID"] + "\" where enabled = 1 order by OrderID");
            var types = db.Query("select CategoryID, Name, ID from \"" + std["TypeID"] + "\" where enabled = 1 order by OrderID");
            foreach (var c in cats)
            {
                sb.Append(c["Name"] + ":\n");
                foreach (var t in types.Where(x => string.Equals(x["CategoryID"], c["TypeID"], StringComparison.OrdinalIgnoreCase)))
                {
                    var parts = SafeQuery(db, "select Name from \"" + c["TypeID"] + "\" where ID = ? and enabled = 1 order by OrderID", t["ID"]);
                    sb.Append("  " + t["Name"] + ": " + string.Join(" | ", parts.Select(p => p["Name"])) + "\n");
                }
            }
            sb.Append("Next: action=sizes standard=" + standard + " part=<a name above, or a number like 4014>.");
            return Result.Text(sb.ToString());
        }

        static void Search(Sqlite db, Dictionary<string, string> std, string query, StringBuilder sb)
        {
            var q = "%" + query + "%";
            foreach (var c in SafeQuery(db, "select TypeID from \"" + std["CategoryID"] + "\" where enabled = 1"))
                foreach (var r in SafeQuery(db, "select Name, Title from \"" + c["TypeID"] + "\" where enabled = 1 and (Name like ? or Title like ? or Filename like ?)", q, q, q))
                    sb.Append(std["Name"] + " | " + r["Name"] + " | " + r["Title"] + "\n");
        }

        static List<Dictionary<string, string>> SafeQuery(Sqlite db, string sql, params string[] args)
        {
            try { return db.Query(sql, args); } catch { return new List<Dictionary<string, string>>(); }
        }

        // ------------------------------------------------------------------ sizes
        static Result Sizes(PartType t, string size, Dictionary<string, object> a)
        {
            var sb = new StringBuilder(t.Title + "  (master " + t.Filename + ")\n");
            // filters by name, at the top level or under options:{…} (as make takes them)
            a = new Dictionary<string, object>(a);
            object o;
            if (a.TryGetValue("options", out o) && o is Dictionary<string, object>)
                foreach (var kv in (Dictionary<string, object>)o) a[kv.Key] = kv.Value;
            // values that come with the size (bore, OD, width…): filters, and shown next to each size when filtering
            var fixedGrids = t.Grids.Where(g => g.Name != "" && !g.Name.StartsWith("*") && g.Type.Equals("Disabled", StringComparison.OrdinalIgnoreCase)
                && Regex.IsMatch(g.ValueList, @"^\{\[[^\]]+\]\}$")).ToList();
            var filters = fixedGrids.Where(g => a.ContainsKey(g.Name)).ToList();
            if (filters.Count > 0)
            {
                var rows = t.Data.Where(r => filters.All(g => SameNumber(PartType.Template(g.ValueList, r, null), Str(a, g.Name)))).ToList();
                sb.Append(rows.Count + " size(s) with " + string.Join(", ", filters.Select(g => g.Name + " " + Str(a, g.Name))) + ":\n");
                for (int i = 0; i < rows.Count && i < 60; i++)
                    sb.Append("  " + PartType.Template(t.SizeGrid.ValueList, rows[i], null) + ": "
                        + string.Join(", ", fixedGrids.Select(g => g.Name + " " + PartType.Template(g.ValueList, rows[i], null))) + "\n");
                if (rows.Count > 60) sb.Append("  … " + (rows.Count - 60) + " more: add another filter\n");
            }
            else
            {
                sb.Append("sizes: " + ShortList(t.SizeNames()) + "\n");
                if (fixedGrids.Count > 0)
                    sb.Append("filter, and see each size's values, with " + string.Join(", ", fixedGrids.Select(g => "\"" + g.Name + "\":<value>")) + "\n");
            }
            if (!string.IsNullOrEmpty(size))
            {
                string err;
                var ev = t.Evaluate(size, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), true, out err);
                if (ev == null) return Result.Fail(err);
                foreach (var g in t.Grids.Where(x => ev.Shown(x)))
                {
                    var opts = ev.Options(g);
                    sb.Append(g.Name + ": " + (opts.Count > 0 ? string.Join(", ", opts) : ev.Value(g) ?? "-") + "\n");
                }
                sb.Append("dimensions for " + size + ":\n");
                foreach (var g in t.Grids.Where(x => x.Dimension != "" && x.Dimension != "SUPPRESSION"))
                    sb.Append("  " + g.Dimension + " = " + (ev.Value(g) ?? "(choose " + g.Name + ")") + "\n");
            }
            sb.Append("Next: action=make standard=" + t.Standard + " part=\"" + t.Name + "\" size=<size> (+ the options above by name, e.g. \"Length\":30).");
            return Result.Text(sb.ToString().TrimEnd());
        }

        static bool SameNumber(string a, string b)
        {
            double x, y;
            if (double.TryParse(a, NumberStyles.Float, Inv, out x) && double.TryParse(b, NumberStyles.Float, Inv, out y)) return Math.Abs(x - y) < 1e-6;
            return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// at most 80 names, then how many there are
        static string ShortList(List<string> names)
        {
            return names.Count <= 80 ? string.Join(", ", names) : string.Join(", ", names.Take(80)) + " … (" + names.Count + " sizes: action=sizes with a filter)";
        }

        // ------------------------------------------------------------------ make
        static Result Make(PartType t, Dictionary<string, object> a, string browser)
        {
            var app = Conn.App;
            var size = Str(a, "size");
            if (string.IsNullOrEmpty(size)) return Result.Fail("make needs size. Sizes: " + ShortList(t.SizeNames()));
            // grid choices by name ("Length":30, "Thread Length":18) or under options:{…}
            var choices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            object o;
            foreach (var kv in a) if (kv.Value != null && !(kv.Value is object[]) && !(kv.Value is Dictionary<string, object>)) choices[kv.Key] = Convert.ToString(kv.Value, Inv);
            if (a.TryGetValue("options", out o) && o is Dictionary<string, object>)
                foreach (var kv in (Dictionary<string, object>)o) choices[kv.Key] = Convert.ToString(kv.Value, Inv);
            string err;
            object cu;
            bool custom = a.TryGetValue("custom", out cu) && (cu is bool ? (bool)cu : string.Equals(Convert.ToString(cu, Inv), "true", StringComparison.OrdinalIgnoreCase));
            // custom given inside options (an agent did): taken as the parameter, not as a Toolbox choice
            string cc;
            if (choices.TryGetValue("custom", out cc)) { custom |= string.Equals(cc, "true", StringComparison.OrdinalIgnoreCase); choices.Remove("custom"); }
            var ev = t.Evaluate(size, choices, false, out err, custom);
            if (ev == null) return Result.Fail(err);

            string cfgName = Str(a, "config") ?? ev.ConfigName();
            foreach (var g in t.Grids.Where(x => ev.Shown(x))) ev.Value(g);      // resolve every choice, so the defaults are known
            string english = ev.Designation();
            bool es = Spanish();
            if (ev.NonStandard.Count > 0 && Str(a, "config") == null) cfgName += " NS";   // never confused with the standard size
            string designation = Str(a, "description") ?? (es ? ToSpanish(english) : english);
            if (ev.NonStandard.Count > 0)
            {
                // a non-standard size says so in its description, also in one given by hand
                english += " (non-standard)";
                designation += es ? " (fuera de norma)" : " (non-standard)";
            }
            string norma = t.Norm();
            string masterNote;
            var master = Master(browser, t, out masterNote);
            if (master == null) return Result.Fail("master " + t.Filename + " not found under " + browser);
            var path = Config.Resolve(Str(a, "path") ?? Path.Combine("Toolbox", Safe(t.BaseName()) + ".SLDPRT"));
            var werr = Config.CheckWritable(path);
            if (werr != null) return Result.Fail(werr);

            // SOLIDWORKS opens one document per file name: another file with this name, open, blocks the copy
            var docs = app.GetDocuments() as object[];
            if (docs != null)
                foreach (ModelDoc2 d in docs)
                {
                    string dp = d.GetPathName();
                    if (dp != "" && !string.Equals(dp, path, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(Path.GetFileName(dp), Path.GetFileName(path), StringComparison.OrdinalIgnoreCase))
                        return Result.Fail("a document with the same name is open from " + dp + ": close it first (sw_file close), or give another path");
                }

            var sb = new StringBuilder();
            if (ev.NonStandard.Count > 0) sb.Append("NON-STANDARD (custom:true): " + string.Join("; ", ev.NonStandard) + "\n");
            if (masterNote != null) sb.Append(masterNote + "\n");
            int e = 0, w = 0;
            bool fresh = !File.Exists(path);
            if (fresh)
            {
                // copy of the master: opened read-only, saved as a copy, closed again if it was not open before
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var wasOpen = app.GetOpenDocumentByName(master) as ModelDoc2;
                var m = wasOpen ?? app.OpenDoc6(master, (int)swDocumentTypes_e.swDocPART,
                    (int)(swOpenDocOptions_e.swOpenDocOptions_Silent | swOpenDocOptions_e.swOpenDocOptions_ReadOnly), "", ref e, ref w) as ModelDoc2;
                if (m == null) return Result.Fail("could not open the master " + master + " (error " + e + ")");
                bool ok = m.Extension.SaveAs(path, (int)swSaveAsVersion_e.swSaveAsCurrentVersion,
                    (int)(swSaveAsOptions_e.swSaveAsOptions_Silent | swSaveAsOptions_e.swSaveAsOptions_Copy), null, ref e, ref w);
                if (wasOpen == null) app.CloseDoc(m.GetTitle());
                if (!ok || !File.Exists(path)) return Result.Fail("could not copy the master to " + path + " (error " + e + ")");
                sb.Append("copied the master to " + path + "\n");
            }
            var doc = app.GetOpenDocumentByName(path) as ModelDoc2
                ?? app.OpenDoc6(path, (int)swDocumentTypes_e.swDocPART, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w) as ModelDoc2;
            if (doc == null) return Result.Fail("could not open " + path + " (error " + e + ")");
            app.ActivateDoc3(doc.GetTitle(), false, 0, ref e);
            Conn.SetCurrent(doc);
            if (doc.IsOpenedReadOnly()) return Result.Fail(path + " is open read-only (in use by another program?)");

            var cm = doc.ConfigurationManager;
            var existing = ((string[])doc.GetConfigurationNames() ?? new string[0]).ToList();
            bool isNew = !existing.Contains(cfgName);
            if (isNew)
            {
                var cfg = cm.AddConfiguration2(cfgName, "", "", 0, "", designation, false);
                if (cfg == null) return Result.Fail("could not add the configuration '" + cfgName + "'");
            }
            else doc.ShowConfiguration2(cfgName);

            // the driving dimensions, only in this configuration
            double unit = t.Inch ? 0.0254 : 0.001;
            var names = new[] { cfgName };
            foreach (var g in t.Grids.Where(x => x.Dimension != "" && x.Dimension != "SUPPRESSION"))
            {
                var v = ev.Value(g);
                double num;
                if (v == null || !double.TryParse(v, NumberStyles.Float, Inv, out num)) { sb.Append("not set: " + g.Dimension + " (value '" + v + "')\n"); continue; }
                var dim = doc.Parameter(g.Dimension) as Dimension;
                if (dim == null) { sb.Append("not in the master: " + g.Dimension + "\n"); continue; }
                double sys = dim.GetType() == (int)swDimensionParamType_e.swDimensionParamTypeDoubleAngular ? num * Math.PI / 180
                           : g.NoUnitConversion ? num : num * unit;
                dim.SetSystemValue3(sys, (int)swSetValueInConfiguration_e.swSetValue_InSpecificConfigurations, names);
                sb.Append(g.Dimension + " = " + v + "\n");
            }
            var feats = ev.Features();
            if (feats.Count > 0)
            {
                var missing = new List<string>();
                foreach (var kv in feats)
                {
                    var f = ((PartDoc)doc).FeatureByName(kv.Key) as Feature;
                    if (f == null) { missing.Add(kv.Key); continue; }
                    f.SetSuppression2(kv.Value ? (int)swFeatureSuppressionAction_e.swUnSuppressFeature : (int)swFeatureSuppressionAction_e.swSuppressFeature,
                        (int)swInConfigurationOpts_e.swSpecifyConfiguration, names);
                }
                sb.Append("features on: " + string.Join(", ", feats.Where(x => x.Value).Select(x => x.Key)) + "; off: " + string.Join(", ", feats.Where(x => !x.Value).Select(x => x.Key)) + "\n");
                if (missing.Count > 0) sb.Append("not in the master: " + string.Join(", ", missing) + "\n");
            }
            doc.ForceRebuild3(false);
            var errors = new List<string>();
            for (var f = doc.FirstFeature() as Feature; f != null; f = f.GetNextFeature() as Feature)
            {
                bool warn;
                if (f.GetErrorCode2(out warn) != 0 && !warn) errors.Add(f.Name);
            }
            if (errors.Count > 0)
                return Result.Fail(sb + "rebuild errors in " + string.Join(", ", errors) + ": not saved (the configuration '" + cfgName + "' is in the open document; check the master's equations).");
            if (fresh)
            {
                // sketches the master leaves under-defined (bearings' "Clipboard"): sw_check reports them apart, not as the user's
                var inherited = Sw.Features(doc).Where(f => f.GetTypeName2() == "ProfileFeature" || f.GetTypeName2() == "3DProfileFeature")
                    .Where(f => { var sk = f.GetSpecificFeature2() as Sketch; return sk != null && sk.GetConstrainedStatus() != (int)swConstrainedStatus_e.swFullyConstrained; })
                    .Select(f => f.Name).ToList();
                var fpm = doc.Extension.get_CustomPropertyManager("");
                fpm.Add3(MasterProperty, (int)swCustomInfoType_e.swCustomInfoText, Path.GetFileName(master), (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
                // a copy is no longer a Toolbox part: IsFastener keeps it uncut in drawing sections (ISO 128-44: fasteners,
                // keys and pins are not cut lengthwise); bearings, gears and the like are cut
                if (System.Text.RegularExpressions.Regex.IsMatch(master, @"bolt|screw|nut|washer|\bpins?\b|dowel|key|rivet|retaining", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    fpm.Add3("IsFastener", (int)swCustomInfoType_e.swCustomInfoText, "1", (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
                if (inherited.Count > 0)
                    fpm.Add3(MasterSketchesProperty, (int)swCustomInfoType_e.swCustomInfoText, string.Join(";", inherited), (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
                if (master.IndexOf("bearing", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sb.Append(SplitRaces(doc, fpm));
                    // separating the races changes the model: never save it broken (it was, with the balls' pattern)
                    var after = Sw.Features(doc).Where(f => { bool w2; return f.GetErrorCode2(out w2) != 0 && !w2; }).Select(f => f.Name).ToList();
                    if (after.Count > 0)
                        return Result.Fail(sb + "rebuild errors after separating the races in " + string.Join(", ", after) + ": not saved.");
                }
            }

            // first configuration made: drop the master's own configurations
            if (fresh)
                foreach (var c in existing.Where(x => x != cfgName)) doc.DeleteConfiguration2(c);
            doc.Extension.ToolboxPartType = 0;      // a normal part: never edits or replaces a Toolbox master
            var pm = doc.Extension.get_CustomPropertyManager(cfgName);
            pm.Add3("Descripción", (int)swCustomInfoType_e.swCustomInfoText, designation, (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
            if (norma != null) pm.Add3("Norma", (int)swCustomInfoType_e.swCustomInfoText, norma, (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
            var mat = Str(a, "material");
            if (!string.IsNullOrEmpty(mat)) pm.Add3("Material", (int)swCustomInfoType_e.swCustomInfoText, mat, (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
            doc.Save3((int)swSaveAsOptions_e.swSaveAsOptions_Silent, ref e, ref w);

            var box = (double[])((PartDoc)doc).GetPartBox(true);
            sb.Append((isNew ? "added" : "updated") + " configuration '" + cfgName + "' (" + designation + (designation != english ? " — from: " + english : "") + ")"
                + (box == null ? "" : ", box " + F((box[3] - box[0]) / unit) + " x " + F((box[4] - box[1]) / unit) + " x " + F((box[5] - box[2]) / unit)) + "\n");
            sb.Append("saved " + path + " — configurations: " + string.Join(", ", (string[])doc.GetConfigurationNames()));

            // optional: insert it into an open assembly
            var asmName = Str(a, "assembly");
            if (!string.IsNullOrEmpty(asmName))
            {
                var asm = app.GetOpenDocumentByName(Config.Resolve(asmName)) as ModelDoc2
                    ?? ((object[])app.GetDocuments() ?? new object[0]).Cast<ModelDoc2>().FirstOrDefault(x => string.Equals(x.GetTitle(), asmName, StringComparison.OrdinalIgnoreCase) || Path.GetFileNameWithoutExtension(x.GetPathName()).Equals(asmName, StringComparison.OrdinalIgnoreCase));
                if (asm == null || !(asm is AssemblyDoc)) { sb.Append("\nassembly '" + asmName + "' is not open: not inserted"); }
                else
                {
                    app.ActivateDoc3(asm.GetTitle(), false, 0, ref e);
                    bool first = ((object[])((AssemblyDoc)asm).GetComponents(true) ?? new object[0]).Length == 0;
                    var comp = ((AssemblyDoc)asm).AddComponent5(path, (int)swAddComponentConfigOptions_e.swAddComponentConfigOptions_CurrentSelectedConfig, "", false, cfgName, 0, 0, 0);
                    sb.Append(comp == null ? "\ncould not insert it into " + asm.GetTitle() : "\ninserted as " + comp.Name2 + " in " + asm.GetTitle() + " at the origin: " + Mates.Ground(asm, (AssemblyDoc)asm, comp, first));
                    Conn.SetCurrent(asm);
                }
            }
            return Result.Text(sb.ToString());
        }

        /// The master's exact place: <browser>\<standard folder>\<category>\<type name>\<file>, the type name read from the
        /// standard's types table (the database's Filename leaves that folder out). Some types (fine pitch, O-rings) share a
        /// master kept elsewhere: then the file is searched by name under the standard's folder, saying if several match.
        static string Master(string browser, PartType t, out string note)
        {
            note = null;
            var filename = t.Filename;
            var direct = Path.Combine(browser, filename);
            if (File.Exists(direct)) return direct;
            var parts = filename.Replace('/', '\\').Split('\\');
            if (!string.IsNullOrEmpty(t.TypeFolder))
            {
                var exact = Path.Combine(Path.Combine(browser, string.Join("\\", parts.Take(parts.Length - 1))), t.TypeFolder, parts[parts.Length - 1]);
                if (File.Exists(exact)) return exact;
            }
            var root = Path.Combine(browser, parts[0]);
            if (!Directory.Exists(root)) return null;
            var hits = Directory.GetFiles(root, parts[parts.Length - 1], SearchOption.AllDirectories);
            if (hits.Length == 0) return null;
            // more than one: prefer the one whose folders contain the database's folders, and say so
            var want = parts.Take(parts.Length - 1).Select(x => x.ToLowerInvariant()).ToList();
            var pick = hits.OrderByDescending(h => want.Count(w => h.ToLowerInvariant().Contains("\\" + w + "\\"))).First();
            note = "master found by name (not in its type's folder '" + t.TypeFolder + "')"
                + (hits.Length > 1 ? ": " + hits.Length + " files named " + parts[parts.Length - 1] + ", took " + pick.Substring(browser.Length).TrimStart('\\') : ": " + pick.Substring(browser.Length).TrimStart('\\'));
            return pick;
        }

        public const string MasterProperty = "Jeannot Toolbox master", MasterSketchesProperty = "Jeannot master sketches";

        public const string RollingProperty = "Jeannot rolling bodies";

        /// A Toolbox bearing is one solid (races, rolling elements and cage merged where they touch), so a section cannot
        /// leave the balls unhatched (ISO/IRAM: rolling elements are not hatched). The races are made without merging: the
        /// rolling elements (with the cage) become a body of their own, named in RollingProperty for sw_drawing section.
        static string SplitRaces(ModelDoc2 doc, CustomPropertyManager fpm)
        {
            var races = new List<string>();
            foreach (var f in Sw.Features(doc).Where(x => x.Name.IndexOf("Race", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var d = f.GetDefinition() as RevolveFeatureData2;
                if (d == null || !d.Merge) continue;
                d.AccessSelections(doc, null);
                d.Merge = false;
                if (f.ModifyDefinition(d, doc, null)) races.Add(f.Name); else d.ReleaseSelectionAccess();
            }
            if (races.Count == 0) return "bearing: no race feature to separate; a section will hatch the rolling elements\n";
            doc.ForceRebuild3(false);
            string fixedPatterns = BodyPatterns(doc);
            var bodies = ((object[])((PartDoc)doc).GetBodies2((int)swBodyType_e.swSolidBody, true) ?? new object[0]).Cast<Body2>().Select(b => b.Name).ToList();
            var rolling = bodies.Where(n => n.IndexOf("Race", StringComparison.OrdinalIgnoreCase) < 0).ToList();
            if (rolling.Count > 0)
                fpm.Add3(RollingProperty, (int)swCustomInfoType_e.swCustomInfoText, string.Join(";", rolling), (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
            return "bearing: races " + string.Join(", ", races) + " made as bodies of their own; rolling elements: " + string.Join(", ", rolling)
                + " (left unhatched in drawing sections)\n" + fixedPatterns;
        }

        /// With the races apart, the pattern of the rolling element no longer merges into a race: its instances would be
        /// disjoint, and a feature pattern then fails (only the seed ball is left). Each failing circular pattern is made
        /// again as a body pattern with the same axis, count and spacing, keeping its name and its dimensions' names, so
        /// the master's equations (Count@BallsDetailed, Angle@BallsDetailed) drive it as before; they are then re-entered.
        static string BodyPatterns(ModelDoc2 doc)
        {
            var pd = (PartDoc)doc;
            var fm = doc.FeatureManager;
            var sm = (SelectionMgr)doc.SelectionManager;
            var done = new List<string>();
            foreach (var f in Sw.Features(doc).Where(x => x.GetTypeName2() == "CirPattern" && !x.IsSuppressed()).ToList())
            {
                bool warn;
                if (f.GetErrorCode2(out warn) == 0 || warn) continue;
                var d = f.GetDefinition() as CircularPatternFeatureData;
                if (d == null || !d.AccessSelections(doc, null)) continue;
                var seeds = ((object[])d.PatternFeatureArray ?? new object[0]).OfType<Feature>().Select(x => x.Name).ToList();
                object axis = d.Axis;
                int count = d.TotalInstances; double spacing = d.Spacing; bool equal = d.EqualSpacing, reverse = d.ReverseDirection;
                d.ReleaseSelectionAccess();
                var axisFeature = axis as Feature;
                var seedBodies = ((object[])pd.GetBodies2((int)swBodyType_e.swSolidBody, true) ?? new object[0]).Cast<Body2>()
                    .Where(b => seeds.Contains(b.Name)).ToList();
                if (axisFeature == null || seedBodies.Count == 0) continue;
                // the dimensions' names: an integer one (the count) and an angle
                string countName = null, angleName = null;
                for (var dd = f.GetFirstDisplayDimension() as DisplayDimension; dd != null; dd = f.GetNextDisplayDimension(dd) as DisplayDimension)
                {
                    var dm = dd.GetDimension2(0);
                    if (dm.GetType() == (int)swDimensionParamType_e.swDimensionParamTypeInteger) countName = dm.Name; else angleName = dm.Name;
                }
                string name = f.Name;
                doc.ClearSelection2(true);
                if (!f.Select2(false, 0) || !doc.Extension.DeleteSelection2(0)) continue;
                doc.ClearSelection2(true);
                var sdAxis = sm.CreateSelectData(); sdAxis.Mark = 1;
                axisFeature.Select2(false, 1);
                foreach (var b in seedBodies) { var sd = sm.CreateSelectData(); sd.Mark = 256; b.Select2(true, sd); }
                var nd = fm.CreateDefinition((int)swFeatureNameID_e.swFmCirPattern) as CircularPatternFeatureData;
                if (nd == null) continue;
                nd.TotalInstances = count; nd.Spacing = spacing; nd.EqualSpacing = equal; nd.ReverseDirection = reverse;
                nd.BodyPattern = true; nd.GeometryPattern = false;
                var nf = fm.CreateFeature(nd) as Feature;
                doc.ClearSelection2(true);
                if (nf == null) continue;
                nf.Name = name;
                for (var dd = nf.GetFirstDisplayDimension() as DisplayDimension; dd != null; dd = nf.GetNextDisplayDimension(dd) as DisplayDimension)
                {
                    var dm = dd.GetDimension2(0);
                    string want = dm.GetType() == (int)swDimensionParamType_e.swDimensionParamTypeInteger ? countName : angleName;
                    if (!string.IsNullOrEmpty(want)) dm.Name = want;
                }
                // equations naming the old pattern broke when it was deleted: enter them again
                var em = doc.GetEquationMgr();
                for (int i = 0; i < em.GetCount(); i++)
                {
                    string eq = em.get_Equation(i);
                    if (eq.Contains("@" + name + "\"")) em.set_Equation(i, eq);
                }
                done.Add(name);
            }
            if (done.Count == 0) return "";
            doc.ForceRebuild3(false);
            return "rolling elements patterned as bodies: " + string.Join(", ", done) + "\n";
        }

        static bool Spanish()
        {
            try { return (Conn.App.GetCurrentLanguage() ?? "").StartsWith("span", StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }

        // English → Spanish for the descriptions (longest phrases first); what is not in the table stays as it is.
        static readonly string[,] Terms = {
            { "prevailing torque type hexagon thin nut", "tuerca hexagonal baja autofrenante" },
            { "prevailing torque type hexagon nut with flange", "tuerca hexagonal autofrenante con brida" },
            { "prevailing torque type hexagon nut", "tuerca hexagonal autofrenante" },
            { "hexagon socket head cap screw", "tornillo de cabeza cilíndrica con hexágono interior" },
            { "hexagon socket countersunk head screw", "tornillo de cabeza avellanada con hexágono interior" },
            { "hexagon socket button head screw", "tornillo de cabeza abombada con hexágono interior" },
            { "hexagon socket head shoulder screw", "tornillo de resalto con hexágono interior" },
            { "hexagon socket set screw", "prisionero con hexágono interior" },
            { "hexagon head bolt", "tornillo de cabeza hexagonal" }, { "hexagon head screw", "tornillo de cabeza hexagonal" },
            { "hexagon flange bolt", "tornillo hexagonal con brida" }, { "hexagon flange nut", "tuerca hexagonal con brida" },
            { "hexagon fit bolt", "tornillo hexagonal de ajuste" }, { "hexagon thin nut", "tuerca hexagonal baja" },
            { "hexagon nut", "tuerca hexagonal" }, { "hexagon bolt", "tornillo hexagonal" }, { "hexagon screw", "tornillo hexagonal" },
            { "square head bolt", "tornillo de cabeza cuadrada" }, { "square head screw", "tornillo de cabeza cuadrada" },
            { "pan head screw", "tornillo de cabeza alomada" }, { "cheese head screw", "tornillo de cabeza cilíndrica" },
            { "countersunk raised head screw", "tornillo de cabeza avellanada abombada" },
            { "countersunk flat head screw", "tornillo de cabeza avellanada" }, { "countersunk head screw", "tornillo de cabeza avellanada" },
            { "knurled thumb screw", "tornillo moleteado" }, { "tapping screw", "tornillo autorroscante" },
            { "set screw", "prisionero" }, { "grub screw", "prisionero" }, { "eye bolt", "cáncamo" }, { "eyebolt", "cáncamo" },
            { "stud bolt", "espárrago" }, { "stud", "espárrago" },
            { "slotted round nut", "tuerca redonda ranurada" }, { "round nut", "tuerca redonda" }, { "wing nut", "tuerca mariposa" },
            { "acorn nut", "tuerca ciega" }, { "nut", "tuerca" },
            { "plain washer", "arandela plana" }, { "spring lock washer", "arandela elástica" }, { "spring washer", "arandela elástica" },
            { "serrated lock washer", "arandela dentada" }, { "conical spring washer", "arandela elástica cónica" },
            { "tab washer", "arandela de seguridad con lengüeta" }, { "washer", "arandela" },
            { "grooved pin", "pasador estriado" }, { "spring pin", "pasador elástico" }, { "parallel pin", "pasador cilíndrico" },
            { "taper pin", "pasador cónico" }, { "clevis pin", "bulón" }, { "split pin", "pasador de aletas" },
            { "woodruff key", "chaveta woodruff" }, { "parallel key", "chaveta paralela" }, { "key", "chaveta" },
            { "circlip for shaft", "anillo elástico para eje" }, { "circlip for bore", "anillo elástico para agujero" },
            { "circlip", "anillo elástico" }, { "retaining ring", "anillo de retención" }, { "snap ring", "anillo de retención" },
            { "o-ring", "junta tórica" }, { "o ring", "junta tórica" }, { "tubular rivet", "remache tubular" }, { "rivet", "remache" },
            { "deep groove ball bearing", "rodamiento rígido de bolas" }, { "angular contact ball bearing", "rodamiento de bolas de contacto angular" },
            { "thrust ball bearing", "rodamiento axial de bolas" }, { "tapered roller bearing", "rodamiento de rodillos cónicos" },
            { "thrust cylindrical roller bearing", "rodamiento axial de rodillos cilíndricos" }, { "needle roller bearing", "rodamiento de agujas" },
            { "radial ball bearing", "rodamiento radial de bolas" }, { "roller bearing", "rodamiento de rodillos" }, { "ball bearing", "rodamiento de bolas" },
            { "spur gear", "engranaje recto" }, { "helical gear", "engranaje helicoidal" }, { "straight bevel gear", "engranaje cónico recto" },
            { "rack", "cremallera" }, { "chain wheel", "rueda de cadena" },
        };

        static string ToSpanish(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var pairs = Enumerable.Range(0, Terms.GetLength(0)).Select(i => new { En = Terms[i, 0], Es = Terms[i, 1] }).OrderByDescending(x => x.En.Length);
            foreach (var p in pairs)
            {
                var rx = new Regex(@"(?<![\w-])" + Regex.Escape(p.En) + @"(?![\w-])", RegexOptions.IgnoreCase);
                if (rx.IsMatch(s)) { s = rx.Replace(s, p.Es, 1); break; }   // the noun phrase: one, the longest that matches
            }
            return s.Length > 0 ? char.ToUpper(s[0], CultureInfo.CurrentCulture) + s.Substring(1) : s;
        }

        static string Safe(string s) { foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Trim(); }
        static string Str(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) && v != null ? Convert.ToString(v, Inv) : null; }
        static string F(double v) { return Math.Round(v, 3).ToString("0.###", Inv); }

        // ------------------------------------------------------------------ a part type and its tables
        class Grid
        {
            public int Number;
            public string Name, Type, Dimension, Alt, ValueList, Relation, OrderBy, OnFeatures, OffFeatures;
            public bool NoUnitConversion;
            public bool Visible { get { return Name != "" && Type.IndexOf("COMBO", StringComparison.OrdinalIgnoreCase) >= 0; } }
        }

        class PartType
        {
            public Sqlite Db;
            public string Standard, Prefix, Name, Title, Filename, DataTable, TypeFolder;
            public bool Inch;
            public List<Grid> Grids;
            public List<Dictionary<string, string>> Data;

            public static PartType Find(Sqlite db, string standard, string part, out string err)
            {
                err = null;
                if (string.IsNullOrEmpty(standard) || string.IsNullOrEmpty(part)) { err = "give standard (ISO, DIN, Ansi Metric…) and part (a name or a number like 4014: action browse lists them)"; return null; }
                var std = db.Query("select * from Standards where Name = ? collate nocase", standard).FirstOrDefault();
                if (std == null) { err = "no standard " + standard; return null; }
                var hits = new List<Dictionary<string, string>>();
                foreach (var c in SafeQuery(db, "select TypeID from \"" + std["CategoryID"] + "\" where enabled = 1"))
                    foreach (var h in SafeQuery(db, "select * from \"" + c["TypeID"] + "\" where enabled = 1 and (Name like ? or Title like ? or Filename like ?)", "%" + part + "%", "%" + part + "%", "%" + part + "%"))
                    { h["__category"] = c["TypeID"]; hits.Add(h); }
                var exact = hits.Where(h => string.Equals(h["Name"], part, StringComparison.OrdinalIgnoreCase) || string.Equals(h["Title"], part, StringComparison.OrdinalIgnoreCase)).ToList();
                if (exact.Count == 1) hits = exact;
                if (hits.Count == 0) { err = "no " + standard + " part matches '" + part + "' (action browse query=…)"; return null; }
                if (hits.Count > 1) { err = hits.Count + " parts match '" + part + "': " + string.Join(" | ", hits.Select(h => "\"" + h["Name"] + "\" (" + h["Title"] + ")")) + ". Give the exact name."; return null; }
                var r = hits[0];
                var t = new PartType { Db = db, Standard = std["Name"], Prefix = std["TableNamePrefix"], Name = r["Name"], Title = r["Title"], Filename = r["Filename"],
                    Inch = string.Equals(std["DefaultUnits"], "INCH", StringComparison.OrdinalIgnoreCase) };
                // the folder of the type, as the Toolbox browser shows it (Hex Bolts and Screws)
                var tf = SafeQuery(db, "select Name from \"" + std["TypeID"] + "\" where ID = ? and CategoryID = ?", r.ContainsKey("ID") ? r["ID"] ?? "" : "", r["__category"]).FirstOrDefault();
                t.TypeFolder = tf == null ? null : tf["Name"];
                var units = r.ContainsKey("PartUnits") ? r["PartUnits"] : null;
                if (!string.IsNullOrEmpty(units)) t.Inch = units.IndexOf("INCH", StringComparison.OrdinalIgnoreCase) >= 0;
                var cfgTable = t.Table((r["ConfigurationTable"] ?? "").TrimStart('+'));
                t.DataTable = t.Table((r["DataTable"] ?? "").TrimStart('+'));
                if (cfgTable == null || t.DataTable == null) { err = "tables of " + t.Title + " not found in the database"; return null; }
                t.Grids = db.Query("select * from \"" + cfgTable + "\"").Select(g => new Grid
                {
                    Number = int.Parse(g["Grid_Item_Number"] ?? "0", Inv),
                    Name = g["Grid_Item_Name"] ?? "", Type = g["Grid_Item_Type"] ?? "", Dimension = (g["Dimension"] ?? "").Trim(),
                    Alt = (g["AltDataSource"] ?? "").TrimStart('+'), ValueList = g["ValueList"] ?? "", Relation = g["RelationField"] ?? "",
                    OrderBy = g.ContainsKey("OrderBy") ? g["OrderBy"] ?? "" : "", NoUnitConversion = g["NoUnitConversion"] == "1",
                    OnFeatures = g.ContainsKey("OnFeatures") ? (g["OnFeatures"] ?? "").Trim() : "",
                    OffFeatures = g.ContainsKey("OffFeatures") ? (g["OffFeatures"] ?? "").Trim() : ""
                }).OrderBy(g => g.Number).ToList();
                t.Data = db.Query("select * from \"" + t.DataTable + "\"").Where(Enabled).ToList();
                return t;
            }

            static bool Enabled(Dictionary<string, string> r) { string v; return !r.TryGetValue("enabled", out v) || v == null || v == "1"; }

            /// "DATA_THRD" → ISO_DATA_THRD, or another standard's table with that name (shared tables).
            public string Table(string name)
            {
                if (string.IsNullOrEmpty(name)) return null;
                var hit = Db.Query("select name from sqlite_master where type = 'table' and name = ? collate nocase", Prefix + name).FirstOrDefault();
                if (hit != null) return hit["name"];
                hit = Db.Query("select name from sqlite_master where type = 'table' and name like ?", "%\\_" + name).FirstOrDefault()
                   ?? Db.Query("select name from sqlite_master where type = 'table' and name like ?", "%_" + name).FirstOrDefault();
                return hit == null ? null : hit["name"];
            }

            public Grid SizeGrid { get { return Grids.FirstOrDefault(g => g.Number == 1) ?? Grids.First(g => g.Visible); } }

            public List<string> SizeNames()
            {
                var g = SizeGrid;
                return Data.Select(r => Template(g.ValueList, r, null)).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            }

            public string BaseName()
            {
                var g = Grids.FirstOrDefault(x => x.Name.Equals("Base_name", StringComparison.OrdinalIgnoreCase));
                var s = g == null ? null : Template(g.ValueList, null, null);
                return string.IsNullOrEmpty(s) ? Title : s;
            }

            /// "ISO 4014", "DIN 6888"… from the base name or the title.
            public string Norm()
            {
                var m = Regex.Match(BaseName() + " " + Title, @"\b(ISO|DIN|EN|ANSI|ASME|JIS|GB|BS|AS|KS|IS)\s*-?\s*(\d{2,5})\b");
                return m.Success ? m.Groups[1].Value + " " + m.Groups[2].Value : null;
            }

            public Evaluation Evaluate(string size, Dictionary<string, string> choices, bool lenient, out string err, bool custom = false)
            {
                err = null;
                var g = SizeGrid;
                Func<string, string> norm = s => (s ?? "").Replace(" ", "").ToUpperInvariant();
                var rows = Data.Where(r => norm(Template(g.ValueList, r, null)) == norm(size)).ToList();
                // "6" for a thread size named "M6" (matching any other column picked the washer whose OD is 6: an M2.5)
                if (rows.Count == 0) rows = Data.Where(r => norm(Template(g.ValueList, r, null)) == "M" + norm(size)).ToList();
                if (rows.Count == 0) { err = "no size " + size + ". Sizes: " + ShortList(SizeNames()); return null; }
                // a table shared by several standards (7089/7090): prefer the row that names this part's number
                if (rows.Count > 1)
                {
                    var num = Regex.Matches(Name + " " + Title, @"\d{3,5}").Cast<Match>().Select(x => x.Value).ToList();
                    var pick = rows.Where(r => r.Values.Any(v => num.Contains((v ?? "").Trim()))).ToList();
                    if (pick.Count > 0) rows = pick;
                }
                var ev = new Evaluation { T = this, Main = rows[0], Choices = choices, Lenient = lenient, Custom = custom };
                if (!lenient)
                {
                    foreach (var x in Grids.Where(x => ev.Shown(x) && x.Number != g.Number))
                    {
                        ev.Value(x);
                        if (ev.Error != null) { err = ev.Error; return null; }
                    }
                    // every choice the size leaves open, at once, ready to copy (nothing is taken by default)
                    if (ev.Missing.Count > 0)
                    {
                        err = "choose " + (ev.Missing.Count == 1 ? "this option" : "these options") + " for " + size + " (no default is taken):\n"
                            + string.Join("\n", ev.Missing.Select(m => "  " + m.Key + ": " + m.Value))
                            + "\ne.g. \"options\":{" + string.Join(", ", ev.Missing.Select(m => "\"" + m.Key + "\":\"" + (m.Value.StartsWith("no standard") ? "<number>" : m.Value.Split(new[] { ", " }, StringSplitOptions.None)[0]) + "\"")) + "}";
                        return null;
                    }
                }
                return ev;
            }

            /// {text [COLUMN] <Grid10> text} → the text with the values; a value list without braces is a literal.
            public static string Template(string tpl, Dictionary<string, string> row, Func<int, string> grid)
            {
                if (tpl == null) return null;
                var s = tpl.Trim();
                if (!(s.StartsWith("{") && s.EndsWith("}"))) return s;
                s = s.Substring(1, s.Length - 2);
                s = Regex.Replace(s, @"\[([^\]]+)\]", m =>
                {
                    string v;
                    return row != null && row.TryGetValue(m.Groups[1].Value.Trim(), out v) && v != null ? v.Trim() : "\u0001";
                });
                s = Regex.Replace(s, @"<grid(-?\d+)>", m => { var v = grid == null ? null : grid(int.Parse(m.Groups[1].Value, Inv)); return v ?? "\u0001"; }, RegexOptions.IgnoreCase);
                return Conditions(s);
            }

            /// $IF$a=b:value|1=1:other$ENDIF$, nested: the innermost first; the first true condition gives the value.
            static string Conditions(string s)
            {
                for (int guard = 0; guard < 50; guard++)
                {
                    int i = s.LastIndexOf("$IF$", StringComparison.OrdinalIgnoreCase);
                    if (i < 0) break;
                    int j = s.IndexOf("$ENDIF$", i, StringComparison.OrdinalIgnoreCase);
                    if (j < 0) break;
                    string body = s.Substring(i + 4, j - i - 4), result = "";
                    foreach (var part in body.Split('|'))
                    {
                        int c = part.IndexOf(':');
                        if (c < 0) continue;
                        var cond = part.Substring(0, c).Split(new[] { '=' }, 2);
                        if (cond.Length == 2 && string.Equals(cond[0].Trim(), cond[1].Trim(), StringComparison.OrdinalIgnoreCase)) { result = part.Substring(c + 1); break; }
                    }
                    s = s.Substring(0, i) + result + s.Substring(j + 7);
                }
                return s;
            }
        }

        class Evaluation
        {
            public PartType T;
            public Dictionary<string, string> Main;
            public Dictionary<string, string> Choices;
            public bool Lenient, Custom;
            public string Error;
            public List<KeyValuePair<string, string>> Missing = new List<KeyValuePair<string, string>>();   // choice → its values
            public List<string> NonStandard = new List<string>();                                          // custom:true values taken
            readonly Dictionary<int, string> memo = new Dictionary<int, string>();
            readonly HashSet<int> busy = new HashSet<int>();

            /// A choice the user sees: its type can depend on other choices ({$IF$<Grid71>=SI:Hidden|1=1:STRING_COMBO$ENDIF$}).
            public bool Shown(Grid g)
            {
                if (g.Name == "") return false;
                var type = g.Type.IndexOf("$IF$", StringComparison.OrdinalIgnoreCase) >= 0 ? PartType.Template("{" + g.Type.Trim('{', '}') + "}", Main, GridValue) ?? "" : g.Type;
                return type.IndexOf("COMBO", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            string GridValue(int n) { var g = T.Grids.FirstOrDefault(x => x.Number == n); return g == null ? null : Value(g); }

            /// The rows of the grid's alternative table that satisfy its relation ([Col=Controller@X][Col=<Grid10>][Col=literal]).
            List<Dictionary<string, string>> AltRows(Grid g)
            {
                var table = T.Table(g.Alt);
                if (table == null) return new List<Dictionary<string, string>>();
                var rows = T.Db.Query("select * from \"" + table + "\"").Where(r => { string v; return !r.TryGetValue("enabled", out v) || v == null || v == "1"; }).ToList();
                foreach (Match m in Regex.Matches(g.Relation, @"\[\s*([^=\]]+?)\s*=\s*([^\]]*?)\s*\]"))
                {
                    var col = m.Groups[1].Value;
                    var rhs = m.Groups[2].Value;
                    string want;
                    if (rhs.StartsWith("Controller@", StringComparison.OrdinalIgnoreCase)) { string v; want = Main.TryGetValue(rhs.Substring(11), out v) ? v : null; }
                    else if (Regex.IsMatch(rhs, @"^<grid-?\d+>$", RegexOptions.IgnoreCase)) want = GridValue(int.Parse(Regex.Match(rhs, @"-?\d+").Value, Inv));
                    else want = rhs;
                    if (want == null) continue;
                    rows = rows.Where(r => { string v; return r.TryGetValue(col, out v) && Same(v, want); }).ToList();
                }
                return rows;
            }

            static bool Same(string a, string b)
            {
                a = (a ?? "").Trim(); b = (b ?? "").Trim();
                if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
                double x, y;
                return double.TryParse(a, NumberStyles.Float, Inv, out x) && double.TryParse(b, NumberStyles.Float, Inv, out y) && Math.Abs(x - y) < 1e-9;
            }

            public List<string> Options(Grid g)
            {
                if (g.Alt == "" || !Shown(g)) return new List<string>();
                var opts = AltRows(g).Select(r => PartType.Template(g.ValueList, r, GridValue)).Where(x => x != null && x.IndexOf('\u0001') < 0).Distinct().ToList();
                double d;
                if (opts.All(x => double.TryParse(x, NumberStyles.Float, Inv, out d)))
                    opts = opts.OrderBy(x => double.Parse(x, Inv)).ToList();
                return opts;
            }

            public string Value(Grid g)
            {
                string v;
                if (memo.TryGetValue(g.Number, out v)) return v;
                if (!busy.Add(g.Number)) return null;
                try
                {
                    string chosen = null;
                    if (g.Name != "") Choices.TryGetValue(g.Name, out chosen);
                    if (chosen == null) Choices.TryGetValue("grid" + g.Number, out chosen);
                    if (g.Number == T.SizeGrid.Number) v = PartType.Template(g.ValueList, Main, GridValue);
                    else if (g.Alt != "")
                    {
                        var opts = Options(g);
                        if (!Shown(g)) { var rows = AltRows(g); v = rows.Count == 0 ? null : PartType.Template(g.ValueList, rows[0], GridValue); }
                        else if (chosen != null)
                        {
                            v = opts.FirstOrDefault(x => Same(x, chosen));
                            double num;
                            if (v == null && Custom && double.TryParse(chosen, NumberStyles.Float, Inv, out num))
                            {
                                // custom:true: a value the standard does not list, taken and marked as non-standard
                                v = chosen.Trim();
                                NonStandard.Add(g.Name + " " + v + (opts.Count > 0 ? " (standard: " + string.Join(", ", opts) + ")" : ""));
                            }
                            else if (v == null && Error == null)
                                Error = g.Name + " " + chosen + " is not a choice for this size. Choices: " + string.Join(", ", opts)
                                    + (double.TryParse(chosen, NumberStyles.Float, Inv, out num) ? ". A non-standard value needs custom:true (it is then marked as such)." : "");
                        }
                        else if (opts.Count == 1) v = opts[0];
                        else if (opts.Count > 1)
                        {
                            // never a silent default: the agent (and the user) choose
                            if (!Missing.Any(m => m.Key == g.Name)) Missing.Add(new KeyValuePair<string, string>(g.Name, string.Join(", ", opts)));
                            v = null;
                        }
                        else if (NonStandard.Count > 0 && g.Dimension != "" && g.Dimension != "SUPPRESSION")
                        {
                            // its values follow a non-standard choice: the table has none, so it must be given
                            if (!Missing.Any(m => m.Key == g.Name)) Missing.Add(new KeyValuePair<string, string>(g.Name, "no standard value for the non-standard choice above: give a number"));
                        }
                    }
                    else v = chosen ?? PartType.Template(g.ValueList, Main, GridValue);
                    if (v != null && v.IndexOf('\u0001') >= 0) v = v.Replace("\u0001", "");
                    memo[g.Number] = v;
                    return v;
                }
                finally { busy.Remove(g.Number); }
            }

            /// Features the choices turn on (true) or off (false): OnFeatures/OffFeatures of the grid, read in the row of the
            /// chosen value (display tables: "BallDetailed,BallsDetailed") or in the size row.
            public Dictionary<string, bool> Features()
            {
                var res = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (var g in T.Grids.Where(x => x.OnFeatures != "" || x.OffFeatures != ""))
                {
                    if (g.Alt != "" && !Shown(g)) continue;        // a choice hidden by another one (cage of a simplified bearing)
                    var row = Main;
                    if (g.Alt != "")
                    {
                        var v = Value(g);
                        if (v == null) continue;
                        row = AltRows(g).FirstOrDefault(r => Same(PartType.Template(g.ValueList, r, GridValue), v));
                        if (row == null) continue;
                    }
                    foreach (var on in new[] { true, false })
                    {
                        var tpl = on ? g.OnFeatures : g.OffFeatures;
                        if (tpl.IndexOf('{') < 0) tpl = "{" + tpl + "}";
                        var list = PartType.Template(tpl, row, GridValue) ?? "";
                        foreach (var f in list.Split(',').Select(x => x.Trim()).Where(x => x != "" && x.IndexOf('\u0001') < 0)) res[f] = on;
                    }
                }
                return res;
            }

            public string ConfigName()
            {
                var g = T.Grids.Where(x => x.Name.Equals("Configuration Name", StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.Number).FirstOrDefault();
                var s = g == null ? null : Clean(Raw(g));
                return string.IsNullOrEmpty(s) ? T.Title + " " + Value(T.SizeGrid) : s;
            }

            public string Designation()
            {
                var g = T.Grids.FirstOrDefault(x => x.Name.Equals("Designation", StringComparison.OrdinalIgnoreCase));
                var s = g == null ? null : Clean(Raw(g));
                return string.IsNullOrEmpty(s) ? ConfigName() : s;
            }

            string Raw(Grid g) { return PartType.Template(g.ValueList, Main, GridValue); }

            /// Empty parts left by unresolved values ("M6 - <empty> - x") are removed.
            static string Clean(string s)
            {
                if (s == null) return null;
                s = s.Replace("\u0001", "");
                s = Regex.Replace(s, @"(\s*-\s*)+(?=\s*-|\s*$)", "");
                s = Regex.Replace(s, @"\s*-\s*$", "");
                s = Regex.Replace(s, @"\s{2,}", " ");
                return s.Trim().Trim('-').Trim();
            }
        }
    }
}
