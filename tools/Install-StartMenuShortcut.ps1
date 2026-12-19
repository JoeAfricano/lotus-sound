# Creates the Start menu shortcut for the Lotus Sound copy installed in C:\Users\JUNIOR\Programas\Lotus Sound.
param([string]$Exe = "C:\Users\JUNIOR\Programas\Lotus Sound\LotusSound.App.exe")
$shell = New-Object -ComObject WScript.Shell
$link = Join-Path ([Environment]::GetFolderPath('Programs')) 'Lotus Sound.lnk'
$s = $shell.CreateShortcut($link)
$s.TargetPath = $Exe
$s.WorkingDirectory = Split-Path $Exe
$s.IconLocation = Join-Path (Split-Path $Exe) 'Assets\LotusSound.ico'
$s.Save()
"$link -> $($shell.CreateShortcut($link).TargetPath)"
