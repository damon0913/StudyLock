using System;
using System.Collections.Generic;
using System.IO;
using StudyLock.Shared;

namespace StudyLock.Service
{
    public class CallerContext
    {
        public string UserSid { get; set; }
        public string ShortUserName { get; set; }
        public bool IsElevatedAdmin { get; set; }
        public int SessionId { get; set; }
        public string ProcessImagePath { get; set; }

        public CallerContext()
        {
            UserSid = "";
            ShortUserName = "";
            SessionId = -1;
            ProcessImagePath = "";
        }
    }

    public class PersistenceSnapshot
    {
        public bool SaveConfig { get; set; }
        public string ConfigJson { get; set; }
        public bool SaveState { get; set; }
        public string StateJson { get; set; }
        public bool SaveHistory { get; set; }
        public string HistoryJson { get; set; }
    }

    public interface IServicePersistence
    {
        bool TryCommit(PersistenceSnapshot snapshot, out string error);
    }

    public class DiskServicePersistence : IServicePersistence
    {
        private readonly object _ioLock = new object();
        private readonly string _configPath;
        private readonly string _statePath;
        private readonly string _historyPath;

        public DiskServicePersistence(string configPath, string statePath, string historyPath)
        {
            _configPath = configPath;
            _statePath = statePath;
            _historyPath = historyPath;
        }

        public bool TryCommit(PersistenceSnapshot snapshot, out string error)
        {
            error = "";
            if (snapshot == null) return true;

            lock (_ioLock)
            {
                if (snapshot.SaveConfig && !JsonStorage.TrySaveJsonStringAtomic(_configPath, snapshot.ConfigJson, out error))
                {
                    return false;
                }
                if (snapshot.SaveState && !JsonStorage.TrySaveJsonStringAtomic(_statePath, snapshot.StateJson, out error))
                {
                    return false;
                }
                if (snapshot.SaveHistory && !JsonStorage.TrySaveJsonStringAtomic(_historyPath, snapshot.HistoryJson, out error))
                {
                    return false;
                }
                return true;
            }
        }
    }

    public class ServiceControllerCore
    {
        private readonly object _sync = new object();
        private readonly LockEngine _engine;
        private readonly IServicePersistence _persistence;
        private readonly ServiceLogger _logger;

        private readonly HashSet<int> _lockedSessions = new HashSet<int>();
        private DateTime _lastHeartbeatUtc = DateTime.MinValue;
        private DateTime _lastEmergencyPingUtc = DateTime.MinValue;
        private int _lastIdleSeconds = int.MaxValue / 2;
        private bool _lastDesktopUnlocked;
        private bool _lastMediaPlaying;
        private DateTime _lastStateSaveUtc = DateTime.MinValue;
        private DateTime _suppressMainKickUntilUtc = DateTime.MinValue;

        public bool EnforceTrustedUiBinary { get; set; }
        public string ExpectedUiExePath { get; set; }

        public ServiceControllerCore(LockEngine engine, IServicePersistence persistence, ServiceLogger logger)
        {
            _engine = engine;
            _persistence = persistence;
            _logger = logger;
            EnforceTrustedUiBinary = true;
            ExpectedUiExePath = StudyPaths.InstalledUiExePath;
        }

        public bool IsCurrentlyLocked
        {
            get
            {
                lock (_sync)
                {
                    return _engine.State.IsLocked;
                }
            }
        }

        public string CurrentUiLanguage
        {
            get
            {
                lock (_sync)
                {
                    return _engine.Config.UiLanguage;
                }
            }
        }

        public string StudyAccountName
        {
            get
            {
                lock (_sync)
                {
                    return _engine.Config.StudyAccountName;
                }
            }
        }

        public void OnSessionLocked(int sessionId)
        {
            lock (_sync) { _lockedSessions.Add(sessionId); }
        }

        public void OnSessionUnlockedOrClosed(int sessionId)
        {
            lock (_sync) { _lockedSessions.Remove(sessionId); }
        }

        public void OnPowerSuspend()
        {
            PersistenceSnapshot snap;
            lock (_sync)
            {
                _lastHeartbeatUtc = DateTime.MinValue;
                _lastEmergencyPingUtc = DateTime.MinValue;
                _engine.ResetTickAnchor();
                snap = BuildSnapshotLocked(true, true, true);
            }
            string err;
            if (!_persistence.TryCommit(snap, out err) && _logger != null)
            {
                _logger.Error("Failed flushing state on suspend: " + err);
            }
        }

        public void OnPowerResume()
        {
            lock (_sync)
            {
                _lastHeartbeatUtc = DateTime.MinValue;
                _lastEmergencyPingUtc = DateTime.MinValue;
                _engine.ResetTickAnchor();
            }
        }

        public void FlushAll()
        {
            PersistenceSnapshot snap;
            lock (_sync)
            {
                snap = BuildSnapshotLocked(true, true, true);
            }
            string err;
            if (!_persistence.TryCommit(snap, out err) && _logger != null)
            {
                _logger.Error("Failed flushing state on shutdown: " + err);
            }
        }

        public void ProcessSupervisorTick(
            DateTime nowLocal,
            DateTime nowUtc,
            double monotonicDeltaSeconds,
            List<WtsSessionInfo> sessions,
            out bool shouldKickMain,
            out int mainSessionToKick,
            out int remainingSecondsForWarning,
            out List<int> studySessionIds)
        {
            shouldKickMain = false;
            mainSessionToKick = -1;
            remainingSecondsForWarning = 0;
            studySessionIds = new List<int>();

            PersistenceSnapshot snapToCommit = null;

            lock (_sync)
            {
                string mainName = _engine.Config.MainAccountName;
                string mainSid = _engine.Config.MainAccountSid;
                string studyName = _engine.Config.StudyAccountName;
                string studySid = _engine.Config.StudyAccountSid;

                bool studyActive = false;
                bool studyUnlocked = false;

                for (int i = 0; i < sessions.Count; i++)
                {
                    WtsSessionInfo s = sessions[i];
                    if (MatchesAccount(s.UserName, "", studyName, studySid))
                    {
                        studySessionIds.Add(s.SessionId);
                        if (s.IsActive)
                        {
                            studyActive = true;
                            bool serviceSaysUnlocked = !_lockedSessions.Contains(s.SessionId);
                            studyUnlocked = serviceSaysUnlocked && _lastDesktopUnlocked;
                        }
                    }
                    else if (!string.IsNullOrWhiteSpace(mainName) || !string.IsNullOrWhiteSpace(mainSid))
                    {
                        if (MatchesAccount(s.UserName, "", mainName, mainSid))
                        {
                            if (s.IsActive && !_lockedSessions.Contains(s.SessionId))
                            {
                                mainSessionToKick = s.SessionId;
                            }
                        }
                    }
                }

                bool heartbeatFresh = _lastHeartbeatUtc != DateTime.MinValue && (nowUtc - _lastHeartbeatUtc).TotalSeconds <= 4.0;
                bool emergencyPingFresh = _lastEmergencyPingUtc != DateTime.MinValue && (nowUtc - _lastEmergencyPingUtc).TotalSeconds <= 4.0;

                TickResult tick = _engine.TickWithDelta(
                    nowLocal,
                    nowUtc,
                    monotonicDeltaSeconds,
                    studyActive,
                    studyUnlocked,
                    heartbeatFresh,
                    _lastIdleSeconds,
                    _lastMediaPlaying,
                    emergencyPingFresh
                );

                if (tick.JustCompleted)
                {
                    if (_logger != null) _logger.Info("Study goal completed! Main account unlocked.");
                    snapToCommit = BuildSnapshotLocked(true, true, true);
                    _lastStateSaveUtc = nowUtc;
                }
                else if (tick.JustExpired)
                {
                    if (_logger != null) _logger.Info("Lock expired at daily reset time. Main account unlocked.");
                    snapToCommit = BuildSnapshotLocked(true, true, true);
                    _lastStateSaveUtc = nowUtc;
                }
                else if (tick.PhaseChanged || (tick.StateChanged && (nowUtc - _lastStateSaveUtc).TotalSeconds >= 5.0))
                {
                    snapToCommit = BuildSnapshotLocked(false, true, false);
                    _lastStateSaveUtc = nowUtc;
                }

                if (_engine.State.IsLocked && mainSessionToKick > 0 && nowUtc >= _suppressMainKickUntilUtc)
                {
                    shouldKickMain = true;
                    remainingSecondsForWarning = Math.Max(0, _engine.State.TargetSeconds - (int)Math.Floor(_engine.State.AccumulatedSeconds));
                }
            }

            // 磁碟寫入嚴格移出 lock (_sync)，避免 I/O 延遲阻塞 IPC 或計時
            if (snapToCommit != null)
            {
                string ioErr;
                if (!_persistence.TryCommit(snapToCommit, out ioErr) && _logger != null)
                {
                    _logger.Error("Periodic state persistence failed: " + ioErr);
                }
            }
        }

        public bool IsProcessBlacklisted(string processName)
        {
            lock (_sync)
            {
                return _engine.IsProcessBlacklisted(processName);
            }
        }

        public void RecordBlockedApp(string processName, DateTime nowLocal)
        {
            PersistenceSnapshot snap;
            lock (_sync)
            {
                _engine.RecordBlockedApp(processName, nowLocal);
                snap = BuildSnapshotLocked(false, true, false);
            }
            string err;
            _persistence.TryCommit(snap, out err);
        }

        public IpcResponse HandleRequest(
            IpcRequest req,
            CallerContext caller,
            DateTime nowLocal,
            DateTime nowUtc,
            out int disconnectSessionAfterReply)
        {
            disconnectSessionAfterReply = -1;
            IpcResponse resp = new IpcResponse();

            if (caller == null) caller = new CallerContext();

            bool zh;
            lock (_sync)
            {
                zh = Strings.ResolveIsChinese(_engine.Config.UiLanguage);
            }

            if (req == null || string.IsNullOrWhiteSpace(req.Action))
            {
                resp.Ok = false;
                resp.Message = Strings.T(zh, "無效指令。", "Invalid IPC request action.");
                return resp;
            }

            PersistenceSnapshot pendingCommit = null;
            bool requireCommitSuccess = false;
            AppConfig previousConfigBackup = null;
            bool startedLockInThisCall = false;

            lock (_sync)
            {
                zh = Strings.ResolveIsChinese(_engine.Config.UiLanguage);
                bool isStudy;
                bool isMain;
                bool sidAutoBound;
                ResolveCallerRolesLocked(caller, out isMain, out isStudy, out sidAutoBound);

                switch (req.Action)
                {
                    case IpcActions.GetStatus:
                        if (!isMain && !isStudy)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足。", "Access denied.");
                            return resp;
                        }
                        if (sidAutoBound)
                        {
                            pendingCommit = BuildSnapshotLocked(true, false, false);
                        }
                        resp.Ok = true;
                        resp.State = CloneViaJson(_engine.State);
                        if (req.IncludeConfig)
                        {
                            resp.Config = isMain ? CloneViaJson(_engine.Config) : _engine.Config.CloneForStudyClient();
                        }
                        if (req.IncludeHistory && isMain)
                        {
                            resp.History = CloneViaJson(_engine.History);
                        }
                        break;

                    case IpcActions.StartLock:
                        if (!isMain)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足：只有主帳戶可以啟動溫書鎖定。", "Access denied: only the main account can start a study lock.");
                            return resp;
                        }
                        if (_engine.State.IsLocked)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "目前已經處於溫書鎖定狀態。", "A study lock session is already active.");
                            return resp;
                        }
                        if (string.IsNullOrWhiteSpace(_engine.Config.MainAccountName) && !string.IsNullOrWhiteSpace(caller.ShortUserName))
                        {
                            _engine.Config.MainAccountName = caller.ShortUserName;
                        }
                        if (string.IsNullOrWhiteSpace(_engine.Config.MainAccountSid) && !string.IsNullOrWhiteSpace(caller.UserSid))
                        {
                            _engine.Config.MainAccountSid = caller.UserSid;
                        }

                        string startErr;
                        if (!_engine.StartLock(
                            req.TargetSeconds,
                            req.ClockMode,
                            req.CustomFocusMinutes,
                            req.CustomBreakMinutes,
                            nowLocal,
                            nowUtc,
                            out startErr))
                        {
                            resp.Ok = false;
                            resp.Message = startErr;
                            return resp;
                        }

                        _lastHeartbeatUtc = DateTime.MinValue;
                        _lastEmergencyPingUtc = DateTime.MinValue;
                        _suppressMainKickUntilUtc = nowUtc.AddSeconds(6);
                        startedLockInThisCall = true;
                        pendingCommit = BuildSnapshotLocked(true, true, true);
                        requireCommitSuccess = true;

                        disconnectSessionAfterReply = caller.SessionId;
                        resp.Ok = true;
                        resp.Message = Strings.T(zh, "已啟動溫書鎖定，正在切換回登入畫面...", "Study lock started. Returning to sign-in screen...");
                        resp.State = CloneViaJson(_engine.State);
                        resp.Config = CloneViaJson(_engine.Config);
                        break;

                    case IpcActions.UpdateConfig:
                        if (!isMain)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足：只有主帳戶可以修改設定。", "Access denied: only the main account can update settings.");
                            return resp;
                        }
                        if (_engine.State.IsLocked)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "鎖定期間無法修改系統設定。", "Settings cannot be changed while locked.");
                            return resp;
                        }
                        if (req.Config == null)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "缺少設定內容。", "Missing configuration payload.");
                            return resp;
                        }

                        previousConfigBackup = CloneViaJson(_engine.Config);
                        if (string.IsNullOrWhiteSpace(req.Config.MainAccountName))
                        {
                            req.Config.MainAccountName = !string.IsNullOrWhiteSpace(_engine.Config.MainAccountName)
                                ? _engine.Config.MainAccountName
                                : caller.ShortUserName;
                        }
                        if (string.IsNullOrWhiteSpace(req.Config.MainAccountSid))
                        {
                            req.Config.MainAccountSid = !string.IsNullOrWhiteSpace(_engine.Config.MainAccountSid)
                                ? _engine.Config.MainAccountSid
                                : caller.UserSid;
                        }
                        if (string.IsNullOrWhiteSpace(req.Config.StudyAccountSid) &&
                            string.Equals(req.Config.StudyAccountName, _engine.Config.StudyAccountName, StringComparison.OrdinalIgnoreCase))
                        {
                            req.Config.StudyAccountSid = _engine.Config.StudyAccountSid;
                        }

                        _engine.UpdateConfig(req.Config);
                        pendingCommit = BuildSnapshotLocked(true, false, false);
                        requireCommitSuccess = true;

                        zh = Strings.ResolveIsChinese(_engine.Config.UiLanguage);
                        resp.Ok = true;
                        resp.Message = Strings.T(zh, "設定已儲存。", "Settings saved.");
                        resp.State = CloneViaJson(_engine.State);
                        resp.Config = CloneViaJson(_engine.Config);
                        break;

                    case IpcActions.Heartbeat:
                        if (!isStudy)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "只有 Study 帳戶可提交活躍心跳。", "Only the Study account can send activity heartbeats.");
                            return resp;
                        }
                        if (!IsTrustedUiBinary(caller))
                        {
                            if (_logger != null) _logger.Warn("Rejected HEARTBEAT from untrusted process: " + caller.ProcessImagePath);
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "拒絕未受信任嘅用戶端程序。", "Rejected untrusted client binary.");
                            return resp;
                        }

                        _lastHeartbeatUtc = nowUtc;
                        _lastIdleSeconds = Math.Max(0, req.IdleSeconds);
                        _lastDesktopUnlocked = req.DesktopUnlocked;
                        _lastMediaPlaying = req.MediaPlaying;

                        if (sidAutoBound)
                        {
                            pendingCommit = BuildSnapshotLocked(true, false, false);
                        }

                        resp.Ok = true;
                        resp.State = CloneViaJson(_engine.State);
                        if (req.IncludeConfig)
                        {
                            resp.Config = _engine.Config.CloneForStudyClient();
                        }
                        break;

                    case IpcActions.SkipBreak:
                        if (!isStudy && !isMain)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足。", "Access denied.");
                            return resp;
                        }
                        bool skipped = _engine.SkipBreak();
                        if (skipped)
                        {
                            pendingCommit = BuildSnapshotLocked(false, true, false);
                        }
                        resp.Ok = skipped;
                        resp.Message = skipped
                            ? Strings.T(zh, "已跳過休息，繼續專注計時！", "Break skipped. Back to focus!")
                            : Strings.T(zh, "目前並非休息階段。", "Not currently in a break.");
                        resp.State = CloneViaJson(_engine.State);
                        break;

                    case IpcActions.StartEmergency:
                        if (!isStudy && !isMain)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足。", "Access denied.");
                            return resp;
                        }
                        if (!IsTrustedUiBinary(caller))
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "拒絕未受信任嘅用戶端程序。", "Rejected untrusted client binary.");
                            return resp;
                        }
                        string startEmErr;
                        if (_engine.StartEmergency(req.ConfirmPhrase, nowUtc, out startEmErr))
                        {
                            _lastEmergencyPingUtc = nowUtc;
                            pendingCommit = BuildSnapshotLocked(false, true, false);
                            if (_logger != null) _logger.Info("Emergency unlock cooldown started by " + caller.ShortUserName);
                            resp.Ok = true;
                            resp.Message = Strings.T(zh, "已啟動緊急解鎖冷卻倒數。", "Emergency unlock cooldown started.");
                        }
                        else
                        {
                            resp.Ok = false;
                            resp.Message = startEmErr;
                        }
                        resp.State = CloneViaJson(_engine.State);
                        break;

                    case IpcActions.EmergencyPing:
                        if (!isStudy && !isMain)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足。", "Access denied.");
                            return resp;
                        }
                        if (!IsTrustedUiBinary(caller))
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "拒絕未受信任嘅用戶端程序。", "Rejected untrusted client binary.");
                            return resp;
                        }
                        if (_engine.State.IsLocked && _engine.State.EmergencyActive)
                        {
                            _lastEmergencyPingUtc = nowUtc;
                        }
                        resp.Ok = true;
                        resp.State = CloneViaJson(_engine.State);
                        break;

                    case IpcActions.CancelEmergency:
                        if (!isStudy && !isMain)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足。", "Access denied.");
                            return resp;
                        }
                        _engine.CancelEmergency();
                        _lastEmergencyPingUtc = DateTime.MinValue;
                        pendingCommit = BuildSnapshotLocked(false, true, false);
                        resp.Ok = true;
                        resp.Message = Strings.T(zh, "已取消緊急解鎖冷卻。", "Emergency cooldown cancelled.");
                        resp.State = CloneViaJson(_engine.State);
                        break;

                    case IpcActions.CompleteEmergency:
                        if (!isStudy && !isMain)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足。", "Access denied.");
                            return resp;
                        }
                        if (!IsTrustedUiBinary(caller))
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "拒絕未受信任嘅用戶端程序。", "Rejected untrusted client binary.");
                            return resp;
                        }
                        string emErr;
                        if (_engine.CompleteEmergency(req.ConfirmPhrase, nowLocal, out emErr))
                        {
                            _lastEmergencyPingUtc = DateTime.MinValue;
                            pendingCommit = BuildSnapshotLocked(true, true, true);
                            requireCommitSuccess = true;
                            if (_logger != null) _logger.Info("Emergency unlock COMPLETED by " + caller.ShortUserName);
                            resp.Ok = true;
                            resp.Message = Strings.T(zh, "已通過緊急冷卻，主帳戶已解鎖！", "Emergency cooldown completed. Main account unlocked!");
                        }
                        else
                        {
                            resp.Ok = false;
                            resp.Message = emErr;
                        }
                        resp.State = CloneViaJson(_engine.State);
                        break;

                    case IpcActions.SwitchUser:
                        if (!isStudy && !isMain)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足。", "Access denied.");
                            return resp;
                        }
                        if (caller.SessionId > 0)
                        {
                            disconnectSessionAfterReply = caller.SessionId;
                            resp.Ok = true;
                            resp.Message = Strings.T(zh, "正在返回 Windows 登入畫面...", "Returning to Windows sign-in screen...");
                        }
                        else
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "找不到目前使用者 Session。", "Current user session not found.");
                        }
                        resp.State = CloneViaJson(_engine.State);
                        break;

                    default:
                        resp.Ok = false;
                        resp.Message = Strings.T(zh, "未知指令：", "Unknown action: ") + req.Action;
                        return resp;
                }
            }

            if (pendingCommit != null)
            {
                string commitErr;
                bool ok = _persistence.TryCommit(pendingCommit, out commitErr);
                if (!ok)
                {
                    if (_logger != null) _logger.Error("Disk commit failed during " + req.Action + ": " + commitErr);
                    if (requireCommitSuccess)
                    {
                        lock (_sync)
                        {
                            if (startedLockInThisCall)
                            {
                                _engine.State.IsLocked = false;
                                _engine.State.Status = LockStatuses.Unlocked;
                                disconnectSessionAfterReply = -1;
                            }
                            if (previousConfigBackup != null)
                            {
                                _engine.UpdateConfig(previousConfigBackup);
                            }
                        }
                        resp.Ok = false;
                        resp.Message = Strings.T(zh, "儲存至磁碟失敗：", "Failed to save state to disk: ") + commitErr;
                    }
                }
                else if (startedLockInThisCall && _logger != null)
                {
                    _logger.Info(string.Format("Lock started by {0} (SID={1}): target={2}s, mode={3}",
                        caller.ShortUserName, caller.UserSid, resp.State.TargetSeconds, resp.State.ClockMode));
                }
            }

            return resp;
        }

        private void ResolveCallerRolesLocked(CallerContext caller, out bool isMain, out bool isStudy, out bool sidAutoBound)
        {
            sidAutoBound = false;
            AppConfig cfg = _engine.Config;

            isStudy = MatchesAccount(caller.ShortUserName, caller.UserSid, cfg.StudyAccountName, cfg.StudyAccountSid);
            if (isStudy && string.IsNullOrWhiteSpace(cfg.StudyAccountSid) && !string.IsNullOrWhiteSpace(caller.UserSid))
            {
                cfg.StudyAccountSid = caller.UserSid;
                sidAutoBound = true;
            }

            if (isStudy)
            {
                isMain = false;
                return;
            }

            bool matchedMain = MatchesAccount(caller.ShortUserName, caller.UserSid, cfg.MainAccountName, cfg.MainAccountSid);
            if (matchedMain && string.IsNullOrWhiteSpace(cfg.MainAccountSid) && !string.IsNullOrWhiteSpace(caller.UserSid))
            {
                cfg.MainAccountSid = caller.UserSid;
                sidAutoBound = true;
            }

            bool unclaimedAndAdmin = string.IsNullOrWhiteSpace(cfg.MainAccountName) &&
                                     string.IsNullOrWhiteSpace(cfg.MainAccountSid) &&
                                     caller.IsElevatedAdmin;

            isMain = matchedMain || caller.IsElevatedAdmin || unclaimedAndAdmin;
        }

        private static bool MatchesAccount(string callerName, string callerSid, string expectedName, string expectedSid)
        {
            if (!string.IsNullOrWhiteSpace(expectedSid) && !string.IsNullOrWhiteSpace(callerSid))
            {
                return string.Equals(callerSid.Trim(), expectedSid.Trim(), StringComparison.OrdinalIgnoreCase);
            }

            if (!string.IsNullOrWhiteSpace(expectedName) && !string.IsNullOrWhiteSpace(callerName))
            {
                return string.Equals(callerName.Trim(), expectedName.Trim(), StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        private bool IsTrustedUiBinary(CallerContext caller)
        {
            if (!EnforceTrustedUiBinary) return true;
            if (caller == null || string.IsNullOrWhiteSpace(caller.ProcessImagePath)) return false;

            try
            {
                string actual = Path.GetFullPath(caller.ProcessImagePath.Trim());
                string expected = Path.GetFullPath(ExpectedUiExePath.Trim());
                return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private PersistenceSnapshot BuildSnapshotLocked(bool saveConfig, bool saveState, bool saveHistory)
        {
            PersistenceSnapshot snap = new PersistenceSnapshot();
            snap.SaveConfig = saveConfig;
            snap.SaveState = saveState;
            snap.SaveHistory = saveHistory;
            if (saveConfig) snap.ConfigJson = JsonStorage.Serialize(_engine.Config);
            if (saveState) snap.StateJson = JsonStorage.Serialize(_engine.State);
            if (saveHistory) snap.HistoryJson = JsonStorage.Serialize(_engine.History);
            return snap;
        }

        private static T CloneViaJson<T>(T value) where T : new()
        {
            return JsonStorage.Deserialize<T>(JsonStorage.Serialize(value));
        }
    }
}
