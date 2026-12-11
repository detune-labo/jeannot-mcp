// Configuration, SOLIDWORKS installation discovery, COM connection and the tool result type.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using SolidWorks.Interop.sldworks;

namespace Jeannot
{
    // ---------------------------------------------------------------------- configuration
    /// jeannot.config.json, looked up in %JEANNOT_CONFIG% (a project's own file, set in the env of its MCP registration),
    /// then next to the repo root (parent of bin\), then in %LOCALAPPDATA%\jeannot\config.json.
    ///   { "workspace": "C:\\...\\models", "readOnly": ["C:\\...\\originals"], "solidworks": "C:\\Program Files\\SOLIDWORKS Corp\\SOLIDWORKS" }
    public static class Config
    {
        public static string Workspace;          // the only place sw_file save / sw_learn-free writes may go
        public static string[] ReadOnly = new string[0];
        public static string SwOverride;
        public static string Source = "(defaults)";
        public static string Problem;            // a config file that could not be read (shown by sw_status)

        public static string ExeDir { get { return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location); } }
        public static string RepoDir { get { return Path.GetDirectoryName(ExeDir); } }
        public static string DataDir
        {
            get
            {
                var d = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "jeannot");
                Directory.CreateDirectory(d);
                return d;
            }
        }
        public static string KnowledgeDir { get { return Path.Combine(RepoDir, "knowledge"); } }
        public static string UserRecipesDir { get { var d = Path.Combine(DataDir, "recipes"); Directory.CreateDirectory(d); return d; } }
        public static string TempDir { get { var d = Path.Combine(Path.GetTempPath(), "jeannot"); Directory.CreateDirectory(d); return d; } }

        static Config()
        {
            Workspace = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments), "jeannot");
            var own = System.Environment.GetEnvironmentVariable("JEANNOT_CONFIG");
            if (!string.IsNullOrEmpty(own))
            {
                own = Path.GetFullPath(System.Environment.ExpandEnvironmentVariables(own));
                // a project that names its own file must not fall back on another project's folders without saying so
                if (!File.Exists(own)) Problem = "JEANNOT_CONFIG names " + own + ", which does not exist: the shared configuration is used instead";
            }
            var files = new List<string>();
            if (!string.IsNullOrEmpty(own) && File.Exists(own)) files.Add(own);
            files.Add(Path.Combine(RepoDir, "jeannot.config.json"));
            files.Add(Path.Combine(DataDir, "config.json"));
            foreach (var f in files)
            {
                if (!File.Exists(f)) continue;
                try
                {
                    var j = (Dictionary<string, object>)Program.Json.DeserializeObject(File.ReadAllText(f, Encoding.UTF8));
                    object o;
                    if (j.TryGetValue("workspace", out o) && o is string) Workspace = Full((string)o, f);
                    if (j.TryGetValue("readOnly", out o) && o is object[]) ReadOnly = ((object[])o).Select(x => Full((string)x, f)).ToArray();
                    if (j.TryGetValue("solidworks", out o) && o is string) SwOverride = (string)o;
                    if (j.TryGetValue("dialogs", out o) && o is string) DialogGuard.Mode = (string)o;
                    if (j.TryGetValue("progress", out o) && o is string) Progress.Mode = (string)o;
                    if (j.TryGetValue("feedback_url", out o) && o is string && ((string)o).Length > 0) Progress.FeedbackUrl = (string)o;
                    Source = f;
                }
                catch (Exception e)
                {
                    // An unreadable file must not silently give the defaults: try the next one and tell sw_status.
                    Program.Log("bad config " + f + ": " + e.Message);
                    Problem = "could not read " + f + ": " + e.Message;
                    continue;
                }
                break;
            }
            // tests: %JEANNOT_WORKSPACE% replaces the workspace, so they never write into the user's folders
            var ws = System.Environment.GetEnvironmentVariable("JEANNOT_WORKSPACE");
            if (!string.IsNullOrEmpty(ws)) { Workspace = Path.GetFullPath(ws); Source += " (workspace from JEANNOT_WORKSPACE)"; }
        }

        static string Full(string p, string configFile)
        {
            p = System.Environment.ExpandEnvironmentVariables(p);
            return Path.GetFullPath(Path.IsPathRooted(p) ? p : Path.Combine(Path.GetDirectoryName(configFile), p));
        }

        public static bool Inside(string path, string folder)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(folder)) return false;
            var a = Path.GetFullPath(path).TrimEnd('\\') + "\\";
            var b = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
            return a.StartsWith(b, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsReadOnly(string path) { return ReadOnly.Any(r => Inside(path, r)); }

        public static string CheckWritable(string path)
        {
            if (IsReadOnly(path)) return "Refused: " + path + " is inside a read-only folder (config).";
            if (!Inside(path, Workspace)) return "Refused: writes are only allowed inside the workspace " + Workspace + " (config).";
            return null;
        }

        /// Relative paths are resolved against the workspace.
        public static string Resolve(string p)
        {
            if (string.IsNullOrEmpty(p)) return p;
            p = System.Environment.ExpandEnvironmentVariables(p);
            return Path.GetFullPath(Path.IsPathRooted(p) ? p : Path.Combine(Workspace, p));
        }
    }

    // ---------------------------------------------------------------------- installation and interop assemblies
    public static class Interop
    {
        static string install;

        /// SOLIDWORKS program folder (…\SOLIDWORKS Corp\SOLIDWORKS), from config or the registry (newest version).
        public static string InstallDir
        {
            get
            {
                if (install != null) return install;
                if (!string.IsNullOrEmpty(Config.SwOverride) && Directory.Exists(Config.SwOverride)) return install = Config.SwOverride;
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\SolidWorks"))
                        if (k != null)
                            foreach (var v in k.GetSubKeyNames().Where(n => n.StartsWith("SOLIDWORKS 20")).OrderByDescending(n => n))
                                using (var s = k.OpenSubKey(v + @"\Setup"))
                                {
                                    var dir = s == null ? null : s.GetValue("SolidWorks Folder") as string;
                                    if (dir != null && Directory.Exists(dir)) return install = dir.TrimEnd('\\');
                                }
                }
                catch { }
                var def = @"C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS";
                return install = Directory.Exists(def) ? def : null;
            }
        }

        public static string ApiDir { get { return InstallDir == null ? null : Path.Combine(InstallDir, "api"); } }

        /// Interop assemblies of the installation: api\redist first, then the program folder.
        public static List<string> Assemblies()
        {
            var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (InstallDir == null) return new List<string>();
            foreach (var dir in new[] { Path.Combine(ApiDir, "redist"), InstallDir })
                if (Directory.Exists(dir))
                    foreach (var f in Directory.GetFiles(dir, "SolidWorks.Interop.*.dll"))
                        if (!found.ContainsKey(Path.GetFileName(f))) found[Path.GetFileName(f)] = f;
            return found.Values.OrderBy(x => x).ToList();
        }

        /// The exe is not shipped with Dassault's interop DLLs: they are loaded from the user's installation.
        public static void HookResolver()
        {
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                var name = new AssemblyName(e.Name).Name + ".dll";
                var local = Path.Combine(Config.ExeDir, name);
                if (File.Exists(local)) return Assembly.LoadFrom(local);
                var hit = Assemblies().FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
                return hit == null ? null : Assembly.LoadFrom(hit);
            };
        }

        static List<Assembly> loaded;
        /// All interop assemblies that load (used by reflection and by sw_run).
        public static List<Assembly> Loaded
        {
            get
            {
                if (loaded != null) return loaded;
                loaded = new List<Assembly>();
                foreach (var f in Assemblies())
                {
                    try { loaded.Add(Assembly.LoadFrom(f)); } catch (Exception e) { Program.Log("skip " + f + ": " + e.Message); }
                }
                return loaded;
            }
        }
    }

    // ---------------------------------------------------------------------- COM connection
    public static class Conn
    {
        static SldWorks app;

        /// The running SOLIDWORKS (started visible if none is running). Survives SOLIDWORKS restarts.
        public static SldWorks App
        {
            get
            {
                if (app != null)
                {
                    try { app.RevisionNumber(); return app; } catch { app = null; }
                }
                try { app = (SldWorks)Marshal.GetActiveObject("SldWorks.Application"); }
                catch
                {
                    var t = Type.GetTypeFromProgID("SldWorks.Application");
                    if (t == null) throw new InvalidOperationException("SOLIDWORKS is not installed (ProgID SldWorks.Application not registered).");
                    app = (SldWorks)Activator.CreateInstance(t);
                }
                app.Visible = true;
                app.UserControl = true;      // keep it open when this process ends
                return app;
            }
        }

        public static bool Running
        {
            get { try { Marshal.GetActiveObject("SldWorks.Application"); return true; } catch { return false; } }
        }

        // The document the tools act on. sw_file new/open/activate set it; it stays the target while the document SOLIDWORKS
        // shows in front is the one that was in front when it was set. If the user (or a script) brings another document to the
        // front, that one becomes the target again. This covers documents loaded only as references of an assembly, which
        // SOLIDWORKS cannot always bring to the front.
        static ModelDoc2 current;
        static string frontWhenSet;

        public static void SetCurrent(ModelDoc2 d)
        {
            current = d;
            var front = App.ActiveDoc as ModelDoc2;
            frontWhenSet = front == null ? null : front.GetTitle();
        }

        /// The target document, or null when no document is open.
        public static ModelDoc2 DocOrNull
        {
            get
            {
                var app = App;
                var front = app.ActiveDoc as ModelDoc2;
                if (current != null)
                {
                    string t = null;
                    try { t = current.GetTitle(); } catch { current = null; }
                    bool open = t != null && ((object[])app.GetDocuments() ?? new object[0]).Cast<ModelDoc2>().Any(x => x.GetTitle() == t);
                    string frontTitle = front == null ? null : front.GetTitle();
                    if (open && frontTitle == frontWhenSet) return current;
                    current = null;
                }
                return front;
            }
        }

        public static ModelDoc2 Doc
        {
            get
            {
                var d = DocOrNull;
                if (d == null) throw new InvalidOperationException("No active document.");
                return d;
            }
        }
    }

    // ---------------------------------------------------------------------- tool result
    public class Result
    {
        public List<string> Texts = new List<string>();
        public List<string> Images = new List<string>();   // PNG paths
        public bool IsError;

        public static Result Text(string t, bool error = false)
        {
            var r = new Result { IsError = error };
            r.Texts.Add(t);
            return r;
        }

        public static Result Fail(string t) { return Text(t, true); }

        public string PlainText()
        {
            var sb = new StringBuilder(string.Join("\n", Texts));
            foreach (var i in Images) sb.Append("\n[image] " + i);
            return sb.ToString().TrimEnd() + "\n";
        }

        public Dictionary<string, object> ToMcp()
        {
            var content = new List<object>();
            foreach (var t in Texts) content.Add(new Dictionary<string, object> { { "type", "text" }, { "text", t } });
            foreach (var i in Images)
                content.Add(new Dictionary<string, object> { { "type", "image" }, { "mimeType", "image/png" },
                    { "data", Convert.ToBase64String(File.ReadAllBytes(i)) } });
            return new Dictionary<string, object> { { "content", content.ToArray() }, { "isError", IsError } };
        }
    }
}
