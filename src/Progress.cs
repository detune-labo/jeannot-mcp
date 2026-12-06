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
        static int hidden;                           // > 0 while a screenshot is taken
        // user requests
        static volatile bool stopRequested;
        static string pendingTeach;                  // a demonstration the user offered, for the next tool call
        // teach mode
        static bool teaching, teachAsked;            // teachAsked: the agent is waiting in sw_progress teach=…
        static string teachRequest;
        static string teachAnswer;                   // "done" | "cancel"
        static string teachNote;
        static readonly ManualResetEvent TeachEvent = new ManualResetEvent(false);
        static string reportPath;                    // report of the last finished (or stopped) task

        static Thread ui;
        static ProgressForm form;

        static bool IsOn { get { return Mode != "off" && System.Environment.UserInteractive; } }
        static bool Es { get { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es"; } }
        static string L(string es, string en) { return Es ? es : en; }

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

        /// Make the window invisible while a screenshot is taken (it keeps its taskbar button).
        public static IDisposable Hidden()
        {
            lock (Lock) hidden++;
            Apply(true);
            return new Scope(() => { lock (Lock) hidden--; Poke(); });
        }

        sealed class Scope : IDisposable
        {
            Action a; public Scope(Action a) { this.a = a; }
            public void Dispose() { if (a != null) a(); a = null; }
        }

        // ------------------------------------------------------------------ sw_progress
        public static Result Update(string newTask, int? newTotal, int? newStep, string newText, double? eta, bool finish, string teach, int teachWait)
        {
            if (!string.IsNullOrEmpty(teach)) return Teach(teach, teachWait <= 0 ? 600 : teachWait);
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
            return Result.Text(finish ? "Progress: done." + (report != null ? " Report for the user: " + report : "") : "Progress: " + Summary());
        }

        /// Plain-text state (tests and the tool's answer).
        public static string Summary()
        {
            lock (Lock)
                return (task ?? "-") + (total > 0 ? " | step " + Math.Min(step, total) + "/" + total : step > 0 ? " | step " + step : "") +
                       (text != null ? " | " + text : "") + " | " + EtaText(DateTime.UtcNow) + (done ? " | done" : "");
        }

        /// Agent asks the user to demonstrate an action: marks the journal, shows the request and waits for Done / Can't.
        static Result Teach(string request, int waitSeconds)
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
            bool answered = TeachEvent.WaitOne(TimeSpan.FromSeconds(waitSeconds));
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
            if (ans == "cancel") return Result.Text("The user cannot do it by hand (pressed \"I don't know how\")." + NoteLine(userNote));
            if (ans != "done") return Result.Text("No answer from the user after " + waitSeconds + " s; nothing recorded. Ask in the chat.");
            var rec = Model.Journal(80, false, true, false, null);
            return Result.Text("The user did it by hand." + NoteLine(userNote) + "\nRecorded since the request:\n" + string.Join("\n", rec.Texts) +
                "\nReproduce it through the API, verify, then save it with sw_learn.");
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
            const int LW = 320, LTitle = 28;                // logical width and title bar height (96 dpi pixels)

            readonly TextBox tNote;
            readonly Button bStop, bTeach, bDone, bCancel, bOk;
            readonly System.Windows.Forms.Timer timer, anim;
            readonly ContextMenuStrip menu;
            Font fTitle, fTask, fBody, fSmall;
            float s = 1f;                                   // display scale
            Icon appIcon;

            // what OnPaint draws (filled by Refresh_)
            string pTask = "", pStep = "", pPct = "", pInfo = "", pNote = "", pReq = "";
            double pFrac; bool pMarquee, pTeach, pFinished; Color pDot, pBar;
            float marquee;
            // window state
            Rectangle rMin, rClose, rLink;
            int hover;                                      // 1 minimize, 2 close, 3 feedback link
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
                TopMost = true;
                MaximizeBox = false; MinimizeBox = true;
                BackColor = CBg; ForeColor = CFg;
                DoubleBuffered = true;
                SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
                appIcon = MakeIcon();
                Icon = appIcon;

                tNote = new TextBox { Visible = false, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(37, 37, 38), ForeColor = CFg };
                bStop = MakeButton(L("Detener", "Stop"), CBtn, CStopText);
                bTeach = MakeButton(L("Enseñar", "Teach"), CBtn, CFg);
                bDone = MakeButton(L("Listo", "Done"), CAccent, Color.White); bDone.Visible = false;
                bCancel = MakeButton("", CBtn, CFg); bCancel.Visible = false;
                bOk = MakeButton(L("Aceptar", "OK"), CAccent, Color.White); bOk.Visible = false;
                Controls.AddRange(new Control[] { tNote, bStop, bTeach, bDone, bCancel, bOk });

                var tip = new ToolTip();
                tip.SetToolTip(bStop, L("Termina el paso en curso y frena antes del siguiente. No corta una operación de SOLIDWORKS a la mitad.",
                                        "Finishes the current step and stops before the next one. Never cuts a SOLIDWORKS operation in half."));
                tip.SetToolTip(bTeach, L("Mostrale al agente cómo se hace algo: lo hacés a mano en SOLIDWORKS y él lee lo que quedó registrado.",
                                         "Show the agent how to do something: do it by hand in SOLIDWORKS and it reads what was recorded."));

                menu = new ContextMenuStrip();
                menu.Items.Add(L("Enseñarle una acción al agente", "Teach the agent an action"), null, (o, e) => StartUserTeach());
                menu.Items.Add(L("Ver informe de la tarea", "Open the task report"), null, (o, e) => OpenReport());
                menu.Items.Add(L("Opinar sobre Jeannot", "Feedback on Jeannot"), null, (o, e) => OpenFeedback());
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(L("Minimizar", "Minimize"), null, (o, e) => MinimizeByUser());
                menu.Items.Add(L("Ocultar hasta la próxima tarea", "Hide until the next task"), null, (o, e) => CloseByUser());
                ContextMenuStrip = menu;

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

            static Icon MakeIcon()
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

            void LayoutControls()
            {
                int h = pTeach ? 182 : 166;
                var size = new Size(S(LW), S(h));
                bool iconic = IsHandleCreated && IsIconic(Handle);
                if (ClientSize != size && !iconic)          // never while minimized: its position is then -32000
                {
                    int bottom = Bottom;
                    ClientSize = size;
                    if (Visible) Top = bottom - Height;     // grow upwards: the bottom edge stays where it was
                }
                int by = S(h - 34);
                bStop.SetBounds(S(12), by, S(86), S(26)); bTeach.SetBounds(S(104), by, S(86), S(26));
                bDone.SetBounds(S(12), by, S(86), S(26)); bCancel.SetBounds(S(104), by, S(110), S(26)); bOk.SetBounds(S(12), by, S(86), S(26));
                tNote.SetBounds(S(12), S(114), S(LW - 24), S(24));
                rMin = new Rectangle(S(LW - 64), 0, S(32), S(LTitle)); rClose = new Rectangle(S(LW - 32), 0, S(32), S(LTitle));
                rLink = new Rectangle(S(LW - 112), by, S(100), S(26));
                Invalidate();
            }

            Rectangle BarRect() { return new Rectangle(S(12), S(84), S(LW - 24), S(4)); }

            // -------------------------------------------------------------- window styles and messages
            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    var p = base.CreateParams;
                    p.Style |= 0x00020000 /*WS_MINIMIZEBOX*/ | 0x00080000 /*WS_SYSMENU*/;    // taskbar click minimizes / restores
                    p.ExStyle |= 0x00040000 /*WS_EX_APPWINDOW*/ | 0x00000008 /*WS_EX_TOPMOST*/;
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
                if (m.Msg == WM_MOUSEACTIVATE && !teaching) { m.Result = new IntPtr(3); return; }   // MA_NOACTIVATE: clicks never steal the focus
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
                    if (p.Y < S(LTitle) && !rMin.Contains(p) && !rClose.Contains(p)) m.Result = new IntPtr(2);   // HTCAPTION: drag by the title bar
                }
                if (m.Msg == WM_SIZE)
                {
                    int kind = m.WParam.ToInt32();
                    if (kind == 1 /*SIZE_MINIMIZED*/ && !selfMin) autoMinimized = false;        // the user minimized it (taskbar or _)
                    if (kind == 0 /*SIZE_RESTORED*/) { autoMinimized = false; LayoutControls(); EnsureOnScreen(); KeepOnTop(); }
                }
                if (m.Msg == WM_EXITSIZEMOVE) SavePosition();
            }

            void KeepOnTop()
            {
                if (!IsHandleCreated || !Visible || IsIconic(Handle)) return;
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

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int h = rMin.Contains(e.Location) ? 1 : rClose.Contains(e.Location) ? 2 : (!pTeach && rLink.Contains(e.Location)) ? 3 : 0;
                if (h != hover) { hover = h; Cursor = h == 3 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            }

            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover != 0) { hover = 0; Invalidate(); } }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button != MouseButtons.Left) return;
                if (rMin.Contains(e.Location)) MinimizeByUser();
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
                bool want, teach, asked, stopping, finished, idle, invisible, noSteps;
                DateTime key;
                int tState; long tValue;
                lock (Lock)
                {
                    teach = teaching; asked = teachAsked; stopping = stopRequested; finished = done; invisible = hidden > 0;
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
                        everShown = true;
                    }
                    bool iconic = IsIconic(Handle);
                    bool wantMin = !teach && idle;              // idle 5 min: out of the way, button stays in the taskbar
                    bool teachStarts = teach && !teachSeen;   // bring it back once when a demonstration is requested; then respect the user
                    teachSeen = teach;
                    if (teachStarts && iconic) { RestoreQuietly(); Flash(); }
                    else if (wantMin && !iconic && key != autoMinKey) { autoMinKey = key; selfMin = true; ShowWindow(Handle, 7 /*SW_SHOWMINNOACTIVE*/); selfMin = false; autoMinimized = true; }
                    else if (!wantMin && iconic && autoMinimized) RestoreQuietly();
                    KeepOnTop();
                }
                double op = invisible ? 0.0 : 1.0;
                if (Opacity != op) Opacity = op;            // screenshots: invisible but keeps its taskbar button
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
                try { File.WriteAllText(PosFile, Location.X + "," + Location.Y); } catch { }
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
                if (appIcon != null) g.DrawIcon(appIcon, new Rectangle(S(10), S(7), S(14), S(14)));
                TextRenderer.DrawText(g, "Jeannot · SOLIDWORKS", fTitle, new Rectangle(S(30), 0, S(LW - 100), S(LTitle)), CDim, one);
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
                TextRenderer.DrawText(g, pTask, fTask, new Rectangle(S(26), S(34), S(LW - 38), S(24)), CFg, one);

                if (pTeach)
                {
                    TextRenderer.DrawText(g, pReq, fBody, new Rectangle(S(12), S(60), S(LW - 24), S(34)), Color.FromArgb(200, 200, 200),
                        TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    TextRenderer.DrawText(g, pInfo, fSmall, new Rectangle(S(12), S(94), S(LW - 24), S(18)), CDim, one);
                }
                else
                {
                    TextRenderer.DrawText(g, pStep, fBody, new Rectangle(S(12), S(60), S(LW - 24 - (pPct.Length > 0 ? 44 : 0)), S(20)), Color.FromArgb(200, 200, 200), one);
                    if (pPct.Length > 0) TextRenderer.DrawText(g, pPct, fBody, new Rectangle(S(LW - 56), S(60), S(44), S(20)), CFg, one | TextFormatFlags.Right);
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
                    TextRenderer.DrawText(g, pInfo, fSmall, new Rectangle(S(12), S(94), S(LW - 24), S(18)), CDim, one);
                    if (pNote.Length > 0) TextRenderer.DrawText(g, pNote, fSmall, new Rectangle(S(12), S(110), S(LW - 24), S(18)), CNote, one);
                    TextRenderer.DrawText(g, pFinished ? L("Ver informe ↗", "View report ↗") : L("Opinar ↗", "Feedback ↗"), pFinished ? fBody : fSmall, rLink, hover == 3 ? CFg : (pFinished ? CAccent : CDim),
                        TextFormatFlags.SingleLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
                // 1 px border
                using (var pen = new Pen(CBorder)) g.DrawRectangle(pen, 0, 0, w - 1, h - 1);
            }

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
