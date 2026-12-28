using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.ServiceProcess;
using System.Windows.Forms;
using StudyLock.Shared;

namespace StudyLock.UI
{
    public class MainDashboardForm : Form
    {
        private AppConfig _config = new AppConfig();
        private LockState _state = new LockState();
        private List<StudyHistoryEntry> _history = new List<StudyHistoryEntry>();
        private bool _serviceConnected;
        private bool _isStudyAccountView;
        private bool _zh;
        private int _activeTabIndex;

        // 頂部導覽列
        private Button _navStart;
        private Button _navBlacklist;
        private Button _navSettings;
        private Button _navHistory;
        private Label _lblServiceBadge;

        // 四個分頁 Panel
        private Panel _tabStart;
        private Panel _tabBlacklist;
        private Panel _tabSettings;
        private Panel _tabHistory;

        // 分頁 1：開始溫書鎖定（雙欄：時長 + 番茄鐘模式）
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

        // 分頁 2：黑名單
        private CheckBox _chkBlacklistEnabled;
        private CheckBox _chkBlacklistOnlyLocked;
        private ListBox _lstBlacklist;
        private TextBox _txtNewProcess;

        // 分頁 3：系統設定
        private ComboBox _cmbLanguage;
        private NumericUpDown _numIdleMinutes;
        private CheckBox _chkMediaEnabled;
        private NumericUpDown _numMediaMinutes;
        private NumericUpDown _numEmergencyMinutes;
        private NumericUpDown _numResetHour;
        private TextBox _txtStudyFolder;
        private Label _lblHealthInfo;

        // 分頁 4：歷史紀錄
        private ListView _lvHistory;

        public MainDashboardForm()
        {
            Size = new Size(840, 640);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            BackColor = Theme.BgPrimary;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontBody;
            Icon appIcon = Theme.GetAppIcon();
            if (appIcon != null) Icon = appIcon;

            FetchFromServiceOnly();
            RebuildAllControls();
            SwitchTab(0);
        }

        private void FetchFromServiceOnly()
        {
            IpcResponse resp = IpcClient.Send(new IpcRequest { Action = IpcActions.GetStatus, IncludeHistory = true }, 1500);
            _serviceConnected = resp.Ok;

            if (resp.Ok)
            {
                _config = resp.Config ?? new AppConfig();
                _config.Normalize();
                _state = resp.State ?? new LockState();
                _history = resp.History ?? new List<StudyHistoryEntry>();
            }

            _zh = Strings.ResolveIsChinese(_config.UiLanguage);
            string currentUser = Environment.UserName ?? "";
            _isStudyAccountView = string.Equals(currentUser, _config.StudyAccountName, StringComparison.OrdinalIgnoreCase);
        }

        private void RebuildAllControls()
        {
            SuspendLayout();
            Controls.Clear();

            Text = _isStudyAccountView
                ? Strings.T(_zh, "StudyLock — Study 帳戶狀態", "StudyLock — Study Account Status")
                : Strings.T(_zh, "StudyLock — 溫書鎖定主控台", "StudyLock — Focus Lock Dashboard");

            BuildChrome();
            BuildStartTab();
            BuildBlacklistTab();
            BuildSettingsTab();
            BuildHistoryTab();

            UpdateServiceBadge();
            PopulateUiFromConfig();
            PopulateHistoryList();
            UpdateHealthSummary();

            ResumeLayout(true);
            SwitchTab(_activeTabIndex);
        }

        private void UpdateServiceBadge()
        {
            if (_serviceConnected)
            {
                _lblServiceBadge.Text = Strings.T(_zh, "SYSTEM 服務運行中", "SYSTEM Service Running");
                _lblServiceBadge.ForeColor = Theme.Success;
            }
            else
            {
                _lblServiceBadge.Text = Strings.T(_zh, "服務未啟動（請先執行安裝腳本）", "Service Offline (Run Installer)");
                _lblServiceBadge.ForeColor = Theme.Danger;
            }
        }

        private void BuildChrome()
        {
            Panel topBar = new Panel();
            topBar.BackColor = Theme.BgInput;
            topBar.Dock = DockStyle.Top;
            topBar.Height = 64;
            Controls.Add(topBar);

            Label lblBrand = new Label();
            lblBrand.Text = "StudyLock";
            lblBrand.Font = new Font("Microsoft JhengHei UI", 14.5f, FontStyle.Bold);
            lblBrand.ForeColor = Theme.TextPrimary;
            lblBrand.Location = new Point(22, 17);
            lblBrand.AutoSize = true;
            topBar.Controls.Add(lblBrand);

            _navStart = CreateNavButton(Strings.T(_zh, "開始溫書", "Start Focus"), 155, 96);
            _navStart.Click += delegate { SwitchTab(0); };
            topBar.Controls.Add(_navStart);

            _navBlacklist = CreateNavButton(Strings.T(_zh, "娛樂黑名單", "App Blocker"), 259, 102);
            _navBlacklist.Click += delegate { SwitchTab(1); };
            topBar.Controls.Add(_navBlacklist);

            _navSettings = CreateNavButton(Strings.T(_zh, "系統設定", "Settings"), 369, 92);
            _navSettings.Click += delegate { SwitchTab(2); };
            topBar.Controls.Add(_navSettings);

            _navHistory = CreateNavButton(Strings.T(_zh, "溫書紀錄", "History"), 469, 92);
            _navHistory.Click += delegate
            {
                FetchFromServiceOnly();
                UpdateServiceBadge();
                PopulateHistoryList();
                SwitchTab(3);
            };
            topBar.Controls.Add(_navHistory);

            _lblServiceBadge = new Label();
            _lblServiceBadge.Font = Theme.FontSmall;
            _lblServiceBadge.ForeColor = Theme.TextMuted;
            _lblServiceBadge.TextAlign = ContentAlignment.MiddleRight;
            _lblServiceBadge.Location = new Point(575, 22);
            _lblServiceBadge.Size = new Size(235, 22);
            topBar.Controls.Add(_lblServiceBadge);

            if (_isStudyAccountView)
            {
                _navBlacklist.Visible = false;
                _navSettings.Visible = false;
            }
        }

        private Button CreateNavButton(string text, int x, int w)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, 15);
            b.Size = new Size(w, 34);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Theme.BgInput;
            b.ForeColor = Theme.TextMuted;
            b.Font = Theme.FontBody;
            b.Cursor = Cursors.Hand;
            return b;
        }

        private Panel CreateTabPanel()
        {
            Panel p = new Panel();
            p.Location = new Point(0, 64);
            p.Size = new Size(824, 538);
            p.BackColor = Theme.BgPrimary;
            p.Visible = false;
            Controls.Add(p);
            return p;
        }

        private void SwitchTab(int index)
        {
            _activeTabIndex = index;
            _tabStart.Visible = (index == 0);
            _tabBlacklist.Visible = (index == 1);
            _tabSettings.Visible = (index == 2);
            _tabHistory.Visible = (index == 3);

            HighlightNav(_navStart, index == 0);
            HighlightNav(_navBlacklist, index == 1);
            HighlightNav(_navSettings, index == 2);
            HighlightNav(_navHistory, index == 3);
        }

        private static void HighlightNav(Button btn, bool active)
        {
            btn.BackColor = active ? Theme.Accent : Theme.BgInput;
            btn.ForeColor = active ? Theme.TextPrimary : Theme.TextMuted;
        }

        private void BuildStartTab()
        {
            _tabStart = CreateTabPanel();

            if (_isStudyAccountView)
            {
                BuildStudyReadOnlyView(_tabStart);
                return;
            }

            // 左欄：總溫書時長
            Panel leftCard = new Panel();
            leftCard.BackColor = Theme.BgCard;
            leftCard.Location = new Point(24, 22);
            leftCard.Size = new Size(378, 340);
            _tabStart.Controls.Add(leftCard);

            Label lblLeftTitle = new Label();
            lblLeftTitle.Text = Strings.T(_zh, "1. 總溫書時長", "1. Total Study Duration");
            lblLeftTitle.Font = Theme.FontSection;
            lblLeftTitle.ForeColor = Theme.TextPrimary;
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
            lblCustom.Text = Strings.T(_zh, "自訂時長：", "Custom duration:");
            lblCustom.ForeColor = Theme.TextMuted;
            lblCustom.Location = new Point(20, 136);
            lblCustom.AutoSize = true;
            leftCard.Controls.Add(lblCustom);

            _numHours = CreateNumeric(0, 16, 2, 20, 164, 76);
            _numHours.ValueChanged += delegate { UpdatePlanPreview(); };
            leftCard.Controls.Add(_numHours);

            Label lblH = new Label();
            lblH.Text = Strings.T(_zh, "小時", "hours");
            lblH.Location = new Point(104, 168);
            lblH.AutoSize = true;
            leftCard.Controls.Add(lblH);

            _numMinutes = CreateNumeric(0, 59, 0, 162, 164, 76);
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

            // 右欄：計時運作模式（番茄鐘 Column）
            Panel rightCard = new Panel();
            rightCard.BackColor = Theme.BgCard;
            rightCard.Location = new Point(422, 22);
            rightCard.Size = new Size(378, 340);
            _tabStart.Controls.Add(rightCard);

            Label lblRightTitle = new Label();
            lblRightTitle.Text = Strings.T(_zh, "2. 計時運作模式（Tomato Clock）", "2. Clock Mode (Pomodoro)");
            lblRightTitle.Font = Theme.FontSection;
            lblRightTitle.ForeColor = Theme.TextPrimary;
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

            _numCustomFocus = CreateNumeric(5, 180, 25, 86, 224, 62);
            _numCustomFocus.ValueChanged += delegate { UpdatePlanPreview(); };
            rightCard.Controls.Add(_numCustomFocus);

            Label lblCfUnit = new Label();
            lblCfUnit.Text = Strings.T(_zh, "分 / 休息", "m / Break");
            lblCfUnit.ForeColor = Theme.TextMuted;
            lblCfUnit.Location = new Point(154, 228);
            lblCfUnit.AutoSize = true;
            rightCard.Controls.Add(lblCfUnit);

            _numCustomBreak = CreateNumeric(1, 60, 5, 228, 224, 62);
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

            // 底部啟動區
            Panel actionCard = new Panel();
            actionCard.BackColor = Theme.BgCard;
            actionCard.Location = new Point(24, 380);
            actionCard.Size = new Size(776, 134);
            _tabStart.Controls.Add(actionCard);

            _lblPlanSummary = new Label();
            _lblPlanSummary.Font = Theme.FontBody;
            _lblPlanSummary.ForeColor = Theme.TextPrimary;
            _lblPlanSummary.Location = new Point(20, 16);
            _lblPlanSummary.Size = new Size(736, 40);
            actionCard.Controls.Add(_lblPlanSummary);

            _btnStartLock = Theme.CreateButton(
                _zh
                    ? string.Format("開始溫書鎖定並切換至 {0} 帳戶", _config.StudyAccountName)
                    : string.Format("Start Study Lock & Switch to {0}", _config.StudyAccountName),
                Theme.Accent,
                Theme.TextPrimary,
                355,
                46);
            _btnStartLock.Font = Theme.FontSection;
            _btnStartLock.Location = new Point(20, 68);
            _btnStartLock.Click += OnStartLockClick;
            actionCard.Controls.Add(_btnStartLock);

            _btnOpenStudyDir = Theme.CreateOutlineButton("", 210, 46);
            _btnOpenStudyDir.Location = new Point(392, 68);
            _btnOpenStudyDir.Click += OnOpenStudyFolderOrSettings;
            actionCard.Controls.Add(_btnOpenStudyDir);
            UpdateStudyFolderButtonText();
        }

        private void UpdateStudyFolderButtonText()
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

        private void BuildStudyReadOnlyView(Panel parent)
        {
            Panel card = new Panel();
            card.BackColor = Theme.BgCard;
            card.Location = new Point(24, 24);
            card.Size = new Size(776, 300);
            parent.Controls.Add(card);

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
                    230,
                    42);
                btnFolder.Location = new Point(nextX, 134);
                btnFolder.Click += delegate { OpenStudyFolder(); };
                card.Controls.Add(btnFolder);
                nextX += 248;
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

        private void BuildBlacklistTab()
        {
            _tabBlacklist = CreateTabPanel();

            Panel card = new Panel();
            card.BackColor = Theme.BgCard;
            card.Location = new Point(24, 22);
            card.Size = new Size(776, 492);
            _tabBlacklist.Controls.Add(card);

            Label lblTitle = new Label();
            lblTitle.Text = Strings.T(
                _zh,
                "Study 帳戶娛樂程式黑名單（僅對 Study 帳戶生效，絕不影響 Main Account）",
                "Distraction App Blocker (Only applies to the Study account, never Main Account)"
            );
            lblTitle.Font = Theme.FontSection;
            lblTitle.Location = new Point(20, 18);
            lblTitle.AutoSize = true;
            card.Controls.Add(lblTitle);

            _chkBlacklistEnabled = new CheckBox();
            _chkBlacklistEnabled.Text = Strings.T(_zh, "啟用娛樂 App 自動攔截關閉", "Enable auto-closing blacklisted apps");
            _chkBlacklistEnabled.Location = new Point(20, 52);
            _chkBlacklistEnabled.AutoSize = true;
            card.Controls.Add(_chkBlacklistEnabled);

            _chkBlacklistOnlyLocked = new CheckBox();
            _chkBlacklistOnlyLocked.Text = Strings.T(_zh, "只在溫書鎖定期間攔截（取消則於 Study 帳戶永遠封鎖）", "Only block while locked (unchecked = always block in Study)");
            _chkBlacklistOnlyLocked.Location = new Point(300, 52);
            _chkBlacklistOnlyLocked.AutoSize = true;
            card.Controls.Add(_chkBlacklistOnlyLocked);

            _lstBlacklist = new ListBox();
            _lstBlacklist.Location = new Point(20, 88);
            _lstBlacklist.Size = new Size(470, 305);
            _lstBlacklist.BackColor = Theme.BgInput;
            _lstBlacklist.ForeColor = Theme.TextPrimary;
            _lstBlacklist.BorderStyle = BorderStyle.FixedSingle;
            _lstBlacklist.Font = new Font("Consolas", 10.5f);
            card.Controls.Add(_lstBlacklist);

            Label lblAdd = new Label();
            lblAdd.Text = Strings.T(_zh, "輸入程式名稱（如 discord 或 steam）：", "Process name (e.g. discord or steam):");
            lblAdd.ForeColor = Theme.TextMuted;
            lblAdd.Font = Theme.FontSmall;
            lblAdd.Location = new Point(510, 88);
            lblAdd.AutoSize = true;
            card.Controls.Add(lblAdd);

            _txtNewProcess = new TextBox();
            _txtNewProcess.Location = new Point(510, 112);
            _txtNewProcess.Size = new Size(242, 28);
            _txtNewProcess.BackColor = Theme.BgInput;
            _txtNewProcess.ForeColor = Theme.TextPrimary;
            _txtNewProcess.BorderStyle = BorderStyle.FixedSingle;
            card.Controls.Add(_txtNewProcess);

            Button btnAdd = Theme.CreateButton(Strings.T(_zh, "加入黑名單", "Add to Blocklist"), Theme.Accent, Theme.TextPrimary, 242, 34);
            btnAdd.Location = new Point(510, 148);
            btnAdd.Click += OnAddBlacklistClick;
            card.Controls.Add(btnAdd);

            Button btnBrowse = Theme.CreateOutlineButton(Strings.T(_zh, "瀏覽並選擇 .exe 執行檔...", "Browse for .exe..."), 242, 34);
            btnBrowse.Location = new Point(510, 192);
            btnBrowse.Click += OnBrowseExeClick;
            card.Controls.Add(btnBrowse);

            Button btnRunning = Theme.CreateOutlineButton(Strings.T(_zh, "從目前執行中程式揀選...", "Pick Running App..."), 242, 34);
            btnRunning.Location = new Point(510, 236);
            btnRunning.Click += OnPickRunningProcessClick;
            card.Controls.Add(btnRunning);

            Button btnRemove = Theme.CreateButton(Strings.T(_zh, "移除選取項目", "Remove Selected"), Theme.Danger, Theme.TextPrimary, 242, 34);
            btnRemove.Location = new Point(510, 290);
            btnRemove.Click += delegate
            {
                if (_lstBlacklist.SelectedIndex >= 0)
                {
                    _lstBlacklist.Items.RemoveAt(_lstBlacklist.SelectedIndex);
                }
            };
            card.Controls.Add(btnRemove);

            Button btnSaveBlacklist = Theme.CreateButton(Strings.T(_zh, "儲存黑名單設定", "Save Blocklist"), Theme.Success, Theme.BgPrimary, 200, 40);
            btnSaveBlacklist.Font = Theme.FontSection;
            btnSaveBlacklist.Location = new Point(20, 426);
            btnSaveBlacklist.Click += delegate { SaveSettingsToService(); };
            card.Controls.Add(btnSaveBlacklist);
        }

        private void BuildSettingsTab()
        {
            _tabSettings = CreateTabPanel();

            Panel card = new Panel();
            card.BackColor = Theme.BgCard;
            card.Location = new Point(24, 22);
            card.Size = new Size(776, 492);
            _tabSettings.Controls.Add(card);

            Label lblTitle = new Label();
            lblTitle.Text = Strings.T(_zh, "語言、防掛機、教學影片偵測與安全規則", "Language, Anti-AFK, Media Detection & Safety Rules");
            lblTitle.Font = Theme.FontSection;
            lblTitle.Location = new Point(20, 18);
            lblTitle.AutoSize = true;
            card.Controls.Add(lblTitle);

            Label lblLang = new Label();
            lblLang.Text = Strings.T(_zh, "介面語言（UI Language）：", "UI Language:");
            lblLang.Location = new Point(20, 58);
            lblLang.AutoSize = true;
            card.Controls.Add(lblLang);

            _cmbLanguage = new ComboBox();
            _cmbLanguage.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbLanguage.Location = new Point(450, 54);
            _cmbLanguage.Size = new Size(190, 28);
            _cmbLanguage.BackColor = Theme.BgInput;
            _cmbLanguage.ForeColor = Theme.TextPrimary;
            _cmbLanguage.Items.Add("Auto (System / 自動偵測)");
            _cmbLanguage.Items.Add("繁體中文 (zh-TW)");
            _cmbLanguage.Items.Add("English (en)");
            card.Controls.Add(_cmbLanguage);

            AddSettingRow(card, Strings.T(_zh, "一般防掛機閒置暫停（分鐘，建議 3–5）：", "Strict Anti-AFK idle timeout (minutes, rec. 3-5):"), 96, out _numIdleMinutes, 1, 60, 4);

            _chkMediaEnabled = new CheckBox();
            _chkMediaEnabled.Text = Strings.T(
                _zh,
                "啟用 YouTube／教學影片自動偵測（播聲或全螢幕播片時自動切換為影片計時）",
                "Auto-detect lecture videos (YouTube audio / fullscreen media keeps timer running)"
            );
            _chkMediaEnabled.Location = new Point(20, 138);
            _chkMediaEnabled.AutoSize = true;
            card.Controls.Add(_chkMediaEnabled);

            AddSettingRow(card, Strings.T(_zh, "播片連續無操作覆核上限（分鐘，0 = 不設上限）：", "Media playback presence check (minutes, 0 = unlimited):"), 174, out _numMediaMinutes, 0, 240, 30);
            AddSettingRow(card, Strings.T(_zh, "高阻力緊急解鎖冷卻時間（分鐘，建議 10–15）：", "Emergency unlock cooldown (minutes, rec. 10-15):"), 214, out _numEmergencyMinutes, 1, 60, 15);
            AddSettingRow(card, Strings.T(_zh, "每日自動解鎖重置時間（24小時制，預設 4 = 04:00）：", "Daily auto-unlock reset hour (0-23, default 4 = 04:00):"), 254, out _numResetHour, 0, 23, 4);

            Label lblDir = new Label();
            lblDir.Text = Strings.T(_zh, "Study 常用溫書資料夾（選填，留空則不建捷徑）：", "Shared Study Folder shortcut (optional):");
            lblDir.Location = new Point(20, 298);
            lblDir.AutoSize = true;
            card.Controls.Add(lblDir);

            _txtStudyFolder = new TextBox();
            _txtStudyFolder.Location = new Point(350, 294);
            _txtStudyFolder.Size = new Size(310, 28);
            _txtStudyFolder.BackColor = Theme.BgInput;
            _txtStudyFolder.ForeColor = Theme.TextPrimary;
            _txtStudyFolder.BorderStyle = BorderStyle.FixedSingle;
            card.Controls.Add(_txtStudyFolder);

            Button btnBrowseFolder = Theme.CreateOutlineButton(Strings.T(_zh, "瀏覽...", "Browse..."), 84, 28);
            btnBrowseFolder.Location = new Point(668, 294);
            btnBrowseFolder.Click += delegate
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    if (!string.IsNullOrWhiteSpace(_txtStudyFolder.Text) && Directory.Exists(_txtStudyFolder.Text))
                    {
                        fbd.SelectedPath = _txtStudyFolder.Text;
                    }
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                    {
                        _txtStudyFolder.Text = fbd.SelectedPath;
                    }
                }
            };
            card.Controls.Add(btnBrowseFolder);

            _lblHealthInfo = new Label();
            _lblHealthInfo.Location = new Point(20, 344);
            _lblHealthInfo.Size = new Size(732, 64);
            _lblHealthInfo.ForeColor = Theme.TextMuted;
            _lblHealthInfo.Font = Theme.FontSmall;
            card.Controls.Add(_lblHealthInfo);

            Button btnSave = Theme.CreateButton(Strings.T(_zh, "儲存所有系統設定", "Save All Settings"), Theme.Success, Theme.BgPrimary, 200, 40);
            btnSave.Font = Theme.FontSection;
            btnSave.Location = new Point(20, 426);
            btnSave.Click += delegate { SaveSettingsToService(); };
            card.Controls.Add(btnSave);
        }

        private void AddSettingRow(Panel parent, string label, int y, out NumericUpDown num, int min, int max, int defVal)
        {
            Label lbl = new Label();
            lbl.Text = label;
            lbl.Location = new Point(20, y + 4);
            lbl.AutoSize = true;
            parent.Controls.Add(lbl);

            num = CreateNumeric(min, max, defVal, 450, y, 86);
            parent.Controls.Add(num);
        }

        private void BuildHistoryTab()
        {
            _tabHistory = CreateTabPanel();

            Panel card = new Panel();
            card.BackColor = Theme.BgCard;
            card.Location = new Point(24, 22);
            card.Size = new Size(776, 492);
            _tabHistory.Controls.Add(card);

            Label lblTitle = new Label();
            lblTitle.Text = Strings.T(_zh, "過往溫書鎖定紀錄", "Study Session History");
            lblTitle.Font = Theme.FontSection;
            lblTitle.Location = new Point(20, 18);
            lblTitle.AutoSize = true;
            card.Controls.Add(lblTitle);

            _lvHistory = new ListView();
            _lvHistory.Location = new Point(20, 54);
            _lvHistory.Size = new Size(736, 412);
            _lvHistory.View = View.Details;
            _lvHistory.FullRowSelect = true;
            _lvHistory.GridLines = false;
            _lvHistory.BackColor = Theme.BgInput;
            _lvHistory.ForeColor = Theme.TextPrimary;
            _lvHistory.BorderStyle = BorderStyle.FixedSingle;

            _lvHistory.Columns.Add(Strings.T(_zh, "開始時間", "Started"), 148);
            _lvHistory.Columns.Add(Strings.T(_zh, "目標時長", "Target"), 102);
            _lvHistory.Columns.Add(Strings.T(_zh, "實際專注", "Focused"), 102);
            _lvHistory.Columns.Add(Strings.T(_zh, "運作模式", "Mode"), 136);
            _lvHistory.Columns.Add(Strings.T(_zh, "番茄數", "Rounds"), 70);
            _lvHistory.Columns.Add(Strings.T(_zh, "結果", "Outcome"), 154);
            card.Controls.Add(_lvHistory);
        }

        private RadioButton CreateModeRadio(string text, int x, int y)
        {
            RadioButton rb = new RadioButton();
            rb.Text = text;
            rb.Location = new Point(x, y);
            rb.AutoSize = true;
            rb.ForeColor = Theme.TextPrimary;
            return rb;
        }

        private NumericUpDown CreateNumeric(int min, int max, int value, int x, int y, int width)
        {
            NumericUpDown num = new NumericUpDown();
            num.Minimum = min;
            num.Maximum = max;
            num.Value = value;
            num.Location = new Point(x, y);
            num.Size = new Size(width, 28);
            num.BackColor = Theme.BgInput;
            num.ForeColor = Theme.TextPrimary;
            num.BorderStyle = BorderStyle.FixedSingle;
            return num;
        }

        private void PopulateUiFromConfig()
        {
            if (!_isStudyAccountView)
            {
                int totalMin = Math.Max(1, _config.LastTargetMinutes);
                _numHours.Value = Math.Min(16, totalMin / 60);
                _numMinutes.Value = totalMin % 60;

                if (string.Equals(_config.LastClockMode, ClockModes.Pomodoro25_5, StringComparison.OrdinalIgnoreCase))
                    _rbPomo25.Checked = true;
                else if (string.Equals(_config.LastClockMode, ClockModes.Pomodoro50_10, StringComparison.OrdinalIgnoreCase))
                    _rbPomo50.Checked = true;
                else if (string.Equals(_config.LastClockMode, ClockModes.Custom, StringComparison.OrdinalIgnoreCase))
                    _rbPomoCustom.Checked = true;
                else
                    _rbContinuous.Checked = true;

                _numCustomFocus.Value = Math.Max(5, Math.Min(180, _config.LastCustomFocusMinutes));
                _numCustomBreak.Value = Math.Max(1, Math.Min(60, _config.LastCustomBreakMinutes));
                UpdateModeInputs();
                UpdateStudyFolderButtonText();
                UpdatePlanPreview();
            }

            _chkBlacklistEnabled.Checked = _config.BlacklistEnabled;
            _chkBlacklistOnlyLocked.Checked = _config.BlacklistOnlyWhenLocked;
            _lstBlacklist.Items.Clear();
            for (int i = 0; i < _config.BlacklistedProcesses.Count; i++)
            {
                _lstBlacklist.Items.Add(_config.BlacklistedProcesses[i]);
            }

            if (string.Equals(_config.UiLanguage, UiLanguages.ZhTw, StringComparison.OrdinalIgnoreCase))
                _cmbLanguage.SelectedIndex = 1;
            else if (string.Equals(_config.UiLanguage, UiLanguages.En, StringComparison.OrdinalIgnoreCase))
                _cmbLanguage.SelectedIndex = 2;
            else
                _cmbLanguage.SelectedIndex = 0;

            _numIdleMinutes.Value = Math.Max(1, Math.Min(60, _config.IdleTimeoutSeconds / 60));
            _chkMediaEnabled.Checked = _config.MediaDetectionEnabled;
            _numMediaMinutes.Value = Math.Max(0, Math.Min(240, _config.MediaIdleTimeoutSeconds / 60));
            _numEmergencyMinutes.Value = Math.Max(1, Math.Min(60, _config.EmergencyCooldownSeconds / 60));
            _numResetHour.Value = Math.Max(0, Math.Min(23, _config.ResetHour));
            _txtStudyFolder.Text = _config.StudyFolderPath;
        }

        private void PopulateHistoryList()
        {
            _lvHistory.Items.Clear();
            for (int i = 0; i < _history.Count; i++)
            {
                StudyHistoryEntry h = _history[i];
                DateTime started;
                string startText = IsoTime.TryParse(h.StartedAtIso, out started)
                    ? started.ToString("yyyy-MM-dd HH:mm")
                    : h.StartedAtIso;

                ListViewItem item = new ListViewItem(startText);
                item.SubItems.Add(Strings.FormatDuration(h.TargetSeconds, _zh));
                item.SubItems.Add(Strings.FormatDuration(h.AccumulatedSeconds, _zh));
                item.SubItems.Add(Strings.FormatClockMode(h.ClockMode, 0, 0, _zh));
                item.SubItems.Add(h.CompletedPomodoros.ToString());
                item.SubItems.Add(Strings.FormatEndReason(h.EndReason, _zh));
                _lvHistory.Items.Add(item);
            }
        }

        private void UpdateHealthSummary()
        {
            string svcStatus = Strings.T(_zh, "未安裝", "Not Installed");
            try
            {
                using (ServiceController sc = new ServiceController(StudyPaths.ServiceName))
                {
                    svcStatus = sc.Status.ToString();
                }
            }
            catch { }

            string mainDisplay = string.IsNullOrWhiteSpace(_config.MainAccountName) ? Environment.UserName : _config.MainAccountName;
            _lblHealthInfo.Text = _zh
                ? string.Format(
                    "系統健康狀態：\r\n• Windows 服務 ({0})：{1}　｜　IPC 連線：{2}\r\n• 主帳戶：{3}　｜　溫書帳戶：{4}　｜　受保護狀態目錄：{5}",
                    StudyPaths.ServiceName, svcStatus, _serviceConnected ? "正常" : "未連線", mainDisplay, _config.StudyAccountName, StudyPaths.DataDir)
                : string.Format(
                    "System Health:\r\n• Windows Service ({0}): {1}  |  IPC: {2}\r\n• Main Account: {3}  |  Study Account: {4}  |  Protected State: {5}",
                    StudyPaths.ServiceName, svcStatus, _serviceConnected ? "Connected" : "Offline", mainDisplay, _config.StudyAccountName, StudyPaths.DataDir);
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

        private void UpdatePlanPreview()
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
                    ? string.Format("YouTube 播片偵測（{0}）", _config.MediaIdleTimeoutSeconds > 0 ? (_config.MediaIdleTimeoutSeconds / 60) + "分覆核" : "無上限")
                    : string.Format("Media Detection ({0})", _config.MediaIdleTimeoutSeconds > 0 ? (_config.MediaIdleTimeoutSeconds / 60) + "m check" : "unlimited");
            }
            else
            {
                mediaLabel = Strings.T(_zh, "純鍵鼠防掛機", "Input-only Anti-AFK");
            }

            _lblPlanSummary.Text = _zh
                ? string.Format("今次目標：{0}　｜　模式：{1}　｜　防掛機：{2} 分鐘　｜　{3}", Strings.FormatDuration(targetSeconds, true), modeLabel, _config.IdleTimeoutSeconds / 60, mediaLabel)
                : string.Format("Target: {0}  |  Mode: {1}  |  Idle: {2}m  |  {3}", Strings.FormatDuration(targetSeconds, false), modeLabel, _config.IdleTimeoutSeconds / 60, mediaLabel);

            _btnStartLock.Enabled = _serviceConnected && targetSeconds >= 60 && !_state.IsLocked;
        }

        private void OnStartLockClick(object sender, EventArgs e)
        {
            int targetSeconds = (int)_numHours.Value * 3600 + (int)_numMinutes.Value * 60;
            if (targetSeconds < 60)
            {
                MessageBox.Show(Strings.T(_zh, "請設定最少 1 分鐘嘅溫書時長。", "Please choose at least 1 minute."), "StudyLock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                MessageBox.Show(resp.Message, Strings.T(_zh, "StudyLock — 啟動失敗", "StudyLock — Failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            Close();
        }

        private void OnAddBlacklistClick(object sender, EventArgs e)
        {
            string norm = LockEngine.NormalizeProcessName(_txtNewProcess.Text);
            if (string.IsNullOrEmpty(norm)) return;

            if (norm == "studylockui" || norm == "studylockservice" || norm == "explorer")
            {
                MessageBox.Show(Strings.T(_zh, "唔可以封鎖系統核心程式或 StudyLock 本身。", "Cannot block Windows Explorer or StudyLock itself."), "StudyLock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            AddUniqueBlacklistItem(norm);
            _txtNewProcess.Clear();
        }

        private void OnBrowseExeClick(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = Strings.T(_zh, "執行檔 (*.exe)|*.exe", "Executables (*.exe)|*.exe");
                ofd.Title = Strings.T(_zh, "揀選要喺 Study 帳戶封鎖嘅應用程式", "Select an application to block in Study account");
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    string name = LockEngine.NormalizeProcessName(Path.GetFileNameWithoutExtension(ofd.FileName));
                    AddUniqueBlacklistItem(name);
                }
            }
        }

        private void OnPickRunningProcessClick(object sender, EventArgs e)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Process[] procs = Process.GetProcesses();
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        if (procs[i].MainWindowHandle != IntPtr.Zero)
                        {
                            string n = LockEngine.NormalizeProcessName(procs[i].ProcessName);
                            if (!string.IsNullOrEmpty(n) && n != "studylockui" && n != "explorer")
                            {
                                names.Add(n);
                            }
                        }
                    }
                    catch { }
                    finally { try { procs[i].Dispose(); } catch { } }
                }
            }
            catch { }

            List<string> sorted = new List<string>(names);
            sorted.Sort(StringComparer.OrdinalIgnoreCase);

            using (Form picker = new Form())
            {
                picker.Text = Strings.T(_zh, "揀選目前執行中嘅程式加入黑名單", "Pick running apps to block");
                picker.Size = new Size(360, 420);
                picker.StartPosition = FormStartPosition.CenterParent;
                picker.BackColor = Theme.BgPrimary;
                picker.ForeColor = Theme.TextPrimary;
                picker.FormBorderStyle = FormBorderStyle.FixedDialog;
                picker.MaximizeBox = false;
                picker.MinimizeBox = false;

                ListBox lb = new ListBox();
                lb.Location = new Point(16, 16);
                lb.Size = new Size(312, 300);
                lb.BackColor = Theme.BgInput;
                lb.ForeColor = Theme.TextPrimary;
                lb.SelectionMode = SelectionMode.MultiExtended;
                for (int i = 0; i < sorted.Count; i++) lb.Items.Add(sorted[i]);
                picker.Controls.Add(lb);

                Button btnOk = Theme.CreateButton(Strings.T(_zh, "加入已選程式", "Add Selected"), Theme.Accent, Theme.TextPrimary, 140, 36);
                btnOk.Location = new Point(188, 330);
                btnOk.Click += delegate
                {
                    for (int i = 0; i < lb.SelectedItems.Count; i++)
                    {
                        AddUniqueBlacklistItem(lb.SelectedItems[i].ToString());
                    }
                    picker.Close();
                };
                picker.Controls.Add(btnOk);
                picker.ShowDialog(this);
            }
        }

        private void AddUniqueBlacklistItem(string normalized)
        {
            if (string.IsNullOrEmpty(normalized)) return;
            for (int i = 0; i < _lstBlacklist.Items.Count; i++)
            {
                if (string.Equals(_lstBlacklist.Items[i].ToString(), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
            _lstBlacklist.Items.Add(normalized);
        }

        private void SaveSettingsToService()
        {
            AppConfig updated = new AppConfig();
            updated.MainAccountName = _config.MainAccountName;
            updated.StudyAccountName = _config.StudyAccountName;
            if (_cmbLanguage.SelectedIndex == 1) updated.UiLanguage = UiLanguages.ZhTw;
            else if (_cmbLanguage.SelectedIndex == 2) updated.UiLanguage = UiLanguages.En;
            else updated.UiLanguage = UiLanguages.Auto;

            updated.IdleTimeoutSeconds = (int)_numIdleMinutes.Value * 60;
            updated.MediaDetectionEnabled = _chkMediaEnabled.Checked;
            updated.MediaIdleTimeoutSeconds = (int)_numMediaMinutes.Value * 60;
            updated.EmergencyCooldownSeconds = (int)_numEmergencyMinutes.Value * 60;
            updated.EmergencyConfirmPhrase = _config.EmergencyConfirmPhrase;
            updated.ResetHour = (int)_numResetHour.Value;
            updated.BlacklistEnabled = _chkBlacklistEnabled.Checked;
            updated.BlacklistOnlyWhenLocked = _chkBlacklistOnlyLocked.Checked;
            updated.StudyFolderPath = _txtStudyFolder.Text != null ? _txtStudyFolder.Text.Trim() : "";
            updated.LastTargetMinutes = _config.LastTargetMinutes;
            updated.LastClockMode = _config.LastClockMode;
            updated.LastCustomFocusMinutes = _config.LastCustomFocusMinutes;
            updated.LastCustomBreakMinutes = _config.LastCustomBreakMinutes;

            updated.BlacklistedProcesses = new List<string>();
            for (int i = 0; i < _lstBlacklist.Items.Count; i++)
            {
                updated.BlacklistedProcesses.Add(_lstBlacklist.Items[i].ToString());
            }

            IpcResponse resp = IpcClient.Send(new IpcRequest { Action = IpcActions.UpdateConfig, Config = updated }, 2000);
            if (!resp.Ok)
            {
                MessageBox.Show(resp.Message, Strings.T(_zh, "StudyLock — 儲存失敗", "StudyLock — Save Failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            bool prevZh = _zh;
            _config = resp.Config ?? updated;
            _zh = Strings.ResolveIsChinese(_config.UiLanguage);

            if (prevZh != _zh)
            {
                RebuildAllControls();
            }
            else
            {
                UpdateStudyFolderButtonText();
                UpdatePlanPreview();
            }

            MessageBox.Show(Strings.T(_zh, "設定已儲存並即時生效！", "Settings saved and applied immediately!"), "StudyLock", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OnOpenStudyFolderOrSettings(object sender, EventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(_config.StudyFolderPath) && Directory.Exists(_config.StudyFolderPath))
            {
                OpenStudyFolder();
            }
            else
            {
                SwitchTab(2);
                _txtStudyFolder.Focus();
            }
        }

        private void OpenStudyFolder()
        {
            if (!string.IsNullOrWhiteSpace(_config.StudyFolderPath) && Directory.Exists(_config.StudyFolderPath))
            {
                Process.Start("explorer.exe", "\"" + _config.StudyFolderPath + "\"");
            }
            else
            {
                MessageBox.Show(Strings.T(_zh, "尚未設定有效嘅溫書資料夾路徑。", "No valid study folder configured."), "StudyLock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
