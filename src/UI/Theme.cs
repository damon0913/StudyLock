using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using StudyLock.Shared;

namespace StudyLock.UI
{
    public static class Theme
    {
        public static readonly Color BgPrimary = Color.FromArgb(15, 23, 42);      // #0F172A
        public static readonly Color BgCard = Color.FromArgb(30, 41, 59);         // #1E293B
        public static readonly Color BgCardHover = Color.FromArgb(41, 55, 78);
        public static readonly Color BgInput = Color.FromArgb(11, 18, 32);        // #0B1220
        public static readonly Color Border = Color.FromArgb(51, 65, 85);         // #334155
        public static readonly Color Accent = Color.FromArgb(99, 102, 241);       // #6366F1
        public static readonly Color AccentHover = Color.FromArgb(79, 70, 229);   // #4F46E5
        public static readonly Color Success = Color.FromArgb(16, 185, 129);      // #10B981
        public static readonly Color MediaCyan = Color.FromArgb(6, 182, 212);     // #06B6D4
        public static readonly Color BreakTeal = Color.FromArgb(20, 184, 166);    // #14B8A6
        public static readonly Color Warning = Color.FromArgb(245, 158, 11);      // #F59E0B
        public static readonly Color Danger = Color.FromArgb(239, 68, 68);        // #EF4444
        public static readonly Color TextPrimary = Color.FromArgb(248, 250, 252); // #F8FAFC
        public static readonly Color TextMuted = Color.FromArgb(148, 163, 184);   // #94A3B8

        public static Font FontTitle { get { return new Font("Microsoft JhengHei UI", 14f, FontStyle.Bold); } }
        public static Font FontSection { get { return new Font("Microsoft JhengHei UI", 10.5f, FontStyle.Bold); } }
        public static Font FontBody { get { return new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Regular); } }
        public static Font FontSmall { get { return new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Regular); } }
        public static Font FontMonoLarge { get { return new Font("Consolas", 14f, FontStyle.Bold); } }
        public static Font FontMonoBig { get { return new Font("Consolas", 26f, FontStyle.Bold); } }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        private static Icon _cachedAppIcon;

        public static Icon GetAppIcon()
        {
            if (_cachedAppIcon != null) return _cachedAppIcon;
            try
            {
                _cachedAppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                return _cachedAppIcon;
            }
            catch
            {
                return null;
            }
        }

        private static Bitmap LoadEmbeddedIconBitmap()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream stream = asm.GetManifestResourceStream("StudyLock.AppIcon.png"))
                {
                    if (stream != null)
                    {
                        return new Bitmap(stream);
                    }
                }
            }
            catch { }
            return null;
        }

        public static Button CreateButton(string text, Color backColor, Color foreColor, int width, int height)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.BackColor = backColor;
            btn.ForeColor = foreColor;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.Font = FontBody;
            btn.Size = new Size(width, height);
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        public static Button CreateOutlineButton(string text, int width, int height)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.BackColor = BgCard;
            btn.ForeColor = TextPrimary;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = Border;
            btn.Font = FontBody;
            btn.Size = new Size(width, height);
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        public static Icon CreateTrayIcon(Color dotColor, string symbol)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                using (Bitmap avatar = LoadEmbeddedIconBitmap())
                {
                    if (avatar != null)
                    {
                        g.DrawImage(avatar, new Rectangle(0, 0, 32, 32));
                        // 右下角彩色狀態燈（帶深色邊框方便一眼辨識狀態）
                        using (SolidBrush outer = new SolidBrush(BgPrimary))
                        using (SolidBrush inner = new SolidBrush(dotColor))
                        {
                            g.FillEllipse(outer, 18, 18, 14, 14);
                            g.FillEllipse(inner, 20, 20, 10, 10);
                        }
                    }
                    else
                    {
                        using (SolidBrush bg = new SolidBrush(BgPrimary))
                        {
                            g.FillEllipse(bg, 1, 1, 30, 30);
                        }
                        using (Pen ring = new Pen(dotColor, 3f))
                        {
                            g.DrawEllipse(ring, 3, 3, 26, 26);
                        }
                        using (SolidBrush fill = new SolidBrush(dotColor))
                        using (Font f = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        {
                            g.DrawString(symbol, f, fill, new RectangleF(0, 1, 32, 30), sf);
                        }
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    Icon raw = Icon.FromHandle(hIcon);
                    return (Icon)raw.Clone();
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        public static string FormatHms(int totalSeconds)
        {
            if (totalSeconds < 0) totalSeconds = 0;
            int h = totalSeconds / 3600;
            int m = (totalSeconds % 3600) / 60;
            int s = totalSeconds % 60;
            return string.Format("{0:D2}:{1:D2}:{2:D2}", h, m, s);
        }

        public static string FormatMs(int totalSeconds)
        {
            if (totalSeconds < 0) totalSeconds = 0;
            int m = totalSeconds / 60;
            int s = totalSeconds % 60;
            return string.Format("{0:D2}:{1:D2}", m, s);
        }

        public static string FormatDurationChinese(int totalSeconds)
        {
            if (totalSeconds < 0) totalSeconds = 0;
            int h = totalSeconds / 3600;
            int m = (totalSeconds % 3600) / 60;
            if (h > 0 && m > 0) return string.Format("{0} 小時 {1} 分鐘", h, m);
            if (h > 0) return string.Format("{0} 小時", h);
            return string.Format("{0} 分鐘", m);
        }

        public static string FormatClockModeLabel(string clockMode, int focusMin, int breakMin)
        {
            if (string.Equals(clockMode, ClockModes.Pomodoro25_5, StringComparison.OrdinalIgnoreCase))
            {
                return "番茄鐘 25-5";
            }
            if (string.Equals(clockMode, ClockModes.Pomodoro50_10, StringComparison.OrdinalIgnoreCase))
            {
                return "長番茄鐘 50-10";
            }
            if (string.Equals(clockMode, ClockModes.Custom, StringComparison.OrdinalIgnoreCase))
            {
                return string.Format("自訂番茄鐘 {0}-{1}", focusMin, breakMin);
            }
            return "連續計時";
        }

        public static string FormatEndReason(string reason)
        {
            if (reason == "Completed") return "已達標解鎖";
            if (reason == "EmergencyUnlocked") return "緊急解鎖";
            if (reason == "ExpiredAtReset") return "凌晨重置解鎖";
            return reason ?? "";
        }

        public static string GetStudyFolderDisplayName(string folderPath)
        {
            if (string.IsNullOrWhiteSpace(folderPath)) return "";
            string trimmed = folderPath.TrimEnd('\\', '/');
            string leaf = Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(leaf) ? trimmed : leaf;
        }

        public static void EnsureStudyFolderShortcut(string folderPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;

                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrEmpty(desktop) || !Directory.Exists(desktop)) return;

                string folderName = GetStudyFolderDisplayName(folderPath);
                if (string.IsNullOrEmpty(folderName)) folderName = "StudyFolder";

                string lnkPath = Path.Combine(desktop, folderName + ".lnk");
                if (File.Exists(lnkPath)) return;

                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;

                object shell = Activator.CreateInstance(shellType);
                try
                {
                    object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                    Type scType = shortcut.GetType();
                    scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { folderPath });
                    scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { "Study Folder (" + folderPath + ")" });
                    scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                    Marshal.ReleaseComObject(shortcut);
                }
                finally
                {
                    Marshal.ReleaseComObject(shell);
                }
            }
            catch
            {
                // 捷徑建立失敗唔影響主功能
            }
        }
    }
}
