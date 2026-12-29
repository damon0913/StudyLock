param(
    [switch]$UseDefaultIcon
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$buildDir = Join-Path $root "build"
if (-not (Test-Path $buildDir)) {
    New-Item -ItemType Directory -Path $buildDir | Out-Null
}

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "Cannot find .NET Framework 4.x compiler at: $csc"
}

$coreSharedFiles = @(
    (Join-Path $root "src\Shared\Strings.cs"),
    (Join-Path $root "src\Shared\Models.cs"),
    (Join-Path $root "src\Shared\LockEngine.cs"),
    (Join-Path $root "src\Shared\IpcProtocol.cs"),
    (Join-Path $root "src\Shared\Win32Interop.cs")
)

$mediaDetectorFile = Join-Path $root "src\Shared\MediaDetector.cs"

$serviceCoreFiles = @(
    (Join-Path $root "src\Service\ServiceLogger.cs"),
    (Join-Path $root "src\Service\ServiceControllerCore.cs")
)

$serviceFiles = $coreSharedFiles + $serviceCoreFiles + @(
    (Join-Path $root "src\Service\PipeServerHost.cs"),
    (Join-Path $root "src\Service\StudyLockWindowsService.cs"),
    (Join-Path $root "src\Service\ServiceProgram.cs")
)

$uiFiles = $coreSharedFiles + @($mediaDetectorFile) + @(
    (Join-Path $root "src\UI\Theme.cs"),
    (Join-Path $root "src\UI\FloatingPillForm.cs"),
    (Join-Path $root "src\UI\EmergencyUnlockForm.cs"),
    (Join-Path $root "src\UI\Tabs\StartFocusTab.cs"),
    (Join-Path $root "src\UI\Tabs\BlacklistTab.cs"),
    (Join-Path $root "src\UI\Tabs\SettingsTab.cs"),
    (Join-Path $root "src\UI\Tabs\HistoryTab.cs"),
    (Join-Path $root "src\UI\MainDashboardForm.cs"),
    (Join-Path $root "src\UI\TrayApplicationContext.cs"),
    (Join-Path $root "src\UI\UiProgram.cs")
)

$testFiles = $coreSharedFiles + @($mediaDetectorFile) + $serviceCoreFiles + @(
    (Join-Path $root "tests\StudyLockTests.cs")
)

$svcOut = Join-Path $buildDir "StudyLockService.exe"
$uiOut = Join-Path $buildDir "StudyLockUI.exe"
$testOut = Join-Path $buildDir "StudyLockTests.exe"

$customIco = Join-Path $root "assets\custom.ico"
$customPng = Join-Path $root "assets\custom.png"
$defaultIco = Join-Path $root "assets\StudyLock.ico"
$defaultPng = Join-Path $root "assets\StudyLock.png"

if (-not $UseDefaultIcon -and (Test-Path $customIco)) {
    $icoPath = $customIco
    $pngPath = if (Test-Path $customPng) { $customPng } else { $defaultPng }
    Write-Host "Using local custom icon: $icoPath" -ForegroundColor DarkCyan
} else {
    $icoPath = $defaultIco
    $pngPath = $defaultPng
    Write-Host "Using open-source default icon: $icoPath" -ForegroundColor DarkCyan
}

$iconArgs = @()
if (Test-Path $icoPath) { $iconArgs += "/win32icon:$icoPath" }
$uiResArgs = @()
if (Test-Path $pngPath) { $uiResArgs += "/resource:$pngPath,StudyLock.AppIcon.png" }

$strictFlags = @("/nologo", "/utf8output", "/codepage:65001", "/warn:4", "/warnaserror+", "/platform:x64", "/optimize+")

Write-Host "[1/3] Compiling StudyLockService.exe ..." -ForegroundColor Cyan
& $csc $strictFlags /target:exe `
    $iconArgs `
    /r:System.dll /r:System.Core.dll /r:System.ServiceProcess.dll /r:System.Web.Extensions.dll `
    /out:$svcOut $serviceFiles
if ($LASTEXITCODE -ne 0) { throw "StudyLockService.exe build failed" }

Write-Host "[2/3] Compiling StudyLockUI.exe ..." -ForegroundColor Cyan
& $csc $strictFlags /target:winexe `
    $iconArgs $uiResArgs `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.ServiceProcess.dll /r:System.Web.Extensions.dll `
    /out:$uiOut $uiFiles
if ($LASTEXITCODE -ne 0) { throw "StudyLockUI.exe build failed" }

Write-Host "[3/3] Compiling StudyLockTests.exe ..." -ForegroundColor Cyan
& $csc $strictFlags /target:exe `
    /r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll `
    /out:$testOut $testFiles
if ($LASTEXITCODE -ne 0) { throw "StudyLockTests.exe build failed" }

Write-Host "Build succeeded with zero warnings! Output: $buildDir" -ForegroundColor Green
