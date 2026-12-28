using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace StudyLock.Shared
{
    public class WtsSessionInfo
    {
        public int SessionId { get; set; }
        public string UserName { get; set; }
        public string DomainName { get; set; }
        public int State { get; set; } // 0 = WTSActive
        public bool IsActive { get { return State == 0; } }
    }

    public static class Win32Interop
    {
        public const int WTS_CURRENT_SERVER_HANDLE = 0;
        public const int WTSUserName = 5;
        public const int WTSDomainName = 7;

        public const uint MB_OK = 0x00000000;
        public const uint MB_ICONWARNING = 0x00000030;
        public const uint MB_TOPMOST = 0x00040000;
        public const uint MB_SETFOREGROUND = 0x00010000;

        private const uint DESKTOP_READOBJECTS = 0x0001;

        [StructLayout(LayoutKind.Sequential)]
        private struct WTS_SESSION_INFO
        {
            public int SessionId;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pWinStationName;
            public int State;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WTSEnumerateSessionsW(
            IntPtr hServer,
            int reserved,
            int version,
            out IntPtr ppSessionInfo,
            out int pCount);

        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WTSQuerySessionInformationW(
            IntPtr hServer,
            int sessionId,
            int wtsInfoClass,
            out IntPtr ppBuffer,
            out int pBytesReturned);

        [DllImport("wtsapi32.dll")]
        private static extern void WTSFreeMemory(IntPtr pMemory);

        [DllImport("wtsapi32.dll", SetLastError = true)]
        private static extern bool WTSDisconnectSession(IntPtr hServer, int sessionId, bool bWait);

        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WTSSendMessageW(
            IntPtr hServer,
            int sessionId,
            string pTitle,
            int titleLength,
            string pMessage,
            int messageLength,
            uint style,
            int timeoutSeconds,
            out int pResponse,
            bool bWait);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr OpenInputDesktop(uint dwFlags, bool fInherit, uint dwDesiredAccess);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseDesktop(IntPtr hDesktop);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        public static extern bool LockWorkStation();

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        public static List<WtsSessionInfo> EnumerateSessions()
        {
            List<WtsSessionInfo> list = new List<WtsSessionInfo>();
            IntPtr pSessions = IntPtr.Zero;
            int count = 0;

            try
            {
                if (!WTSEnumerateSessionsW(IntPtr.Zero, 0, 1, out pSessions, out count))
                {
                    return list;
                }

                int structSize = Marshal.SizeOf(typeof(WTS_SESSION_INFO));
                for (int i = 0; i < count; i++)
                {
                    IntPtr current = new IntPtr(pSessions.ToInt64() + (long)i * structSize);
                    WTS_SESSION_INFO raw = (WTS_SESSION_INFO)Marshal.PtrToStructure(current, typeof(WTS_SESSION_INFO));
                    if (raw.SessionId == 0) continue; // Session 0 為服務層

                    string user = QuerySessionString(raw.SessionId, WTSUserName);
                    string domain = QuerySessionString(raw.SessionId, WTSDomainName);

                    WtsSessionInfo info = new WtsSessionInfo();
                    info.SessionId = raw.SessionId;
                    info.UserName = user ?? "";
                    info.DomainName = domain ?? "";
                    info.State = raw.State;
                    list.Add(info);
                }
            }
            catch
            {
                // 忽略短暫枚舉異常
            }
            finally
            {
                if (pSessions != IntPtr.Zero)
                {
                    WTSFreeMemory(pSessions);
                }
            }

            return list;
        }

        private static string QuerySessionString(int sessionId, int infoClass)
        {
            IntPtr buffer = IntPtr.Zero;
            int bytes = 0;
            try
            {
                if (WTSQuerySessionInformationW(IntPtr.Zero, sessionId, infoClass, out buffer, out bytes) && buffer != IntPtr.Zero && bytes > 0)
                {
                    return Marshal.PtrToStringUni(buffer);
                }
            }
            catch
            {
                // ignore
            }
            finally
            {
                if (buffer != IntPtr.Zero)
                {
                    WTSFreeMemory(buffer);
                }
            }
            return "";
        }

        public static bool DisconnectSession(int sessionId)
        {
            try
            {
                return WTSDisconnectSession(IntPtr.Zero, sessionId, false);
            }
            catch
            {
                return false;
            }
        }

        public static bool SendSessionMessage(int sessionId, string title, string message, int timeoutSeconds, bool wait)
        {
            try
            {
                int response;
                return WTSSendMessageW(
                    IntPtr.Zero,
                    sessionId,
                    title,
                    title.Length * 2,
                    message,
                    message.Length * 2,
                    MB_OK | MB_ICONWARNING | MB_TOPMOST | MB_SETFOREGROUND,
                    timeoutSeconds,
                    out response,
                    wait
                );
            }
            catch
            {
                return false;
            }
        }

        public static int GetIdleSeconds()
        {
            try
            {
                LASTINPUTINFO lii = new LASTINPUTINFO();
                lii.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
                if (!GetLastInputInfo(ref lii))
                {
                    return 0;
                }
                uint tickCount = (uint)Environment.TickCount;
                uint elapsedMs = unchecked(tickCount - lii.dwTime);
                return (int)(elapsedMs / 1000u);
            }
            catch
            {
                return 0;
            }
        }

        public static bool IsCurrentDesktopUnlocked()
        {
            IntPtr desktop = IntPtr.Zero;
            try
            {
                desktop = OpenInputDesktop(0, false, DESKTOP_READOBJECTS);
                return desktop != IntPtr.Zero;
            }
            catch
            {
                return true;
            }
            finally
            {
                if (desktop != IntPtr.Zero)
                {
                    CloseDesktop(desktop);
                }
            }
        }
    }
}
