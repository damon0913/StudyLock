using System;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using StudyLock.Shared;

namespace StudyLock.UI
{
    internal static class UiProgram
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Win32Interop.EnableHighDpiAwareness();

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                LogCrash("UI ThreadException", e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                LogCrash("AppDomain UnhandledException", e.ExceptionObject as Exception);
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string userKey = GetCurrentUserKey();
            string trayMutexName = @"Local\StudyLockUI_Tray_" + userKey;
            string dashMutexName = @"Local\StudyLockUI_Dash_" + userKey;
            string openDashEventName = @"Local\StudyLockUI_OpenDash_" + userKey;

            bool trayMode = args != null && args.Length > 0 && string.Equals(args[0], "--tray", StringComparison.OrdinalIgnoreCase);

            if (trayMode)
            {
                bool createdNew;
                using (Mutex mutex = new Mutex(true, trayMutexName, out createdNew))
                {
                    if (!createdNew) return;
                    Application.Run(new TrayApplicationContext(openDashEventName));
                }
                return;
            }

            // 非 --tray 啟動：若當前使用者 Session 已有 Tray 常駐執行，直接喚醒 Tray 內唯一嘅 MainDashboardForm
            EventWaitHandle existingTrayEvent = null;
            try
            {
                if (EventWaitHandle.TryOpenExisting(openDashEventName, out existingTrayEvent))
                {
                    existingTrayEvent.Set();
                    existingTrayEvent.Dispose();
                    return;
                }
            }
            catch { }

            bool createdDashNew;
            using (Mutex dashMutex = new Mutex(true, dashMutexName, out createdDashNew))
            {
                if (!createdDashNew) return;
                Application.Run(new MainDashboardForm());
            }
        }

        private static string GetCurrentUserKey()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    if (id != null && id.User != null)
                    {
                        return id.User.Value;
                    }
                }
            }
            catch { }
            return Environment.UserName ?? "Default";
        }

        private static void LogCrash(string source, Exception ex)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "StudyLock"
                );
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string logPath = Path.Combine(dir, "ui.log");
                string entry = string.Format(
                    "[{0:yyyy-MM-dd HH:mm:ss}] [{1}] {2}{3}",
                    DateTime.Now,
                    source,
                    ex != null ? ex.ToString() : "(null)",
                    Environment.NewLine
                );
                File.AppendAllText(logPath, entry, Encoding.UTF8);
            }
            catch { }
        }
    }
}
