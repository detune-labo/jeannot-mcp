# Progress window test (no SOLIDWORKS needed; shows the window for a few seconds and presses its buttons via UI Automation).
#   powershell -ExecutionPolicy Bypass -File tests\progress.ps1
param([string]$Exe = (Join-Path $PSScriptRoot "..\bin\jeannot.exe"))
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$psi = New-Object System.Diagnostics.ProcessStartInfo $Exe
$psi.UseShellExecute = $false; $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true
$psi.StandardOutputEncoding = [Text.Encoding]::UTF8
$p = [Diagnostics.Process]::Start($psi)
$script:id = 0
$fail = 0
function Check($label, $ok, $detail) { if ($ok) { "PASS $label" } else { "FAIL $label`n$detail"; $script:fail++ } }
function Write-Call($name, $argsJson) {
    $script:id++
    $p.StandardInput.WriteLine('{"jsonrpc":"2.0","id":' + $script:id + ',"method":"tools/call","params":{"name":"' + $name + '","arguments":' + $argsJson + '}}')
}
function Read-Reply { return (($p.StandardOutput.ReadLine() | ConvertFrom-Json).result.content | ForEach-Object { $_.text }) -join "`n" }
function Call($name, $argsJson) { Write-Call $name $argsJson; return Read-Reply }
# Buttons are found by position in the window, not by caption (the window follows the UI language).
function Press($index) {
    $root = [Windows.Automation.AutomationElement]::RootElement
    $cond = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ProcessIdProperty), $p.Id
    for ($t = 0; $t -lt 50; $t++) {
        $win = $root.FindFirst([Windows.Automation.TreeScope]::Children, $cond)
        if ($win) {
            $bc = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::Button)
            $buttons = @($win.FindAll([Windows.Automation.TreeScope]::Descendants, $bc) | Where-Object { -not $_.Current.IsOffscreen -and $_.Current.AutomationId -ne "Close" -and $_.Current.BoundingRectangle.Height -gt 20 } | Sort-Object { $_.Current.BoundingRectangle.Left })
            if ($buttons.Count -gt $index) { $buttons[$index].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); return $true }
        }
        Start-Sleep -Milliseconds 200
    }
    return $false
}

$p.StandardInput.WriteLine('{"jsonrpc":"2.0","id":0,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}')
$p.StandardOutput.ReadLine() | Out-Null

"== progress"
$o = Call "sw_progress" '{"task":"jeannot test","total":4,"eta_s":40}'
$o = Call "sw_progress" '{"step":2,"text":"second step"}'
Check "step reported" ($o -match "step 2/4" -and $o -match "second step") $o
Start-Sleep -Seconds 2

"== stop"
Check "Stop button pressed" (Press 0) ""
Start-Sleep -Milliseconds 300
$o = Call "sw_docs_search" '{"query":"extrude","n":1}'
Check "next call refused with STOPPED" ($o -match "^STOPPED") $o
$o = Call "sw_docs_search" '{"query":"extrude","n":1}'
Check "the call after that runs" ($o -notmatch "STOPPED") $o

"== teach (agent asks, user presses Done)"
Write-Call "sw_progress" '{"teach":"test: press Done","teach_wait_s":30}'
Start-Sleep -Seconds 1
Check "Done button pressed" (Press 0) ""
$o = Read-Reply
Check "teach returns the journal" ($o -match "did it by hand" -and $o -match "Recorded since") $o
"   " + (($o -split "`n" | Select-Object -First 3) -join " / ")

"== teach (user offers with the Teach button)"
$o = Call "sw_progress" '{"task":"jeannot test 2","total":2,"step":1}'
Start-Sleep -Seconds 1
Check "Teach button pressed" (Press 1) ""
Start-Sleep -Milliseconds 500
Check "Done button pressed" (Press 0) ""
Start-Sleep -Milliseconds 500
$o = Call "sw_docs_search" '{"query":"extrude","n":1}'
Check "next call carries the [teach] block" ($o -match "\[teach\]") $o
$o = Call "sw_progress" '{"done":true}'

$p.StandardInput.Close(); $p.WaitForExit(5000) | Out-Null
if ($fail) { "$fail failure(s)"; exit 1 } else { "all passed" }
