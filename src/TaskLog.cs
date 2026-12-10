// Task log and report: everything that happened during one sw_progress task (steps, tool calls with their time and result,
// errors, answered dialogs, demonstrations, recipes learned), written as a self-contained HTML page the user opens from the
// progress window when the task ends. Reports go to <data dir>\reports (or %JEANNOT_REPORTS%, used by the tests), with a copy
// of the latest one as ultimo.html / latest.html; nothing is sent anywhere.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace Jeannot
{
    public static class TaskLog
    {
        public sealed class Ev
        {
            public DateTime T;          // UTC
            public string Kind;         // step | tool | note | stop | teach | learn | manual | done
            public int Step;
            public string Name, Detail;
            public double Secs;
            public bool Err;
        }

        static readonly object Lock = new object();
        static readonly List<Ev> Events = new List<Ev>();
        static string task;
        static DateTime start;
        const int MaxEvents = 5000;

        static bool Es { get { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es"; } }
        static string L(string es, string en) { return Es ? es : en; }

        public static void Begin(string title, DateTime now)
        {
            lock (Lock) { Events.Clear(); task = title; start = now; }
        }

        static void Add(Ev e)
        {
            lock (Lock) { if (Events.Count < MaxEvents) Events.Add(e); }
        }

        /// The last events (newest first), for the history in the progress window.
        public static List<Ev> Recent(int n)
        {
            lock (Lock) return Events.Where(e => e.Kind != "done").Reverse().Take(n).ToList();
        }

        public static void Step(int n, string text, DateTime now) { Add(new Ev { T = now, Kind = "step", Step = n, Name = text ?? "" }); }

        /// The agent often sends the step text after the step number: name the last step if it has no text yet.
        public static void StepText(int n, string text)
        {
            lock (Lock)
            {
                var last = Events.LastOrDefault(e => e.Kind == "step");
                if (last != null && last.Step == n && string.IsNullOrEmpty(last.Name)) last.Name = text;
            }
        }

        public static void Event(string kind, string name, string detail, DateTime now) { Add(new Ev { T = now, Kind = kind, Name = name, Detail = detail }); }

        /// Something left for a person to correct by hand (once per text): listed at the top of the report.
        public static void Manual(string what, string why, DateTime now)
        {
            lock (Lock)
            {
                if (Events.Any(e => e.Kind == "manual" && e.Name == what)) return;
                if (Events.Count < MaxEvents) Events.Add(new Ev { T = now, Kind = "manual", Name = what, Detail = why });
            }
        }

        /// The corrections left for a person in the current task, in order.
        public static List<string> ManualItems()
        {
            lock (Lock) return Events.Where(e => e.Kind == "manual").Select(e => e.Name + (string.IsNullOrEmpty(e.Detail) ? "" : " (" + e.Detail + ")")).ToList();
        }

        public static void Tool(string name, Dictionary<string, object> args, Result r, DateTime started, DateTime now, int step)
        {
            bool err = r == null || r.IsError;
            string detail = ArgsLine(name, args);
            if (err) detail = (detail.Length > 0 ? detail + " — " : "") + FirstLine(r == null ? "exception" : string.Join("\n", r.Texts), 240);
            Add(new Ev { T = started, Kind = "tool", Step = step, Name = name, Detail = detail, Secs = (now - started).TotalSeconds, Err = err });
            if (name == "sw_learn" && !err)
            {
                object n; args.TryGetValue("name", out n);
                Add(new Ev { T = now, Kind = "learn", Step = step, Name = System.Convert.ToString(n, CultureInfo.InvariantCulture) });
            }
        }

        static readonly string[] Keys = { "action", "path", "file", "name", "id", "query", "scope", "method", "target", "plane", "load", "unload", "view", "task" };

        static string ArgsLine(string tool, Dictionary<string, object> a)
        {
            if (a == null) return "";
            var parts = new List<string>();
            foreach (var k in Keys)
            {
                object v;
                if (!a.TryGetValue(k, out v) || v == null || v is Dictionary<string, object> || v is object[]) continue;
                var s = System.Convert.ToString(v, CultureInfo.InvariantCulture);
                if (k == "path" || k == "file") s = Path.GetFileName(s);
                parts.Add(k + "=" + (s.Length > 60 ? s.Substring(0, 57) + "…" : s));
                if (parts.Count == 3) break;
            }
            if (a.ContainsKey("code")) parts.Add(L("código C#", "C# code"));
            return string.Join(", ", parts);
        }

        static string FirstLine(string s, int max)
        {
            s = (s ?? "").Trim();
            int nl = s.IndexOf('\n');
            if (nl >= 0) s = s.Substring(0, nl).Trim();
            return s.Length > max ? s.Substring(0, max - 1) + "…" : s;
        }

        // ------------------------------------------------------------------ report
        static string Folder
        {
            get
            {
                var env = System.Environment.GetEnvironmentVariable("JEANNOT_REPORTS");
                var d = string.IsNullOrWhiteSpace(env) ? Path.Combine(Config.DataDir, "reports") : env.Trim();
                Directory.CreateDirectory(d); return d;
            }
        }

        /// Fixed name of the copy of the latest report, so the user always finds it in the same place.
        public static string LatestName { get { return L("ultimo.html", "latest.html"); } }

        /// Writes (or rewrites) the report of the current task and returns its path; null when there is no task.
        public static string Write(string outcome, DateTime? end, int totalSteps)
        {
            List<Ev> ev; string title; DateTime t0;
            lock (Lock)
            {
                if (task == null) return null;
                ev = Events.ToList(); title = task; t0 = start;
            }
            var t1 = end ?? DateTime.UtcNow;
            var path = Path.Combine(Folder, t0.ToLocalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + " " + Slug(title) + ".html");
            var html = Html(title, t0, t1, outcome, totalSteps, ev);
            File.WriteAllText(path, html, new UTF8Encoding(false));
            try { File.WriteAllText(Path.Combine(Folder, LatestName), html, new UTF8Encoding(false)); } catch (IOException) { }   // locked by a viewer: the dated one is written anyway
            return path;
        }

        static string Slug(string s)
        {
            var sb = new StringBuilder();
            foreach (var ch in s.Normalize(NormalizationForm.FormD))
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (cat == UnicodeCategory.NonSpacingMark) continue;
                sb.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : '-');
            }
            var r = string.Join("-", sb.ToString().Split(new[] { '-' }, StringSplitOptions.RemoveEmptyEntries));
            return r.Length > 50 ? r.Substring(0, 50) : (r.Length == 0 ? "task" : r);
        }

        static string H(string s) { return WebUtility.HtmlEncode(s ?? ""); }

        static string Dur(double s)
        {
            if (s < 1) return "<1 s";
            if (s < 60) return Math.Round(s) + " s";
            var t = TimeSpan.FromSeconds(s);
            return t.TotalHours >= 1 ? string.Format("{0} h {1:00} min", (int)t.TotalHours, t.Minutes) : string.Format("{0} min {1:00} s", (int)t.TotalMinutes, t.Seconds);
        }

        static string Clock(DateTime utc) { return utc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture); }

        static string Html(string title, DateTime t0, DateTime t1, string outcome, int totalSteps, List<Ev> ev)
        {
            var steps = ev.Where(e => e.Kind == "step").ToList();
            var tools = ev.Where(e => e.Kind == "tool").ToList();
            var errors = tools.Where(e => e.Err).ToList();
            var notes = ev.Where(e => e.Kind == "note").ToList();
            var learned = ev.Where(e => e.Kind == "learn").ToList();
            var teach = ev.Where(e => e.Kind == "teach").ToList();
            var stops = ev.Where(e => e.Kind == "stop").ToList();
            var manual = ev.Where(e => e.Kind == "manual").ToList();
            double toolTime = tools.Sum(e => e.Secs);

            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"").Append(Es ? "es" : "en").Append("\"><head><meta charset=\"utf-8\"><title>")
              .Append(H(L("Informe", "Report") + " · " + title)).Append("</title><style>")
              .Append("body{font:14px/1.45 'Segoe UI',system-ui,sans-serif;margin:0;background:#f6f7f9;color:#1f2328}")
              .Append("header{background:#1e1e1e;color:#e8e8e8;padding:18px 28px}header h1{margin:0;font-size:20px;font-weight:600}")
              .Append("header .sub{color:#9aa0a6;margin-top:4px}main{padding:20px 28px;max-width:1100px}")
              .Append(".cards{display:flex;flex-wrap:wrap;gap:10px;margin-bottom:18px}.card{background:#fff;border:1px solid #e1e4e8;border-radius:8px;padding:10px 14px;min-width:120px}")
              .Append(".card b{display:block;font-size:20px}.card span{color:#57606a;font-size:12px}")
              .Append("h2{font-size:16px;margin:22px 0 8px}table{border-collapse:collapse;width:100%;background:#fff;border:1px solid #e1e4e8;border-radius:8px;overflow:hidden}")
              .Append("th,td{text-align:left;padding:6px 10px;border-bottom:1px solid #eef0f2;vertical-align:top}th{background:#f0f2f4;font-weight:600;font-size:12px;color:#57606a}th.n{text-align:right}.card.bad b{color:#b42318}")
              .Append("td.n{text-align:right;white-space:nowrap}.err{color:#b42318}.ok{color:#1a7f37}.dim{color:#8b949e}code{font-family:Consolas,monospace;font-size:12.5px}")
              .Append(".manual{background:#fff8e6;border:1px solid #f0c36d;border-radius:8px;padding:10px 16px;margin-bottom:18px}.manual h2{margin:4px 0 6px;color:#8a6100}.manual ul{margin:4px 0}")
              .Append(".pill{display:inline-block;padding:1px 8px;border-radius:10px;font-size:12px;font-weight:600}.p-ok{background:#dafbe1;color:#1a7f37}.p-stop{background:#fff3cd;color:#8a6100}")
              .Append("</style></head><body><header><h1>").Append(H(title)).Append("</h1><div class=\"sub\">")
              .Append(H(t0.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) + " – " + t1.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture)))
              .Append(" · ").Append(H(Dur((t1 - t0).TotalSeconds))).Append(" · <span class=\"pill ").Append(stops.Count > 0 ? "p-stop" : "p-ok").Append("\">")
              .Append(H(outcome)).Append("</span> · Jeannot ").Append(H(Program.Version)).Append("</div></header><main>");

            sb.Append("<div class=\"cards\">");
            Card(sb, steps.Count + (totalSteps > 0 ? " / " + totalSteps : ""), L("pasos", "steps"));
            Card(sb, tools.Count.ToString(CultureInfo.InvariantCulture), L("llamadas a herramientas", "tool calls"));
            Card(sb, Dur(toolTime), L("tiempo en herramientas", "time in tools"));
            Card(sb, Dur(Math.Max(0, (t1 - t0).TotalSeconds - toolTime)), L("tiempo del agente entre llamadas", "agent time between calls"));
            Card(sb, errors.Count.ToString(CultureInfo.InvariantCulture), L("errores", "errors"), errors.Count > 0);
            Card(sb, notes.Count.ToString(CultureInfo.InvariantCulture), L("diálogos y avisos", "dialogs and notices"));
            Card(sb, learned.Count.ToString(CultureInfo.InvariantCulture), L("recetas aprendidas", "recipes learned"));
            if (manual.Count > 0) Card(sb, manual.Count.ToString(CultureInfo.InvariantCulture), L("correcciones a mano", "corrections by hand"), true);
            sb.Append("</div>");
            if (manual.Count > 0)
            {
                sb.Append("<div class=\"manual\"><h2>").Append(L("Correcciones que debe revisar o hacer una persona", "Corrections a person should check or make")).Append("</h2><p>")
                  .Append(H(L("Jeannot no pudo hacerlas solo (la API no lo permite o nadie respondió a tiempo en la ventana). Revisalas en SOLIDWORKS antes de dar el trabajo por terminado.",
                              "Jeannot could not do these alone (the API does not allow it, or nobody answered in the window in time). Check them in SOLIDWORKS before calling the work finished.")))
                  .Append("</p><ul>");
                foreach (var e in manual)
                    sb.Append("<li>").Append(H(e.Name)).Append(string.IsNullOrEmpty(e.Detail) ? "" : " <span class=\"dim\">— " + H(e.Detail) + "</span>").Append("</li>");
                sb.Append("</ul></div>");
            }
            sb.Append("<p class=\"dim\">").Append(H(L(
                "Tiempo en herramientas: lo que tardó SOLIDWORKS (u otra herramienta) en responder. Tiempo del agente: el resto, en que el agente lee, piensa y escribe scripts, código o informes entre una llamada y la siguiente.",
                "Time in tools: how long SOLIDWORKS (or another tool) took to answer. Agent time: the rest, when the agent reads, thinks and writes scripts, code or reports between calls.")))
              .Append("</p>");

            if (steps.Count > 0)
            {
                sb.Append("<h2>").Append(L("Pasos", "Steps")).Append("</h2><table><tr><th class=\"n\">#</th><th>").Append(L("Paso", "Step")).Append("</th><th>")
                  .Append(L("Inicio", "Start")).Append("</th><th class=\"n\">").Append(L("Duración", "Duration")).Append("</th><th class=\"n\">").Append(L("Herramientas", "Tools")).Append("</th><th class=\"n\">").Append(L("Errores", "Errors")).Append("</th></tr>");
                for (int i = 0; i < steps.Count; i++)
                {
                    var s = steps[i];
                    var next = i + 1 < steps.Count ? steps[i + 1].T : t1;
                    var inStep = tools.Where(e => e.T >= s.T && e.T < next).ToList();
                    sb.Append("<tr><td class=\"n\">").Append(s.Step).Append("</td><td>").Append(H(s.Name)).Append("</td><td>").Append(Clock(s.T))
                      .Append("</td><td class=\"n\">").Append(H(Dur((next - s.T).TotalSeconds))).Append("</td><td class=\"n\">").Append(inStep.Count)
                      .Append("</td><td class=\"n").Append(inStep.Any(e => e.Err) ? " err" : "").Append("\">").Append(inStep.Count(e => e.Err)).Append("</td></tr>");
                }
                sb.Append("</table>");
            }

            if (errors.Count > 0)
            {
                sb.Append("<h2 class=\"err\">").Append(L("Errores", "Errors")).Append("</h2><table><tr><th>").Append(L("Hora", "Time")).Append("</th><th>")
                  .Append(L("Herramienta", "Tool")).Append("</th><th>").Append(L("Detalle", "Detail")).Append("</th></tr>");
                foreach (var e in errors)
                    sb.Append("<tr><td>").Append(Clock(e.T)).Append("</td><td><code>").Append(H(e.Name)).Append("</code></td><td>").Append(H(e.Detail)).Append("</td></tr>");
                sb.Append("</table>");
            }

            if (learned.Count > 0 || teach.Count > 0)
            {
                sb.Append("<h2>").Append(L("Aprendizajes", "Learning")).Append("</h2><table><tr><th>").Append(L("Hora", "Time")).Append("</th><th>")
                  .Append(L("Qué", "What")).Append("</th></tr>");
                foreach (var e in learned.Concat(teach).OrderBy(e => e.T))
                    sb.Append("<tr><td>").Append(Clock(e.T)).Append("</td><td>")
                      .Append(e.Kind == "learn" ? L("Receta guardada: ", "Recipe saved: ") + "<code>recipe/" + H(e.Name) + "</code>" : H(e.Name) + (string.IsNullOrEmpty(e.Detail) ? "" : " — " + H(e.Detail)))
                      .Append("</td></tr>");
                sb.Append("</table>");
            }

            if (notes.Count > 0 || stops.Count > 0)
            {
                sb.Append("<h2>").Append(L("Diálogos y avisos", "Dialogs and notices")).Append("</h2><table><tr><th>").Append(L("Hora", "Time")).Append("</th><th>")
                  .Append(L("Aviso", "Notice")).Append("</th></tr>");
                foreach (var e in notes.Concat(stops).OrderBy(e => e.T))
                    sb.Append("<tr><td>").Append(Clock(e.T)).Append("</td><td>").Append(H(e.Name)).Append("</td></tr>");
                sb.Append("</table>");
            }

            if (tools.Count > 0)
            {
                sb.Append("<h2>").Append(L("Herramientas usadas", "Tools used")).Append("</h2><table><tr><th>").Append(L("Herramienta", "Tool")).Append("</th><th>")
                  .Append(L("Llamadas", "Calls")).Append("</th><th class=\"n\">").Append(L("Tiempo total", "Total time")).Append("</th><th class=\"n\">").Append(L("Más larga", "Longest")).Append("</th><th>")
                  .Append(L("Errores", "Errors")).Append("</th></tr>");
                foreach (var g in tools.GroupBy(e => e.Name).OrderByDescending(g => g.Sum(e => e.Secs)))
                    sb.Append("<tr><td><code>").Append(H(g.Key)).Append("</code></td><td class=\"n\">").Append(g.Count()).Append("</td><td class=\"n\">")
                      .Append(H(Dur(g.Sum(e => e.Secs)))).Append("</td><td class=\"n\">").Append(H(Dur(g.Max(e => e.Secs)))).Append("</td><td class=\"n")
                      .Append(g.Any(e => e.Err) ? " err" : "").Append("\">").Append(g.Count(e => e.Err)).Append("</td></tr>");
                sb.Append("</table>");

                sb.Append("<h2>").Append(L("Registro completo", "Full log")).Append("</h2><table><tr><th>").Append(L("Hora", "Time")).Append("</th><th class=\"n\">")
                  .Append(L("Paso", "Step")).Append("</th><th>").Append(L("Herramienta", "Tool")).Append("</th><th class=\"n\">").Append(L("Duración", "Duration")).Append("</th><th>")
                  .Append(L("Resultado", "Result")).Append("</th><th>").Append(L("Detalle", "Detail")).Append("</th></tr>");
                foreach (var e in tools)
                    sb.Append("<tr><td>").Append(Clock(e.T)).Append("</td><td class=\"n\">").Append(e.Step > 0 ? e.Step.ToString(CultureInfo.InvariantCulture) : "")
                      .Append("</td><td><code>").Append(H(e.Name)).Append("</code></td><td class=\"n\">").Append(H(Dur(e.Secs))).Append("</td><td class=\"")
                      .Append(e.Err ? "err\">" + L("error", "error") : "ok\">ok").Append("</td><td class=\"dim\">").Append(H(e.Detail)).Append("</td></tr>");
                sb.Append("</table>");
            }
            sb.Append("<p class=\"dim\">").Append(L("Generado por Jeannot. Este archivo queda en tu PC: ", "Generated by Jeannot. This file stays on your PC: "))
              .Append(H(Folder)).Append("</p></main></body></html>");
            return sb.ToString();
        }

        static void Card(StringBuilder sb, string value, string label, bool bad = false)
        {
            sb.Append(bad ? "<div class=\"card bad\"><b>" : "<div class=\"card\"><b>").Append(H(value)).Append("</b><span>").Append(H(label)).Append("</span></div>");
        }
    }
}
