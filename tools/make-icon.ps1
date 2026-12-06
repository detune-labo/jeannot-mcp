# Builds assets\jeannot.ico and assets\jeannot-64.png from the logo image (a rounded square on a light background).
# The rounded square is redrawn (navy fill, transparent corners) and the logo's content is clipped into it, so a
# logo with an off-center or cut square still gives a clean icon. Run again when the logo changes:
#   powershell -File tools\make-icon.ps1 -Logo Logo.jpg
param([string]$Logo = (Join-Path $PSScriptRoot "..\Logo.jpg"), [string]$Out = (Join-Path $PSScriptRoot "..\assets"))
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
    $bm = Scaled $(if ($n -le 48) { $tight } else { $big }) $n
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
$bm = Scaled $tight 64; $bm.Save((Join-Path $Out "jeannot-64.png"), [System.Drawing.Imaging.ImageFormat]::Png); $bm.Dispose()   # title bar
$big.Dispose(); $tight.Dispose()
Write-Host "wrote $(Join-Path $Out 'jeannot.ico') ($([int]($ms.Length / 1024)) KB, $($sizes -join ', ') px) and jeannot-64.png"
