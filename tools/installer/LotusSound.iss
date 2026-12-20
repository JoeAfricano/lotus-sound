; Lotus Sound installer (Inno Setup 6). Built by tools\Build-Installer.ps1 from the Release build output.
; Per-user install, no administrator: %LOCALAPPDATA%\Programs\Lotus Sound. The program lives in {app}\app.
; User data (%LOCALAPPDATA%\LotusSound: settings, journal, Equalizer backups, reports) is never touched, not even on uninstall.

#ifndef AppVersion
  #define AppVersion "0.9.0"
#endif
#ifndef DisplayVersion
  #define DisplayVersion AppVersion
#endif
#ifndef NumericVersion
  #define NumericVersion "0.9.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\artifacts\dist\LotusSound"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\artifacts\dist"
#endif

[Setup]
AppId={{3C9B6E2D-8A41-4F7C-B5D2-6E0A9F1C4B73}
AppName=Lotus Sound
AppVersion={#DisplayVersion}
AppVerName=Lotus Sound {#DisplayVersion}
AppPublisher=Joeafricano
AppCopyright=Lotus Sound · código aberto · feito por Joeafricano com o Claude
AppComments=Entende o que está ligado no áudio do PC, troca caixa e fone, equaliza e explica problemas.
DefaultDirName={localappdata}\Programs\Lotus Sound
DisableDirPage=yes
DefaultGroupName=Lotus Sound
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#OutputDir}
OutputBaseFilename=Lotus-Sound-Setup-{#AppVersion}
SetupIconFile=..\..\src\LotusSound.App\Assets\LotusSound.ico
UninstallDisplayIcon={app}\app\LotusSound.App.exe
UninstallDisplayName=Lotus Sound
Compression=lzma2/ultra64
SolidCompression=yes
LZMAUseSeparateProcess=yes
WizardStyle=modern dark hidebevels
WizardBackColor=#140C11
WizardImageFile=art\wizard-100.png,art\wizard-150.png,art\wizard-200.png,art\wizard-250.png
WizardImageBackColor=#140C11
WizardSmallImageFile=art\small-100.png,art\small-150.png,art\small-200.png,art\small-250.png
DisableWelcomePage=no
CloseApplications=force
RestartApplications=no
ShowLanguageDialog=auto
VersionInfoVersion={#NumericVersion}
VersionInfoProductVersion={#NumericVersion}
VersionInfoDescription=Instalador do Lotus Sound

[Languages]
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
pt.DesktopIcon=Criar atalho na Área de Trabalho
en.DesktopIcon=Create a desktop shortcut
pt.Launch=Abrir o Lotus Sound agora
en.Launch=Open Lotus Sound now
pt.NeedsDotnet=O Lotus Sound precisa do .NET Desktop Runtime 10 (x64), da Microsoft, e ele não foi encontrado neste PC.%n%nQuer abrir a página oficial de download da Microsoft? Depois de instalar, rode este instalador de novo.
en.NeedsDotnet=Lotus Sound needs Microsoft's .NET Desktop Runtime 10 (x64), and it was not found on this PC.%n%nOpen Microsoft's official download page? After installing it, run this setup again.
pt.UpdateWelcome=Este assistente vai atualizar o Lotus Sound para a versão [ver]. Suas configurações, o ensino da troca caixa/fone e o histórico continuam como estão.%n%nSe o Lotus Sound estiver aberto (inclusive na bandeja), ele será fechado.
en.UpdateWelcome=This will update Lotus Sound to version [ver]. Your settings, the speakers/headphones switch you taught and the history stay as they are.%n%nIf Lotus Sound is open (also in the tray), it will be closed.

[Messages]
pt.WelcomeLabel1=Bem-vindo ao Lotus Sound
en.WelcomeLabel1=Welcome to Lotus Sound
pt.WelcomeLabel2=Este assistente vai instalar o [name/ver] neste PC, só para o seu usuário (sem administrador).%n%nNada no Windows muda sem você confirmar, e tudo que o Lotus Sound mexe pode ser desfeito.
en.WelcomeLabel2=This will install [name/ver] on this PC, for your user only (no administrator).%n%nNothing in Windows changes without your confirmation, and everything Lotus Sound changes can be undone.
pt.FinishedHeadingLabel=Tudo pronto. Bom som!
en.FinishedHeadingLabel=All set. Enjoy the sound!
pt.FinishedLabel=O Lotus Sound está instalado. Seus dados ficam no seu PC.
en.FinishedLabel=Lotus Sound is installed. Your data stays on your PC.
pt.FinishedLabelNoIcons=O Lotus Sound está instalado. Seus dados ficam no seu PC.
en.FinishedLabelNoIcons=Lotus Sound is installed. Your data stays on your PC.

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: checkedonce

[InstallDelete]
; The program folder of an earlier version is replaced whole (data lives elsewhere).
Type: filesandordirs; Name: "{app}\app"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}\app"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Lotus Sound"; Filename: "{app}\app\LotusSound.App.exe"; WorkingDir: "{app}\app"
Name: "{app}\Lotus Sound"; Filename: "{app}\app\LotusSound.App.exe"; WorkingDir: "{app}\app"
Name: "{userdesktop}\Lotus Sound"; Filename: "{app}\app\LotusSound.App.exe"; WorkingDir: "{app}\app"; Tasks: desktopicon

[Registry]
; "Iniciar com o Windows" already on: point it at the new place (same value Lotus Sound writes, HKCU only).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "LotusSound"; ValueData: """{app}\app\LotusSound.App.exe"" --tray"; Check: StartsWithWindows

[Run]
Filename: "{app}\app\LotusSound.App.exe"; Description: "{cm:Launch}"; Flags: nowait postinstall skipifsilent
; Update started from inside Lotus Sound (/relaunch=1): open it again once the files are in place.
Filename: "{app}\app\LotusSound.App.exe"; Flags: nowait; Check: RelaunchAfterUpdate

[UninstallRun]
; Removes "Iniciar com o Windows" if it was on (HKCU Run value written by Lotus Sound).
Filename: "{sys}\reg.exe"; Parameters: "delete HKCU\Software\Microsoft\Windows\CurrentVersion\Run /v LotusSound /f"; Flags: runhidden; RunOnceId: "LotusSoundRun"

[Code]
function StartsWithWindows(): Boolean;
begin
  Result := RegValueExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'LotusSound');
end;

function RelaunchAfterUpdate(): Boolean;
begin
  Result := WizardSilent() and (ExpandConstant('{param:relaunch|0}') = '1');
end;

// The app needs Microsoft.WindowsDesktop.App 10.x (x64). Read from the registry key the .NET installer writes.
function HasDesktopRuntime10(): Boolean;
var Names: TArrayOfString; I: Integer;
begin
  Result := False;
  if RegGetValueNames(HKLM64, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Names) then
    for I := 0 to GetArrayLength(Names) - 1 do
      if Copy(Names[I], 1, 3) = '10.' then Result := True;
end;

function InitializeSetup(): Boolean;
var Code: Integer;
begin
  Result := HasDesktopRuntime10();
  if not Result then
    if WizardSilent() then Log('Missing .NET Desktop Runtime 10')
    else if MsgBox(CustomMessage('NeedsDotnet'), mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

// Lotus Sound stays in the tray when its window is closed: close it first so its files are free. Only LotusSound.App.exe.
procedure CloseLotusSound();
var Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM LotusSound.App.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(600);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseLotusSound();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  CloseLotusSound();
  Result := True;
end;

function IsUpdate(): Boolean;
begin
  Result := RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{3C9B6E2D-8A41-4F7C-B5D2-6E0A9F1C4B73}_is1');
end;

procedure InitializeWizard();
var Text: String;
begin
  if IsUpdate() then
  begin
    Text := CustomMessage('UpdateWelcome');
    StringChangeEx(Text, '[ver]', '{#DisplayVersion}', True);
    WizardForm.WelcomeLabel2.Caption := Text;
  end;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := IsUpdate() and ((PageID = wpSelectTasks) or (PageID = wpReady));
end;
