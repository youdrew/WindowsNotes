@echo off
rem Build the installer WindowNotes-Setup.exe (embeds the main exe, zero dependencies).
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo [ERROR] .NET Framework compiler csc.exe not found
    exit /b 1
)

if not exist "WindowNotes.exe" (
    echo [ERROR] WindowNotes.exe not found; run build.cmd first
    exit /b 1
)

set ICONARG=
if exist "windownotes.ico" set ICONARG=/win32icon:windownotes.ico

"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 %ICONARG% /resource:WindowNotes.exe,WindowNotes.exe /out:WindowNotes-Setup.exe /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll WindowNotesSetup.cs

if errorlevel 1 (
    echo [ERROR] installer compile failed
    exit /b 1
)
echo [OK] built %~dp0WindowNotes-Setup.exe
