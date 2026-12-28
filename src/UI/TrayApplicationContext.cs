using System;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Windows.Forms;
using StudyLock.Shared;

namespace StudyLock.UI
{
    public class TrayApplicationContext : ApplicationContext
    {
        private readonly NotifyIcon _trayIcon;
        private readonly Timer _pollTimer;
        private readonly MediaDetector _mediaDetector = new MediaDetector();

        private readonly ToolStripMenuItem _miStatusHeader;
        private readonly ToolStripMenuItem _miOpenDashboard;
        private readonly ToolStripMenuItem _miOpenStudyFolder;
        private readonly ToolStripMenuItem _miTogglePill;
        private readonly ToolStripMenuItem _miSkipBreak;
        private readonly ToolStripMenuItem _miSwitchMain;
        private readonly ToolStripMenuItem _miEmergency;

        private FloatingPillForm _pillForm;
        private EmergencyUnlockForm _emergencyForm;
        private MainDashboardForm _dashboardForm;

        private AppConfig _config = new AppConfig();
        private LockState _lastState = new LockState();
        private bool _zh;
        private bool _isStudyUser;
        private bool _userHidPill;
        private bool _initializedSeqs;
        private int _lastBlockedSeq;
        private int _lastPhaseSeq;
        private int _lastCompletionSeq;
        private bool _shortcutChecked;

        private System.Drawing.Icon _iconGreen;
        private System.Drawing.Icon _iconCyan;
        private System.Drawing.Icon _iconTeal;
        private System.Drawing.Icon _iconAmber;
        private System.Drawing.Icon _iconBlue;

        public TrayApplicationContext()
        {
            _iconGreen = Theme.CreateTrayIcon(Theme.Success, "S");
            _iconCyan = Theme.CreateTrayIcon(Theme.MediaCyan, "▶");
            _iconTeal = Theme.CreateTrayIcon(Theme.BreakTeal, "☕");
            _iconAmber = Theme.CreateTrayIcon(Theme.Warning, "‖");
            _iconBlue = Theme.CreateTrayIcon(Theme.Accent, "S");

            _zh = Strings.ResolveIsChinese(UiLanguages.Auto);
            _isStudyUser = string.Equals(Environment.UserName, "Study", StringComparison.OrdinalIgnoreCase);

            ContextMenuStrip menu = new ContextMenuStrip();

            _miStatusHeader = new ToolStripMenuItem("StudyLock");
            _miStatusHeader.Enabled = false;
            menu.Items.Add(_miStatusHeader);
            menu.Items.Add(new ToolStripSeparator());

            _miOpenDashboard = new ToolStripMenuItem();
            _miOpenDashboard.Click += delegate { OpenDashboard(); };
            menu.Items.Add(_miOpenDashboard);

            _miOpenStudyFolder = new ToolStripMenuItem();
            _miOpenStudyFolder.Visible = false;
            _miOpenStudyFolder.Click += delegate { OpenStudyFolder(); };
            menu.Items.Add(_miOpenStudyFolder);

            _miTogglePill = new ToolStripMenuItem();
            _miTogglePill.Click += delegate { ToggleFloatingPill(); };
            menu.Items.Add(_miTogglePill);

            _miSkipBreak = new ToolStripMenuItem();
            _miSkipBreak.Visible = false;
            _miSkipBreak.Click += delegate { SendSkipBreak(); };
            menu.Items.Add(_miSkipBreak);

            menu.Items.Add(new ToolStripSeparator());

            _miSwitchMain = new ToolStripMenuItem();
            _miSwitchMain.Visible = false;
            _miSwitchMain.Click += delegate { RequestSwitchUser(); };
            menu.Items.Add(_miSwitchMain);

            _miEmergency = new ToolStripMenuItem();
            _miEmergency.Visible = false;
            _miEmergency.Click += delegate { OpenEmergencyDialog(); };
            menu.Items.Add(_miEmergency);

            ApplyMenuLocalization();

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = _iconBlue;
            _trayIcon.Text = "StudyLock";
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate
            {
                if (_isStudyUser) ToggleFloatingPill();
                else OpenDashboard();
            };

            if (_isStudyUser)
            {
                _miOpenDashboard.Visible = false;
                EnsurePillCreated();
            }
            else
            {
                _miTogglePill.Visible = false;
            }

            _pollTimer = new Timer();
            _pollTimer.Interval = 1000;
            _pollTimer.Tick += OnPollTick;
            _pollTimer.Start();

            OnPollTick(this, EventArgs.Empty);
        }

        private void ApplyMenuLocalization()
        {
            _miOpenDashboard.Text = Strings.T(_zh, "打開 StudyLock 主控台", "Open StudyLock Dashboard");
            _miTogglePill.Text = Strings.T(_zh, "顯示／隱藏迷你懸浮計時條", "Show / Hide Floating Timer");
            _miSkipBreak.Text = Strings.T(_zh, "跳過休息，繼續專注", "Skip Break & Resume Focus");
            _miSwitchMain.Text = Strings.T(_zh, "立即切換回 Main Account", "Switch Back to Main Account");
            _miEmergency.Text = Strings.T(_zh, "緊急解鎖 Main Account...", "Emergency Unlock Main Account...");

            bool hasFolder = !string.IsNullOrWhiteSpace(_config.StudyFolderPath) && Directory.Exists(_config.StudyFolderPath);
            _miOpenStudyFolder.Visible = hasFolder;
            if (hasFolder)
            {
                string leaf = Theme.GetStudyFolderDisplayName(_config.StudyFolderPath);
                _miOpenStudyFolder.Text = _zh
                    ? string.Format("打開溫書資料夾 ({0})", leaf)
                    : string.Format("Open Study Folder ({0})", leaf);
            }
        }

        private void EnsurePillCreated()
        {
            if (_pillForm != null && !_pillForm.IsDisposed) return;

            _pillForm = new FloatingPillForm();
            _pillForm.HideRequested += delegate
            {
                _userHidPill = true;
                _pillForm.Hide();
            };
            _pillForm.SkipBreakRequested += delegate { SendSkipBreak(); };
            _pillForm.DoubleClickAction += delegate
            {
                if (_lastState != null && !_lastState.IsLocked)
                {
                    RequestSwitchUser();
                }
            };
        }

        private void ToggleFloatingPill()
        {
            EnsurePillCreated();
            if (_pillForm.Visible)
            {
                _userHidPill = true;
                _pillForm.Hide();
            }
            else
            {
                _userHidPill = false;
                _pillForm.UpdateView(_lastState, _config);
                _pillForm.Show();
            }
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            IpcResponse resp;

            if (_isStudyUser)
            {
                IpcRequest hb = new IpcRequest();
                hb.Action = IpcActions.Heartbeat;
                hb.IdleSeconds = Win32Interop.GetIdleSeconds();
                hb.DesktopUnlocked = Win32Interop.IsCurrentDesktopUnlocked();
                hb.MediaPlaying = _mediaDetector.IsMediaActivelyPlaying();
                hb.EmergencyDialogOpen =
                    (_emergencyForm != null && !_emergencyForm.IsDisposed && _emergencyForm.Visible && _emergencyForm.IsCoolingDown)
                    || EmergencyUnlockForm.IsAnyEmergencyCooldownActive();
                resp = IpcClient.Send(hb, 800);
            }
            else
            {
                resp = IpcClient.Send(new IpcRequest { Action = IpcActions.GetStatus }, 800);
            }

            if (!resp.Ok || resp.State == null)
            {
                _miStatusHeader.Text = Strings.T(_zh, "StudyLockService 未連線", "StudyLockService Offline");
                _trayIcon.Icon = _iconAmber;
                _trayIcon.Text = Strings.T(_zh, "StudyLock (未連線)", "StudyLock (Offline)");
                if (_isStudyUser && _pillForm != null && _pillForm.Visible)
                {
                    _pillForm.UpdateView(null, _config);
                }
                return;
            }

            if (resp.Config != null)
            {
                _config = resp.Config;
                _zh = Strings.ResolveIsChinese(_config.UiLanguage);
                _isStudyUser = string.Equals(Environment.UserName, _config.StudyAccountName, StringComparison.OrdinalIgnoreCase);
                _miOpenDashboard.Visible = !_isStudyUser;
                _miTogglePill.Visible = _isStudyUser;
                ApplyMenuLocalization();

                if (_isStudyUser && !_shortcutChecked)
                {
                    _shortcutChecked = true;
                    Theme.EnsureStudyFolderShortcut(_config.StudyFolderPath);
                }
            }

            LockState st = resp.State;
            _lastState = st;

            if (!_initializedSeqs)
            {
                _initializedSeqs = true;
                _lastBlockedSeq = st.BlockedEventSeq;
                _lastPhaseSeq = st.PhaseEventSeq;
                _lastCompletionSeq = st.CompletionEventSeq;
            }
            else if (_isStudyUser)
            {
                HandleNotifications(st);
            }

            UpdateTrayAndPill(st);

            if (_emergencyForm != null && !_emergencyForm.IsDisposed && _emergencyForm.Visible)
            {
                _emergencyForm.UpdateFromState(st);
            }
        }

        private void HandleNotifications(LockState st)
        {
            if (st.BlockedEventSeq > _lastBlockedSeq)
            {
                _lastBlockedSeq = st.BlockedEventSeq;
                _trayIcon.ShowBalloonTip(
                    3500,
                    Strings.T(_zh, "StudyLock — 已攔截娛樂程式", "StudyLock — Distraction Blocked"),
                    _zh
                        ? string.Format("已自動關閉黑名單程式「{0}」，保持專注溫書！", st.LastBlockedApp)
                        : string.Format("Closed blacklisted app \"{0}\" to keep you focused!", st.LastBlockedApp),
                    ToolTipIcon.Warning
                );
            }

            if (st.PhaseEventSeq > _lastPhaseSeq)
            {
                _lastPhaseSeq = st.PhaseEventSeq;
                if (st.LastPhaseEvent == "BreakStarted")
                {
                    try { SystemSounds.Asterisk.Play(); } catch { }
                    _trayIcon.ShowBalloonTip(
                        5000,
                        Strings.T(_zh, "番茄鐘 — 專注輪次完成！", "Pomodoro — Focus Round Complete!"),
                        _zh
                            ? string.Format("已完成第 {0} 粒番茄！現在進入 {1} 分鐘休息，可以起身飲水歇息。", st.CompletedPomodoros, st.BreakMinutes)
                            : string.Format("Round {0} complete! Take a {1}-minute break — step away and rest.", st.CompletedPomodoros, st.BreakMinutes),
                        ToolTipIcon.Info
                    );
                }
                else if (st.LastPhaseEvent == "BreakEnded")
                {
                    try { SystemSounds.Exclamation.Play(); } catch { }
                    _trayIcon.ShowBalloonTip(
                        5000,
                        Strings.T(_zh, "番茄鐘 — 休息結束！", "Pomodoro — Break Over!"),
                        Strings.T(_zh, "休息時間已到，開始下一輪專注計時！", "Break finished. Starting the next focus round!"),
                        ToolTipIcon.Info
                    );
                }
            }

            if (st.CompletionEventSeq > _lastCompletionSeq)
            {
                _lastCompletionSeq = st.CompletionEventSeq;
                try { SystemSounds.Exclamation.Play(); } catch { }
                _trayIcon.ShowBalloonTip(
                    6000,
                    Strings.T(_zh, "StudyLock — 恭喜達標解鎖！", "StudyLock — Goal Complete!"),
                    Strings.T(_zh, "你已完成今次溫書目標，Main Account 已正式解鎖！", "You reached your study target! Your Main Account is unlocked."),
                    ToolTipIcon.Info
                );

                string mainName = string.IsNullOrWhiteSpace(_config.MainAccountName) ? "Main Account" : _config.MainAccountName;
                DialogResult res = MessageBox.Show(
                    _zh
                        ? string.Format("恭喜你！已經成功溫足 {0}，主帳戶（{1}）已正式解鎖！\r\n\r\n是否立即返回 Windows 登入畫面切換回主帳戶？", Strings.FormatDuration(st.TargetSeconds, true), mainName)
                        : string.Format("Congratulations! You completed {0} of focused study. Your Main Account ({1}) is now unlocked!\r\n\r\nReturn to the Windows sign-in screen now?", Strings.FormatDuration(st.TargetSeconds, false), mainName),
                    Strings.T(_zh, "StudyLock — 達標解鎖！", "StudyLock — Goal Unlocked!"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information
                );
                if (res == DialogResult.Yes)
                {
                    RequestSwitchUser();
                }
            }
        }

        private void UpdateTrayAndPill(LockState st)
        {
            if (!_isStudyUser)
            {
                _miStatusHeader.Text = st.IsLocked
                    ? Strings.T(_zh, "溫書鎖定進行中", "Study Lock Active")
                    : Strings.T(_zh, "主帳戶已解鎖（點擊開啟主控台）", "Unlocked (Click to Open Dashboard)");
                _trayIcon.Icon = _iconBlue;
                _trayIcon.Text = Strings.T(_zh, "StudyLock 主控台", "StudyLock Dashboard");
                return;
            }

            _miSkipBreak.Visible = st.IsLocked && st.PomodoroEnabled && st.InBreak;
            _miEmergency.Visible = st.IsLocked;
            _miSwitchMain.Visible = !st.IsLocked;

            if (!st.IsLocked)
            {
                _miStatusHeader.Text = Strings.T(_zh, "主帳戶已解鎖", "Main Account Unlocked");
                _trayIcon.Icon = _iconBlue;
                _trayIcon.Text = Strings.T(_zh, "StudyLock — 主帳戶已解鎖", "StudyLock — Unlocked");
                if (_pillForm != null && _pillForm.Visible)
                {
                    _pillForm.UpdateView(st, _config);
                }
                return;
            }

            int rem = Math.Max(0, st.TargetSeconds - (int)Math.Floor(st.AccumulatedSeconds));
            string remText = Theme.FormatHms(rem);

            if (st.PomodoroEnabled && st.InBreak)
            {
                int bRem = Math.Max(0, st.BreakMinutes * 60 - (int)Math.Floor(st.PhaseElapsedSeconds));
                _trayIcon.Icon = _iconTeal;
                _miStatusHeader.Text = _zh
                    ? string.Format("休息中 {0} ｜ 總剩 {1}", Theme.FormatMs(bRem), remText)
                    : string.Format("Break {0} | Left {1}", Theme.FormatMs(bRem), remText);
                _trayIcon.Text = TruncateTip((_zh ? "StudyLock 休息 " : "StudyLock Break ") + Theme.FormatMs(bRem) + " | " + remText);
            }
            else if (st.Status == LockStatuses.CountingMedia)
            {
                _trayIcon.Icon = _iconCyan;
                _miStatusHeader.Text = (_zh ? "影片計時中 ｜ 尚餘 " : "Media Mode | Left ") + remText;
                _trayIcon.Text = TruncateTip((_zh ? "StudyLock 影片計時 - " : "StudyLock Media - ") + remText);
            }
            else if (st.Status == LockStatuses.Counting)
            {
                _trayIcon.Icon = _iconGreen;
                _miStatusHeader.Text = (_zh ? "專注計時中 ｜ 尚餘 " : "Focusing | Left ") + remText;
                _trayIcon.Text = TruncateTip((_zh ? "StudyLock 專注中 - " : "StudyLock Focus - ") + remText);
            }
            else
            {
                _trayIcon.Icon = _iconAmber;
                _miStatusHeader.Text = (_zh ? "已暫停（閒置／鎖屏）｜ 尚餘 " : "Paused (Idle/Locked) | Left ") + remText;
                _trayIcon.Text = TruncateTip((_zh ? "StudyLock 已暫停 - " : "StudyLock Paused - ") + remText);
            }

            EnsurePillCreated();
            _pillForm.UpdateView(st, _config);
            if (!_userHidPill && !_pillForm.Visible)
            {
                _pillForm.Show();
            }
        }

        private void OpenDashboard()
        {
            if (_dashboardForm == null || _dashboardForm.IsDisposed)
            {
                _dashboardForm = new MainDashboardForm();
                _dashboardForm.Show();
            }
            else
            {
                _dashboardForm.Show();
                _dashboardForm.WindowState = FormWindowState.Normal;
                _dashboardForm.Activate();
            }
        }

        private void OpenEmergencyDialog()
        {
            if (_emergencyForm != null && !_emergencyForm.IsDisposed)
            {
                _emergencyForm.Activate();
                return;
            }
            _emergencyForm = new EmergencyUnlockForm(_config);
            _emergencyForm.Show();
        }

        private void SendSkipBreak()
        {
            IpcClient.Send(new IpcRequest { Action = IpcActions.SkipBreak }, 1500);
        }

        private void RequestSwitchUser()
        {
            IpcResponse resp = IpcClient.Send(new IpcRequest { Action = IpcActions.SwitchUser }, 2000);
            if (!resp.Ok)
            {
                Win32Interop.LockWorkStation();
            }
        }

        private void OpenStudyFolder()
        {
            if (!string.IsNullOrWhiteSpace(_config.StudyFolderPath) && Directory.Exists(_config.StudyFolderPath))
            {
                Process.Start("explorer.exe", "\"" + _config.StudyFolderPath + "\"");
            }
        }

        private static string TruncateTip(string text)
        {
            if (string.IsNullOrEmpty(text)) return "StudyLock";
            return text.Length <= 63 ? text : text.Substring(0, 63);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_pollTimer != null) _pollTimer.Dispose();
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                }
                if (_pillForm != null) _pillForm.Dispose();
                if (_iconGreen != null) _iconGreen.Dispose();
                if (_iconCyan != null) _iconCyan.Dispose();
                if (_iconTeal != null) _iconTeal.Dispose();
                if (_iconAmber != null) _iconAmber.Dispose();
                if (_iconBlue != null) _iconBlue.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
