using System;
using System.Collections.Generic;
using System.Drawing;
using System.Security.Principal;
using System.Windows.Forms;
using StudyLock.Shared;
using StudyLock.UI.Tabs;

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
        private readonly string _currentUserSid;

        private Button _navStart;
        private Button _navBlacklist;
        private Button _navSettings;
        private Button _navHistory;
        private Label _lblServiceBadge;
        private Panel _contentHost;

        private StartFocusTab _tabStart;
        private BlacklistTab _tabBlacklist;
        private SettingsTab _tabSettings;
        private HistoryTab _tabHistory;

        public MainDashboardForm()
        {
            _currentUserSid = GetCurrentUserSid();

            Size = new Size(840, 640);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            BackColor = Theme.BgPrimary;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontBody;
            Icon appIcon = Theme.GetAppIcon();
            if (appIcon != null) Icon = appIcon;

            FetchFromService();
            RebuildAllControls();
        }

        private static string GetCurrentUserSid()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    if (id != null && id.User != null) return id.User.Value;
                }
            }
            catch { }
            return "";
        }

        private void FetchFromService()
        {
            IpcResponse resp = IpcClient.Send(new IpcRequest { Action = IpcActions.GetStatus, IncludeHistory = true, IncludeConfig = true }, 1500);
            _serviceConnected = resp.Ok;

            if (resp.Ok)
            {
                _config = resp.Config ?? new AppConfig();
                _config.Normalize();
                _state = resp.State ?? new LockState();
                _history = resp.History ?? new List<StudyHistoryEntry>();
            }

            _zh = Strings.ResolveIsChinese(_config.UiLanguage);
            if (!string.IsNullOrWhiteSpace(_config.StudyAccountSid) && !string.IsNullOrWhiteSpace(_currentUserSid))
            {
                _isStudyAccountView = string.Equals(_currentUserSid, _config.StudyAccountSid, StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                _isStudyAccountView = string.Equals(Environment.UserName ?? "", _config.StudyAccountName, StringComparison.OrdinalIgnoreCase);
            }
        }

        private void DisposeAndClearControls()
        {
            while (Controls.Count > 0)
            {
                Control child = Controls[0];
                Controls.RemoveAt(0);
                child.Dispose();
            }
            _tabStart = null;
            _tabBlacklist = null;
            _tabSettings = null;
            _tabHistory = null;
        }

        private void RebuildAllControls()
        {
            SuspendLayout();
            DisposeAndClearControls();

            Text = _isStudyAccountView
                ? Strings.T(_zh, "StudyLock — Study 帳戶狀態", "StudyLock — Study Account Status")
                : Strings.T(_zh, "StudyLock — 溫書鎖定主控台", "StudyLock — Focus Lock Dashboard");

            BuildTopNavigation();

            _contentHost = new Panel();
            _contentHost.Location = new Point(0, 64);
            _contentHost.Size = new Size(824, 538);
            _contentHost.BackColor = Theme.BgPrimary;
            Controls.Add(_contentHost);

            _tabStart = new StartFocusTab(_config, _state, _serviceConnected, _isStudyAccountView, _zh);
            _tabStart.RequestJumpToSettings += delegate
            {
                SwitchTab(2);
                if (_tabSettings != null) _tabSettings.FocusStudyFolderBox();
            };
            _tabStart.LockStartedSuccessfully += delegate { Close(); };
            _contentHost.Controls.Add(_tabStart);

            if (!_isStudyAccountView)
            {
                _tabBlacklist = new BlacklistTab(_config, _zh);
                _tabBlacklist.SaveRequested += delegate { SaveSettingsToService(); };
                _contentHost.Controls.Add(_tabBlacklist);

                _tabSettings = new SettingsTab(_config, _serviceConnected, _zh);
                _tabSettings.SaveRequested += delegate { SaveSettingsToService(); };
                _contentHost.Controls.Add(_tabSettings);
            }

            _tabHistory = new HistoryTab(_history, _zh);
            _contentHost.Controls.Add(_tabHistory);

            UpdateServiceBadge();
            ResumeLayout(true);
            SwitchTab(_isStudyAccountView && (_activeTabIndex == 1 || _activeTabIndex == 2) ? 0 : _activeTabIndex);
        }

        private void BuildTopNavigation()
        {
            Panel topBar = new Panel();
            topBar.BackColor = Theme.BgInput;
            topBar.Dock = DockStyle.Top;
            topBar.Height = 64;
            Controls.Add(topBar);

            Label lblBrand = new Label();
            lblBrand.Text = "StudyLock";
            lblBrand.Font = Theme.FontBrand;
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
                FetchFromService();
                UpdateServiceBadge();
                if (_tabHistory != null) _tabHistory.BindHistory(_history);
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

        private static Button CreateNavButton(string text, int x, int w)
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

        private void UpdateServiceBadge()
        {
            if (_lblServiceBadge == null) return;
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

        private void SwitchTab(int index)
        {
            _activeTabIndex = index;
            if (_tabStart != null) _tabStart.Visible = (index == 0);
            if (_tabBlacklist != null) _tabBlacklist.Visible = (index == 1);
            if (_tabSettings != null) _tabSettings.Visible = (index == 2);
            if (_tabHistory != null) _tabHistory.Visible = (index == 3);

            HighlightNav(_navStart, index == 0);
            HighlightNav(_navBlacklist, index == 1);
            HighlightNav(_navSettings, index == 2);
            HighlightNav(_navHistory, index == 3);
        }

        private static void HighlightNav(Button btn, bool active)
        {
            if (btn == null) return;
            btn.BackColor = active ? Theme.Accent : Theme.BgInput;
            btn.ForeColor = active ? Theme.TextPrimary : Theme.TextMuted;
        }

        private void SaveSettingsToService()
        {
            if (_isStudyAccountView) return;

            AppConfig updated = JsonStorage.Deserialize<AppConfig>(JsonStorage.Serialize(_config));
            if (_tabBlacklist != null) _tabBlacklist.ApplyToConfig(updated);
            if (_tabSettings != null) _tabSettings.ApplyToConfig(updated);

            IpcResponse resp = IpcClient.Send(new IpcRequest { Action = IpcActions.UpdateConfig, Config = updated }, 2000);
            if (!resp.Ok)
            {
                MessageBox.Show(this, resp.Message, Strings.T(_zh, "StudyLock — 儲存失敗", "StudyLock — Save Failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            bool prevZh = _zh;
            _config = resp.Config ?? updated;
            _zh = Strings.ResolveIsChinese(_config.UiLanguage);

            if (prevZh != _zh)
            {
                RebuildAllControls();
            }
            else if (_tabStart != null)
            {
                _tabStart.BindConfig(_config, _state, _serviceConnected);
            }

            MessageBox.Show(this, Strings.T(_zh, "設定已儲存並即時生效！", "Settings saved and applied immediately!"), "StudyLock", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeAndClearControls();
            }
            base.Dispose(disposing);
        }
    }
}
