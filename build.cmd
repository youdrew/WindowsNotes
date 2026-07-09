@echo off
rem Build WindowNotes.exe using the .NET Framework compiler bundled with Windows (no install needed).
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo [ERROR] .NET Framework compiler csc.exe not found
    exit /b 1
)

rem Close a running instance so the output file is not locked
taskkill /im WindowNotes.exe /f >nul 2>nul

set ICONARG=
if exist "windownotes.ico" set ICONARG=/win32icon:windownotes.ico

"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 %ICONARG% /out:WindowNotes.exe /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll WindowNotes.cs

if errorlevel 1 (
    echo [ERROR] compile failed
    exit /b 1
)
echo [OK] built %~dp0WindowNotes.exe
