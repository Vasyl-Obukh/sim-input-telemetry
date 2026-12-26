<#
.SYNOPSIS
  Builds a Pedal Overlay release: a self-contained publish packed with Velopack into an installer
  (PedalOverlay-win-Setup.exe), a portable zip and the update packages the app downloads.

.EXAMPLE
  ./scripts/pack.ps1 -Version 0.2.0
  Output goes to ./artifacts/releases. Needs the vpk tool: dotnet tool install -g vpk
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Output = "artifacts/releases",
    [string]$ReleaseNotes
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$publish = Join-Path $root "artifacts/publish"
$out = Join-Path $root $Output

if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }

dotnet publish (Join-Path $root "src/PedalOverlay.App/PedalOverlay.App.csproj") `
    -c Release -r win-x64 --self-contained true -o $publish `
    -p:Version=$Version -p:DebugType=none -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

$packArgs = @(
    "pack",
    "--packId", "PedalOverlay",
    "--packVersion", $Version,
    "--packDir", $publish,
    "--mainExe", "PedalOverlay.exe",
    "--packTitle", "Pedal Overlay",
    "--packAuthors", "Vasyl Obukh",
    "--icon", (Join-Path $root "src/PedalOverlay.App/app.ico"),
    "--shortcuts", "Desktop,StartMenuRoot",
    "--outputDir", $out
)
if ($ReleaseNotes) { $packArgs += @("--releaseNotes", $ReleaseNotes) }

vpk @packArgs
if ($LASTEXITCODE -ne 0) { throw "vpk pack failed" }

Get-ChildItem $out | ForEach-Object { "{0,-40} {1,8:N1} MB" -f $_.Name, ($_.Length / 1MB) }
