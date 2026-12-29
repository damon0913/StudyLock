using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using StudyLock.Shared;

namespace StudyLock.UI
{
    public class NoPasteTextBox : TextBox
    {
        private const int WM_PASTE = 0x0302;

        public NoPasteTextBox()
        {
            ShortcutsEnabled = false;
            ContextMenu = new ContextMenu();
            AllowDrop = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_PASTE)
            {
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V) || keyData == (Keys.Shift | Keys.Insert))
            {
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    public class EmergencyUnlockForm : Form
    {
        private readonly bool _zh;
        private readonly string _confirmPhrase;
        private readonly int _cooldownMinutes;

        private Label _lblPhrase;
        private NoPasteTextBox _txtInput;
        private Label _lblMatchStatus;
        private Button _btnStartCooldown;

        private Panel _pnlCooldown;
        private Label _lblCountdown;
        private ProgressBar _progressBar;
        private Label _lblCooldownHint;
        private Button _btnConfirmUnlock;
        private Button _btnCancel;

        private volatile bool _coolingDown;
        private bool _unlockedSuccess;
        private int _pingBusyFlag;
        private System.Windows.Forms.Timer _pingTimer;

        public EmergencyUnlockForm(AppConfig config)
        {
            _zh = Strings.ResolveIsChinese(config != null ? config.UiLanguage : UiLanguages.Auto);
            _confirmPhrase = Strings.ResolveEmergencyPhrase(config, _zh);
            _cooldownMinutes = config != null ? Math.Max(1, config.EmergencyCooldownSeconds / 60) : 15;

            Text = Strings.T(_zh, "StudyLock — 高阻力緊急解鎖", "StudyLock — Emergency Unlock");
            Size = new Size(580, 480);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Theme.BgPrimary;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontBody;
            Icon appIcon = Theme.GetAppIcon();
            if (appIcon != null) Icon = appIcon;

            BuildUi();
            FormClosing += OnEmergencyFormClosing;
        }

        private void BuildUi()
        {
            Label lblTitle = new Label();
            lblTitle.Text = Strings.T(_zh, "緊急解鎖 Main Account（雙重冷卻驗證）", "Emergency Main Account Unlock");
            lblTitle.Font = Theme.FontTitle;
            lblTitle.ForeColor = Theme.Warning;
            lblTitle.Location = new Point(24, 18);
            lblTitle.AutoSize = true;
            Controls.Add(lblTitle);

            Label lblDesc = new Label();
            lblDesc.Text = _zh
                ? string.Format("步驟 1：請逐字手動輸入以下確認句（已停用複製貼上，由伺服器核對）。\r\n步驟 2：啟動後必須保持此視窗開啟，等待 {0} 分鐘伺服器冷卻倒數歸零先可解鎖。", _cooldownMinutes)
                : string.Format("Step 1: Type the confirmation sentence below manually (verified on server; paste disabled).\r\nStep 2: Keep this window open for the {0}-minute server-side cooldown before unlocking.", _cooldownMinutes);
            lblDesc.ForeColor = Theme.TextMuted;
            lblDesc.Location = new Point(24, 52);
            lblDesc.Size = new Size(520, 44);
            Controls.Add(lblDesc);

            Panel phraseCard = new Panel();
            phraseCard.BackColor = Theme.BgCard;
            phraseCard.Location = new Point(24, 102);
            phraseCard.Size = new Size(516, 62);
            phraseCard.Padding = new Padding(12);
            Controls.Add(phraseCard);

            _lblPhrase = new Label();
            _lblPhrase.Text = _confirmPhrase;
            _lblPhrase.Font = Theme.FontSection;
            _lblPhrase.ForeColor = Theme.TextPrimary;
            _lblPhrase.Dock = DockStyle.Fill;
            _lblPhrase.TextAlign = ContentAlignment.MiddleLeft;
            phraseCard.Controls.Add(_lblPhrase);

            _txtInput = new NoPasteTextBox();
            _txtInput.Location = new Point(24, 176);
            _txtInput.Size = new Size(516, 30);
            _txtInput.BackColor = Theme.BgInput;
            _txtInput.ForeColor = Theme.TextPrimary;
            _txtInput.BorderStyle = BorderStyle.FixedSingle;
            _txtInput.Font = Theme.FontBody;
            _txtInput.TextChanged += OnInputChanged;
            Controls.Add(_txtInput);

            _lblMatchStatus = new Label();
            _lblMatchStatus.Text = _zh
                ? string.Format("請完整輸入確認句（0 / {0} 字）", _confirmPhrase.Length)
                : string.Format("Type the exact sentence (0 / {0} chars)", _confirmPhrase.Length);
            _lblMatchStatus.ForeColor = Theme.TextMuted;
            _lblMatchStatus.Location = new Point(24, 212);
            _lblMatchStatus.AutoSize = true;
            Controls.Add(_lblMatchStatus);

            _btnStartCooldown = Theme.CreateButton(
                _zh ? string.Format("開始 {0} 分鐘冷卻倒數", _cooldownMinutes) : string.Format("Start {0}-Min Cooldown", _cooldownMinutes),
                Theme.Warning,
                Theme.BgPrimary,
                230,
                38);
            _btnStartCooldown.Location = new Point(24, 240);
            _btnStartCooldown.Enabled = false;
            _btnStartCooldown.Click += OnStartCooldownClick;
            Controls.Add(_btnStartCooldown);

            _pnlCooldown = new Panel();
            _pnlCooldown.BackColor = Theme.BgCard;
            _pnlCooldown.Location = new Point(24, 290);
            _pnlCooldown.Size = new Size(516, 130);
            Controls.Add(_pnlCooldown);

            _lblCountdown = new Label();
            _lblCountdown.Text = Strings.T(_zh, "等待啟動冷卻", "Waiting to start cooldown");
            _lblCountdown.Font = Theme.FontMonoLarge;
            _lblCountdown.ForeColor = Theme.TextMuted;
            _lblCountdown.Location = new Point(16, 12);
            _lblCountdown.AutoSize = true;
            _pnlCooldown.Controls.Add(_lblCountdown);

            _progressBar = new ProgressBar();
            _progressBar.Location = new Point(16, 48);
            _progressBar.Size = new Size(484, 14);
            _progressBar.Minimum = 0;
            _progressBar.Maximum = 1000;
            _pnlCooldown.Controls.Add(_progressBar);

            _lblCooldownHint = new Label();
            _lblCooldownHint.Text = Strings.T(_zh, "冷卻期間如關閉此視窗，進度將會歸零重置。", "Closing this window cancels and resets the cooldown timer.");
            _lblCooldownHint.ForeColor = Theme.TextMuted;
            _lblCooldownHint.Font = Theme.FontSmall;
            _lblCooldownHint.Location = new Point(16, 70);
            _lblCooldownHint.AutoSize = true;
            _pnlCooldown.Controls.Add(_lblCooldownHint);

            _btnConfirmUnlock = Theme.CreateButton(
                Strings.T(_zh, "確認立即解鎖 Main Account", "Confirm Unlock Now"),
                Theme.Danger,
                Theme.TextPrimary,
                235,
                34);
            _btnConfirmUnlock.Location = new Point(16, 90);
            _btnConfirmUnlock.Enabled = false;
            _btnConfirmUnlock.Click += OnConfirmUnlockClick;
            _pnlCooldown.Controls.Add(_btnConfirmUnlock);

            _btnCancel = Theme.CreateOutlineButton(Strings.T(_zh, "放棄返回溫書", "Cancel & Keep Studying"), 165, 34);
            _btnCancel.Location = new Point(335, 90);
            _btnCancel.Click += delegate { Close(); };
            _pnlCooldown.Controls.Add(_btnCancel);
        }

        private void OnInputChanged(object sender, EventArgs e)
        {
            string typed = _txtInput.Text.Trim();
            bool matched = string.Equals(typed, _confirmPhrase, StringComparison.Ordinal);

            if (matched)
            {
                _lblMatchStatus.Text = Strings.T(_zh, "字句完全吻合！你可以啟動冷卻倒數。", "Exact match! You can now start the cooldown.");
                _lblMatchStatus.ForeColor = Theme.Success;
                _btnStartCooldown.Enabled = !_coolingDown;
            }
            else
            {
                _lblMatchStatus.Text = _zh
                    ? string.Format("請完整輸入確認句（{0} / {1} 字）", typed.Length, _confirmPhrase.Length)
                    : string.Format("Type the exact sentence ({0} / {1} chars)", typed.Length, _confirmPhrase.Length);
                _lblMatchStatus.ForeColor = Theme.TextMuted;
                _btnStartCooldown.Enabled = false;
            }
        }

        private void OnStartCooldownClick(object sender, EventArgs e)
        {
            string typed = _txtInput.Text.Trim();
            IpcRequest req = new IpcRequest
            {
                Action = IpcActions.StartEmergency,
                ConfirmPhrase = typed
            };

            IpcResponse resp = IpcClient.Send(req, 2000);
            if (!resp.Ok)
            {
                MessageBox.Show(this, resp.Message, "StudyLock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _coolingDown = true;
            _txtInput.ReadOnly = true;
            _btnStartCooldown.Enabled = false;
            _lblCountdown.ForeColor = Theme.Warning;

            if (_pingTimer == null)
            {
                _pingTimer = new System.Windows.Forms.Timer();
                _pingTimer.Interval = 1000;
                _pingTimer.Tick += OnPingTimerTick;
            }
            _pingTimer.Start();

            UpdateFromState(resp.State);
        }

        private void OnPingTimerTick(object sender, EventArgs e)
        {
            if (!_coolingDown || IsDisposed) return;
            if (Interlocked.CompareExchange(ref _pingBusyFlag, 1, 0) != 0) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    IpcResponse resp = IpcClient.Send(new IpcRequest { Action = IpcActions.EmergencyPing }, 1200);
                    if (resp.Ok && resp.State != null && !IsDisposed && IsHandleCreated)
                    {
                        try
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                if (!IsDisposed) UpdateFromState(resp.State);
                            });
                        }
                        catch { }
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _pingBusyFlag, 0);
                }
            });
        }

        public void UpdateFromState(LockState state)
        {
            if (state == null || !_coolingDown) return;

            if (!state.IsLocked)
            {
                _coolingDown = false;
                _unlockedSuccess = true;
                StopPingTimer();
                Close();
                return;
            }

            // 若伺服器端取消或重設咗緊急冷卻（例如曾鎖屏中斷），同步重設表單避免卡死喺 15:00
            if (!state.EmergencyActive)
            {
                _coolingDown = false;
                StopPingTimer();
                _txtInput.ReadOnly = false;
                _progressBar.Value = 0;
                _lblCountdown.Text = Strings.T(_zh, "冷卻已中斷，請重新啟動", "Cooldown interrupted — please restart");
                _lblCountdown.ForeColor = Theme.Danger;
                _btnConfirmUnlock.Enabled = false;
                OnInputChanged(this, EventArgs.Empty);
                return;
            }

            int req = Math.Max(1, state.EmergencyRequiredSeconds);
            double elapsed = Math.Max(0, state.EmergencyElapsedSeconds);
            int remaining = Math.Max(0, (int)Math.Ceiling(req - elapsed));

            double ratio = Math.Max(0.0, Math.Min(1.0, elapsed / req));
            _progressBar.Value = (int)Math.Round(ratio * 1000);

            if (remaining > 0)
            {
                _lblCountdown.Text = (_zh ? "冷卻剩餘：" : "Cooldown left: ") + Theme.FormatMs(remaining);
                _lblCountdown.ForeColor = Theme.Warning;
                _btnConfirmUnlock.Enabled = false;
            }
            else
            {
                _lblCountdown.Text = Strings.T(_zh, "冷卻完成！可以解鎖", "Cooldown complete! Ready to unlock");
                _lblCountdown.ForeColor = Theme.Success;
                _btnConfirmUnlock.Enabled = true;
                _btnConfirmUnlock.BackColor = Theme.Success;
            }
        }

        private void OnConfirmUnlockClick(object sender, EventArgs e)
        {
            IpcRequest req = new IpcRequest
            {
                Action = IpcActions.CompleteEmergency,
                ConfirmPhrase = _txtInput.Text.Trim()
            };

            IpcResponse resp = IpcClient.Send(req, 2000);
            if (!resp.Ok)
            {
                MessageBox.Show(this, resp.Message, "StudyLock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _coolingDown = false;
            _unlockedSuccess = true;
            StopPingTimer();

            DialogResult switchNow = MessageBox.Show(
                this,
                Strings.T(
                    _zh,
                    "主帳戶（Main Account）已緊急解鎖！\r\n是否立即返回 Windows 登入畫面切換回 Main Account？",
                    "Your Main Account has been unlocked!\r\nReturn to the Windows sign-in screen now?"
                ),
                Strings.T(_zh, "StudyLock — 已解鎖", "StudyLock — Unlocked"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information
            );

            if (switchNow == DialogResult.Yes)
            {
                IpcClient.Send(new IpcRequest { Action = IpcActions.SwitchUser }, 2000);
            }
            Close();
        }

        private void StopPingTimer()
        {
            if (_pingTimer != null)
            {
                _pingTimer.Stop();
                _pingTimer.Dispose();
                _pingTimer = null;
            }
        }

        private void OnEmergencyFormClosing(object sender, FormClosingEventArgs e)
        {
            StopPingTimer();
            if (_coolingDown && !_unlockedSuccess)
            {
                _coolingDown = false;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    IpcClient.Send(new IpcRequest { Action = IpcActions.CancelEmergency }, 1200);
                });
            }
        }
    }
}
