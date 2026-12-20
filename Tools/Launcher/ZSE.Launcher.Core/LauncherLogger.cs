using System;
using System.IO;
using System.Text;

namespace ZSE.Launcher.Core
{
    /// <summary>
    /// Thread-safe append-only diagnostic logger writing to &lt;installRoot&gt;\launcher.log.
    /// Automatically rotates once above 512 KB and never throws on I/O errors.
    /// </summary>
    public sealed class LauncherLogger
    {
        public const string LogFileName = "launcher.log";
        private const long MaxLogBytes = 512L * 1024L;

        private readonly object _lock = new object();
        private readonly string _logFilePath;

        public string LogFilePath => _logFilePath;

        public LauncherLogger(string installRoot)
        {
            _logFilePath = Path.Combine(installRoot, LogFileName);
        }

        public void Info(string message) => Write("INFO", message);
        public void Warn(string message) => Write("WARN", message);

        public void Error(string message, Exception? ex = null)
        {
            string full = ex == null ? message : $"{message}{Environment.NewLine}{ex}";
            Write("ERROR", full);
        }

        private void Write(string level, string message)
        {
            try
            {
                lock (_lock)
                {
                    string? dir = Path.GetDirectoryName(_logFilePath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    if (File.Exists(_logFilePath) && new FileInfo(_logFilePath).Length > MaxLogBytes)
                    {
                        string backup = _logFilePath + ".1";
                        File.Move(_logFilePath, backup, overwrite: true);
                    }

                    string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}{Environment.NewLine}";
                    File.AppendAllText(_logFilePath, line, new UTF8Encoding(false));
                }
            }
            catch
            {
                // Logging must never crash launcher operations.
            }
        }
    }
}
