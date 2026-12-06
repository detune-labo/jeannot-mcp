# Builds assets\jeannot.ico and assets\jeannot-64.png from the logo image (a rounded square on a light background).
# The rounded square is redrawn (navy fill, transparent corners) and the logo's content is clipped into it, so a
# logo with an off-center or cut square still gives a clean icon. Run again when the logo changes:
#   powershell -File tools\make-icon.ps1 -Logo "Logo v2.jpg"
# The logo source images stay out of the repo (.gitignore).
param([string]$Logo = (Join-Path $PSScriptRoot "..\Logo v2.jpg"), [string]$Out = (Join-Path $PSScriptRoot "..\assets"))
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$src = [System.Drawing.Bitmap]::FromFile((Resolve-Path $Logo))
function Dark($c) { ($c.R + $c.G + $c.B) -lt 200 }
# bounds of the rounded square: scan the middle row and column
$mx = [int]($src.Width / 2); $my = [int]($src.Height / 2)
$l = 0; while (-not (Dark $src.GetPixel($l, $my))) { $l++ }
$r = $src.Width - 1; while (-not (Dark $src.GetPixel($r, $my))) { $r-- }
$t = 0; while (-not (Dark $src.GetPixel($mx, $t))) { $t++ }
$b = $src.Height - 1; while (-not (Dark $src.GetPixel($mx, $b))) { $b-- }
$side = $r - $l + 1
$fill = $src.GetPixel($mx, $t + [int]($side * 0.1))     # the square's color, away from the glyph
Write-Host "square x $l..$r y $t..$b, color $($fill.R),$($fill.G),$($fill.B)"

function RoundRect([single]$x, [single]$y, [single]$s, [single]$rad) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $rad
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $s - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $s - $d, $y + $s - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $s - $d, $d, $d, 90, 90)
    $p.CloseFigure(); return $p
}

# glyph bounds (the J and the axes): pixels far from the square's color, away from its edge
$m = [int]($side * 0.08); $gx0 = $r; $gy0 = $b; $gx1 = $l; $gy1 = $t
for ($y = $t + $m; $y -le [math]::Min($b, $t + $side) - $m; $y += 4) {
    for ($x = $l + $m; $x -le $r - $m; $x += 4) {
        $c = $src.GetPixel($x, $y)
        if ([math]::Abs($c.R - $fill.R) + [math]::Abs($c.G - $fill.G) + [math]::Abs($c.B - $fill.B) -gt 90) {
            if ($x -lt $gx0) { $gx0 = $x }; if ($x -gt $gx1) { $gx1 = $x }; if ($y -lt $gy0) { $gy0 = $y }; if ($y -gt $gy1) { $gy1 = $y }
        }
    }
}
Write-Host "glyph x $gx0..$gx1 y $gy0..$gy1"

# one master image: square canvas with the logo's own corner radius (~23.5 % of the side), and the source square $sx,$sy,$ss
# of the logo drawn into it (clipped inside the corners)
function Master([int]$sx, [int]$sy, [int]$ss) {
    $bm = New-Object System.Drawing.Bitmap $side, $side, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bm)
    $g.SmoothingMode = "AntiAlias"; $g.InterpolationMode = "HighQualityBicubic"; $g.PixelOffsetMode = "HighQuality"
    $rad = $side * 0.235
    $g.FillPath((New-Object System.Drawing.SolidBrush $fill), (RoundRect 0 0 $side $rad))
    $inset = [single]($side * 0.02)
    $g.SetClip((RoundRect $inset $inset ($side - 2 * $inset) ($rad - $inset)))
    $sh = [math]::Min($ss, $src.Height - $sy)          # the logo may be cut at the bottom: the fill covers the rest
    $g.DrawImage($src, (New-Object System.Drawing.Rectangle -ArgumentList 0, 0, $side, ([int]($side * $sh / $ss))), $sx, $sy, $ss, $sh, "Pixel")
    $g.Dispose(); return $bm
}
$big = Master $l $t $side                               # 64 px and up: the logo as drawn
# 48 px and down (taskbar, title bar): the glyph fills ~70 % of the square so it reads at 16-32 px
$gs = [int]([math]::Max($gx1 - $gx0, $gy1 - $gy0) / 0.70)
$tight = Master ([int](($gx0 + $gx1) / 2 - $gs / 2)) ([int](($gy0 + $gy1) / 2 - $gs / 2)) $gs
$src.Dispose()

# 24 px and down the logo's outlined J and thin axes blur into a grey smudge: a redrawn version in the same colors
# (solid J, origin dot, three short thick axes) reads at taskbar size. Drawn 8x larger, then reduced.
function Arrow($g, $col, [single]$w, [single]$x0, [single]$y0, [single]$x1, [single]$y1, [single]$head) {
    $dx = $x1 - $x0; $dy = $y1 - $y0; $len = [math]::Sqrt($dx * $dx + $dy * $dy); $ux = $dx / $len; $uy = $dy / $len
    $bx = $x1 - $ux * $head; $by = $y1 - $uy * $head; $hw = $head * 0.62
    $g.DrawLine((New-Object System.Drawing.Pen $col, $w), $x0, $y0, ($bx + $ux * 0.5), ($by + $uy * 0.5))
    $pts = @((New-Object System.Drawing.PointF $x1, $y1),
        (New-Object System.Drawing.PointF ($bx - $uy * $hw), ($by + $ux * $hw)),
        (New-Object System.Drawing.PointF ($bx + $uy * $hw), ($by - $ux * $hw)))
    $g.FillPolygon((New-Object System.Drawing.SolidBrush $col), $pts)
}
function SmallIcon([int]$n) {
    $k = 8; $big = $n * $k; $s = [single]$big      # PowerShell names ignore case: no $N next to $n
    $bm = New-Object System.Drawing.Bitmap $big, $big, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bm); $g.SmoothingMode = "AntiAlias"
    $g.FillPath((New-Object System.Drawing.SolidBrush $fill), (RoundRect 0 0 $s ($s * 0.235)))
    $jw = [math]::Max(1.7 * $k, $s * 0.13)
    $wp = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), $jw
    $ox = 0.29; $oy = 0.58; $sx = 0.76; $cx = ($ox + $sx) / 2; $rr = ($sx - $ox) / 2; $top = 0.14
    $g.DrawLine($wp, ($s * 0.46), ($s * $top + $jw / 2), ($s * $sx + $jw / 2), ($s * $top + $jw / 2))     # J: bar, stem, hook
    $g.DrawLine($wp, ($s * $sx), ($s * $top), ($s * $sx), ($s * $oy))
    $g.DrawArc($wp, ($s * ($cx - $rr)), ($s * ($oy - $rr)), ($s * 2 * $rr), ($s * 2 * $rr), 0, 180)
    $aw = [math]::Max(1.3 * $k, $s * 0.08); $hd = [math]::Max(3.0 * $k, $s * 0.15); $X0 = $s * $ox; $Y0 = $s * $oy
    Arrow $g ([System.Drawing.Color]::FromArgb(56, 156, 232)) $aw $X0 $Y0 ($s * 0.50) ($s * 0.39) ($hd * 0.9)   # Z
    Arrow $g ([System.Drawing.Color]::FromArgb(84, 196, 104)) $aw $X0 $Y0 $X0 ($s * 0.19) $hd                 # Y
    Arrow $g ([System.Drawing.Color]::FromArgb(236, 72, 62)) $aw $X0 $Y0 ($s * 0.60) $Y0 $hd                  # X
    $d = $jw * 1.05; $g.FillEllipse([System.Drawing.Brushes]::White, ($X0 - $d / 2), ($Y0 - $d / 2), $d, $d)
    $g.Dispose(); return $bm
}

function Scaled($master, [int]$n) {
    $bm = New-Object System.Drawing.Bitmap $n, $n, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $gg = [System.Drawing.Graphics]::FromImage($bm)
    $gg.InterpolationMode = "HighQualityBicubic"; $gg.PixelOffsetMode = "HighQuality"; $gg.SmoothingMode = "AntiAlias"
    $gg.DrawImage($master, 0, 0, $n, $n); $gg.Dispose(); return $bm
}

# a 32-bit DIB frame (BITMAPINFOHEADER + BGRA bottom-up + AND mask): read by every Windows icon API
function DibBytes($bm) {
    $n = $bm.Width; $ms = New-Object System.IO.MemoryStream; $w = New-Object System.IO.BinaryWriter $ms
    $w.Write([int]40); $w.Write([int]$n); $w.Write([int]($n * 2)); $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
    for ($y = $n - 1; $y -ge 0; $y--) { for ($x = 0; $x -lt $n; $x++) { $c = $bm.GetPixel($x, $y); $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A) } }
    $stride = [int]([math]::Ceiling($n / 32.0) * 4)
    $w.Write((New-Object byte[] ($stride * $n)))
    $w.Flush(); return $ms.ToArray()
}

New-Item -ItemType Directory -Force $Out | Out-Null
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$frames = @()
foreach ($n in $sizes) {
    if ($n -le 24) { $sm = SmallIcon $n; $bm = Scaled $sm $n; $sm.Dispose() }
    else { $bm = Scaled $(if ($n -le 48) { $tight } else { $big }) $n }
    if ($n -ge 256) { $ms = New-Object System.IO.MemoryStream; $bm.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $data = [byte[]]$ms.ToArray() }
    else { $data = [byte[]](DibBytes $bm) }
    $bm.Dispose(); $frames += , @($n, $data)   # $data stays a byte[] (cast above)
}
$ms = New-Object System.IO.MemoryStream; $w = New-Object System.IO.BinaryWriter $ms
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $n = $f[0]; $len = $f[1].Length
    $w.Write([byte]($n % 256)); $w.Write([byte]($n % 256)); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$len); $w.Write([int]$offset); $offset += $len
}
foreach ($f in $frames) { $w.Write([byte[]]$f[1], 0, $f[1].Length) }
$w.Flush(); [System.IO.File]::WriteAllBytes((Join-Path $Out "jeannot.ico"), $ms.ToArray())
# title bar: shown at 16-24 px, so the drawn version (reduced by the window with bicubic interpolation)
$sm = SmallIcon 64; $bm = Scaled $sm 64; $sm.Dispose()
$bm.Save((Join-Path $Out "jeannot-64.png"), [System.Drawing.Imaging.ImageFormat]::Png); $bm.Dispose()
$big.Dispose(); $tight.Dispose()
Write-Host "wrote $(Join-Path $Out 'jeannot.ico') ($([int]($ms.Length / 1024)) KB, $($sizes -join ', ') px) and jeannot-64.png"
