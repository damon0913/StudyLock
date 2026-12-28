using System;
using System.Collections.Generic;
using System.IO;
using StudyLock.Shared;

namespace StudyLock.Tests
{
    internal static class StudyLockTests
    {
        private static int _passed;
        private static int _failed;

        private static void Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.WriteLine("=== StudyLock 核心狀態機自動化測試 ===");

            Run("1. 04:00 AM 重置時間邊界計算", TestResetTimeCalculation);
            Run("2. 連續計時累加與達標自動解鎖", TestContinuousCountingAndCompletion);
            Run("3. 嚴格防掛機（4 分鐘閒置暫停與恢復）", TestStrictAntiAfkIdlePauseAndResume);
            Run("4. YouTube 教學片媒體偵測與 30 分鐘覆核", TestYouTubeMediaDetectionAnd30MinCheck);
            Run("5. 鎖屏、切走帳戶與無心跳暫停", TestLockScreenAndNoHeartbeatPause);
            Run("6. 電腦睡眠／時鐘跳躍零免費時間保護", TestSleepAndClockJumpProtection);
            Run("7. 番茄鐘 25-5 與 50-10 循環、休息免操作及跳過休息", TestPomodoroCyclesAndSkipBreak);
            Run("8. 達標時直接解鎖（唔強迫進入多餘休息段）", TestGoalCompletionPreemptsPomodoroBreak);
            Run("9. 翌日 04:00 AM 自動解鎖並記錄 ExpiredAtReset", TestDaily0400AutoExpiry);
            Run("10. 高阻力緊急解鎖伺服器冷卻與關閉重置", TestEmergencyUnlockServerSideCooldown);
            Run("11. 娛樂 App 黑名單比對規則", TestBlacklistMatching);
            Run("12. JSON 原子持久化與繁體中文往返讀寫", TestJsonStorageAtomicRoundTrip);
            Run("13. 實機 Win32 Session 與 Core Audio COM 介面驗證", TestLiveWin32AndCoreAudioInterop);
            Run("14. 繁體中文／English 雙語解析與緊急確認句切換", TestBilingualStringsAndEmergencyPhrases);

            Console.WriteLine("-----------------------------------------");
            Console.WriteLine(string.Format("結果：{0} 項通過，{1} 項失敗", _passed, _failed));
            Environment.Exit(_failed == 0 ? 0 : 1);
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void TestResetTimeCalculation()
        {
            DateTime evening = new DateTime(2026, 12, 28, 22, 30, 0, DateTimeKind.Local);
            DateTime r1 = LockEngine.ComputeNextResetTime(evening, 4);
            Assert(r1 == new DateTime(2026, 12, 29, 4, 0, 0, DateTimeKind.Local), "晚上 22:30 應對應翌日 04:00");

            DateTime earlyMorning = new DateTime(2026, 12, 29, 1, 15, 0, DateTimeKind.Local);
            DateTime r2 = LockEngine.ComputeNextResetTime(earlyMorning, 4);
            Assert(r2 == new DateTime(2026, 12, 29, 4, 0, 0, DateTimeKind.Local), "凌晨 01:15 應對應當日 04:00");

            DateTime exactReset = new DateTime(2026, 12, 29, 4, 0, 0, DateTimeKind.Local);
            DateTime r3 = LockEngine.ComputeNextResetTime(exactReset, 4);
            Assert(r3 == new DateTime(2026, 12, 30, 4, 0, 0, DateTimeKind.Local), "剛好 04:00 應對應明日 04:00");
        }

        private static void TestContinuousCountingAndCompletion()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 18, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            Assert(engine.StartLock(120, ClockModes.Continuous, 0, 0, local, utc, out err), "StartLock 應成功");
            Assert(engine.State.IsLocked, "啟動後應為鎖定狀態");

            TickResult last = null;
            for (int i = 1; i <= 120; i++)
            {
                last = engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 5, false, false);
            }

            Assert(last != null && last.JustCompleted, "第 120 秒應達標完成");
            Assert(!engine.State.IsLocked, "達標後主帳戶應解鎖");
            Assert(engine.State.Status == LockStatuses.Completed, "狀態應為 Completed");
            Assert(engine.History.Count == 1 && engine.History[0].EndReason == "Completed", "應寫入 Completed 歷史紀錄");
        }

        private static void TestStrictAntiAfkIdlePauseAndResume()
        {
            AppConfig cfg = new AppConfig();
            cfg.IdleTimeoutSeconds = 240; // 4 分鐘
            LockEngine engine = new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 18, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(600, ClockModes.Continuous, 0, 0, local, utc, out err);

            // 活躍 10 秒
            for (int i = 1; i <= 10; i++)
                engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 10, false, false);
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 10.0) < 0.01, "活躍期間應累積 10 秒");

            // 閒置 240 秒 -> 應暫停
            for (int i = 11; i <= 20; i++)
                engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 240, false, false);
            Assert(engine.State.Status == LockStatuses.PausedIdle, "閒置達 240 秒應為 PausedIdle");
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 10.0) < 0.01, "閒置期間不可增加累積時間");

            // 郁動滑鼠 (idle = 0) -> 應即時恢復計時
            engine.Tick(local.AddSeconds(21), utc.AddSeconds(21), true, true, true, 0, false, false);
            Assert(engine.State.Status == LockStatuses.Counting, "恢復操作應回到 Counting");
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 11.0) < 0.01, "恢復後應累積至 11 秒");
        }

        private static void TestYouTubeMediaDetectionAnd30MinCheck()
        {
            AppConfig cfg = new AppConfig();
            cfg.IdleTimeoutSeconds = 240;
            cfg.MediaDetectionEnabled = true;
            cfg.MediaIdleTimeoutSeconds = 1800; // 30 分鐘
            LockEngine engine = new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 18, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(3600, ClockModes.Continuous, 0, 0, local, utc, out err);

            // 睇 YouTube 教學片：無郁滑鼠 600 秒（10 分鐘）但 mediaPlaying = true -> 應照常計時
            engine.Tick(local.AddSeconds(1), utc.AddSeconds(1), true, true, true, 600, true, false);
            Assert(engine.State.Status == LockStatuses.CountingMedia, "播片時應進入 CountingMedia");
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 1.0) < 0.01, "播片 10 分鐘應正常計時");

            // 暫停影片 (mediaPlaying = false)，而滑鼠已 600 秒未郁 -> 即刻變返嚴格防掛機暫停
            engine.Tick(local.AddSeconds(2), utc.AddSeconds(2), true, true, true, 600, false, false);
            Assert(engine.State.Status == LockStatuses.PausedIdle, "暫停影片後應即刻變回 PausedIdle");
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 1.0) < 0.01, "暫停後唔應累加時間");

            // 播片但連續 1800 秒（30 分鐘）無郁滑鼠 -> 觸發覆核暫停
            engine.Tick(local.AddSeconds(3), utc.AddSeconds(3), true, true, true, 1800, true, false);
            Assert(engine.State.Status == LockStatuses.PausedMediaIdle, "連續播片 30 分鐘無操作應變 PausedMediaIdle");
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 1.0) < 0.01, "超過播片覆核上限不應累加時間");

            // 郁一下滑鼠確認仲喺位 -> 即刻繼續 CountingMedia
            engine.Tick(local.AddSeconds(4), utc.AddSeconds(4), true, true, true, 0, true, false);
            Assert(engine.State.Status == LockStatuses.CountingMedia, "郁動滑鼠後應恢復 CountingMedia");
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 2.0) < 0.01, "確認後應累加至 2 秒");
        }

        private static void TestLockScreenAndNoHeartbeatPause()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 19, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(600, ClockModes.Continuous, 0, 0, local, utc, out err);

            engine.Tick(local.AddSeconds(1), utc.AddSeconds(1), false, false, false, 0, false, false);
            Assert(engine.State.Status == LockStatuses.PausedAway && engine.State.AccumulatedSeconds == 0, "非 Study 帳戶應暫停");

            engine.Tick(local.AddSeconds(2), utc.AddSeconds(2), true, false, true, 0, true, false);
            Assert(engine.State.Status == LockStatuses.PausedLocked && engine.State.AccumulatedSeconds == 0, "鎖屏時即使播聲亦應暫停");

            engine.Tick(local.AddSeconds(3), utc.AddSeconds(3), true, true, false, 0, false, false);
            Assert(engine.State.Status == LockStatuses.PausedNoHeartbeat && engine.State.AccumulatedSeconds == 0, "關閉心跳程式應暫停");
        }

        private static void TestSleepAndClockJumpProtection()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 19, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(3600, ClockModes.Continuous, 0, 0, local, utc, out err);

            engine.Tick(local.AddSeconds(1), utc.AddSeconds(1), true, true, true, 0, false, false);
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 1.0) < 0.01, "正常 1 秒應累加");

            // 模擬電腦休眠 2 小時後醒來
            engine.Tick(local.AddHours(2), utc.AddHours(2), true, true, true, 0, false, false);
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 1.0) < 0.01, "休眠跳時 2 小時絕不可偷加免費時間");
        }

        private static void TestPomodoroCyclesAndSkipBreak()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 14, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            // 設定目標 60 分鐘，自訂番茄鐘 2 分鐘專注 / 1 分鐘休息方便密集驗證
            Assert(engine.StartLock(3600, ClockModes.Custom, 2, 1, local, utc, out err), "啟動自訂番茄鐘應成功");
            Assert(engine.State.PomodoroEnabled && engine.State.FocusMinutes == 2 && engine.State.BreakMinutes == 1, "番茄鐘參數應吻合");

            int t = 0;
            for (int i = 0; i < 120; i++)
            {
                t++;
                engine.Tick(local.AddSeconds(t), utc.AddSeconds(t), true, true, true, 0, false, false);
            }

            Assert(engine.State.InBreak, "滿 2 分鐘專注後應進入休息段");
            Assert(engine.State.CompletedPomodoros == 1, "應記錄完成 1 粒番茄");
            Assert(engine.State.LastPhaseEvent == "BreakStarted", "應觸發 BreakStarted 事件");
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 120.0) < 0.01, "專注累積應為 120 秒");

            // 休息段期間唔郁滑鼠 (idle = 500) 甚至離開畫面，休息仍正常倒數，且總專注時間不變
            for (int i = 0; i < 60; i++)
            {
                t++;
                engine.Tick(local.AddSeconds(t), utc.AddSeconds(t), true, true, true, 500, false, false);
            }

            Assert(!engine.State.InBreak, "60 秒休息結束應自動回到專注段");
            Assert(engine.State.LastPhaseEvent == "BreakEnded", "應觸發 BreakEnded 事件");
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 120.0) < 0.01, "休息時間絕不可計入總專注時長");
            Assert(engine.State.IsLocked, "休息結束仍未達總目標，主帳戶應維持鎖定");

            // 再做第 2 輪專注進入休息後測試「跳過休息」
            for (int i = 0; i < 120; i++)
            {
                t++;
                engine.Tick(local.AddSeconds(t), utc.AddSeconds(t), true, true, true, 0, false, false);
            }
            Assert(engine.State.InBreak && engine.State.CompletedPomodoros == 2, "應進入第 2 次休息");
            Assert(engine.SkipBreak(), "SkipBreak 應回傳 true");
            Assert(!engine.State.InBreak, "跳過後應立即回到專注階段");
        }

        private static void TestGoalCompletionPreemptsPomodoroBreak()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 15, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            // 目標 25 分鐘 + 25-5 番茄鐘 -> 剛好完成第 25 分鐘時應直接解鎖，唔好強迫再休 5 分鐘
            engine.StartLock(1500, ClockModes.Pomodoro25_5, 0, 0, local, utc, out err);
            for (int i = 1; i <= 1500; i++)
            {
                engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 0, false, false);
            }
            Assert(!engine.State.IsLocked && !engine.State.InBreak, "剛好達標時應直接解鎖，不可進入多餘休息");
            Assert(engine.State.Status == LockStatuses.Completed, "應標記為 Completed");
        }

        private static void TestDaily0400AutoExpiry()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 23, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(7200, ClockModes.Continuous, 0, 0, local, utc, out err);

            // 來到翌日凌晨 04:00:01
            DateTime nextMorningLocal = new DateTime(2026, 12, 29, 4, 0, 1, DateTimeKind.Local);
            TickResult res = engine.Tick(nextMorningLocal, nextMorningLocal.ToUniversalTime(), false, false, false, 0, false, false);

            Assert(res.JustExpired, "應觸發 JustExpired");
            Assert(!engine.State.IsLocked, "過凌晨 04:00 應自動解鎖主帳戶");
            Assert(engine.History.Count == 1 && engine.History[0].EndReason == "ExpiredAtReset", "應記錄 ExpiredAtReset");
        }

        private static void TestEmergencyUnlockServerSideCooldown()
        {
            AppConfig cfg = new AppConfig();
            cfg.EmergencyCooldownSeconds = 60;
            LockEngine engine = new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 20, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(7200, ClockModes.Continuous, 0, 0, local, utc, out err);
            Assert(engine.StartEmergency(), "啟動緊急冷卻應成功");

            // 跑 30 秒冷卻 -> 嘗試提早完成必須被拒絕
            for (int i = 1; i <= 30; i++)
                engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 0, false, true);

            Assert(!engine.CompleteEmergency(local.AddSeconds(30), out err), "未滿冷卻秒數必須拒絕解鎖");
            Assert(engine.State.IsLocked, "拒絕後應維持鎖定");

            // 關閉緊急視窗 (emergencyDialogOpen = false) -> 必須即刻歸零取消
            engine.Tick(local.AddSeconds(31), utc.AddSeconds(31), true, true, true, 0, false, false);
            Assert(!engine.State.EmergencyActive && engine.State.EmergencyElapsedSeconds == 0, "關閉緊急視窗後冷卻必須清零");

            // 重新啟動並完整跑完 60 秒冷卻
            Assert(engine.StartEmergency(), "重啟緊急冷卻應成功");
            for (int i = 32; i <= 92; i++)
                engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 0, false, true);

            Assert(engine.CompleteEmergency(local.AddSeconds(92), out err), "滿冷卻後應允許完成解鎖：" + err);
            Assert(!engine.State.IsLocked, "完成緊急解鎖後應解鎖主帳戶");
            Assert(engine.History.Count == 1 && engine.History[0].EndReason == "EmergencyUnlocked", "應寫入 EmergencyUnlocked 紀錄");
        }

        private static void TestBlacklistMatching()
        {
            AppConfig cfg = new AppConfig();
            cfg.BlacklistEnabled = true;
            cfg.BlacklistOnlyWhenLocked = false;
            cfg.BlacklistedProcesses = new List<string> { "Steam.exe", "discord" };

            LockEngine engine = new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>());
            Assert(engine.IsProcessBlacklisted("STEAM"), "應不分大小寫配對 steam");
            Assert(engine.IsProcessBlacklisted("Discord.exe"), "應自動去除 .exe 配對 discord");
            Assert(!engine.IsProcessBlacklisted("chrome"), "非黑名單程式不應被攔截");

            cfg.BlacklistOnlyWhenLocked = true;
            Assert(!engine.IsProcessBlacklisted("steam"), "設為僅鎖定期間封鎖時，未鎖定不應攔截");
        }

        private static void TestJsonStorageAtomicRoundTrip()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "StudyLockTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string cfgPath = Path.Combine(tmpDir, "config.json");
                AppConfig orig = new AppConfig();
                orig.IdleTimeoutSeconds = 180;
                orig.StudyFolderPath = @"C:\StudyNotes";
                orig.UiLanguage = UiLanguages.En;
                orig.EmergencyConfirmPhrase = "繁體中文測試確認句子";

                JsonStorage.SaveAtomic(cfgPath, orig);
                AppConfig loaded = JsonStorage.LoadOrDefault<AppConfig>(cfgPath);

                Assert(loaded.IdleTimeoutSeconds == 180, "IdleTimeoutSeconds 應還原");
                Assert(loaded.StudyFolderPath == @"C:\StudyNotes", "StudyFolderPath 應還原");
                Assert(loaded.UiLanguage == UiLanguages.En, "UiLanguage 應還原");
                Assert(loaded.EmergencyConfirmPhrase == "繁體中文測試確認句子", "繁體中文 UTF-8 內容應精準還原");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static void TestLiveWin32AndCoreAudioInterop()
        {
            List<WtsSessionInfo> sessions = Win32Interop.EnumerateSessions();
            bool isCi = string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.OrdinalIgnoreCase);

            if (!isCi)
            {
                Assert(sessions.Count > 0, "WTSEnumerateSessions 應至少回傳 1 個工作階段");
            }

            int idle = Win32Interop.GetIdleSeconds();
            Assert(idle >= 0, "GetIdleSeconds 應回傳非負數");

            float peak;
            string err;
            bool audioOk = MediaDetector.TryGetAudioPeak(out peak, out err);
            if (!audioOk && (isCi || (err != null && err.IndexOf("0x80070490", StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                Console.WriteLine("  [INFO] Headless environment without audio endpoint detected; skipped live peak check.");
                return;
            }
            Assert(audioOk, "Core Audio COM 音訊電平介面呼叫失敗：" + err);
            Assert(peak >= 0.0f && peak <= 1.0f, "音訊電平值應介於 0.0 至 1.0，實際：" + peak);
        }

        private static void TestBilingualStringsAndEmergencyPhrases()
        {
            Assert(Strings.ResolveIsChinese(UiLanguages.ZhTw), "zh-TW 應解析為中文");
            Assert(!Strings.ResolveIsChinese(UiLanguages.En), "en 應解析為英文");

            AppConfig cfg = new AppConfig();
            string zhPhrase = Strings.ResolveEmergencyPhrase(cfg, true);
            string enPhrase = Strings.ResolveEmergencyPhrase(cfg, false);
            Assert(zhPhrase.Contains("主帳戶"), "中文預設確認句應包含繁體中文內容");
            Assert(enPhrase.Contains("main account"), "英文預設確認句應包含英文內容");

            Assert(Strings.FormatDuration(5400, true) == "1 小時 30 分鐘", "中文時長格式應正確");
            Assert(Strings.FormatDuration(5400, false) == "1h 30m", "英文時長格式應正確");
            Assert(Strings.FormatClockMode(ClockModes.Pomodoro50_10, 50, 10, false) == "Pomodoro 50-10", "英文番茄鐘標籤應正確");
        }
    }
}
