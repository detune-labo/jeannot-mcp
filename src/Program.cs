// Jeannot — a learning copilot for SOLIDWORKS.
// MCP server (Model Context Protocol, stdio transport, JSON-RPC 2.0, one message per line). C# 5, no dependencies.
//
//   jeannot.exe                      MCP server on stdin/stdout (logs go to stderr)
//   jeannot.exe --index [--force]    build the documentation index from the local SOLIDWORKS installation
//   jeannot.exe --tool NAME [JSON]   call one tool from the console (testing)
//   jeannot.exe --run FILE.cs        shortcut for --tool sw_run {"file": FILE}
//   jeannot.exe --progress-demo     shows the progress window going through its states (no SOLIDWORKS needed)
//   jeannot.exe --version
//
// Spec: https://modelcontextprotocol.io/specification
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Jeannot
{
    public static class Program
    {
        public const string Version = "0.3.1";
        static readonly string[] Protocols = { "2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05" };
        public static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };

        public static void Log(string s) { Console.Error.WriteLine("[jeannot] " + s); }

        [STAThread]
        public static int Main(string[] args)
        {
            Interop.HookResolver();
            Console.InputEncoding = new UTF8Encoding(false);
            var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            try
            {
                if (args.Length >= 1 && args[0] == "--version") { stdout.WriteLine("jeannot " + Version); return 0; }
                if (args.Length >= 1 && args[0] == "--progress-demo")
                {
                    Progress.Demo(s => stdout.WriteLine(s));
                    return 0;
                }
                if (args.Length >= 5 && args[0] == "--pdf-page") { Images.PdfChild(args, stdout); return 0; }   // used by sw_image
                if (args.Length >= 1 && args[0] == "--index")
                {
                    Docs.Build(args.Contains("--force"), s => stdout.WriteLine(s));
                    return 0;
                }
                if (args.Length >= 2 && (args[0] == "--tool" || args[0] == "--run"))
                {
                    string name = args[0] == "--run" ? "sw_run" : args[1];
                    var a = args[0] == "--run" ? new Dictionary<string, object> { { "file", Path.GetFullPath(args[1]) } }
                          : args.Length >= 3 ? (Dictionary<string, object>)Json.DeserializeObject(args[2].StartsWith("@") ? File.ReadAllText(args[2].Substring(1)) : args[2]) : new Dictionary<string, object>();
                    var r = Tools.Call(name, a);
                    stdout.Write(r.PlainText());
                    return r.IsError ? 1 : 0;
                }
                Serve(stdout);
                return 0;
            }
            catch (Exception e) { Log(e.ToString()); return 2; }
        }

        // ------------------------------------------------------------------ stdio loop
        static void Serve(StreamWriter stdout)
        {
            var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            Log("ready (v" + Version + ")");
            Progress.Start();
            Docs.EnsureInBackground();
            string line;
            while ((line = stdin.ReadLine()) != null)
            {
                if (line.Trim().Length == 0) continue;
                Dictionary<string, object> msg;
                try { msg = (Dictionary<string, object>)Json.DeserializeObject(line); }
                catch (Exception e) { stdout.WriteLine(Json.Serialize(Error(null, -32700, "Parse error: " + e.Message))); continue; }
                object id, m, p;
                msg.TryGetValue("id", out id);
                msg.TryGetValue("method", out m);
                msg.TryGetValue("params", out p);
                string method = m as string;
                if (method == null || id == null) continue;      // responses and notifications need no answer
                Dictionary<string, object> resp;
                try { resp = Handle(id, method, p as Dictionary<string, object> ?? new Dictionary<string, object>()); }
                catch (Exception e) { Log(e.ToString()); resp = Error(id, -32603, e.Message); }
                stdout.WriteLine(Json.Serialize(resp));
            }
            Progress.Shutdown();
        }

        static Dictionary<string, object> Ok(object id, object result)
        {
            return new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", id }, { "result", result } };
        }

        static Dictionary<string, object> Error(object id, int code, string message)
        {
            return new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", id },
                { "error", new Dictionary<string, object> { { "code", code }, { "message", message } } } };
        }

        static Dictionary<string, object> D(params object[] kv)
        {
            var d = new Dictionary<string, object>();
            for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        static Dictionary<string, object> Handle(object id, string method, Dictionary<string, object> p)
        {
            object o;
            switch (method)
            {
                case "initialize":
                    p.TryGetValue("protocolVersion", out o);
                    string v = Protocols.Contains(o as string) ? (string)o : Protocols[0];
                    return Ok(id, D("protocolVersion", v,
                        "capabilities", D("tools", D(), "resources", D(), "prompts", D()),
                        "serverInfo", D("name", "jeannot", "title", "Jeannot", "version", Version),
                        "instructions", Instructions));
                case "ping": return Ok(id, D());
                case "tools/list": return Ok(id, D("tools", Tools.List()));
                case "tools/call":
                    object n, a;
                    p.TryGetValue("name", out n);
                    p.TryGetValue("arguments", out a);
                    return Ok(id, Tools.Call((string)n, a as Dictionary<string, object> ?? new Dictionary<string, object>()).ToMcp());
                case "resources/list": return Ok(id, D("resources", Resources.List()));
                case "resources/templates/list": return Ok(id, D("resourceTemplates", new object[0]));
                case "resources/read":
                    p.TryGetValue("uri", out o);
                    var c = Resources.Read(o as string);
                    return c == null ? Error(id, -32002, "Resource not found: " + o) : Ok(id, D("contents", new object[] { c }));
                case "prompts/list": return Ok(id, D("prompts", Prompts.List()));
                case "prompts/get":
                    p.TryGetValue("name", out o);
                    object args; p.TryGetValue("arguments", out args);
                    var pr = Prompts.Get(o as string, args as Dictionary<string, object>);
                    return pr == null ? Error(id, -32602, "Unknown prompt: " + o) : Ok(id, pr);
                default: return Error(id, -32601, "Method not found: " + method);
            }
        }

        // Kept short on purpose: it is sent once per session. Details live in the jeannot://guide resource.
        const string Instructions =
            "Drives the running SOLIDWORKS through its API. API units: meters and radians (tool args also take '20mm', '1.5in', '30deg').\n" +
            "For any task, learn before acting: sw_docs_search (scope ui = what a command does and its options; api = which call; " +
            "tutorial = official workflows; recipe = verified code) -> sw_api_reflect / sw_inspect for exact signatures and live values -> " +
            "act with sw_call, sw_feature, sw_sketch or sw_run (C# 5) -> check with sw_check and sw_view -> sw_learn what worked.\n" +
            "If no API is found: ask the user to do it once by hand, then read sw_journal. sw_selection shows what the user picked.\n" +
            "Add-ins (Simulation, Flow, Routing, CAM…) are often installed but off: check sw_addin before concluding something is unavailable.\n" +
            "For work of several steps keep the user informed with sw_progress (task+total at the start, step+text per step, done at the end). " +
            "If a call answers STOPPED, the user pressed Stop: stop and ask. A [teach] block is an action the user demonstrated by hand: reproduce it and sw_learn it.\n" +
            "Blocking SOLIDWORKS dialogs are answered for you and reported as [dialog] lines: if one was cancelled, save inside the workspace and retry.\n" +
            "Tools act on the active document. If it changes between calls (the user switched windows), tools that modify refuse to run until sw_file activate says which one.\n" +
            "Before a task, read guide/index (what to read for each task: criteria guides and verified recipes) and follow the working rules " +
            "of guide/usage section 1g: no invented data; always report assumptions and shortcuts at the end.\n" +
            "Full guide: resource jeannot://guide (or sw_docs_read id=guide/usage); map: jeannot://guide/index.";
    }
}
