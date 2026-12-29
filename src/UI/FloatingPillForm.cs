using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using StudyLock.Shared;

namespace StudyLock.UI
{
    public class FloatingPillForm : Form
    {
        private bool _dragging;
        private Point _dragCursorStart;
        private Point _dragFormStart;

        private string _primaryText = "00:00:00";
        private string _secondaryText = "";
        private string _statusSubtext = "";
        private string _skipButtonText = "Skip";
        private Color _accentColor = Theme.Accent;
        private double _progressRatio;
        private bool _showSkipBreak;

        private Rectangle _closeRect;
        private Rectangle _skipRect;

        // 快取常用 GDI+ 畫筆與對齊格式，避免每秒 OnPaint 重複建立與銷毀
        private readonly SolidBrush _bgBrush = new SolidBrush(Theme.BgPrimary);
        private readonly SolidBrush _cardBrush = new SolidBrush(Theme.BgCard);
        private readonly SolidBrush _textBrush = new SolidBrush(Theme.TextPrimary);
        private readonly SolidBrush _mutedBrush = new SolidBrush(Theme.TextMuted);
        private readonly SolidBrush _tealBrush = new SolidBrush(Theme.BreakTeal);
        private readonly Pen _borderPen = new Pen(Color.FromArgb(71, 85, 105), 1.5f);
        private readonly Pen _tealPen = new Pen(Theme.BreakTeal, 1f);
        private readonly StringFormat _rightAlign = new StringFormat { Alignment = StringAlignment.Far };
        private readonly StringFormat _centerAlign = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        public event EventHandler HideRequested;
        public event EventHandler SkipBreakRequested;
        public event EventHandler DoubleClickAction;

        private static string PosFilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "StudyLock",
                    "pill_pos.txt"
                );
            }
        }

        public FloatingPillForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            Width = 296;
            Height = 62;
            Opacity = 0.93;
            BackColor = Theme.BgPrimary;
            DoubleBuffered = true;

            LoadSavedPosition();
            ApplyRoundedRegion();

            MouseDown += OnPillMouseDown;
            MouseMove += OnPillMouseMove;
            MouseUp += OnPillMouseUp;
            MouseDoubleClick += delegate
            {
                if (DoubleClickAction != null) DoubleClickAction(this, EventArgs.Empty);
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        private void ApplyRoundedRegion()
        {
            using (GraphicsPath path = BuildRoundedRect(new Rectangle(0, 0, Width, Height), 14))
            {
                Region = new Region(path);
            }
        }

        private void LoadSavedPosition()
        {
            Rectangle primaryWork = Screen.PrimaryScreen.WorkingArea;
            int defaultX = primaryWork.Right - Width - 20;
            int defaultY = primaryWork.Top + 18;

            try
            {
                if (File.Exists(PosFilePath))
                {
                    string[] parts = File.ReadAllText(PosFilePath).Trim().Split(',');
                    int x;
                    int y;
                    if (parts.Length == 2 && int.TryParse(parts[0], out x) && int.TryParse(parts[1], out y))
                    {
                        Rectangle candidate = new Rectangle(x, y, Width, Height);
                        Screen[] allScreens = Screen.AllScreens;
                        for (int i = 0; i < allScreens.Length; i++)
                        {
                            Rectangle intersect = Rectangle.Intersect(allScreens[i].WorkingArea, candidate);
                            if (intersect.Width >= 60 && intersect.Height >= 24)
                            {
                                Location = new Point(x, y);
                                return;
                            }
                        }
                    }
                }
            }
            catch { }

            Location = new Point(defaultX, defaultY);
        }

        private void SavePosition()
        {
            try
            {
                string dir = Path.GetDirectoryName(PosFilePath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(PosFilePath, string.Format("{0},{1}", Left, Top));
            }
            catch { }
        }

        public void UpdateView(LockState state, AppConfig config)
        {
            bool zh = Strings.ResolveIsChinese(config != null ? config.UiLanguage : UiLanguages.Auto);
            _skipButtonText = zh ? "跳過" : "Skip";

            if (state == null)
            {
                _primaryText = Strings.T(zh, "服務未連線", "Offline");
                _secondaryText = "";
                _statusSubtext = Strings.T(zh, "請確認 StudyLockService 運行中", "StudyLockService is not running");
                _accentColor = Theme.Danger;
                _progressRatio = 0;
                _showSkipBreak = false;
                Invalidate();
                return;
            }

            if (!state.IsLocked)
            {
                _primaryText = Strings.T(zh, "主帳戶已解鎖", "Unlocked");
                _secondaryText = Strings.T(zh, "雙擊返回", "Double-click");
                _statusSubtext = state.Status == LockStatuses.Completed
                    ? Strings.T(zh, "達標完成！雙擊或右鍵可切換回主帳戶", "Goal complete! Double-click to switch back")
                    : Strings.T(zh, "目前無進行中嘅溫書鎖定", "No active study lock session");
                _accentColor = Theme.Success;
                _progressRatio = 1.0;
                _showSkipBreak = false;
                Invalidate();
                return;
            }

            int totalRem = Math.Max(0, state.TargetSeconds - (int)Math.Floor(state.AccumulatedSeconds));
            _progressRatio = state.TargetSeconds > 0
                ? Math.Max(0.0, Math.Min(1.0, state.AccumulatedSeconds / state.TargetSeconds))
                : 0.0;

            _showSkipBreak = false;

            if (state.PomodoroEnabled && state.InBreak)
            {
                int breakRem = Math.Max(0, state.BreakMinutes * 60 - (int)Math.Floor(state.PhaseElapsedSeconds));
                _primaryText = (zh ? "休息 " : "Break ") + Theme.FormatMs(breakRem);
                _secondaryText = (zh ? "總剩 " : "Left ") + Theme.FormatHms(totalRem);
                _statusSubtext = zh
                    ? string.Format("番茄鐘休息中（第 {0} 輪完）可起身歇息", state.CompletedPomodoros)
                    : string.Format("Pomodoro break (round {0} done) - step away freely", state.CompletedPomodoros);
                _accentColor = Theme.BreakTeal;
                _showSkipBreak = true;
            }
            else
            {
                if (state.PomodoroEnabled)
                {
                    int focusRem = Math.Max(0, state.FocusMinutes * 60 - (int)Math.Floor(state.PhaseElapsedSeconds));
                    _primaryText = (zh ? "專注 " : "Focus ") + Theme.FormatMs(focusRem);
                    _secondaryText = (zh ? "總剩 " : "Left ") + Theme.FormatHms(totalRem);
                }
                else
                {
                    _primaryText = Theme.FormatHms(totalRem);
                    _secondaryText = string.Format("{0}%", (int)Math.Floor(_progressRatio * 100));
                }

                if (state.Status == LockStatuses.Counting)
                {
                    _accentColor = Theme.Success;
                    _statusSubtext = state.PomodoroEnabled
                        ? (zh
                            ? string.Format("專注計時中 · 已完成 {0} 粒番茄", state.CompletedPomodoros)
                            : string.Format("Focusing · {0} Pomodoro(s) completed", state.CompletedPomodoros))
                        : Strings.T(zh, "專注計時中", "Focusing");
                }
                else if (state.Status == LockStatuses.CountingMedia)
                {
                    _accentColor = Theme.MediaCyan;
                    _statusSubtext = Strings.T(zh, "影片計時中（偵測到本帳戶教學音訊）", "Media mode (Study audio active)");
                }
                else if (state.Status == LockStatuses.PausedIdle)
                {
                    _accentColor = Theme.Warning;
                    _statusSubtext = Strings.T(zh, "已暫停 · 滑鼠鍵盤閒置，郁動即續計", "Paused · Idle detected, move mouse to resume");
                }
                else if (state.Status == LockStatuses.PausedMediaIdle)
                {
                    _accentColor = Theme.Warning;
                    int mins = config != null ? config.MediaIdleTimeoutSeconds / 60 : 30;
                    _statusSubtext = zh
                        ? string.Format("已暫停 · 連續播片逾 {0} 分鐘，請郁滑鼠確認", mins)
                        : string.Format("Paused · Media check ({0}m), move mouse", mins);
                }
                else if (state.Status == LockStatuses.PausedLocked)
                {
                    _accentColor = Theme.Warning;
                    _statusSubtext = Strings.T(zh, "已暫停 · 畫面已鎖定", "Paused · Screen locked");
                }
                else
                {
                    _accentColor = Theme.Warning;
                    _statusSubtext = Strings.T(zh, "等待活躍狀態...", "Waiting for active session...");
                }
            }

            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using (GraphicsPath path = BuildRoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 14))
            {
                g.FillPath(_bgBrush, path);
                g.DrawPath(_borderPen, path);
            }

            using (SolidBrush accentBrush = new SolidBrush(_accentColor))
            {
                g.FillEllipse(accentBrush, 13, 14, 11, 11);

                g.DrawString(_primaryText, Theme.FontPillPrimary, _textBrush, 30, 8);

                _closeRect = new Rectangle(Width - 26, 6, 20, 20);
                if (!string.IsNullOrEmpty(_secondaryText))
                {
                    g.DrawString(_secondaryText, Theme.FontPillSecondary, _mutedBrush, new RectangleF(140, 12, Width - 170, 18), _rightAlign);
                }

                g.DrawString("×", Theme.FontPillClose, _mutedBrush, _closeRect, _centerAlign);

                int subMaxWidth = _showSkipBreak ? Width - 74 : Width - 26;
                g.DrawString(_statusSubtext, Theme.FontPillSub, _mutedBrush, new RectangleF(13, 34, subMaxWidth, 18));

                if (_showSkipBreak)
                {
                    _skipRect = new Rectangle(Width - 58, 32, 46, 19);
                    g.FillRectangle(_cardBrush, _skipRect);
                    g.DrawRectangle(_tealPen, _skipRect);
                    g.DrawString(_skipButtonText, Theme.FontPillSkip, _tealBrush, _skipRect, _centerAlign);
                }
                else
                {
                    _skipRect = Rectangle.Empty;
                }

                int barX = 12;
                int barY = Height - 7;
                int barW = Width - 24;
                int barH = 3;
                g.FillRectangle(_cardBrush, barX, barY, barW, barH);
                int fillW = (int)Math.Round(barW * _progressRatio);
                if (fillW > 0)
                {
                    g.FillRectangle(accentBrush, barX, barY, fillW, barH);
                }
            }
        }

        private void OnPillMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;

            if (_closeRect.Contains(e.Location))
            {
                if (HideRequested != null) HideRequested(this, EventArgs.Empty);
                return;
            }

            if (_showSkipBreak && _skipRect.Contains(e.Location))
            {
                if (SkipBreakRequested != null) SkipBreakRequested(this, EventArgs.Empty);
                return;
            }

            _dragging = true;
            _dragCursorStart = Cursor.Position;
            _dragFormStart = Location;
        }

        private void OnPillMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                Point diff = Point.Subtract(Cursor.Position, new Size(_dragCursorStart));
                Location = Point.Add(_dragFormStart, new Size(diff));
            }
            else
            {
                Cursor = (_closeRect.Contains(e.Location) || (_showSkipBreak && _skipRect.Contains(e.Location)))
                    ? Cursors.Hand
                    : Cursors.SizeAll;
            }
        }

        private void OnPillMouseUp(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                SavePosition();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _bgBrush.Dispose();
                _cardBrush.Dispose();
                _textBrush.Dispose();
                _mutedBrush.Dispose();
                _tealBrush.Dispose();
                _borderPen.Dispose();
                _tealPen.Dispose();
                _rightAlign.Dispose();
                _centerAlign.Dispose();
            }
            base.Dispose(disposing);
        }

        private static GraphicsPath BuildRoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
