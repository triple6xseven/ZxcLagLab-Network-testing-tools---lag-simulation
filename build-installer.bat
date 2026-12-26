@echo off
cd /d "%~dp0"
call build.bat
if errorlevel 1 exit /b 1
set "ISCC="
if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if exist "%LocalAppData%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LocalAppData%\Programs\Inno Setup 6\ISCC.exe"
if "%ISCC%"=="" (
  echo Install Inno Setup 6 from https://jrsoftware.org/isdl.php
  exit /b 1
)
set "ZXC_VERSION="
set /p ZXC_VERSION=<"artifacts\latest.txt"
if not defined ZXC_VERSION exit /b 1
"%ISCC%" "/DAppVersion=%ZXC_VERSION%" installer.iss
if errorlevel 1 exit /b 1
