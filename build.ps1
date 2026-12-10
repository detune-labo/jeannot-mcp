# Builds bin\jeannot.exe with the C# compiler that ships with Windows (.NET Framework 4.x, C# 5).
# The SOLIDWORKS interop assemblies are referenced from your installation; they are NOT copied or redistributed.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 [-SolidWorks "C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS"]
param([string]$SolidWorks, [string]$Out = "bin")
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

if (-not $SolidWorks) {
    $keys = Get-ChildItem "HKLM:\SOFTWARE\SolidWorks" -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -like "SOLIDWORKS 20*" } | Sort-Object PSChildName -Descending
    foreach ($k in $keys) {
        $dir = (Get-ItemProperty (Join-Path $k.PSPath "Setup") -ErrorAction SilentlyContinue)."SolidWorks Folder"
        if ($dir -and (Test-Path $dir)) { $SolidWorks = $dir.TrimEnd('\'); break }
    }
}
if (-not $SolidWorks) { $SolidWorks = "C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS" }
$redist = Join-Path $SolidWorks "api\redist"
$sldworks = Join-Path $redist "SolidWorks.Interop.sldworks.dll"
$swconst = Join-Path $redist "SolidWorks.Interop.swconst.dll"
$swdimxpert = Join-Path $redist "SolidWorks.Interop.swdimxpert.dll"
if (-not (Test-Path $sldworks)) { throw "SOLIDWORKS interop not found in $redist. Pass -SolidWorks <install folder>." }

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw ".NET Framework 4 compiler not found: $csc" }

$bin = Join-Path $root $Out
New-Item -ItemType Directory -Force $bin | Out-Null
$src = Get-ChildItem (Join-Path $root "src") -Filter *.cs | ForEach-Object { $_.FullName }
# UI Automation (part of Windows' .NET Framework 4): reads the text of SOLIDWORKS task dialogs.
$wpf = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\WPF"

# Windows Runtime (sw_image renders PDF pages with Windows.Data.Pdf): metadata every Windows 10/11 has, no DLL to ship.
$net = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$wmd = Join-Path $env:WINDIR "System32\WinMetadata"
$winrt = @("/r:$net\System.Runtime.dll", "/r:$net\System.Runtime.WindowsRuntime.dll") + (@("Foundation", "Storage", "Data", "UI") | ForEach-Object { "/r:$wmd\Windows.$_.winmd" })

& $csc /nologo /target:exe /platform:x64 /optimize+ /nowarn:1591,0219,0168 "/out:$bin\jeannot.exe" `
    "/r:$sldworks" "/r:$swconst" "/r:$swdimxpert" "/r:$wpf\UIAutomationClient.dll" "/r:$wpf\UIAutomationTypes.dll" "/r:$wpf\WindowsBase.dll" `
    /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll /r:Microsoft.VisualBasic.dll /r:System.Core.dll $winrt `
    "/win32icon:$root\assets\jeannot.ico" "/resource:$root\assets\jeannot.ico,jeannot.ico" "/resource:$root\assets\jeannot-64.png,jeannot-64.png" `
    $src
if ($LASTEXITCODE -ne 0) { throw "csc failed" }
# Interop DLLs are resolved at run time from the installation; remove stale local copies so they are never shipped.
Get-ChildItem $bin -Filter "SolidWorks.Interop.*.dll" -ErrorAction SilentlyContinue | Remove-Item -Force
"Built $bin\jeannot.exe (SOLIDWORKS interop from $redist)"
