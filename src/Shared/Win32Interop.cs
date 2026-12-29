using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace StudyLock.Shared
{
    public class WtsSessionInfo
    {
        public int SessionId { get; set; }
        public string UserName { get; set; }
        public int State { get; set; } // 0 = WTSActive
        public bool IsActive { get { return State == 0; } }
    }

    public static class Win32Interop
    {
        private const int WTSUserName = 5;

        public const uint MB_OK = 0x00000000;
        public const uint MB_ICONWARNING = 0x00000030;
        public const uint MB_TOPMOST = 0x00040000;
        public const uint MB_SETFOREGROUND = 0x00010000;

        private const uint DESKTOP_READOBJECTS = 0x0001;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const int FailClosedIdleSeconds = int.MaxValue / 2;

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
        public static extern bool LockWorkStation();

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint clientProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        public static void EnableHighDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = (IntPtr)(-4)
                if (SetProcessDpiAwarenessContext(new IntPtr(-4)))
                {
                    return;
                }
            }
            catch { }

            try { SetProcessDPIAware(); } catch { }
        }

        public static bool TryGetProcessImagePath(int pid, out string fullPath)
        {
            fullPath = "";
            if (pid <= 0) return false;

            IntPtr hProc = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
                if (hProc == IntPtr.Zero) return false;

                StringBuilder sb = new StringBuilder(1024);
                uint capacity = (uint)sb.Capacity;
                if (!QueryFullProcessImageNameW(hProc, 0, sb, ref capacity))
                {
                    return false;
                }

                fullPath = sb.ToString(0, (int)capacity);
                return !string.IsNullOrWhiteSpace(fullPath);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (hProc != IntPtr.Zero)
                {
                    CloseHandle(hProc);
                }
            }
        }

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
                    if (raw.SessionId == 0) continue;

                    string user = QuerySessionString(raw.SessionId, WTSUserName);

                    WtsSessionInfo info = new WtsSessionInfo();
                    info.SessionId = raw.SessionId;
                    info.UserName = user ?? "";
                    info.State = raw.State;
                    list.Add(info);
                }
            }
            catch
            {
                // 回傳已收集清單（Fail-Closed：若無 Study Session 將自動暫停計時）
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
                    return FailClosedIdleSeconds; // Fail-Closed：查詢失敗視為閒置暫停
                }
                uint tickCount = (uint)Environment.TickCount;
                uint elapsedMs = unchecked(tickCount - lii.dwTime);
                return (int)(elapsedMs / 1000u);
            }
            catch
            {
                return FailClosedIdleSeconds;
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
                return false; // Fail-Closed：無法驗證桌面時視為已鎖定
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
