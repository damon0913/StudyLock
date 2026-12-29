using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Principal;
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

        public static string InstalledUiExePath { get { return Path.Combine(ProgramDir, "StudyLockUI.exe"); } }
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
        public string MainAccountSid { get; set; }
        public string StudyAccountName { get; set; }
        public string StudyAccountSid { get; set; }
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
            MainAccountSid = "";
            StudyAccountName = "Study";
            StudyAccountSid = "";
            UiLanguage = UiLanguages.Auto;
            IdleTimeoutSeconds = 240;
            MediaDetectionEnabled = true;
            MediaIdleTimeoutSeconds = 1800;
            ResetHour = 4;
            EmergencyCooldownSeconds = 900;
            EmergencyConfirmPhrase = "";
            BlacklistEnabled = true;
            BlacklistOnlyWhenLocked = false;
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
            MainAccountName = (MainAccountName ?? "").Trim();
            MainAccountSid = (MainAccountSid ?? "").Trim();
            StudyAccountName = string.IsNullOrWhiteSpace(StudyAccountName) ? "Study" : StudyAccountName.Trim();
            StudyAccountSid = (StudyAccountSid ?? "").Trim();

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
            EmergencyConfirmPhrase = (EmergencyConfirmPhrase ?? "").Trim();
            if (BlacklistedProcesses == null) BlacklistedProcesses = new List<string>();
            StudyFolderPath = (StudyFolderPath ?? "").Trim();
            if (LastTargetMinutes < 1) LastTargetMinutes = 120;
            if (LastTargetMinutes > 16 * 60) LastTargetMinutes = 16 * 60;
            if (string.IsNullOrWhiteSpace(LastClockMode)) LastClockMode = ClockModes.Pomodoro25_5;
            if (LastCustomFocusMinutes < 1) LastCustomFocusMinutes = 25;
            if (LastCustomFocusMinutes > 180) LastCustomFocusMinutes = 180;
            if (LastCustomBreakMinutes < 1) LastCustomBreakMinutes = 5;
            if (LastCustomBreakMinutes > 60) LastCustomBreakMinutes = 60;
        }

        public AppConfig CloneForStudyClient()
        {
            AppConfig copy = new AppConfig();
            copy.MainAccountName = MainAccountName;
            copy.MainAccountSid = "";
            copy.StudyAccountName = StudyAccountName;
            copy.StudyAccountSid = StudyAccountSid;
            copy.UiLanguage = UiLanguage;
            copy.IdleTimeoutSeconds = IdleTimeoutSeconds;
            copy.MediaDetectionEnabled = MediaDetectionEnabled;
            copy.MediaIdleTimeoutSeconds = MediaIdleTimeoutSeconds;
            copy.ResetHour = ResetHour;
            copy.EmergencyCooldownSeconds = EmergencyCooldownSeconds;
            copy.EmergencyConfirmPhrase = EmergencyConfirmPhrase;
            copy.BlacklistEnabled = BlacklistEnabled;
            copy.BlacklistOnlyWhenLocked = BlacklistOnlyWhenLocked;
            copy.BlacklistedProcesses = new List<string>(); // 隱藏詳細黑名單程序清單
            copy.StudyFolderPath = StudyFolderPath;
            copy.LastTargetMinutes = LastTargetMinutes;
            copy.LastClockMode = LastClockMode;
            copy.LastCustomFocusMinutes = LastCustomFocusMinutes;
            copy.LastCustomBreakMinutes = LastCustomBreakMinutes;
            return copy;
        }
    }

    public static class AccountSidHelper
    {
        public static bool TryResolveNameToSid(string accountName, out string sidValue)
        {
            sidValue = "";
            if (string.IsNullOrWhiteSpace(accountName)) return false;

            string trimmed = accountName.Trim();
            try
            {
                NTAccount nt = new NTAccount(trimmed);
                SecurityIdentifier sid = (SecurityIdentifier)nt.Translate(typeof(SecurityIdentifier));
                sidValue = sid.Value;
                return true;
            }
            catch
            {
                try
                {
                    NTAccount localNt = new NTAccount(Environment.MachineName, trimmed);
                    SecurityIdentifier sid = (SecurityIdentifier)localNt.Translate(typeof(SecurityIdentifier));
                    sidValue = sid.Value;
                    return true;
                }
                catch
                {
                    return false;
                }
            }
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

        public string ClockMode { get; set; }
        public bool PomodoroEnabled { get; set; }
        public int FocusMinutes { get; set; }
        public int BreakMinutes { get; set; }
        public bool InBreak { get; set; }
        public double PhaseElapsedSeconds { get; set; }
        public int CompletedPomodoros { get; set; }
        public int PhaseEventSeq { get; set; }
        public string LastPhaseEvent { get; set; }

        public bool EmergencyActive { get; set; }
        public double EmergencyElapsedSeconds { get; set; }
        public int EmergencyRequiredSeconds { get; set; }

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
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 4 * 1024 * 1024;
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

        private static bool TryReadAndParse<T>(string path, out T result, out string error) where T : new()
        {
            result = default(T);
            error = "";
            try
            {
                if (!File.Exists(path))
                {
                    error = "File does not exist";
                    return false;
                }
                string content = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(content))
                {
                    error = "File is empty (0 bytes or whitespace)";
                    return false;
                }
                T parsed = CreateSerializer().Deserialize<T>(content);
                if (parsed == null)
                {
                    error = "Deserialized null value";
                    return false;
                }
                result = parsed;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        public static T LoadOrDefault<T>(string path, Action<string> onWarning = null) where T : new()
        {
            lock (FileLock)
            {
                string bakPath = path + ".bak";
                T parsed;
                string err;

                if (File.Exists(path))
                {
                    if (TryReadAndParse(path, out parsed, out err))
                    {
                        return parsed;
                    }

                    if (onWarning != null)
                    {
                        onWarning(string.Format("Primary file '{0}' corrupted ({1}); attempting .bak recovery.", path, err));
                    }

                    try
                    {
                        string corruptPath = path + ".corrupt";
                        if (File.Exists(corruptPath)) File.Delete(corruptPath);
                        File.Move(path, corruptPath);
                    }
                    catch { }
                }

                if (File.Exists(bakPath))
                {
                    if (TryReadAndParse(bakPath, out parsed, out err))
                    {
                        try { File.Copy(bakPath, path, true); } catch { }
                        if (onWarning != null)
                        {
                            onWarning(string.Format("Successfully recovered '{0}' from backup '{1}'.", path, bakPath));
                        }
                        return parsed;
                    }

                    if (onWarning != null)
                    {
                        onWarning(string.Format("Backup file '{0}' also unreadable ({1}); falling back to default.", bakPath, err));
                    }
                }

                return new T();
            }
        }

        public static bool TrySaveJsonStringAtomic(string path, string json, out string error)
        {
            error = "";
            lock (FileLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    string tmpPath = path + ".tmp";
                    string bakPath = path + ".bak";
                    byte[] bytes = Utf8NoBom.GetBytes(json ?? "");

                    using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                    {
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush(true);
                    }

                    if (File.Exists(path))
                    {
                        File.Replace(tmpPath, path, bakPath, true);
                    }
                    else
                    {
                        File.Move(tmpPath, path);
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.GetType().Name + ": " + ex.Message;
                    return false;
                }
            }
        }

        public static bool TrySaveAtomic<T>(string path, T data, out string error)
        {
            string json;
            try
            {
                json = Serialize(data);
            }
            catch (Exception ex)
            {
                error = "Serialize failed: " + ex.Message;
                return false;
            }
            return TrySaveJsonStringAtomic(path, json, out error);
        }

        public static void SaveAtomic<T>(string path, T data)
        {
            string error;
            if (!TrySaveAtomic(path, data, out error))
            {
                throw new IOException("Atomic save failed for '" + path + "': " + error);
            }
        }
    }
}
