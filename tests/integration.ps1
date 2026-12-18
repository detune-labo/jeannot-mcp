# Integration test: drives the running SOLIDWORKS (creates new documents and closes them without saving).
#   powershell -ExecutionPolicy Bypass -File tests\integration.ps1
# One Jeannot process (MCP over stdin/stdout) serves the whole run, so the progress window stays open and shows the
# test as a task: one step per section, the tool being run, failures so far. Stop in the window ends the test.
# At the end the window stays with the result until the user presses OK in it (3 min at most); -NoWait closes it at once.
param([string]$Exe = (Join-Path $PSScriptRoot "..\bin\jeannot.exe"), [switch]$NoWait)
$exe = $Exe
$fail = 0
$unknownParams = @()
# every file the tools write goes to one temporary workspace (emptied after each section), reports to a temporary folder
$ws = Join-Path ([IO.Path]::GetTempPath()) ("jeannot-it-ws-" + $PID)
$reports = Join-Path ([IO.Path]::GetTempPath()) "jeannot-it-reports"
New-Item -ItemType Directory -Force $ws, $reports | Out-Null

$psi = New-Object System.Diagnostics.ProcessStartInfo $exe
$psi.UseShellExecute = $false; $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true
$psi.StandardOutputEncoding = [Text.Encoding]::UTF8
$psi.EnvironmentVariables["JEANNOT_WORKSPACE"] = $ws
$psi.EnvironmentVariables["JEANNOT_REPORTS"] = $reports
$server = [Diagnostics.Process]::Start($psi)
$server.BeginErrorReadLine()   # logs: read and dropped, so the pipe never fills up
$stdin = New-Object IO.StreamWriter($server.StandardInput.BaseStream, (New-Object Text.UTF8Encoding($false)))
$stdin.AutoFlush = $true
$rpcId = 0
function Rpc($method, $params) {
    $script:rpcId++
    $stdin.WriteLine('{"jsonrpc":"2.0","id":' + $script:rpcId + ',"method":"' + $method + '","params":' + $params + '}')
    while ($true) {
        $line = $server.StandardOutput.ReadLine()
        if ($line -eq $null) { "FAIL the Jeannot process ended"; exit 1 }
        $j = $line | ConvertFrom-Json
        if ($j.id -eq $script:rpcId) { return $j }
    }
}
Rpc "initialize" '{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"integration-test","version":"1"}}' | Out-Null
$stdin.WriteLine('{"jsonrpc":"2.0","method":"notifications/initialized"}')

function Tool($name, $json) {
    if (-not $json) { $json = "{}" }
    $r = Rpc "tools/call" ('{"name":"' + $name + '","arguments":' + $json + '}')
    $text = (@($r.result.content) | Where-Object { $_.type -eq "text" } | ForEach-Object { $_.text }) -join "`n"
    foreach ($i in @($r.result.content) | Where-Object { $_.type -eq "image" }) { $text += "`n[image] inline.png" }
    # same contract as the console runner: a failed call sets the exit code
    $global:LASTEXITCODE = $(if ($r.result.isError) { 1 } else { 0 })
    if ($text -match "^STOPPED") { "STOPPED by the user in the progress window"; Stop-Test 2 }
    # every parameter used here is a real one: a warning means the tool's list of parameters is missing it
    if ($text -match "has no parameter") { $script:unknownParams += "$name $json" }
    return $text
}
function Check($label, $ok, $detail) { if ($ok) { "PASS $label" } else { "FAIL $label`n$detail"; $script:fail++ } }
$examples = @(Get-ChildItem (Join-Path $PSScriptRoot "..\examples") -Filter *.jsonl)
$sections = 13 + $examples.Count
$section = 0
function Section($title) {
    $script:section++
    "== $title"
    $t = ($title -replace '\s*\(.*$', '') + $(if ($script:fail) { " ($($script:fail) failure(s) so far)" } else { "" })
    Tool "sw_progress" ('{"step":' + $script:section + ',"text":' + ($t | ConvertTo-Json) + '}') | Out-Null
}
function Clear-Ws { Get-ChildItem $ws -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue }
function Stop-Test($code) {
    try { Tool "sw_progress" '{"done":true}' | Out-Null } catch { }
    if (-not $NoWait) {
        # closing the process closes the window: first let the user read the result and press OK
        Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
        $cond = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ProcessIdProperty), $server.Id
        "the result stays in the Jeannot window: press OK there to finish (or wait 3 minutes)"
        $until = (Get-Date).AddMinutes(3)
        while ((Get-Date) -lt $until) {
            $win = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $cond)
            if (-not $win -or $win.Current.IsOffscreen) { break }
            Start-Sleep -Milliseconds 500
        }
    }
    $stdin.Close(); if (-not $server.WaitForExit(15000)) { $server.Kill() }
    Remove-Item $ws -Recurse -Force -ErrorAction SilentlyContinue
    exit $code
}
Tool "sw_progress" ('{"task":"Jeannot integration test","total":' + $sections + ',"eta_s":600}') | Out-Null

Section "sw_image (no SOLIDWORKS needed)"
$imgDir = Join-Path ([IO.Path]::GetTempPath()) ("jeannot-image-test-" + $PID)
New-Item -ItemType Directory -Force $imgDir | Out-Null
Add-Type -AssemblyName System.Drawing
$bm = New-Object System.Drawing.Bitmap 1000, 600
$g = [System.Drawing.Graphics]::FromImage($bm); $g.Clear([System.Drawing.Color]::White)
$g.DrawLine((New-Object System.Drawing.Pen ([System.Drawing.Color]::Black), 3), 100, 300, 900, 300); $g.Dispose()
$png = Join-Path $imgDir "line.png"; $bm.Save($png, [System.Drawing.Imaging.ImageFormat]::Png); $bm.Dispose()
$pj = $png.Replace("\", "\\")
$o = Tool "sw_image" ('{"action":"info","path":"' + $pj + '"}')
Check "info: size" ($o -match "1000 x 600 px") $o
$o = Tool "sw_image" ('{"action":"grid","path":"' + $pj + '","region":[50,250,950,350]}')
Check "grid on a region: one image" ($LASTEXITCODE -eq 0 -and $o -match "\[image\] .+\.png") $o
$o = Tool "sw_image" ('{"action":"calibrate","path":"' + $pj + '","points":[[100,300],[900,300]],"mm":200}')
Check "calibrate: 4 px/mm" ($o -match "scale: 4 px/mm") $o
$o = Tool "sw_image" ('{"action":"measure","path":"' + $pj + '","points":[[100,300],[500,300],[500,600]]}')
Check "measure: 100 mm, then 75 mm, total 175" ($o -match "= 100 mm" -and $o -match "= 75 mm" -and $o -match "total: 175 mm") $o
# A one-page A4 PDF with a 100 mm line, written by hand (PDF units: 1/72 in)
$k = 72 / 25.4; $x1 = [math]::Round(50 * $k, 3); $x2 = [math]::Round(150 * $k, 3); $y = [math]::Round(148.5 * $k, 3)
$stream = "2 w $x1 $y m $x2 $y l S".Replace(",", ".")
$objs = @("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595.276 841.89] /Contents 4 0 R >>",
    "<< /Length $($stream.Length) >>`nstream`n$stream`nendstream")
$sb = New-Object System.Text.StringBuilder; [void]$sb.Append("%PDF-1.4`n"); $offs = @()
for ($i = 0; $i -lt $objs.Count; $i++) { $offs += $sb.Length; [void]$sb.Append("$($i + 1) 0 obj`n$($objs[$i])`nendobj`n") }
$xref = $sb.Length
[void]$sb.Append("xref`n0 $($objs.Count + 1)`n0000000000 65535 f `n")
foreach ($o2 in $offs) { [void]$sb.Append(("{0:D10} 00000 n `n" -f $o2)) }
[void]$sb.Append("trailer`n<< /Size $($objs.Count + 1) /Root 1 0 R >>`nstartxref`n$xref`n%%EOF`n")
$pdf = Join-Path $imgDir "line.pdf"; [IO.File]::WriteAllText($pdf, $sb.ToString(), [Text.Encoding]::ASCII)
$fj = $pdf.Replace("\", "\\")
$o = Tool "sw_image" ('{"action":"info","path":"' + $fj + '"}')
Check "pdf: rendered, A4 found" ($LASTEXITCODE -eq 0 -and $o -match "pages 1" -and $o -match "\(A4\)") $o
# the line is 100 mm on the paper: find its ends in the rendered page and measure with the paper scale
$m = [regex]::Match($o, "page 1: (\d+) x (\d+) px"); $w = [int]$m.Groups[1].Value
$o = Tool "sw_image" ('{"action":"measure","path":"' + $fj + '","points":[[' + ($w * 50 / 210) + ',0],[' + ($w * 150 / 210) + ',0]]}')
Check "pdf: paper scale gives 100 mm" ($o -match "= 100 mm") $o
$o = Tool "sw_image" ('{"action":"view","path":"' + $fj + '","page":2}')
Check "pdf: page out of range is explained" ($LASTEXITCODE -ne 0 -and $o -match "has 1 page") $o
$bad = Join-Path $imgDir "broken.pdf"; [IO.File]::WriteAllText($bad, "%PDF-1.4`nnot a pdf", [Text.Encoding]::ASCII)
$o = Tool "sw_image" ('{"action":"info","path":"' + $bad.Replace("\", "\\") + '"}')
Check "pdf: a broken file is reported, not hung on" ($LASTEXITCODE -ne 0 -and $o -match "Could not render the PDF page") $o
# the renderer runs in a child process that must always end (a normal exit after Windows.Data.Pdf hangs for good)
Start-Sleep -Milliseconds 500
$left = @(Get-CimInstance Win32_Process -Filter "Name = 'jeannot.exe'" | Where-Object { $_.CommandLine -match "--pdf-page" -and $_.CommandLine -match [regex]::Escape($imgDir) })
Check "pdf: no renderer process left behind" ($left.Count -eq 0) ("left: " + ($left | ForEach-Object { $_.ProcessId }))
# calibrations of the test files are not kept
$sf = Join-Path $env:LOCALAPPDATA "jeannot\image-scales.txt"
if (Test-Path $sf) { $keep = @(Get-Content $sf -Encoding UTF8 | Where-Object { $_ -notlike "*jeannot-image-test-*" }); [IO.File]::WriteAllLines($sf, [string[]]$keep) }
Remove-Item $imgDir -Recurse -Force -ErrorAction SilentlyContinue

foreach ($f in $examples) {
    Section "$($f.Name)"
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
    Tool "sw_file" '{"action":"close","discard":true}' | Out-Null
}

Section "selection by shape (plate 80x50x12 with a bore of 20; independent of the template's orientation)"
foreach ($line in Get-Content (Join-Path $PSScriptRoot "..\examples\plate-with-bore.jsonl") | Select-Object -First 3) {
    $c = $line | ConvertFrom-Json; Tool $c.tool ($c.args | ConvertTo-Json -Depth 20 -Compress) | Out-Null
}
function Count($sel) { Tool "sw_call" ('{"target":"doc/SelectionManager","method":"GetSelectedObjectCount2","args":{"Mark":-1},"select":' + $sel + '}') }
$o = Count '[{"face":"cylinder","diameter":20}]'
Check "the bore by its diameter" ($o -match "-> 1") $o
$o = Count '[{"edge":"circle","diameter":"20mm","all":true}]'
Check "its two circular edges (all)" ($o -match "-> 2") $o
$o = Count '[{"face":"plane"}]'
Check "ambiguous: the 6 planes are listed" ($o -match "6 faces of type plane match" -and ([regex]::Matches($o, "(?m)^\s+\d+\. plane")).Count -eq 6) $o
$o = Count '[{"face":"plane","largest":true},{"face":"plane","smallest":true}]'
Check "largest + smallest" ($o -match "-> 2") $o
# the bore's axis is the extrusion direction: its two end faces have that normal, one each way
$axis = [regex]::Match((Count '[{"face":"plane","nth":99}]'), "plane normal ([+-][XYZ]) offset 0").Groups[1].Value
$o = Count ('[{"face":"plane","normal":"' + $axis + '","offset":0},{"face":"plane","normal":"' + $axis.Replace("+", "#").Replace("-", "+").Replace("#", "-") + '","offset":12}]')
Check "both end faces by normal and offset" ($axis -ne "" -and $o -match "-> 2") $o
$o = Count '[{"face":"cylinder","diameter":21}]'
Check "nothing matches: says so" ($o -match "no faces of type cylinder, .{1,3}21mm found") $o
$o = Tool "sw_file" '{"action":"close"}'
Check "close: a document never saved is not closed without discard:true" ($LASTEXITCODE -ne 0 -and $o -match "NOT closed: unsaved changes") $o
$o = Tool "sw_file" '{"action":"close","discard":true}'
Check "close with discard:true closes it and says what was lost" ($o -match "changes discarded \(discard:true\)") $o

Section "sw_dimxpert (a turned disc, diameter 60 x 10 with a bore of 20, saved in a temporary workspace)"
Tool "sw_file" '{"action":"new","kind":"part","units":"mm"}' | Out-Null
Tool "sw_sketch" '{"entities":[{"id":"o","circle":[0,0,30]},{"id":"i","circle":[0,0,10]}],"relations":[["coincident","o.center","origin"]],"dims":[{"of":["o"],"value":60},{"of":["i"],"value":20}],"name":"Disc"}' | Out-Null
Tool "sw_call" '{"target":"doc/FeatureManager","method":"FeatureExtrusion3","select":[{"name":"Disc"}],"args":{"Sd":true,"T1":"swEndCondBlind","D1":"10mm","Merge":true,"UseFeatScope":true,"UseAutoSelect":true}}' | Out-Null
$o = Tool "sw_file" '{"action":"save","path":"disc.SLDPRT"}'
Check "saved in the temporary workspace" ($o -match [regex]::Escape($ws)) $o
# paths that try to leave the workspace are refused, however they are written
foreach ($bad in @('..\\..\\escape.step', 'sub\\..\\..\\escape.step', '\\\\localhost\\c$\\escape.step', 'C:\\Windows\\Temp\\escape.step')) {
    $o = Tool "sw_file" ('{"action":"save","copy":true,"path":"' + $bad + '"}')
    Check "a path outside the workspace is refused: $bad" ($LASTEXITCODE -ne 0 -and $o -match "Refused") $o
}
# exports: options used, checked after writing
$o = Tool "sw_file" '{"action":"save","path":"disc.step","step_ap":214}'
Check "STEP export: AP214 used and the file reopened with the same volume" ($LASTEXITCODE -eq 0 -and $o -match "STEP AP214" -and $o -match "verified: 1 solid") $o
$o = Tool "sw_file" '{"action":"save","path":"disc242.step","step_ap":242}'
Check "STEP AP242 refused with the reason (MBD add-in)" ($LASTEXITCODE -ne 0 -and $o -match "MBD") $o
$o = Tool "sw_file" '{"action":"save","path":"disc.dxf"}'
Check "a part to DXF: says flat pattern or drawing" ($LASTEXITCODE -ne 0 -and $o -match "flat pattern") $o
$o = Tool "sw_file" '{"action":"save","path":"disc_2025.SLDPRT","version":2025}'
Check "part saved as a copy for 2025, version read back" ($LASTEXITCODE -eq 0 -and $o -match "version read back: 18000" -and (Test-Path (Join-Path $ws "disc_2025.SLDPRT"))) $o
$o = Tool "sw_file" '{"action":"save","path":"disc_2023.SLDPRT","version":2023}'
Check "a release it cannot write: refused, no file left" ($LASTEXITCODE -ne 0 -and -not (Test-Path (Join-Path $ws "disc_2023.SLDPRT"))) $o
$o = Tool "sw_file" '{"action":"save","path":"disc.SLDPRT","version":2024}'
Check "an older release never overwrites the open file" ($LASTEXITCODE -ne 0 -and $o -match "another name") $o
# material: SetMaterialPropertyName2 ignores, without error, a name not in the UI language; sw_call checks it
$o = Tool "sw_call" '{"method":"SetMaterialPropertyName2","args":{"ConfigName":"","Database":"SOLIDWORKS Materials","Name":"AISI 1020 Steel, Cold Rolled"}}'
Check "material by its English name: applied and read back" ($LASTEXITCODE -eq 0 -and $o -match "^material: AISI 1020") $o
$o = Tool "sw_call" '{"method":"SetMaterialPropertyName2","args":{"ConfigName":"","Database":"SOLIDWORKS Materials","Name":"Acero SAE 1020 inventado"}}'
Check "material not in the databases: fails with the closest names" ($LASTEXITCODE -ne 0 -and $o -match "Closest: .*1020") $o
$o = Tool "sw_call" '{"method":"SetMaterialPropertyName2","args":{"ConfigName":"","Database":"SOLIDWORKS Materials","Name":"6061-T6 (SS)"}}'
Check "material with a library suffix: warns to write the designation in the Material property" ($LASTEXITCODE -eq 0 -and $o -match "ends in '\(SS\)'" -and $o -match "custom property Material") $o
$o = Tool "sw_call" '{"method":"SetMaterialPropertyName2","args":{"ConfigName":"","Database":"SOLIDWORKS Materials","Name":"AISI 1020"}}'
Check "material without a suffix: no warning" ($LASTEXITCODE -eq 0 -and -not ($o -match "NOTE:")) $o
# the active document changed between calls by something other than a tool (here another Jeannot process): tools that
# modify refuse, tools that read go on with a warning
$newJson = '{"action":"new","kind":"part","units":"mm"}'
& $exe --tool sw_file ($newJson -replace '"', '\"') 2>&1 | Out-Null
$o = Tool "sw_tree" '{}'
Check "active document changed: a read-only tool warns" ($LASTEXITCODE -eq 0 -and $o -match "WARNING the active document changed") $o
$o = Tool "sw_sketch" '{"entities":[{"id":"c","circle":[0,0,5]}],"name":"Stray"}'
Check "active document changed: a tool that modifies refuses" ($LASTEXITCODE -ne 0 -and $o -match "^Not run: the active document changed") $o
Tool "sw_file" '{"action":"close","discard":true}' | Out-Null
$o = Tool "sw_tree" '{}'
Check "after sw_file the tools go on without a warning" ($LASTEXITCODE -eq 0 -and $o -notmatch "WARNING the active document") $o
$o = Tool "sw_call" '{"method":"NoSuchMethodHere"}'
Check "an error says what to do next" ($LASTEXITCODE -ne 0 -and $o -match "sw_api_reflect") $o
$o = Tool "sw_file" '{"action":"info","path":"disc.SLDPRT"}'
Check "sw_file info: the file's version against the installed SOLIDWORKS, without opening it" ($o -match "file format \d+ \(SOLIDWORKS ~\d{4}\)" -and $o -match "opens normally") $o
# a project's own configuration (JEANNOT_CONFIG in its MCP registration): its workspace and its read-only folders
$cfgDir = Join-Path $ws "project"; New-Item -ItemType Directory -Force (Join-Path $cfgDir "out"), (Join-Path $cfgDir "submissions\student1") | Out-Null
'{"workspace":"out","readOnly":["submissions"]}' | Set-Content (Join-Path $cfgDir "jeannot.config.json") -Encoding ASCII
$env:JEANNOT_CONFIG = Join-Path $cfgDir "jeannot.config.json"
$o = & $exe --tool sw_status 2>&1 | Out-String
# Windows PowerShell drops the double quotes of an argument given to a program: escaped
$saveJson = '{"action":"save","copy":true,"path":' + ((Join-Path $cfgDir "submissions\student1\x.step") | ConvertTo-Json) + '}'
$o2 = & $exe --tool sw_file ($saveJson -replace '"', '\"') 2>&1 | Out-String
Remove-Item Env:\JEANNOT_CONFIG
Check "JEANNOT_CONFIG: the project's workspace and read-only folders are used" ($o -match [regex]::Escape((Join-Path $cfgDir "out"))) $o
Check "JEANNOT_CONFIG: nothing is written in a subfolder of a read-only folder" ($o2 -match "Refused: .* read-only folder") $o2
$o = Tool "sw_call" '{"target":"doc/SelectionManager","method":"GetSelectedObjectCount2","args":[-1]}'
Check "sw_call: args as a list are named after the parameters, in order" ($o -match "-> \d" -and $o -notmatch "Give args") $o
$o = Tool "sw_feature" '{"type":"swFmChamfer"}'
Check "sw_feature chamfer: refused with the exact Insert method to call" ($LASTEXITCODE -ne 0 -and $o -match "InsertFeatureChamfer") $o
$o = Tool "sw_sketch" '{"face":[{"face":"plane","largest":true}],"units":"mm","name":"OnFace","entities":[{"id":"c","circle":[0,0,25]}],"relations":[["coincident","c.center","origin"]],"dims":[{"of":["c"],"value":50}]}'
Check "sw_sketch on a face chosen by shape" ($o -match "OnFace: FullyConstrained") $o
$o = Tool "sw_dimxpert" '{"action":"defaults","flatness":0.02,"perpendicularity":0.05,"runout":0.04}'
Check "defaults" ($o -match "flatness = 0.02" -and $o -match "runout = 0.04") $o
# as an MCP client sends them: as text (they used to be taken as meters: 0.05 -> 50)
$o = Tool "sw_dimxpert" '{"action":"defaults","flatness":"0.02","perpendicularity":"0.05","runout":"0.04","secondary_plane":"0.1"}'
Check "defaults given as text are document units" ($o -match "perpendicularity = 0.05" -and $o -match "runout = 0.04" -and $o -match "secondary_plane = 0.1" -and $o -notmatch "has no parameter") $o
$o = Tool "sw_dimxpert" '{"action":"datum","label":"A","select":[{"face":"plane","largest":true}]}'
Check "datum A on a plane" ($o -match "datum A created" -and $o -match "no DimXpert problems") $o
$o = Tool "sw_dimxpert" '{"action":"scheme","type":"turned","select":[{"face":"plane","largest":true},{"face":"cylinder","diameter":20}]}'
Check "turned scheme" ($o -match "annotation\(s\) created" -and $o -match "no DimXpert problems") $o
Check "a datum on a cylinder asks for the leader Dimension (teach)" ($o -match "datum B is on a cylinder" -and $o -match "sw_progress teach=") $o
$o = Tool "sw_dimxpert" '{"action":"scheme","type":"turned","select":[{"face":"plane","largest":true},{"face":"cylinder","diameter":20}]}'
Check "a second scheme is refused" ($LASTEXITCODE -ne 0 -and $o -match "duplicates") $o
$o = Tool "sw_dimxpert" '{"action":"size","dims":[{"nominal":60,"limits":[59.9,60]},{"nominal":20,"limits":[20,20.13]}]}'
Check "limits on the diameters" ($o -match "60/59.9" -and $o -match "20.13/20") $o
Tool "sw_file" '{"action":"save"}' | Out-Null
Tool "sw_file" '{"action":"close","discard":true}' | Out-Null
Tool "sw_file" '{"action":"open","path":"disc.SLDPRT"}' | Out-Null
$o = Tool "sw_dimxpert" '{"action":"list"}'
Check "after reopening: datums, frames with defaults, limits, nothing dangling" ($o -match "datum A" -and $o -match "datum B" -and $o -match "GTOL-FLAT> 0.02" -and $o -match "GTOL-SRUN> 0.04 A B" -and $o -match "60 limits 60/59.9" -and $o -notmatch "DANGLING" -and $o -match "no DimXpert problems") $o
$o = Tool "sw_dimxpert" '{"action":"frame"}'
Check "frame in the part is refused with the ways out (defaults, teach), never the drawing" ($LASTEXITCODE -ne 0 -and $o -match "defaults" -and $o -match "teach=" -and $o -match "Never draw it on the drawing") $o
$o = Tool "sw_dimxpert" '{"action":"views"}'
Check "views lists the annotation views and what is in them" ($o -match "annotation view 1: looks along" -and $o -match "datum A") $o
# datum A (the disc's face, normal along the axis) moves into the view that shows that face edge-on, not into the one looking at it
$o = Tool "sw_dimxpert" '{"action":"views","move":["A"],"to":"right"}'
Check "views move: datum A to the right annotation view" ($o -match "moved 1 of 1 to annotation view \d+ \('right'\)" -and $o -match "= 'right' view, \d+ DimXpert annotation\(s\)[^\n]*(\r?\n  [^\n]*)*\r?\n  datum A") $o
$o = Tool "sw_dimxpert" '{"action":"views","move":["TXD2"],"to":"right"}'
Check "views move: what SOLIDWORKS keeps (a diameter) is said, nothing claimed" ($LASTEXITCODE -ne 0 -and $o -match "nothing moved" -and $o -match "edge-on") $o
$o = Tool "sw_dimxpert" '{"action":"views","move":["Z"],"to":"front"}'
Check "views move: an unknown annotation is refused" ($LASTEXITCODE -ne 0 -and $o -match "nothing to move") $o
$o = Tool "sw_dimxpert" '{"action":"delete","items":[{"type":"CircularRunout"}]}'
Check "delete by type: the runout goes" ($o -match "deleted .+ \(GeoTol_CircularRunout\)" -and $o -notmatch "NOT deleted") $o
$o = Tool "sw_dimxpert" '{"action":"delete","items":[{"type":"DistanceBetween","nominal":99}]}'
Check "delete: nothing matching is refused, nothing deleted" ($LASTEXITCODE -ne 0 -and $o -match "nothing matches") $o
$o = Tool "sw_dimxpert" '{"action":"clean"}'
Check "clean deletes and saves" ($o -match "deleted \d+ annotation" -and $o -match "saved ") $o
Tool "sw_file" '{"action":"close","discard":true}' | Out-Null
Clear-Ws

Section "sw_toolbox (ISO 4014 M6x30 and M8x40 in one file, a configuration each, in a temporary workspace)"
$o = Tool "sw_toolbox" '{"action":"browse","query":"4014"}'
$tbData = ($LASTEXITCODE -eq 0)
if (-not $tbData) { "SKIP Toolbox data not found: $o" } else {
    $o = Tool "sw_toolbox" '{"action":"sizes","standard":"ISO","part":"4014"}'
    Check "sizes of ISO 4014" ($o -match "M6, M8, M10") $o
    $o = Tool "sw_toolbox" '{"action":"make","standard":"ISO","part":"4014","size":"M6","Length":25}'
    Check "a length the standard does not have is refused with the choices" ($LASTEXITCODE -ne 0 -and $o -match "Choices: 30, 35") $o
    $o = Tool "sw_toolbox" '{"action":"make","standard":"ISO","part":"4014","size":"M6","Length":30}'
    Check "choices left open are all asked for at once, none taken by default" ($LASTEXITCODE -ne 0 -and $o -match "no default is taken" -and $o -match "Thread Length: 18" -and $o -match "Thread Display: Cosmetic") $o
    $o = Tool "sw_toolbox" '{"action":"make","standard":"ISO","part":"4014","size":"M6","Length":30,"options":{"Thread Length":18,"Thread Display":"Cosmetic"}}'
    Check "M6x30: copy of the master, box 34 x 11.547 x 10, thread length 18" ($o -match "copied the master" -and $o -match "box 34 x 11.547 x 10" -and $o -match "Thread_nom@BodySke = 18" -and $o -match [regex]::Escape($ws)) $o
    Check "the description follows the UI language (hexagon head bolt)" ($o -match "\((Hexagon head bolt|Tornillo de cabeza hexagonal) ISO 4014 - M6 x 30") $o
    $o = Tool "sw_toolbox" '{"action":"make","standard":"ISO","part":"4014","size":"M6","Length":37,"custom":true,"options":{"Thread Length":18,"Thread Display":"Cosmetic"}}'
    Check "custom:true: a non-standard length, its own configuration, marked" ($o -match "NON-STANDARD \(custom:true\): Length 37" -and $o -match "M6 x 37 .*(non-standard|fuera de norma)" -and $o -match "box 41 x") $o
    $o = Tool "sw_toolbox" '{"action":"make","standard":"ISO","part":"4014","size":"M8","Length":40,"options":{"Thread Length":22,"Thread Display":"Cosmetic"}}'
    Check "M8x40 in the same file: box 45.3 x 15.011 x 13, 3 configurations" ($o -notmatch "copied" -and $o -match "box 45.3 x 15.011 x 13" -and $o -match "configurations: [^,\n]+, [^,\n]+, [^,\n]+$") $o
    $o = Tool "sw_check" '{}'
    Check "the part has no problems" ($o -match "no problems") $o
    Tool "sw_file" '{"action":"close","discard":true}' | Out-Null
    $o = Tool "sw_toolbox" '{"action":"sizes","standard":"ISO","part":"Radial Ball  ISO 15","Bore":25,"OD":47}'
    Check "bearing sizes filtered by bore and OD (1025 = 25 x 47 x 12)" ($o -match "1025: Bore 25, OD 47, Thickness 12") $o
    $o = Tool "sw_toolbox" '{"action":"sizes","standard":"ISO","part":"Radial Ball  ISO 15","options":{"Bore":25,"OD":47}}'
    Check "the same filter under options (as make takes choices)" ($o -match "1025: Bore 25, OD 47, Thickness 12") $o
    $o = Tool "sw_toolbox" '{"action":"make","standard":"ISO","part":"Radial Ball  ISO 15","size":"1025","Display":"Detailed","Cage":"Add cage"}'
    Check "bearing: conditions evaluated, detailed balls on, box 12 x 47 x 47" ($o -match "features on: BallDetailed" -and $o -match "off: BallsSimplified" -and $o -notmatch '\$IF\$' -and $o -match "box 12 x 47 x 47") $o
    $bear = $o
    $o = Tool "sw_check" "{}"
    Check "the master's own under-defined sketch is reported apart, not as a problem" ($o -match "OK: no problems found" -and $o -match "not counted: .*Clipboard.* Toolbox master") $o
    Check "bearing: the races are bodies of their own, the balls are named rolling elements" ($bear -match "races .*InnerRace.* made as bodies of their own; rolling elements: \w+") $bear
    # without a cage the balls touch nothing once the races are apart: their feature pattern left one ball (11/12)
    $o = Tool "sw_toolbox" '{"action":"make","standard":"ISO","part":"Radial Ball  ISO 15","size":"1025","Display":"Detailed","Cage":"No cage","path":"Toolbox/Bearing no cage.SLDPRT"}'
    Check "bearing without cage: the balls' pattern made again as a body pattern" ($o -match "rolling elements patterned as bodies: BallsDetailed" -and $o -notmatch "rebuild errors") $o
    $o = Tool "sw_measure" '{}'
    Check "bearing without cage: 2 races + 14 balls as solid bodies" ($o -match "solid bodies 16\b") $o
    $o = Tool "sw_check" '{}'
    Check "bearing without cage: no rebuild error (the master's equations drive the new pattern)" ($o -match "OK: no problems found") $o
    $o = Tool "sw_toolbox" '{"action":"make","standard":"ISO","part":"Radial Ball  ISO 15","size":"1025","Display":"Detailed","Cage":"No cage","path":"Toolbox/Bearing no cage.SLDPRT"}'
    Check "the same size made again reuses its configuration (it failed with rebuild errors)" ($o -match "updated configuration" -and $o -notmatch "rebuild errors") $o
    # a section through two balls (centres at y = +-18, z = 0): the races hatched, the balls not (ISO/IRAM)
    $bp = [regex]::Match($bear, 'saved (.+?\.SLDPRT)').Groups[1].Value
    Tool "sw_drawing" ('{"action":"new","size":"A4","scale":"2:1","model":' + ($bp | ConvertTo-Json) + ',"views":[{"view":"front","at":[100,200]}]}') | Out-Null
    $o = Tool "sw_drawing" '{"action":"section","from":1,"line":"horizontal","at":[100,110]}'
    Check "bearing section: the balls are not hatched, the races are" ($o -match "rolling elements not hatched: .+ 2 face\(s\)" -and $o -match " 4 hatched face") $o
    $o = Tool "sw_toolbox" '{"action":"make","standard":"ISO","part":"7089","size":"6","Property Class":"200 HV"}'
    Check "washer size 6 is the M6 one (12 x 1.6), not the one whose OD is 6" ($o -match "Washer ISO 7089 - 6" -and $o -match "box 1.6 x 12 x 12") $o
    Tool "sw_file" '{"action":"close","all":true,"discard":true}' | Out-Null
    # an assembly of bolt and nut: inserted by sw_toolbox, then a section without the bolt's hatch, a BOM and balloons
    Tool "sw_file" '{"action":"new","kind":"assembly","units":"mm"}' | Out-Null
    Tool "sw_file" '{"action":"save","path":"bolted.SLDASM"}' | Out-Null
    $o = Tool "sw_toolbox" '{"action":"make","standard":"ISO","part":"4014","size":"M8","Length":40,"Thread Length":22,"Thread Display":"Cosmetic","assembly":"bolted"}'
    $o2 = Tool "sw_toolbox" '{"action":"make","standard":"ISO","part":"4032","size":"M8","Finish":"Washer-face","Thread Display":"Cosmetic","assembly":"bolted"}'
    Check "bolt and nut inserted into the assembly with their configuration" ($o -match "inserted as" -and $o2 -match "inserted as") ($o + "`n" + $o2)
    Check "the first component (the base) is fixed, the next one floats" ($o -match "fixed \(first component" -and $o2 -match "floating") ($o + "`n" + $o2)
    Tool "sw_file" '{"action":"activate","path":"bolted.SLDASM"}' | Out-Null
    # place the nut with mates found by shape: on the bolt's axis, its bearing face 25 mm from the head's
    $o = Tool "sw_mate" '{"action":"add","type":"concentric","a":{"face":"cylinder","diameter":8,"component":"Hexagon head bolt ISO 4014-1"},"b":{"face":"cylinder","diameter":6.8,"component":"Hexagon nut ISO 4032-1"},"name":"Nut axis"}'
    Check "concentric mate between the bolt and the nut" ($o -match "mate Nut axis: concentric" -and $o -notmatch "OVER") $o
    $o = Tool "sw_mate" '{"action":"add","type":"distance","distance":25,"a":{"face":"plane","normal":"+X","offset":-17.35,"component":"Hexagon head bolt ISO 4014-1"},"b":{"face":"plane","normal":"-X","largest":true,"component":"Hexagon nut ISO 4032-1"},"name":"Grip"}'
    Check "distance mate: the nut is still free to turn on the bolt" ($o -match "mate Grip: distance .* = 25" -and $o -match "ISO 4032-1: under-defined") $o
    $o = Tool "sw_check" '{"interference":true}'
    Check "no interference; the thread overlap is a fastener interference" ($o -match "no interferences" -and $o -match "fastener interferences .*: 1 pair") $o
    $o = Tool "sw_mate" '{"action":"add","type":"coincident","a":{"face":"plane","normal":"+X","offset":-17.35,"component":"Hexagon head bolt ISO 4014-1"},"b":{"face":"plane","normal":"-X","largest":true,"component":"Hexagon nut ISO 4032-1"},"name":"Bad"}'
    Check "a mate that over-defines is named, with the one it conflicts with" ($o -match "OVER-DEFINED by: mate Bad" -and $o -match "in conflict: Grip") $o
    $o = Tool "sw_mate" '{"action":"delete","name":"Bad"}'
    Check "deleting it leaves the assembly sound" ($o -match "deleted Bad" -and $o -notmatch "OVER-DEFINED|ERROR") $o
    Tool "sw_file" '{"action":"save"}' | Out-Null
    Tool "sw_drawing" '{"action":"new","size":"A3","scale":"2:1","model":"bolted.SLDASM","views":[{"view":"front","at":[280,170]}]}' | Out-Null
    $o = Tool "sw_drawing" '{"action":"section","from":1,"label":"A","at":[120,170]}'
    Check "section scope: the bolt and the nut (fasteners, IsFastener from sw_toolbox) are not cut" ($o -match "not cut: fasteners" -and $o -match " 0 hatched face") $o
    $o = Tool "sw_drawing" '{"action":"section","from":1,"label":"B","at":[120,60],"fasteners":false,"exclude":["ISO 4032"]}'
    Check "section scope: exclude= leaves the nut uncut, the bolt is cut" ($o -match "not cut: no fasteners, Hexagon nut ISO 4032-1" -and $o -match "[1-9]\d* hatched face") $o
    $o = Tool "sw_drawing" '{"action":"nohatch","view":3,"components":["ISO 4014"]}'
    Check "nohatch: the bolt unhatched" ($o -match "unhatched in .*Hexagon head bolt ISO 4014-1 \d+ face") $o
    $o = Tool "sw_drawing" '{"action":"bom","view":1}'
    Check "BOM: 2 rows with the Toolbox descriptions" ($o -match "BOM with 2 row" -and $o -match "(Hexagon head bolt|Tornillo de cabeza hexagonal) ISO 4014 - M8 x 40" -and $o -match "(Hexagon nut|Tuerca hexagonal) ISO 4032 - M8") $o
    Check "BOM: on the title block, header at the bottom (ISO 7573)" ($o -match "on the title block .* header at the bottom") $o
    $o = Tool "sw_drawing" '{"action":"bom","view":1}'
    $n = Tool "sw_run" '{"code":"P(\"tables \"+Sw.Features(doc).Count(f=>f.GetTypeName2()==\"BomFeat\"));"}'
    Check "BOM: a second call replaces the list, no second table" ($o -match "replaced the parts list" -and $n -match "tables 1") ($o + "`n" + $n)
    $o = Tool "sw_drawing" '{"action":"balloons","view":1}'
    Check "balloons: one per part" ($o -match "^2 balloon") $o
    $o = Tool "sw_drawing" '{"action":"balloons","view":1}'
    Check "balloons compares with the parts list's rows (read from the BOM feature)" ($o -match "the BOM has 2 rows") $o
    Tool "sw_file" '{"action":"close","all":true,"discard":true}' | Out-Null
    Clear-Ws
}

Section "sw_drawing (the disc with DimXpert on an A3 sheet: view, section, imported annotations, frame, datum, PDF)"
Tool "sw_file" '{"action":"new","kind":"part","units":"mm"}' | Out-Null
Tool "sw_sketch" '{"entities":[{"id":"o","circle":[0,0,30]},{"id":"i","circle":[0,0,10]}],"relations":[["coincident","o.center","origin"]],"dims":[{"of":["o"],"value":60},{"of":["i"],"value":20}],"name":"Disc"}' | Out-Null
Tool "sw_call" '{"target":"doc/FeatureManager","method":"FeatureExtrusion3","select":[{"name":"Disc"}],"args":{"Sd":true,"T1":"swEndCondBlind","D1":"10mm","Merge":true,"UseFeatScope":true,"UseAutoSelect":true}}' | Out-Null
Tool "sw_file" '{"action":"save","path":"disc.SLDPRT"}' | Out-Null
Tool "sw_dimxpert" '{"action":"datum","label":"A","select":[{"face":"plane","largest":true}]}' | Out-Null
Tool "sw_dimxpert" '{"action":"scheme","type":"turned","select":[{"face":"plane","largest":true},{"face":"cylinder","diameter":20}]}' | Out-Null
Tool "sw_file" '{"action":"save"}' | Out-Null
$o = Tool "sw_drawing" '{"action":"new","size":"A3","scale":"1:1","model":"disc.SLDPRT","views":[{"view":"front","at":[250,170]}]}'
Check "new A3 sheet at 1:1 with the front view centred at 250,170" ($o -match "scale 1:1, first angle, format a3 - iso" -and $o -match "centre 250, 170") $o
Check "views made at the scale asked for (no automatic rescale of the sheet)" ($o -match "scale 1:1 \(sheet\)" -and $o -notmatch "WARNING the sheet changed") $o
Check "a standard view shows hidden edges dashed (IRAM)" ($o -match "hidden edges dashed" -and $o -notmatch "NOT applied") $o
# "from" is typed as text in the schema: an MCP client sends the view number as "1"
$o = Tool "sw_drawing" '{"action":"section","from":"1","line":"vertical","label":"A","at":[120,170]}'
Check "section A-A through the axis, centred at 120,170, hatched" ($o -match "section A-A" -and $o -match "centre 120, 170" -and $o -match "[1-9]\d* hatched") $o
Check "a section shows no hidden edges (IRAM)" ($o -match "no hidden edges" -and $o -notmatch "NOT applied") $o
# first angle: the arrows (tail -> head on the cutting line) point to the side where the section lies
$o = Tool "sw_run" '{"code":"var dw=(DrawingDoc)doc; foreach(object so in (object[])dw.GetViews()) foreach(object vo in (object[])so){ var v=(View)vo; if(v.Type!=2) continue; var s=(DrSection)v.GetSection(); var ai=(double[])s.GetArrowInfo(); var ol=(double[])v.GetOutline(); double cx=(ol[0]+ol[2])/2, cy=(ol[1]+ol[3])/2; double d=(ai[3]-ai[0])*(cx-ai[3])+(ai[4]-ai[1])*(cy-ai[4]); output.WriteLine(d>0?\"ARROWS TO THE SECTION\":\"ARROWS AWAY\"); }"}'
Check "first angle: the section lies where its arrows point" ($o -match "ARROWS TO THE SECTION" -and $o -notmatch "ARROWS AWAY") $o
$o = Tool "sw_drawing" '{"action":"annotations"}'
Check "DimXpert import reports how many of the model's annotations came in, and why not the rest" ($o -match "DimXpert: \d+ of 8 model annotations" -and ($o -match "DimXpert: 8 of 8" -or $o -match "looks along")) $o
Check "when some stay out, it names the standard view that would take them" ($o -match "DimXpert: 8 of 8" -or $o -match "the '(front|top|right|back|bottom|left)' standard view of this model looks that way") $o
$o = Tool "sw_drawing" '{"action":"annotations","source":"model","dims":[60,20,10,99]}'
Check "model dimensions inserted" ($o -match "Vista[^:]*: [1-9]\d* annotation\(s\) added") $o
Check "dims filter keeps the values asked for and names the missing one" ($o -match "dims filter: kept .*60" -and $o -match "NOT found: 99") $o
Check "the section just made gets its model dimensions (the 10 is only there)" ($o -match "kept [^;]*\b10\b") $o
Check "the hidden-face check runs on the imported dimensions" ($o -notmatch "hidden-face check skipped|Exception") $o
$o = Tool "sw_drawing" '{"action":"arrange","view":1}'
Check "dimensions arranged" ($o -match "dimension\(s\) arranged" -and $o -notmatch "NOT arranged") $o
$o = Tool "sw_drawing" '{"action":"frame","view":1,"symbol":"perpendicularity","tol":"0.08","diameter":true,"mmc":true,"datums":["A"],"dim":20,"at":[300,230]}'
Check "frame on the dimension 20 (picked on its own lines), with a leader" ($o -match "frame perpendicularity 0,08 A" -and $o -match "no dangling") $o
Check "frame: where it landed is said" ($o -match " at \d+(\.\d+)?, \d+(\.\d+)?" -and $o -notmatch "WARNING (?!frame \S+ in '[^']+' is drawn on the drawing)") $o
Check "frame drawn on a part's drawing: flagged as having no link to the part, with the way to make it in the part" ($o -match "WARNING frame perpendicularity in '[^']+' is drawn on the drawing: no link to the part" -and $o -match "teach=") $o
$o = Tool "sw_drawing" '{"action":"frame","view":1,"symbol":"flatness","tol":"0.07","dim":60}'
Check "frame on a dimension without at: warned that it sits on the dimension's text" ($o -match "WARNING without at it sits on its dimension's text") $o
Tool "sw_drawing" '{"action":"edit","kind":"frame","match":"0,07","do":"delete"}' | Out-Null
$o = Tool "sw_drawing" '{"action":"frame","view":2,"symbol":"parallelism","tol":"0.05","datums":["A"],"edge":[0,20,10],"at":[150,250]}'
Check "parallelism frame on an edge, decimal comma" ($o -match "frame parallelism 0,05 A" -and $o -match "no dangling") $o
$o = Tool "sw_drawing" '{"action":"datum","view":2,"label":"D","edge":[0,20,0],"at":[90,240]}'
Check "datum tag on an edge" ($o -match "datum D in" -and $o -match "no dangling") $o
$o = Tool "sw_drawing" '{"action":"frame","symbol":"perpendicularity","tol":"0.1","datums":["A"],"dim":99,"view":1}'
Check "a dimension that is not there is refused with the values that are" ($LASTEXITCODE -ne 0 -and $o -match "no dimension of 99" -and $o -match "There: .*\b60\b") $o
# ISO 5459: a datum on a dimension rests on its extension line, in line with it, the box outside (0.3.1: the box was
# moved after insertion and the triangle stayed floating mid-dimension)
# in the section the 60 is a linear diameter with two extension lines (in the end view it is drawn on the circle)
$o = Tool "sw_drawing" '{"action":"datum","view":2,"label":"E","dim":60,"at":[176,215]}'
Check "datum on a dimension: triangle on the extension line nearest at, box outside" ($o -match "datum E in" -and $o -match "triangle on the extension line at" -and $o -notmatch "did not land") $o
$o = Tool "sw_check" '{}'
Check "sw_check: a datum placed by the tool raises no warning on how it looks" ($o -notmatch "WARNING datum E (in '[^']+' \(|appears)") $o
Check "sw_check: a datum drawn on a part's drawing is flagged (no link to the part)" ($o -match "WARNING datum E in '[^']+' is drawn on the drawing: no link to the part" -and $o -match "sw_dimxpert datum") $o
Tool "sw_drawing" '{"action":"edit","kind":"datum","match":"E","do":"move","by":[0,-90]}' | Out-Null
$o = Tool "sw_check" '{}'
Check "sw_check: a datum box moved to the inner side of its dimension is reported" ($o -match "WARNING datum E .*(box is on the inner side|floats on)") $o
Tool "sw_drawing" '{"action":"edit","kind":"datum","match":"E","do":"delete"}' | Out-Null
# arrows outside the extension lines would point at the triangle from outside (an hourglass): the tool sets them inside
Tool "sw_run" '{"code":"var dw=(DrawingDoc)doc; foreach(object so in (object[])dw.GetViews()) foreach(object vo in (object[])so){ var v=(View)vo; for(var d=v.GetFirstDisplayDimension5() as DisplayDimension; d!=null; d=d.GetNext5() as DisplayDimension) if(Math.Abs(d.GetDimension2(0).SystemValue-0.06)<1e-6) d.ArrowSide=1; } doc.EditRebuild3();"}' | Out-Null
$o = Tool "sw_drawing" '{"action":"datum","view":2,"label":"E","dim":60,"at":[176,215]}'
Check "datum on a dimension with its arrows outside: arrows set inside, triangle on the line" ($o -match "arrows set inside" -and $o -match "triangle on the extension line at") $o
Tool "sw_drawing" '{"action":"edit","kind":"datum","match":"E","do":"delete"}' | Out-Null
$o = Tool "sw_drawing" '{"action":"note","text":"NOTAS:\n1. COTAS EN mm.","at":[25,60]}'
Check "general note on the sheet" ($o -match "note .+ at 25, 60 \(2 line") $o
# a client that sends the two characters \ n instead of a line break
$o = Tool "sw_drawing" '{"action":"note","text":"NOTA 2:\\nSIN REBABAS.","at":[25,40]}'
Check "note with a literal \n still has 2 lines" ($o -match "note .+ at 25, 40 \(2 line") $o
$o = Tool "sw_drawing" '{"action":"note","text":"3. TODAS LAS ARISTAS VIVAS DEBEN ROMPERSE CON UN CHAFLAN MINIMO.","at":[25,100],"width":50}'
Check "note wrapped to a width" ($o -match "wrapped to 50 mm" -and [regex]::Match($o, "line\(s\), wrapped to 50 mm, ([\d.]+) x").Groups[1].Value -as [double] -le 50.2) $o
$o = Tool "sw_drawing" '{"action":"edit"}'
Check "edit lists the sheet's annotations, not the title block's texts" ($o -match "note 'NOTAS: / 1. COTAS EN mm.'" -and $o -match "dimension 'Ø?60" -and $o -notmatch "HOJA 1 DE 1|SHEET 1 OF 1") $o
$o = Tool "sw_drawing" '{"action":"edit","kind":"dimension","do":"delete"}'
Check "edit refuses an ambiguous target and numbers the candidates" ($LASTEXITCODE -ne 0 -and $o -match "annotations match" -and $o -match "  2\. dimension") $o
$o = Tool "sw_drawing" '{"action":"edit","kind":"datum","match":"D","do":"move","by":[-10,5]}'
Check "edit moves a datum by an offset" ($o -match "moved datum 'D' to \d" -and $o -match "no dangling") $o
$o = Tool "sw_drawing" '{"action":"edit","dim":60,"do":"basic","nth":1}'
Check "edit makes a dimension basic" ($o -match "basic: dimension" -and $o -notmatch "NOT applied") $o
$o = Tool "sw_drawing" '{"action":"edit","match":"SIN REBABAS","do":"text","text":"NOTA 2:\nSIN REBABAS NI FILOS."}'
Check "edit changes a note's text" ($o -match "-> 'NOTA 2:") $o
$o = Tool "sw_drawing" '{"action":"edit","kind":"frame","match":"05","do":"delete"}'
Check "edit deletes a frame and nothing is left dangling" ($o -match "deleted frame" -and $o -match "no dangling") $o
$o = Tool "sw_drawing" '{"action":"black"}'
Check "annotations in black" ($o -match "\d+ annotation\(s\) set to black") $o
$o = Tool "sw_drawing" '{"action":"list"}'
Check "list: two views, nothing overlapping" ($o -match "1\. '" -and $o -match "2\. '" -and $o -notmatch "overlap|off the sheet") $o
# the view's sketch has its origin at the view's position, not at the model origin (here the disc's bottom face)
$o = Tool "sw_drawing" '{"action":"section","from":1,"line":"horizontal","through":[0,0,5],"label":"C","at":[330,60]}'
Check "horizontal section through a point off the model origin cuts the part" ($o -match "section C-C" -and $o -match "[1-9]\d* hatched" -and $o -notmatch "nothing hatched") $o
$o = Tool "sw_drawing" '{"action":"section","replace":1,"label":"B"}'
Check "a view replaced by a section looking the same way, in its place" ($o -match "replaced '.+' by 'Vista de secci.n B-B' \(looks along \+X\)" -and $o -notmatch "NOT deleted") $o
$o = Tool "sw_drawing" '{"action":"sheet"}'
Check "sheet list with its views" ($o -match "1 sheet\(s\)" -and $o -match "\[current\]: \d view\(s\)") $o
$o = Tool "sw_drawing" '{"action":"sheet","do":"clear"}'
Check "clearing a sheet without confirm only says what would go" ($o -match "would clear sheet" -and $o -match "Nothing done") $o
$o = Tool "sw_drawing" '{"action":"sheet","do":"delete","confirm":true}'
Check "the only sheet is not deleted" ($LASTEXITCODE -ne 0 -and $o -match "only sheet") $o
$o = Tool "sw_file" '{"action":"save","path":"disc.SLDDRW"}'
$o2 = Tool "sw_file" '{"action":"save","path":"disc.pdf"}'
Check "drawing and PDF saved in the workspace" ((Test-Path (Join-Path $ws "disc.SLDDRW")) -and (Test-Path (Join-Path $ws "disc.pdf"))) ($o + "`n" + $o2)
Check "PDF checked: one page per sheet" ($o2 -match "verified: the PDF has \d+ page") $o2
$o = Tool "sw_file" '{"action":"info","path":"disc.SLDDRW"}'
Check "sw_file info on a drawing: its references, all found" ($o -match "references: 1, all found") $o
$o = Tool "sw_check" '{}'
Check "sw_check on the drawing: no dangling annotations" ($o -notmatch "dangling") $o
Tool "sw_file" '{"action":"close","all":true,"discard":true}' | Out-Null
Clear-Ws

Section "over-defined sketch"
Tool "sw_file" '{"action":"new","kind":"part","units":"mm"}' | Out-Null
$o = Tool "sw_status" "{}"
Check "sw_status gives the model's orientation (up axis, where the standard views look)" ($o -match "orientation: [YZ] up \| standard views look along: front [+-][XYZ], top [+-][XYZ], right [+-][XYZ]") $o
$o = Tool "sw_sketch" '{"entities":[{"id":"l","line":[0,0,50,0]},{"id":"m","line":[0,10,50,10]}],"relations":[["horizontal","l"],["horizontal","m"],["perpendicular","l","m"]]}'
Check "sw_sketch reports it and names the relation that broke it" ($o -match "OverConstrained" -and $o -match "over-defined by: relation sgPERPENDICULAR on l,m") $o
$o = Tool "sw_check" "{}"
Check "sw_check reports it" ($o -match "SKETCH OverConstrained") $o
Tool "sw_file" '{"action":"close","discard":true}' | Out-Null

Section "sketch messages"
Tool "sw_file" '{"action":"new","kind":"part","units":"mm"}' | Out-Null
$o = Tool "sw_sketch" '{"entities":[{"id":"a","line":[0,0,0,60]},{"id":"b","line":[0,60,100,60]}],"relations":[["coincident","a.start","origin"],["coincident","a.end","b.start"],["vertical","a"],["horizontal","b"]],"dims":[{"of":["b"],"value":100,"name":"Width"},{"of":["a"],"value":60,"name":"Height"}],"name":"L profile"}'
Check "dimensions reported with the sketch's final name" ($o -match "dim Width@L profile@" -and $o -notmatch "@Croquis\d|@Sketch\d") $o
Check "a coincidence that already holds is a note, not a warning" ($o -match "note: a.end,b.start are already coincident" -and $o -notmatch "warning: relation sgCOINCIDENT") $o
# A second dimension on the same length: SOLIDWORKS makes it driven instead of over-defining; the agent must be told.
$o = Tool "sw_sketch" '{"entities":[{"id":"l","line":[0,0,30,0]}],"relations":[["coincident","l.start","origin"],["horizontal","l"]],"dims":[{"of":["l"],"value":30,"name":"L1"},{"of":["l.end","origin"],"value":30,"name":"L2","dir":"h"}],"name":"Twice","plane":"top"}'
Check "a dimension made driven is reported" ($o -match "dim L2@Twice@\S+ = 30\s+<- driven" -and $o -notmatch "L1@Twice@\S+ = 30\s+<- driven") $o
Tool "sw_file" '{"action":"close","discard":true}' | Out-Null

Section "modal dialog guard"
# A modal message box blocks the API call until someone answers it: the guard must answer it within seconds.
$o = Tool "sw_run" '{"code":"int r=swApp.SendMsgToUser2(\"jeannot test dialog\", (int)swMessageBoxIcon_e.swMbWarning, (int)swMessageBoxBtn_e.swMbOkCancel); P(\"answer \"+(swMessageBoxResult_e)r);"}'
Check "dialog cancelled, call returned" ($o -match "answer swMbHitCancel" -and $o -match "pressed") $o
# A dialog left open by a call that is gone (the agent moved on, or the process ended): the next call that lasts answers it,
# and only says "pressed" when the dialog really closed (a posted click is lost when SOLIDWORKS is not the active window).
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Runtime.InteropServices;
public class JtDlg { public delegate bool P(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l);
  [DllImport("user32.dll")] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  public static int Count(uint pid) { int n = 0; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); var c = new StringBuilder(64); GetClassName(h, c, 64);
    if (p == pid && IsWindowVisible(h) && c.ToString() == "#32770") n++; return true; }, IntPtr.Zero); return n; } }
"@
$swPid = [uint32](Get-Process SLDWORKS | Select-Object -First 1).Id
$left = New-Object System.Diagnostics.ProcessStartInfo $exe
$left.Arguments = '--tool sw_run "{\"code\":\"swApp.SendMsgToUser2(\\\"jeannot left dialog\\\", (int)swMessageBoxIcon_e.swMbWarning, (int)swMessageBoxBtn_e.swMbOk);\"}"'
$left.UseShellExecute = $false; $left.CreateNoWindow = $true
$lp = [System.Diagnostics.Process]::Start($left); Start-Sleep -Milliseconds 1500
if (-not $lp.HasExited) { $lp.Kill() }
$before = [JtDlg]::Count($swPid)
$o = Tool "sw_run" '{"code":"System.Threading.Thread.Sleep(4500); P(\"waited\");"}'
Check "a dialog left open is answered by the next call, and really closed" ($before -ge 1 -and $o -match "pressed" -and [JtDlg]::Count($swPid) -eq 0) ("dialogs before: $before, after: " + [JtDlg]::Count($swPid) + "`n" + $o)

Section "turned part: revolve, groove, cosmetic thread, Hole Wizard at a point, overlapping pattern, sketch left open"
Tool "sw_file" '{"action":"new","kind":"part","units":"mm"}' | Out-Null
$o = Tool "sw_sketch" '{"plane":"front","units":"mm","name":"Perfil","entities":[{"id":"ax","cline":[0,0,60,0]},{"id":"a","line":[0,0,0,10]},{"id":"b","line":[0,10,30,10]},{"id":"c","line":[30,10,30,15]},{"id":"d","line":[30,15,60,15]},{"id":"e","line":[60,15,60,0]},{"id":"f","line":[60,0,0,0]}],"relations":[["coincident","ax.start","origin"],["horizontal","ax"],["vertical","a"],["horizontal","b"],["vertical","c"],["horizontal","d"],["vertical","e"],["collinear","f","ax"]],"dims":[{"of":["a"],"value":10},{"of":["b"],"value":30},{"of":["e"],"value":15},{"of":["d"],"value":30}]}'
# model points from sketch coordinates, whatever the template's orientation (sw_sketch says where the sketch axes point)
$ax = [regex]::Match($o, "sketch X = model ([+-])([XYZ]), sketch Y = model ([+-])([XYZ])")
Check "profile fully defined, sketch axes reported" ($o -match "Perfil: FullyConstrained" -and $ax.Success) $o
function Pt($sx, $sy) {
    $p = @{ X = 0.0; Y = 0.0; Z = 0.0 }
    $p[$ax.Groups[2].Value] += [double]("$($ax.Groups[1].Value)1") * $sx
    $p[$ax.Groups[4].Value] += [double]("$($ax.Groups[3].Value)1") * $sy
    return $p
}
function PtJson($p) { [string]::Format([Globalization.CultureInfo]::InvariantCulture, '["{0}mm","{1}mm","{2}mm"]', $p.X, $p.Y, $p.Z) }
$o = Tool "sw_feature" '{"type":"swFmRevolution","select":[{"name":"Perfil","type":"SKETCH"}]}'
Check "revolve about the sketch's only centerline" ($LASTEXITCODE -eq 0 -and $o -match "\[Revolution\] 360 deg about the sketch centerline") $o
$o = Tool "sw_measure" "{}"
Check "revolved volume 30630.5 mm3" ($o -match "30630\.5") $o
$o = Tool "sw_feature" ('{"type":"swFmCosmeticThread","select":[{"type":"EDGE","at":' + (PtJson (Pt 0 10)) + '}],"set":{"Diameter":"17.3mm","Length":"15mm","Note":"M20x2,5-6g"}}')
Check "cosmetic thread: callout kept, the edge it starts on is reported" ($LASTEXITCODE -eq 0 -and $o -match "\[CosmeticThread\] .17\.3 note 'M20x2,5-6g'" -and $o -match "starts on the .20 edge") $o
Tool "sw_sketch" '{"plane":"front","units":"mm","name":"Ranura","entities":[{"id":"ax","cline":[0,0,80,0]},{"id":"r","rect":[40,13,44,15]}],"relations":[["coincident","ax.start","origin"],["horizontal","ax"]],"dims":[{"of":["r.left"],"value":2},{"of":["r.top"],"value":4},{"of":["origin","r.left"],"value":40,"dir":"h"},{"of":["origin","r.top"],"value":15,"dir":"v"},{"of":["ax"],"value":80}]}' | Out-Null
# the axis picked by a point on the groove sketch's own centerline (past the end of the profile's, which lies under it)
$o = Tool "sw_feature" ('{"type":"swFmRevCut","select":[{"name":"Ranura","type":"SKETCH"},{"type":"SKETCHSEGMENT","at":' + (PtJson (Pt 70 0)) + ',"mark":4}]}')
$v = Tool "sw_measure" "{}"
Check "revolve cut about an axis picked by point: the groove's volume" ($LASTEXITCODE -eq 0 -and $o -match "\[RevCut\] 360 deg about the selected axis" -and $v -match "29926\.8") ($o + "`n" + $v)
$hp = Pt 60 8
$o = Tool "sw_feature" ('{"type":"swFmHoleWzd","select":[{"type":"FACE","at":' + (PtJson $hp) + '}],"calls":[{"method":"InitializeHole","args":[2,8,144,"M5",1]}],"name":"H5"}')
$loc = Tool "sw_run" '{"code":"var s=(Sketch)((Feature)Sw.Feature(doc,\"H5\").GetFirstSubFeature()).GetSpecificFeature2(); var t=(MathTransform)s.ModelToSketchTransform.Inverse(); var mu=(MathUtility)swApp.GetMathUtility(); foreach(SketchPoint p in (object[])s.GetSketchPoints2()){ var a=(double[])((MathPoint)((MathPoint)mu.CreatePoint(new double[]{p.X,p.Y,p.Z})).MultiplyTransform(t)).ArrayData; P(\"at \"+string.Join(\";\",a.Select(x=>Math.Round(x*1000,3).ToString(System.Globalization.CultureInfo.InvariantCulture)))); }"}'
$want = [string]::Format([Globalization.CultureInfo]::InvariantCulture, "at {0};{1};{2}", $hp.X, $hp.Y, $hp.Z)
Check "Hole Wizard: the hole is where the face was picked" ($o -match "created: H5 \[HoleWzd\]" -and $loc.Contains($want)) ($o + "`n" + $loc + "`nwanted: " + $want)
$o = Tool "sw_feature" '{"type":"swFmCirPattern","select":[{"name":"H5","type":"BODYFEATURE","mark":4},{"face":"cylinder","diameter":"30mm","largest":true,"mark":1}],"set":{"TotalInstances":8,"Spacing":"45deg","EqualSpacing":true},"name":"P8"}'
Check "pattern: Spacing read as the total angle, the overlap reported at once" ($o -match "pattern: 8 instances 6\.429 deg apart" -and $o -match "warning: P8 \[CirPattern\] instances overlap") $o
$o = Tool "sw_check" "{}"
Check "sw_check reports the overlapping pattern" ($o -match "P8 \[CirPattern\] instances overlap") $o
Tool "sw_feature" '{"modify":"P8","set":{"TotalInstances":4,"Spacing":"360deg"}}' | Out-Null
$o = Tool "sw_check" "{}"
Check "a pattern whose instances do not touch is not reported" ($o -notmatch "overlap") $o
$o = Tool "sw_sketch" '{"plane":"top","units":"mm","entities":[{"id":"c","circle":[0,0,5]}],"relations":[["coincident","c.center","$none"]]}'
Check "a sketch that fails half-way is deleted" ($LASTEXITCODE -ne 0 -and $o -match "was deleted") $o
Tool "sw_sketch" '{"plane":"top","units":"mm","entities":[{"id":"c","circle":[0,0,5]}],"close":false}' | Out-Null
$o = Tool "sw_sketch" '{"plane":"top","units":"mm","entities":[{"id":"c","circle":[0,0,6]}]}'
Check "a sketch still open is not drawn into by a call for a new one" ($LASTEXITCODE -ne 0 -and $o -match "is still open") $o
Tool "sw_sketch" "{}" | Out-Null
Tool "sw_file" '{"action":"close","discard":true}' | Out-Null

Section "add-in catalogue"
# Built-in add-ins registered under HKLM\SOFTWARE\SolidWorks\Applications (Routing, Utilities) must be listed; translators must not.
$o = Tool "sw_addin" "{}"
$apps = Get-ChildItem 'HKLM:\SOFTWARE\SolidWorks\Applications' -ErrorAction SilentlyContinue | ForEach-Object { $_.PSChildName }
if ($apps -contains "SOLIDWORKS Routing") { Check "Routing listed" ($o -match "SOLIDWORKS Routing") $o }
Check "translators not listed as add-ins" (-not ($o -match "SldTrans|SOLIDWORKS DXF3D|SOLIDWORKS Inventor")) $o
# MBD is built in (loaded by name); Motion is a COM class in no AddIns key: both were missing from the list
Check "MBD listed as built-in" ($o -match "\[\?\]\s+SOLIDWORKS MBD") $o
if (Test-Path 'Registry::HKEY_CLASSES_ROOT\CLSID\{aaa617dc-b47f-4c15-94d4-268597ef8534}') { Check "Motion listed" ($o -match "SOLIDWORKS Motion") $o }
Check "no bare COM class names" (-not ($o -match "Class\s+\{")) $o

Section "simulation (skipped without a Simulation license)"
$addins = Tool "sw_addin" "{}"
if ($addins -match "Simulation") {
    # the test leaves the user's add-ins as it found them: Simulation is unloaded again unless it was on before
    $simWasOn = $addins -match "\[on\]\s+Simulation"
    Tool "sw_file" '{"action":"new","kind":"part","units":"mm"}' | Out-Null
    $o = Tool "sw_run" ('{"file":' + ((Join-Path $PSScriptRoot "..\examples\simulation-cantilever.cs") | ConvertTo-Json) + '}')
    $m = [regex]::Match($o, "URES max ([0-9.]+) mm.*von Mises max ([0-9.]+) MPa")
    Check "cantilever matches beam theory (5%)" ($m.Success -and [math]::Abs([double]$m.Groups[1].Value - 0.075) -lt 0.00375 -and [math]::Abs([double]$m.Groups[2].Value - 30) -lt 1.5) $o
    Tool "sw_file" '{"action":"close","discard":true}' | Out-Null
    if (-not $simWasOn) { Tool "sw_addin" '{"unload":"Simulation"}' | Out-Null }
}

Section "parameters"
Check "no call above was told it used an unknown parameter" ($unknownParams.Count -eq 0) ($unknownParams -join "`n")

Tool "sw_progress" ('{"step":' + $sections + ',"text":' + ($(if ($fail) { "$fail failure(s)" } else { "all passed" }) | ConvertTo-Json) + '}') | Out-Null
"report of this run: $reports"
if ($fail) { "$fail failure(s)"; Stop-Test 1 } else { "all passed"; Stop-Test 0 }
