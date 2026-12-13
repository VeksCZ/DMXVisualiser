@echo off
rem Builds the VirtualDJ receiver (x64) and copies it to StreamingAssets,
rem from where the visualiser installs it into VirtualDJ.
setlocal
cd /d "%~dp0"

set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSDIR=%%i"
if not defined VSDIR (echo Visual Studio with C++ x64 tools not found. & exit /b 1)
call "%VSDIR%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1

if not exist obj mkdir obj
cl /nologo /O2 /MT /EHsc /W3 /utf-8 /Foobj\ DMXVisualiserVDJ.cpp /LD /link /OUT:obj\DMXVisualiserVDJ.dll /EXPORT:DllGetClassObject,PRIVATE /NOIMPLIB /NOEXP || exit /b 1

set "DEST=..\..\Assets\StreamingAssets\VirtualDJ"
if not exist "%DEST%" mkdir "%DEST%"
copy /y obj\DMXVisualiserVDJ.dll "%DEST%\DMXVisualiserVDJ.dll" >nul || exit /b 1
echo Done: %DEST%\DMXVisualiserVDJ.dll
