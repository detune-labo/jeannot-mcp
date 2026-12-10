// sw_image: read a picture or a PDF page of a drawing without SOLIDWORKS: size, zoom into a region, a pixel grid to find
// regions, calibration (px per mm) and measuring. PDF pages are rendered by Windows (Windows.Data.Pdf) in a child process.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Jeannot
{
    public static class Images
    {
        const int MaxOut = 1600;          // longest side of an image sent back
        const int PdfWidth = 3000;        // px of a rendered PDF page (its coordinates)
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static int counter;

        // ------------------------------------------------------------------ entry
        public static Result Run(string action, string path, int page, double[] region, bool grid, int width,
                                 double[][] points, double? mm, double? pxPerMm)
        {
            if (string.IsNullOrEmpty(path)) return Result.Fail("path is required (PNG, JPG, BMP, GIF, TIF or PDF).");
            path = Config.Resolve(path);
            if (!File.Exists(path)) return Result.Fail("Not found: " + path);
            if (page < 1) page = 1;
            action = (action ?? "view").ToLowerInvariant();

            string pdfNote = null;
            string img = path;
            bool pdf = path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
            if (pdf)
            {
                string err;
                img = PdfPage(path, page, out pdfNote, out err);
                if (img == null) return Result.Fail(err);
            }
            string key = Path.GetFullPath(path).ToLowerInvariant() + (pdf ? "#" + page : "");

            using (var bm = Load(img))
            {
                var sb = new StringBuilder();
                sb.Append(Path.GetFileName(path) + (pdf ? " page " + page : "") + ": " + bm.Width + " x " + bm.Height + " px");
                if (pdfNote != null) sb.Append(" | " + pdfNote);
                double scale; string scaleFrom;
                Scale(key, pdf, bm.Width, pdfNote, out scale, out scaleFrom);

                switch (action)
                {
                    case "info":
                        if (!pdf && bm.HorizontalResolution > 0) sb.Append(" | " + Math.Round(bm.HorizontalResolution) + " dpi in the file");
                        sb.Append("\nscale: " + (scale > 0 ? F(scale, 4) + " px/mm (" + scaleFrom + ")" : "not calibrated (action calibrate)"));
                        return Result.Text(sb.ToString());

                    case "calibrate":
                        if (pxPerMm.HasValue && pxPerMm.Value > 0) scale = pxPerMm.Value;
                        else
                        {
                            if (points == null || points.Length != 2 || !mm.HasValue || mm.Value <= 0)
                                return Result.Fail("calibrate needs points:[[x1,y1],[x2,y2]] (px) and mm: their real distance, or px_per_mm.");
                            scale = Dist(points[0], points[1]) / mm.Value;
                        }
                        SaveScale(key, scale);
                        sb.Append("\nscale: " + F(scale, 4) + " px/mm (saved for this " + (pdf ? "page" : "image") + "); 1 px = " + F(1 / scale, 4) + " mm");
                        return Result.Text(sb.ToString());

                    case "measure":
                        if (points == null || points.Length < 2) return Result.Fail("measure needs points:[[x1,y1],[x2,y2],…] in px.");
                        if (scale <= 0) return Result.Fail("Not calibrated: run action calibrate first (two points and their real distance in mm).");
                        double total = 0;
                        for (int i = 1; i < points.Length; i++)
                        {
                            double d = Dist(points[i - 1], points[i]); total += d;
                            sb.Append("\n" + P(points[i - 1]) + " → " + P(points[i]) + ": " + F(d, 1) + " px = " + F(d / scale, 2) + " mm"
                                + "  (dx " + F(Math.Abs(points[i][0] - points[i - 1][0]) / scale, 2) + ", dy " + F(Math.Abs(points[i][1] - points[i - 1][1]) / scale, 2) + " mm)");
                        }
                        if (points.Length > 2) sb.Append("\ntotal: " + F(total / scale, 2) + " mm");
                        sb.Append("\nscale: " + F(scale, 4) + " px/mm (" + scaleFrom + ")");
                        var shot = Render(bm, region, false, width, points);
                        var rm = Result.Text(sb.ToString()); rm.Images.Add(shot); return rm;

                    case "view": case "crop": case "grid":
                        if (action == "crop" && region == null) return Result.Fail("crop needs region:[x1,y1,x2,y2] in px.");
                        if (region != null && region.Length != 4) return Result.Fail("region is [x1,y1,x2,y2] in px of the image.");
                        var file = Render(bm, region, grid || action == "grid", width, points);
                        if (region != null) sb.Append(" | region " + string.Join(",", region.Select(v => F(v, 0))));
                        sb.Append("\ncoordinates are px of the full " + (pdf ? "page" : "image") +(grid || action == "grid" ? "; grid labels too" : ""));
                        var r = Result.Text(sb.ToString()); r.Images.Add(file); return r;

                    default:
                        return Result.Fail("action: info | view | crop | grid | calibrate | measure");
                }
            }
        }

        static Bitmap Load(string file)
        {
            // through a memory copy so the file is not locked
            var bytes = File.ReadAllBytes(file);
            using (var ms = new MemoryStream(bytes))
            using (var b = Image.FromStream(ms)) return new Bitmap(b);
        }

        // ------------------------------------------------------------------ drawing the answer
        /// Crop (region, px of the full image), enlarge or reduce to `width` (bicubic), optional grid and marked points.
        static string Render(Bitmap src, double[] region, bool grid, int width, double[][] points)
        {
            var rc = new RectangleF(0, 0, src.Width, src.Height);
            if (region != null)
            {
                float x1 = (float)Math.Max(0, Math.Min(region[0], region[2])), y1 = (float)Math.Max(0, Math.Min(region[1], region[3]));
                float x2 = (float)Math.Min(src.Width, Math.Max(region[0], region[2])), y2 = (float)Math.Min(src.Height, Math.Max(region[1], region[3]));
                if (x2 - x1 < 2 || y2 - y1 < 2) throw new ArgumentException("region is empty or outside the image (" + src.Width + " x " + src.Height + " px)");
                rc = new RectangleF(x1, y1, x2 - x1, y2 - y1);
            }
            if (width <= 0) width = region != null ? (int)Math.Min(MaxOut, Math.Max(800, rc.Width * 3)) : 1200;
            double k = Math.Min(width / (double)rc.Width, MaxOut / (double)Math.Max(rc.Width, rc.Height));
            int w = Math.Max(1, (int)Math.Round(rc.Width * k)), h = Math.Max(1, (int)Math.Round(rc.Height * k));
            using (var o = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            using (var g = Graphics.FromImage(o))
            {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, w, h), rc.X, rc.Y, rc.Width, rc.Height, GraphicsUnit.Pixel);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (grid) Grid(g, rc, k, w, h);
                if (points != null)
                    using (var pen = new Pen(Color.FromArgb(230, 0, 120, 255), 2))
                    {
                        PointF? prev = null;
                        foreach (var p in points)
                        {
                            var q = new PointF((float)((p[0] - rc.X) * k), (float)((p[1] - rc.Y) * k));
                            if (prev.HasValue) g.DrawLine(pen, prev.Value, q);
                            g.DrawEllipse(pen, q.X - 5, q.Y - 5, 10, 10);
                            prev = q;
                        }
                    }
                var file = Path.Combine(Config.TempDir, "image-" + Process.GetCurrentProcess().Id + "-" + Interlocked.Increment(ref counter) + ".png");
                o.Save(file, ImageFormat.Png);
                return file;
            }
        }

        /// Lines every "round" number of px of the full image (about 10 across), labelled at the top and left.
        static void Grid(Graphics g, RectangleF rc, double k, int w, int h)
        {
            double target = Math.Max(rc.Width, rc.Height) / 10;
            double step = 1;
            foreach (var s in new double[] { 1, 2, 5, 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 5000 }) { step = s; if (s >= target) break; }
            using (var pen = new Pen(Color.FromArgb(150, 255, 0, 160), 1))
            using (var font = new Font("Segoe UI", 10f))
            using (var back = new SolidBrush(Color.FromArgb(210, 255, 255, 255)))
            using (var ink = new SolidBrush(Color.FromArgb(200, 0, 90)))
            {
                for (double x = Math.Ceiling(rc.X / step) * step; x <= rc.Right; x += step)
                {
                    float sx = (float)((x - rc.X) * k);
                    g.DrawLine(pen, sx, 0, sx, h);
                    Label(g, F(x, 0), font, back, ink, sx + 2, 1);
                }
                for (double y = Math.Ceiling(rc.Y / step) * step; y <= rc.Bottom; y += step)
                {
                    float sy = (float)((y - rc.Y) * k);
                    g.DrawLine(pen, 0, sy, w, sy);
                    Label(g, F(y, 0), font, back, ink, 1, sy + 1);
                }
            }
        }

        static void Label(Graphics g, string t, Font f, Brush back, Brush ink, float x, float y)
        {
            var sz = g.MeasureString(t, f);
            g.FillRectangle(back, x, y, sz.Width, sz.Height);
            g.DrawString(t, f, ink, x, y);
        }

        // ------------------------------------------------------------------ scale (px per mm)
        static string ScaleFile { get { return Path.Combine(Config.DataDir, "image-scales.txt"); } }

        static void Scale(string key, bool pdf, int pxWidth, string pdfNote, out double scale, out string from)
        {
            scale = 0; from = null;
            if (File.Exists(ScaleFile))
                foreach (var line in File.ReadAllLines(ScaleFile, Encoding.UTF8))
                {
                    var t = line.Split('\t');
                    if (t.Length == 2 && t[0] == key) { scale = double.Parse(t[1], Inv); from = "calibrated"; }
                }
            if (scale <= 0 && pdf && pdfPageWidthMm > 0)
            {
                scale = pxWidth / pdfPageWidthMm;       // mm on the paper
                from = "mm on the paper: multiply by the drawing scale, or calibrate on a known dimension";
            }
        }

        static void SaveScale(string key, double scale)
        {
            var lines = File.Exists(ScaleFile) ? File.ReadAllLines(ScaleFile, Encoding.UTF8).Where(l => !l.StartsWith(key + "\t")).ToList() : new List<string>();
            lines.Add(key + "\t" + scale.ToString("R", Inv));
            File.WriteAllLines(ScaleFile, lines.ToArray(), Encoding.UTF8);
        }

        // ------------------------------------------------------------------ PDF pages
        static double pdfPageWidthMm;

        /// Renders the page to a cached PNG with a child jeannot.exe (--pdf-page): Windows' PDF renderer crashes the process
        /// that used it when that process exits, so it never runs inside the server.
        static string PdfPage(string pdf, int page, out string note, out string err)
        {
            note = null; err = null; pdfPageWidthMm = 0;
            var fi = new FileInfo(pdf);
            var tag = (fi.FullName.ToLowerInvariant() + "|" + fi.LastWriteTimeUtc.Ticks + "|" + fi.Length + "|" + page + "|" + PdfWidth).GetHashCode().ToString("x8");
            var png = Path.Combine(Config.TempDir, "pdf-" + tag + ".png");
            var info = png + ".txt";
            if (!File.Exists(png) || !File.Exists(info))
            {
                var psi = new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,
                    "--pdf-page \"" + fi.FullName + "\" " + page + " " + PdfWidth + " \"" + png + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    var outTask = p.StandardOutput.ReadToEndAsync();
                    // no wait without a limit: a child stuck in its teardown keeps the pipe open (see PdfChild)
                    if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } err = "The PDF page took more than 60 s to render (child process " + p.Id + " stopped)."; return null; }
                    if (!outTask.Wait(5000)) { err = "The PDF renderer (process " + p.Id + ") did not close its output; export the page as PNG and pass that instead."; return null; }
                    var o = outTask.Result.Trim();
                    if (p.ExitCode == 3) { err = o; return null; }          // page out of range
                    if (p.ExitCode != 0 || !File.Exists(png))
                    {
                        err = "Could not render the PDF page" + (o.Length > 0 ? ": " + o : "") + ". Export the page as PNG and pass that instead.";
                        return null;
                    }
                    File.WriteAllText(info, o, Encoding.UTF8);
                }
            }
            // "pages N | page W x H pt"
            var txt = File.ReadAllText(info, Encoding.UTF8);
            note = txt;
            var m = System.Text.RegularExpressions.Regex.Match(txt, @"page ([\d.]+) x ([\d.]+) mm");
            if (m.Success) pdfPageWidthMm = double.Parse(m.Groups[1].Value, Inv);
            return png;
        }

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);

        /// Child process: jeannot.exe --pdf-page <pdf> <page> <width px> <out.png>. Prints "pages N | page W x H mm (A3)".
        /// Always ends with TerminateProcess (see PdfPage).
        public static void PdfChild(string[] args, TextWriter stdout)
        {
            uint code = 0;
            try
            {
                var page = int.Parse(args[2], Inv);
                var width = uint.Parse(args[3], Inv);
                var f = Get(Windows.Storage.StorageFile.GetFileFromPathAsync(Path.GetFullPath(args[1])));
                var doc = Get(Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(f));
                if (page > doc.PageCount) { stdout.WriteLine("the PDF has " + doc.PageCount + " page(s)"); code = 3; }
                else
                {
                    var pg = doc.GetPage((uint)(page - 1));
                    var ms = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                    var opt = new Windows.Data.Pdf.PdfPageRenderOptions();
                    opt.DestinationWidth = width;
                    opt.BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                    Wait(pg.RenderToStreamAsync(ms, opt));
                    var n = (uint)ms.Size;
                    var rd = new Windows.Storage.Streams.DataReader(ms.GetInputStreamAt(0));
                    Get(rd.LoadAsync(n));
                    var bytes = new byte[n];
                    rd.ReadBytes(bytes);
                    File.WriteAllBytes(args[4], bytes);
                    double wmm = pg.Size.Width * 25.4 / 96, hmm = pg.Size.Height * 25.4 / 96;     // Size is in DIPs (1/96 in)
                    stdout.WriteLine("pages " + doc.PageCount + " | page " + wmm.ToString("0.#", Inv) + " x " + hmm.ToString("0.#", Inv) + " mm" + Paper(wmm, hmm));
                    rd.Dispose(); ms.Dispose(); pg.Dispose();
                }
            }
            catch (Exception e) { stdout.WriteLine(e.GetType().Name + ": " + e.Message); code = 2; }
            stdout.Flush();
            // Never a normal exit: verified 9/12, a process that used Windows.Data.Pdf hangs in its teardown (one thread stuck
            // in the kernel, the stdout pipe never closes, not even taskkill /F ends it until Windows restarts). Ending it here
            // with TerminateProcess, before the teardown, takes ~2 s and leaves nothing behind.
            TerminateProcess(GetCurrentProcess(), code);
        }

        static string Paper(double w, double h)
        {
            double a = Math.Max(w, h), b = Math.Min(w, h);
            var sizes = new[] { new { n = "A0", a = 1189.0, b = 841.0 }, new { n = "A1", a = 841.0, b = 594.0 }, new { n = "A2", a = 594.0, b = 420.0 },
                                new { n = "A3", a = 420.0, b = 297.0 }, new { n = "A4", a = 297.0, b = 210.0 }, new { n = "Letter", a = 279.4, b = 215.9 } };
            foreach (var s in sizes) if (Math.Abs(s.a - a) < 4 && Math.Abs(s.b - b) < 4) return " (" + s.n + ")";
            return "";
        }

        static void Wait(Windows.Foundation.IAsyncInfo op)
        {
            var t0 = DateTime.UtcNow;
            while (op.Status == Windows.Foundation.AsyncStatus.Started)
            {
                if ((DateTime.UtcNow - t0).TotalSeconds > 50) throw new TimeoutException("Windows PDF renderer did not answer");
                Thread.Sleep(5);
            }
            if (op.Status != Windows.Foundation.AsyncStatus.Completed)
                throw new IOException("Windows PDF renderer: " + op.Status + (op.ErrorCode != null ? " " + op.ErrorCode.Message : ""));
        }
        static T Get<T>(Windows.Foundation.IAsyncOperation<T> op) { Wait(op); return op.GetResults(); }

        // ------------------------------------------------------------------ small helpers
        static double Dist(double[] a, double[] b) { double dx = a[0] - b[0], dy = a[1] - b[1]; return Math.Sqrt(dx * dx + dy * dy); }
        static string F(double v, int d) { return v.ToString("0." + new string('#', Math.Max(d, 0)), Inv); }
        static string P(double[] p) { return "(" + F(p[0], 0) + "," + F(p[1], 0) + ")"; }
    }
}
