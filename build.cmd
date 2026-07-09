@echo off
rem WindowNotes 构建脚本 — 使用 Windows 自带的 .NET Framework 4.x 编译器,无需安装任何东西
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo [错误] 未找到 .NET Framework 编译器 csc.exe
    exit /b 1
)

rem 如果程序正在运行,先结束它,否则输出文件被占用
taskkill /im WindowNotes.exe /f >nul 2>nul

"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:"%~dp0WindowNotes.exe" ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ^
    "%~dp0WindowNotes.cs"

if errorlevel 1 (
    echo [错误] 编译失败
    exit /b 1
)
echo [成功] 已生成 %~dp0WindowNotes.exe
