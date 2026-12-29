using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace StudyLock.Shared
{
    /// <summary>
    /// 精準偵測目前互動使用者工作階段（Study Session）內是否有應用程式正播放音訊（如 YouTube 教學片）。
    /// 採用 Windows Core Audio IAudioSessionManager2 逐個音訊工作階段檢查：
    /// 1. 嚴格過濾 session 狀態必須為 AudioSessionStateActive (1) 且非系統提示音
    /// 2. 嚴格檢查發聲進程之 SessionId 必須等於目前 Study 使用者之 SessionId（主帳戶背景播歌絕不串音）
    /// 3. 檢查該音訊工作階段之實時輸出峰值 > 0.001f（一旦暫停 YouTube，即使全螢幕或隱藏工作列亦於 5 秒防抖後立即恢復嚴格防掛機）
    /// </summary>
    public class MediaDetector
    {
        private DateTime _lastActiveMediaUtc = DateTime.MinValue;
        private readonly double _holdoverSeconds;

        public MediaDetector() : this(5.0)
        {
        }

        public MediaDetector(double holdoverSeconds)
        {
            _holdoverSeconds = holdoverSeconds < 0 ? 0 : holdoverSeconds;
        }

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
        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            // IAudioSessionManager base methods
            [PreserveSig]
            int GetAudioSessionControl(IntPtr audioSessionGuid, uint streamFlags, IntPtr sessionControl);
            [PreserveSig]
            int GetSimpleAudioVolume(IntPtr audioSessionGuid, uint streamFlags, IntPtr audioVolume);

            // IAudioSessionManager2 methods
            [PreserveSig]
            int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
        }

        [ComImport]
        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig]
            int GetCount(out int sessionCount);
            [PreserveSig]
            int GetSession(int sessionIndex, [MarshalAs(UnmanagedType.IUnknown)] out object sessionControl);
        }

        [ComImport]
        [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            // IAudioSessionControl base methods (9 slots)
            [PreserveSig]
            int GetState(out int pRetVal);
            [PreserveSig]
            int GetDisplayName(out IntPtr pRetVal);
            [PreserveSig]
            int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, IntPtr eventContext);
            [PreserveSig]
            int GetIconPath(out IntPtr pRetVal);
            [PreserveSig]
            int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, IntPtr eventContext);
            [PreserveSig]
            int GetGroupingParam(out Guid pRetVal);
            [PreserveSig]
            int SetGroupingParam(ref Guid overrideGuid, IntPtr eventContext);
            [PreserveSig]
            int RegisterAudioSessionNotification(IntPtr newNotifications);
            [PreserveSig]
            int UnregisterAudioSessionNotification(IntPtr newNotifications);

            // IAudioSessionControl2 methods
            [PreserveSig]
            int GetSessionIdentifier(out IntPtr pRetVal);
            [PreserveSig]
            int GetSessionInstanceIdentifier(out IntPtr pRetVal);
            [PreserveSig]
            int GetProcessId(out uint pRetVal);
            [PreserveSig]
            int IsSystemSoundsSession();
            [PreserveSig]
            int SetDuckingPreference(bool optOut);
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
        private const int AudioSessionStateActive = 1;
        private static readonly Guid IidAudioSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

        public bool EvaluateWithHoldover(bool detectedNow, DateTime nowUtc)
        {
            if (detectedNow)
            {
                _lastActiveMediaUtc = nowUtc;
                return true;
            }

            if (_lastActiveMediaUtc != DateTime.MinValue && (nowUtc - _lastActiveMediaUtc).TotalSeconds <= _holdoverSeconds)
            {
                return true;
            }

            return false;
        }

        public bool IsMediaActivelyPlaying()
        {
            float peak;
            int inspected;
            string err;
            bool detectedNow = TryGetCurrentSessionAudioPeak(out peak, out inspected, out err) && peak > 0.001f;
            return EvaluateWithHoldover(detectedNow, DateTime.UtcNow);
        }

        public static bool TryGetCurrentSessionAudioPeak(out float maxPeak, out int inspectedSessions, out string error)
        {
            maxPeak = 0f;
            inspectedSessions = 0;
            error = "";

            int currentSessionId;
            try
            {
                using (Process self = Process.GetCurrentProcess())
                {
                    currentSessionId = self.SessionId;
                }
            }
            catch (Exception ex)
            {
                error = "Failed to determine current process SessionId: " + ex.Message;
                return false;
            }

            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            object mgrObj = null;
            IAudioSessionEnumerator sessionEnum = null;

            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                int hr = enumerator.GetDefaultAudioEndpoint(ERender, EMultimedia, out device);
                if (hr != 0 || device == null)
                {
                    error = "GetDefaultAudioEndpoint failed hr=0x" + hr.ToString("X8");
                    return false;
                }

                Guid iidMgr = IidAudioSessionManager2;
                hr = device.Activate(ref iidMgr, ClsCtxAll, IntPtr.Zero, out mgrObj);
                if (hr != 0 || mgrObj == null)
                {
                    error = "Activate IAudioSessionManager2 failed hr=0x" + hr.ToString("X8");
                    return false;
                }

                IAudioSessionManager2 mgr = (IAudioSessionManager2)mgrObj;
                hr = mgr.GetSessionEnumerator(out sessionEnum);
                if (hr != 0 || sessionEnum == null)
                {
                    error = "GetSessionEnumerator failed hr=0x" + hr.ToString("X8");
                    return false;
                }

                int count = 0;
                hr = sessionEnum.GetCount(out count);
                if (hr != 0)
                {
                    error = "IAudioSessionEnumerator.GetCount failed hr=0x" + hr.ToString("X8");
                    return false;
                }

                inspectedSessions = count;

                for (int i = 0; i < count; i++)
                {
                    object rawSession = null;
                    try
                    {
                        if (sessionEnum.GetSession(i, out rawSession) != 0 || rawSession == null)
                        {
                            continue;
                        }

                        IAudioSessionControl2 ctrl2 = rawSession as IAudioSessionControl2;
                        if (ctrl2 == null) continue;

                        // S_OK (0) = 系統音效，忽略
                        if (ctrl2.IsSystemSoundsSession() == 0) continue;

                        int state = 0;
                        if (ctrl2.GetState(out state) != 0 || state != AudioSessionStateActive)
                        {
                            continue;
                        }

                        uint pid = 0;
                        if (ctrl2.GetProcessId(out pid) != 0 || pid == 0)
                        {
                            continue;
                        }

                        int procSessionId = -1;
                        try
                        {
                            using (Process p = Process.GetProcessById((int)pid))
                            {
                                procSessionId = p.SessionId;
                            }
                        }
                        catch
                        {
                            continue;
                        }

                        // 嚴格只計算目前登入使用者自己 Session 內嘅音訊，徹底隔絕主帳戶背景播歌！
                        if (procSessionId != currentSessionId)
                        {
                            continue;
                        }

                        IAudioMeterInformation meter = rawSession as IAudioMeterInformation;
                        if (meter == null) continue;

                        float peak = 0f;
                        if (meter.GetPeakValue(out peak) == 0 && peak > maxPeak)
                        {
                            maxPeak = peak;
                        }
                    }
                    finally
                    {
                        if (rawSession != null && Marshal.IsComObject(rawSession))
                        {
                            Marshal.ReleaseComObject(rawSession);
                        }
                    }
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
                if (sessionEnum != null && Marshal.IsComObject(sessionEnum)) Marshal.ReleaseComObject(sessionEnum);
                if (mgrObj != null && Marshal.IsComObject(mgrObj)) Marshal.ReleaseComObject(mgrObj);
                if (device != null && Marshal.IsComObject(device)) Marshal.ReleaseComObject(device);
                if (enumerator != null && Marshal.IsComObject(enumerator)) Marshal.ReleaseComObject(enumerator);
            }
        }
    }
}
