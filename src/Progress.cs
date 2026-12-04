// Progress window: a small always-on-top window in the corner of the screen that shows what the agent is doing (task, step,
// progress bar, time left), lets the user stop the agent in an orderly way, teach it an action by hand, and send feedback.
// It runs on its own STA thread; the JSON-RPC loop and the COM calls stay on the main thread. It never takes the focus.
//
// Fed by two sources: the agent (tool sw_progress: task, total, step, text, estimate) and the server itself (every tool
// call, dialog-guard events). The user's buttons only set flags that the next tool call reads: nothing is ever interrupted.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Jeannot
{
    public static class Progress
    {
        /// "on" (default) or "off" (no window, no tray icon; sw_progress is still accepted). Config key "progress".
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
        static bool done, dismissed;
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

        static Thread ui;
        static ProgressForm form;

        static bool IsOn { get { return Mode != "off" && System.Environment.UserInteractive; } }
        static bool Es { get { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es"; } }
        static string L(string es, string en) { return Es ? es : en; }

        // ------------------------------------------------------------------ called by the server
        /// Starts the window thread and the tray icon (server mode only).
        public static void StartTray() { if (IsOn) Ensure(true); }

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
            lock (Lock) { text = L("Detenido por el usuario.", "Stopped by the user."); done = true; doneAt = DateTime.UtcNow; }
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
            if (IsOn) Ensure(false);
            Poke();
        }

        public static void ToolFinished()
        {
            lock (Lock) { tool = null; lastActivity = DateTime.UtcNow; }
            Poke();
        }

        /// One-line event shown under the bar (dialog answered, etc.).
        public static void Note(string s)
        {
            lock (Lock) note = s;
            Poke();
        }

        /// Hide the window while a screenshot is taken.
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
                    task = newTask; total = 0; step = 0; text = null; note = null; etaHint = 0; done = false; dismissed = false;
                    stepSeconds.Clear(); taskStart = now; stepStart = now;
                }
                if (task == null) { task = L("Trabajando en SOLIDWORKS", "Working in SOLIDWORKS"); taskStart = now; stepStart = now; done = false; }
                if (newTotal.HasValue) total = Math.Max(0, newTotal.Value);
                if (eta.HasValue) etaHint = Math.Max(0, eta.Value);
                if (newStep.HasValue && newStep.Value != step)
                {
                    if (step > 0 && newStep.Value > step) stepSeconds.Add((now - stepStart).TotalSeconds / (newStep.Value - step));
                    step = newStep.Value; stepStart = now;
                    if (total > 0 && step > total) total = step;
                }
                if (newText != null) text = newText;
                if (finish) { done = true; doneAt = now; if (total > 0) step = total + 1; if (newText == null) text = L("Tarea terminada.", "Task finished."); }
                lastActivity = now;
            }
            if (IsOn) Ensure(false);
            Poke();
            return Result.Text(finish ? "Progress: done." : "Progress: " + Summary());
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
            Ensure(false);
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
            if (ans == "cancel") return Result.Text("The user cannot do it by hand (pressed \"I don't know how\")." + NoteLine(userNote));
            if (ans != "done") return Result.Text("No answer from the user after " + waitSeconds + " s; nothing recorded. Ask in the chat.");
            var rec = Model.Journal(80, false, true, false, null);
            return Result.Text("The user did it by hand." + NoteLine(userNote) + "\nRecorded since the request:\n" + string.Join("\n", rec.Texts) +
                "\nReproduce it through the API, verify, then save it with sw_learn.");
        }

        static string NoteLine(string n) { return string.IsNullOrWhiteSpace(n) ? "" : "\nUser's note: " + n.Trim(); }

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

        /// Measured average per step, blended with the agent's estimate until three steps have been timed.
        static double PerStep()
        {
            double hint = etaHint > 0 && total > 0 ? etaHint / total : 0;
            if (stepSeconds.Count == 0) return hint;
            double measured = stepSeconds.Average();
            if (hint <= 0) return measured;
            double w = Math.Min(1.0, stepSeconds.Count / 3.0);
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
        static void Ensure(bool tray)
        {
            if (form != null) { if (tray) form.BeginInvoke(new Action(form.AddTray)); return; }
            lock (Lock)
            {
                if (ui != null) return;
                var ready = new ManualResetEvent(false);
                ui = new Thread(() =>
                {
                    try
                    {
                        Application.EnableVisualStyles();
                        var f = new ProgressForm();
                        var h = f.Handle;            // create the handle now so BeginInvoke works before it is shown
                        form = f;
                        if (tray) f.AddTray();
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

        // ------------------------------------------------------------------ the window
        sealed class ProgressForm : Form
        {
            readonly Label lTask, lStep, lEta, lNote;
            readonly ProgressBar bar;
            readonly TextBox tNote;
            readonly Button bStop, bTeach, bDone, bCancel;
            readonly LinkLabel lFeedback;
            readonly System.Windows.Forms.Timer timer;
            NotifyIcon icon;
            bool noActivate = true;

            public ProgressForm()
            {
                Text = "Jeannot";
                FormBorderStyle = FormBorderStyle.FixedToolWindow;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                MaximizeBox = false; MinimizeBox = false;
                ClientSize = new Size(380, 172);
                Font = new Font("Segoe UI", 9f);
                BackColor = SystemColors.Window;

                lTask = new Label { Left = 10, Top = 8, Width = 360, Height = 20, Font = new Font("Segoe UI Semibold", 10f), AutoEllipsis = true };
                lStep = new Label { Left = 10, Top = 30, Width = 360, Height = 34, AutoEllipsis = true };
                tNote = new TextBox { Left = 10, Top = 66, Width = 360, Height = 22, Visible = false };
                bar = new ProgressBar { Left = 10, Top = 68, Width = 360, Height = 14, Minimum = 0, Maximum = 1000 };
                lEta = new Label { Left = 10, Top = 88, Width = 360, Height = 18, ForeColor = SystemColors.GrayText, AutoEllipsis = true };
                lNote = new Label { Left = 10, Top = 106, Width = 360, Height = 18, ForeColor = SystemColors.GrayText, AutoEllipsis = true };
                bStop = new Button { Left = 10, Top = 132, Width = 100, Height = 28, Text = L("Detener", "Stop") };
                bTeach = new Button { Left = 116, Top = 132, Width = 100, Height = 28, Text = L("Enseñar", "Teach") };
                bDone = new Button { Left = 10, Top = 132, Width = 100, Height = 28, Text = L("Listo", "Done"), Visible = false };
                bCancel = new Button { Left = 116, Top = 132, Width = 120, Height = 28, Visible = false };
                lFeedback = new LinkLabel { Left = 240, Top = 138, Width = 130, Height = 18, TextAlign = ContentAlignment.MiddleRight,
                                            Text = L("Opinar sobre Jeannot", "Feedback on Jeannot") };
                Controls.AddRange(new Control[] { lTask, lStep, tNote, bar, lEta, lNote, bStop, bTeach, bDone, bCancel, lFeedback });

                var tip = new ToolTip();
                tip.SetToolTip(bStop, L("Termina el paso en curso y frena antes del siguiente. No corta una operación de SOLIDWORKS a la mitad.",
                                        "Finishes the current step and stops before the next one. Never cuts a SOLIDWORKS operation in half."));
                tip.SetToolTip(bTeach, L("Mostrale al agente cómo se hace algo: lo hacés a mano en SOLIDWORKS y él lee lo que quedó registrado.",
                                         "Show the agent how to do something: do it by hand in SOLIDWORKS and it reads what was recorded."));
                tip.SetToolTip(lFeedback, L("Abre el repositorio para dejar un comentario o una idea.", "Opens the repository to leave a comment or an idea."));

                bStop.Click += (s, e) => { stopRequested = true; Refresh_(); };
                bTeach.Click += (s, e) => StartUserTeach();
                bDone.Click += (s, e) => FinishTeach("done");
                bCancel.Click += (s, e) => FinishTeach("cancel");
                lFeedback.LinkClicked += (s, e) => OpenFeedback();
                FormClosing += (s, e) =>
                {
                    if (e.CloseReason != CloseReason.UserClosing) return;
                    e.Cancel = true;
                    lock (Lock) { dismissed = true; if (teaching && !teachAsked) teaching = false; }
                    if (teachAsked) FinishTeach("cancel");
                    Hide();
                };
                timer = new System.Windows.Forms.Timer { Interval = 1000 };
                timer.Tick += (s, e) => Refresh_();
                timer.Start();
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    var p = base.CreateParams;
                    p.ExStyle |= 0x00000080 /*WS_EX_TOOLWINDOW*/ | 0x00000008 /*WS_EX_TOPMOST*/;
                    if (noActivate) p.ExStyle |= 0x08000000 /*WS_EX_NOACTIVATE*/;
                    return p;
                }
            }

            /// Typing a note needs keyboard focus: drop WS_EX_NOACTIVATE while in teach mode.
            void SetActivatable(bool on)
            {
                if (noActivate == !on) return;
                noActivate = !on;
                long ex = GetWindowLongPtr(Handle, -20).ToInt64();
                ex = on ? ex & ~0x08000000L : ex | 0x08000000L;
                SetWindowLongPtr(Handle, -20, new IntPtr(ex));
            }

            public void AddTray()
            {
                if (icon != null) return;
                var menu = new ContextMenuStrip();
                menu.Items.Add(L("Enseñarle una acción al agente", "Teach the agent an action"), null, (s, e) => StartUserTeach());
                menu.Items.Add(L("Mostrar el progreso", "Show progress"), null, (s, e) => { lock (Lock) { dismissed = false; if (task == null) lastActivity = DateTime.UtcNow; } Refresh_(true); });
                menu.Items.Add(L("Opinar sobre Jeannot", "Feedback on Jeannot"), null, (s, e) => OpenFeedback());
                icon = new NotifyIcon { Icon = SystemIcons.Application, Text = "Jeannot (SOLIDWORKS)", ContextMenuStrip = menu, Visible = true };
                icon.DoubleClick += (s, e) => { lock (Lock) dismissed = false; Refresh_(true); };
            }

            public void Shutdown()
            {
                if (icon != null) { icon.Visible = false; icon.Dispose(); icon = null; }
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
                        }
                    }
                }
                Refresh_();
            }

            /// Recomputes everything from the shared state (called every second and on every change).
            public void Refresh_() { Refresh_(false); }

            void Refresh_(bool force)
            {
                var now = DateTime.UtcNow;
                bool show, teach, asked, stopping, finished;
                lock (Lock)
                {
                    teach = teaching; asked = teachAsked; stopping = stopRequested; finished = done;
                    bool toolLong = tool != null && (now - toolStart).TotalSeconds >= 3;
                    bool taskOn = task != null && (!done || (now - doneAt).TotalSeconds < 6) && (now - lastActivity).TotalMinutes < 3 || tool != null && task != null && !done;
                    bool shownNote = note != null && (now - lastActivity).TotalSeconds < 10;
                    show = IsOn && hidden == 0 && (teach || force || (!dismissed && (taskOn || toolLong || shownNote && task != null)));
                    if (force) dismissed = false;

                    if (teach)
                    {
                        lTask.Text = asked ? L("El agente te pide una demostración", "The agent asks for a demonstration") : L("Enseñarle al agente", "Teach the agent");
                        lStep.Text = teachRequest;
                        lEta.Text = L("Escribí qué hiciste (opcional):", "What did you do? (optional)");
                        lEta.Top = 48; tNote.Top = 68; lNote.Text = L("El agente lee lo que SOLIDWORKS registró desde ahora.", "The agent reads what SOLIDWORKS records from now on.");
                    }
                    else
                    {
                        lTask.Text = task ?? L("Jeannot · SOLIDWORKS", "Jeannot · SOLIDWORKS");
                        string doing = tool != null ? L("Ejecutando ", "Running ") + tool + " (" + (int)(now - toolStart).TotalSeconds + " s)" : null;
                        string stepLine = total > 0 && step > 0 ? L("Paso ", "Step ") + Math.Min(step, total) + L(" de ", " of ") + total + (text != null ? ": " : "") : "";
                        lStep.Text = stepLine + (text ?? "") + (doing != null ? (stepLine.Length + (text ?? "").Length > 0 ? "\n" : "") + doing : "");
                        lEta.Top = 88;
                        lEta.Text = EtaText(now);
                        lNote.Text = stopping ? L("Se detiene antes de la próxima acción…", "Stopping before the next action…") : (note ?? "");
                        if (total > 0) { bar.Style = ProgressBarStyle.Continuous; bar.Value = Math.Max(0, Math.Min(1000, (int)(1000.0 * (finished ? total : Math.Max(0, step - 1)) / total))); }
                        else bar.Style = finished ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
                        if (finished && total <= 0) bar.Value = 1000;
                    }
                }
                tNote.Visible = teach; bar.Visible = !teach;
                bDone.Visible = teach; bCancel.Visible = teach;
                bCancel.Text = asked ? L("No sé hacerlo", "I can't") : L("Cancelar", "Cancel");
                bStop.Visible = !teach; bTeach.Visible = !teach;
                bStop.Enabled = !stopping && !finished;
                bStop.Text = stopping ? L("Deteniendo…", "Stopping…") : L("Detener", "Stop");
                SetActivatable(teach);

                if (show && !Visible)
                {
                    var wa = Screen.PrimaryScreen.WorkingArea;
                    Location = new Point(wa.Right - Width - 12, wa.Bottom - Height - 12);
                    Show();
                }
                else if (!show && Visible) Hide();
            }

            [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
            [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        }
    }
}
