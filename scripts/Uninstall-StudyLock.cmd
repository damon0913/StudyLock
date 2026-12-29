@echo off
setlocal
chcp 65001 >nul
set "PS_EXE=powershell.exe"
where pwsh.exe >nul 2>&1
if %errorlevel% equ 0 set "PS_EXE=pwsh.exe"
set "SL_SCRIPT=%~dp0Uninstall-StudyLock.ps1"

net session >nul 2>&1
if %errorlevel% neq 0 (
    echo Requesting Administrator privileges to uninstall StudyLock (%PS_EXE%)...
    "%PS_EXE%" -NoProfile -Command "Start-Process -FilePath $env:PS_EXE -ArgumentList @('-NoExit','-ExecutionPolicy','Bypass','-File',$env:SL_SCRIPT) -Verb RunAs"
    exit /b
)
"%PS_EXE%" -NoExit -ExecutionPolicy Bypass -File "%SL_SCRIPT%"
