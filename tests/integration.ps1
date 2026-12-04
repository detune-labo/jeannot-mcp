# Integration test: drives the running SOLIDWORKS (creates new documents and closes them without saving).
#   powershell -ExecutionPolicy Bypass -File tests\integration.ps1
param([string]$Exe = (Join-Path $PSScriptRoot "..\bin\jeannot.exe"))
$exe = $Exe
$tmp = Join-Path ([IO.Path]::GetTempPath()) "jeannot-test.json"
$fail = 0
function Tool($name, $json) {
    # Arguments go through a file (--tool NAME @file): no Windows command-line quoting issues.
    [IO.File]::WriteAllText($tmp, $json)
    $out = & $exe --tool $name "@$tmp"
    return ($out -join "`n")
}
function Check($label, $ok, $detail) { if ($ok) { "PASS $label" } else { "FAIL $label`n$detail"; $script:fail++ } }

foreach ($f in Get-ChildItem (Join-Path $PSScriptRoot "..\examples") -Filter *.jsonl) {
    "== $($f.Name)"
    foreach ($line in Get-Content $f.FullName) {
        $c = $line | ConvertFrom-Json
        $json = $c.args | ConvertTo-Json -Depth 20 -Compress
        if ($c.tool -eq "sw_feature" -and $c.args.modify) {
            # Feature names follow the UI language: take the last extrusion from the tree.
            $ext = (Tool "sw_tree" "{}") -split "`n" | Where-Object { $_ -match " \[Extrusion\]$" } | Select-Object -Last 1
            $json = $json.Replace($c.args.modify, ($ext -replace " \[Extrusion\]$", ""))
        }
        $out = Tool $c.tool $json
        Check $c.tool ($LASTEXITCODE -eq 0 -and $out -notmatch "error|NoSolution|OverConstrained|does not unfold") $out
        if ($c.tool -eq "sw_sketch") { Check "sketch fully defined" ($out -match "FullyConstrained") $out }
        if ($c.tool -eq "sw_measure") { Check "plate volume 55287.6 mm3" ($out -match "55287\.6") $out }
    }
    Tool "sw_file" '{"action":"close"}' | Out-Null
}

"== over-defined sketch"
Tool "sw_file" '{"action":"new","kind":"part","units":"mm"}' | Out-Null
$o = Tool "sw_sketch" '{"entities":[{"id":"l","line":[0,0,50,0]},{"id":"m","line":[0,10,50,10]}],"relations":[["horizontal","l"],["horizontal","m"],["perpendicular","l","m"]]}'
Check "sw_sketch reports it" ($o -match "OverConstrained" -and $o -match "over-defining") $o
$o = Tool "sw_check" "{}"
Check "sw_check reports it" ($o -match "SKETCH OverConstrained") $o
Tool "sw_file" '{"action":"close"}' | Out-Null

"== modal dialog guard"
# A modal message box blocks the API call until someone answers it: the guard must answer it within seconds.
$o = Tool "sw_run" '{"code":"int r=swApp.SendMsgToUser2(\"jeannot test dialog\", (int)swMessageBoxIcon_e.swMbWarning, (int)swMessageBoxBtn_e.swMbOkCancel); P(\"answer \"+(swMessageBoxResult_e)r);"}'
Check "dialog cancelled, call returned" ($o -match "answer swMbHitCancel" -and $o -match "pressed") $o

"== simulation (skipped without a Simulation license)"
if ((& $exe --tool sw_addin) -match "Simulation") {
    Tool "sw_file" '{"action":"new","kind":"part","units":"mm"}' | Out-Null
    $o = (& $exe --run (Join-Path $PSScriptRoot "..\examples\simulation-cantilever.cs")) -join "`n"
    $m = [regex]::Match($o, "URES max ([0-9.]+) mm.*von Mises max ([0-9.]+) MPa")
    Check "cantilever matches beam theory (5%)" ($m.Success -and [math]::Abs([double]$m.Groups[1].Value - 0.075) -lt 0.00375 -and [math]::Abs([double]$m.Groups[2].Value - 30) -lt 1.5) $o
    Tool "sw_file" '{"action":"close"}' | Out-Null
}

Remove-Item $tmp -ErrorAction SilentlyContinue
if ($fail) { "$fail failure(s)"; exit 1 } else { "all passed" }
