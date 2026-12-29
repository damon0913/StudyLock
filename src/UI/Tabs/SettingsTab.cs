using System;
using System.Drawing;
using System.IO;
using System.ServiceProcess;
using System.Windows.Forms;
using StudyLock.Shared;

namespace StudyLock.UI.Tabs
{
    public class SettingsTab : UserControl
    {
        private readonly bool _zh;
        private ComboBox _cmbLanguage;
        private NumericUpDown _numIdleMinutes;
        private CheckBox _chkMediaEnabled;
        private NumericUpDown _numMediaMinutes;
        private NumericUpDown _numEmergencyMinutes;
        private NumericUpDown _numResetHour;
        private TextBox _txtStudyFolder;
        private TextBox _txtEmergencyPhrase;
        private Label _lblHealthInfo;

        public event EventHandler SaveRequested;

        public SettingsTab(AppConfig config, bool serviceConnected, bool zh)
        {
            _zh = zh;
            BackColor = Theme.BgPrimary;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontBody;
            Dock = DockStyle.Fill;

            BuildUi();
            BindConfig(config, serviceConnected);
        }

        private void BuildUi()
        {
            Panel card = new Panel();
            card.BackColor = Theme.BgCard;
            card.Location = new Point(24, 22);
            card.Size = new Size(776, 492);
            Controls.Add(card);

            Label lblTitle = new Label();
            lblTitle.Text = Strings.T(_zh, "語言、防掛機、教學影片偵測與安全規則", "Language, Anti-AFK, Media Detection & Safety Rules");
            lblTitle.Font = Theme.FontSection;
            lblTitle.Location = new Point(20, 16);
            lblTitle.AutoSize = true;
            card.Controls.Add(lblTitle);

            Label lblLang = new Label();
            lblLang.Text = Strings.T(_zh, "介面語言（UI Language）：", "UI Language:");
            lblLang.Location = new Point(20, 52);
            lblLang.AutoSize = true;
            card.Controls.Add(lblLang);

            _cmbLanguage = new ComboBox();
            _cmbLanguage.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbLanguage.Location = new Point(460, 48);
            _cmbLanguage.Size = new Size(195, 28);
            _cmbLanguage.BackColor = Theme.BgInput;
            _cmbLanguage.ForeColor = Theme.TextPrimary;
            _cmbLanguage.Items.Add("Auto (System / 自動偵測)");
            _cmbLanguage.Items.Add("繁體中文 (zh-TW)");
            _cmbLanguage.Items.Add("English (en)");
            card.Controls.Add(_cmbLanguage);

            AddSettingRow(card, Strings.T(_zh, "一般防掛機閒置暫停（分鐘，建議 3–5）：", "Strict Anti-AFK idle timeout (minutes, rec. 3-5):"), 88, out _numIdleMinutes, 1, 60, 4);

            _chkMediaEnabled = new CheckBox();
            _chkMediaEnabled.Text = Strings.T(
                _zh,
                "啟用 Study 帳戶音訊自動偵測（本帳戶播 YouTube／教學片時自動切換為影片計時）",
                "Auto-detect Study session audio (YouTube / lecture audio keeps timer active)"
            );
            _chkMediaEnabled.Location = new Point(20, 126);
            _chkMediaEnabled.AutoSize = true;
            card.Controls.Add(_chkMediaEnabled);

            AddSettingRow(card, Strings.T(_zh, "播片連續無操作覆核上限（分鐘，0 = 不設上限）：", "Media playback presence check (minutes, 0 = unlimited):"), 158, out _numMediaMinutes, 0, 240, 30);
            AddSettingRow(card, Strings.T(_zh, "高阻力緊急解鎖冷卻時間（分鐘，建議 10–15）：", "Emergency unlock cooldown (minutes, rec. 10-15):"), 196, out _numEmergencyMinutes, 1, 60, 15);
            AddSettingRow(card, Strings.T(_zh, "每日自動解鎖重置時間（24小時制，預設 4 = 04:00）：", "Daily auto-unlock reset hour (0-23, default 4 = 04:00):"), 234, out _numResetHour, 0, 23, 4);

            Label lblDir = new Label();
            lblDir.Text = Strings.T(_zh, "Study 常用溫書資料夾（選填，留空不建捷徑）：", "Shared Study Folder shortcut (optional):");
            lblDir.Location = new Point(20, 276);
            lblDir.AutoSize = true;
            card.Controls.Add(lblDir);

            _txtStudyFolder = new TextBox();
            _txtStudyFolder.Location = new Point(350, 272);
            _txtStudyFolder.Size = new Size(310, 28);
            _txtStudyFolder.BackColor = Theme.BgInput;
            _txtStudyFolder.ForeColor = Theme.TextPrimary;
            _txtStudyFolder.BorderStyle = BorderStyle.FixedSingle;
            card.Controls.Add(_txtStudyFolder);

            Button btnBrowseFolder = Theme.CreateOutlineButton(Strings.T(_zh, "瀏覽...", "Browse..."), 84, 28);
            btnBrowseFolder.Location = new Point(668, 272);
            btnBrowseFolder.Click += OnBrowseFolderClick;
            card.Controls.Add(btnBrowseFolder);

            Label lblPhrase = new Label();
            lblPhrase.Text = Strings.T(_zh, "自訂緊急解鎖確認句（留空則用系統預設長句）：", "Custom emergency phrase (blank = built-in default):");
            lblPhrase.Location = new Point(20, 314);
            lblPhrase.AutoSize = true;
            card.Controls.Add(lblPhrase);

            _txtEmergencyPhrase = new TextBox();
            _txtEmergencyPhrase.Location = new Point(350, 310);
            _txtEmergencyPhrase.Size = new Size(402, 28);
            _txtEmergencyPhrase.BackColor = Theme.BgInput;
            _txtEmergencyPhrase.ForeColor = Theme.TextPrimary;
            _txtEmergencyPhrase.BorderStyle = BorderStyle.FixedSingle;
            card.Controls.Add(_txtEmergencyPhrase);

            _lblHealthInfo = new Label();
            _lblHealthInfo.Location = new Point(20, 354);
            _lblHealthInfo.Size = new Size(732, 60);
            _lblHealthInfo.ForeColor = Theme.TextMuted;
            _lblHealthInfo.Font = Theme.FontSmall;
            card.Controls.Add(_lblHealthInfo);

            Button btnSave = Theme.CreateButton(Strings.T(_zh, "儲存所有系統設定", "Save All Settings"), Theme.Success, Theme.BgPrimary, 200, 40);
            btnSave.Font = Theme.FontSection;
            btnSave.Location = new Point(20, 428);
            btnSave.Click += delegate
            {
                if (SaveRequested != null) SaveRequested(this, EventArgs.Empty);
            };
            card.Controls.Add(btnSave);
        }

        private static void AddSettingRow(Panel parent, string label, int y, out NumericUpDown num, int min, int max, int defVal)
        {
            Label lbl = new Label();
            lbl.Text = label;
            lbl.Location = new Point(20, y + 4);
            lbl.AutoSize = true;
            parent.Controls.Add(lbl);

            num = Theme.CreateNumeric(min, max, defVal, 460, y, 86);
            parent.Controls.Add(num);
        }

        public void FocusStudyFolderBox()
        {
            _txtStudyFolder.Focus();
        }

        public void BindConfig(AppConfig config, bool serviceConnected)
        {
            if (config == null) return;

            if (string.Equals(config.UiLanguage, UiLanguages.ZhTw, StringComparison.OrdinalIgnoreCase))
                _cmbLanguage.SelectedIndex = 1;
            else if (string.Equals(config.UiLanguage, UiLanguages.En, StringComparison.OrdinalIgnoreCase))
                _cmbLanguage.SelectedIndex = 2;
            else
                _cmbLanguage.SelectedIndex = 0;

            _numIdleMinutes.Value = Math.Max(1, Math.Min(60, config.IdleTimeoutSeconds / 60));
            _chkMediaEnabled.Checked = config.MediaDetectionEnabled;
            _numMediaMinutes.Value = Math.Max(0, Math.Min(240, config.MediaIdleTimeoutSeconds / 60));
            _numEmergencyMinutes.Value = Math.Max(1, Math.Min(60, config.EmergencyCooldownSeconds / 60));
            _numResetHour.Value = Math.Max(0, Math.Min(23, config.ResetHour));
            _txtStudyFolder.Text = config.StudyFolderPath ?? "";
            _txtEmergencyPhrase.Text = config.EmergencyConfirmPhrase ?? "";

            UpdateHealthSummary(config, serviceConnected);
        }

        public void ApplyToConfig(AppConfig target)
        {
            if (target == null) return;
            if (_cmbLanguage.SelectedIndex == 1) target.UiLanguage = UiLanguages.ZhTw;
            else if (_cmbLanguage.SelectedIndex == 2) target.UiLanguage = UiLanguages.En;
            else target.UiLanguage = UiLanguages.Auto;

            target.IdleTimeoutSeconds = (int)_numIdleMinutes.Value * 60;
            target.MediaDetectionEnabled = _chkMediaEnabled.Checked;
            target.MediaIdleTimeoutSeconds = (int)_numMediaMinutes.Value * 60;
            target.EmergencyCooldownSeconds = (int)_numEmergencyMinutes.Value * 60;
            target.ResetHour = (int)_numResetHour.Value;
            target.StudyFolderPath = (_txtStudyFolder.Text ?? "").Trim();
            target.EmergencyConfirmPhrase = (_txtEmergencyPhrase.Text ?? "").Trim();
        }

        private void UpdateHealthSummary(AppConfig config, bool serviceConnected)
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

            string mainDisplay = string.IsNullOrWhiteSpace(config.MainAccountName) ? Environment.UserName : config.MainAccountName;
            _lblHealthInfo.Text = _zh
                ? string.Format(
                    "系統健康狀態：\r\n• Windows 服務 ({0})：{1}　｜　IPC 連線：{2}\r\n• 主帳戶：{3}　｜　溫書帳戶：{4}　｜　受保護狀態目錄：{5}",
                    StudyPaths.ServiceName, svcStatus, serviceConnected ? "正常" : "未連線", mainDisplay, config.StudyAccountName, StudyPaths.DataDir)
                : string.Format(
                    "System Health:\r\n• Windows Service ({0}): {1}  |  IPC: {2}\r\n• Main Account: {3}  |  Study Account: {4}  |  Protected State: {5}",
                    StudyPaths.ServiceName, svcStatus, serviceConnected ? "Connected" : "Offline", mainDisplay, config.StudyAccountName, StudyPaths.DataDir);
        }

        private void OnBrowseFolderClick(object sender, EventArgs e)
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
        }
    }
}
