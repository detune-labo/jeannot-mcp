# Progress window test (no SOLIDWORKS needed; shows the window for a few seconds and presses its buttons via UI Automation).
#   powershell -ExecutionPolicy Bypass -File tests\progress.ps1
param([string]$Exe = (Join-Path $PSScriptRoot "..\bin\jeannot.exe"))
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class JW {
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; } }
"@
$psi = New-Object System.Diagnostics.ProcessStartInfo $Exe
$psi.UseShellExecute = $false; $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true
$psi.StandardOutputEncoding = [Text.Encoding]::UTF8
# Reports of this test go to a temporary folder, not to the user's reports.
$reports = Join-Path ([IO.Path]::GetTempPath()) ("jeannot-test-reports-" + [Guid]::NewGuid().ToString("N"))
$psi.EnvironmentVariables["JEANNOT_REPORTS"] = $reports
# The window remembers where the user put it and its size: keep the user's file as it was.
$posFile = Join-Path $env:LOCALAPPDATA "jeannot\progress-window.txt"
$posSaved = if (Test-Path $posFile) { [IO.File]::ReadAllText($posFile) } else { $null }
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

# The window's handle, waiting until it exists (it is created on its own thread).
function Get-Hwnd {
    $cond = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ProcessIdProperty), $p.Id
    for ($t = 0; $t -lt 50; $t++) {
        $win = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $cond)
        if ($win -and $win.Current.NativeWindowHandle -ne 0) { return [IntPtr]$win.Current.NativeWindowHandle }
        Start-Sleep -Milliseconds 200
    }
    return [IntPtr]::Zero
}
function On-Screen($h) {
    $r = New-Object JW+RECT; [JW]::GetWindowRect($h, [ref]$r) | Out-Null
    $v = [Windows.Forms.SystemInformation]::VirtualScreen
    return ($r.L -ge $v.Left -and $r.T -ge $v.Top -and $r.R -le $v.Right -and $r.B -le $v.Bottom)
}

$p.StandardInput.WriteLine('{"jsonrpc":"2.0","id":0,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}')
$p.StandardOutput.ReadLine() | Out-Null

"== progress"
$o = Call "sw_progress" '{"task":"jeannot test","total":4,"eta_s":40}'
$o = Call "sw_progress" '{"step":2,"text":"second step"}'
Check "step reported" ($o -match "step 2/4" -and $o -match "second step") $o
Start-Sleep -Seconds 2

"== window: taskbar button, on top, minimize / restore"
$h = Get-Hwnd
Check "window exists" ($h -ne [IntPtr]::Zero) ""
$ex = [JW]::GetWindowLong($h, -20)
Check "taskbar button (WS_EX_APPWINDOW, not a tool window)" (($ex -band 0x40000) -ne 0 -and ($ex -band 0x80) -eq 0) ("exstyle 0x{0:X}" -f $ex)
Check "a normal window by default (not always on top)" (($ex -band 0x8) -eq 0) ("exstyle 0x{0:X}" -f $ex)

[JW]::PostMessage($h, 0x112, [IntPtr]0xF020, [IntPtr]::Zero) | Out-Null     # SC_MINIMIZE, as the taskbar button does
Start-Sleep -Milliseconds 800
Check "minimizes" ([JW]::IsIconic($h)) ""
$o = Call "sw_progress" '{"step":3,"text":"third step"}'
Start-Sleep -Milliseconds 1500
Check "stays minimized while the task advances" ([JW]::IsIconic($h)) ""
[JW]::PostMessage($h, 0x112, [IntPtr]0xF120, [IntPtr]::Zero) | Out-Null     # SC_RESTORE
Start-Sleep -Milliseconds 800
Check "restores on screen" ((-not [JW]::IsIconic($h)) -and (On-Screen $h)) ""

"== resizable (texts cut with an ellipsis can be read)"
# Drag the left edge the way a mouse does: button down on the edge, cursor moved, button up (the window reads the cursor).
# SendMessage, not PostMessage: each message is handled before the cursor moves again (a fresh exe can start slowly).
$r = New-Object JW+RECT; [JW]::GetWindowRect($h, [ref]$r) | Out-Null
$w0 = $r.R - $r.L; $h0 = $r.B - $r.T
$saved = [Windows.Forms.Cursor]::Position
$lp = [IntPtr]((60 -shl 16) -bor 2)                                         # client point (2, 60): on the left edge
# The drag moves the real cursor: a person using the mouse at that moment spoils it. Say so, notice it, and try again.
"   (moving the mouse pointer for a second: please do not touch the mouse)"
for ($try = 1; $try -le 3; $try++) {
    [JW]::SetWindowPos($h, [IntPtr]::Zero, $r.L, $r.T, $w0, $h0, 0x0014) | Out-Null   # back to the starting size
    Start-Sleep -Milliseconds 300
    [JW]::SetCursorPos($r.L + 2, $r.T + 60) | Out-Null
    [JW]::SendMessage($h, 0x201, [IntPtr]1, $lp) | Out-Null                 # WM_LBUTTONDOWN
    Start-Sleep -Milliseconds 200
    [JW]::SetCursorPos($r.L - 148, $r.T + 60) | Out-Null
    [JW]::SendMessage($h, 0x200, [IntPtr]1, $lp) | Out-Null                 # WM_MOUSEMOVE
    Start-Sleep -Milliseconds 200
    $moved = [Windows.Forms.Cursor]::Position -ne (New-Object Drawing.Point ($r.L - 148), ($r.T + 60))
    [JW]::SendMessage($h, 0x202, [IntPtr]::Zero, $lp) | Out-Null            # WM_LBUTTONUP
    Start-Sleep -Milliseconds 300
    if (-not $moved) { break }
    "   the mouse was moved during the drag: trying again ($try of 3)"
}
[Windows.Forms.Cursor]::Position = $saved
$r1 = New-Object JW+RECT; [JW]::GetWindowRect($h, [ref]$r1) | Out-Null
Check "dragging the left edge widens it (right edge stays)" ([Math]::Abs(($r1.R - $r1.L) - ($w0 + 150)) -le 3 -and $r1.R -eq $r.R) ("{0}..{1} -> {2}..{3}" -f $r.L, $r.R, $r1.L, $r1.R)
[JW]::SetWindowPos($h, [IntPtr]::Zero, $r1.L, $r1.T - 150, $r1.R - $r1.L, ($r1.B - $r1.T) + 150, 0x0014) | Out-Null     # NOZORDER|NOACTIVATE
Start-Sleep -Milliseconds 1500                                               # one refresh tick: the layout must keep the user's size
$r2 = New-Object JW+RECT; [JW]::GetWindowRect($h, [ref]$r2) | Out-Null
Check "keeps a size given by the user (taller, for the history)" ([Math]::Abs(($r2.B - $r2.T) - ($h0 + 150)) -le 3 -and [Math]::Abs(($r2.R - $r2.L) - ($w0 + 150)) -le 3) ("{0}x{1} -> {2}x{3}" -f $w0, $h0, ($r2.R - $r2.L), ($r2.B - $r2.T))

"== stop"
Check "Stop button pressed" (Press 0) ""
Start-Sleep -Milliseconds 300
$o = Call "sw_docs_search" '{"query":"extrude","n":1}'
Check "next call refused with STOPPED" ($o -match "^STOPPED") $o
$o = Call "sw_docs_search" '{"query":"extrude","n":1}'
Check "the call after that runs" ($o -notmatch "STOPPED") $o
$o = Call "sw_progress" '{"step":3,"text":"resumed"}'
Check "a step after Stop resumes the same task" ($o -match "step 3/4" -and $o -match "resumed" -and $o -notmatch "done") $o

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

"== teach with no reaction: left as a correction by hand"
$t0 = Get-Date
$o = Call "sw_progress" '{"teach":"test: nobody answers","teach_start_s":3}'
$secs = ((Get-Date) - $t0).TotalSeconds
Check "no reaction ends the wait after teach_start_s" ($secs -lt 10 -and $o -match "within 3 s" -and $o -match "correction") "$secs s: $o"
$o = Call "sw_progress" '{"manual":"test: arrange the dimensions"}'
Check "manual adds a correction by hand" ($o -match "Left for a person" -and $o -match "arrange the dimensions") $o
$o = Call "sw_progress" '{"done":true}'
Check "done lists the corrections by hand" ($o -match "Left for a person" -and $o -match "nobody answers" -and $o -match "arrange the dimensions") $o
Check "done returns the task report" ($o -match "Report for the user: (.+\.html)" -and (Test-Path $Matches[1])) $o
$report = $Matches[1]
Check "report lists the corrections by hand" ((Get-Content $report -Raw -Encoding UTF8) -match 'class="manual"[\s\S]*nobody answers[\s\S]*arrange the dimensions') ""
Check "report goes to JEANNOT_REPORTS" ($report.StartsWith($reports)) $report
Check "report shows the agent time between calls" ((Get-Content $report -Raw -Encoding UTF8) -match "tiempo del agente|agent time") ""
Check "copy of the latest report" ((Test-Path (Join-Path $reports "ultimo.html")) -or (Test-Path (Join-Path $reports "latest.html"))) ""

"== finished: waits for OK"
Start-Sleep -Seconds 2
$h = Get-Hwnd
Check "still shown after the task ends" ([JW]::IsWindowVisible($h)) ""
Check "OK button pressed" (Press 0) ""
Start-Sleep -Milliseconds 800
Check "OK hides it" (-not [JW]::IsWindowVisible($h)) ""

"== task, teach and done in one call (a client may send them together)"
$o = Call "sw_progress" '{"task":"one call","total":1,"teach":"test: one call, nobody answers","teach_start_s":3,"done":true}'
Check "the task starts, the request waits, then done writes the report" ($o -match "within 3 s" -and $o -match "Progress: done" -and $o -match "one call, nobody answers" -and $o -match "Report for the user: (.+\.html)") $o
Check "the report is the new task's" ($Matches[1] -match "one-call") $o
Start-Sleep -Seconds 1
Press 0 | Out-Null

$p.StandardInput.Close(); $p.WaitForExit(5000) | Out-Null
Remove-Item $reports -Recurse -Force -ErrorAction SilentlyContinue
if ($posSaved -ne $null) { [IO.File]::WriteAllText($posFile, $posSaved) } else { Remove-Item $posFile -ErrorAction SilentlyContinue }
if ($fail) { "$fail failure(s)"; exit 1 } else { "all passed" }
