@echo off
rem Builds the engine and its test, then runs the test (nothing is registered or installed).
setlocal
call "%~dp0..\..\src\LotusSound.Engine\build.cmd" || exit /b 1
set VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe
for /f "usebackq delims=" %%i in (`call "%VSWHERE%" -products * -latest -property installationPath`) do set VS=%%i
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul
set OUT=%~dp0bin
if not exist "%OUT%" mkdir "%OUT%"
cl /nologo /std:c++17 /O2 /W4 /EHsc /MT /DUNICODE /D_UNICODE "%~dp0EngineTest.cpp" /Fo"%OUT%\\" /Fe"%OUT%\EngineTest.exe" /link ole32.lib || exit /b 1
"%OUT%\EngineTest.exe" "%~dp0..\..\src\LotusSound.Engine\bin\LotusSound.Engine.dll" "%OUT%"
