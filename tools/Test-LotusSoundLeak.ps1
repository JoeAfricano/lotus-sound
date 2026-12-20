# Memory leak check for the Lotus Sound window (dev instance, fake audio, throwaway data folder; nothing in Windows changes).
# Walks every tab and part (Início, Conexões, Som: Mixer/Equalizador, Ajuda: Saúde/Drivers, Configurações) by UI Automation
# for N loops and compares private memory after a warm-up with private memory at the end.
# Fails (exit code 1) when it grows more than -MaxMbPerLoop per loop.
# Usage: powershell -ExecutionPolicy Bypass -File tools\Test-LotusSoundLeak.ps1 [-Loops 15] [-MaxMbPerLoop 3] [-Exe <path>]
param([int]$Loops = 15, [double]$MaxMbPerLoop = 3, [string]$Exe)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $Exe) {
    $Exe = (Get-ChildItem (Join-Path $root 'src\LotusSound.App\bin') -Recurse -Filter 'LotusSound.App.exe' | Where-Object { $_.FullName -match '\\Debug\\' } | Sort-Object LastWriteTime | Select-Object -Last 1).FullName
}
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$AE = [System.Windows.Automation.AutomationElement]

$start = New-Object System.Diagnostics.ProcessStartInfo $Exe, '--dev-instance --lang=pt-BR'
$start.UseShellExecute = $false
$start.WorkingDirectory = Split-Path $Exe
$start.EnvironmentVariables['LOTUSSOUND_DATA_DIR'] = Join-Path $env:TEMP ('lotussound-leak-' + [guid]::NewGuid().ToString('N'))
$start.EnvironmentVariables['LOTUSSOUND_FAKE_AUDIO'] = Join-Path $root 'tests\LotusSound.Tests\Fixtures\reference-pc-snapshot.json'
$proc = [System.Diagnostics.Process]::Start($start)
try {
    $window = $null
    for ($i = 0; $i -lt 60 -and -not $window; $i++) {
        Start-Sleep 1
        $window = $AE::RootElement.FindFirst('Children', (New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $proc.Id)))
    }
    if (-not $window) { throw 'The Lotus Sound window did not appear.' }
    Start-Sleep 4

    function Select-Item([string]$id) {
        $item = $null
        for ($i = 0; $i -lt 20 -and -not $item; $i++) {
            $item = $window.FindFirst('Descendants', (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)))
            if (-not $item) { Start-Sleep -Milliseconds 250 }
        }
        if (-not $item) { throw "Item $id not found." }
        $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Milliseconds 700
    }
    $walk = { foreach ($s in @('Nav_home', 'Nav_connections', 'Nav_sound', 'Part_eq', 'Part_mixer', 'Nav_help', 'Part_drivers', 'Part_health', 'Nav_settings')) { Select-Item $s } }
    function Get-PrivateMb { $proc.Refresh(); [math]::Round($proc.PrivateMemorySize64 / 1MB, 1) }

    & $walk; & $walk # warm-up: first visit builds each page
    Start-Sleep 3
    $before = Get-PrivateMb
    for ($loop = 1; $loop -le $Loops; $loop++) { & $walk }
    Start-Sleep 3
    $after = Get-PrivateMb
    $perLoop = [math]::Round(($after - $before) / $Loops, 2)
    Write-Output "Private memory: $before MB -> $after MB after $Loops loops ($perLoop MB per loop, limit $MaxMbPerLoop)"
    if ($perLoop -gt $MaxMbPerLoop) { Write-Output 'LEAK: memory keeps growing'; exit 1 }
    Write-Output 'OK: no growth beyond the limit'
}
finally {
    if (-not $proc.HasExited) { $proc.Kill() }
}
