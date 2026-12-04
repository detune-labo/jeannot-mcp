# Builds jeannot.exe and packs the release zip: bin\jeannot.exe + knowledge + docs + README, LICENSE, CHANGELOG, config example.
#   powershell -NoProfile -ExecutionPolicy Bypass -File release.ps1
param([string]$Out = "dist")
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$version = (Select-String -Path (Join-Path $root "src\Program.cs") -Pattern 'Version = "([^"]+)"').Matches[0].Groups[1].Value
$name = "jeannot-mcp-$version"
$stage = Join-Path $root "$Out\$name"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

& (Join-Path $root "build.ps1") -Out "$Out\$name\bin"
foreach ($item in "knowledge", "docs", "README.md", "LICENSE", "CHANGELOG.md", "jeannot.config.example.json") {
    Copy-Item (Join-Path $root $item) $stage -Recurse
}
$zip = Join-Path $root "$Out\$name.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path $stage -DestinationPath $zip
"Release: $zip"
