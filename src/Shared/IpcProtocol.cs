using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace StudyLock.Shared
{
    public static class IpcActions
    {
        public const string GetStatus = "GET_STATUS";
        public const string StartLock = "START_LOCK";
        public const string UpdateConfig = "UPDATE_CONFIG";
        public const string Heartbeat = "HEARTBEAT";
        public const string SkipBreak = "SKIP_BREAK";
        public const string StartEmergency = "START_EMERGENCY";
        public const string CancelEmergency = "CANCEL_EMERGENCY";
        public const string CompleteEmergency = "COMPLETE_EMERGENCY";
        public const string SwitchUser = "SWITCH_USER";
    }

    public class IpcRequest
    {
        public string Action { get; set; }
        public int TargetSeconds { get; set; }
        public string ClockMode { get; set; }
        public int CustomFocusMinutes { get; set; }
        public int CustomBreakMinutes { get; set; }
        public AppConfig Config { get; set; }
        public int IdleSeconds { get; set; }
        public bool DesktopUnlocked { get; set; }
        public bool MediaPlaying { get; set; }
        public bool EmergencyDialogOpen { get; set; }
        public bool IncludeHistory { get; set; }

        public IpcRequest()
        {
            Action = "";
            ClockMode = ClockModes.Continuous;
        }
    }

    public class IpcResponse
    {
        public bool Ok { get; set; }
        public string Message { get; set; }
        public LockState State { get; set; }
        public AppConfig Config { get; set; }
        public List<StudyHistoryEntry> History { get; set; }
        public string ServerTimeIso { get; set; }

        public IpcResponse()
        {
            Ok = false;
            Message = "";
            ServerTimeIso = "";
        }
    }

    public static class IpcClient
    {
        public static IpcResponse Send(IpcRequest request, int timeoutMs)
        {
            try
            {
                using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", StudyPaths.PipeName, PipeDirection.InOut, PipeOptions.None))
                {
                    pipe.Connect(timeoutMs);
                    using (StreamWriter writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true))
                    using (StreamReader reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true))
                    {
                        writer.AutoFlush = true;
                        writer.WriteLine(JsonStorage.Serialize(request));
                        string line = reader.ReadLine();
                        if (string.IsNullOrEmpty(line))
                        {
                            return new IpcResponse { Ok = false, Message = "服務未回傳資料。" };
                        }
                        return JsonStorage.Deserialize<IpcResponse>(line);
                    }
                }
            }
            catch (TimeoutException)
            {
                return new IpcResponse { Ok = false, Message = "無法連線至 StudyLockService（逾時），請確認服務已啟動。" };
            }
            catch (Exception ex)
            {
                return new IpcResponse { Ok = false, Message = "無法連線至 StudyLockService：" + ex.Message };
            }
        }
    }
}
