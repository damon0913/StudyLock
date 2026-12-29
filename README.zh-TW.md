<p align="center">
  <img src="assets/StudyLock.png" width="96" height="96" alt="StudyLock Icon" />
</p>

<h1 align="center">StudyLock</h1>

<p align="center">
  <strong>原生零外部依賴嘅 Windows 10/11 專注溫書強制鎖定工具：透過獨立無干擾 Study 標準帳戶同 SYSTEM 背景服務，溫夠鐘先解鎖返主帳戶。</strong>
</p>

<p align="center">
  <a href="https://github.com/damon0913/StudyLock/actions/workflows/ci.yml"><img src="https://github.com/damon0913/StudyLock/actions/workflows/ci.yml/badge.svg" alt="CI Build & Test" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT License" /></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20(Home%20%26%20Pro)-0078D6.svg" alt="Windows 10/11" />
</p>

<p align="center">
  <a href="README.md">English</a> | <b>繁體中文</b>
</p>

---

## 設計理念

普通瀏覽器外掛或番茄鐘好容易一時手痕就關掉或解除安裝。**StudyLock** 直接喺 **Windows 使用者帳戶層級** 將「溫書」同「娛樂」徹底隔離：

1. 平時喺主帳戶完全自由；想開始溫書時自己打開 StudyLock，自由指定今次目標時數同運作模式。
2. 系統透過 `WTSDisconnectSession` 切換返去登入畫面（**保留主帳戶開緊嘅所有視窗，唔會遺失未儲存檔案**），並由 `LocalSystem` Windows 服務守護，未達標誤入主帳戶會於 4 秒提示後自動切回登入畫面。
3. 一鍵進入無密碼、無 Admin 權限嘅乾淨 **`Study`** 標準使用者帳戶（改唔到系統時間、停唔到背景服務、亦竄改唔到狀態檔）。
4. 累積滿目標專注時間後，系統即刻彈出達標通知並提供一鍵切回主帳戶按鈕。

---

## 核心功能

- **雙欄式啟動畫面（總時長＋番茄鐘）**：自由輸入總專注小時／分鐘（含 1–4 小時快捷掣），並可選擇 **連續計時**、**經典番茄鐘 `25-5`**、**深度番茄鐘 `50-10`** 或 **自訂專注／休息分鐘**。
- **嚴格防掛機＋YouTube 教學片智能偵測**：
  - 一般溫書超過設定門檻（預設 **4 分鐘**）無鍵鼠操作、鎖屏（`Win+L`）、電腦休眠或關閉計時器即刻暫停，唔會偷送時間。
  - 內建 Windows Core Audio 逐工作階段音訊偵測（`IAudioSessionManager2` + `IAudioMeterInformation`），**嚴格只計算 `Study` 帳戶自身進程發出嘅音訊**（主帳戶背景播歌絕不串音）；睇 YouTube／教學影片時自動切換為「影片計時中」，一旦暫停影片（即使全螢幕）於 5 秒防抖後即恢復 4 分鐘嚴格防掛機，並設有連續 **30 分鐘**（可調）無操作溫和覆核。
- **番茄鐘休息體驗**：休息段唔需要郁滑鼠（方便起身飲水拉筋），唔計入總專注時長、支援一鍵「跳過休息」，期間主帳戶維持鎖定。
- **Study 專用娛樂 App 黑名單**：可於主帳戶自訂黑名單（如 Steam、Discord、遊戲等），服務只針對 **`Study` Session** 自動關閉黑名單程式，絕不影響主帳戶背景開緊嘅程式。
- **多層防呆與安全網**：
  - 核心層 Named Pipe 身分與 SID 驗證（`ImpersonateNamedPipeClient`＋`Deny NetworkSid`＋`StudyLockUI.exe` 映像核驗＋64 KB 防 DoS 限長）＋ `File.Replace` 真原子存檔與 `.bak` 損毀自救＋ NTFS ACL 鎖定 `C:\ProgramData\StudyLock`。
  - **翌日凌晨 04:00 自動解鎖重置**（可自訂），絕唔會將自己永久鎖死。
  - **高阻力緊急解鎖**：必須禁用貼上手動輸入長確認句，再保持視窗開啟等完 **15 分鐘** 伺服器冷卻倒數（中途關閉視窗即歸零）。
- **繁體中文／English 雙語介面**：自動跟隨 Windows 顯示語言，亦可於「系統設定」即時切換。
- **零外部相依**：純原生 C#，使用每部 Windows 10/11 內建嘅 `.NET Framework 4.8` 編譯器（`csc.exe`）即可 3 秒編譯完成（總體積約 130 KB）。

---

## 安裝方式

支援 **Windows 10 與 Windows 11（Home 及 Pro 均適用）** 64-bit。

### 方法 A：直接下載預先編譯版（最快捷）
1. 前往 [Releases](https://github.com/damon0913/StudyLock/releases) 下載最新 `StudyLock-vX.Y.Z-win-x64.zip` 並解壓。
2. 雙擊 **`scripts\Install-StudyLock.cmd`** 並允許系統管理員（UAC）權限。
3. 跟著極簡 3 步精靈按 Enter 確認（自動偵測主帳戶、Study 帳戶名稱、選填共用溫書資料夾捷徑路徑）。
4. 雙擊桌面嘅 **StudyLock** 即可開始使用（建議先用 2 分鐘實測一次全流程）！

> **關於 Windows SmartScreen 提示**：開源免費工具未購買商業程式碼簽章，直接下載 EXE 可能會見到 SmartScreen 警告。如果你想 100% 自行驗證並零警告執行，直接用下面 **方法 B**，唔使裝任何開發工具，3 秒就能自己編譯。

### 方法 B：3 秒由原始碼原生編譯（零 SDK 需求）
```powershell
git clone https://github.com/damon0913/StudyLock.git
cd StudyLock
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
.\build\StudyLockTests.exe
```
編譯並跑完測試後，雙擊 **`scripts\Install-StudyLock.cmd`** 完成安裝！

---

## 自訂專屬應用程式圖示

想換成自己鍾意嘅 PNG / JPG / WebP 頭像做 StudyLock 圖示：
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\make-icon.ps1 -SourceImage "C:\path\to\your-image.png"
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
```
系統會產生受 `.gitignore` 保護嘅 `assets\custom.ico`，本地編譯與安裝時會自動優先採用。

---

## 安全須知、救援與完全移除

- **絕唔會修改你主帳戶嘅密碼或 Microsoft Account 狀態。**
- **正常移除**：雙擊 **`scripts\Uninstall-StudyLock.cmd`**（需管理員權限），會完整停止並移除服務、開機啟動項與程式檔案，並詢問要保留或刪除 `Study` 本機帳戶。
- **終極救援（Windows 安全模式）**：萬一鎖定期間遇上任何系統異常，隨時重啟進入 **Windows 安全模式（Safe Mode）**（安全模式下第三方服務不會啟動），即可直接登入主帳戶並執行 `scripts\Uninstall-StudyLock.cmd` 完全移除。

---

## 授權條款

本專案以 [MIT License](LICENSE) 開源釋出。
