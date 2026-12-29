using System;
using System.IO;
using System.Text;

namespace StudyLock.Service
{
    public class ServiceLogger
    {
        private readonly object _logLock = new object();
        private readonly string _logPath;
        private readonly long _maxBytes;

        public ServiceLogger(string logPath, long maxBytes = 2 * 1024 * 1024)
        {
            _logPath = logPath;
            _maxBytes = maxBytes < 64 * 1024 ? 64 * 1024 : maxBytes;
        }

        public void Info(string message)
        {
            Write("INFO", message);
        }

        public void Warn(string message)
        {
            Write("WARN", message);
        }

        public void Error(string message)
        {
            Write("ERROR", message);
        }

        private void Write(string level, string message)
        {
            lock (_logLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(_logPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    if (File.Exists(_logPath))
                    {
                        FileInfo fi = new FileInfo(_logPath);
                        if (fi.Length >= _maxBytes)
                        {
                            string archive = _logPath + ".1";
                            if (File.Exists(archive)) File.Delete(archive);
                            File.Move(_logPath, archive);
                        }
                    }

                    string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] {2}{3}", DateTime.Now, level, message, Environment.NewLine);
                    File.AppendAllText(_logPath, line, Encoding.UTF8);
                }
                catch
                {
                    // Logger 本身不可拋出例外中斷服務
                }
            }
        }
    }
}
