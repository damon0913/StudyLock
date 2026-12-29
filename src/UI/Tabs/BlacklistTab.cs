using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using StudyLock.Shared;

namespace StudyLock.UI.Tabs
{
    public class BlacklistTab : UserControl
    {
        private readonly bool _zh;
        private CheckBox _chkBlacklistEnabled;
        private CheckBox _chkBlacklistOnlyLocked;
        private ListBox _lstBlacklist;
        private TextBox _txtNewProcess;

        public event EventHandler SaveRequested;

        public BlacklistTab(AppConfig config, bool zh)
        {
            _zh = zh;
            BackColor = Theme.BgPrimary;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontBody;
            Dock = DockStyle.Fill;

            BuildUi();
            BindConfig(config);
        }

        private void BuildUi()
        {
            Panel card = new Panel();
            card.BackColor = Theme.BgCard;
            card.Location = new Point(24, 22);
            card.Size = new Size(776, 492);
            Controls.Add(card);

            Label lblTitle = new Label();
            lblTitle.Text = Strings.T(
                _zh,
                "Study 帳戶娛樂程式黑名單（僅對 Study 帳戶生效，絕不影響 Main Account）",
                "Distraction App Blocker (Only applies to the Study account, never Main Account)"
            );
            lblTitle.Font = Theme.FontSection;
            lblTitle.Location = new Point(20, 16);
            lblTitle.AutoSize = true;
            card.Controls.Add(lblTitle);

            // 使用 FlowLayoutPanel 自動換行排列，避免高 DPI 或長英文文字重疊
            FlowLayoutPanel toggleFlow = new FlowLayoutPanel();
            toggleFlow.Location = new Point(20, 46);
            toggleFlow.Size = new Size(736, 54);
            toggleFlow.FlowDirection = FlowDirection.TopDown;
            toggleFlow.WrapContents = false;
            card.Controls.Add(toggleFlow);

            _chkBlacklistEnabled = new CheckBox();
            _chkBlacklistEnabled.Text = Strings.T(_zh, "啟用娛樂 App 自動攔截關閉", "Enable auto-closing blacklisted apps");
            _chkBlacklistEnabled.AutoSize = true;
            _chkBlacklistEnabled.Margin = new Padding(0, 0, 0, 4);
            toggleFlow.Controls.Add(_chkBlacklistEnabled);

            _chkBlacklistOnlyLocked = new CheckBox();
            _chkBlacklistOnlyLocked.Text = Strings.T(_zh, "只在溫書鎖定期間攔截（取消勾選則於 Study 帳戶永遠封鎖）", "Only block while locked (unchecked = always block in Study account)");
            _chkBlacklistOnlyLocked.AutoSize = true;
            _chkBlacklistOnlyLocked.Margin = new Padding(0);
            toggleFlow.Controls.Add(_chkBlacklistOnlyLocked);

            _lstBlacklist = new ListBox();
            _lstBlacklist.Location = new Point(20, 108);
            _lstBlacklist.Size = new Size(470, 290);
            _lstBlacklist.BackColor = Theme.BgInput;
            _lstBlacklist.ForeColor = Theme.TextPrimary;
            _lstBlacklist.BorderStyle = BorderStyle.FixedSingle;
            _lstBlacklist.Font = Theme.FontMonoList;
            card.Controls.Add(_lstBlacklist);

            Label lblAdd = new Label();
            lblAdd.Text = Strings.T(_zh, "輸入程式名稱（如 discord 或 steam）：", "Process name (e.g. discord or steam):");
            lblAdd.ForeColor = Theme.TextMuted;
            lblAdd.Font = Theme.FontSmall;
            lblAdd.Location = new Point(510, 108);
            lblAdd.AutoSize = true;
            card.Controls.Add(lblAdd);

            _txtNewProcess = new TextBox();
            _txtNewProcess.Location = new Point(510, 132);
            _txtNewProcess.Size = new Size(242, 28);
            _txtNewProcess.BackColor = Theme.BgInput;
            _txtNewProcess.ForeColor = Theme.TextPrimary;
            _txtNewProcess.BorderStyle = BorderStyle.FixedSingle;
            card.Controls.Add(_txtNewProcess);

            Button btnAdd = Theme.CreateButton(Strings.T(_zh, "加入黑名單", "Add to Blocklist"), Theme.Accent, Theme.TextPrimary, 242, 34);
            btnAdd.Location = new Point(510, 168);
            btnAdd.Click += OnAddBlacklistClick;
            card.Controls.Add(btnAdd);

            Button btnBrowse = Theme.CreateOutlineButton(Strings.T(_zh, "瀏覽並選擇 .exe 執行檔...", "Browse for .exe..."), 242, 34);
            btnBrowse.Location = new Point(510, 212);
            btnBrowse.Click += OnBrowseExeClick;
            card.Controls.Add(btnBrowse);

            Button btnRunning = Theme.CreateOutlineButton(Strings.T(_zh, "從目前執行中程式揀選...", "Pick Running App..."), 242, 34);
            btnRunning.Location = new Point(510, 256);
            btnRunning.Click += OnPickRunningProcessClick;
            card.Controls.Add(btnRunning);

            Button btnRemove = Theme.CreateButton(Strings.T(_zh, "移除選取項目", "Remove Selected"), Theme.Danger, Theme.TextPrimary, 242, 34);
            btnRemove.Location = new Point(510, 310);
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
            btnSaveBlacklist.Click += delegate
            {
                if (SaveRequested != null) SaveRequested(this, EventArgs.Empty);
            };
            card.Controls.Add(btnSaveBlacklist);
        }

        public void BindConfig(AppConfig config)
        {
            if (config == null) return;
            _chkBlacklistEnabled.Checked = config.BlacklistEnabled;
            _chkBlacklistOnlyLocked.Checked = config.BlacklistOnlyWhenLocked;
            _lstBlacklist.Items.Clear();
            if (config.BlacklistedProcesses != null)
            {
                for (int i = 0; i < config.BlacklistedProcesses.Count; i++)
                {
                    _lstBlacklist.Items.Add(config.BlacklistedProcesses[i]);
                }
            }
        }

        public void ApplyToConfig(AppConfig target)
        {
            if (target == null) return;
            target.BlacklistEnabled = _chkBlacklistEnabled.Checked;
            target.BlacklistOnlyWhenLocked = _chkBlacklistOnlyLocked.Checked;
            target.BlacklistedProcesses = new List<string>();
            for (int i = 0; i < _lstBlacklist.Items.Count; i++)
            {
                target.BlacklistedProcesses.Add(_lstBlacklist.Items[i].ToString());
            }
        }

        private void OnAddBlacklistClick(object sender, EventArgs e)
        {
            string norm = LockEngine.NormalizeProcessName(_txtNewProcess.Text);
            if (string.IsNullOrEmpty(norm)) return;

            if (norm == "studylockui" || norm == "studylockservice" || norm == "explorer")
            {
                MessageBox.Show(this, Strings.T(_zh, "唔可以封鎖系統核心程式或 StudyLock 本身。", "Cannot block Windows Explorer or StudyLock itself."), "StudyLock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
    }
}
