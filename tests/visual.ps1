<#
Visual regression: builds drawings with Jeannot's tools and compares the sheets, picture against picture, with
approved references. Text checks (integration.ps1) say what Jeannot reports; this says what it draws.

  tests\visual.ps1 -Exe bin-dev\jeannot.exe -Cases tests\visual-cases.json -Dir <folder>
  tests\visual.ps1 ... -Approve            # take this run's pictures as the new references (after looking at them)
  tests\visual.ps1 ... -Only disc,brida    # some cases

<folder> holds:
  inputs\   models a case copies in (never modified: each run works on copies)
  refs\     approved pictures and logs (<case>.png, <case>.log)
  out\      this run: <case>.png, <case>.log, <case>-diff.png (changes in red)
  work\     Jeannot's workspace for the run (emptied at the start)

A case file is JSON: [ { "name": "disc", "inputs": ["Part.SLDPRT", "sub\\Asm.SLDASM"], "steps": [ ["sw_file", {...}], ... ] } ].
After the steps the sheet is saved as a picture (sw_view, 2000 px) and every document is closed without saving.
A case passes when fewer than -Tolerance (default 0.05 %) of its pixels changed.
#>
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Cases,
    [Parameter(Mandatory = $true)][string]$Dir,
    [switch]$Approve,
    [string]$Only,
    [double]$Tolerance = 0.05,
    [int]$Width = 2000
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$Exe = (Resolve-Path $Exe).Path
$Dir = (New-Item -ItemType Directory -Force $Dir).FullName
foreach ($d in "inputs", "refs", "out", "work") { New-Item -ItemType Directory -Force (Join-Path $Dir $d) | Out-Null }
$work = Join-Path $Dir "work"; $out = Join-Path $Dir "out"; $refs = Join-Path $Dir "refs"; $inputs = Join-Path $Dir "inputs"
$env:JEANNOT_WORKSPACE = $work
$tmp = [IO.Path]::GetTempFileName()
[Console]::OutputEncoding = [Text.Encoding]::UTF8   # Jeannot writes UTF-8

function Tool($name, $json) {
    [IO.File]::WriteAllText($tmp, $json)
    $r = (& $Exe --tool $name "@$tmp") -join "`n"
    return "--- $name $json`n$r"
}

# Pixels that differ (any channel by more than 48 of 255), as a count and a picture: the new sheet in light grey,
# the changes in red. Pictures of different sizes differ everywhere.
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class PicDiff {
    static byte[] Bytes(Bitmap b, out int stride) {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        stride = d.Stride; var a = new byte[d.Stride * b.Height]; Marshal.Copy(d.Scan0, a, 0, a.Length); b.UnlockBits(d); return a;
    }
    public static long Compare(string refPath, string newPath, string diffPath, out long total, out string box) {
        using (var r = new Bitmap(refPath)) using (var n = new Bitmap(newPath)) {
            total = (long)n.Width * n.Height; box = "";
            if (r.Width != n.Width || r.Height != n.Height) { box = "size " + r.Width + "x" + r.Height + " -> " + n.Width + "x" + n.Height; return total; }
            int s1, s2; var a = Bytes(r, out s1); var b = Bytes(n, out s2);
            var o = new Bitmap(n.Width, n.Height, PixelFormat.Format32bppArgb);
            var od = o.LockBits(new Rectangle(0, 0, o.Width, o.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            var ob = new byte[od.Stride * o.Height];
            long diff = 0; int x1 = int.MaxValue, y1 = int.MaxValue, x2 = -1, y2 = -1;
            for (int y = 0; y < n.Height; y++) for (int x = 0; x < n.Width; x++) {
                int i = y * s2 + x * 4, j = y * s1 + x * 4, k = y * od.Stride + x * 4;
                bool d = Math.Abs(a[j] - b[i]) > 48 || Math.Abs(a[j + 1] - b[i + 1]) > 48 || Math.Abs(a[j + 2] - b[i + 2]) > 48;
                if (d) { diff++; x1 = Math.Min(x1, x); y1 = Math.Min(y1, y); x2 = Math.Max(x2, x); y2 = Math.Max(y2, y); ob[k] = 0; ob[k + 1] = 0; ob[k + 2] = 255; ob[k + 3] = 255; }
                else { byte g = (byte)(255 - (255 - (b[i] + b[i + 1] + b[i + 2]) / 3) / 4); ob[k] = g; ob[k + 1] = g; ob[k + 2] = g; ob[k + 3] = 255; }
            }
            Marshal.Copy(ob, 0, od.Scan0, ob.Length); o.UnlockBits(od); o.Save(diffPath, ImageFormat.Png); o.Dispose();
            if (diff > 0) box = "changes within px " + x1 + "," + y1 + " - " + x2 + "," + y2 + " (of " + n.Width + "x" + n.Height + ")";
            return diff;
        }
    }
}
"@

$list = Get-Content -Raw -Encoding UTF8 $Cases | ConvertFrom-Json
$fail = 0; $new = 0; $ran = 0
$onlyNames = if ($Only) { @($Only -split "," | ForEach-Object { $_.Trim() } | Where-Object { $_ }) } else { @() }
foreach ($c in $list) {
    if ($onlyNames.Count -gt 0 -and $onlyNames -notcontains $c.name) { continue }
    $ran++
    Write-Host "=== $($c.name)"
    # a clean workspace with fresh copies of the inputs
    Tool "sw_file" '{"action":"close","all":true,"discard":true}' | Out-Null
    Get-ChildItem $work -Force | Remove-Item -Recurse -Force
    foreach ($i in @($c.inputs)) {
        if (-not $i) { continue }
        $src = Join-Path $inputs $i
        if (-not (Test-Path $src)) { Write-Host "  SKIP: input missing: $src"; continue }
        $dst = Join-Path $work $i
        New-Item -ItemType Directory -Force (Split-Path $dst) | Out-Null
        Copy-Item $src $dst
    }
    $log = New-Object System.Text.StringBuilder
    foreach ($s in $c.steps) {
        $json = $s[1] | ConvertTo-Json -Depth 20 -Compress
        [void]$log.AppendLine((Tool $s[0] $json))
    }
    $png = Join-Path $out "$($c.name).png"
    if (Test-Path $png) { Remove-Item $png }
    # the title block shows the drawing's name: a fixed one (Dibujo3, Dibujo4… would differ between runs)
    [void]$log.AppendLine((Tool "sw_file" "{""action"":""save"",""path"":""$($c.name).SLDDRW""}"))
    # Jeannot saves only inside its workspace: the picture is taken there and moved out
    [void]$log.AppendLine((Tool "sw_view" "{""path"":""_sheet.png"",""width"":$Width}"))
    Tool "sw_file" '{"action":"close","all":true,"discard":true}' | Out-Null
    $shot = Join-Path $work "_sheet.png"
    if (Test-Path $shot) { Move-Item $shot $png }
    # the log without the workspace path, timings and document numbers, so that two runs compare
    $text = $log.ToString().Replace($work, "<work>") -replace '\[\d+(\.\d+)?s \| ', '[' -replace '\b(Pieza|Dibujo|Ensamblaje|Part|Draw|Assem)\d+', '$1#'
    [IO.File]::WriteAllText((Join-Path $out "$($c.name).log"), $text)
    if (-not (Test-Path $png)) { Write-Host "  FAIL: no picture (see out\$($c.name).log)"; $fail++; continue }
    $ref = Join-Path $refs "$($c.name).png"
    if ($Approve) {
        Copy-Item $png $ref -Force; Copy-Item (Join-Path $out "$($c.name).log") (Join-Path $refs "$($c.name).log") -Force
        Write-Host "  approved as reference"; continue
    }
    if (-not (Test-Path $ref)) { Write-Host "  NEW: no reference yet: look at out\$($c.name).png and run with -Approve"; $new++; continue }
    $total = 0L; $box = ""
    $d = [PicDiff]::Compare($ref, $png, (Join-Path $out "$($c.name)-diff.png"), [ref]$total, [ref]$box)
    $pct = [math]::Round(100.0 * $d / $total, 3)
    $refLog = Get-Content -Encoding UTF8 (Join-Path $refs "$($c.name).log") -ErrorAction SilentlyContinue
    $logDiff = if ($refLog) { @(Compare-Object $refLog ($text -split "`r?`n")).Count } else { -1 }
    if ($pct -le $Tolerance) { Write-Host "  PASS ($pct % of pixels changed; $logDiff log line(s) differ)" }
    else { Write-Host "  FAIL: $pct % of pixels changed, $box; see out\$($c.name)-diff.png ($logDiff log line(s) differ)"; $fail++ }
}
Remove-Item $tmp -ErrorAction SilentlyContinue
Write-Host ""
if ($ran -eq 0) { Write-Host "no case ran: -Only '$Only' names none of $(@($list | ForEach-Object { $_.name }) -join ', ')"; exit 1 }
Write-Host $(if ($fail) { "$fail case(s) FAILED" } elseif ($new) { "$new case(s) without reference" } else { "all cases match their references" })
exit $fail
