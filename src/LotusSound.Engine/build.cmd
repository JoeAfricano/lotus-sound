@echo off
rem Builds LotusSound.Engine.dll (x64). Needs Visual Studio Build Tools (C++) and the Windows SDK.
setlocal
set VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe
for /f "usebackq delims=" %%i in (`call "%VSWHERE%" -products * -latest -property installationPath`) do set VS=%%i
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul || exit /b 1
set OUT=%~dp0bin
if not exist "%OUT%" mkdir "%OUT%"
cl /nologo /Brepro /std:c++17 /O2 /W4 /WX /EHsc /MT /DUNICODE /D_UNICODE /LD "%~dp0Engine.cpp" /Fo"%OUT%\\" /Fe"%OUT%\LotusSound.Engine.dll" /link /Brepro /DEF:"%~dp0Engine.def" ole32.lib advapi32.lib propsys.lib audiobaseprocessingobject.lib || exit /b 1
cl /nologo /Brepro /std:c++17 /O2 /W4 /WX /EHsc /MT /DUNICODE /D_UNICODE "%~dp0EngineSetup.cpp" /Fo"%OUT%\\" /Fe"%OUT%\EngineSetup.exe" /link /Brepro advapi32.lib shell32.lib ole32.lib psapi.lib winmm.lib || exit /b 1
