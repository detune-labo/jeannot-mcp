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
  '{"jsonrpc":"2.0","id":9,"method":"tools/call","params":{"name":"sw_docs_search","arguments":{"query":"weldment","scope":"api","n":"2","bogus":"1"}}}'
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
# The example config must stay valid JSON (backslashes escaped), or a copied file silently gives the defaults.
$example = Join-Path $PSScriptRoot "..\jeannot.config.example.json"
$cfg = $null; try { $cfg = Get-Content $example -Raw | ConvertFrom-Json } catch { }
Check "config example" ($cfg -ne $null -and $cfg.workspace -like "*\Documents\jeannot") $(if ($cfg) { $cfg.workspace } else { "not valid JSON" })
if ($fail) { exit 1 }
