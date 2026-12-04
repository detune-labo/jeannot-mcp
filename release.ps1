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
# Files at the zip root ("Extract All" to C:\Tools\jeannot-mcp gives C:\Tools\jeannot-mcp\bin\jeannot.exe),
# with "/" separators (Compress-Archive in PowerShell 5.1 writes "\", which some unzip tools reject).
$zip = Join-Path $root "$Out\$name.zip"
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($f in Get-ChildItem $stage -Recurse -File) {
        $entry = $f.FullName.Substring($stage.Length + 1).Replace('\', '/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $entry, [IO.Compression.CompressionLevel]::Optimal)
    }
} finally { $archive.Dispose() }
"Release: $zip"
