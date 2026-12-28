@echo off
chcp 65001 >nul
set "PS_EXE=powershell.exe"
where pwsh.exe >nul 2>&1
if %errorlevel% equ 0 set "PS_EXE=pwsh.exe"
net session >nul 2>&1
if %errorlevel% neq 0 (
    echo 正在請求系統管理員權限以移除 StudyLock (%PS_EXE%)...
    "%PS_EXE%" -NoProfile -Command "Start-Process -FilePath '%PS_EXE%' -ArgumentList '-NoExit -ExecutionPolicy Bypass -File \"%~dp0Uninstall-StudyLock.ps1\"' -Verb RunAs"
    exit /b
)
"%PS_EXE%" -NoExit -ExecutionPolicy Bypass -File "%~dp0Uninstall-StudyLock.ps1"
