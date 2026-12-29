using System;
using System.Collections.Generic;

namespace StudyLock.Shared
{
    public class TickResult
    {
        public bool StateChanged { get; set; }
        public bool JustCompleted { get; set; }
        public bool JustExpired { get; set; }
        public bool PhaseChanged { get; set; }
    }

    public class LockEngine
    {
        public AppConfig Config { get; private set; }
        public LockState State { get; private set; }
        public List<StudyHistoryEntry> History { get; private set; }

        private bool _hasLastTick;
        private DateTime _lastTickUtc;
        private DateTime _emergencyStartedUtc;

        public LockEngine(AppConfig config, LockState state, List<StudyHistoryEntry> history)
        {
            Config = config ?? new AppConfig();
            Config.Normalize();
            State = state ?? new LockState();
            History = history ?? new List<StudyHistoryEntry>();
            _hasLastTick = false;
            _lastTickUtc = DateTime.MinValue;
            _emergencyStartedUtc = DateTime.MinValue;
        }

        public static DateTime ComputeNextResetTime(DateTime nowLocal, int resetHour)
        {
            int clamped = resetHour;
            if (clamped < 0 || clamped > 23) clamped = 4;

            DateTime todayReset = nowLocal.Date.AddHours(clamped);
            if (nowLocal < todayReset)
            {
                return todayReset;
            }
            return todayReset.AddDays(1);
        }

        public static void ResolveClockMode(string mode, int customFocusMin, int customBreakMin, out bool enabled, out int focusMin, out int breakMin, out string normalizedMode)
        {
            if (string.Equals(mode, ClockModes.Pomodoro25_5, StringComparison.OrdinalIgnoreCase))
            {
                normalizedMode = ClockModes.Pomodoro25_5;
                enabled = true;
                focusMin = 25;
                breakMin = 5;
            }
            else if (string.Equals(mode, ClockModes.Pomodoro50_10, StringComparison.OrdinalIgnoreCase))
            {
                normalizedMode = ClockModes.Pomodoro50_10;
                enabled = true;
                focusMin = 50;
                breakMin = 10;
            }
            else if (string.Equals(mode, ClockModes.Custom, StringComparison.OrdinalIgnoreCase))
            {
                normalizedMode = ClockModes.Custom;
                focusMin = customFocusMin < 1 ? 25 : (customFocusMin > 180 ? 180 : customFocusMin);
                breakMin = customBreakMin < 1 ? 5 : (customBreakMin > 60 ? 60 : customBreakMin);
                enabled = true;
            }
            else
            {
                normalizedMode = ClockModes.Continuous;
                enabled = false;
                focusMin = 0;
                breakMin = 0;
            }
        }

        public bool StartLock(
            int targetSeconds,
            string clockMode,
            int customFocusMin,
            int customBreakMin,
            DateTime nowLocal,
            DateTime nowUtc,
            out string error)
        {
            error = "";
            bool zh = Strings.ResolveIsChinese(Config.UiLanguage);
            if (targetSeconds < 60)
            {
                error = Strings.T(zh, "目標溫書時間最少需要 1 分鐘。", "Target study duration must be at least 1 minute.");
                return false;
            }
            if (targetSeconds > 16 * 3600)
            {
                error = Strings.T(zh, "單次鎖定上限為 16 小時。", "Maximum single session duration is 16 hours.");
                return false;
            }

            bool pomoEnabled;
            int focusMin;
            int breakMin;
            string normalizedMode;
            ResolveClockMode(clockMode, customFocusMin, customBreakMin, out pomoEnabled, out focusMin, out breakMin, out normalizedMode);

            DateTime expiresAt = ComputeNextResetTime(nowLocal, Config.ResetHour);

            State.IsLocked = true;
            State.SessionGuid = Guid.NewGuid().ToString("N");
            State.StartedAtIso = IsoTime.Format(nowLocal);
            State.ExpiresAtIso = IsoTime.Format(expiresAt);
            State.TargetSeconds = targetSeconds;
            State.AccumulatedSeconds = 0;
            State.Status = LockStatuses.PausedAway;

            State.ClockMode = normalizedMode;
            State.PomodoroEnabled = pomoEnabled;
            State.FocusMinutes = focusMin;
            State.BreakMinutes = breakMin;
            State.InBreak = false;
            State.PhaseElapsedSeconds = 0;
            State.CompletedPomodoros = 0;
            State.LastPhaseEvent = "";

            State.EmergencyActive = false;
            State.EmergencyElapsedSeconds = 0;
            State.EmergencyRequiredSeconds = Config.EmergencyCooldownSeconds;
            _emergencyStartedUtc = DateTime.MinValue;

            Config.LastTargetMinutes = targetSeconds / 60;
            Config.LastClockMode = normalizedMode;
            if (normalizedMode == ClockModes.Custom)
            {
                Config.LastCustomFocusMinutes = focusMin;
                Config.LastCustomBreakMinutes = breakMin;
            }

            _lastTickUtc = nowUtc;
            _hasLastTick = true;
            return true;
        }

        public void ResetTickAnchor()
        {
            _hasLastTick = false;
        }

        public TickResult Tick(
            DateTime nowLocal,
            DateTime nowUtc,
            bool studySessionActive,
            bool studyDesktopUnlocked,
            bool heartbeatFresh,
            int idleSeconds,
            bool mediaPlaying,
            bool emergencyPingFresh)
        {
            double delta = 0;
            if (_hasLastTick)
            {
                double raw = (nowUtc - _lastTickUtc).TotalSeconds;
                if (raw > 0 && raw <= 3.0)
                {
                    delta = raw;
                }
            }
            _lastTickUtc = nowUtc;
            _hasLastTick = true;

            return TickWithDelta(
                nowLocal,
                nowUtc,
                delta,
                studySessionActive,
                studyDesktopUnlocked,
                heartbeatFresh,
                idleSeconds,
                mediaPlaying,
                emergencyPingFresh
            );
        }

        public TickResult TickWithDelta(
            DateTime nowLocal,
            DateTime nowUtc,
            double monotonicDeltaSeconds,
            bool studySessionActive,
            bool studyDesktopUnlocked,
            bool heartbeatFresh,
            int idleSeconds,
            bool mediaPlaying,
            bool emergencyPingFresh)
        {
            TickResult result = new TickResult();
            double delta = (monotonicDeltaSeconds > 0 && monotonicDeltaSeconds <= 3.0) ? monotonicDeltaSeconds : 0.0;

            if (!State.IsLocked)
            {
                if (State.EmergencyActive)
                {
                    State.EmergencyActive = false;
                    State.EmergencyElapsedSeconds = 0;
                    result.StateChanged = true;
                }
                return result;
            }

            // 1. 優先檢查每日重置時間（以 UTC 比較避免 DST 時區切換偏移）
            DateTime expiresAt;
            if (IsoTime.TryParse(State.ExpiresAtIso, out expiresAt))
            {
                bool expired = (expiresAt.Kind == DateTimeKind.Utc)
                    ? (nowUtc >= expiresAt)
                    : (nowLocal >= expiresAt);

                if (expired)
                {
                    AppendHistory("ExpiredAtReset", nowLocal);
                    State.IsLocked = false;
                    State.InBreak = false;
                    State.PhaseElapsedSeconds = 0;
                    State.EmergencyActive = false;
                    State.EmergencyElapsedSeconds = 0;
                    State.Status = LockStatuses.Unlocked;
                    result.StateChanged = true;
                    result.JustExpired = true;
                    return result;
                }
            }

            // 2. 更新伺服器端緊急解鎖冷卻（由獨立 EMERGENCY_PING 驅動，含啟動後 4 秒緩衝避免競態）
            if (State.EmergencyActive)
            {
                bool inStartupGrace = _emergencyStartedUtc != DateTime.MinValue && (nowUtc - _emergencyStartedUtc).TotalSeconds <= 4.0;
                if (studySessionActive && studyDesktopUnlocked)
                {
                    if (!emergencyPingFresh && !inStartupGrace)
                    {
                        State.EmergencyActive = false;
                        State.EmergencyElapsedSeconds = 0;
                        _emergencyStartedUtc = DateTime.MinValue;
                        result.StateChanged = true;
                    }
                    else if (emergencyPingFresh && delta > 0)
                    {
                        State.EmergencyElapsedSeconds += delta;
                        if (State.EmergencyElapsedSeconds > State.EmergencyRequiredSeconds)
                        {
                            State.EmergencyElapsedSeconds = State.EmergencyRequiredSeconds;
                        }
                        result.StateChanged = true;
                    }
                }
            }

            string prevStatus = State.Status;

            // 3. 番茄鐘休息段：不強制滑鼠活動，不扣總專注目標，Main Account 維持鎖定
            if (State.PomodoroEnabled && State.InBreak)
            {
                State.Status = LockStatuses.PomodoroBreak;
                if (delta > 0)
                {
                    State.PhaseElapsedSeconds += delta;
                    result.StateChanged = true;

                    double breakLimit = State.BreakMinutes * 60.0;
                    if (State.PhaseElapsedSeconds >= breakLimit)
                    {
                        State.InBreak = false;
                        State.PhaseElapsedSeconds = 0;
                        State.PhaseEventSeq++;
                        State.LastPhaseEvent = "BreakEnded";
                        result.PhaseChanged = true;
                    }
                }
                if (prevStatus != State.Status) result.StateChanged = true;
                return result;
            }

            // 4. 專注段防掛機與狀態檢查
            if (!studySessionActive)
            {
                State.Status = LockStatuses.PausedAway;
                if (prevStatus != State.Status) result.StateChanged = true;
                return result;
            }

            if (!studyDesktopUnlocked)
            {
                State.Status = LockStatuses.PausedLocked;
                if (prevStatus != State.Status) result.StateChanged = true;
                return result;
            }

            if (!heartbeatFresh)
            {
                State.Status = LockStatuses.PausedNoHeartbeat;
                if (prevStatus != State.Status) result.StateChanged = true;
                return result;
            }

            bool mediaExempt = Config.MediaDetectionEnabled && mediaPlaying;
            if (mediaExempt)
            {
                if (Config.MediaIdleTimeoutSeconds > 0 && idleSeconds >= Config.MediaIdleTimeoutSeconds)
                {
                    State.Status = LockStatuses.PausedMediaIdle;
                    if (prevStatus != State.Status) result.StateChanged = true;
                    return result;
                }
                State.Status = LockStatuses.CountingMedia;
            }
            else
            {
                if (idleSeconds >= Config.IdleTimeoutSeconds)
                {
                    State.Status = LockStatuses.PausedIdle;
                    if (prevStatus != State.Status) result.StateChanged = true;
                    return result;
                }
                State.Status = LockStatuses.Counting;
            }

            if (prevStatus != State.Status) result.StateChanged = true;

            if (delta <= 0)
            {
                return result;
            }

            // 5. 累積專注時間
            State.AccumulatedSeconds += delta;
            if (State.PomodoroEnabled)
            {
                State.PhaseElapsedSeconds += delta;
            }
            result.StateChanged = true;

            // 6. 優先檢查總目標是否已達成
            if (State.AccumulatedSeconds >= State.TargetSeconds)
            {
                State.AccumulatedSeconds = State.TargetSeconds;
                AppendHistory("Completed", nowLocal);
                State.IsLocked = false;
                State.InBreak = false;
                State.PhaseElapsedSeconds = 0;
                State.EmergencyActive = false;
                State.EmergencyElapsedSeconds = 0;
                State.Status = LockStatuses.Completed;
                State.CompletionEventSeq++;
                State.PhaseEventSeq++;
                State.LastPhaseEvent = "GoalCompleted";
                result.JustCompleted = true;
                result.PhaseChanged = true;
                return result;
            }

            // 7. 檢查番茄鐘單輪專注是否完成 -> 進入休息段
            if (State.PomodoroEnabled)
            {
                double focusLimit = State.FocusMinutes * 60.0;
                if (State.PhaseElapsedSeconds >= focusLimit)
                {
                    State.CompletedPomodoros++;
                    State.InBreak = true;
                    State.PhaseElapsedSeconds = 0;
                    State.Status = LockStatuses.PomodoroBreak;
                    State.PhaseEventSeq++;
                    State.LastPhaseEvent = "BreakStarted";
                    result.PhaseChanged = true;
                }
            }

            return result;
        }

        public bool SkipBreak()
        {
            if (!State.IsLocked || !State.PomodoroEnabled || !State.InBreak)
            {
                return false;
            }

            State.InBreak = false;
            State.PhaseElapsedSeconds = 0;
            State.Status = LockStatuses.Counting;
            State.PhaseEventSeq++;
            State.LastPhaseEvent = "BreakEnded";
            return true;
        }

        public bool IsValidEmergencyPhrase(string typedPhrase)
        {
            if (string.IsNullOrWhiteSpace(typedPhrase)) return false;
            string trimmed = typedPhrase.Trim();

            if (!string.IsNullOrWhiteSpace(Config.EmergencyConfirmPhrase))
            {
                return string.Equals(trimmed, Config.EmergencyConfirmPhrase.Trim(), StringComparison.Ordinal);
            }

            return string.Equals(trimmed, Strings.DefaultEmergencyPhrase(true), StringComparison.Ordinal) ||
                   string.Equals(trimmed, Strings.DefaultEmergencyPhrase(false), StringComparison.Ordinal);
        }

        public bool StartEmergency(string typedPhrase, DateTime nowUtc, out string error)
        {
            error = "";
            bool zh = Strings.ResolveIsChinese(Config.UiLanguage);

            if (!State.IsLocked)
            {
                error = Strings.T(zh, "目前並未處於鎖定狀態。", "StudyLock is not currently locked.");
                return false;
            }

            if (!IsValidEmergencyPhrase(typedPhrase))
            {
                error = Strings.T(zh, "確認句內容不符，請逐字完整輸入。", "Confirmation sentence does not match.");
                return false;
            }

            State.EmergencyActive = true;
            State.EmergencyElapsedSeconds = 0;
            State.EmergencyRequiredSeconds = Math.Max(60, Config.EmergencyCooldownSeconds);
            _emergencyStartedUtc = nowUtc;
            return true;
        }

        public void CancelEmergency()
        {
            State.EmergencyActive = false;
            State.EmergencyElapsedSeconds = 0;
            _emergencyStartedUtc = DateTime.MinValue;
        }

        public bool CompleteEmergency(string typedPhrase, DateTime nowLocal, out string error)
        {
            error = "";
            bool zh = Strings.ResolveIsChinese(Config.UiLanguage);
            if (!State.IsLocked)
            {
                error = Strings.T(zh, "目前並未處於鎖定狀態。", "StudyLock is not currently locked.");
                return false;
            }
            if (!State.EmergencyActive)
            {
                error = Strings.T(zh, "尚未啟動緊急解鎖冷卻倒數。", "Emergency cooldown has not been started.");
                return false;
            }
            if (!IsValidEmergencyPhrase(typedPhrase))
            {
                error = Strings.T(zh, "確認句驗證失敗。", "Confirmation sentence verification failed.");
                return false;
            }
            if (State.EmergencyElapsedSeconds < State.EmergencyRequiredSeconds)
            {
                int remaining = (int)Math.Ceiling(State.EmergencyRequiredSeconds - State.EmergencyElapsedSeconds);
                error = zh
                    ? string.Format("冷卻倒數尚未完成，尚餘 {0} 秒。", remaining)
                    : string.Format("Cooldown not finished yet ({0}s remaining).", remaining);
                return false;
            }

            AppendHistory("EmergencyUnlocked", nowLocal);
            State.IsLocked = false;
            State.InBreak = false;
            State.PhaseElapsedSeconds = 0;
            State.EmergencyActive = false;
            State.EmergencyElapsedSeconds = 0;
            _emergencyStartedUtc = DateTime.MinValue;
            State.Status = LockStatuses.Unlocked;
            return true;
        }

        public void RecordBlockedApp(string processName, DateTime nowLocal)
        {
            State.BlockedEventSeq++;
            State.LastBlockedApp = processName;
            State.LastBlockedAtIso = IsoTime.Format(nowLocal);
        }

        public void UpdateConfig(AppConfig newConfig)
        {
            if (newConfig == null) return;
            newConfig.Normalize();
            Config = newConfig;
        }

        public bool IsProcessBlacklisted(string processName)
        {
            if (!Config.BlacklistEnabled) return false;
            if (Config.BlacklistOnlyWhenLocked && !State.IsLocked) return false;
            if (string.IsNullOrWhiteSpace(processName)) return false;

            string normalized = NormalizeProcessName(processName);
            if (string.IsNullOrEmpty(normalized)) return false;

            for (int i = 0; i < Config.BlacklistedProcesses.Count; i++)
            {
                if (string.Equals(NormalizeProcessName(Config.BlacklistedProcesses[i]), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public static string NormalizeProcessName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string trimmed = raw.Trim();
            if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 4);
            }
            return trimmed.Trim().ToLowerInvariant();
        }

        private void AppendHistory(string endReason, DateTime nowLocal)
        {
            StudyHistoryEntry entry = new StudyHistoryEntry();
            entry.SessionGuid = State.SessionGuid;
            entry.StartedAtIso = State.StartedAtIso;
            entry.EndedAtIso = IsoTime.Format(nowLocal);
            entry.TargetSeconds = State.TargetSeconds;
            entry.AccumulatedSeconds = (int)Math.Floor(State.AccumulatedSeconds);
            entry.ClockMode = State.ClockMode;
            entry.CompletedPomodoros = State.CompletedPomodoros;
            entry.EndReason = endReason;

            History.Insert(0, entry);
            if (History.Count > 200)
            {
                History.RemoveRange(200, History.Count - 200);
            }
        }
    }
}
