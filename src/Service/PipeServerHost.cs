using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using StudyLock.Shared;

namespace StudyLock.Service
{
    public class PipeServerHost : IDisposable
    {
        private const int MaxConcurrentClients = 16;
        private const int ReadWriteTimeoutMs = 2500;

        private readonly ServiceControllerCore _core;
        private readonly ServiceLogger _logger;
        private readonly SemaphoreSlim _concurrencyGate = new SemaphoreSlim(MaxConcurrentClients, MaxConcurrentClients);
        private Thread _acceptThread;
        private volatile bool _stopping;

        public PipeServerHost(ServiceControllerCore core, ServiceLogger logger)
        {
            _core = core;
            _logger = logger;
        }

        public void Start()
        {
            _stopping = false;
            _acceptThread = new Thread(AcceptLoop);
            _acceptThread.IsBackground = true;
            _acceptThread.Name = "StudyLockPipeAcceptThread";
            _acceptThread.Start();
        }

        public void Stop()
        {
            _stopping = true;
            try
            {
                using (NamedPipeClientStream wake = new NamedPipeClientStream(".", StudyPaths.PipeName, PipeDirection.InOut))
                {
                    wake.Connect(150);
                }
            }
            catch { }

            if (_acceptThread != null && _acceptThread.IsAlive)
            {
                _acceptThread.Join(1500);
            }
        }

        private void AcceptLoop()
        {
            PipeSecurity security = CreateHardenedPipeSecurity();

            while (!_stopping)
            {
                NamedPipeServerStream server = null;
                try
                {
                    server = new NamedPipeServerStream(
                        StudyPaths.PipeName,
                        PipeDirection.InOut,
                        MaxConcurrentClients,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous,
                        4096,
                        4096,
                        security
                    );

                    server.WaitForConnection();
                    if (_stopping)
                    {
                        server.Dispose();
                        break;
                    }

                    if (!_concurrencyGate.Wait(500))
                    {
                        if (_logger != null) _logger.Warn("Pipe concurrency limit reached; dropping excess client connection.");
                        server.Dispose();
                        continue;
                    }

                    NamedPipeServerStream accepted = server;
                    server = null;
                    Task.Run(delegate { HandleClientSafe(accepted); });
                }
                catch (Exception ex)
                {
                    if (server != null)
                    {
                        try { server.Dispose(); } catch { }
                    }
                    if (!_stopping)
                    {
                        if (_logger != null) _logger.Error("Pipe accept loop error: " + ex.Message);
                        Thread.Sleep(400);
                    }
                }
            }
        }

        private static PipeSecurity CreateHardenedPipeSecurity()
        {
            PipeSecurity ps = new PipeSecurity();

            // 明確拒絕遠端網路 SMB 連線（S-1-5-2 NetworkSid）
            ps.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Deny));

            ps.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Allow));

            ps.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Allow));

            ps.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                PipeAccessRights.ReadWrite,
                AccessControlType.Allow));

            return ps;
        }

        private void HandleClientSafe(NamedPipeServerStream pipe)
        {
            int disconnectSessionAfterReply = -1;
            try
            {
                using (pipe)
                {
                    string rawLine = PipeFraming.ReadBoundedLineWithTimeout(pipe, PipeFraming.MaxMessageBytes, ReadWriteTimeoutMs);
                    if (string.IsNullOrWhiteSpace(rawLine)) return;

                    CallerContext caller = InspectCaller(pipe);
                    IpcRequest req = JsonStorage.Deserialize<IpcRequest>(rawLine);
                    IpcResponse resp = _core.HandleRequest(req, caller, DateTime.Now, DateTime.UtcNow, out disconnectSessionAfterReply);
                    PipeFraming.WriteLineWithTimeout(pipe, JsonStorage.Serialize(resp), ReadWriteTimeoutMs);
                }
            }
            catch (TimeoutException)
            {
                if (_logger != null) _logger.Warn("Timed out reading/writing IPC client stream.");
            }
            catch (InvalidDataException ex)
            {
                if (_logger != null) _logger.Warn("Rejected oversized/malformed IPC payload: " + ex.Message);
            }
            catch (Exception ex)
            {
                if (_logger != null) _logger.Error("IPC client handling error: " + ex.Message);
            }
            finally
            {
                _concurrencyGate.Release();
            }

            if (disconnectSessionAfterReply > 0)
            {
                Thread.Sleep(250);
                Win32Interop.DisconnectSession(disconnectSessionAfterReply);
            }
        }

        private static CallerContext InspectCaller(NamedPipeServerStream pipe)
        {
            CallerContext ctx = new CallerContext();

            try
            {
                uint clientPid;
                if (Win32Interop.GetNamedPipeClientProcessId(pipe.SafePipeHandle, out clientPid) && clientPid > 0)
                {
                    string exePath;
                    if (Win32Interop.TryGetProcessImagePath((int)clientPid, out exePath))
                    {
                        ctx.ProcessImagePath = exePath;
                    }
                    try
                    {
                        using (Process p = Process.GetProcessById((int)clientPid))
                        {
                            ctx.SessionId = p.SessionId;
                        }
                    }
                    catch { }
                }
            }
            catch { }

            try
            {
                pipe.RunAsClient(delegate
                {
                    using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    {
                        if (id != null)
                        {
                            if (id.User != null)
                            {
                                ctx.UserSid = id.User.Value;
                            }
                            ctx.ShortUserName = ExtractShortAccountName(id.Name);
                            WindowsPrincipal wp = new WindowsPrincipal(id);
                            ctx.IsElevatedAdmin = wp.IsInRole(WindowsBuiltInRole.Administrator);
                        }
                    }
                });
            }
            catch { }

            return ctx;
        }

        private static string ExtractShortAccountName(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return "";
            int slash = fullName.LastIndexOf('\\');
            if (slash >= 0 && slash + 1 < fullName.Length)
            {
                return fullName.Substring(slash + 1);
            }
            return fullName;
        }

        public void Dispose()
        {
            Stop();
            _concurrencyGate.Dispose();
        }
    }
}
