<#
.SYNOPSIS
  M3 spike (read-only): saves everything the Realtek driver could use to remember the jack functions, so two
  snapshots ("caixa" and "fone") can be compared. Never writes to the registry or to Realtek files.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\Realtek-Snapshot.ps1 -Label caixa
#>
param([Parameter(Mandatory)][string]$Label)
$ErrorActionPreference = "Continue"
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "artifacts\realtek\$Label"
New-Item -ItemType Directory -Force $out | Out-Null

$device = Get-PnpDevice -Class MEDIA -PresentOnly | Where-Object InstanceId -match 'VEN_10EC' | Select-Object -First 1
$driverKey = (Get-PnpDeviceProperty -InstanceId $device.InstanceId -KeyName DEVPKEY_Device_Driver).Data
$keys = [ordered]@{
  "class"   = "HKLM\SYSTEM\CurrentControlSet\Control\Class\$driverKey"
  "enum"    = "HKLM\SYSTEM\CurrentControlSet\Enum\$($device.InstanceId)"
  "hklm-sw" = "HKLM\SOFTWARE\Realtek"
  "hkcu-sw" = "HKCU\Software\Realtek"
  "mmdev"   = "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"
}
foreach ($k in $keys.GetEnumerator()) {
  $file = Join-Path $out "$($k.Key).reg"
  & reg.exe export $k.Value $file /y 2>&1 | Out-Null
  if (-not (Test-Path $file)) { "missing or denied: $($k.Value)" | Add-Content (Join-Path $out "notes.txt") }
}
# Files the Realtek service / console may keep state in (hash only).
$folders = @("$env:ProgramData\Realtek", "$env:ProgramData\RtkAudUService", "$env:LOCALAPPDATA\Packages") |
  Where-Object { Test-Path $_ }
$files = foreach ($f in $folders) {
  Get-ChildItem $f -Recurse -File -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match 'Realtek|Rtk' } |
    ForEach-Object { [pscustomobject]@{ Path = $_.FullName; Size = $_.Length; Written = $_.LastWriteTimeUtc.ToString("o"); Sha256 = (Get-FileHash $_.FullName -ErrorAction SilentlyContinue).Hash } }
}
$files | ConvertTo-Json | Set-Content (Join-Path $out "files.json") -Encoding utf8
[pscustomobject]@{ Label = $Label; Taken = (Get-Date).ToString("o"); Device = $device.InstanceId; DriverKey = $driverKey;
  DriverVersion = (Get-PnpDeviceProperty -InstanceId $device.InstanceId -KeyName DEVPKEY_Device_DriverVersion).Data } |
  ConvertTo-Json | Set-Content (Join-Path $out "info.json") -Encoding utf8
Write-Host "Snapshot saved: $out"
