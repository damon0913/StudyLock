using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using System.Threading;
using StudyLock.Shared;

namespace StudyLock.Service
{
    public class StudyLockWindowsService : ServiceBase
    {
        private ServiceLogger _logger;
        private ServiceControllerCore _core;
        private PipeServerHost _pipeHost;
        private Timer _tickTimer;

        private readonly ManualResetEventSlim _tickIdleEvent = new ManualResetEventSlim(true);
        private int _tickRunningFlag;
        private int _kickInProgressFlag;
        private volatile bool _stopping;

        private long _lastStopwatchTicks;
        private bool _hasStopwatchAnchor;
        private DateTime _lastBlacklistScanUtc = DateTime.MinValue;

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

            _logger = new ServiceLogger(StudyPaths.LogPath);
            Action<string> warnHandler = delegate(string msg) { _logger.Warn(msg); };

            AppConfig config = JsonStorage.LoadOrDefault<AppConfig>(StudyPaths.ConfigPath, warnHandler);
            config.Normalize();
            PopulateMissingSids(config);

            if (!File.Exists(StudyPaths.ConfigPath))
            {
                string initErr;
                if (!JsonStorage.TrySaveAtomic(StudyPaths.ConfigPath, config, out initErr))
                {
                    _logger.Error("Failed saving initial config.json: " + initErr);
                }
            }

            LockState state = JsonStorage.LoadOrDefault<LockState>(StudyPaths.StatePath, warnHandler);
            List<StudyHistoryEntry> history = JsonStorage.LoadOrDefault<List<StudyHistoryEntry>>(StudyPaths.HistoryPath, warnHandler);

            LockEngine engine = new LockEngine(config, state, history);
            IServicePersistence persistence = new DiskServicePersistence(StudyPaths.ConfigPath, StudyPaths.StatePath, StudyPaths.HistoryPath);
            _core = new ServiceControllerCore(engine, persistence, _logger);

            _logger.Info(string.Format("StudyLockService v1.1 started. Main={0} ({1}), Study={2} ({3}), IsLocked={4}",
                config.MainAccountName, config.MainAccountSid, config.StudyAccountName, config.StudyAccountSid, state.IsLocked));

            _lastStopwatchTicks = Stopwatch.GetTimestamp();
            _hasStopwatchAnchor = true;

            _pipeHost = new PipeServerHost(_core, _logger);
            _pipeHost.Start();

            _tickTimer = new Timer(OnTickCallback, null, 1000, 1000);
        }

        private static void PopulateMissingSids(AppConfig config)
        {
            string sid;
            if (string.IsNullOrWhiteSpace(config.MainAccountSid) && !string.IsNullOrWhiteSpace(config.MainAccountName))
            {
                if (AccountSidHelper.TryResolveNameToSid(config.MainAccountName, out sid))
                {
                    config.MainAccountSid = sid;
                }
            }
            if (string.IsNullOrWhiteSpace(config.StudyAccountSid) && !string.IsNullOrWhiteSpace(config.StudyAccountName))
            {
                if (AccountSidHelper.TryResolveNameToSid(config.StudyAccountName, out sid))
                {
                    config.StudyAccountSid = sid;
                }
            }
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

            // 等待正在執行中嘅 OnTickCallback 結束，避免與關機存檔競態
            _tickIdleEvent.Wait(3000);

            if (_pipeHost != null)
            {
                try { _pipeHost.Dispose(); } catch { }
                _pipeHost = null;
            }

            if (_core != null)
            {
                _core.FlushAll();
            }

            if (_logger != null)
            {
                _logger.Info("StudyLockService stopped (" + reason + ").");
            }
        }

        protected override bool OnPowerEvent(PowerBroadcastStatus powerStatus)
        {
            if (powerStatus == PowerBroadcastStatus.Suspend)
            {
                _hasStopwatchAnchor = false;
                if (_core != null) _core.OnPowerSuspend();
                if (_logger != null) _logger.Info("System suspending; flushed state and reset monotonic anchor.");
            }
            else if (powerStatus == PowerBroadcastStatus.ResumeAutomatic || powerStatus == PowerBroadcastStatus.ResumeSuspend)
            {
                _lastStopwatchTicks = Stopwatch.GetTimestamp();
                _hasStopwatchAnchor = true;
                if (_core != null) _core.OnPowerResume();
                if (_logger != null) _logger.Info("System resumed; awaiting fresh heartbeat.");
            }
            return base.OnPowerEvent(powerStatus);
        }

        protected override void OnSessionChange(SessionChangeDescription changeDescription)
        {
            if (_core != null)
            {
                int sid = changeDescription.SessionId;
                switch (changeDescription.Reason)
                {
                    case SessionChangeReason.SessionLock:
                        _core.OnSessionLocked(sid);
                        break;
                    case SessionChangeReason.SessionUnlock:
                    case SessionChangeReason.SessionLogoff:
                    case SessionChangeReason.ConsoleDisconnect:
                        _core.OnSessionUnlockedOrClosed(sid);
                        break;
                }
            }
            base.OnSessionChange(changeDescription);
        }

        private void OnTickCallback(object stateObj)
        {
            if (_stopping || _core == null) return;

            // 防重入：若上一次掃描耗時超過 1 秒，跳過重疊回呼
            if (Interlocked.CompareExchange(ref _tickRunningFlag, 1, 0) != 0)
            {
                return;
            }

            _tickIdleEvent.Reset();
            try
            {
                if (_stopping) return;

                long nowTicks = Stopwatch.GetTimestamp();
                double monotonicDelta = 0.0;
                if (_hasStopwatchAnchor)
                {
                    double elapsed = (double)(nowTicks - _lastStopwatchTicks) / Stopwatch.Frequency;
                    if (elapsed > 0.0 && elapsed <= 3.0)
                    {
                        monotonicDelta = elapsed;
                    }
                }
                _lastStopwatchTicks = nowTicks;
                _hasStopwatchAnchor = true;

                List<WtsSessionInfo> sessions = Win32Interop.EnumerateSessions();
                DateTime nowLocal = DateTime.Now;
                DateTime nowUtc = DateTime.UtcNow;

                bool shouldKickMain;
                int mainSessionToKick;
                int remainingSeconds;
                List<int> studySessionIds;

                _core.ProcessSupervisorTick(
                    nowLocal,
                    nowUtc,
                    monotonicDelta,
                    sessions,
                    out shouldKickMain,
                    out mainSessionToKick,
                    out remainingSeconds,
                    out studySessionIds
                );

                if (shouldKickMain && mainSessionToKick > 0)
                {
                    TriggerMainAccountKick(mainSessionToKick, remainingSeconds);
                }

                if (studySessionIds.Count > 0 && (nowUtc - _lastBlacklistScanUtc).TotalSeconds >= 2.0)
                {
                    _lastBlacklistScanUtc = nowUtc;
                    ScanAndKillBlacklistedProcesses(studySessionIds);
                }
            }
            catch (Exception ex)
            {
                if (_logger != null) _logger.Error("Unhandled error in OnTickCallback: " + ex.Message);
            }
            finally
            {
                _tickIdleEvent.Set();
                Interlocked.Exchange(ref _tickRunningFlag, 0);
            }
        }

        private void TriggerMainAccountKick(int sessionId, int remainingSeconds)
        {
            if (Interlocked.CompareExchange(ref _kickInProgressFlag, 1, 0) != 0)
            {
                return;
            }

            bool zh = Strings.ResolveIsChinese(_core.CurrentUiLanguage);
            string studyAccName = _core.StudyAccountName;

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

                    if (_logger != null) _logger.Info("Active Main Account session " + sessionId + " detected while locked; displaying 4s notice.");
                    Win32Interop.SendSessionMessage(sessionId, title, msg, 4, true);

                    // 4 秒對話框結束後必須重新檢查是否仍在鎖定狀態，避免剛好解鎖卻誤踢！
                    if (!_stopping && _core != null && _core.IsCurrentlyLocked)
                    {
                        Win32Interop.DisconnectSession(sessionId);
                        Thread.Sleep(1000);
                    }
                }
                catch (Exception ex)
                {
                    if (_logger != null) _logger.Error("Error disconnecting Main Account: " + ex.Message);
                    if (!_stopping && _core != null && _core.IsCurrentlyLocked)
                    {
                        try { Win32Interop.DisconnectSession(sessionId); } catch { }
                    }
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
                        if (!studySessionIds.Contains(proc.SessionId)) continue;

                        string name = proc.ProcessName;
                        if (string.Equals(name, "StudyLockUI", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, "StudyLockService", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        if (_core != null && _core.IsProcessBlacklisted(name))
                        {
                            proc.Kill();
                            if (_logger != null)
                            {
                                _logger.Info("Terminated blacklisted process in Study session: " + name + " (PID=" + proc.Id + ", Session=" + proc.SessionId + ")");
                            }
                            _core.RecordBlockedApp(name, DateTime.Now);
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        try { proc.Dispose(); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                if (_logger != null) _logger.Error("Blacklist scan error: " + ex.Message);
            }
        }
    }
}
