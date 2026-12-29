<p align="center">
  <img src="assets/StudyLock.png" width="96" height="96" alt="StudyLock Icon" />
</p>

<h1 align="center">StudyLock</h1>

<p align="center">
  <strong>A native, zero-dependency Windows 10/11 focus enforcer that locks your Main Account until you finish your study hours inside a dedicated distraction-free Study Account.</strong>
</p>

<p align="center">
  <a href="https://github.com/damon0913/StudyLock/actions/workflows/ci.yml"><img src="https://github.com/damon0913/StudyLock/actions/workflows/ci.yml/badge.svg" alt="CI Build & Test" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT License" /></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20(Home%20%26%20Pro)-0078D6.svg" alt="Windows 10/11" />
</p>

<p align="center">
  <b>English</b> | <a href="README.zh-TW.md">繁體中文</a>
</p>

---

## Why StudyLock?

Browser extensions and normal app blockers are trivial to uninstall or disable when willpower drops. **StudyLock** separates play and work at the **Windows User Account** level:

1. Start a session from your **Main Account** whenever you want to study (choose total hours/minutes + continuous or Pomodoro mode).
2. StudyLock safely switches you to the Windows sign-in screen (`WTSDisconnectSession` — **never closes your open work/tabs**!) and locks your Main Account behind a **`LocalSystem` Windows Service**.
3. Sign into your passwordless, clean **Standard User (`Study`)** account in 1 click. Because it has no Admin rights, you cannot stop the service, change the system clock, or tamper with timer files.
4. Once you accumulate your target focused study time, your Main Account unlocks automatically with a 1-click switch back.

---

## Features

- **Manual Launch + Two-Column Timer**: Set any total target duration (presets 1–4h or custom) paired with **Continuous**, **Pomodoro 25-5**, **Deep Pomodoro 50-10**, or **Custom Focus/Break** intervals.
- **Zero Lost Work (`WTSDisconnectSession`)**: Switching away from your Main Account—or getting bounced back if you peek before finishing—uses Fast User Switching disconnect rather than forced sign-out, keeping all open apps intact.
- **Strict Anti-AFK + Smart YouTube / Lecture Video Detection**:
  - Pauses automatically on keyboard/mouse inactivity (default **4 minutes**, configurable), screen lock (`Win+L`), sleep/hibernation, or closing the tray agent.
  - Uses Windows Core Audio per-session enumeration (`IAudioSessionManager2` + `IAudioMeterInformation`) scoped strictly to processes inside the `Study` user session—watching educational videos on YouTube/Coursera/VLC keeps counting (`Media Mode`), pausing the video (even in fullscreen) restores 4-minute Anti-AFK after a 5s speech-pause debounce, background music in your Main Account never bleeds over, and a configurable presence check (default **30 minutes**) prevents leaving playlists running overnight.
- **Pomodoro Breaks Done Right**: Break intervals require zero mouse movement so you can stretch and hydrate, do not eat into your focus target, can be skipped anytime, and keep your Main Account locked until the total goal is finished.
- **Study-Session App Blocklist**: Auto-closes distracting apps (Steam, Discord, games, custom `.exe`s) **strictly inside the Study session**—never touches apps left open in your Main Account.
- **Tamper-Resistant & Safe By Design**:
  - Kernel-authenticated Named Pipe IPC (`ImpersonateNamedPipeClient` + Windows SID matching + `Deny NetworkSid` + `StudyLockUI.exe` image verification + 64 KB bounded framing) and atomic `File.Replace` persistence with `.bak` auto-recovery inside NTFS ACL-locked `C:\ProgramData\StudyLock`.
  - Daily safety auto-reset at **04:00 AM** (configurable) so you can never be locked out permanently.
  - **High-Friction Emergency Unlock**: Requires manually typing a long confirmation sentence (copy/paste disabled) + waiting through a **15-minute** server-side cooldown (closing the window resets it).
- **Bilingual UI (English / 繁體中文)**: Auto-detects Windows display language and supports live switching inside Settings.
- **Zero Dependencies**: Pure native C# compiled with the `.NET Framework 4.8` compiler (`csc.exe`) already built into every Windows 10/11 PC (~130 KB total).

---

## Architecture

```mermaid
flowchart TB
    subgraph Main["Main Account (Admin)"]
        Dash["StudyLockUI.exe\nDashboard (Duration + Pomodoro / Blocklist / Settings)"]
    end

    subgraph Study["Study Account (Standard User, Passwordless)"]
        Tray["StudyLockUI.exe --tray\nSystem Tray + Toggleable Floating Pill + Emergency Dialog"]
        Det["GetLastInputInfo + OpenInputDesktop\n+ Core Audio Media Detector"]
        Tray --> Det
    end

    subgraph Svc0["Windows Session 0 (LocalSystem Service)"]
        Svc["StudyLockService.exe"]
        Pipe["Named Pipe IPC\n(Kernel Token Verification)"]
        Store[("C:\\ProgramData\\StudyLock\n(NTFS ACL: SYSTEM/Admin Only)")]
        Guard["WTS Session Guard\n& Study-Session App Blocker"]
        Svc --- Pipe
        Svc --- Store
        Svc --- Guard
    end

    Dash -- "START_LOCK / UPDATE_CONFIG" --> Pipe
    Tray -- "HEARTBEAT / SKIP_BREAK / EMERGENCY" --> Pipe
    Guard -- "4s Warning + WTSDisconnectSession" --> Main
    Guard -- "Close Blacklisted Apps" --> Study
```

---

## Installation

Works on **Windows 10 & Windows 11 (both Home and Pro)**, 64-bit.

### Option A: Download Prebuilt Release (Fastest)
1. Download `StudyLock-vX.Y.Z-win-x64.zip` from the [Releases](https://github.com/damon0913/StudyLock/releases) page and extract it.
2. Double-click **`scripts\Install-StudyLock.cmd`** and approve the Administrator (UAC) prompt.
3. Follow the 3-step Enter-to-accept wizard (confirm detected Main Account, Study account name, and optional shared study folder shortcut).
4. Double-click **StudyLock** on your Desktop!

> **About Windows SmartScreen**: Prebuilt open-source EXEs are unsigned, so SmartScreen may show a warning on first run. If you prefer zero warnings and 100% auditable binaries, use **Option B** below—it compiles natively in ~3 seconds with nothing to install.

### Option B: Build from Source in 3 Seconds (Zero SDK Needed)
```powershell
git clone https://github.com/damon0913/StudyLock.git
cd StudyLock
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
.\build\StudyLockTests.exe
```
Then double-click **`scripts\Install-StudyLock.cmd`**!

---

## Customizing Your App Icon

Want to use your own avatar or PNG/JPG/WebP image as the StudyLock icon without polluting Git?
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\make-icon.ps1 -SourceImage "C:\path\to\your-image.png"
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
```
`assets/custom.ico` and `assets/custom.png` are automatically picked up by local builds and ignored by `.gitignore`.

---

## Safety, Recovery & Uninstall

- **Never modifies your Main Account password or Microsoft Account.**
- **Normal Uninstall**: Double-click **`scripts\Uninstall-StudyLock.cmd`** (Admin). It cleanly removes the service, startup hook, files, and asks whether to keep or remove the `Study` account.
- **Ultimate Failsafe (Windows Safe Mode)**: If anything ever goes wrong while locked, boot into **Windows Safe Mode** (third-party services do not start in Safe Mode), sign into your Main Account normally, and run `scripts\Uninstall-StudyLock.cmd`.

---

## License

Licensed under the [MIT License](LICENSE).
