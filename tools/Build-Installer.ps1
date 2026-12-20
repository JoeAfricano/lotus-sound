# Builds the Lotus Sound installer: Release build + Inno Setup. It only creates files in artifacts\dist; it installs nothing.
# Usage: powershell -ExecutionPolicy Bypass -File tools\Build-Installer.ps1
# Output: artifacts\dist\Lotus-Sound-Setup-<version>.exe (+ .sha256). Needs Inno Setup 6 (winget install JRSoftware.InnoSetup).
# The build output is used, not "dotnet publish": publish leaves out LotusSound.App.pri and the .xbf files (see CLAUDE.md).
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
dotnet build (Join-Path $root 'LotusSound.slnx') -c Release -p:Platform=x64 --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Release build failed ($LASTEXITCODE)" }
# The solution build writes to bin\Release (bin\x64\Release may hold an older build): take the newest Release exe.
$build = Get-ChildItem (Join-Path $root 'src\LotusSound.App\bin') -Recurse -Filter 'LotusSound.App.exe' | Where-Object { $_.FullName -match '\\Release\\' } | Sort-Object LastWriteTime | Select-Object -Last 1
if (-not $build) { throw 'LotusSound.App.exe not found in the Release output.' }
if (-not (Test-Path (Join-Path $build.DirectoryName 'LotusSound.Elevated.exe'))) { throw 'LotusSound.Elevated.exe missing next to the app.' }
$out = Join-Path $root 'artifacts\dist\LotusSound'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
Copy-Item $build.DirectoryName $out -Recurse
$exe = Get-Item (Join-Path $out 'LotusSound.App.exe')
$version = $exe.VersionInfo.ProductVersion -replace '\+.*$', ''
$numeric = $exe.VersionInfo.FileVersion
$display = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw -Encoding UTF8)).Project.PropertyGroup.LotusSoundDisplayVersion | Where-Object { $_ } | Select-Object -First 1
if (-not $display) { $display = $version }
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found. Install it with: winget install JRSoftware.InnoSetup" }
& $iscc /Q "/DAppVersion=$version" "/DDisplayVersion=$display" "/DNumericVersion=$numeric" "/DSourceDir=$out" "/DOutputDir=$(Join-Path $root 'artifacts\dist')" (Join-Path $PSScriptRoot 'installer\LotusSound.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)" }
$setup = Join-Path $root "artifacts\dist\Lotus-Sound-Setup-$version.exe"
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash
Set-Content -Path "$setup.sha256" -Value "$hash  $(Split-Path $setup -Leaf)" -Encoding ascii
Write-Output "Version:   Lotus Sound $display ($version)"
Write-Output "Installer: $setup ($([math]::Round((Get-Item $setup).Length / 1MB)) MB)"
Write-Output "SHA256:    $hash"
