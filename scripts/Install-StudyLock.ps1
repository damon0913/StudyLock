param(
    [string]$MainAccount = "",
    [string]$StudyAccount = "Study",
    [string]$StudyFolder = "",
    [switch]$NonInteractive,
    [switch]$UseDefaultIcon
)

$ErrorActionPreference = "Stop"

# Verify Administrator privileges
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host "This installer must be run as Administrator. Please double-click Install-StudyLock.cmd." -ForegroundColor Red
    exit 1
}

$root = Split-Path -Parent $PSScriptRoot
$buildDir = Join-Path $root "build"
$svcSrc = Join-Path $buildDir "StudyLockService.exe"
$uiSrc = Join-Path $buildDir "StudyLockUI.exe"

if (-not (Test-Path $svcSrc) -or -not (Test-Path $uiSrc)) {
    Write-Host "Compiled binaries not found in build\; running build.ps1 ..." -ForegroundColor Yellow
    if ($UseDefaultIcon) {
        & (Join-Path $PSScriptRoot "build.ps1") -UseDefaultIcon
    } else {
        & (Join-Path $PSScriptRoot "build.ps1")
    }
}

# Detect currently signed-in interactive user
$detectedMain = $env:USERNAME
try {
    $csUser = (Get-CimInstance Win32_ComputerSystem -ErrorAction SilentlyContinue).UserName
    if (-not [string]::IsNullOrWhiteSpace($csUser)) {
        if ($csUser.Contains("\")) {
            $detectedMain = $csUser.Split("\")[-1]
        } else {
            $detectedMain = $csUser
        }
    }
} catch {}

$dataDir = "C:\ProgramData\StudyLock"
$configPath = Join-Path $dataDir "config.json"
if (Test-Path $configPath) {
    try {
        $existingConfig = Get-Content -Path $configPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if ([string]::IsNullOrWhiteSpace($MainAccount) -and -not [string]::IsNullOrWhiteSpace($existingConfig.MainAccountName)) {
            $MainAccount = $existingConfig.MainAccountName
        }
        if ($StudyAccount -eq "Study" -and -not [string]::IsNullOrWhiteSpace($existingConfig.StudyAccountName)) {
            $StudyAccount = $existingConfig.StudyAccountName
        }
        if ([string]::IsNullOrWhiteSpace($StudyFolder) -and -not [string]::IsNullOrWhiteSpace($existingConfig.StudyFolderPath)) {
            $StudyFolder = $existingConfig.StudyFolderPath
        }
    } catch {}
}

if ([string]::IsNullOrWhiteSpace($MainAccount)) {
    $MainAccount = $detectedMain
}

if (-not $NonInteractive) {
    Write-Host "`n==============================================" -ForegroundColor Cyan
    Write-Host "  StudyLock Setup Wizard (Press Enter for defaults)" -ForegroundColor Cyan
    Write-Host "==============================================" -ForegroundColor Cyan

    $inMain = Read-Host "1/3 Main Account to lock [$MainAccount]"
    if (-not [string]::IsNullOrWhiteSpace($inMain)) { $MainAccount = $inMain.Trim() }

    $inStudy = Read-Host "2/3 Dedicated Study Account name [$StudyAccount]"
    if (-not [string]::IsNullOrWhiteSpace($inStudy)) { $StudyAccount = $inStudy.Trim() }

    $folderPrompt = if ([string]::IsNullOrWhiteSpace($StudyFolder)) { "optional, Enter to skip, '-' to clear" } else { "$StudyFolder (or '-' to clear)" }
    $inFolder = Read-Host "3/3 Shared Study folder shortcut path [$folderPrompt]"
    if ($inFolder -eq "-") {
        $StudyFolder = ""
    } elseif (-not [string]::IsNullOrWhiteSpace($inFolder)) {
        $StudyFolder = $inFolder.Trim().Trim('"')
    }
}

if ([string]::Equals($MainAccount, $StudyAccount, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Main Account and Study Account cannot be the same user ($MainAccount)!"
}

$programDir = "C:\Program Files\StudyLock"
$serviceName = "StudyLockService"

Write-Host "`n=== [1/6] Checking / Creating Standard Local Account '$StudyAccount' (Passwordless) ===" -ForegroundColor Cyan
$existingStudy = Get-LocalUser -Name $StudyAccount -ErrorAction SilentlyContinue
if (-not $existingStudy) {
    New-LocalUser -Name $StudyAccount -FullName $StudyAccount -Description "StudyLock dedicated standard focus account" -NoPassword -UserMayNotChangePassword | Out-Null
    Write-Host "Created passwordless local account: $StudyAccount" -ForegroundColor Green
} else {
    Write-Host "Account '$StudyAccount' already exists; ensuring it is enabled..." -ForegroundColor Yellow
    Enable-LocalUser -Name $StudyAccount
}

# Locale-independent group assignment via Well-Known SIDs (S-1-5-32-545 = Users, S-1-5-32-544 = Administrators)
try {
    Add-LocalGroupMember -SID "S-1-5-32-545" -Member $StudyAccount -ErrorAction Stop
} catch {
    if ($_.Exception.GetType().Name -ne "MemberExistsException" -and $_.FullyQualifiedErrorId -notmatch "MemberExists") {
        throw
    }
}

try {
    Remove-LocalGroupMember -SID "S-1-5-32-544" -Member $StudyAccount -ErrorAction Stop
    Write-Host "Removed '$StudyAccount' from Administrators so it remains a Standard User." -ForegroundColor Yellow
} catch {
    # Not a member of Administrators (expected)
}

Write-Host "`n=== [2/6] Stopping Existing Service & UI Processes ===" -ForegroundColor Cyan
Get-Process -Name "StudyLockUI" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
$existingSvc = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
if ($existingSvc) {
    if ($existingSvc.Status -ne "Stopped") {
        Stop-Service -Name $serviceName -Force -ErrorAction SilentlyContinue
    }
    sc.exe delete $serviceName | Out-Null

    # Poll up to 15 seconds until SCM finishes deleting the service handle (avoids Error 1072)
    for ($i = 0; $i -lt 30; $i++) {
        if (-not (Get-Service -Name $serviceName -ErrorAction SilentlyContinue)) { break }
        Start-Sleep -Milliseconds 500
    }
}

Write-Host "`n=== [3/6] Deploying Binaries, Applying NTFS ACLs & Syncing Configuration ===" -ForegroundColor Cyan
if (-not (Test-Path $programDir)) { New-Item -ItemType Directory -Path $programDir | Out-Null }
$svcInstalled = Join-Path $programDir "StudyLockService.exe"
$uiInstalled = Join-Path $programDir "StudyLockUI.exe"
Copy-Item -Path $svcSrc -Destination $svcInstalled -Force
Copy-Item -Path $uiSrc -Destination $uiInstalled -Force

$customIco = Join-Path $root "assets\custom.ico"
$defaultIco = Join-Path $root "assets\StudyLock.ico"
$icoSrc = if (-not $UseDefaultIcon -and (Test-Path $customIco)) { $customIco } else { $defaultIco }
$icoInstalled = Join-Path $programDir "StudyLock.ico"
if (Test-Path $icoSrc) {
    Copy-Item -Path $icoSrc -Destination $icoInstalled -Force
}

icacls $programDir /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" "*S-1-5-32-545:(OI)(CI)RX" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Failed to set ACL on $programDir" }

if (-not (Test-Path $dataDir)) { New-Item -ItemType Directory -Path $dataDir | Out-Null }
icacls $dataDir /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Failed to set ACL on $dataDir" }

# Single source of truth: let StudyLockService.exe initialize/sync config.json & resolve SIDs atomically
& $svcInstalled --init-config $MainAccount $StudyAccount $StudyFolder
if ($LASTEXITCODE -ne 0) { throw "Failed to initialize config.json via StudyLockService.exe" }

Write-Host "`n=== [4/6] Registering & Starting Windows Service ($serviceName) ===" -ForegroundColor Cyan
$binPath = "`"$svcInstalled`""
New-Service -Name $serviceName -BinaryPathName $binPath -DisplayName "StudyLock Focus Enforcement Service" -Description "StudyLock focus timer, Pomodoro, anti-AFK, and Main Account switch-guard service." -StartupType Automatic | Out-Null
sc.exe failure $serviceName reset= 86400 actions= restart/5000/restart/5000/restart/5000 | Out-Null
Start-Service -Name $serviceName
Start-Sleep -Seconds 2
$svcState = (Get-Service -Name $serviceName).Status
Write-Host "Service status: $svcState" -ForegroundColor Green

Write-Host "`n=== [5/6] Registering Machine-Wide Tray Startup & Shortcuts ===" -ForegroundColor Cyan
$runKey = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run"
Set-ItemProperty -Path $runKey -Name "StudyLockTray" -Value "`"$uiInstalled`" --tray"

$wsh = New-Object -ComObject WScript.Shell

$mainDesktop = "C:\Users\$MainAccount\Desktop"
if (-not (Test-Path $mainDesktop)) {
    $mainDesktop = [Environment]::GetFolderPath("Desktop")
}
if (Test-Path $mainDesktop) {
    $scMain = $wsh.CreateShortcut((Join-Path $mainDesktop "StudyLock.lnk"))
    $scMain.TargetPath = $uiInstalled
    $scMain.Description = "Open StudyLock Focus Dashboard"
    if (Test-Path $icoInstalled) { $scMain.IconLocation = "$icoInstalled,0" }
    $scMain.Save()
    Write-Host "Created Desktop shortcut: $mainDesktop\StudyLock.lnk" -ForegroundColor Green
}

$startMenu = "C:\ProgramData\Microsoft\Windows\Start Menu\Programs"
if (Test-Path $startMenu) {
    $scStart = $wsh.CreateShortcut((Join-Path $startMenu "StudyLock.lnk"))
    $scStart.TargetPath = $uiInstalled
    $scStart.Arguments = "--tray"
    $scStart.Description = "Launch StudyLock Tray Timer"
    if (Test-Path $icoInstalled) { $scStart.IconLocation = "$icoInstalled,0" }
    $scStart.Save()
}

Write-Host "`n=== [6/6] Launching Tray Agent (Standard User Token) & Health Check ===" -ForegroundColor Cyan
$launchedDeElevated = $false
try {
    $tempTask = "StudyLock_LaunchTrayOnce"
    $action = New-ScheduledTaskAction -Execute $uiInstalled -Argument "--tray"
    $principalTask = New-ScheduledTaskPrincipal -UserId $MainAccount -LogonType Interactive -RunLevel Limited
    Register-ScheduledTask -TaskName $tempTask -Action $action -Principal $principalTask -Force | Out-Null
    Start-ScheduledTask -TaskName $tempTask
    Start-Sleep -Seconds 1
    Unregister-ScheduledTask -TaskName $tempTask -Confirm:$false -ErrorAction SilentlyContinue
    $launchedDeElevated = $true
} catch {
    Start-Process -FilePath $uiInstalled -ArgumentList "--tray"
}

$uCheck = Get-LocalUser -Name $StudyAccount | Select-Object Name, Enabled, PasswordRequired
$sCheck = Get-Service -Name $serviceName | Select-Object Name, Status, StartType
Write-Host "`nInstallation complete! (De-elevated tray launch: $launchedDeElevated)" -ForegroundColor Green
$uCheck | Format-Table -AutoSize
$sCheck | Format-Table -AutoSize
Write-Host "Double-click 'StudyLock' on your Desktop to start your first focus session!" -ForegroundColor Yellow
