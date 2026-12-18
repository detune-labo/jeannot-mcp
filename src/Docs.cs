// Documentation index: every CHM of the local SOLIDWORKS installation (API reference, user help, official tutorials)
// plus the repo's knowledge/ (recipes, guides) and the user's learned recipes. Nothing from Dassault is shipped:
// the CHMs are decompiled (hh.exe) and indexed on the user's machine, under %LOCALAPPDATA%\jeannot\docs.
//
// Search is BM25 over a compact inverted index (varint postings), loaded lazily.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Jeannot
{
    public class DocEntry
    {
        public string Path;      // relative to Docs.Root, e.g. "api/sldworksapi/xxx.html"
        public string Title;
        public byte Scope;       // 0 api, 1 ui, 2 tutorial
        public int Length;       // tokens
    }

    public static class Docs
    {
        const int FormatVersion = 3;
        public static readonly string[] Scopes = { "api", "ui", "tutorial", "recipe", "guide" };
        public static string Root { get { return Path.Combine(Config.DataDir, "docs"); } }
        static string IndexFile { get { return Path.Combine(Config.DataDir, "index.bin"); } }

        // ------------------------------------------------------------------ state
        static readonly object Gate = new object();
        static List<DocEntry> docs;
        static Dictionary<string, byte[]> postings;
        static Dictionary<string, int> byPath;
        static double avgLen;
        public static string BuildStatus;       // non-null while indexing in the background
        static int BuildDone, BuildTotal;       // help files decompiled and indexed so far, for sw_status
        static DateTime BuildStarted;

        public static bool Ready { get { return File.Exists(IndexFile); } }

        /// Called when the server starts: builds the index in the background if it is missing.
        static string LockFile { get { return Path.Combine(Config.DataDir, "index.lock"); } }

        /// Another process (jeannot --index, or another server) is already building the index.
        static bool BuildingElsewhere()
        {
            try
            {
                if (!File.Exists(LockFile)) return false;
                int pid;
                if (!int.TryParse(File.ReadAllText(LockFile).Split(' ')[0], out pid) || pid == Process.GetCurrentProcess().Id) return false;
                Process.GetProcessById(pid);
                return true;
            }
            catch { return false; }
        }

        public static void EnsureInBackground()
        {
            if (Ready || Interop.ApiDir == null) return;
            if (BuildingElsewhere()) { BuildStatus = "by another jeannot process"; return; }
            var t = new Thread(() =>
            {
                try { Build(false, s => { BuildStatus = s; Program.Log(s); }); }
                catch (Exception e) { Program.Log("index failed: " + e); BuildStatus = "index failed: " + e.Message; return; }
                BuildStatus = null;
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            BuildStatus = "starting";
            t.Start();
        }

        static string NotReady()
        {
            if (Interop.ApiDir == null) return "SOLIDWORKS installation not found: no documentation to index.";
            return "Documentation index is being built (" + (BuildStatus ?? "?") + "). Retry in a minute; recipes and guides work meanwhile.";
        }

        // ------------------------------------------------------------------ sources
        /// (scope, chm path) for every help file worth indexing. VB6 duplicates and non-English help are skipped.
        static List<KeyValuePair<byte, string>> Sources()
        {
            var list = new List<KeyValuePair<byte, string>>();
            if (Interop.ApiDir != null && Directory.Exists(Interop.ApiDir))
                foreach (var f in Directory.GetFiles(Interop.ApiDir, "*.chm"))
                    if (!Path.GetFileNameWithoutExtension(f).EndsWith("vb6", StringComparison.OrdinalIgnoreCase))
                        list.Add(new KeyValuePair<byte, string>(0, f));
            var lang = Interop.InstallDir == null ? null : Path.Combine(Interop.InstallDir, @"lang\english");
            if (lang != null && Directory.Exists(lang))
                foreach (var f in Directory.GetFiles(lang, "*.chm"))
                {
                    var n = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    if (n == "toolboxapi") continue;    // duplicate of api\toolboxapi.chm
                    bool tut = n.StartsWith("ot") || n.Contains("tutorial") || n.StartsWith("vcw");
                    list.Add(new KeyValuePair<byte, string>((byte)(tut ? 2 : 1), f));
                }
            return list;
        }

        // ------------------------------------------------------------------ build
        public static void Build(bool force, Action<string> log)
        {
            if (Interop.ApiDir == null) { log("SOLIDWORKS installation not found."); return; }
            if (BuildingElsewhere()) { log("Index is already being built by another process (" + LockFile + ")."); return; }
            File.WriteAllText(LockFile, Process.GetCurrentProcess().Id + " " + DateTime.Now.ToString("s"));
            try { BuildLocked(force, log); } finally { try { File.Delete(LockFile); } catch { } }
        }

        static void BuildLocked(bool force, Action<string> log)
        {
            var sources = Sources();
            var all = new List<DocEntry>();
            var post = new Dictionary<string, List<int>>();   // term -> [doc, tf, doc, tf...]
            var toc = new StringBuilder();
            int i = 0;
            BuildTotal = sources.Count; BuildDone = 0; BuildStarted = DateTime.Now;
            foreach (var s in sources)
            {
                i++;
                BuildDone = i - 1;
                string chm = Path.GetFileNameWithoutExtension(s.Value).ToLowerInvariant();
                string rel = Scopes[s.Key] + "/" + chm;
                string dir = Path.Combine(Root, rel.Replace('/', '\\'));
                log(string.Format("[{0}/{1}] {2}", i, sources.Count, rel));
                if (force && Directory.Exists(dir)) Directory.Delete(dir, true);
                if (!Directory.Exists(dir) || !Directory.EnumerateFiles(dir, "*.htm*", SearchOption.AllDirectories).Any())
                    Decompile(s.Value, dir);
                if (!Directory.Exists(dir)) continue;
                int first = all.Count;
                foreach (var f in Directory.EnumerateFiles(dir, "*.htm*", SearchOption.AllDirectories))
                {
                    string raw;
                    try { raw = ReadHtml(f); } catch { continue; }
                    string title;
                    var text = Clean(raw, out title);
                    if (text.Length < 40) continue;
                    var d = new DocEntry { Path = rel + "/" + f.Substring(dir.Length + 1).Replace('\\', '/'), Title = title, Scope = s.Key };
                    int id = all.Count;
                    var tf = new Dictionary<string, int>();
                    int len = 0;
                    foreach (var t in Tokens(title)) { Inc(tf, t, 8); len++; }
                    foreach (var t in Tokens(text)) { Inc(tf, t, 1); len++; }
                    d.Length = len;
                    all.Add(d);
                    foreach (var kv in tf)
                    {
                        List<int> l;
                        if (!post.TryGetValue(kv.Key, out l)) post[kv.Key] = l = new List<int>();
                        l.Add(id); l.Add(Math.Min(kv.Value, 255));
                    }
                }
                // Table of contents (.hhc): "chm<TAB>depth<TAB>name<TAB>doc id or -1"
                var hhc = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.hhc").FirstOrDefault() : null;
                if (hhc != null)
                {
                    var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    for (int k = first; k < all.Count; k++) map[all[k].Path.Substring(rel.Length + 1)] = k;
                    foreach (var e in ParseToc(ReadHtml(hhc)))
                    {
                        int id;
                        string local = e.Item3 == null ? null : e.Item3.Split('#')[0].Replace('\\', '/');
                        if (local == null || !map.TryGetValue(local, out id)) id = -1;
                        toc.Append(rel).Append('\t').Append(e.Item1).Append('\t').Append(e.Item2.Replace('\t', ' ')).Append('\t').Append(id).Append('\n');
                    }
                }
            }
            log("writing index: " + all.Count + " pages, " + post.Count + " terms");
            Write(all, post);
            File.WriteAllText(Path.Combine(Config.DataDir, "toc.tsv"), toc.ToString(), Encoding.UTF8);
            lock (Gate) { docs = null; postings = null; tocCache = null; }
            log("done: " + IndexFile + " (" + new FileInfo(IndexFile).Length / 1048576 + " MB)");
        }

        static void Inc(Dictionary<string, int> d, string k, int n) { int v; d.TryGetValue(k, out v); d[k] = v + n; }

        /// hh.exe cannot handle spaces in paths: work in a temp folder, keep only html and the .hhc.
        static void Decompile(string chm, string dest)
        {
            var tmp = Path.Combine(Path.GetTempPath(), "jeannot_chm_" + Process.GetCurrentProcess().Id);
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);
            var name = "h" + Math.Abs(chm.GetHashCode()) + ".chm";
            File.Copy(chm, Path.Combine(tmp, name));
            Directory.CreateDirectory(Path.Combine(tmp, "out"));
            var psi = new ProcessStartInfo(Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.Windows), "hh.exe"), "-decompile out " + name)
            { WorkingDirectory = tmp, UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(psi)) { if (!p.WaitForExit(600000)) { try { p.Kill(); } catch { } } }
            var outDir = Path.Combine(tmp, "out");
            Directory.CreateDirectory(dest);
            foreach (var f in Directory.EnumerateFiles(outDir, "*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".htm" && ext != ".html" && ext != ".hhc") continue;
                var target = Path.Combine(dest, f.Substring(outDir.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(f, target, true);
            }
            try { Directory.Delete(tmp, true); } catch { }
        }

        static string ReadHtml(string f)
        {
            var bytes = File.ReadAllBytes(f);
            var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 1500)).ToLowerInvariant();
            var enc = head.Contains("utf-8") || (bytes.Length > 2 && bytes[0] == 0xEF && bytes[1] == 0xBB) ? Encoding.UTF8
                    : head.Contains("charset=") ? Encoding.GetEncoding(1252) : Encoding.UTF8;
            return enc.GetString(bytes);
        }

        // ------------------------------------------------------------------ HTML -> text
        static readonly RegexOptions RX = RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled;
        static readonly Regex[] Drop = {
            new Regex(@"<(script|style|head|xml|form)\b.*?</\1>", RX),
            new Regex(@"<div[^>]*class=""?dxpopupbubble.*?</div>", RX),
            new Regex(@"<div[^>]*id=""?Syntax_(VB|VBUsage|CPP2005|CPP|JS)\b.*?</div>", RX),
            new Regex(@"<table[^>]*id=""?pagetoptable.*?</table>", RX),
            new Regex(@"<b>\s*<font[^>]*>NOTE:</font>\s*</b>\s*See <a[^>]*>Differences Between.*?</a>\.?", RX),
            new Regex(@"<span[^>]*class=""?copyCode.*?</span>", RX),
        };
        static readonly Regex Pre = new Regex(@"<pre.*?</pre>", RX);
        static readonly Regex Title = new Regex(@"<title>(.*?)</title>", RX);
        static readonly Regex Heading = new Regex(@"<h([1-4])[^>]*>(.*?)</h\1>", RX);
        static readonly Regex Breaks = new Regex(@"<br\s*/?>|</(p|div|tr|dd|dt|pre|table|ul|ol)>", RX);
        static readonly Regex Li = new Regex(@"<li[^>]*>", RX);
        static readonly Regex Tag = new Regex(@"<[^>]+>", RX);
        static readonly Regex Spaces = new Regex(@"[ \t\r ]+", RegexOptions.Compiled);
        static readonly Regex Noise = new Regex(@"^(SOLIDWORKS API Help|Send comments on this topic\.|Collapse All|Expand All|Copy Code|Language Filter:.*|Visual Basic \(Declaration\)|Visual Basic \(Usage\)|C\+\+/CLI)$", RegexOptions.Compiled);

        public static string Clean(string html, out string title)
        {
            var m = Title.Match(html);
            title = m.Success ? Spaces.Replace(WebUtility.HtmlDecode(Tag.Replace(m.Groups[1].Value, "")), " ").Trim() : "";
            // Source line breaks are just whitespace in HTML, except inside <pre> (code): keep those, join the rest.
            var t = Pre.Replace(html, x => x.Value.Replace("\r", "").Replace("\n", "\u0001"));
            t = t.Replace("\r", " ").Replace("\n", " ");
            foreach (var r in Drop) t = r.Replace(t, " ");
            t = Heading.Replace(t, x => "\n## " + Tag.Replace(x.Groups[2].Value, " ").Trim() + "\n");
            t = Breaks.Replace(t, "\n");
            t = Li.Replace(t, "\n- ");
            t = Tag.Replace(t, "");
            t = WebUtility.HtmlDecode(t).Replace("\ufeff", "").Replace('\u0001', '\n');
            var sb = new StringBuilder();
            string prev = null;
            foreach (var raw in t.Split('\n'))
            {
                var l = Spaces.Replace(raw, " ").TrimEnd();
                var s = l.Trim();
                if (s.Length == 0 || s == "##" || s == "-" || Noise.IsMatch(s)) continue;
                if (s == prev) continue;
                sb.Append(l.StartsWith(" ") && !s.StartsWith("##") ? " " + s : s).Append('\n');
                prev = s;
            }
            return sb.ToString().Trim();
        }

        static IEnumerable<Tuple<int, string, string>> ParseToc(string hhc)
        {
            int depth = 0;
            var rx = new Regex(@"<ul>|</ul>|<object[^>]*text/sitemap[^>]*>(.*?)</object>", RX);
            var pName = new Regex(@"<param\s+name=""Name""\s+value=""([^""]*)""", RX);
            var pLocal = new Regex(@"<param\s+name=""Local""\s+value=""([^""]*)""", RX);
            foreach (Match m in rx.Matches(hhc))
            {
                var v = m.Value.ToLowerInvariant();
                if (v == "<ul>") { depth++; continue; }
                if (v == "</ul>") { depth--; continue; }
                var n = pName.Match(m.Value);
                var l = pLocal.Match(m.Value);
                if (n.Success) yield return Tuple.Create(Math.Max(0, depth - 1), WebUtility.HtmlDecode(n.Groups[1].Value), l.Success ? l.Groups[1].Value : null);
            }
        }

        // ------------------------------------------------------------------ tokens
        static readonly Regex Word = new Regex(@"[A-Za-z0-9_]+", RegexOptions.Compiled);
        static readonly Regex Camel = new Regex(@"[A-Z]?[a-z]+|[A-Z]+(?![a-z])|[0-9]+", RegexOptions.Compiled);
        static readonly HashSet<string> Stop = new HashSet<string>("a an and are as at be by for from has in is it of on or that the this to with you your can not system".Split(' '));

        // Spanish words too common to tell guides and recipes apart (their keywords are given in Spanish as well).
        static readonly HashSet<string> StopEs = new HashSet<string>(
            "de del la las el los lo un una unos unas y o u e en con sin por para que se su sus al es son como mas pero".Split(' '));

        /// Tokens for guides and recipes: accents folded (sección = seccion, caño = cano) so that Spanish words stay whole
        /// (the help index keeps Tokens as it is, so an index built before stays valid), and Spanish stop words dropped.
        public static IEnumerable<string> NoteTokens(string s)
        {
            var d = (s ?? "").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (var c in d) if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(c);
            return Tokens(sb.ToString()).Where(t => !StopEs.Contains(t)).Select(Stem);
        }

        // Light stemming for guides and recipes, both sides: "desplegado" and "desplegar" -> "despleg", "threads" -> "thread",
        // "bending" -> "bend". Longest ending first; the stem keeps at least 4 letters, so short words stay as they are.
        static readonly string[] Endings = { "aciones", "iciones", "amiento", "imiento", "acion", "icion", "mente", "ados", "adas",
            "idos", "idas", "ando", "iendo", "ing", "ado", "ada", "ido", "ida", "ar", "er", "ir", "es", "ed", "s" };
        static string Stem(string w)
        {
            if (w.Length < 6 || char.IsDigit(w[w.Length - 1])) return w;
            foreach (var e in Endings)
                if (w.EndsWith(e, StringComparison.Ordinal) && w.Length - e.Length >= 4) return w.Substring(0, w.Length - e.Length);
            return w;
        }

        public static IEnumerable<string> Tokens(string s)
        {
            foreach (Match m in Word.Matches(s))
            {
                var w = m.Value;
                var low = w.ToLowerInvariant();
                if (low.Length < 2 || low.Length > 60 || Stop.Contains(low)) continue;
                yield return low;
                // IFeatureManager -> feature, manager; swFmBaseFlange -> base, flange; InsertWeldment5 -> insert, weldment
                if (w.Length > 3 && (w.IndexOf('_') >= 0 || Regex.IsMatch(w, "[a-z][A-Z0-9]")))
                    foreach (Match p in Camel.Matches(w))
                    {
                        var q = p.Value.ToLowerInvariant();
                        if (q.Length >= 3 && q != low && !Stop.Contains(q)) yield return q;
                    }
            }
        }

        // ------------------------------------------------------------------ index file
        static void WriteVarint(BinaryWriter w, int v) { uint u = (uint)v; while (u >= 0x80) { w.Write((byte)(u | 0x80)); u >>= 7; } w.Write((byte)u); }
        static int ReadVarint(byte[] b, ref int i) { int r = 0, s = 0; byte x; do { x = b[i++]; r |= (x & 0x7f) << s; s += 7; } while ((x & 0x80) != 0); return r; }

        static void Write(List<DocEntry> all, Dictionary<string, List<int>> post)
        {
            var tmp = IndexFile + ".tmp";
            using (var w = new BinaryWriter(File.Create(tmp), Encoding.UTF8))
            {
                w.Write(FormatVersion);
                w.Write(Interop.InstallDir ?? "");
                w.Write(all.Count);
                foreach (var d in all) { w.Write(d.Path); w.Write(d.Title ?? ""); w.Write(d.Scope); w.Write(d.Length); }
                w.Write(post.Count);
                foreach (var kv in post)
                {
                    w.Write(kv.Key);
                    using (var ms = new MemoryStream())
                    using (var bw = new BinaryWriter(ms))
                    {
                        int prev = 0;
                        for (int k = 0; k < kv.Value.Count; k += 2) { WriteVarint(bw, kv.Value[k] - prev); prev = kv.Value[k]; WriteVarint(bw, kv.Value[k + 1]); }
                        bw.Flush();
                        var bytes = ms.ToArray();
                        w.Write(bytes.Length); w.Write(bytes);
                    }
                }
            }
            if (File.Exists(IndexFile)) File.Delete(IndexFile);
            File.Move(tmp, IndexFile);
        }

        static bool Load()
        {
            lock (Gate)
            {
                if (docs != null) return true;
                if (!Ready) return false;
                using (var r = new BinaryReader(File.OpenRead(IndexFile), Encoding.UTF8))
                {
                    if (r.ReadInt32() != FormatVersion) return false;
                    r.ReadString();
                    int n = r.ReadInt32();
                    var list = new List<DocEntry>(n);
                    long total = 0;
                    for (int i = 0; i < n; i++)
                    {
                        var d = new DocEntry { Path = r.ReadString(), Title = r.ReadString(), Scope = r.ReadByte(), Length = r.ReadInt32() };
                        total += d.Length; list.Add(d);
                    }
                    int t = r.ReadInt32();
                    var p = new Dictionary<string, byte[]>(t);
                    for (int i = 0; i < t; i++) { var k = r.ReadString(); int len = r.ReadInt32(); p[k] = r.ReadBytes(len); }
                    byPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < list.Count; i++) byPath[list[i].Path] = i;
                    avgLen = n == 0 ? 1 : (double)total / n;
                    postings = p; docs = list;
                }
                return true;
            }
        }

        // ------------------------------------------------------------------ knowledge files (repo + learned)
        public class Note { public string Id, Title, Scope, File; public bool User, Overrides; }

        /// Guides and recipes. A recipe the user learned (sw_learn) wins over a shipped one with the same id:
        /// it is newer knowledge from this installation.
        public static List<Note> Notes()
        {
            var l = new List<Note>();
            var ids = new Dictionary<string, Note>(StringComparer.OrdinalIgnoreCase);
            Action<string, string, bool> add = (dir, scope, user) =>
            {
                if (!Directory.Exists(dir)) return;
                foreach (var f in Directory.GetFiles(dir, "*.md").OrderBy(x => x))
                {
                    var id = scope + "/" + Path.GetFileNameWithoutExtension(f);
                    Note prev;
                    if (ids.TryGetValue(id, out prev)) { prev.Overrides = true; continue; }
                    var first = File.ReadLines(f, Encoding.UTF8).FirstOrDefault() ?? "";
                    var n = new Note { Id = id, Title = first.TrimStart('#', ' '), Scope = scope, File = f, User = user };
                    ids[id] = n;
                    l.Add(n);
                }
            };
            add(Path.Combine(Config.KnowledgeDir, "guides"), "guide", false);
            add(Config.UserRecipesDir, "recipe", true);
            add(Path.Combine(Config.KnowledgeDir, "recipes"), "recipe", false);
            return l;
        }

        /// One line for sw_status: the documentation index and the knowledge files.
        public static string StatusLine()
        {
            string idx;
            if (Ready) idx = "ready (built " + File.GetLastWriteTime(IndexFile).ToString("yyyy-MM-dd") + ", " + new FileInfo(IndexFile).Length / 1048576 + " MB)";
            else if (Interop.ApiDir == null) idx = "no SOLIDWORKS help found";
            else
            {
                // A lock left by a process that died (VS Code closed during indexing) must not block the index forever.
                if (BuildStatus == "by another jeannot process" && !BuildingElsewhere()) { BuildStatus = null; EnsureInBackground(); }
                if (BuildTotal > 0 && BuildDone > 0)
                {
                    double secs = (DateTime.Now - BuildStarted).TotalSeconds, left = secs / BuildDone * (BuildTotal - BuildDone);
                    idx = "building " + BuildDone + "/" + BuildTotal + " help files (" + (100 * BuildDone / BuildTotal) + " %), ~" + Math.Max(1, (int)Math.Round(left / 60)) + " min left";
                }
                else idx = BuildStatus == null ? "missing (run jeannot.exe --index)" : "building (" + BuildStatus + ")";
            }
            var notes = Notes();
            int user = notes.Count(x => x.User), shipped = notes.Count(x => !x.User);
            int over = notes.Count(x => x.User && x.Overrides);
            return "docs index: " + idx + " | knowledge: " + shipped + " shipped guides/recipes, " + user + " learned recipe(s)" + (over > 0 ? " (" + over + " replace a shipped one)" : "");
        }

        // ------------------------------------------------------------------ search
        public static Result Search(string query, string scope, int n, bool snippets)
        {
            if (string.IsNullOrWhiteSpace(query)) return Result.Fail("Empty query.");
            n = Math.Max(1, Math.Min(n, 50));
            var terms = Tokens(query).Distinct().ToList();
            var sb = new StringBuilder();
            bool wantNotes = scope == "all" || scope == "recipe" || scope == "guide";
            int shown = 0;
            if (wantNotes)
            {
                // Few files: plain scoring by term occurrences, always listed first (they are verified knowledge).
                // Guides and recipes carry Spanish keywords: accents are folded on both sides (an agent may type "seccion"),
                // Spanish stop words are dropped, and a note matching most of the terms is listed after those matching all.
                var nterms = NoteTokens(query).Distinct().ToList();
                int need = nterms.Count <= 2 ? nterms.Count : (nterms.Count * 2 + 2) / 3;
                foreach (var note in Notes().Where(x => scope == "all" || x.Scope == scope)
                    .Select(x => { var toks = NoteTokens(File.ReadAllText(x.File, Encoding.UTF8)).ToList(); var tt = new HashSet<string>(NoteTokens(x.Title));
                        int hit = nterms.Count(t => toks.Contains(t));
                        return new { x, hit, s = hit >= need && hit > 0 ? 1000 * hit + nterms.Sum(t => toks.Count(k => k == t)) + 10 * nterms.Count(t => tt.Contains(t)) : 0 }; })
                    .Where(x => x.s > 0).OrderByDescending(x => x.s).Take(scope == "all" ? 3 : n))
                {
                    sb.Append(note.x.Id).Append(note.x.User ? " (learned)" : "").Append("  ").Append(note.x.Title);
                    if (note.hit < nterms.Count) sb.Append("  [").Append(note.hit).Append('/').Append(nterms.Count).Append(" words]");
                    sb.Append('\n');
                    shown++;
                }
                if (shown == 0 && scope != "all")
                    sb.Append("No " + scope + " matches. Try fewer or other words (English or Spanish), scope=all, or read guide/index (what to read for each task).");
            }
            if (scope != "recipe" && scope != "guide")
            {
                if (!Load()) { sb.Append(NotReady()); return Result.Text(sb.ToString()); }
                int want = Array.IndexOf(Scopes, scope);   // -1 = all
                var score = new Dictionary<int, double>();
                foreach (var t in terms)
                {
                    byte[] b;
                    if (!postings.TryGetValue(t, out b)) continue;
                    int df = 0, i = 0;
                    while (i < b.Length) { ReadVarint(b, ref i); ReadVarint(b, ref i); df++; }
                    double idf = Math.Log(1 + (docs.Count - df + 0.5) / (df + 0.5));
                    int doc = 0; i = 0;
                    while (i < b.Length)
                    {
                        doc += ReadVarint(b, ref i);
                        int tf = ReadVarint(b, ref i);
                        var d = docs[doc];
                        if (want >= 0 && d.Scope != want) continue;
                        double s = idf * tf * 2.2 / (tf + 1.2 * (0.25 + 0.75 * d.Length / avgLen));
                        double cur; score.TryGetValue(doc, out cur); score[doc] = cur + s;
                    }
                }
                // Exact API name match ("InsertStructuralWeldment5") goes first.
                var q = query.Trim();
                foreach (var k in score.Keys.ToList())
                {
                    var tt = docs[k].Title;
                    if (tt.StartsWith(q + " ", StringComparison.OrdinalIgnoreCase) || tt.Equals(q, StringComparison.OrdinalIgnoreCase)) score[k] += 100;
                    else if (tt.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) score[k] += 10;
                    if (docs[k].Path.EndsWith("_VB.htm", StringComparison.OrdinalIgnoreCase) || docs[k].Path.EndsWith("_VBNET.htm", StringComparison.OrdinalIgnoreCase)) score[k] *= 0.5;
                }
                foreach (var kv in score.OrderByDescending(x => x.Value).Take(n - Math.Min(shown, n / 3)))
                {
                    var d = docs[kv.Key];
                    sb.Append('d').Append(kv.Key).Append(" [").Append(Scopes[d.Scope]).Append("] ").Append(d.Title).Append('\n');
                    if (snippets) sb.Append("   ").Append(Snippet(kv.Key, terms)).Append('\n');
                }
                if (score.Count == 0 && shown == 0) sb.Append("No results. Try other words, scope=all, sw_api_reflect, or sw_docs_toc to browse.");
            }
            return Result.Text(sb.ToString().TrimEnd());
        }

        static int Count(string text, string term)
        {
            int c = 0, i = 0;
            while ((i = text.IndexOf(term, i, StringComparison.Ordinal)) >= 0) { c++; i += term.Length; }
            return c;
        }

        static string Snippet(int id, List<string> terms)
        {
            string title;
            var text = Clean(ReadHtml(Path.Combine(Root, docs[id].Path.Replace('/', '\\'))), out title).Replace('\n', ' ');
            int best = -1;
            foreach (var t in terms) { int i = text.IndexOf(t, StringComparison.OrdinalIgnoreCase); if (i >= 0 && (best < 0 || i < best)) best = i; }
            int start = Math.Max(0, best - 60);
            return (start > 0 ? "…" : "") + text.Substring(start, Math.Min(160, text.Length - start)) + "…";
        }

        // ------------------------------------------------------------------ read
        /// id: "d123" (search result), "recipe/name", "guide/name", or a docs path ("api/sldworksapi/x.html").
        public static Result Read(string id, string section, int max)
        {
            if (string.IsNullOrEmpty(id)) return Result.Fail("Missing id.");
            max = max <= 0 ? 6000 : max;
            var note = Notes().FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (note != null) return Result.Text(Section(File.ReadAllText(note.File, Encoding.UTF8), section, max, note.Id));
            if (!Load()) return Result.Fail(NotReady());
            int k = -1;
            if (id.StartsWith("d") && int.TryParse(id.Substring(1), out k) && (k < 0 || k >= docs.Count)) k = -1;
            if (k < 0 && !byPath.TryGetValue(id.Replace('\\', '/'), out k)) return Result.Fail("Unknown id: " + id);
            var d = docs[k];
            string title;
            var text = Clean(ReadHtml(Path.Combine(Root, d.Path.Replace('/', '\\'))), out title);
            text = ResolveLinksNote(text);
            var head = "# " + d.Title + "  (d" + k + ", " + d.Path.Split('/')[1] + ".chm)\n";
            return Result.Text(head + Section(text, section, max, "d" + k));
        }

        static string ResolveLinksNote(string t) { return t; }

        /// Returns one section ("## Heading" substring match) or the whole text, truncated with an outline of sections.
        static string Section(string text, string section, int max, string id)
        {
            var lines = text.Split('\n');
            if (!string.IsNullOrEmpty(section))
            {
                var s = section.ToLowerInvariant();
                if (s == "signature" || s == "syntax") s = ".net syntax";
                if (s == "params") s = "parameters";
                var sb = new StringBuilder();
                bool on = false; int level = 0;
                foreach (var l in lines)
                {
                    if (l.StartsWith("#"))
                    {
                        int lv = l.TakeWhile(c => c == '#').Count();
                        if (on && lv <= level) break;
                        if (!on && l.ToLowerInvariant().Contains(s)) { on = true; level = lv; }
                    }
                    if (on) sb.Append(l).Append('\n');
                }
                // a section asked for comes whole (guide/usage 1f, about 9000 chars, was cut at 6000 and the agent read the file instead)
                if (sb.Length > 0) return Trunc(sb.ToString(), Math.Max(max, 20000), null);
                // not a heading: the list item or paragraph that holds the words (e.g. "parts list" inside 1f), to the next one
                int hit = Array.FindIndex(lines, l => !l.StartsWith("#") && l.ToLowerInvariant().Contains(s));
                if (hit >= 0)
                {
                    Func<string, bool> itemStart = l => l.StartsWith("#") || System.Text.RegularExpressions.Regex.IsMatch(l, @"^(\d+[.)]|[-*]) ");
                    int from = hit; while (from > 0 && !itemStart(lines[from]) && lines[from].Trim() != "") from--;
                    var part = new StringBuilder();
                    string heading = lines.Take(from + 1).LastOrDefault(l => l.StartsWith("#"));
                    if (heading != null && heading != lines[from]) part.Append("(in: " + heading.TrimStart('#', ' ') + ")\n");
                    for (int i = from; i < lines.Length; i++)
                    {
                        if (i > from && (itemStart(lines[i]) || (lines[i].Trim() == "" && i + 1 < lines.Length && itemStart(lines[i + 1])))) break;
                        part.Append(lines[i]).Append('\n');
                    }
                    return Trunc(part.ToString(), Math.Max(max, 20000), null);
                }
                return "Section '" + section + "' not found. Sections: " + string.Join(" | ", lines.Where(x => x.StartsWith("#")).Select(x => x.TrimStart('#', ' ')).Distinct());
            }
            return Trunc(text, max, lines.Where(x => x.StartsWith("## ")).Select(x => x.Substring(3)).Distinct().ToList());
        }

        static string Trunc(string t, int max, List<string> outline)
        {
            if (t.Length <= max) return t;
            return t.Substring(0, max) + "\n… [truncated: " + t.Length + " chars" +
                (outline != null && outline.Count > 0 ? "; read one section with section=: " + string.Join(" | ", outline) : "; ask a narrower section=") + "]";
        }

        // ------------------------------------------------------------------ table of contents
        static List<string[]> tocCache;
        static List<string[]> Toc()
        {
            lock (Gate)
            {
                if (tocCache != null) return tocCache;
                var f = Path.Combine(Config.DataDir, "toc.tsv");
                tocCache = File.Exists(f) ? File.ReadAllLines(f, Encoding.UTF8).Select(l => l.Split('\t')).Where(x => x.Length == 4).ToList() : new List<string[]>();
                return tocCache;
            }
        }

        /// node "": the books (one per CHM) grouped by scope. node "api/sldworksapi": its top level.
        /// node "t123": children of TOC line 123.
        public static Result Browse(string node, int max)
        {
            var toc = Toc();
            if (toc.Count == 0) return Result.Fail(Ready ? "No table of contents in the index." : NotReady());
            max = max <= 0 ? 80 : max;
            var sb = new StringBuilder();
            if (string.IsNullOrEmpty(node))
            {
                foreach (var g in toc.Select(x => x[0]).Distinct().GroupBy(x => x.Split('/')[0]))
                    sb.Append(g.Key).Append(": ").Append(string.Join(", ", g.Select(x => x.Split('/')[1]))).Append('\n');
                sb.Append("Open a book with node=<scope>/<name>, e.g. ui/sldworks.");
                return Result.Text(sb.ToString());
            }
            int start, depth;
            if (node.StartsWith("t") && int.TryParse(node.Substring(1), out start) && start >= 0 && start < toc.Count)
            {
                depth = int.Parse(toc[start][1]) + 1;
                sb.Append(toc[start][2]).Append('\n');
                start++;
            }
            else
            {
                start = toc.FindIndex(x => x[0].Equals(node, StringComparison.OrdinalIgnoreCase));
                if (start < 0) return Result.Fail("Unknown node: " + node);
                depth = 0;
            }
            string book = toc[start][0];
            int shown = 0;
            for (int i = start; i < toc.Count && toc[i][0] == book; i++)
            {
                int dd = int.Parse(toc[i][1]);
                if (dd < depth) break;
                if (dd != depth) continue;
                bool kids = i + 1 < toc.Count && toc[i + 1][0] == book && int.Parse(toc[i + 1][1]) > dd;
                sb.Append(kids ? "t" + i : "  ").Append(toc[i][3] != "-1" ? " d" + toc[i][3] : "").Append("  ").Append(toc[i][2]).Append('\n');
                if (++shown >= max) { sb.Append("… (more: raise max)\n"); break; }
            }
            sb.Append("(tN = open with sw_docs_toc, dN = read with sw_docs_read)");
            return Result.Text(sb.ToString());
        }
    }
}
