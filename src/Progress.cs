// Progress window: a small dark always-on-top window that shows what the agent is doing (task, step, progress bar, time left),
// lets the user stop the agent in an orderly way, teach it an action by hand, and send feedback. It has its own taskbar button
// (with the progress drawn on it) so the user can minimize it and bring it back. It runs on its own STA thread; the JSON-RPC
// loop and the COM calls stay on the main thread. It never takes the focus by itself.
//
// Fed by two sources: the agent (tool sw_progress: task, total, step, text, estimate) and the server itself (every tool
// call, dialog-guard events). The user's buttons only set flags that the next tool call reads: nothing is ever interrupted.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Jeannot
{
    public static class Progress
    {
        /// "on" (default) or "off" (no window; sw_progress is still accepted). Config key "progress".
        public static string Mode = "on";
        /// Where the feedback link points. Config key "feedback_url" (for forks).
        public static string FeedbackUrl = "https://github.com/detune-labo/jeannot-mcp/issues/new?template=feedback.md";

        static readonly object Lock = new object();
        // task state
        static string task, text, note;
        static int total, step;
        static double etaHint;                       // agent's estimate for the whole task, seconds (0 = none)
        static DateTime taskStart, stepStart, lastActivity, doneAt;
        static readonly List<double> stepSeconds = new List<double>();
        static bool done, dismissed, stopped;
        // tool state
        static string tool;
        static DateTime toolStart;
        // user requests
        static volatile bool stopRequested;
        static string pendingTeach;                  // a demonstration the user offered, for the next tool call
        // teach mode
        static bool teaching, teachAsked;            // teachAsked: the agent is waiting in sw_progress teach=…
        static string teachRequest;
        static string teachAnswer;                   // "done" | "cancel"
        static string teachNote;
        static DateTime teachReact;                  // the user typed in the window or clicked it while a demonstration was asked
        static readonly ManualResetEvent TeachEvent = new ManualResetEvent(false);
        static string reportPath;                    // report of the last finished (or stopped) task

        static Thread ui;
        static ProgressForm form;

        static bool IsOn { get { return Mode != "off" && System.Environment.UserInteractive; } }
        static bool Es { get { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es"; } }
        internal static string L(string es, string en) { return Es ? es : en; }

        // ------------------------------------------------------------------ called by the server
        /// Starts the window thread (hidden until there is something to show). Server mode only.
        public static void Start() { if (IsOn) Ensure(); }

        public static void Shutdown()
        {
            var f = form;
            if (f != null) try { f.BeginInvoke(new Action(f.Shutdown)); } catch { }
        }

        /// True once after the user pressed Stop: the caller returns an error instead of running the tool.
        public static bool TakeStop()
        {
            if (!stopRequested) return false;
            stopRequested = false;
            int n;
            lock (Lock) { text = L("Detenido por el usuario.", "Stopped by the user."); done = true; stopped = true; doneAt = DateTime.UtcNow; n = total; }
            TaskLog.Event("stop", L("Detenido por el usuario (botón Detener).", "Stopped by the user (Stop button)."), null, DateTime.UtcNow);
            WriteReport(L("Detenida", "Stopped"), n);
            Poke();
            return true;
        }

        public const string StopMessage = "STOPPED: the user pressed Stop in the Jeannot progress window. This call did not run. " +
            "Stop the task here, tell the user what is done and what is left, and ask before continuing.";

        /// The demonstration the user offered with the Teach button, once, for the next tool result.
        public static string TakeTeach()
        {
            lock (Lock) { var t = pendingTeach; pendingTeach = null; return t; }
        }

        public static void ToolStarted(string name)
        {
            lock (Lock) { tool = name; toolStart = DateTime.UtcNow; lastActivity = toolStart; }
            if (IsOn) Ensure();
            Poke();
        }

        public static void ToolFinished(string name, Dictionary<string, object> args, Result r)
        {
            var now = DateTime.UtcNow; DateTime started; int st;
            lock (Lock) { started = toolStart; st = step; tool = null; lastActivity = now; }
            try { TaskLog.Tool(name, args, r, started, now, st); } catch (Exception e) { Program.Log("task log: " + e.Message); }
            Poke();
        }

        static void WriteReport(string outcome, int totalSteps)
        {
            try { var p = TaskLog.Write(outcome, DateTime.UtcNow, totalSteps); lock (Lock) reportPath = p; }
            catch (Exception e) { Program.Log("task report: " + e.Message); }
        }

        /// Opens the report of the current task (rewritten first, so it includes everything up to now).
        static void OpenReport()
        {
            bool fin; int n; string path;
            lock (Lock) { fin = done; n = total; path = reportPath; }
            if (!fin || path == null) { WriteReport(fin ? L("Terminada", "Finished") : L("En curso", "In progress"), n); lock (Lock) path = reportPath; }
            if (path == null) return;
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception e) { Program.Log("task report: " + e.Message); }
        }

        /// One-line event shown under the bar (dialog answered, etc.).
        public static void Note(string s)
        {
            lock (Lock) note = s;
            TaskLog.Event("note", s, null, DateTime.UtcNow);
            Poke();
        }

        // ------------------------------------------------------------------ sw_progress
        public static Result Update(string newTask, int? newTotal, int? newStep, string newText, double? eta, bool finish, string teach, int teachWait,
                                    int teachStart = 0, string manual = null)
        {
            if (!string.IsNullOrEmpty(teach))
            {
                // The rest of the same call is not lost: task/step/text/manual first, then the request, then done.
                if (newTask != null || newTotal.HasValue || newStep.HasValue || newText != null || eta.HasValue || !string.IsNullOrWhiteSpace(manual))
                    Update(newTask, newTotal, newStep, newText, eta, false, null, 0, 0, manual);
                var tr = Teach(teach, teachWait <= 0 ? 600 : teachWait, teachStart <= 0 ? 20 : teachStart);
                if (!finish) return tr;
                var fr = Update(null, null, null, null, null, true, null, 0);
                return Result.Text(tr.Texts[0] + "\n" + fr.Texts[0], tr.IsError);
            }
            var now = DateTime.UtcNow;
            lock (Lock)
            {
                if (newTask != null)
                {
                    task = newTask; total = 0; step = 0; text = null; note = null; etaHint = 0; done = false; stopped = false; dismissed = false;
                    stepSeconds.Clear(); taskStart = now; stepStart = now; reportPath = null;
                    TaskLog.Begin(newTask, now);
                }
                if (task == null) { task = L("Trabajando en SOLIDWORKS", "Working in SOLIDWORKS"); taskStart = now; stepStart = now; done = false; TaskLog.Begin(task, now); }
                else if (stopped && newTask == null && !finish && (newStep.HasValue || newText != null))
                {
                    // The user stopped the task and then asked the agent to go on: resume the same task (its log and timing continue).
                    done = false; stopped = false; dismissed = false; reportPath = null; stepStart = now;
                    TaskLog.Event("note", L("Reanudada a pedido del usuario después de Detener.", "Resumed at the user's request after Stop."), null, now);
                }
                if (newTotal.HasValue) total = Math.Max(0, newTotal.Value);
                if (eta.HasValue) etaHint = Math.Max(0, eta.Value);
                if (newStep.HasValue && newStep.Value != step)
                {
                    if (step > 0 && newStep.Value > step) stepSeconds.Add((now - stepStart).TotalSeconds / (newStep.Value - step));
                    step = newStep.Value; stepStart = now;
                    if (total > 0 && step > total) total = step;
                    if (!finish) TaskLog.Step(step, newText, now);
                }
                else if (newText != null && !finish) TaskLog.StepText(step, newText);
                if (newText != null) text = newText;
                if (!string.IsNullOrWhiteSpace(manual)) TaskLog.Manual(manual.Trim(), null, now);
                if (finish) { done = true; doneAt = now; if (total > 0) step = total + 1; if (newText == null) text = L("Tarea terminada.", "Task finished."); }
                lastActivity = now;
            }
            string report = null;
            if (finish)
            {
                int n; lock (Lock) n = total;
                TaskLog.Event("done", text, null, now);
                WriteReport(L("Terminada", "Finished"), n);
                lock (Lock) report = reportPath;
            }
            if (IsOn) Ensure();
            Poke();
            var left = TaskLog.ManualItems();
            string leftText = left.Count == 0 ? "" : "\nLeft for a person to correct by hand (listed in the report; tell the user):\n  - " + string.Join("\n  - ", left);
            return Result.Text((finish ? "Progress: done." + (report != null ? " Report for the user: " + report : "") : "Progress: " + Summary())
                + (finish || !string.IsNullOrWhiteSpace(manual) ? leftText : ""));
        }

        /// Something Jeannot could not do and a person should check or do by hand: listed at the top of the task report and in
        /// the answer to sw_progress done (arranging dimensions, a datum's leader, etc.).
        public static void Manual(string what, string why = null)
        {
            TaskLog.Manual(what, why, DateTime.UtcNow);
        }

        /// Plain-text state (tests and the tool's answer).
        public static string Summary()
        {
            lock (Lock)
                return (task ?? "-") + (total > 0 ? " | step " + Math.Min(step, total) + "/" + total : step > 0 ? " | step " + step : "") +
                       (text != null ? " | " + text : "") + " | " + EtaText(DateTime.UtcNow) + (done ? " | done" : "");
        }

        /// Agent asks the user to demonstrate an action: marks the journal, shows the request and waits for Done / Can't.
        /// The user has startSeconds to react (type in the window, click it, select something or open a command in
        /// SOLIDWORKS); then the wait goes on up to waitSeconds. With no answer, the request is left as a correction by hand.
        static Result Teach(string request, int waitSeconds, int startSeconds = 20)
        {
            if (!IsOn) return Result.Fail("The progress window is off (config \"progress\": \"off\"): ask in the chat, with sw_journal mark=true / since_mark=true.");
            var mark = Model.Journal(0, true, false, false, null);
            if (mark.IsError) return mark;
            lock (Lock)
            {
                teaching = true; teachAsked = true; teachRequest = request; teachAnswer = null; teachNote = null; dismissed = false;
                lastActivity = DateTime.UtcNow;
            }
            TeachEvent.Reset();
            Ensure();
            Poke();
            var t0 = DateTime.UtcNow;
            string sig0 = SwSignature();
            bool answered = false, reacted = false;
            while (true)
            {
                double el = (DateTime.UtcNow - t0).TotalSeconds;
                if (el >= (reacted ? waitSeconds : Math.Min(startSeconds, waitSeconds))) break;
                if (TeachEvent.WaitOne(TimeSpan.FromSeconds(1))) { answered = true; break; }
                if (!reacted)
                {
                    DateTime r; lock (Lock) r = teachReact;
                    var sig = SwSignature();
                    reacted = r > t0 || (sig != null && sig != sig0);
                }
            }
            string ans, userNote;
            lock (Lock)
            {
                ans = answered ? teachAnswer : "timeout";
                userNote = teachNote;
                teaching = false; teachAsked = false; lastActivity = DateTime.UtcNow;
            }
            Poke();
            TaskLog.Event("teach", L("Demostración pedida por el agente: ", "Demonstration asked by the agent: ") + request,
                ans == "done" ? L("hecha", "done") : ans == "cancel" ? L("el usuario no sabe hacerlo", "the user can't") : L("sin respuesta", "no answer"), DateTime.UtcNow);
            if (ans == "cancel")
            {
                Manual(request, L("el usuario no pudo hacerlo cuando se le pidió", "the user could not do it when asked"));
                return Result.Text("The user cannot do it by hand (pressed \"I don't know how\"). It is listed in the task report as a correction by hand; go on." + NoteLine(userNote));
            }
            if (ans != "done")
            {
                Manual(request, reacted ? L("sin respuesta en la ventana", "no answer in the window") : L("nadie respondió en " + startSeconds + " s", "nobody answered within " + startSeconds + " s"));
                return Result.Text("No answer from the user " + (reacted ? "after " + waitSeconds + " s" : "within " + startSeconds + " s") +
                    "; nothing recorded. It is listed in the task report as a correction for a person to make by hand: go on with the task and name it in your final summary.");
            }
            var rec = Model.Journal(80, false, true, false, null);
            return Result.Text("The user did it by hand." + NoteLine(userNote) + "\nRecorded since the request:\n" + string.Join("\n", rec.Texts) +
                "\nReproduce it through the API, verify, then save it with sw_learn.");
        }

        /// What the user is doing in SOLIDWORKS (front document, selection, running command): a change means the user reacted.
        static string SwSignature()
        {
            try
            {
                if (!Conn.Running) return null;
                var app = Conn.App;
                var d = app.ActiveDoc as SolidWorks.Interop.sldworks.ModelDoc2;
                int cmd; string pm; bool ui;
                app.GetRunningCommandInfo(out cmd, out pm, out ui);
                int sel = d == null ? 0 : ((SolidWorks.Interop.sldworks.SelectionMgr)d.SelectionManager).GetSelectedObjectCount2(-1);
                return (d == null ? "" : d.GetTitle()) + "|" + sel + "|" + cmd + "|" + pm;
            }
            catch { return null; }
        }

        static string NoteLine(string n) { return string.IsNullOrWhiteSpace(n) ? "" : "\nUser's note: " + n.Trim(); }

        // ------------------------------------------------------------------ demo (jeannot.exe --progress-demo)
        /// Walks the window through its states so its look can be reviewed without an agent or SOLIDWORKS.
        public static void Demo(Action<string> log)
        {
            Mode = "on";
            Action<string, int> pause = (what, ms) => { log(what); Thread.Sleep(ms); };
            Update(L("Demostración: brida con cubo roscado", "Demo: flange with threaded hub"), 6, 1, L("Leyendo el plano", "Reading the drawing"), 90, false, null, 0);
            pause("step 1/6", 4000);
            Update(null, null, 2, L("Croquis del perfil revolucionado", "Revolved profile sketch"), null, false, null, 0);
            ToolStarted("sw_sketch"); pause("step 2/6 + tool sw_sketch", 5000); ToolFinished("sw_sketch", new Dictionary<string, object> { { "plane", "front" } }, Result.Text("ok"));
            ToolStarted("sw_check"); Thread.Sleep(300); ToolFinished("sw_check", null, Result.Fail("Sketch2 is under-defined (2 DOF)"));
            Update(null, null, 3, L("Agujeros y patrón circular", "Holes and circular pattern"), null, false, null, 0);
            Note(L("[dialog] \"Reconstruir ahora?\" respondido: Sí", "[dialog] \"Rebuild now?\" answered: Yes"));
            pause("step 3/6 + dialog note", 5000);
            Update(null, null, 4, L("DimXpert: datums y tolerancias", "DimXpert: datums and tolerances"), null, false, null, 0);
            ToolStarted("sw_run"); pause("step 4/6 + tool sw_run (long)", 7000); ToolFinished("sw_run", new Dictionary<string, object> { { "file", @"C:\demo\dimxpert.cs" } }, Result.Text("ok"));
            ToolStarted("sw_learn"); Thread.Sleep(200); ToolFinished("sw_learn", new Dictionary<string, object> { { "name", "demo-recipe" } }, Result.Text("Saved"));
            Update(null, null, 5, L("Plano: vistas y anotaciones", "Drawing: views and annotations"), null, false, null, 0);
            pause("step 5/6", 4000);
            Update(L("Tarea sin pasos (barra indeterminada)", "Task without steps (indeterminate bar)"), null, null, L("Buscando en la ayuda", "Searching the help"), null, false, null, 0);
            ToolStarted("sw_docs_search"); pause("indeterminate", 6000); ToolFinished("sw_docs_search", new Dictionary<string, object> { { "query", "cosmetic thread" } }, Result.Text("ok"));
            log("teach: press Done or Cancel in the window (waits up to 60 s)");
            var r = Update(null, null, null, null, null, false, L("Demostración: apretá Listo o Cancelar", "Demo: press Done or Cancel"), 60);
            log("teach answer: " + string.Join(" ", r.Texts).Split('\n')[0]);
            Update(L("Demostración: brida con cubo roscado", "Demo: flange with threaded hub"), 3, 2, L("Paso a detener", "Step to stop"), 30, false, null, 0);
            stopRequested = true; Poke(); pause("stopping (as if Stop was pressed)", 4000);
            TakeStop(); pause("stopped", 4000);
            Update(L("Demostración terminada (abrí el informe)", "Demo finished (open the report)"), 2, 1, L("Modelado", "Modeling"), 10, false, null, 0);
            ToolStarted("sw_sketch"); Thread.Sleep(1500); ToolFinished("sw_sketch", new Dictionary<string, object> { { "plane", "front" } }, Result.Text("ok"));
            ToolStarted("sw_check"); Thread.Sleep(400); ToolFinished("sw_check", null, Result.Fail("Sketch2 is under-defined (2 DOF)"));
            Note(L("[dialog] \"Reconstruir ahora?\" respondido: Sí", "[dialog] \"Rebuild now?\" answered: Yes"));
            Update(null, null, 2, L("Verificación y aprendizaje", "Check and learn"), null, false, null, 0);
            ToolStarted("sw_check"); Thread.Sleep(800); ToolFinished("sw_check", null, Result.Text("OK"));
            ToolStarted("sw_learn"); Thread.Sleep(200); ToolFinished("sw_learn", new Dictionary<string, object> { { "name", "demo-recipe" } }, Result.Text("Saved"));
            Update(null, null, null, null, null, true, null, 0);
            pause("done: press OK to close it; View report opens the task report", 1000);
            log("close the window (x) or press Ctrl+C to end the demo");
            while (form != null && !dismissed) Thread.Sleep(500);
        }

        // ------------------------------------------------------------------ time estimate
        static string EtaText(DateTime now)
        {
            if (task == null) return "";
            var elapsed = now - taskStart;
            if (done) return L("terminado en ", "finished in ") + Dur(elapsed.TotalSeconds);
            double perStep = PerStep();
            if (total <= 0 || step <= 0 || perStep <= 0)
                return L("transcurrido ", "elapsed ") + Clock(elapsed) + (total > 0 && perStep <= 0 ? L(" · calculando…", " · estimating…") : "");
            double inStep = (now - stepStart).TotalSeconds;
            double left = Math.Max(perStep * (total - step + 1) - inStep, perStep * (total - step) + Math.Min(inStep, perStep) * 0.1);
            return L("transcurrido ", "elapsed ") + Clock(elapsed) + L(" · quedan ", " · ") + Dur(left) + L("", " left");
        }

        /// Measured average per step, blended with the agent's estimate. The first steps are often short (reading, setup), so the
        /// estimate keeps weight until half the steps (at least three) have been timed; without an estimate the measure is used alone.
        static double PerStep()
        {
            double hint = etaHint > 0 && total > 0 ? etaHint / total : 0;
            if (stepSeconds.Count == 0) return hint;
            double measured = stepSeconds.Average();
            if (hint <= 0) return measured;
            double w = Math.Min(1.0, stepSeconds.Count / Math.Max(3.0, total / 2.0));
            return w * measured + (1 - w) * hint;
        }

        static string Dur(double s)
        {
            if (s < 60) return L("menos de 1 min", "under 1 min");
            if (s < 3600) return "~" + Math.Round(s / 60) + " min";
            int h = (int)(s / 3600), m = (int)Math.Round((s - h * 3600) / 60);
            return "~" + h + " h" + (m > 0 ? " " + m + " min" : "");
        }

        static string Clock(TimeSpan t)
        {
            return t.TotalHours >= 1 ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                                     : string.Format("{0}:{1:00}", (int)t.TotalMinutes, t.Seconds);
        }

        // ------------------------------------------------------------------ UI thread
        static void Ensure()
        {
            if (form != null) return;
            lock (Lock)
            {
                if (ui != null) return;
                var ready = new ManualResetEvent(false);
                ui = new Thread(() =>
                {
                    try
                    {
                        // Crisp text at any display scale: per-monitor DPI awareness for this thread only (Windows 10 1703+).
                        try { SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { }
                        Application.EnableVisualStyles();
                        var f = new ProgressForm();
                        var h = f.Handle;            // create the handle now so BeginInvoke works before it is shown
                        form = f;
                        ready.Set();
                        Application.Run();
                    }
                    catch (Exception e) { Program.Log("progress window: " + e.Message); ready.Set(); }
                }) { IsBackground = true, Name = "jeannot-progress" };
                ui.SetApartmentState(ApartmentState.STA);
                ui.Start();
                ready.WaitOne(5000);
            }
        }

        static void Poke() { Apply(false); }

        static void Apply(bool wait)
        {
            var f = form;
            if (f == null) return;
            try
            {
                if (wait) f.Invoke(new Action(f.Refresh_));
                else f.BeginInvoke(new Action(f.Refresh_));
            }
            catch (Exception e) { Program.Log("progress window: " + e.Message); }
        }

        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);

        // ------------------------------------------------------------------ taskbar button progress (ITaskbarList3)
        [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList3
        {
            void HrInit();
            void AddTab(IntPtr hwnd);
            void DeleteTab(IntPtr hwnd);
            void ActivateTab(IntPtr hwnd);
            void SetActiveAlt(IntPtr hwnd);
            void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
            void SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
            void SetProgressState(IntPtr hwnd, int flags);
        }
        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090"), ClassInterface(ClassInterfaceType.None)]
        class TaskbarList { }
        const int TBPF_NOPROGRESS = 0, TBPF_INDETERMINATE = 1, TBPF_NORMAL = 2, TBPF_PAUSED = 8;

        // ------------------------------------------------------------------ the window
        sealed class ProgressForm : Form
        {
            // palette (dark, compact)
            static readonly Color CBg = Color.FromArgb(30, 30, 30), CTitle = Color.FromArgb(24, 24, 24), CFg = Color.FromArgb(232, 232, 232),
                CDim = Color.FromArgb(150, 150, 150), CTrack = Color.FromArgb(58, 58, 58), CAccent = Color.FromArgb(59, 130, 246),
                CGreen = Color.FromArgb(34, 197, 94), CAmber = Color.FromArgb(234, 179, 8), CBorder = Color.FromArgb(64, 64, 64),
                CBtn = Color.FromArgb(45, 45, 48), CBtnHover = Color.FromArgb(62, 62, 66), CHover = Color.FromArgb(60, 60, 60),
                CClose = Color.FromArgb(196, 43, 28), CStopText = Color.FromArgb(248, 140, 130), CNote = Color.FromArgb(229, 192, 123);
            // logical sizes (96 dpi pixels): title bar, width range, and extra height the user can add for the history
            const int LTitle = 28, LWMin = 320, LWMax = 900, LExtraMax = 600, LHist = 40;
            int lw = LWMin, extraH;                         // current logical width and extra height (the user resizes them)
            bool layingOut, sizing;                         // our own resize / the user is dragging an edge
            bool alwaysOnTop;                               // user option (right-click menu); off: a normal window

            readonly TextBox tNote;
            readonly Button bStop, bTeach, bDone, bCancel, bOk;
            readonly System.Windows.Forms.Timer timer, anim;
            readonly ContextMenuStrip menu;
            Font fTitle, fTask, fBody, fSmall;
            float s = 1f;                                   // display scale
            Icon appIcon;
            Bitmap logo;                                    // the logo drawn in the title bar (null: the icon is drawn)

            // what OnPaint draws (filled by Refresh_)
            string pTask = "", pStep = "", pPct = "", pInfo = "", pNote = "", pReq = "";
            List<TaskLog.Ev> pHist = new List<TaskLog.Ev>();
            int histScroll, histContentH;   // history scrolled with the mouse wheel (px from the newest), and its full height
            readonly ToolTip tipText;                       // full text of a line cut with "…"
            int tipZone = -1;
            double pFrac; bool pMarquee, pTeach, pFinished; Color pDot, pBar;
            float marquee;
            // window state
            Rectangle rMenu, rMin, rClose, rLink;
            int hover;                                      // 1 minimize, 2 close, 3 feedback link, 4 menu
            bool selfMin, autoMinimized, everShown, teachSeen;
            DateTime autoMinKey = DateTime.MinValue;
            ITaskbarList3 taskbar;
            int tbState = -1; long tbValue = -1;
            static readonly int TaskbarButtonCreated = RegisterWindowMessage("TaskbarButtonCreated");

            public ProgressForm()
            {
                Text = "Jeannot";
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = true;
                MaximizeBox = false; MinimizeBox = true;
                BackColor = CBg; ForeColor = CFg;
                DoubleBuffered = true;
                SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
                appIcon = MakeIcon();
                logo = LoadLogo();
                Icon = appIcon;

                tNote = new TextBox { Visible = false, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(37, 37, 38), ForeColor = CFg };
                tNote.TextChanged += (o, e) => { if (tNote.Text.Length > 0) lock (Lock) teachReact = DateTime.UtcNow; };
                bStop = MakeButton(L("Detener", "Stop"), CBtn, CStopText);
                bTeach = MakeButton(L("Enseñar", "Teach"), CBtn, CFg);
                bDone = MakeButton(L("Listo", "Done"), CAccent, Color.White); bDone.Visible = false;
                bCancel = MakeButton("", CBtn, CFg); bCancel.Visible = false;
                bOk = MakeButton(L("Aceptar", "OK"), CAccent, Color.White); bOk.Visible = false;
                Controls.AddRange(new Control[] { tNote, bStop, bTeach, bDone, bCancel, bOk });

                var tip = new ToolTip { ShowAlways = true };     // ShowAlways: the window is never the active one
                tipText = new ToolTip { ShowAlways = true, InitialDelay = 300, AutoPopDelay = 30000 };
                tip.SetToolTip(bStop, L("Termina el paso en curso y frena antes del siguiente. No corta una operación de SOLIDWORKS a la mitad.",
                                        "Finishes the current step and stops before the next one. Never cuts a SOLIDWORKS operation in half."));
                tip.SetToolTip(bTeach, L("Mostrale al agente cómo se hace algo: lo hacés a mano en SOLIDWORKS y él lee lo que quedó registrado.",
                                         "Show the agent how to do something: do it by hand in SOLIDWORKS and it reads what was recorded."));

                menu = new ContextMenuStrip();
                menu.Items.Add(L("Enseñarle una acción al agente", "Teach the agent an action"), null, (o, e) => StartUserTeach());
                menu.Items.Add(L("Ver informe de la tarea", "Open the task report"), null, (o, e) => OpenReport());
                menu.Items.Add(L("Opinar sobre Jeannot", "Feedback on Jeannot"), null, (o, e) => OpenFeedback());
                menu.Items.Add(L("Mostrar u ocultar el historial", "Show or hide the history"), null, (o, e) => ToggleHistory());
                var onTop = new ToolStripMenuItem(L("Siempre visible", "Always on top")) { CheckOnClick = true };
                onTop.Click += (o, e) => { alwaysOnTop = onTop.Checked; ApplyTopmost(); SavePosition(); };
                menu.Opening += (o, e) => onTop.Checked = alwaysOnTop;
                menu.Items.Add(onTop);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(L("Minimizar", "Minimize"), null, (o, e) => MinimizeByUser());
                menu.Items.Add(L("Ocultar hasta la próxima tarea", "Hide until the next task"), null, (o, e) => CloseByUser());
                ContextMenuStrip = menu;
                bStop.ContextMenuStrip = menu; bTeach.ContextMenuStrip = menu; bOk.ContextMenuStrip = menu;   // right click works on the whole window

                bStop.Click += (o, e) => { stopRequested = true; Refresh_(); };
                bTeach.Click += (o, e) => StartUserTeach();
                bDone.Click += (o, e) => FinishTeach("done");
                bCancel.Click += (o, e) => FinishTeach("cancel");
                bOk.Click += (o, e) => CloseByUser();
                FormClosing += (o, e) => { if (e.CloseReason != CloseReason.UserClosing) return; e.Cancel = true; CloseByUser(); };
                timer = new System.Windows.Forms.Timer { Interval = 1000 };
                timer.Tick += (o, e) => Refresh_();
                timer.Start();
                anim = new System.Windows.Forms.Timer { Interval = 40 };
                anim.Tick += (o, e) => { marquee = (marquee + 0.012f) % 1.4f; Invalidate(BarRect()); };
                Rescale(96);
            }

            Button MakeButton(string text, Color back, Color fore)
            {
                var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore, UseVisualStyleBackColor = false, TabStop = false, Cursor = Cursors.Hand };
                b.FlatAppearance.BorderColor = CBorder; b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.MouseOverBackColor = back == CAccent ? Color.FromArgb(37, 99, 235) : CBtnHover;
                b.FlatAppearance.MouseDownBackColor = CHover;
                return b;
            }

            /// The logo embedded in the exe (assets/jeannot.ico, every size: Windows picks the one for the taskbar and the DPI);
            /// a drawn "J" if it cannot be read.
            static Icon MakeIcon()
            {
                try
                {
                    using (var st = typeof(ProgressForm).Assembly.GetManifestResourceStream("jeannot.ico"))
                        if (st != null) return new Icon(st);
                }
                catch (Exception e) { Program.Log("logo icon: " + e.Message); }
                return DrawnIcon();
            }

            static Bitmap LoadLogo()
            {
                try
                {
                    using (var st = typeof(ProgressForm).Assembly.GetManifestResourceStream("jeannot-64.png"))
                        if (st != null) using (var b = new Bitmap(st)) return new Bitmap(b);    // a copy: the stream closes
                }
                catch (Exception e) { Program.Log("logo image: " + e.Message); }
                return null;
            }

            static Icon DrawnIcon()
            {
                using (var bmp = new Bitmap(64, 64))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        using (var path = Rounded(new RectangleF(2, 2, 60, 60), 14)) using (var br = new SolidBrush(CAccent)) g.FillPath(br, path);
                        using (var f = new Font("Segoe UI", 34f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString("J", f, Brushes.White, new RectangleF(0, 2, 64, 62), sf);
                    }
                    return Icon.FromHandle(bmp.GetHicon());
                }
            }

            static GraphicsPath Rounded(RectangleF r, float rad)
            {
                var p = new GraphicsPath(); float d = rad * 2;
                p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure(); return p;
            }

            int S(float v) { return (int)Math.Round(v * s); }

            void Rescale(int dpi)
            {
                s = dpi / 96f;
                if (fTitle != null) { fTitle.Dispose(); fTask.Dispose(); fBody.Dispose(); fSmall.Dispose(); }
                fTitle = new Font("Segoe UI", 12f * s, GraphicsUnit.Pixel);
                fTask = new Font("Segoe UI Semibold", 14.5f * s, GraphicsUnit.Pixel);
                fBody = new Font("Segoe UI", 12.5f * s, GraphicsUnit.Pixel);
                fSmall = new Font("Segoe UI", 11.5f * s, GraphicsUnit.Pixel);
                foreach (var b in new[] { bStop, bTeach, bDone, bCancel, bOk }) b.Font = fBody;
                tNote.Font = fBody;
                LayoutControls();
            }

            int BaseH { get { return pTeach ? 182 : 166; } }

            void LayoutControls()
            {
                int h = BaseH + extraH;
                var size = new Size(S(lw), S(h));
                bool iconic = IsHandleCreated && IsIconic(Handle);
                bool off = !sizing && (Math.Abs(Width - size.Width) > 2 || Math.Abs(Height - size.Height) > 2);   // rounding of a user drag is not a change
                if (!iconic)                                // never while minimized: its position is then -32000
                {
                    int bottom = Bottom;
                    layingOut = true;
                    try
                    {
                        MinimumSize = new Size(S(LWMin), S(BaseH)); MaximumSize = new Size(S(LWMax), S(BaseH + LExtraMax));
                        if (off) Size = size;               // borderless: the client area is the whole window
                    }
                    finally { layingOut = false; }
                    if (off && Visible) Top = bottom - Height;     // grow upwards: the bottom edge stays where it was
                }
                int by = S(h - 34);
                bStop.SetBounds(S(12), by, S(86), S(26)); bTeach.SetBounds(S(104), by, S(86), S(26));
                bDone.SetBounds(S(12), by, S(86), S(26)); bCancel.SetBounds(S(104), by, S(110), S(26)); bOk.SetBounds(S(12), by, S(86), S(26));
                tNote.SetBounds(S(12), S(114), S(lw - 24), S(24));
                rMenu = new Rectangle(S(lw - 96), 0, S(32), S(LTitle)); rMin = new Rectangle(S(lw - 64), 0, S(32), S(LTitle)); rClose = new Rectangle(S(lw - 32), 0, S(32), S(LTitle));
                rLink = new Rectangle(S(lw - 112), by, S(100), S(26));
                Invalidate();
            }

            Rectangle BarRect() { return new Rectangle(S(12), S(84), S(lw - 24), S(4)); }
            Rectangle TaskRect() { return new Rectangle(S(26), S(34), S(lw - 38), S(24)); }
            Rectangle StepRect() { return new Rectangle(S(12), S(60), S(lw - 24 - (pPct.Length > 0 ? 44 : 0)), S(20)); }
            Rectangle InfoRect() { return new Rectangle(S(12), S(94), S(lw - 24), S(18)); }
            Rectangle NoteRect() { return new Rectangle(S(12), S(110), S(lw - 24), S(18)); }
            Rectangle HistRect() { int top = S(BaseH - 34); return new Rectangle(S(12), top, S(lw - 24), S(extraH) - S(8)); }

            /// The user dragged an edge: keep the new size (logical units) for the layout and the next sessions.
            void TakeUserSize()
            {
                if (layingOut || !IsHandleCreated || IsIconic(Handle)) return;
                lw = Math.Max(LWMin, Math.Min(LWMax, (int)Math.Round(ClientSize.Width / s)));
                extraH = Math.Max(0, Math.Min(LExtraMax, (int)Math.Round(ClientSize.Height / s) - BaseH));
                if (extraH < LHist / 2) extraH = 0;     // too small to show anything: snap shut
            }

            void ToggleHistory()
            {
                extraH = extraH > 0 ? 0 : 180;
                LayoutControls(); EnsureOnScreen(); SavePosition();
            }

            // -------------------------------------------------------------- window styles and messages
            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    var p = base.CreateParams;
                    p.Style |= 0x00020000 /*WS_MINIMIZEBOX*/ | 0x00080000 /*WS_SYSMENU*/;    // taskbar click minimizes / restores
                    p.ExStyle |= 0x00040000 /*WS_EX_APPWINDOW*/;
                    p.ExStyle &= ~0x00000080 /*WS_EX_TOOLWINDOW*/;
                    return p;
                }
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                try { int round = 2; DwmSetWindowAttribute(Handle, 33 /*DWMWA_WINDOW_CORNER_PREFERENCE*/, ref round, 4); } catch { }
                try { int dark = 1; DwmSetWindowAttribute(Handle, 20 /*DWMWA_USE_IMMERSIVE_DARK_MODE*/, ref dark, 4); } catch { }
                try { int dpi = (int)GetDpiForWindow(Handle); if (dpi > 0 && dpi != 96) Rescale(dpi); } catch { }
            }

            protected override void WndProc(ref Message m)
            {
                const int WM_NCHITTEST = 0x84, WM_MOUSEACTIVATE = 0x21, WM_SIZE = 0x05, WM_DPICHANGED = 0x02E0, WM_EXITSIZEMOVE = 0x232;
                if (m.Msg == WM_MOUSEACTIVATE && teaching) lock (Lock) teachReact = DateTime.UtcNow;
                if (m.Msg == WM_MOUSEACTIVATE && !teaching)
                {
                    // MA_NOACTIVATE: clicks never steal the focus, but a click brings the window in front of the others
                    SetWindowPos(Handle, IntPtr.Zero /*HWND_TOP*/, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 /*NOSIZE|NOMOVE|NOACTIVATE*/);
                    m.Result = new IntPtr(3); return;
                }
                if (m.Msg == 0xA5 /*WM_NCRBUTTONUP*/ && m.WParam.ToInt32() == 2 /*HTCAPTION*/)
                {
                    menu.Show(Cursor.Position); return;       // the title bar shows the same menu, not the system one
                }
                if (m.Msg == 0x231 /*WM_ENTERSIZEMOVE*/) sizing = true;
                if (m.Msg == 0x020A /*WM_MOUSEWHEEL*/ && extraH > 0)
                {
                    // the wheel over the history scrolls back to older steps (Windows sends it to the window under the cursor)
                    long lp = m.LParam.ToInt64();
                    var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                    if (HistRect().Contains(p))
                    {
                        int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                        ScrollHistory(-delta * S(45) / 120);
                        m.Result = IntPtr.Zero; return;
                    }
                }
                if (m.Msg == TaskbarButtonCreated && TaskbarButtonCreated != 0)
                {
                    try { var t = (ITaskbarList3)new TaskbarList(); t.HrInit(); taskbar = t; tbState = -1; tbValue = -1; } catch (Exception e) { Program.Log("taskbar progress: " + e.Message); }
                }
                if (m.Msg == WM_DPICHANGED)
                {
                    Rescale(m.WParam.ToInt32() & 0xFFFF);
                    var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                    Location = new Point(r.Left, r.Top);
                    m.Result = IntPtr.Zero; return;
                }
                base.WndProc(ref m);
                if (m.Msg == WM_NCHITTEST && m.Result.ToInt32() == 1 /*HTCLIENT*/)
                {
                    var p = PointToClient(new Point((short)(m.LParam.ToInt64() & 0xFFFF), (short)((m.LParam.ToInt64() >> 16) & 0xFFFF)));
                    // the edges stay client area: the window resizes itself there (OnMouseDown/Move/Up), see DragEdge
                    if (Edge(p) == 0 && p.Y < S(LTitle) && !rMenu.Contains(p) && !rMin.Contains(p) && !rClose.Contains(p)) m.Result = new IntPtr(2);   // HTCAPTION: drag by the title bar
                }
                if (m.Msg == WM_SIZE)
                {
                    int kind = m.WParam.ToInt32();
                    if (kind == 1 /*SIZE_MINIMIZED*/ && !selfMin) autoMinimized = false;        // the user minimized it (taskbar or _)
                    if (kind == 0 /*SIZE_RESTORED*/) { autoMinimized = false; TakeUserSize(); LayoutControls(); EnsureOnScreen(); KeepOnTop(); }
                }
                if (m.Msg == WM_EXITSIZEMOVE) { sizing = false; TakeUserSize(); LayoutControls(); SavePosition(); }
            }

            /// HTLEFT..HTBOTTOMRIGHT when the point is on a border (6 px), else 0.
            int Edge(Point p)
            {
                int b = S(6), w = ClientSize.Width, h = ClientSize.Height;
                bool l = p.X < b, r = p.X >= w - b, t = p.Y < b, d = p.Y >= h - b;
                if (t && l) return 13; if (t && r) return 14; if (d && l) return 16; if (d && r) return 17;
                if (l) return 10; if (r) return 11; if (t) return 12; if (d) return 15;
                return 0;
            }

            /// Applies the user's "always on top" choice at once (both ways).
            void ApplyTopmost()
            {
                if (!IsHandleCreated) return;
                SetWindowPos(Handle, new IntPtr(alwaysOnTop ? -1 : -2) /*HWND_TOPMOST / HWND_NOTOPMOST*/, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
            }

            void KeepOnTop()
            {
                if (!alwaysOnTop || !IsHandleCreated || !Visible || IsIconic(Handle)) return;
                SetWindowPos(Handle, new IntPtr(-1) /*HWND_TOPMOST*/, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200 /*NOSIZE|NOMOVE|NOACTIVATE|NOOWNERZORDER*/);
            }

            // -------------------------------------------------------------- user actions
            void MinimizeByUser() { selfMin = true; autoMinimized = false; ShowWindow(Handle, 7 /*SW_SHOWMINNOACTIVE*/); selfMin = false; }

            void CloseByUser()
            {
                lock (Lock) { dismissed = true; if (teaching && !teachAsked) teaching = false; }
                if (teachAsked) FinishTeach("cancel");
                Hide();
            }

            // -------------------------------------------------------------- resizing by the edges, done by the window itself
            // (Windows' own sizing loop never started on this borderless window in real use)
            int dragEdge;                                   // HTLEFT..HTBOTTOMRIGHT while the user drags an edge, else 0
            Rectangle dragStart; Point dragMouse;

            static Cursor EdgeCursor(int edge)
            {
                switch (edge)
                {
                    case 10: case 11: return Cursors.SizeWE;
                    case 12: case 15: return Cursors.SizeNS;
                    case 13: case 17: return Cursors.SizeNWSE;
                    case 14: case 16: return Cursors.SizeNESW;
                }
                return null;
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                int edge = e.Button == MouseButtons.Left ? Edge(e.Location) : 0;
                if (edge == 0) return;
                dragEdge = edge; dragStart = Bounds; dragMouse = Cursor.Position; sizing = true; Capture = true;
            }

            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                if (dragEdge == 0) return;                  // capture lost mid-drag (another window took it): keep what was reached
                dragEdge = 0; sizing = false; TakeUserSize(); LayoutControls(); SavePosition();
            }

            void DragEdge()
            {
                var m = Cursor.Position; int dx = m.X - dragMouse.X, dy = m.Y - dragMouse.Y;
                int minW = S(LWMin), maxW = S(LWMax), minH = S(BaseH), maxH = S(BaseH + LExtraMax);
                int x = dragStart.X, y = dragStart.Y, w = dragStart.Width, h = dragStart.Height;
                bool left = dragEdge == 10 || dragEdge == 13 || dragEdge == 16, right = dragEdge == 11 || dragEdge == 14 || dragEdge == 17;
                bool top = dragEdge == 12 || dragEdge == 13 || dragEdge == 14, bottom = dragEdge == 15 || dragEdge == 16 || dragEdge == 17;
                if (left) w = Math.Max(minW, Math.Min(maxW, dragStart.Width - dx));
                if (right) w = Math.Max(minW, Math.Min(maxW, dragStart.Width + dx));
                if (top) h = Math.Max(minH, Math.Min(maxH, dragStart.Height - dy));
                if (bottom) h = Math.Max(minH, Math.Min(maxH, dragStart.Height + dy));
                if (left) x = dragStart.Right - w;          // the opposite edge stays where it was
                if (top) y = dragStart.Bottom - h;
                SetBounds(x, y, w, h);
                TakeUserSize(); LayoutControls();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (dragEdge != 0) { DragEdge(); return; }
                base.OnMouseMove(e);
                int h = rMenu.Contains(e.Location) ? 4 : rMin.Contains(e.Location) ? 1 : rClose.Contains(e.Location) ? 2 : (!pTeach && rLink.Contains(e.Location)) ? 3 : 0;
                var ec = EdgeCursor(Edge(e.Location));
                Cursor = ec ?? (h == 3 ? Cursors.Hand : Cursors.Default);
                if (h != hover) { hover = h; Invalidate(); }
                ShowFullText(e.Location);
            }

            /// Tooltip with the whole line when the mouse is on a line drawn cut with "…".
            void ShowFullText(Point p)
            {
                int zone = -1; string full = null; Font f = null; Rectangle r = Rectangle.Empty;
                if (TaskRect().Contains(p)) { zone = 0; full = pTask; f = fTask; r = TaskRect(); }
                else if (!pTeach && StepRect().Contains(p)) { zone = 1; full = pStep; f = fBody; r = StepRect(); }
                else if (InfoRect().Contains(p)) { zone = 2; full = pInfo; f = fSmall; r = InfoRect(); }
                else if (!pTeach && NoteRect().Contains(p)) { zone = 3; full = pNote; f = fSmall; r = NoteRect(); }
                bool cut = full != null && TextRenderer.MeasureText(full, f, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width > r.Width;
                if (!cut) zone = -1;
                if (zone == tipZone) return;
                tipZone = zone;
                if (zone < 0) tipText.Hide(this);
                else tipText.Show(full, this, p.X + S(12), r.Bottom + S(2), 30000);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                if (tipZone >= 0) { tipZone = -1; tipText.Hide(this); }
                if (hover != 0) { hover = 0; Invalidate(); }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (dragEdge != 0)
                {
                    DragEdge(); dragEdge = 0; Capture = false; sizing = false;
                    TakeUserSize(); LayoutControls(); SavePosition();
                    return;
                }
                if (e.Button != MouseButtons.Left) return;
                if (rMenu.Contains(e.Location)) menu.Show(this, new Point(rMenu.Left, rMenu.Bottom));
                else if (rMin.Contains(e.Location)) MinimizeByUser();
                else if (rClose.Contains(e.Location)) CloseByUser();
                else if (!pTeach && rLink.Contains(e.Location)) { if (pFinished) OpenReport(); else OpenFeedback(); }
            }

            public void Shutdown()
            {
                try { if (taskbar != null) taskbar.SetProgressState(Handle, TBPF_NOPROGRESS); } catch { }
                Application.ExitThread();
            }

            static void OpenFeedback()
            {
                try { Process.Start(new ProcessStartInfo(FeedbackUrl) { UseShellExecute = true }); }
                catch (Exception e) { Program.Log("feedback link: " + e.Message); }
            }

            void StartUserTeach()
            {
                string err = null;
                lock (Lock)
                {
                    if (teaching) return;
                    var mark = Model.Journal(0, true, false, false, null);
                    if (mark.IsError) err = string.Join(" ", mark.Texts);
                    else
                    {
                        teaching = true; teachAsked = false; dismissed = false; teachNote = null;
                        teachRequest = L("Mostrame cómo: hacelo a mano en SOLIDWORKS, escribí en una línea qué hiciste y apretá Listo.",
                                         "Show me how: do it by hand in SOLIDWORKS, describe it in one line and press Done.");
                    }
                }
                if (err != null) { Note(err); return; }
                tNote.Text = "";
                Refresh_(true);
            }

            void FinishTeach(string answer)
            {
                lock (Lock)
                {
                    if (!teaching) return;
                    teachNote = tNote.Text;
                    if (teachAsked) { teachAnswer = answer; TeachEvent.Set(); }
                    else
                    {
                        teaching = false;
                        if (answer == "done")
                        {
                            var rec = Model.Journal(80, false, true, false, null);
                            pendingTeach = "[teach] The user demonstrated an action by hand in SOLIDWORKS (Teach button)." + NoteLine(teachNote) +
                                "\nRecorded:\n" + string.Join("\n", rec.Texts) +
                                "\nReproduce it through the API, verify it, and save it with sw_learn; tell the user what you learned.";
                            note = L("Demostración guardada: el agente la recibe en su próxima acción. Si está esperando, escribile en el chat.",
                                     "Demonstration saved: the agent gets it with its next action. If it is idle, write to it in the chat.");
                            lastActivity = DateTime.UtcNow;
                            TaskLog.Event("teach", L("Demostración ofrecida por el usuario", "Demonstration offered by the user"), teachNote, lastActivity);
                        }
                    }
                }
                Refresh_();
            }

            // -------------------------------------------------------------- state -> window
            /// Recomputes everything from the shared state (called every second and on every change).
            public void Refresh_() { Refresh_(false); }

            void Refresh_(bool force)
            {
                var now = DateTime.UtcNow;
                bool want, teach, asked, stopping, finished, idle, noSteps;
                DateTime key;
                int tState; long tValue;
                lock (Lock)
                {
                    teach = teaching; asked = teachAsked; stopping = stopRequested; finished = done;
                    bool toolLong = tool != null && (now - toolStart).TotalSeconds >= 3;
                    bool shownNote = note != null && (now - lastActivity).TotalSeconds < 10;
                    if (force) dismissed = false;
                    want = IsOn && (teach || force || (!dismissed && (task != null || toolLong || shownNote)));
                    idle = task != null && !done && tool == null && (now - lastActivity).TotalMinutes >= 5;
                    key = done ? doneAt : lastActivity;
                    noSteps = total <= 0;

                    pTeach = teach; pFinished = finished && !teach;
                    if (teach)
                    {
                        pTask = asked ? L("El agente te pide una demostración", "The agent asks for a demonstration") : L("Enseñarle al agente", "Teach the agent");
                        pReq = teachRequest ?? "";
                        pInfo = L("Escribí qué hiciste (opcional):", "What did you do? (optional)");
                        pNote = ""; pStep = ""; pPct = "";
                        pDot = CAmber;
                    }
                    else
                    {
                        pTask = task ?? L("Jeannot · SOLIDWORKS", "Jeannot · SOLIDWORKS");
                        string stepLine = total > 0 && step > 0 ? Math.Min(step, total) + "/" + total + (text != null ? " · " : "") : "";
                        pStep = stepLine + (text ?? "");
                        string doing = tool != null ? tool + " " + (int)(now - toolStart).TotalSeconds + " s · " : "";
                        pInfo = doing + EtaText(now) + (idle ? L(" · en espera", " · idle") : "");
                        pNote = stopping ? L("Se detiene antes de la próxima acción…", "Stopping before the next action…") : (note ?? "");
                        pFrac = total > 0 ? Math.Max(0, Math.Min(1, (finished && !stopped ? total : Math.Max(0, step - 1)) / (double)total)) : (finished && !stopped ? 1 : 0);
                        pMarquee = total <= 0 && !finished;
                        pPct = total > 0 ? (int)Math.Round(pFrac * 100) + " %" : "";
                        bool stoppedByUser = finished && stopped;
                        pDot = stopping || stoppedByUser ? CAmber : finished ? CGreen : idle ? CDim : CAccent;
                        pBar = stopping || stoppedByUser ? CAmber : finished ? CGreen : CAccent;
                    }
                    tState = teach ? TBPF_PAUSED : stopping ? TBPF_PAUSED : (pMarquee && task != null) ? TBPF_INDETERMINATE : task != null ? TBPF_NORMAL : TBPF_NOPROGRESS;
                    tValue = (long)Math.Round(pFrac * 1000);
                }
                pHist = extraH > 0 ? TaskLog.Recent(400) : new List<TaskLog.Ev>();
                Text = pTask.Length > 0 && pTask != "Jeannot · SOLIDWORKS" ? "Jeannot · " + pTask : "Jeannot";
                tNote.Visible = teach;
                bDone.Visible = teach; bCancel.Visible = teach;
                bCancel.Text = asked ? L("No sé hacerlo", "I can't") : L("Cancelar", "Cancel");
                bStop.Visible = !teach && !finished; bTeach.Visible = !teach && !finished; bOk.Visible = !teach && finished;
                bStop.Enabled = !stopping && !finished;
                bStop.Text = stopping ? L("Deteniendo…", "Stopping…") : L("Detener", "Stop");
                if (pMarquee && !teach && Visible) { if (!anim.Enabled) anim.Start(); } else if (anim.Enabled) anim.Stop();
                LayoutControls();

                // visibility: hidden (closed / nothing to show), minimized (user or auto), or shown on top
                if (!want)
                {
                    if (Visible) Hide();
                    autoMinimized = false;
                }
                else
                {
                    if (!Visible)
                    {
                        PlaceWindow();
                        Show();                                     // ShowWithoutActivation: never takes the focus
                        ApplyTopmost();                             // in front once when shown; on top for good only if the user chose it
                        everShown = true;
                    }
                    bool iconic = IsIconic(Handle);
                    bool wantMin = !teach && idle;              // idle 5 min: out of the way, button stays in the taskbar
                    bool teachStarts = teach && !teachSeen;   // bring it back once when a demonstration is requested; then respect the user
                    teachSeen = teach;
                    if (teachStarts && iconic) { RestoreQuietly(); Flash(); }
                    else if (wantMin && !iconic && key != autoMinKey) { autoMinKey = key; selfMin = true; ShowWindow(Handle, 7 /*SW_SHOWMINNOACTIVE*/); selfMin = false; autoMinimized = true; }
                    else if (!wantMin && iconic && autoMinimized) RestoreQuietly();
                    // no KeepOnTop() here: topmost stays set once applied; re-applying it every second put the
                    // window above its own right-click menu and tooltips (both are topmost popups)
                }
                UpdateTaskbar(tState, tValue);
                Invalidate();
            }

            void RestoreQuietly() { ShowWindow(Handle, 4 /*SW_SHOWNOACTIVATE*/); autoMinimized = false; KeepOnTop(); }

            void Flash()
            {
                var fi = new FLASHWINFO { cbSize = (uint)Marshal.SizeOf(typeof(FLASHWINFO)), hwnd = Handle, dwFlags = 0x2 | 0xC /*TRAY|TIMERNOFG*/, uCount = 0, dwTimeout = 0 };
                try { FlashWindowEx(ref fi); } catch { }
            }

            void UpdateTaskbar(int state, long value)
            {
                if (taskbar == null || !IsHandleCreated) return;
                try
                {
                    if (state != tbState) { taskbar.SetProgressState(Handle, state); tbState = state; tbValue = -1; }
                    if ((state == TBPF_NORMAL || state == TBPF_PAUSED) && value != tbValue) { taskbar.SetProgressValue(Handle, (ulong)Math.Max(value, 1), 1000); tbValue = value; }
                }
                catch (Exception e) { Program.Log("taskbar progress: " + e.Message); taskbar = null; }
            }

            // -------------------------------------------------------------- position (remembered between sessions)
            static string PosFile { get { return Path.Combine(Config.DataDir, "progress-window.txt"); } }

            void PlaceWindow()
            {
                if (everShown) return;                      // keep where it was (or where the user put it) during the session
                try
                {
                    if (File.Exists(PosFile))
                    {
                        var parts = File.ReadAllText(PosFile).Split(',');
                        if (parts.Length >= 5) alwaysOnTop = parts[4].Trim() == "1";
                        if (parts.Length >= 4)
                        {
                            lw = Math.Max(LWMin, Math.Min(LWMax, int.Parse(parts[2])));
                            extraH = Math.Max(0, Math.Min(LExtraMax, int.Parse(parts[3])));
                            LayoutControls();
                        }
                        var p = new Point(int.Parse(parts[0]), int.Parse(parts[1]));
                        if (Screen.AllScreens.Any(sc => sc.WorkingArea.Contains(new Rectangle(p, new Size(Math.Min(Width, 40), Math.Min(Height, 40)))))) { Location = p; return; }
                    }
                }
                catch { }
                Screen screen = Screen.PrimaryScreen;
                try { var sw = Process.GetProcessesByName("SLDWORKS").FirstOrDefault(); if (sw != null && sw.MainWindowHandle != IntPtr.Zero) screen = Screen.FromHandle(sw.MainWindowHandle); } catch { }
                var wa = screen.WorkingArea;
                Location = new Point(wa.Right - Width - S(12), wa.Bottom - Height - S(12));
            }

            /// Back to the default corner when the window is not (mostly) inside any screen's working area.
            void EnsureOnScreen()
            {
                if (!IsHandleCreated || IsIconic(Handle)) return;
                var b = Bounds;
                bool ok = Screen.AllScreens.Any(sc => { var i = Rectangle.Intersect(sc.WorkingArea, b); return i.Width >= b.Width / 2 && i.Height >= b.Height / 2; });
                if (ok) return;
                var wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Right - Width - S(12), wa.Bottom - Height - S(12));
            }

            void SavePosition()
            {
                if (IsIconic(Handle)) return;
                try { File.WriteAllText(PosFile, Location.X + "," + Location.Y + "," + lw + "," + extraH + "," + (alwaysOnTop ? 1 : 0)); } catch { }
            }

            // -------------------------------------------------------------- painting
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int w = ClientSize.Width, h = ClientSize.Height;
                const TextFormatFlags one = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;

                // title bar
                using (var b = new SolidBrush(CTitle)) g.FillRectangle(b, 0, 0, w, S(LTitle));
                if (logo != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(logo, new Rectangle(S(8), S(6), S(16), S(16)));
                    g.InterpolationMode = InterpolationMode.Default; g.PixelOffsetMode = PixelOffsetMode.Default;
                }
                else if (appIcon != null) g.DrawIcon(appIcon, new Rectangle(S(10), S(7), S(14), S(14)));
                TextRenderer.DrawText(g, "Jeannot · SOLIDWORKS", fTitle, new Rectangle(S(30), 0, S(lw - 130), S(LTitle)), CDim, one);
                if (hover == 4) using (var b = new SolidBrush(CHover)) g.FillRectangle(b, rMenu);
                using (var b = new SolidBrush(hover == 4 ? CFg : CDim))        // menu button: three dots
                {
                    int cx = rMenu.X + rMenu.Width / 2, cy = rMenu.Y + rMenu.Height / 2, d = Math.Max(2, S(3));
                    for (int i = -1; i <= 1; i++) g.FillEllipse(b, cx + i * S(6) - d / 2, cy - d / 2, d, d);
                }
                if (hover == 1) using (var b = new SolidBrush(CHover)) g.FillRectangle(b, rMin);
                if (hover == 2) using (var b = new SolidBrush(CClose)) g.FillRectangle(b, rClose);
                using (var pen = new Pen(hover == 1 ? CFg : CDim, Math.Max(1f, s)))
                {
                    int cx = rMin.X + rMin.Width / 2, cy = rMin.Y + rMin.Height / 2;
                    g.DrawLine(pen, cx - S(5), cy, cx + S(5), cy);
                }
                using (var pen = new Pen(hover == 2 ? Color.White : CDim, Math.Max(1f, s)))
                {
                    int cx = rClose.X + rClose.Width / 2, cy = rClose.Y + rClose.Height / 2;
                    g.DrawLine(pen, cx - S(4), cy - S(4), cx + S(4), cy + S(4)); g.DrawLine(pen, cx - S(4), cy + S(4), cx + S(4), cy - S(4));
                }

                // status dot + task
                using (var b = new SolidBrush(pDot)) g.FillEllipse(b, S(12), S(42), S(8), S(8));
                TextRenderer.DrawText(g, pTask, fTask, TaskRect(), CFg, one);

                if (pTeach)
                {
                    TextRenderer.DrawText(g, pReq, fBody, new Rectangle(S(12), S(60), S(lw - 24), S(34)), Color.FromArgb(200, 200, 200),
                        TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    TextRenderer.DrawText(g, pInfo, fSmall, new Rectangle(S(12), S(94), S(lw - 24), S(18)), CDim, one);
                }
                else
                {
                    TextRenderer.DrawText(g, pStep, fBody, StepRect(), Color.FromArgb(200, 200, 200), one);
                    if (pPct.Length > 0) TextRenderer.DrawText(g, pPct, fBody, new Rectangle(S(lw - 56), S(60), S(44), S(20)), CFg, one | TextFormatFlags.Right);
                    // progress bar
                    var bar = BarRect();
                    using (var b = new SolidBrush(CTrack)) using (var p = Rounded(bar, bar.Height / 2f)) g.FillPath(b, p);
                    if (pMarquee)
                    {
                        float x0 = bar.X + (marquee - 0.4f) * bar.Width, x1 = x0 + 0.4f * bar.Width;
                        var seg = RectangleF.FromLTRB(Math.Max(bar.X, x0), bar.Y, Math.Min(bar.Right, x1), bar.Bottom);
                        if (seg.Width > 1) using (var b = new SolidBrush(pBar)) using (var p = Rounded(seg, bar.Height / 2f)) g.FillPath(b, p);
                    }
                    else if (pFrac > 0)
                    {
                        var fill = new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, (float)(bar.Width * pFrac)), bar.Height);
                        using (var b = new SolidBrush(pBar)) using (var p = Rounded(fill, bar.Height / 2f)) g.FillPath(b, p);
                    }
                    TextRenderer.DrawText(g, pInfo, fSmall, InfoRect(), CDim, one);
                    if (pNote.Length > 0) TextRenderer.DrawText(g, pNote, fSmall, NoteRect(), CNote, one);
                    TextRenderer.DrawText(g, pFinished ? L("Ver informe ↗", "View report ↗") : L("Opinar ↗", "Feedback ↗"), pFinished ? fBody : fSmall, rLink, hover == 3 ? CFg : (pFinished ? CAccent : CDim),
                        TextFormatFlags.SingleLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
                if (extraH > 0) DrawHistory(g);
                // 1 px border
                using (var pen = new Pen(CBorder)) g.DrawRectangle(pen, 0, 0, w - 1, h - 1);
            }

            /// Newest first: steps, every tool call with its time, notices and errors, each with its whole text (wrapped).
            /// The history, one group per step (newest step first): the step, then what ran during it, indented and dimmer,
            /// in the order it happened. A finished step without Jeannot tools says so: that work was done outside SOLIDWORKS.
            void ScrollHistory(int dy)
            {
                var r = HistRect();
                int v = Math.Max(0, Math.Min(histScroll + dy, Math.Max(0, histContentH - r.Height)));
                if (v != histScroll) { histScroll = v; Invalidate(); }
            }

            void DrawHistory(Graphics g)
            {
                var r = HistRect();
                if (r.Height < S(16)) return;
                using (var pen = new Pen(CBorder)) g.DrawLine(pen, r.Left, r.Top - S(4), r.Right, r.Top - S(4));
                if (pHist.Count == 0) { histScroll = 0; TextRenderer.DrawText(g, L("Sin actividad todavía.", "No activity yet."), fSmall, r, CDim, HistWrap); return; }
                var area = new Rectangle(r.Left, r.Top, r.Width - S(6), r.Height);   // room on the right for the scroll bar
                g.SetClip(r);
                int before = histContentH;
                DrawGroups(g, r.Top - histScroll, area);
                // newer events are added above: while the user reads older ones, keep them where they were
                if (histScroll > 0 && before > 0 && histContentH > before) { histScroll += histContentH - before; Invalidate(); }
                g.ResetClip();
                // clamp (the history may have shrunk) and show where the view is when it does not all fit
                int max = Math.Max(0, histContentH - r.Height);
                if (histScroll > max) { histScroll = max; Invalidate(); }
                if (histContentH > r.Height)
                {
                    int th = Math.Max(S(16), r.Height * r.Height / histContentH);
                    int ty = r.Top + (int)((long)(r.Height - th) * histScroll / Math.Max(1, max));
                    using (var b = new SolidBrush(CBorder)) g.FillRectangle(b, r.Right - S(3), r.Top, S(3), r.Height);
                    using (var b = new SolidBrush(CDim)) g.FillRectangle(b, r.Right - S(3), ty, S(3), th);
                }
            }

            /// Draws every group from y = top (lines outside the area are measured, not drawn) and records the full height.
            void DrawGroups(Graphics g, int top, Rectangle r)
            {

                var groups = new List<List<TaskLog.Ev>>();
                List<TaskLog.Ev> cur = null;
                for (int i = pHist.Count - 1; i >= 0; i--)          // pHist is newest first
                {
                    var e = pHist[i];
                    if (e.Kind == "step" || cur == null) { cur = new List<TaskLog.Ev>(); groups.Add(cur); }
                    cur.Add(e);
                }
                int y = top;
                for (int gi = groups.Count - 1; gi >= 0; gi--)
                {
                    var grp = groups[gi];
                    bool hasStep = grp[0].Kind == "step";
                    bool finishedStep = gi < groups.Count - 1 || pFinished;
                    int tools = grp.Count(e => e.Kind == "tool");
                    string head = hasStep
                        ? L("Paso ", "Step ") + grp[0].Step + (string.IsNullOrEmpty(grp[0].Name) ? "" : ": " + grp[0].Name)
                        : L("Antes del primer paso", "Before the first step");
                    string tail = hasStep && finishedStep && tools == 0 ? L(" · fuera de SOLIDWORKS", " · outside SOLIDWORKS") : "";
                    if (!HistLine(g, r, ref y, 0, grp[0].T, head, tail, hasStep ? CFg : CDim)) return;
                    for (int i = hasStep ? 1 : 0; i < grp.Count; i++)
                    {
                        var e = grp[i]; string t; Color c;
                        switch (e.Kind)
                        {
                            case "tool": t = e.Name + (string.IsNullOrEmpty(e.Detail) ? "" : " · " + e.Detail) + " · " + Secs(e.Secs); c = e.Err ? CStopText : CDim; break;
                            case "stop": t = e.Name; c = CAmber; break;
                            case "learn": t = L("Receta aprendida: ", "Recipe learned: ") + e.Name; c = CGreen; break;
                            default: t = e.Name + (string.IsNullOrEmpty(e.Detail) ? "" : " · " + e.Detail); c = CNote; break;
                        }
                        if (!HistLine(g, r, ref y, S(12), e.T, t, "", c)) return;
                    }
                    y += S(3);                                      // a little air between steps
                }
                histContentH = y - top;
            }

            const TextFormatFlags HistWrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;

            /// One history line: the time, then the text (wrapped) with an optional dim tail; out of view it is only measured.
            bool HistLine(Graphics g, Rectangle r, ref int y, int indent, DateTime t, string text, string tail, Color c)
            {
                int tw = S(52), x = r.Left + tw + indent, w = r.Width - tw - indent;
                var size = TextRenderer.MeasureText(g, text + tail, fSmall, new Size(w, int.MaxValue), HistWrap);
                if (y + size.Height < r.Top || y > r.Bottom) { y += size.Height + S(2); return true; }   // out of view: only measured
                TextRenderer.DrawText(g, t.ToLocalTime().ToString("HH:mm:ss"), fSmall, new Rectangle(r.Left, y, tw, S(15)), CDim, TextFormatFlags.NoPrefix);
                var box = new Rectangle(x, y, w, size.Height);
                if (tail.Length == 0) TextRenderer.DrawText(g, text, fSmall, box, c, HistWrap | TextFormatFlags.EndEllipsis);
                else
                {
                    var one = TextRenderer.MeasureText(g, text + tail, fSmall, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix);
                    if (one.Width <= w)                             // fits on one line: the tail in grey after the text
                    {
                        int tx = TextRenderer.MeasureText(g, text, fSmall, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;
                        TextRenderer.DrawText(g, text, fSmall, new Point(x, y), c, TextFormatFlags.NoPrefix);
                        TextRenderer.DrawText(g, tail, fSmall, new Point(x + tx + S(4), y), CDim, TextFormatFlags.NoPrefix);
                    }
                    else TextRenderer.DrawText(g, text + tail, fSmall, box, c, HistWrap | TextFormatFlags.EndEllipsis);
                }
                y += size.Height + S(2);
                return true;
            }

            static string Secs(double v) { return v < 1 ? "<1 s" : v < 60 ? Math.Round(v) + " s" : (int)(v / 60) + " min " + (int)(v % 60) + " s"; }

            [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
            [StructLayout(LayoutKind.Sequential)] struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
            [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
            [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
            [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FLASHWINFO fi);
            [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
            [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        }
    }
}
