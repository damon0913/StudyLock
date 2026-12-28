using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace StudyLock.Shared
{
    /// <summary>
    /// 偵測使用者是否正於 Study 帳戶觀看教學影片（如 YouTube 瀏覽器播放或全螢幕播放器）。
    /// 結合 Windows Core Audio 實時音訊輸出電平與全螢幕影片視窗偵測，並提供 5 秒防抖保留期。
    /// </summary>
    public class MediaDetector
    {
        private static readonly HashSet<string> MediaHostProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome",
            "msedge",
            "firefox",
            "brave",
            "opera",
            "vivaldi",
            "arc",
            "vlc",
            "potplayermini64",
            "potplayermini",
            "mpc-hc64",
            "mpc-be64",
            "mpv",
            "video.ui",
            "wmplayer",
            "microsoft.media.player"
        };

        private DateTime _lastActiveMediaUtc = DateTime.MinValue;

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport]
        [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation
        {
            [PreserveSig]
            int GetPeakValue(out float pfPeak);
        }

        private const int ERender = 0;
        private const int EMultimedia = 1;
        private const int ClsCtxAll = 23;
        private const uint MonitorDefaultToNearest = 2;
        private static readonly Guid IidAudioMeterInformation = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");

        public bool IsMediaActivelyPlaying()
        {
            bool detectedNow = HasActiveAudioPeak() || IsFullscreenMediaPlayerActive();
            DateTime nowUtc = DateTime.UtcNow;

            if (detectedNow)
            {
                _lastActiveMediaUtc = nowUtc;
                return true;
            }

            // 教學講者語句間短暫停頓（5 秒內）保持視為播放中，避免狀態閃爍
            if (_lastActiveMediaUtc != DateTime.MinValue && (nowUtc - _lastActiveMediaUtc).TotalSeconds <= 5.0)
            {
                return true;
            }

            return false;
        }

        public static bool TryGetAudioPeak(out float peak, out string error)
        {
            peak = 0f;
            error = "";
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            object meterObj = null;

            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                int hr = enumerator.GetDefaultAudioEndpoint(ERender, EMultimedia, out device);
                if (hr != 0 || device == null)
                {
                    error = "GetDefaultAudioEndpoint failed hr=0x" + hr.ToString("X8");
                    return false;
                }

                Guid iid = IidAudioMeterInformation;
                hr = device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out meterObj);
                if (hr != 0 || meterObj == null)
                {
                    error = "Activate IAudioMeterInformation failed hr=0x" + hr.ToString("X8");
                    return false;
                }

                IAudioMeterInformation meter = (IAudioMeterInformation)meterObj;
                hr = meter.GetPeakValue(out peak);
                if (hr != 0)
                {
                    error = "GetPeakValue failed hr=0x" + hr.ToString("X8");
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
            finally
            {
                if (meterObj != null && Marshal.IsComObject(meterObj)) Marshal.ReleaseComObject(meterObj);
                if (device != null && Marshal.IsComObject(device)) Marshal.ReleaseComObject(device);
                if (enumerator != null && Marshal.IsComObject(enumerator)) Marshal.ReleaseComObject(enumerator);
            }
        }

        public static bool HasActiveAudioPeak()
        {
            float peak;
            string error;
            return TryGetAudioPeak(out peak, out error) && peak > 0.001f;
        }

        public static bool IsFullscreenMediaPlayerActive()
        {
            try
            {
                IntPtr fg = Win32Interop.GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;

                uint pid;
                Win32Interop.GetWindowThreadProcessId(fg, out pid);
                if (pid == 0) return false;

                string procName = "";
                using (Process p = Process.GetProcessById((int)pid))
                {
                    procName = p.ProcessName;
                }

                if (!MediaHostProcesses.Contains(procName))
                {
                    return false;
                }

                Win32Interop.RECT winRect;
                if (!Win32Interop.GetWindowRect(fg, out winRect)) return false;

                IntPtr hMonitor = Win32Interop.MonitorFromWindow(fg, MonitorDefaultToNearest);
                if (hMonitor == IntPtr.Zero) return false;

                Win32Interop.MONITORINFO mi = new Win32Interop.MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(Win32Interop.MONITORINFO));
                if (!Win32Interop.GetMonitorInfo(hMonitor, ref mi)) return false;

                int winW = winRect.Right - winRect.Left;
                int winH = winRect.Bottom - winRect.Top;
                int monW = mi.rcMonitor.Right - mi.rcMonitor.Left;
                int monH = mi.rcMonitor.Bottom - mi.rcMonitor.Top;

                if (monW <= 0 || monH <= 0) return false;
                return winW >= (int)(monW * 0.98) && winH >= (int)(monH * 0.98);
            }
            catch
            {
                return false;
            }
        }
    }
}
