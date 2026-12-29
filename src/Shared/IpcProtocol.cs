using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading.Tasks;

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
        public const string EmergencyPing = "EMERGENCY_PING";
        public const string CancelEmergency = "CANCEL_EMERGENCY";
        public const string CompleteEmergency = "COMPLETE_EMERGENCY";
        public const string SwitchUser = "SWITCH_USER";
    }

    public class IpcRequest
    {
        public int ProtocolVersion { get; set; }
        public string Action { get; set; }
        public int TargetSeconds { get; set; }
        public string ClockMode { get; set; }
        public int CustomFocusMinutes { get; set; }
        public int CustomBreakMinutes { get; set; }
        public AppConfig Config { get; set; }
        public int IdleSeconds { get; set; }
        public bool DesktopUnlocked { get; set; }
        public bool MediaPlaying { get; set; }
        public string ConfirmPhrase { get; set; }
        public bool IncludeHistory { get; set; }
        public bool IncludeConfig { get; set; }

        public IpcRequest()
        {
            ProtocolVersion = 2;
            Action = "";
            ClockMode = ClockModes.Continuous;
            ConfirmPhrase = "";
            IncludeConfig = true;
        }
    }

    public class IpcResponse
    {
        public bool Ok { get; set; }
        public string Message { get; set; }
        public LockState State { get; set; }
        public AppConfig Config { get; set; }
        public List<StudyHistoryEntry> History { get; set; }

        public IpcResponse()
        {
            Ok = false;
            Message = "";
        }
    }

    public static class PipeFraming
    {
        public const int MaxMessageBytes = 64 * 1024; // 64 KB 防 OOM 上限

        public static string ReadBoundedLineWithTimeout(Stream stream, int maxBytes, int timeoutMs)
        {
            MemoryStream buffer = new MemoryStream();
            byte[] chunk = new byte[4096];
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);

            while (true)
            {
                int remainingMs = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (remainingMs <= 0)
                {
                    throw new TimeoutException("Pipe read timed out.");
                }

                Task<int> readTask = stream.ReadAsync(chunk, 0, chunk.Length);
                if (!readTask.Wait(remainingMs))
                {
                    throw new TimeoutException("Pipe read timed out.");
                }

                int read = readTask.Result;
                if (read <= 0)
                {
                    break;
                }

                for (int i = 0; i < read; i++)
                {
                    byte b = chunk[i];
                    if (b == (byte)'\n')
                    {
                        return Encoding.UTF8.GetString(buffer.ToArray());
                    }
                    if (b == (byte)'\r')
                    {
                        continue;
                    }
                    if (buffer.Length >= maxBytes)
                    {
                        throw new InvalidDataException("IPC payload exceeded maximum allowed length.");
                    }
                    buffer.WriteByte(b);
                }
            }

            return Encoding.UTF8.GetString(buffer.ToArray());
        }

        public static void WriteLineWithTimeout(Stream stream, string json, int timeoutMs)
        {
            byte[] bytes = Encoding.UTF8.GetBytes((json ?? "") + "\n");
            if (bytes.Length > MaxMessageBytes * 4)
            {
                throw new InvalidDataException("Response payload too large.");
            }

            Task writeTask = stream.WriteAsync(bytes, 0, bytes.Length);
            if (!writeTask.Wait(timeoutMs))
            {
                throw new TimeoutException("Pipe write timed out.");
            }
            stream.Flush();
        }
    }

    public static class IpcClient
    {
        public static IpcResponse Send(IpcRequest request, int timeoutMs)
        {
            bool zh = Strings.ResolveIsChinese(UiLanguages.Auto);
            try
            {
                using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", StudyPaths.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
                {
                    pipe.Connect(timeoutMs);
                    string payload = JsonStorage.Serialize(request);
                    PipeFraming.WriteLineWithTimeout(pipe, payload, timeoutMs);

                    string line = PipeFraming.ReadBoundedLineWithTimeout(pipe, PipeFraming.MaxMessageBytes * 4, timeoutMs);
                    if (string.IsNullOrEmpty(line))
                    {
                        return new IpcResponse
                        {
                            Ok = false,
                            Message = Strings.T(zh, "服務未回傳資料。", "No response received from StudyLockService.")
                        };
                    }
                    return JsonStorage.Deserialize<IpcResponse>(line);
                }
            }
            catch (TimeoutException)
            {
                return new IpcResponse
                {
                    Ok = false,
                    Message = Strings.T(
                        zh,
                        "連線至 StudyLockService 逾時，請確認系統服務已安裝並啟動。",
                        "Connection to StudyLockService timed out. Please ensure the service is running."
                    )
                };
            }
            catch (Exception ex)
            {
                return new IpcResponse
                {
                    Ok = false,
                    Message = Strings.T(zh, "無法連線至 StudyLockService：", "Cannot connect to StudyLockService: ") + ex.Message
                };
            }
        }
    }
}
