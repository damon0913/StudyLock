using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using StudyLock.Shared;

namespace StudyLock.Service
{
    public class StudyLockWindowsService : ServiceBase
    {
        private readonly object _sync = new object();
        private LockEngine _engine;
        private Timer _tickTimer;
        private Thread _pipeThread;
        private volatile bool _stopping;

        private readonly HashSet<int> _lockedSessions = new HashSet<int>();
        private DateTime _lastHeartbeatUtc = DateTime.MinValue;
        private int _lastIdleSeconds;
        private bool _lastDesktopUnlocked = true;
        private bool _lastMediaPlaying;
        private bool _lastEmergencyDialogOpen;

        private DateTime _lastSaveUtc = DateTime.MinValue;
        private DateTime _lastBlacklistScanUtc = DateTime.MinValue;
        private DateTime _suppressMainKickUntilUtc = DateTime.MinValue;
        private int _kickInProgressFlag;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out uint clientProcessId);

        public StudyLockWindowsService()
        {
            ServiceName = StudyPaths.ServiceName;
            CanStop = true;
            CanShutdown = true;
            CanHandleSessionChangeEvent = true;
            CanHandlePowerEvent = true;
        }

        public void StartInteractive()
        {
            OnStart(new string[0]);
        }

        public void StopInteractive()
        {
            OnStop();
        }

        protected override void OnStart(string[] args)
        {
            _stopping = false;
            Directory.CreateDirectory(StudyPaths.DataDir);

            AppConfig config = JsonStorage.LoadOrDefault<AppConfig>(StudyPaths.ConfigPath);
            config.Normalize();
            if (!File.Exists(StudyPaths.ConfigPath))
            {
                JsonStorage.SaveAtomic(StudyPaths.ConfigPath, config);
            }

            LockState state = JsonStorage.LoadOrDefault<LockState>(StudyPaths.StatePath);
            List<StudyHistoryEntry> history = JsonStorage.LoadOrDefault<List<StudyHistoryEntry>>(StudyPaths.HistoryPath);

            lock (_sync)
            {
                _engine = new LockEngine(config, state, history);
            }

            WriteLog("StudyLockService started. Main=" + config.MainAccountName + ", Study=" + config.StudyAccountName + ", IsLocked=" + state.IsLocked);

            _pipeThread = new Thread(PipeServerLoop);
            _pipeThread.IsBackground = true;
            _pipeThread.Start();

            _tickTimer = new Timer(OnTickCallback, null, 1000, 1000);
        }

        protected override void OnStop()
        {
            ShutdownInternal("OnStop");
        }

        protected override void OnShutdown()
        {
            ShutdownInternal("OnShutdown");
            base.OnShutdown();
        }

        private void ShutdownInternal(string reason)
        {
            _stopping = true;
            if (_tickTimer != null)
            {
                try { _tickTimer.Dispose(); } catch { }
                _tickTimer = null;
            }

            // 喚醒阻塞中嘅 WaitForConnection
            try
            {
                using (NamedPipeClientStream wake = new NamedPipeClientStream(".", StudyPaths.PipeName, PipeDirection.InOut))
                {
                    wake.Connect(200);
                }
            }
            catch { }

            lock (_sync)
            {
                if (_engine != null)
                {
                    PersistAllLocked();
                }
            }

            WriteLog("StudyLockService stopped (" + reason + ").");
        }

        protected override bool OnPowerEvent(PowerBroadcastStatus powerStatus)
        {
            if (powerStatus == PowerBroadcastStatus.Suspend)
            {
                lock (_sync)
                {
                    _lastHeartbeatUtc = DateTime.MinValue;
                    if (_engine != null)
                    {
                        _engine.ResetTickAnchor();
                        PersistAllLocked();
                    }
                }
                WriteLog("System suspending; flushed state and paused tick anchor.");
            }
            else if (powerStatus == PowerBroadcastStatus.ResumeAutomatic || powerStatus == PowerBroadcastStatus.ResumeSuspend)
            {
                lock (_sync)
                {
                    _lastHeartbeatUtc = DateTime.MinValue;
                    if (_engine != null)
                    {
                        _engine.ResetTickAnchor();
                    }
                }
                WriteLog("System resumed; awaiting fresh heartbeat.");
            }
            return base.OnPowerEvent(powerStatus);
        }

        protected override void OnSessionChange(SessionChangeDescription changeDescription)
        {
            lock (_sync)
            {
                int sid = changeDescription.SessionId;
                switch (changeDescription.Reason)
                {
                    case SessionChangeReason.SessionLock:
                        _lockedSessions.Add(sid);
                        break;
                    case SessionChangeReason.SessionUnlock:
                        _lockedSessions.Remove(sid);
                        break;
                    case SessionChangeReason.SessionLogoff:
                    case SessionChangeReason.ConsoleDisconnect:
                        _lockedSessions.Remove(sid);
                        break;
                }
            }
            base.OnSessionChange(changeDescription);
        }

        private void OnTickCallback(object stateObj)
        {
            if (_stopping) return;

            List<WtsSessionInfo> sessions = Win32Interop.EnumerateSessions();
            DateTime nowLocal = DateTime.Now;
            DateTime nowUtc = DateTime.UtcNow;

            bool shouldKickMain = false;
            int mainSessionToKick = -1;
            int remainingSecondsForWarning = 0;
            bool shouldScanBlacklist = false;
            List<int> studySessionIds = new List<int>();

            lock (_sync)
            {
                if (_engine == null) return;

                string mainName = _engine.Config.MainAccountName;
                string studyName = _engine.Config.StudyAccountName;

                bool studyActive = false;
                bool studyUnlocked = false;

                for (int i = 0; i < sessions.Count; i++)
                {
                    WtsSessionInfo s = sessions[i];
                    if (string.Equals(s.UserName, studyName, StringComparison.OrdinalIgnoreCase))
                    {
                        studySessionIds.Add(s.SessionId);
                        if (s.IsActive)
                        {
                            studyActive = true;
                            bool serviceSaysUnlocked = !_lockedSessions.Contains(s.SessionId);
                            studyUnlocked = serviceSaysUnlocked && _lastDesktopUnlocked;
                        }
                    }
                    else if (!string.IsNullOrWhiteSpace(mainName) && string.Equals(s.UserName, mainName, StringComparison.OrdinalIgnoreCase))
                    {
                        if (s.IsActive && !_lockedSessions.Contains(s.SessionId))
                        {
                            mainSessionToKick = s.SessionId;
                        }
                    }
                }

                bool heartbeatFresh = _lastHeartbeatUtc != DateTime.MinValue && (nowUtc - _lastHeartbeatUtc).TotalSeconds <= 4.0;

                TickResult tick = _engine.Tick(
                    nowLocal,
                    nowUtc,
                    studyActive,
                    studyUnlocked,
                    heartbeatFresh,
                    _lastIdleSeconds,
                    _lastMediaPlaying,
                    _lastEmergencyDialogOpen
                );

                if (tick.JustCompleted)
                {
                    WriteLog("Study goal completed! Main account unlocked.");
                    PersistAllLocked();
                    _lastSaveUtc = nowUtc;
                }
                else if (tick.JustExpired)
                {
                    WriteLog("Lock expired at daily reset time. Main account unlocked.");
                    PersistAllLocked();
                    _lastSaveUtc = nowUtc;
                }
                else if (tick.PhaseChanged || (tick.StateChanged && (nowUtc - _lastSaveUtc).TotalSeconds >= 5.0))
                {
                    PersistStateLocked();
                    _lastSaveUtc = nowUtc;
                }

                // 若仍處於鎖定狀態且 Main Account 處於活躍狀態 -> 強制彈提示並切換出去
                if (_engine.State.IsLocked && mainSessionToKick > 0 && nowUtc >= _suppressMainKickUntilUtc)
                {
                    shouldKickMain = true;
                    remainingSecondsForWarning = Math.Max(0, _engine.State.TargetSeconds - (int)Math.Floor(_engine.State.AccumulatedSeconds));
                }

                // 每 2 秒掃描一次 Study Session 嘅娛樂 App 黑名單
                if (studySessionIds.Count > 0 && (nowUtc - _lastBlacklistScanUtc).TotalSeconds >= 2.0)
                {
                    _lastBlacklistScanUtc = nowUtc;
                    shouldScanBlacklist = true;
                }
            }

            if (shouldKickMain)
            {
                TriggerMainAccountKick(mainSessionToKick, remainingSecondsForWarning);
            }

            if (shouldScanBlacklist)
            {
                ScanAndKillBlacklistedProcesses(studySessionIds);
            }
        }

        private void TriggerMainAccountKick(int sessionId, int remainingSeconds)
        {
            if (Interlocked.CompareExchange(ref _kickInProgressFlag, 1, 0) != 0)
            {
                return;
            }

            bool zh = true;
            string studyAccName = "Study";
            lock (_sync)
            {
                if (_engine != null)
                {
                    zh = Strings.ResolveIsChinese(_engine.Config.UiLanguage);
                    studyAccName = _engine.Config.StudyAccountName;
                }
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    TimeSpan rem = TimeSpan.FromSeconds(remainingSeconds);
                    string title = zh ? "StudyLock — 溫書鎖定中" : "StudyLock — Study Lock Active";
                    string msg;
                    if (zh)
                    {
                        string timeText = string.Format("{0} 小時 {1:D2} 分鐘 {2:D2} 秒", (int)rem.TotalHours, rem.Minutes, rem.Seconds);
                        msg = string.Format(
                            "溫書鎖定進行中，主帳戶目前尚未解鎖！\r\n\r\n尚餘專注時間：{0}\r\n\r\n系統將於 4 秒後自動返回登入畫面，請切換至 {1} 帳戶繼續溫書。",
                            timeText,
                            studyAccName
                        );
                    }
                    else
                    {
                        string timeText = string.Format("{0:D2}:{1:D2}:{2:D2}", (int)rem.TotalHours, rem.Minutes, rem.Seconds);
                        msg = string.Format(
                            "Your Main Account is currently locked while a StudyLock session is in progress.\r\n\r\nRemaining focus time: {0}\r\n\r\nReturning to the Windows sign-in screen in 4 seconds. Please switch to the {1} account to continue studying.",
                            timeText,
                            studyAccName
                        );
                    }

                    WriteLog("Detected active Main Account session " + sessionId + " while locked. Showing warning and disconnecting.");
                    Win32Interop.SendSessionMessage(sessionId, title, msg, 4, true);
                    Win32Interop.DisconnectSession(sessionId);
                    Thread.Sleep(1200);
                }
                catch (Exception ex)
                {
                    WriteLog("Error disconnecting Main Account: " + ex.Message);
                    try { Win32Interop.DisconnectSession(sessionId); } catch { }
                }
                finally
                {
                    Interlocked.Exchange(ref _kickInProgressFlag, 0);
                }
            });
        }

        private void ScanAndKillBlacklistedProcesses(List<int> studySessionIds)
        {
            Process[] procs = null;
            try
            {
                procs = Process.GetProcesses();
                for (int i = 0; i < procs.Length; i++)
                {
                    Process proc = procs[i];
                    try
                    {
                        // 嚴格只檢查 Study 帳戶嘅 Session，絕不影響 Main Account 背景程式！
                        if (!studySessionIds.Contains(proc.SessionId)) continue;

                        string name = proc.ProcessName;
                        if (string.Equals(name, "StudyLockUI", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, "StudyLockService", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        bool isBlocked;
                        lock (_sync)
                        {
                            isBlocked = _engine != null && _engine.IsProcessBlacklisted(name);
                        }

                        if (isBlocked)
                        {
                            proc.Kill();
                            WriteLog("Terminated blacklisted process in Study session: " + name + " (PID=" + proc.Id + ", Session=" + proc.SessionId + ")");
                            lock (_sync)
                            {
                                if (_engine != null)
                                {
                                    _engine.RecordBlockedApp(name, DateTime.Now);
                                    PersistStateLocked();
                                }
                            }
                        }
                    }
                    catch
                    {
                        // 進程可能已自行退出或無法存取，忽略
                    }
                    finally
                    {
                        try { proc.Dispose(); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                WriteLog("Blacklist scan error: " + ex.Message);
            }
        }

        private void PipeServerLoop()
        {
            while (!_stopping)
            {
                NamedPipeServerStream server = null;
                try
                {
                    PipeSecurity ps = CreatePipeSecurity();
                    server = new NamedPipeServerStream(
                        StudyPaths.PipeName,
                        PipeDirection.InOut,
                        NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous,
                        4096,
                        4096,
                        ps
                    );

                    server.WaitForConnection();
                    if (_stopping)
                    {
                        server.Dispose();
                        break;
                    }

                    NamedPipeServerStream accepted = server;
                    server = null;
                    ThreadPool.QueueUserWorkItem(delegate { HandlePipeClient(accepted); });
                }
                catch (Exception ex)
                {
                    if (server != null)
                    {
                        try { server.Dispose(); } catch { }
                    }
                    if (!_stopping)
                    {
                        WriteLog("Pipe server loop error: " + ex.Message);
                        Thread.Sleep(500);
                    }
                }
            }
        }

        private static PipeSecurity CreatePipeSecurity()
        {
            PipeSecurity ps = new PipeSecurity();
            ps.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
            ps.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
            ps.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                PipeAccessRights.ReadWrite,
                AccessControlType.Allow));
            return ps;
        }

        private void HandlePipeClient(NamedPipeServerStream pipe)
        {
            int disconnectSessionAfterReply = -1;
            try
            {
                using (pipe)
                using (StreamReader reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true))
                using (StreamWriter writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true))
                {
                    writer.AutoFlush = true;
                    string line = reader.ReadLine();
                    if (string.IsNullOrWhiteSpace(line)) return;

                    // 透過核心層 Impersonation 驗證真實呼叫者帳戶與權限（不可偽造）
                    string callerUser = "";
                    bool callerIsAdmin = false;
                    int callerSessionId = -1;

                    try
                    {
                        uint clientPid;
                        if (GetNamedPipeClientProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out clientPid) && clientPid > 0)
                        {
                            using (Process clientProc = Process.GetProcessById((int)clientPid))
                            {
                                callerSessionId = clientProc.SessionId;
                            }
                        }
                    }
                    catch { }

                    pipe.RunAsClient(delegate
                    {
                        using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                        {
                            if (id != null)
                            {
                                callerUser = ExtractShortAccountName(id.Name);
                                WindowsPrincipal wp = new WindowsPrincipal(id);
                                callerIsAdmin = wp.IsInRole(WindowsBuiltInRole.Administrator);
                            }
                        }
                    });

                    IpcRequest req = JsonStorage.Deserialize<IpcRequest>(line);
                    IpcResponse resp = ProcessRequest(req, callerUser, callerIsAdmin, callerSessionId, out disconnectSessionAfterReply);
                    writer.WriteLine(JsonStorage.Serialize(resp));
                }
            }
            catch (Exception ex)
            {
                WriteLog("Pipe client error: " + ex.Message);
            }

            if (disconnectSessionAfterReply > 0)
            {
                Thread.Sleep(250);
                Win32Interop.DisconnectSession(disconnectSessionAfterReply);
            }
        }

        private IpcResponse ProcessRequest(
            IpcRequest req,
            string callerUser,
            bool callerIsAdmin,
            int callerSessionId,
            out int disconnectSessionAfterReply)
        {
            disconnectSessionAfterReply = -1;
            IpcResponse resp = new IpcResponse();
            resp.ServerTimeIso = IsoTime.Format(DateTime.Now);

            if (req == null || string.IsNullOrWhiteSpace(req.Action))
            {
                resp.Ok = false;
                resp.Message = "無效指令。";
                return resp;
            }

            lock (_sync)
            {
                bool zh = Strings.ResolveIsChinese(_engine.Config.UiLanguage);
                bool isStudy = string.Equals(callerUser, _engine.Config.StudyAccountName, StringComparison.OrdinalIgnoreCase);
                bool isMainOrAdmin = !isStudy && (callerIsAdmin || (!string.IsNullOrWhiteSpace(_engine.Config.MainAccountName) && string.Equals(callerUser, _engine.Config.MainAccountName, StringComparison.OrdinalIgnoreCase)));

                switch (req.Action)
                {
                    case IpcActions.GetStatus:
                        resp.Ok = true;
                        resp.State = _engine.State;
                        resp.Config = _engine.Config;
                        if (req.IncludeHistory)
                        {
                            resp.History = _engine.History;
                        }
                        return resp;

                    case IpcActions.StartLock:
                        if (!isMainOrAdmin)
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
                        if (string.IsNullOrWhiteSpace(_engine.Config.MainAccountName) && !string.IsNullOrWhiteSpace(callerUser))
                        {
                            _engine.Config.MainAccountName = callerUser;
                        }
                        string startErr;
                        if (!_engine.StartLock(
                            req.TargetSeconds,
                            req.ClockMode,
                            req.CustomFocusMinutes,
                            req.CustomBreakMinutes,
                            DateTime.Now,
                            DateTime.UtcNow,
                            out startErr))
                        {
                            resp.Ok = false;
                            resp.Message = startErr;
                            return resp;
                        }
                        _lastHeartbeatUtc = DateTime.MinValue;
                        _suppressMainKickUntilUtc = DateTime.UtcNow.AddSeconds(6);
                        PersistAllLocked();
                        WriteLog(string.Format("Lock started by {0}: target={1}s, mode={2}, expires={3}",
                            callerUser, _engine.State.TargetSeconds, _engine.State.ClockMode, _engine.State.ExpiresAtIso));

                        disconnectSessionAfterReply = callerSessionId;
                        resp.Ok = true;
                        resp.Message = Strings.T(zh, "已啟動溫書鎖定，正在切換回登入畫面...", "Study lock started. Returning to sign-in screen...");
                        resp.State = _engine.State;
                        resp.Config = _engine.Config;
                        return resp;

                    case IpcActions.UpdateConfig:
                        if (!isMainOrAdmin)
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
                        if (string.IsNullOrWhiteSpace(req.Config.MainAccountName))
                        {
                            req.Config.MainAccountName = !string.IsNullOrWhiteSpace(_engine.Config.MainAccountName)
                                ? _engine.Config.MainAccountName
                                : callerUser;
                        }
                        _engine.UpdateConfig(req.Config);
                        PersistConfigLocked();
                        WriteLog("Configuration updated by " + callerUser);
                        resp.Ok = true;
                        resp.Message = Strings.T(zh, "設定已儲存。", "Settings saved.");
                        resp.State = _engine.State;
                        resp.Config = _engine.Config;
                        return resp;

                    case IpcActions.Heartbeat:
                        if (!isStudy)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "只有 Study 帳戶可提交活躍心跳。", "Only the Study account can send activity heartbeats.");
                            return resp;
                        }
                        _lastHeartbeatUtc = DateTime.UtcNow;
                        _lastIdleSeconds = Math.Max(0, req.IdleSeconds);
                        _lastDesktopUnlocked = req.DesktopUnlocked;
                        _lastMediaPlaying = req.MediaPlaying;
                        _lastEmergencyDialogOpen = req.EmergencyDialogOpen;

                        resp.Ok = true;
                        resp.State = _engine.State;
                        resp.Config = _engine.Config;
                        return resp;

                    case IpcActions.SkipBreak:
                        if (!isStudy && !isMainOrAdmin)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足。", "Access denied.");
                            return resp;
                        }
                        bool skipped = _engine.SkipBreak();
                        if (skipped) PersistStateLocked();
                        resp.Ok = skipped;
                        resp.Message = skipped
                            ? Strings.T(zh, "已跳過休息，繼續專注計時！", "Break skipped. Back to focus!")
                            : Strings.T(zh, "目前並非休息階段。", "Not currently in a break.");
                        resp.State = _engine.State;
                        resp.Config = _engine.Config;
                        return resp;

                    case IpcActions.StartEmergency:
                        if (!isStudy && !isMainOrAdmin)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足。", "Access denied.");
                            return resp;
                        }
                        if (_engine.StartEmergency())
                        {
                            _lastEmergencyDialogOpen = true;
                            PersistStateLocked();
                            WriteLog("Emergency unlock cooldown started by " + callerUser + " (" + _engine.State.EmergencyRequiredSeconds + "s).");
                            resp.Ok = true;
                            resp.Message = Strings.T(zh, "已啟動緊急解鎖冷卻倒數。", "Emergency unlock cooldown started.");
                        }
                        else
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "目前並未鎖定。", "Not currently locked.");
                        }
                        resp.State = _engine.State;
                        resp.Config = _engine.Config;
                        return resp;

                    case IpcActions.CancelEmergency:
                        _engine.CancelEmergency();
                        _lastEmergencyDialogOpen = false;
                        PersistStateLocked();
                        resp.Ok = true;
                        resp.Message = Strings.T(zh, "已取消緊急解鎖冷卻。", "Emergency cooldown cancelled.");
                        resp.State = _engine.State;
                        resp.Config = _engine.Config;
                        return resp;

                    case IpcActions.CompleteEmergency:
                        if (!isStudy && !isMainOrAdmin)
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "權限不足。", "Access denied.");
                            return resp;
                        }
                        string emErr;
                        if (_engine.CompleteEmergency(DateTime.Now, out emErr))
                        {
                            _lastEmergencyDialogOpen = false;
                            PersistAllLocked();
                            WriteLog("Emergency unlock COMPLETED by " + callerUser + ". Main account unlocked.");
                            resp.Ok = true;
                            resp.Message = Strings.T(zh, "已通過緊急冷卻，主帳戶已解鎖！", "Emergency cooldown completed. Main account unlocked!");
                        }
                        else
                        {
                            resp.Ok = false;
                            resp.Message = emErr;
                        }
                        resp.State = _engine.State;
                        resp.Config = _engine.Config;
                        return resp;

                    case IpcActions.SwitchUser:
                        if (callerSessionId > 0)
                        {
                            disconnectSessionAfterReply = callerSessionId;
                            resp.Ok = true;
                            resp.Message = Strings.T(zh, "正在返回 Windows 登入畫面...", "Returning to Windows sign-in screen...");
                        }
                        else
                        {
                            resp.Ok = false;
                            resp.Message = Strings.T(zh, "找不到目前使用者 Session。", "Current user session not found.");
                        }
                        resp.State = _engine.State;
                        return resp;

                    default:
                        resp.Ok = false;
                        resp.Message = Strings.T(zh, "未知指令：", "Unknown action: ") + req.Action;
                        return resp;
                }
            }
        }

        private static string ExtractShortAccountName(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return "";
            int slash = fullName.LastIndexOf('\\');
            if (slash >= 0 && slash + 1 < fullName.Length)
            {
                return fullName.Substring(slash + 1);
            }
            return fullName;
        }

        private void PersistConfigLocked()
        {
            try { JsonStorage.SaveAtomic(StudyPaths.ConfigPath, _engine.Config); } catch { }
        }

        private void PersistStateLocked()
        {
            try { JsonStorage.SaveAtomic(StudyPaths.StatePath, _engine.State); } catch { }
        }

        private void PersistAllLocked()
        {
            try { JsonStorage.SaveAtomic(StudyPaths.ConfigPath, _engine.Config); } catch { }
            try { JsonStorage.SaveAtomic(StudyPaths.StatePath, _engine.State); } catch { }
            try { JsonStorage.SaveAtomic(StudyPaths.HistoryPath, _engine.History); } catch { }
        }

        private static void WriteLog(string message)
        {
            try
            {
                Directory.CreateDirectory(StudyPaths.DataDir);
                string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}{2}", DateTime.Now, message, Environment.NewLine);
                File.AppendAllText(StudyPaths.LogPath, line, Encoding.UTF8);
            }
            catch
            {
                // 忽略日誌寫入失敗
            }
        }
    }
}
