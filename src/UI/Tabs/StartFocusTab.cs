using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using StudyLock.Shared;

namespace StudyLock.UI.Tabs
{
    public class StartFocusTab : UserControl
    {
        private readonly bool _zh;
        private readonly bool _isStudyAccountView;
        private AppConfig _config;
        private LockState _state;
        private bool _serviceConnected;

        private NumericUpDown _numHours;
        private NumericUpDown _numMinutes;
        private RadioButton _rbContinuous;
        private RadioButton _rbPomo25;
        private RadioButton _rbPomo50;
        private RadioButton _rbPomoCustom;
        private NumericUpDown _numCustomFocus;
        private NumericUpDown _numCustomBreak;
        private Label _lblResetPreview;
        private Label _lblPlanSummary;
        private Button _btnStartLock;
        private Button _btnOpenStudyDir;

        public event EventHandler RequestJumpToSettings;
        public event EventHandler LockStartedSuccessfully;

        public StartFocusTab(AppConfig config, LockState state, bool serviceConnected, bool isStudyAccountView, bool zh)
        {
            _config = config ?? new AppConfig();
            _state = state ?? new LockState();
            _serviceConnected = serviceConnected;
            _isStudyAccountView = isStudyAccountView;
            _zh = zh;

            BackColor = Theme.BgPrimary;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontBody;
            Dock = DockStyle.Fill;

            if (_isStudyAccountView)
            {
                BuildStudyReadOnlyView();
            }
            else
            {
                BuildMainStartView();
                BindConfig(_config, _state, _serviceConnected);
            }
        }

        private void BuildMainStartView()
        {
            Panel leftCard = new Panel();
            leftCard.BackColor = Theme.BgCard;
            leftCard.Location = new Point(24, 22);
            leftCard.Size = new Size(378, 340);
            Controls.Add(leftCard);

            Label lblLeftTitle = new Label();
            lblLeftTitle.Text = Strings.T(_zh, "1. 總溫書時長", "1. Total Study Duration");
            lblLeftTitle.Font = Theme.FontSection;
            lblLeftTitle.Location = new Point(20, 18);
            lblLeftTitle.AutoSize = true;
            leftCard.Controls.Add(lblLeftTitle);

            Label lblLeftSub = new Label();
            lblLeftSub.Text = Strings.T(_zh, "揀選快捷時長，或者自由輸入今次要專注幾耐：", "Choose a quick preset or enter a custom target:");
            lblLeftSub.Font = Theme.FontSmall;
            lblLeftSub.ForeColor = Theme.TextMuted;
            lblLeftSub.Location = new Point(20, 44);
            lblLeftSub.AutoSize = true;
            leftCard.Controls.Add(lblLeftSub);

            int[] presetHours = new int[] { 1, 2, 3, 4 };
            for (int i = 0; i < presetHours.Length; i++)
            {
                int hrs = presetHours[i];
                string presetText = _zh ? (hrs + " 小時") : (hrs + " hr" + (hrs > 1 ? "s" : ""));
                Button btnPreset = Theme.CreateOutlineButton(presetText, 78, 36);
                btnPreset.Location = new Point(20 + i * 86, 78);
                btnPreset.Click += delegate
                {
                    _numHours.Value = hrs;
                    _numMinutes.Value = 0;
                    UpdatePlanPreview();
                };
                leftCard.Controls.Add(btnPreset);
            }

            Label lblCustom = new Label();
            lblCustom.Text = Strings.T(_zh, "自訂時長（上限 16 小時）：", "Custom duration (max 16h):");
            lblCustom.ForeColor = Theme.TextMuted;
            lblCustom.Location = new Point(20, 136);
            lblCustom.AutoSize = true;
            leftCard.Controls.Add(lblCustom);

            _numHours = Theme.CreateNumeric(0, 16, 2, 20, 164, 76);
            _numHours.ValueChanged += OnDurationHoursChanged;
            leftCard.Controls.Add(_numHours);

            Label lblH = new Label();
            lblH.Text = Strings.T(_zh, "小時", "hours");
            lblH.Location = new Point(104, 168);
            lblH.AutoSize = true;
            leftCard.Controls.Add(lblH);

            _numMinutes = Theme.CreateNumeric(0, 59, 0, 162, 164, 76);
            _numMinutes.ValueChanged += delegate { UpdatePlanPreview(); };
            leftCard.Controls.Add(_numMinutes);

            Label lblM = new Label();
            lblM.Text = Strings.T(_zh, "分鐘", "mins");
            lblM.Location = new Point(246, 168);
            lblM.AutoSize = true;
            leftCard.Controls.Add(lblM);

            _lblResetPreview = new Label();
            _lblResetPreview.Font = Theme.FontSmall;
            _lblResetPreview.ForeColor = Theme.TextMuted;
            _lblResetPreview.Location = new Point(20, 216);
            _lblResetPreview.Size = new Size(338, 108);
            leftCard.Controls.Add(_lblResetPreview);

            Panel rightCard = new Panel();
            rightCard.BackColor = Theme.BgCard;
            rightCard.Location = new Point(422, 22);
            rightCard.Size = new Size(378, 340);
            Controls.Add(rightCard);

            Label lblRightTitle = new Label();
            lblRightTitle.Text = Strings.T(_zh, "2. 計時運作模式（Tomato Clock）", "2. Clock Mode (Pomodoro)");
            lblRightTitle.Font = Theme.FontSection;
            lblRightTitle.Location = new Point(20, 18);
            lblRightTitle.AutoSize = true;
            rightCard.Controls.Add(lblRightTitle);

            Label lblRightSub = new Label();
            lblRightSub.Text = Strings.T(_zh, "選擇連續計時或者番茄鐘專注／休息節奏：", "Pick continuous timing or Pomodoro focus/break rounds:");
            lblRightSub.Font = Theme.FontSmall;
            lblRightSub.ForeColor = Theme.TextMuted;
            lblRightSub.Location = new Point(20, 44);
            lblRightSub.AutoSize = true;
            rightCard.Controls.Add(lblRightSub);

            _rbContinuous = CreateModeRadio(Strings.T(_zh, "連續計時（無休息分段）", "Continuous (no break intervals)"), 20, 80);
            _rbPomo25 = CreateModeRadio(Strings.T(_zh, "經典番茄鐘 25 - 5（專注 25 分 · 休息 5 分）", "Classic Pomodoro 25 - 5 (25m focus / 5m break)"), 20, 118);
            _rbPomo50 = CreateModeRadio(Strings.T(_zh, "深度番茄鐘 50 - 10（專注 50 分 · 休息 10 分）", "Deep Pomodoro 50 - 10 (50m focus / 10m break)"), 20, 156);
            _rbPomoCustom = CreateModeRadio(Strings.T(_zh, "自訂番茄鐘：", "Custom Pomodoro:"), 20, 194);

            _rbContinuous.CheckedChanged += delegate { UpdateModeInputs(); UpdatePlanPreview(); };
            _rbPomo25.CheckedChanged += delegate { UpdateModeInputs(); UpdatePlanPreview(); };
            _rbPomo50.CheckedChanged += delegate { UpdateModeInputs(); UpdatePlanPreview(); };
            _rbPomoCustom.CheckedChanged += delegate { UpdateModeInputs(); UpdatePlanPreview(); };

            rightCard.Controls.Add(_rbContinuous);
            rightCard.Controls.Add(_rbPomo25);
            rightCard.Controls.Add(_rbPomo50);
            rightCard.Controls.Add(_rbPomoCustom);

            Label lblCf = new Label();
            lblCf.Text = Strings.T(_zh, "專注", "Focus");
            lblCf.ForeColor = Theme.TextMuted;
            lblCf.Location = new Point(40, 228);
            lblCf.AutoSize = true;
            rightCard.Controls.Add(lblCf);

            // 與後端 LockEngine 完全對齊：1..180 分鐘
            _numCustomFocus = Theme.CreateNumeric(1, 180, 25, 86, 224, 62);
            _numCustomFocus.ValueChanged += delegate { UpdatePlanPreview(); };
            rightCard.Controls.Add(_numCustomFocus);

            Label lblCfUnit = new Label();
            lblCfUnit.Text = Strings.T(_zh, "分 / 休息", "m / Break");
            lblCfUnit.ForeColor = Theme.TextMuted;
            lblCfUnit.Location = new Point(154, 228);
            lblCfUnit.AutoSize = true;
            rightCard.Controls.Add(lblCfUnit);

            _numCustomBreak = Theme.CreateNumeric(1, 60, 5, 228, 224, 62);
            _numCustomBreak.ValueChanged += delegate { UpdatePlanPreview(); };
            rightCard.Controls.Add(_numCustomBreak);

            Label lblCbUnit = new Label();
            lblCbUnit.Text = Strings.T(_zh, "分", "m");
            lblCbUnit.ForeColor = Theme.TextMuted;
            lblCbUnit.Location = new Point(296, 228);
            lblCbUnit.AutoSize = true;
            rightCard.Controls.Add(lblCbUnit);

            Label lblPomoHint = new Label();
            lblPomoHint.Text = Strings.T(
                _zh,
                "提示：休息段唔計入總專注時長、唔使郁滑鼠，方便離座歇息（亦可一鍵跳過），期間主帳戶維持鎖定。",
                "Note: Breaks do not count toward your focus goal, require no mouse input, can be skipped anytime, and keep Main Account locked."
            );
            lblPomoHint.Font = Theme.FontSmall;
            lblPomoHint.ForeColor = Theme.TextMuted;
            lblPomoHint.Location = new Point(20, 266);
            lblPomoHint.Size = new Size(338, 56);
            rightCard.Controls.Add(lblPomoHint);

            Panel actionCard = new Panel();
            actionCard.BackColor = Theme.BgCard;
            actionCard.Location = new Point(24, 380);
            actionCard.Size = new Size(776, 134);
            Controls.Add(actionCard);

            _lblPlanSummary = new Label();
            _lblPlanSummary.Font = Theme.FontBody;
            _lblPlanSummary.Location = new Point(20, 16);
            _lblPlanSummary.Size = new Size(736, 40);
            actionCard.Controls.Add(_lblPlanSummary);

            _btnStartLock = Theme.CreateButton("", Theme.Accent, Theme.TextPrimary, 355, 46);
            _btnStartLock.Font = Theme.FontSection;
            _btnStartLock.Location = new Point(20, 68);
            _btnStartLock.Click += OnStartLockClick;
            actionCard.Controls.Add(_btnStartLock);

            _btnOpenStudyDir = Theme.CreateOutlineButton("", 210, 46);
            _btnOpenStudyDir.Location = new Point(392, 68);
            _btnOpenStudyDir.Click += OnOpenStudyFolderOrSettings;
            actionCard.Controls.Add(_btnOpenStudyDir);
        }

        private void BuildStudyReadOnlyView()
        {
            Panel card = new Panel();
            card.BackColor = Theme.BgCard;
            card.Location = new Point(24, 24);
            card.Size = new Size(776, 300);
            Controls.Add(card);

            Label lbl = new Label();
            lbl.Text = _zh
                ? string.Format("你目前身處 {0} 專用溫書帳戶", _config.StudyAccountName)
                : string.Format("You are signed into the {0} focus account", _config.StudyAccountName);
            lbl.Font = Theme.FontTitle;
            lbl.ForeColor = Theme.Success;
            lbl.Location = new Point(24, 24);
            lbl.AutoSize = true;
            card.Controls.Add(lbl);

            Label desc = new Label();
            desc.Text = Strings.T(
                _zh,
                "計時器會喺右下角系統列同迷你懸浮條實時運作。如需修改設定或黑名單，請於達標解鎖後返回主帳戶操作。",
                "Your timer runs live in the system tray and floating pill. Settings and the app blocker can be edited in your Main Account once unlocked."
            );
            desc.ForeColor = Theme.TextMuted;
            desc.Location = new Point(24, 66);
            desc.Size = new Size(720, 46);
            card.Controls.Add(desc);

            int nextX = 24;
            if (!string.IsNullOrWhiteSpace(_config.StudyFolderPath) && Directory.Exists(_config.StudyFolderPath))
            {
                string leaf = Theme.GetStudyFolderDisplayName(_config.StudyFolderPath);
                Button btnFolder = Theme.CreateButton(
                    _zh ? ("打開溫書資料夾 (" + leaf + ")") : ("Open Study Folder (" + leaf + ")"),
                    Theme.Accent,
                    Theme.TextPrimary,
                    235,
                    42);
                btnFolder.Location = new Point(nextX, 134);
                btnFolder.Click += delegate { Theme.OpenFolderSafely(_config.StudyFolderPath, _zh, this); };
                card.Controls.Add(btnFolder);
                nextX += 252;
            }

            Button btnEmergency = Theme.CreateOutlineButton(Strings.T(_zh, "緊急解鎖 Main Account...", "Emergency Unlock..."), 220, 42);
            btnEmergency.Location = new Point(nextX, 134);
            btnEmergency.Click += delegate
            {
                using (EmergencyUnlockForm em = new EmergencyUnlockForm(_config))
                {
                    em.ShowDialog(this);
                }
            };
            card.Controls.Add(btnEmergency);
        }

        public void BindConfig(AppConfig config, LockState state, bool serviceConnected)
        {
            _config = config ?? new AppConfig();
            _state = state ?? new LockState();
            _serviceConnected = serviceConnected;
            if (_isStudyAccountView) return;

            int totalMin = Math.Max(1, Math.Min(16 * 60, _config.LastTargetMinutes));
            _numHours.Value = totalMin / 60;
            ClampMinutesFor16Hours();
            _numMinutes.Value = Math.Min(_numMinutes.Maximum, totalMin % 60);

            if (string.Equals(_config.LastClockMode, ClockModes.Pomodoro25_5, StringComparison.OrdinalIgnoreCase))
                _rbPomo25.Checked = true;
            else if (string.Equals(_config.LastClockMode, ClockModes.Pomodoro50_10, StringComparison.OrdinalIgnoreCase))
                _rbPomo50.Checked = true;
            else if (string.Equals(_config.LastClockMode, ClockModes.Custom, StringComparison.OrdinalIgnoreCase))
                _rbPomoCustom.Checked = true;
            else
                _rbContinuous.Checked = true;

            _numCustomFocus.Value = Math.Max(1, Math.Min(180, _config.LastCustomFocusMinutes));
            _numCustomBreak.Value = Math.Max(1, Math.Min(60, _config.LastCustomBreakMinutes));

            _btnStartLock.Text = _zh
                ? string.Format("開始溫書鎖定並切換至 {0} 帳戶", _config.StudyAccountName)
                : string.Format("Start Study Lock & Switch to {0}", _config.StudyAccountName);

            UpdateModeInputs();
            UpdateStudyFolderButtonText();
            UpdatePlanPreview();
        }

        private void OnDurationHoursChanged(object sender, EventArgs e)
        {
            ClampMinutesFor16Hours();
            UpdatePlanPreview();
        }

        private void ClampMinutesFor16Hours()
        {
            if (_numHours.Value >= 16)
            {
                _numMinutes.Value = 0;
                _numMinutes.Maximum = 0;
                _numMinutes.Enabled = false;
            }
            else
            {
                _numMinutes.Maximum = 59;
                _numMinutes.Enabled = true;
            }
        }

        public void UpdateStudyFolderButtonText()
        {
            if (_btnOpenStudyDir == null) return;
            if (!string.IsNullOrWhiteSpace(_config.StudyFolderPath) && Directory.Exists(_config.StudyFolderPath))
            {
                string leaf = Theme.GetStudyFolderDisplayName(_config.StudyFolderPath);
                _btnOpenStudyDir.Text = _zh ? ("打開 " + leaf) : ("Open " + leaf);
            }
            else
            {
                _btnOpenStudyDir.Text = Strings.T(_zh, "設定溫書資料夾...", "Set Study Folder...");
            }
        }

        private void UpdateModeInputs()
        {
            bool isCustom = _rbPomoCustom.Checked;
            _numCustomFocus.Enabled = isCustom;
            _numCustomBreak.Enabled = isCustom;
        }

        private string GetSelectedClockMode()
        {
            if (_rbPomo25.Checked) return ClockModes.Pomodoro25_5;
            if (_rbPomo50.Checked) return ClockModes.Pomodoro50_10;
            if (_rbPomoCustom.Checked) return ClockModes.Custom;
            return ClockModes.Continuous;
        }

        public void UpdatePlanPreview()
        {
            if (_isStudyAccountView) return;

            int targetSeconds = (int)_numHours.Value * 3600 + (int)_numMinutes.Value * 60;
            string mode = GetSelectedClockMode();
            int cf = (int)_numCustomFocus.Value;
            int cb = (int)_numCustomBreak.Value;

            DateTime now = DateTime.Now;
            DateTime nextReset = LockEngine.ComputeNextResetTime(now, _config.ResetHour);
            TimeSpan untilReset = nextReset - now;

            string resetDayText = nextReset.Date == now.Date
                ? Strings.T(_zh, "今日", "Today")
                : Strings.T(_zh, "明日", "Tomorrow");

            string resetMsg = _zh
                ? string.Format("自動解鎖安全上限：{0} {1:HH:mm}\r\n當日內重開機或休眠都會保留進度並維持鎖定，過咗 {1:HH:mm} 會自動解鎖返主帳戶。", resetDayText, nextReset)
                : string.Format("Daily auto-unlock safety cutoff: {0} {1:HH:mm}\r\nProgress survives reboots & sleep today, then resets automatically after {1:HH:mm}.", resetDayText, nextReset);

            if (targetSeconds > untilReset.TotalSeconds && targetSeconds > 0)
            {
                resetMsg += _zh
                    ? string.Format("\r\n注意：距離 {0} {1:HH:mm} 只剩 {2}，屆時會自動解鎖。", resetDayText, nextReset, Strings.FormatDuration((int)untilReset.TotalSeconds, true))
                    : string.Format("\r\nNote: Only {2} left until {0} {1:HH:mm} auto-reset.", resetDayText, nextReset, Strings.FormatDuration((int)untilReset.TotalSeconds, false));
                _lblResetPreview.ForeColor = Theme.Warning;
            }
            else
            {
                _lblResetPreview.ForeColor = Theme.TextMuted;
            }
            _lblResetPreview.Text = resetMsg;

            string modeLabel = Strings.FormatClockMode(mode, cf, cb, _zh);
            string mediaLabel;
            if (_config.MediaDetectionEnabled)
            {
                mediaLabel = _zh
                    ? string.Format("YouTube 音訊偵測（{0}）", _config.MediaIdleTimeoutSeconds > 0 ? (_config.MediaIdleTimeoutSeconds / 60) + "分覆核" : "無上限")
                    : string.Format("Audio Detection ({0})", _config.MediaIdleTimeoutSeconds > 0 ? (_config.MediaIdleTimeoutSeconds / 60) + "m check" : "unlimited");
            }
            else
            {
                mediaLabel = Strings.T(_zh, "純鍵鼠防掛機", "Input-only Anti-AFK");
            }

            _lblPlanSummary.Text = _zh
                ? string.Format("今次目標：{0}　｜　模式：{1}　｜　防掛機：{2} 分鐘　｜　{3}", Strings.FormatDuration(targetSeconds, true), modeLabel, _config.IdleTimeoutSeconds / 60, mediaLabel)
                : string.Format("Target: {0}  |  Mode: {1}  |  Idle: {2}m  |  {3}", Strings.FormatDuration(targetSeconds, false), modeLabel, _config.IdleTimeoutSeconds / 60, mediaLabel);

            _btnStartLock.Enabled = _serviceConnected && targetSeconds >= 60 && targetSeconds <= 16 * 3600 && !_state.IsLocked;
        }

        private void OnStartLockClick(object sender, EventArgs e)
        {
            int targetSeconds = (int)_numHours.Value * 3600 + (int)_numMinutes.Value * 60;
            if (targetSeconds < 60 || targetSeconds > 16 * 3600)
            {
                MessageBox.Show(this, Strings.T(_zh, "請設定 1 分鐘至 16 小時之間嘅溫書時長。", "Please choose between 1 minute and 16 hours."), "StudyLock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string mode = GetSelectedClockMode();
            int cf = (int)_numCustomFocus.Value;
            int cb = (int)_numCustomBreak.Value;
            string modeLabel = Strings.FormatClockMode(mode, cf, cb, _zh);

            string confirmMsg = _zh
                ? string.Format(
                    "確認開始溫書鎖定？\r\n\r\n• 目標專注時長：{0}\r\n• 計時運作模式：{1}\r\n• 主帳戶處理方式：切換使用者（保留目前所有開啟嘅視窗）\r\n\r\n按下「是」後會即時返回 Windows 登入畫面，請點選「{2}」帳戶開始溫書！",
                    Strings.FormatDuration(targetSeconds, true), modeLabel, _config.StudyAccountName)
                : string.Format(
                    "Start your StudyLock session now?\r\n\r\n• Target focus time: {0}\r\n• Clock mode: {1}\r\n• Main Account handling: Switch User (keeps all open windows safely intact)\r\n\r\nClick Yes to return to the Windows sign-in screen, then sign into \"{2}\" to begin!",
                    Strings.FormatDuration(targetSeconds, false), modeLabel, _config.StudyAccountName);

            DialogResult confirm = MessageBox.Show(
                this,
                confirmMsg,
                Strings.T(_zh, "StudyLock — 確認啟動", "StudyLock — Confirm Start"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );

            if (confirm != DialogResult.Yes) return;

            IpcRequest req = new IpcRequest();
            req.Action = IpcActions.StartLock;
            req.TargetSeconds = targetSeconds;
            req.ClockMode = mode;
            req.CustomFocusMinutes = cf;
            req.CustomBreakMinutes = cb;

            IpcResponse resp = IpcClient.Send(req, 3000);
            if (!resp.Ok)
            {
                MessageBox.Show(this, resp.Message, Strings.T(_zh, "StudyLock — 啟動失敗", "StudyLock — Failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (LockStartedSuccessfully != null)
            {
                LockStartedSuccessfully(this, EventArgs.Empty);
            }
        }

        private void OnOpenStudyFolderOrSettings(object sender, EventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(_config.StudyFolderPath) && Directory.Exists(_config.StudyFolderPath))
            {
                Theme.OpenFolderSafely(_config.StudyFolderPath, _zh, this);
            }
            else if (RequestJumpToSettings != null)
            {
                RequestJumpToSettings(this, EventArgs.Empty);
            }
        }

        private static RadioButton CreateModeRadio(string text, int x, int y)
        {
            RadioButton rb = new RadioButton();
            rb.Text = text;
            rb.Location = new Point(x, y);
            rb.AutoSize = true;
            rb.ForeColor = Theme.TextPrimary;
            return rb;
        }
    }
}
