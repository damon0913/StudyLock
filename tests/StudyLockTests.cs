using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using StudyLock.Service;
using StudyLock.Shared;

namespace StudyLock.Tests
{
    internal static class StudyLockTests
    {
        private static int _passed;
        private static int _failed;

        private class InMemoryPersistence : IServicePersistence
        {
            public bool FailNextCommit { get; set; }
            public int CommitCount { get; private set; }
            public PersistenceSnapshot LastSnapshot { get; private set; }

            public bool TryCommit(PersistenceSnapshot snapshot, out string error)
            {
                if (FailNextCommit)
                {
                    error = "Simulated disk full / I/O failure";
                    return false;
                }
                error = "";
                CommitCount++;
                LastSnapshot = snapshot;
                return true;
            }
        }

        private static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== StudyLock v1.1 Automated Verification Suite (24 Tests) ===");

            Run("01. 04:00 AM daily reset boundary calculation", TestResetTimeCalculation);
            Run("02. Continuous focus counting & goal completion", TestContinuousCountingAndCompletion);
            Run("03. Strict Anti-AFK (4m idle pause & resume)", TestStrictAntiAfkIdlePauseAndResume);
            Run("04. YouTube lecture audio mode & 30m presence check", TestYouTubeMediaDetectionAnd30MinCheck);
            Run("05. Lock screen, away session & missing heartbeat pause", TestLockScreenAndNoHeartbeatPause);
            Run("06. System sleep & clock jump zero-free-time protection", TestSleepAndClockJumpProtection);
            Run("07. Pomodoro cycles, mouse-free breaks & SkipBreak", TestPomodoroCyclesAndSkipBreak);
            Run("08. Goal completion preempts unnecessary final break", TestGoalCompletionPreemptsPomodoroBreak);
            Run("09. Daily 04:00 AM auto-expiry (ExpiredAtReset)", TestDaily0400AutoExpiry);
            Run("10. Server-side emergency phrase verification & cooldown", TestEmergencyUnlockServerSideCooldown);
            Run("11. Distraction app blocklist matching rules", TestBlacklistMatching);
            Run("12. Atomic File.Replace persistence & UTF-8 round-trip", TestJsonStorageAtomicRoundTrip);
            Run("13. Corrupted / 0-byte JSON automatic .bak recovery", TestCorruptedJsonBackupRecovery);
            Run("14. Bilingual strings & custom emergency phrase override", TestBilingualStringsAndEmergencyPhrases);
            Run("15. AppConfig.Normalize clamping & Study client sanitization", TestAppConfigNormalizeAndSanitization);
            Run("16. MediaDetector 5-second speech-pause holdover debounce", TestMediaDetectorHoldoverDebounce);
            Run("17. PipeFraming 64 KB max-length & timeout DoS protection", TestPipeFramingBoundsAndTimeout);
            Run("18. Service SID auth & UAC split-token Main Account access", TestServiceSidAndSplitTokenAuth);
            Run("19. Service role isolation (Study & third-party restrictions)", TestServiceRoleIsolationMatrix);
            Run("20. Service trusted UI binary enforcement (blocks fake heartbeat)", TestServiceTrustedBinaryEnforcement);
            Run("21. Service persistence failure rollback & error reporting", TestServicePersistenceFailureRollback);
            Run("22. Service EMERGENCY_PING decoupling (no HEARTBEAT race)", TestServiceEmergencyPingNoHeartbeatRace);
            Run("23. ServiceLogger thread-safe concurrent writes & rotation", TestServiceLoggerConcurrencyAndRotation);
            Run("24. Live Win32 WTS, Process Image, SID & Per-Session Audio COM", TestLiveWin32AndPerSessionCoreAudioInterop);

            Console.WriteLine("--------------------------------------------------------------");
            Console.WriteLine(string.Format("Summary: {0} passed, {1} failed", _passed, _failed));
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
                Console.WriteLine("[FAIL] " + name + Environment.NewLine + ex);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void TestResetTimeCalculation()
        {
            DateTime evening = new DateTime(2026, 12, 28, 22, 30, 0, DateTimeKind.Local);
            Assert(LockEngine.ComputeNextResetTime(evening, 4) == new DateTime(2026, 12, 29, 4, 0, 0, DateTimeKind.Local), "22:30 -> tomorrow 04:00");

            DateTime earlyMorning = new DateTime(2026, 12, 29, 1, 15, 0, DateTimeKind.Local);
            Assert(LockEngine.ComputeNextResetTime(earlyMorning, 4) == new DateTime(2026, 12, 29, 4, 0, 0, DateTimeKind.Local), "01:15 -> today 04:00");

            DateTime exactReset = new DateTime(2026, 12, 29, 4, 0, 0, DateTimeKind.Local);
            Assert(LockEngine.ComputeNextResetTime(exactReset, 4) == new DateTime(2026, 12, 30, 4, 0, 0, DateTimeKind.Local), "04:00 -> tomorrow 04:00");
        }

        private static void TestContinuousCountingAndCompletion()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 18, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            Assert(engine.StartLock(120, ClockModes.Continuous, 0, 0, local, utc, out err), "StartLock should succeed");
            Assert(engine.State.IsLocked, "Should be locked");

            TickResult last = null;
            for (int i = 1; i <= 120; i++)
            {
                last = engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 5, false, false);
            }

            Assert(last != null && last.JustCompleted, "Should complete at 120s");
            Assert(!engine.State.IsLocked, "Main account should unlock");
            Assert(engine.State.Status == LockStatuses.Completed, "Status should be Completed");
            Assert(engine.History.Count == 1 && engine.History[0].EndReason == "Completed", "Should record Completed history");
        }

        private static void TestStrictAntiAfkIdlePauseAndResume()
        {
            AppConfig cfg = new AppConfig { IdleTimeoutSeconds = 240 };
            LockEngine engine = new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 18, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(600, ClockModes.Continuous, 0, 0, local, utc, out err);

            for (int i = 1; i <= 10; i++)
                engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 10, false, false);
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 10.0) < 0.01, "Active 10s");

            for (int i = 11; i <= 20; i++)
                engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 240, false, false);
            Assert(engine.State.Status == LockStatuses.PausedIdle, "PausedIdle at 240s");
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 10.0) < 0.01, "No progress while idle");

            engine.Tick(local.AddSeconds(21), utc.AddSeconds(21), true, true, true, 0, false, false);
            Assert(engine.State.Status == LockStatuses.Counting, "Resumed Counting");
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 11.0) < 0.01, "Accumulated 11s");
        }

        private static void TestYouTubeMediaDetectionAnd30MinCheck()
        {
            AppConfig cfg = new AppConfig
            {
                IdleTimeoutSeconds = 240,
                MediaDetectionEnabled = true,
                MediaIdleTimeoutSeconds = 1800
            };
            LockEngine engine = new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 18, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(3600, ClockModes.Continuous, 0, 0, local, utc, out err);

            engine.Tick(local.AddSeconds(1), utc.AddSeconds(1), true, true, true, 600, true, false);
            Assert(engine.State.Status == LockStatuses.CountingMedia, "Should enter CountingMedia");
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 1.0) < 0.01, "Should count during video");

            engine.Tick(local.AddSeconds(2), utc.AddSeconds(2), true, true, true, 600, false, false);
            Assert(engine.State.Status == LockStatuses.PausedIdle, "Pausing video immediately restores strict PausedIdle");

            engine.Tick(local.AddSeconds(3), utc.AddSeconds(3), true, true, true, 1800, true, false);
            Assert(engine.State.Status == LockStatuses.PausedMediaIdle, "30m continuous media triggers PausedMediaIdle");

            engine.Tick(local.AddSeconds(4), utc.AddSeconds(4), true, true, true, 0, true, false);
            Assert(engine.State.Status == LockStatuses.CountingMedia && Math.Abs(engine.State.AccumulatedSeconds - 2.0) < 0.01, "Mouse nudge resumes CountingMedia");
        }

        private static void TestLockScreenAndNoHeartbeatPause()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 19, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(600, ClockModes.Continuous, 0, 0, local, utc, out err);

            engine.Tick(local.AddSeconds(1), utc.AddSeconds(1), false, false, false, 0, false, false);
            Assert(engine.State.Status == LockStatuses.PausedAway && engine.State.AccumulatedSeconds == 0, "PausedAway");

            engine.Tick(local.AddSeconds(2), utc.AddSeconds(2), true, false, true, 0, true, false);
            Assert(engine.State.Status == LockStatuses.PausedLocked && engine.State.AccumulatedSeconds == 0, "PausedLocked even if audio active");

            engine.Tick(local.AddSeconds(3), utc.AddSeconds(3), true, true, false, 0, false, false);
            Assert(engine.State.Status == LockStatuses.PausedNoHeartbeat && engine.State.AccumulatedSeconds == 0, "PausedNoHeartbeat");
        }

        private static void TestSleepAndClockJumpProtection()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 19, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(3600, ClockModes.Continuous, 0, 0, local, utc, out err);

            engine.Tick(local.AddSeconds(1), utc.AddSeconds(1), true, true, true, 0, false, false);
            engine.Tick(local.AddHours(2), utc.AddHours(2), true, true, true, 0, false, false);
            Assert(Math.Abs(engine.State.AccumulatedSeconds - 1.0) < 0.01, "2-hour sleep jump must grant 0 seconds");
        }

        private static void TestPomodoroCyclesAndSkipBreak()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 14, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            Assert(engine.StartLock(3600, ClockModes.Custom, 1, 1, local, utc, out err), "1m-1m custom Pomodoro allowed");
            Assert(engine.State.PomodoroEnabled && engine.State.FocusMinutes == 1 && engine.State.BreakMinutes == 1, "1m-1m params");

            int t = 0;
            for (int i = 0; i < 60; i++)
            {
                t++;
                engine.Tick(local.AddSeconds(t), utc.AddSeconds(t), true, true, true, 0, false, false);
            }
            Assert(engine.State.InBreak && engine.State.CompletedPomodoros == 1, "Entered break");

            for (int i = 0; i < 60; i++)
            {
                t++;
                engine.Tick(local.AddSeconds(t), utc.AddSeconds(t), true, true, true, 999, false, false);
            }
            Assert(!engine.State.InBreak && Math.Abs(engine.State.AccumulatedSeconds - 60.0) < 0.01, "Break finished without adding focus time");

            for (int i = 0; i < 60; i++)
            {
                t++;
                engine.Tick(local.AddSeconds(t), utc.AddSeconds(t), true, true, true, 0, false, false);
            }
            Assert(engine.State.InBreak && engine.SkipBreak() && !engine.State.InBreak, "SkipBreak resumes focus");
        }

        private static void TestGoalCompletionPreemptsPomodoroBreak()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 15, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(1500, ClockModes.Pomodoro25_5, 0, 0, local, utc, out err);
            for (int i = 1; i <= 1500; i++)
                engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 0, false, false);

            Assert(!engine.State.IsLocked && !engine.State.InBreak && engine.State.Status == LockStatuses.Completed, "Unlocks directly");
        }

        private static void TestDaily0400AutoExpiry()
        {
            LockEngine engine = new LockEngine(new AppConfig(), new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 23, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(7200, ClockModes.Continuous, 0, 0, local, utc, out err);

            DateTime nextMorning = new DateTime(2026, 12, 29, 4, 0, 1, DateTimeKind.Local);
            TickResult res = engine.Tick(nextMorning, nextMorning.ToUniversalTime(), false, false, false, 0, false, false);
            Assert(res.JustExpired && !engine.State.IsLocked && engine.History[0].EndReason == "ExpiredAtReset", "ExpiredAtReset");
        }

        private static void TestEmergencyUnlockServerSideCooldown()
        {
            AppConfig cfg = new AppConfig { EmergencyCooldownSeconds = 60, UiLanguage = UiLanguages.En };
            LockEngine engine = new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>());
            DateTime local = new DateTime(2026, 12, 28, 20, 0, 0, DateTimeKind.Local);
            DateTime utc = local.ToUniversalTime();

            string err;
            engine.StartLock(7200, ClockModes.Continuous, 0, 0, local, utc, out err);

            // 錯誤確認句必須由伺服器端直接拒絕
            Assert(!engine.StartEmergency("wrong sentence", utc, out err), "Server must reject wrong emergency phrase");

            string validPhrase = Strings.DefaultEmergencyPhrase(false);
            Assert(engine.StartEmergency(validPhrase, utc, out err), "Server accepts exact phrase: " + err);

            for (int i = 1; i <= 30; i++)
                engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 0, false, true);

            Assert(!engine.CompleteEmergency(validPhrase, local.AddSeconds(30), out err), "Rejects premature completion");

            // 超過 4 秒緩衝無 EMERGENCY_PING（關閉視窗）-> 自動清零取消
            engine.Tick(local.AddSeconds(36), utc.AddSeconds(36), true, true, true, 0, false, false);
            Assert(!engine.State.EmergencyActive && engine.State.EmergencyElapsedSeconds == 0, "Missing ping cancels cooldown");

            // 重新啟動並完成 60s 冷卻（同時驗證完成時亦會核對確認句）
            Assert(engine.StartEmergency(validPhrase, utc.AddSeconds(37), out err), "Restart emergency");
            for (int i = 38; i <= 98; i++)
                engine.Tick(local.AddSeconds(i), utc.AddSeconds(i), true, true, true, 0, false, true);

            Assert(!engine.CompleteEmergency("tampered", local.AddSeconds(98), out err), "CompleteEmergency also checks phrase");
            Assert(engine.CompleteEmergency(validPhrase, local.AddSeconds(98), out err), "CompleteEmergency succeeds: " + err);
            Assert(!engine.State.IsLocked && engine.History[0].EndReason == "EmergencyUnlocked", "Unlocked & logged");
        }

        private static void TestBlacklistMatching()
        {
            AppConfig cfg = new AppConfig
            {
                BlacklistEnabled = true,
                BlacklistOnlyWhenLocked = false,
                BlacklistedProcesses = new List<string> { "Steam.exe", "discord" }
            };
            LockEngine engine = new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>());
            Assert(engine.IsProcessBlacklisted("STEAM"), "Case-insensitive steam");
            Assert(engine.IsProcessBlacklisted("Discord.exe"), "Strips .exe");
            Assert(!engine.IsProcessBlacklisted("chrome"), "Allows chrome");

            cfg.BlacklistOnlyWhenLocked = true;
            Assert(!engine.IsProcessBlacklisted("steam"), "Respects BlacklistOnlyWhenLocked");
        }

        private static void TestJsonStorageAtomicRoundTrip()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "StudyLockTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string cfgPath = Path.Combine(tmpDir, "config.json");
                AppConfig orig = new AppConfig
                {
                    IdleTimeoutSeconds = 180,
                    StudyFolderPath = @"C:\StudyNotes",
                    UiLanguage = UiLanguages.En,
                    EmergencyConfirmPhrase = "繁體中文測試確認句子"
                };

                // 第一次寫入（File.Move）+ 第二次覆寫（File.Replace 建立 .bak）
                JsonStorage.SaveAtomic(cfgPath, orig);
                orig.IdleTimeoutSeconds = 300;
                JsonStorage.SaveAtomic(cfgPath, orig);

                Assert(File.Exists(cfgPath + ".bak"), "File.Replace must maintain .bak backup file");
                AppConfig loaded = JsonStorage.LoadOrDefault<AppConfig>(cfgPath);
                Assert(loaded.IdleTimeoutSeconds == 300 && loaded.StudyFolderPath == @"C:\StudyNotes", "Reloaded latest atomic values");
                Assert(loaded.EmergencyConfirmPhrase == "繁體中文測試確認句子", "Preserved UTF-8 Traditional Chinese");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static void TestCorruptedJsonBackupRecovery()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "StudyLockBak_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string cfgPath = Path.Combine(tmpDir, "config.json");
                AppConfig v1 = new AppConfig { MainAccountName = "Alice", IdleTimeoutSeconds = 180 };
                JsonStorage.SaveAtomic(cfgPath, v1);

                AppConfig v2 = new AppConfig { MainAccountName = "Alice", IdleTimeoutSeconds = 240 };
                JsonStorage.SaveAtomic(cfgPath, v2); // .bak now holds v1 (MainAccountName = "Alice")

                // 模擬斷電損毀主檔（0 bytes 或半截亂碼）
                File.WriteAllText(cfgPath, "{corrupted-truncated-json");

                List<string> warnings = new List<string>();
                AppConfig recovered = JsonStorage.LoadOrDefault<AppConfig>(cfgPath, delegate(string w) { warnings.Add(w); });

                Assert(recovered.MainAccountName == "Alice", "Must recover MainAccountName from .bak instead of wiping to blank!");
                Assert(warnings.Count >= 2, "Must log corruption warning and successful recovery notice");
                Assert(File.Exists(cfgPath + ".corrupt"), "Corrupted primary file archived to .corrupt");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static void TestBilingualStringsAndEmergencyPhrases()
        {
            Assert(Strings.ResolveIsChinese(UiLanguages.ZhTw), "zh-TW -> true");
            Assert(!Strings.ResolveIsChinese(UiLanguages.En), "en -> false");

            AppConfig cfg = new AppConfig();
            Assert(Strings.ResolveEmergencyPhrase(cfg, true).Contains("主帳戶"), "Default zh phrase");
            Assert(Strings.ResolveEmergencyPhrase(cfg, false).Contains("main account"), "Default en phrase");

            cfg.EmergencyConfirmPhrase = "Custom override phrase";
            Assert(Strings.ResolveEmergencyPhrase(cfg, true) == "Custom override phrase", "Custom override honored");
        }

        private static void TestAppConfigNormalizeAndSanitization()
        {
            AppConfig cfg = new AppConfig
            {
                IdleTimeoutSeconds = 5,
                MediaIdleTimeoutSeconds = -10,
                ResetHour = 99,
                EmergencyCooldownSeconds = 10,
                LastTargetMinutes = 99999,
                LastCustomFocusMinutes = 999,
                LastCustomBreakMinutes = 0,
                UiLanguage = "invalid-lang",
                MainAccountSid = "S-1-5-21-111-1001"
            };
            cfg.Normalize();

            Assert(cfg.IdleTimeoutSeconds == 60, "Clamped min idle");
            Assert(cfg.MediaIdleTimeoutSeconds == 0, "Clamped min media");
            Assert(cfg.ResetHour == 4, "Reset invalid hour to 4");
            Assert(cfg.EmergencyCooldownSeconds == 60, "Clamped min emergency");
            Assert(cfg.LastTargetMinutes == 16 * 60, "Clamped max 16h target");
            Assert(cfg.LastCustomFocusMinutes == 180 && cfg.LastCustomBreakMinutes == 5, "Clamped custom Pomodoro");
            Assert(cfg.UiLanguage == UiLanguages.Auto, "Invalid language normalized to auto");

            AppConfig studySafe = cfg.CloneForStudyClient();
            Assert(string.IsNullOrEmpty(studySafe.MainAccountSid) && studySafe.BlacklistedProcesses.Count == 0, "Sanitized sensitive fields for Study client");
        }

        private static void TestMediaDetectorHoldoverDebounce()
        {
            MediaDetector detector = new MediaDetector(5.0);
            DateTime t0 = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);

            Assert(!detector.EvaluateWithHoldover(false, t0), "Initially false");
            Assert(detector.EvaluateWithHoldover(true, t0.AddSeconds(1)), "Active audio -> true");
            Assert(detector.EvaluateWithHoldover(false, t0.AddSeconds(4)), "3s speech pause within 5s holdover -> still true");
            Assert(!detector.EvaluateWithHoldover(false, t0.AddSeconds(7)), "6s silence (>5s holdover) -> immediately false");
        }

        private static void TestPipeFramingBoundsAndTimeout()
        {
            byte[] validBytes = Encoding.UTF8.GetBytes("{\"Action\":\"GET_STATUS\"}\r\n");
            using (MemoryStream ms = new MemoryStream(validBytes))
            {
                string line = PipeFraming.ReadBoundedLineWithTimeout(ms, 1024, 1000);
                Assert(line == "{\"Action\":\"GET_STATUS\"}", "Chunked bounded reader parses clean JSON line");
            }

            // 超過上限且無換行符 -> 必須立即拋出 InvalidDataException 防 OOM
            byte[] oversized = new byte[2048];
            for (int i = 0; i < oversized.Length; i++) oversized[i] = (byte)'A';
            using (MemoryStream msBig = new MemoryStream(oversized))
            {
                bool threwOversize = false;
                try
                {
                    PipeFraming.ReadBoundedLineWithTimeout(msBig, 512, 1000);
                }
                catch (InvalidDataException)
                {
                    threwOversize = true;
                }
                Assert(threwOversize, "Must reject payload exceeding maxBytes");
            }
        }

        private static void TestServiceSidAndSplitTokenAuth()
        {
            AppConfig cfg = new AppConfig
            {
                MainAccountName = "MainUser",
                MainAccountSid = "S-1-5-21-100-1001",
                StudyAccountName = "Study",
                StudyAccountSid = "S-1-5-21-100-1002"
            };
            InMemoryPersistence mem = new InMemoryPersistence();
            ServiceControllerCore core = new ServiceControllerCore(new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>()), mem, null);

            // 模擬 UAC Split Token：MainUser 處於 Medium Integrity（IsElevatedAdmin == false），且甚至改咗帳戶顯示名，仍可憑 SID 通過授權！
            CallerContext splitTokenMain = new CallerContext
            {
                UserSid = "S-1-5-21-100-1001",
                ShortUserName = "RenamedMainUser",
                IsElevatedAdmin = false,
                SessionId = 1,
                ProcessImagePath = StudyPaths.InstalledUiExePath
            };

            int disconnectSid;
            DateTime now = new DateTime(2026, 12, 28, 18, 0, 0, DateTimeKind.Local);
            IpcResponse resp = core.HandleRequest(
                new IpcRequest { Action = IpcActions.StartLock, TargetSeconds = 3600, ClockMode = ClockModes.Pomodoro25_5 },
                splitTokenMain,
                now,
                now.ToUniversalTime(),
                out disconnectSid
            );

            Assert(resp.Ok && core.IsCurrentlyLocked && disconnectSid == 1, "Split-token Main user matched via SID must succeed");
        }

        private static void TestServiceRoleIsolationMatrix()
        {
            AppConfig cfg = new AppConfig
            {
                MainAccountName = "MainUser",
                MainAccountSid = "S-1-5-21-100-1001",
                StudyAccountName = "Study",
                StudyAccountSid = "S-1-5-21-100-1002"
            };
            ServiceControllerCore core = new ServiceControllerCore(new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>()), new InMemoryPersistence(), null);

            CallerContext studyCaller = new CallerContext
            {
                UserSid = "S-1-5-21-100-1002",
                ShortUserName = "Study",
                SessionId = 2,
                ProcessImagePath = StudyPaths.InstalledUiExePath
            };
            CallerContext strangerCaller = new CallerContext
            {
                UserSid = "S-1-5-21-100-9999",
                ShortUserName = "OtherLocalUser",
                SessionId = 3,
                ProcessImagePath = StudyPaths.InstalledUiExePath
            };

            DateTime now = DateTime.Now;
            int disc;

            // Study 不可啟動鎖定或修改設定
            Assert(!core.HandleRequest(new IpcRequest { Action = IpcActions.StartLock, TargetSeconds = 600 }, studyCaller, now, now.ToUniversalTime(), out disc).Ok, "Study denied StartLock");
            Assert(!core.HandleRequest(new IpcRequest { Action = IpcActions.UpdateConfig, Config = new AppConfig() }, studyCaller, now, now.ToUniversalTime(), out disc).Ok, "Study denied UpdateConfig");

            // 無關第三方帳戶不可讀取 GET_STATUS 或呼叫 CANCEL_EMERGENCY
            Assert(!core.HandleRequest(new IpcRequest { Action = IpcActions.GetStatus }, strangerCaller, now, now.ToUniversalTime(), out disc).Ok, "Third user denied GetStatus");
            Assert(!core.HandleRequest(new IpcRequest { Action = IpcActions.CancelEmergency }, strangerCaller, now, now.ToUniversalTime(), out disc).Ok, "Third user denied CancelEmergency");
        }

        private static void TestServiceTrustedBinaryEnforcement()
        {
            AppConfig cfg = new AppConfig
            {
                MainAccountSid = "S-1-5-21-100-1001",
                StudyAccountSid = "S-1-5-21-100-1002"
            };
            ServiceControllerCore core = new ServiceControllerCore(new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>()), new InMemoryPersistence(), null);
            core.EnforceTrustedUiBinary = true;
            core.ExpectedUiExePath = @"C:\Program Files\StudyLock\StudyLockUI.exe";

            CallerContext roguePowerShell = new CallerContext
            {
                UserSid = "S-1-5-21-100-1002",
                ShortUserName = "Study",
                SessionId = 2,
                ProcessImagePath = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe"
            };

            int disc;
            DateTime now = DateTime.Now;
            IpcResponse hbResp = core.HandleRequest(new IpcRequest { Action = IpcActions.Heartbeat, DesktopUnlocked = true }, roguePowerShell, now, now.ToUniversalTime(), out disc);
            Assert(!hbResp.Ok, "Rogue powershell.exe must be blocked from sending fake HEARTBEAT");

            CallerContext validUi = new CallerContext
            {
                UserSid = "S-1-5-21-100-1002",
                ShortUserName = "Study",
                SessionId = 2,
                ProcessImagePath = @"c:\program files\studylock\studylockui.exe"
            };
            IpcResponse validResp = core.HandleRequest(new IpcRequest { Action = IpcActions.Heartbeat, DesktopUnlocked = true }, validUi, now, now.ToUniversalTime(), out disc);
            Assert(validResp.Ok, "Genuine installed StudyLockUI.exe accepted");
        }

        private static void TestServicePersistenceFailureRollback()
        {
            AppConfig cfg = new AppConfig { MainAccountSid = "S-1-5-21-100-1001", StudyAccountSid = "S-1-5-21-100-1002" };
            InMemoryPersistence mem = new InMemoryPersistence { FailNextCommit = true };
            ServiceControllerCore core = new ServiceControllerCore(new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>()), mem, null);

            CallerContext mainCaller = new CallerContext { UserSid = "S-1-5-21-100-1001", ShortUserName = "Main", SessionId = 1 };
            int disc;
            DateTime now = DateTime.Now;

            IpcResponse resp = core.HandleRequest(new IpcRequest { Action = IpcActions.StartLock, TargetSeconds = 1800 }, mainCaller, now, now.ToUniversalTime(), out disc);
            Assert(!resp.Ok && !core.IsCurrentlyLocked && disc == -1, "Disk write failure must fail StartLock and roll back IsLocked");
        }

        private static void TestServiceEmergencyPingNoHeartbeatRace()
        {
            AppConfig cfg = new AppConfig
            {
                MainAccountSid = "S-1-5-21-100-1001",
                StudyAccountName = "Study",
                StudyAccountSid = "S-1-5-21-100-1002",
                EmergencyCooldownSeconds = 60,
                UiLanguage = UiLanguages.En
            };
            ServiceControllerCore core = new ServiceControllerCore(new LockEngine(cfg, new LockState(), new List<StudyHistoryEntry>()), new InMemoryPersistence(), null);
            core.EnforceTrustedUiBinary = false;

            CallerContext mainCaller = new CallerContext { UserSid = "S-1-5-21-100-1001", ShortUserName = "Main", SessionId = 1 };
            CallerContext studyCaller = new CallerContext { UserSid = "S-1-5-21-100-1002", ShortUserName = "Study", SessionId = 2 };

            DateTime t0 = new DateTime(2026, 12, 28, 20, 0, 0, DateTimeKind.Local);
            DateTime u0 = t0.ToUniversalTime();
            int disc;

            Assert(core.HandleRequest(new IpcRequest { Action = IpcActions.StartLock, TargetSeconds = 3600 }, mainCaller, t0, u0, out disc).Ok, "Locked");

            // 啟動緊急解鎖後，Tray 立即送出一般 HEARTBEAT（不含任何緊急欄位），驗證絕不會誤消滅緊急冷卻！
            string phrase = Strings.DefaultEmergencyPhrase(false);
            Assert(core.HandleRequest(new IpcRequest { Action = IpcActions.StartEmergency, ConfirmPhrase = phrase }, studyCaller, t0, u0, out disc).Ok, "Emergency started");
            Assert(core.HandleRequest(new IpcRequest { Action = IpcActions.Heartbeat, IdleSeconds = 0, DesktopUnlocked = true }, studyCaller, t0, u0, out disc).Ok, "Tray heartbeat sent");

            List<WtsSessionInfo> activeStudySessions = new List<WtsSessionInfo>
            {
                new WtsSessionInfo { SessionId = 2, UserName = "Study", State = 0 }
            };
            bool kick;
            int kickSid;
            int rem;
            List<int> studySids;

            core.ProcessSupervisorTick(t0.AddSeconds(1), u0.AddSeconds(1), 1.0, activeStudySessions, out kick, out kickSid, out rem, out studySids);
            IpcResponse st = core.HandleRequest(new IpcRequest { Action = IpcActions.GetStatus }, studyCaller, t0.AddSeconds(1), u0.AddSeconds(1), out disc);

            Assert(st.State.EmergencyActive && Math.Abs(st.State.EmergencyElapsedSeconds - 1.0) < 0.01, "Emergency cooldown ticks smoothly without HEARTBEAT race!");
        }

        private static void TestServiceLoggerConcurrencyAndRotation()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "StudyLockLog_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string logPath = Path.Combine(tmpDir, "service.log");
                ServiceLogger logger = new ServiceLogger(logPath, 64 * 1024); // 64 KB threshold

                Parallel.For(0, 400, delegate(int idx)
                {
                    logger.Info("Concurrent log entry #" + idx + " - " + new string('X', 220));
                });

                Assert(File.Exists(logPath), "Primary log created");
                Assert(File.Exists(logPath + ".1"), "Rotated .1 archive created when exceeding maxBytes");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static void TestLiveWin32AndPerSessionCoreAudioInterop()
        {
            bool isCi = string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.OrdinalIgnoreCase);

            List<WtsSessionInfo> sessions = Win32Interop.EnumerateSessions();
            if (!isCi)
            {
                Assert(sessions.Count > 0, "WTSEnumerateSessions should return >= 1 session");
            }

            string selfExe;
            using (Process self = Process.GetCurrentProcess())
            {
                Assert(Win32Interop.TryGetProcessImagePath(self.Id, out selfExe) && File.Exists(selfExe), "QueryFullProcessImageNameW must resolve current EXE path");
            }

            string currentUserSid;
            Assert(AccountSidHelper.TryResolveNameToSid(Environment.UserName, out currentUserSid) && currentUserSid.StartsWith("S-1-5-"), "AccountSidHelper must resolve current user SID");

            int idle = Win32Interop.GetIdleSeconds();
            Assert(idle >= 0, "GetIdleSeconds non-negative");

            float peak;
            int sessionCount;
            string err;
            bool audioOk = MediaDetector.TryGetCurrentSessionAudioPeak(out peak, out sessionCount, out err);
            if (!audioOk && (isCi || (err != null && err.IndexOf("0x80070490", StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                Console.WriteLine("  [INFO] Headless runner without audio endpoint detected; skipped live IAudioSessionManager2 peak assertion.");
                return;
            }

            Assert(audioOk, "IAudioSessionManager2 per-session Core Audio query failed: " + err);
            Assert(sessionCount >= 0 && peak >= 0.0f && peak <= 1.0f, "Valid audio session count (" + sessionCount + ") and peak (" + peak + ")");
        }
    }
}
