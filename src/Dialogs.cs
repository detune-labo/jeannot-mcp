// Modal dialog guard: while a tool call runs, a background thread watches SOLIDWORKS for modal dialogs that would block the
// call until someone clicks (for example "all documents must be saved"). It answers them by a fixed policy and reports
// what it did in the tool result, so the agent never waits for a human. Win32 only: no COM on the watcher thread.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Jeannot
{
    public sealed class DialogGuard : IDisposable
    {
        /// "auto" (default): answer dialogs; "off": never touch them. Config key "dialogs".
        public static string Mode = "auto";
        /// Seconds a dialog must stay open before it is answered (progress windows and quick popups are left alone).
        public static int GraceSeconds = 3;

        volatile bool saveAllowed;
        /// Set once the documents were checked (the guard starts before that, so a dialog left open cannot block the check).
        public bool SaveAllowed { set { saveAllowed = value; } }
        readonly Thread thread;
        volatile bool stop;
        readonly List<string> report = new List<string>();
        readonly Dictionary<IntPtr, DateTime> seen = new Dictionary<IntPtr, DateTime>();
        readonly HashSet<IntPtr> handled = new HashSet<IntPtr>();

        /// saveAllowed: every open document is saved inside the workspace and none is read-only, so "save all" is safe.
        public DialogGuard(bool saveAllowed)
        {
            this.saveAllowed = saveAllowed;
            if (Mode == "off") return;
            thread = new Thread(Loop) { IsBackground = true, Name = "jeannot-dialogs" };
            thread.Start();
        }

        public void Dispose()
        {
            stop = true;
            if (thread != null) thread.Join(4000);   // an answer in progress waits up to 1.5 s per way of pressing for the dialog to close
        }

        /// Lines to append to the tool result (empty when no dialog appeared).
        public string[] Report { get { lock (report) return report.ToArray(); } }

        void Loop()
        {
            while (!stop)
            {
                try { Scan(); } catch (Exception e) { Program.Log("dialog guard: " + e.Message); }
                for (int i = 0; i < 10 && !stop; i++) Thread.Sleep(100);
            }
        }

        void Scan()
        {
            var pids = new HashSet<uint>(Process.GetProcessesByName("SLDWORKS").Select(p => (uint)p.Id));
            if (pids.Count == 0) return;
            var now = DateTime.UtcNow;
            var current = new HashSet<IntPtr>();
            EnumWindows((h, l) =>
            {
                uint pid; GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains(pid) || !IsWindowVisible(h) || !IsWindowEnabled(h)) return true;
                if (ClassOf(h) != "#32770") return true;                         // standard Windows dialog / message box
                current.Add(h);
                if (!seen.ContainsKey(h)) seen[h] = now;
                return true;
            }, IntPtr.Zero);
            foreach (var h in seen.Keys.ToList()) if (!current.Contains(h)) seen.Remove(h);
            foreach (var h in current)
                if (!handled.Contains(h) && (now - seen[h]).TotalSeconds >= GraceSeconds) Answer(h);
        }

        void Answer(IntPtr dlg)
        {
            var title = TextOf(dlg);
            var texts = new List<string>();
            var buttons = new List<KeyValuePair<IntPtr, string>>();
            bool progress = false;
            EnumChildWindows(dlg, (h, l) =>
            {
                if (!IsWindowVisible(h)) return true;
                var cls = ClassOf(h);
                if (cls == "Button")
                {
                    long style = GetWindowLong(h, -16).ToInt64() & 0xF;   // BS_TYPEMASK: only push buttons
                    if (style == 0 || style == 1) buttons.Add(new KeyValuePair<IntPtr, string>(h, Clean(TextOf(h))));
                }
                else if (cls.StartsWith("msctls_progress")) progress = true;
                else { var t = Clean(TextOf(h)); if (t.Length > 0 && cls != "Button") texts.Add(t); }
                return true;
            }, IntPtr.Zero);
            handled.Add(dlg);
            // Task dialogs (what SOLIDWORKS uses for most messages) draw their text in a DirectUI control: read it via UI Automation.
            if (texts.Count == 0) texts.AddRange(AutomationTexts(dlg));
            var msg = string.Join(" ", texts);
            var line = "[dialog] \"" + title + "\": " + Trunc(msg, 300) + " | buttons [" + string.Join(", ", buttons.Select(b => b.Value)) + "]";
            if (progress) { Add(line + " → left alone (progress window)"); return; }

            // Policy: "save all" only when it is safe; otherwise the answer that cancels; a lone OK is acknowledged.
            KeyValuePair<IntPtr, string> pick = default(KeyValuePair<IntPtr, string>);
            bool saveAll = Regex.IsMatch(msg + " " + title, @"(guardar|save).*(todo|all)|(todo|all).*(guardar|save)", RegexOptions.IgnoreCase)
                        || buttons.Any(b => IsSaveAll(b.Value));
            if (saveAll && saveAllowed)
                pick = buttons.FirstOrDefault(b => IsSaveAll(b.Value));
            if (saveAll && saveAllowed && pick.Key == IntPtr.Zero)
                pick = buttons.FirstOrDefault(b => Regex.IsMatch(b.Value, @"^(s[ií]|yes|aceptar|ok|guardar|save)$", RegexOptions.IgnoreCase));
            if (pick.Key == IntPtr.Zero)
                pick = buttons.FirstOrDefault(b => Regex.IsMatch(b.Value, @"^(cancelar|cancel)$", RegexOptions.IgnoreCase));
            if (pick.Key == IntPtr.Zero && buttons.Count == 1 && Regex.IsMatch(buttons[0].Value, @"^(aceptar|ok|cerrar|close)$", RegexOptions.IgnoreCase))
                pick = buttons[0];

            if (pick.Key != IntPtr.Zero)
            {
                string how = Press(dlg, pick.Key);
                Add(line + (how != null ? " → pressed \"" + pick.Value + "\"" : " → WARNING could not press \"" + pick.Value + "\": the dialog is still open in SOLIDWORKS (ask the user to answer it)")
                    + (saveAll && !saveAllowed ? " (save refused: a document is outside the workspace, read-only or never saved)" : ""));
            }
            else
            {
                PostMessage(dlg, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);
                Add(line + (Closed(dlg) ? " → closed (Esc)" : " → WARNING could not close it: the dialog is still open in SOLIDWORKS (ask the user to answer it)"));
            }
        }

        /// Presses a button of a dialog in another process and checks that the dialog closed. A posted BM_CLICK is lost when
        /// the dialog is not the active window (the user is in another program): UI Automation's Invoke does not need focus.
        /// Returns how it was pressed, or null if the dialog is still open.
        static string Press(IntPtr dlg, IntPtr button)
        {
            try
            {
                object pat;
                var el = System.Windows.Automation.AutomationElement.FromHandle(button);
                if (el.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern, out pat))
                {
                    ((System.Windows.Automation.InvokePattern)pat).Invoke();
                    if (Closed(dlg)) return "automation";
                }
            }
            catch (Exception e) { Program.Log("dialog invoke: " + e.Message); }
            PostMessage(button, 0x00F5 /*BM_CLICK*/, IntPtr.Zero, IntPtr.Zero);   // task-dialog buttons have no control ID: no WM_COMMAND
            if (Closed(dlg)) return "click";
            PostMessage(dlg, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);
            return Closed(dlg) ? "close" : null;
        }

        static bool Closed(IntPtr dlg)
        {
            for (int i = 0; i < 15; i++) { if (!IsWindow(dlg) || !IsWindowVisible(dlg)) return true; Thread.Sleep(100); }
            return false;
        }

        static bool IsSaveAll(string b) { return Regex.IsMatch(b, @"guardar\s+tod|save\s+all", RegexOptions.IgnoreCase); }
        void Add(string s) { lock (report) report.Add(s); Program.Log(s); Progress.Note(s); }
        static string Clean(string s) { return Regex.Replace((s ?? "").Replace("&", ""), @"\s+", " ").Trim(); }
        static string Trunc(string s, int n) { return s.Length <= n ? s : s.Substring(0, n) + "…"; }

        static IEnumerable<string> AutomationTexts(IntPtr dlg)
        {
            var list = new List<string>();
            try
            {
                var el = System.Windows.Automation.AutomationElement.FromHandle(dlg);
                var cond = new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty,
                                                                           System.Windows.Automation.ControlType.Text);
                foreach (System.Windows.Automation.AutomationElement t in el.FindAll(System.Windows.Automation.TreeScope.Descendants, cond))
                {
                    var s = Clean(t.Current.Name);
                    if (s.Length > 0) list.Add(s);
                }
            }
            catch (Exception e) { Program.Log("dialog text: " + e.Message); }
            return list;
        }

        static string ClassOf(IntPtr h) { var sb = new StringBuilder(256); GetClassName(h, sb, sb.Capacity); return sb.ToString(); }

        /// WM_GETTEXT with a timeout: works across processes for child controls, never hangs on a busy window.
        static string TextOf(IntPtr h)
        {
            var buf = new StringBuilder(2048);
            IntPtr r;
            SendMessageTimeout(h, 0x000D /*WM_GETTEXT*/, new IntPtr(buf.Capacity), buf, 0x0002 /*SMTO_ABORTIFHUNG*/, 500, out r);
            return buf.ToString();
        }

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")] static extern IntPtr GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, StringBuilder l, uint flags, uint timeout, out IntPtr result);
    }
}
