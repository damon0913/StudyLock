using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace StudyLock.Shared
{
    public static class StudyPaths
    {
        public const string ServiceName = "StudyLockService";
        public const string PipeName = "StudyLockPipe";
        public const string ProgramDir = @"C:\Program Files\StudyLock";
        public const string DataDir = @"C:\ProgramData\StudyLock";

        public static string ConfigPath { get { return Path.Combine(DataDir, "config.json"); } }
        public static string StatePath { get { return Path.Combine(DataDir, "state.json"); } }
        public static string HistoryPath { get { return Path.Combine(DataDir, "history.json"); } }
        public static string LogPath { get { return Path.Combine(DataDir, "service.log"); } }
    }

    public static class ClockModes
    {
        public const string Continuous = "Continuous";
        public const string Pomodoro25_5 = "Pomodoro25_5";
        public const string Pomodoro50_10 = "Pomodoro50_10";
        public const string Custom = "Custom";
    }

    public static class LockStatuses
    {
        public const string Unlocked = "Unlocked";
        public const string Counting = "Counting";
        public const string CountingMedia = "CountingMedia";
        public const string PomodoroBreak = "PomodoroBreak";
        public const string PausedIdle = "PausedIdle";
        public const string PausedMediaIdle = "PausedMediaIdle";
        public const string PausedLocked = "PausedLocked";
        public const string PausedNoHeartbeat = "PausedNoHeartbeat";
        public const string PausedAway = "PausedAway";
        public const string Completed = "Completed";
    }

    public class AppConfig
    {
        public string MainAccountName { get; set; }
        public string StudyAccountName { get; set; }
        public string UiLanguage { get; set; }
        public int IdleTimeoutSeconds { get; set; }
        public bool MediaDetectionEnabled { get; set; }
        public int MediaIdleTimeoutSeconds { get; set; }
        public int ResetHour { get; set; }
        public int EmergencyCooldownSeconds { get; set; }
        public string EmergencyConfirmPhrase { get; set; }
        public bool BlacklistEnabled { get; set; }
        public bool BlacklistOnlyWhenLocked { get; set; }
        public List<string> BlacklistedProcesses { get; set; }
        public string StudyFolderPath { get; set; }
        public int LastTargetMinutes { get; set; }
        public string LastClockMode { get; set; }
        public int LastCustomFocusMinutes { get; set; }
        public int LastCustomBreakMinutes { get; set; }

        public AppConfig()
        {
            MainAccountName = "";
            StudyAccountName = "Study";
            UiLanguage = UiLanguages.Auto;
            IdleTimeoutSeconds = 240;          // 預設 4 分鐘嚴格防掛機
            MediaDetectionEnabled = true;      // 預設啟用 YouTube / 教學影片偵測
            MediaIdleTimeoutSeconds = 1800;    // 預設連續播片 30 分鐘後溫和覆核
            ResetHour = 4;                     // 預設翌日凌晨 04:00 自動解鎖
            EmergencyCooldownSeconds = 900;    // 預設 15 分鐘高阻力緊急解鎖冷卻
            EmergencyConfirmPhrase = "";       // 留空代表自動依 UI 語言採用預設長確認句
            BlacklistEnabled = true;
            BlacklistOnlyWhenLocked = false;   // 預設喺 Study 帳戶內一律封鎖黑名單程式
            BlacklistedProcesses = new List<string>
            {
                "steam",
                "steamwebhelper",
                "discord",
                "epicgameslauncher",
                "riotclientservices",
                "battle.net",
                "leagueclient",
                "valorant",
                "robloxplayerbeta"
            };
            StudyFolderPath = "";
            LastTargetMinutes = 120;
            LastClockMode = ClockModes.Pomodoro25_5;
            LastCustomFocusMinutes = 25;
            LastCustomBreakMinutes = 5;
        }

        public void Normalize()
        {
            if (MainAccountName == null) MainAccountName = "";
            MainAccountName = MainAccountName.Trim();
            if (string.IsNullOrWhiteSpace(StudyAccountName)) StudyAccountName = "Study";
            StudyAccountName = StudyAccountName.Trim();

            if (!string.Equals(UiLanguage, UiLanguages.ZhTw, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(UiLanguage, UiLanguages.En, StringComparison.OrdinalIgnoreCase))
            {
                UiLanguage = UiLanguages.Auto;
            }

            if (IdleTimeoutSeconds < 60) IdleTimeoutSeconds = 60;
            if (IdleTimeoutSeconds > 3600) IdleTimeoutSeconds = 3600;
            if (MediaIdleTimeoutSeconds < 0) MediaIdleTimeoutSeconds = 0;
            if (MediaIdleTimeoutSeconds > 14400) MediaIdleTimeoutSeconds = 14400;
            if (ResetHour < 0 || ResetHour > 23) ResetHour = 4;
            if (EmergencyCooldownSeconds < 60) EmergencyCooldownSeconds = 60;
            if (EmergencyCooldownSeconds > 3600) EmergencyCooldownSeconds = 3600;
            if (EmergencyConfirmPhrase == null) EmergencyConfirmPhrase = "";
            if (BlacklistedProcesses == null) BlacklistedProcesses = new List<string>();
            if (StudyFolderPath == null) StudyFolderPath = "";
            StudyFolderPath = StudyFolderPath.Trim();
            if (LastTargetMinutes < 1) LastTargetMinutes = 120;
            if (string.IsNullOrWhiteSpace(LastClockMode)) LastClockMode = ClockModes.Pomodoro25_5;
            if (LastCustomFocusMinutes < 1) LastCustomFocusMinutes = 25;
            if (LastCustomBreakMinutes < 1) LastCustomBreakMinutes = 5;
        }
    }

    public class LockState
    {
        public bool IsLocked { get; set; }
        public string SessionGuid { get; set; }
        public string StartedAtIso { get; set; }
        public string ExpiresAtIso { get; set; }
        public int TargetSeconds { get; set; }
        public double AccumulatedSeconds { get; set; }
        public string Status { get; set; }

        // 番茄鐘狀態
        public string ClockMode { get; set; }
        public bool PomodoroEnabled { get; set; }
        public int FocusMinutes { get; set; }
        public int BreakMinutes { get; set; }
        public bool InBreak { get; set; }
        public double PhaseElapsedSeconds { get; set; }
        public int CompletedPomodoros { get; set; }
        public int PhaseEventSeq { get; set; }
        public string LastPhaseEvent { get; set; }

        // 緊急解鎖冷卻狀態
        public bool EmergencyActive { get; set; }
        public double EmergencyElapsedSeconds { get; set; }
        public int EmergencyRequiredSeconds { get; set; }

        // 通知事件序號
        public int BlockedEventSeq { get; set; }
        public string LastBlockedApp { get; set; }
        public string LastBlockedAtIso { get; set; }
        public int CompletionEventSeq { get; set; }

        public LockState()
        {
            IsLocked = false;
            SessionGuid = "";
            StartedAtIso = "";
            ExpiresAtIso = "";
            TargetSeconds = 0;
            AccumulatedSeconds = 0;
            Status = LockStatuses.Unlocked;
            ClockMode = ClockModes.Continuous;
            PomodoroEnabled = false;
            FocusMinutes = 25;
            BreakMinutes = 5;
            InBreak = false;
            PhaseElapsedSeconds = 0;
            CompletedPomodoros = 0;
            PhaseEventSeq = 0;
            LastPhaseEvent = "";
            EmergencyActive = false;
            EmergencyElapsedSeconds = 0;
            EmergencyRequiredSeconds = 900;
            BlockedEventSeq = 0;
            LastBlockedApp = "";
            LastBlockedAtIso = "";
            CompletionEventSeq = 0;
        }
    }

    public class StudyHistoryEntry
    {
        public string SessionGuid { get; set; }
        public string StartedAtIso { get; set; }
        public string EndedAtIso { get; set; }
        public int TargetSeconds { get; set; }
        public int AccumulatedSeconds { get; set; }
        public string ClockMode { get; set; }
        public int CompletedPomodoros { get; set; }
        public string EndReason { get; set; }

        public StudyHistoryEntry()
        {
            SessionGuid = "";
            StartedAtIso = "";
            EndedAtIso = "";
            ClockMode = ClockModes.Continuous;
            EndReason = "";
        }
    }

    public static class IsoTime
    {
        public static string Format(DateTime dt)
        {
            return dt.ToString("o", CultureInfo.InvariantCulture);
        }

        public static bool TryParse(string iso, out DateTime result)
        {
            result = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(iso)) return false;
            return DateTime.TryParse(
                iso,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out result
            );
        }
    }

    public static class JsonStorage
    {
        private static readonly object FileLock = new object();

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 10 * 1024 * 1024;
            return serializer;
        }

        public static string Serialize<T>(T obj)
        {
            return CreateSerializer().Serialize(obj);
        }

        public static T Deserialize<T>(string json) where T : new()
        {
            if (string.IsNullOrWhiteSpace(json)) return new T();
            T value = CreateSerializer().Deserialize<T>(json);
            return value != null ? value : new T();
        }

        public static T LoadOrDefault<T>(string path) where T : new()
        {
            lock (FileLock)
            {
                try
                {
                    if (!File.Exists(path)) return new T();
                    string content = File.ReadAllText(path, Encoding.UTF8);
                    return Deserialize<T>(content);
                }
                catch
                {
                    return new T();
                }
            }
        }

        public static void SaveAtomic<T>(string path, T data)
        {
            lock (FileLock)
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = Serialize(data);
                string tmpPath = path + ".tmp";
                File.WriteAllText(tmpPath, json, Encoding.UTF8);
                File.Copy(tmpPath, path, true);
                try
                {
                    File.Delete(tmpPath);
                }
                catch
                {
                    // 忽略暫存檔清理失敗
                }
            }
        }
    }
}
