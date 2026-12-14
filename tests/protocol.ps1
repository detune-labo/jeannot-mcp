# Protocol smoke test (does not need SOLIDWORKS running). Usage: powershell -ExecutionPolicy Bypass -File tests\protocol.ps1
param([string]$Exe = (Join-Path $PSScriptRoot "..\bin\jeannot.exe"))
$ErrorActionPreference = "Stop"
$exe = $Exe
$lines = @(
  '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}',
  '{"jsonrpc":"2.0","method":"notifications/initialized"}',
  '{"jsonrpc":"2.0","id":2,"method":"tools/list"}',
  '{"jsonrpc":"2.0","id":3,"method":"resources/list"}',
  '{"jsonrpc":"2.0","id":4,"method":"prompts/list"}',
  '{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"sw_api_reflect","arguments":{"name":"IFeatureManager.InsertStructuralWeldment5"}}}',
  '{"jsonrpc":"2.0","id":6,"method":"tools/call","params":{"name":"sw_docs_search","arguments":{"query":"InsertStructuralWeldment5","scope":"api","n":3}}}',
  '{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"sw_docs_read","arguments":{"id":"guide/usage","max":300}}}',
  '{"jsonrpc":"2.0","id":8,"method":"no/such"}',
  # MCP clients send parameters missing from the schema, and sometimes typed ones, as text: "2" must still be a number
  '{"jsonrpc":"2.0","id":9,"method":"tools/call","params":{"name":"sw_docs_search","arguments":{"query":"weldment","scope":"api","n":"2","bogus":"1"}}}',
  # Guides and recipes in Spanish: accents folded (typed without them here), stop words dropped, most words enough
  '{"jsonrpc":"2.0","id":10,"method":"tools/call","params":{"name":"sw_docs_search","arguments":{"query":"que leer antes de cada tarea","scope":"guide","n":3}}}',
  '{"jsonrpc":"2.0","id":11,"method":"tools/call","params":{"name":"sw_docs_search","arguments":{"query":"alcance de seccion para que no se corten","scope":"recipe","n":3}}}',
  '{"jsonrpc":"2.0","id":12,"method":"tools/call","params":{"name":"sw_docs_search","arguments":{"query":"zzqx wwqy","scope":"recipe","n":3}}}',
  # another form of the word: "desplegado" finds the recipe whose keywords say "desplegar"
  '{"jsonrpc":"2.0","id":13,"method":"tools/call","params":{"name":"sw_docs_search","arguments":{"query":"chapa desplegado","scope":"recipe","n":3}}}'
)
$psi = New-Object System.Diagnostics.ProcessStartInfo $exe
$psi.UseShellExecute = $false; $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true
$psi.StandardOutputEncoding = [Text.Encoding]::UTF8
$p = [Diagnostics.Process]::Start($psi)
foreach ($l in $lines) { $p.StandardInput.WriteLine($l) }
$p.StandardInput.Close()
$out = $p.StandardOutput.ReadToEnd() -split "`n" | Where-Object { $_.Trim() }
$p.WaitForExit()
$r = @{}; foreach ($o in $out) { $j = $o | ConvertFrom-Json; $r[[int]$j.id] = $j }
$fail = 0
function Check($name, $ok, $detail) { if ($ok) { "PASS $name $detail" } else { "FAIL $name $detail"; $script:fail++ } }
Check "initialize" ($r[1].result.serverInfo.name -eq "jeannot") $r[1].result.protocolVersion
$toolsJson = ($out | Where-Object { $_ -match '"id":2,' })
Check "tools/list" ($r[2].result.tools.Count -ge 15) ("{0} tools, {1} bytes" -f $r[2].result.tools.Count, $toolsJson.Length)
Check "resources/list" ($r[3].result.resources.Count -ge 1) ("{0} resources" -f $r[3].result.resources.Count)
Check "prompts/list" ($r[4].result.prompts.Count -ge 1) ("{0} prompts" -f $r[4].result.prompts.Count)
Check "sw_api_reflect" ($r[5].result.content[0].text -match "InsertStructuralWeldment5\(") ""
Check "sw_docs_search" ($r[6].result.content[0].text -match "InsertStructuralWeldment5|being built") ($r[6].result.content[0].text -split "`n")[0]
Check "sw_docs_read" ($r[7].result.content[0].text -match "Jeannot") ""
Check "unknown method" ($r[8].error.code -eq -32601) ""
$t9 = ($r[9].result.content | ForEach-Object { $_.text }) -join "`n"
Check "a number sent as text is a number (n='2' gives 2 hits)" (([regex]::Matches($t9, "(?m)^d\d+ ")).Count -eq 2) ""
Check "an unknown parameter is reported, not silently ignored" ($t9 -match "sw_docs_search has no parameter 'bogus'") ""
$t10 = $r[10].result.content[0].text; $t11 = $r[11].result.content[0].text; $t12 = $r[12].result.content[0].text
Check "Spanish search finds guide/index" ($t10 -match "^guide/index") (($t10 -split "`n")[0])
Check "Spanish search without accents, one word missing, finds the recipe" ($t11 -match "recipe/drawing-section-scope") (($t11 -split "`n")[0])
Check "no guide/recipe match says so" ($t12 -match "^No recipe matches") ""
$t13 = $r[13].result.content[0].text
Check "another form of the word finds the recipe (desplegar = desplegado)" ($t13 -match "^recipe/sheet-metal") (($t13 -split "`n")[0])
# The example config must stay valid JSON (backslashes escaped), or a copied file silently gives the defaults.
$example = Join-Path $PSScriptRoot "..\jeannot.config.example.json"
$cfg = $null; try { $cfg = Get-Content $example -Raw | ConvertFrom-Json } catch { }
Check "config example" ($cfg -ne $null -and $cfg.workspace -like "*\Documents\jeannot") $(if ($cfg) { $cfg.workspace } else { "not valid JSON" })
# The knowledge base: guide/index names every guide and recipe, every reference resolves, no byte order mark.
$kb = Join-Path $PSScriptRoot "..\knowledge"
$notes = @(Get-ChildItem (Join-Path $kb "guides"), (Join-Path $kb "recipes") -Filter *.md)
$ids = $notes | ForEach-Object { ($(if ($_.Directory.Name -eq "guides") { "guide" } else { "recipe" })) + "/" + $_.BaseName }
$index = [IO.File]::ReadAllText((Join-Path $kb "guides\index.md"))
$unlisted = @($ids | Where-Object { $_ -ne "guide/index" -and $index -notmatch ([regex]::Escape($_) + '(?![a-z0-9-])') })
Check "guide/index names every guide and recipe" ($unlisted.Count -eq 0) ($unlisted -join ", ")
$src = @($notes | ForEach-Object { $_.FullName }) + (Join-Path $PSScriptRoot "..\src\Tools.cs") + (Join-Path $PSScriptRoot "..\src\Program.cs")
$refs = $src | ForEach-Object { [regex]::Matches([IO.File]::ReadAllText($_), '\b(guide|recipe)/[a-z0-9][a-z0-9-]*') | ForEach-Object { $_.Value } } | Sort-Object -Unique
$broken = @($refs | Where-Object { $ids -notcontains $_ })
Check "knowledge references resolve" ($broken.Count -eq 0) ($broken -join ", ")
$bom = @($notes | Where-Object { $b = [IO.File]::ReadAllBytes($_.FullName); $b.Length -ge 3 -and $b[0] -eq 0xEF -and $b[1] -eq 0xBB -and $b[2] -eq 0xBF } | ForEach-Object { $_.Name })
Check "no byte order mark in knowledge files" ($bom.Count -eq 0) ($bom -join ", ")
$nokw = @($notes | Where-Object { [IO.File]::ReadAllText($_.FullName) -notmatch 'Keywords / ES: ' } | ForEach-Object { $_.Name })
Check "every guide and recipe has Spanish keywords (Keywords / ES:)" ($nokw.Count -eq 0) ($nokw -join ", ")
if ($fail) { exit 1 }
