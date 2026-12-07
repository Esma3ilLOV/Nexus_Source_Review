@echo off
setlocal enabledelayedexpansion

set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo ERROR: csc.exe not found at %CSC%
    exit /b 1
)

if not exist "build" mkdir "build"

set RES_ARGS=/resource:"Assets\donate_icon.png",donate_icon.png
if exist "LocalAssets\header_art.png" set RES_ARGS=!RES_ARGS! /resource:"LocalAssets\header_art.png",header_art.png
if exist "LocalAssets\tiktok_icon.png" set RES_ARGS=!RES_ARGS! /resource:"LocalAssets\tiktok_icon.png",tiktok_icon.png

set ICON_ARG=
if exist "LocalAssets\installer_icon.ico" set ICON_ARG=/win32icon:"LocalAssets\installer_icon.ico"

if exist "Payload\All.psc" set RES_ARGS=!RES_ARGS! /resource:"Payload\All.psc",All.psc
if exist "Payload\FONT\ENGLISH.DPC" set RES_ARGS=!RES_ARGS! /resource:"Payload\FONT\ENGLISH.DPC",ENGLISH.DPC
if exist "Payload\TRTEXT\tt01.pc" set RES_ARGS=!RES_ARGS! /resource:"Payload\TRTEXT\tt01.pc",tt01.pc
if exist "Payload\SHA256SUMS.txt" set RES_ARGS=!RES_ARGS! /resource:"Payload\SHA256SUMS.txt",SHA256SUMS.txt

"%CSC%" /nologo /target:winexe /optimize+ /utf8output ^
    %ICON_ARG% ^
    /win32manifest:"src\app.manifest" ^
    /reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll ^
    %RES_ARGS% ^
    /out:"build\A_Plague_Tale_Arabic_Installer.exe" ^
    "src\AssemblyInfo.cs" ^
    "src\Program.cs" ^
    "src\InstallerEngine.cs" ^
    "src\MainForm.cs"

if errorlevel 1 (
    echo BUILD FAILED.
    exit /b 1
)

echo BUILD SUCCEEDED: build\A_Plague_Tale_Arabic_Installer.exe
exit /b 0
