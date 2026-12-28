$ErrorActionPreference = "Continue"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host "This uninstaller must be run as Administrator. Please double-click Uninstall-StudyLock.cmd." -ForegroundColor Red
    exit 1
}

$serviceName = "StudyLockService"
$programDir = "C:\Program Files\StudyLock"
$dataDir = "C:\ProgramData\StudyLock"
$configPath = Join-Path $dataDir "config.json"

$mainUser = $env:USERNAME
$studyUser = "Study"
if (Test-Path $configPath) {
    try {
        $cfg = Get-Content -Path $configPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if (-not [string]::IsNullOrWhiteSpace($cfg.MainAccountName)) { $mainUser = $cfg.MainAccountName }
        if (-not [string]::IsNullOrWhiteSpace($cfg.StudyAccountName)) { $studyUser = $cfg.StudyAccountName }
    } catch {}
}

Write-Host "=== Uninstalling StudyLock ===" -ForegroundColor Cyan

Get-Process -Name "StudyLockUI" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

$svc = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
if ($svc) {
    Stop-Service -Name $serviceName -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2
    sc.exe delete $serviceName | Out-Null
    Write-Host "Stopped and removed Windows Service: $serviceName" -ForegroundColor Green
}

Remove-ItemProperty -Path "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run" -Name "StudyLockTray" -ErrorAction SilentlyContinue

$desktopCandidates = @(
    "C:\Users\$mainUser\Desktop\StudyLock.lnk",
    (Join-Path ([Environment]::GetFolderPath("Desktop")) "StudyLock.lnk")
) | Select-Object -Unique
foreach ($lnk in $desktopCandidates) {
    Remove-Item -Path $lnk -Force -ErrorAction SilentlyContinue
}
Remove-Item -Path "C:\ProgramData\Microsoft\Windows\Start Menu\Programs\StudyLock.lnk" -Force -ErrorAction SilentlyContinue

if (Test-Path $programDir) {
    Remove-Item -Path $programDir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "Removed: $programDir" -ForegroundColor Green
}
if (Test-Path $dataDir) {
    Remove-Item -Path $dataDir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "Removed: $dataDir" -ForegroundColor Green
}

$existingStudy = Get-LocalUser -Name $studyUser -ErrorAction SilentlyContinue
if ($existingStudy) {
    $ans = Read-Host "Also delete local Windows account '$studyUser'? (Your shared folders will NOT be affected; type Y to delete, or press Enter to keep)"
    if ($ans -eq "Y" -or $ans -eq "y") {
        Remove-LocalUser -Name $studyUser
        Write-Host "Deleted local account: $studyUser" -ForegroundColor Yellow
    } else {
        Write-Host "Kept local account: $studyUser" -ForegroundColor Green
    }
}

Write-Host "StudyLock has been safely uninstalled." -ForegroundColor Green
