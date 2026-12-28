using System;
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
            try { Win32Interop.SetProcessDPIAware(); } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool trayMode = args != null && args.Length > 0 && string.Equals(args[0], "--tray", StringComparison.OrdinalIgnoreCase);

            if (trayMode)
            {
                bool createdNew;
                using (Mutex mutex = new Mutex(true, @"Local\StudyLockUI_Tray_" + Environment.UserName, out createdNew))
                {
                    if (!createdNew) return;
                    Application.Run(new TrayApplicationContext());
                }
            }
            else
            {
                bool createdNew;
                using (Mutex mutex = new Mutex(true, @"Local\StudyLockUI_Dash_" + Environment.UserName, out createdNew))
                {
                    if (!createdNew) return;
                    Application.Run(new MainDashboardForm());
                }
            }
        }
    }
}
