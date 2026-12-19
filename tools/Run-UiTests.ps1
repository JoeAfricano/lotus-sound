<#
.SYNOPSIS
  Screen tests of Lotus Sound (FlaUI): opens a development instance (--dev-instance) of the already built app,
  walks every section and saves a proof print per section.
.DESCRIPTION
  - Uses the Debug x64 build (build first) or the exe given in -App.
  - Uses a throwaway data folder (LOTUSSOUND_DATA_DIR): never touches %LOCALAPPDATA%\LotusSound.
  - Never presses action buttons and never changes Windows.
  - Prints go to artifacts\ui-tests\<date_time>\.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\Run-UiTests.ps1
#>
param([string]$App = "")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$shots = Join-Path $root ("artifacts\ui-tests\" + (Get-Date -Format "yyyy-MM-dd_HHmmss"))
New-Item -ItemType Directory -Force $shots | Out-Null
$env:LOTUSSOUND_UI_TESTS = "1"
$env:LOTUSSOUND_UI_SHOTS = $shots
if ($App) { $env:LOTUSSOUND_UI_APP = (Resolve-Path $App).Path }
try {
    dotnet test (Join-Path $root "tests\LotusSound.UiTests") -c Debug -p:Platform=x64 --logger "console;verbosity=normal"
    $code = $LASTEXITCODE
} finally {
    Remove-Item Env:LOTUSSOUND_UI_TESTS, Env:LOTUSSOUND_UI_SHOTS, Env:LOTUSSOUND_UI_APP -ErrorAction SilentlyContinue
}
Write-Host ""
Write-Host "Prints: $shots"
exit $code
