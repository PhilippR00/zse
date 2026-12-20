using System;
using System.Diagnostics;
using System.IO;

namespace ZSE.Launcher.Core
{
    public interface IGameProcessChecker
    {
        bool IsGameRunning(string gameExecutablePath);
        bool IsSteamRunning();
    }

    /// <summary>
    /// Checks whether the ZSE game executable or Steam client is currently running on Windows.
    /// All Process instances are disposed safely; access-denied errors are handled gracefully.
    /// </summary>
    public sealed class SystemGameProcessChecker : IGameProcessChecker
    {
        public const string DefaultGameProcessName = "zse";
        public const string SteamProcessName = "steam";

        public bool IsGameRunning(string gameExecutablePath)
        {
            string processName = DefaultGameProcessName;
            string? expectedFullPath = null;

            if (!string.IsNullOrWhiteSpace(gameExecutablePath))
            {
                string fileNameWithoutExt = Path.GetFileNameWithoutExtension(gameExecutablePath);
                if (!string.IsNullOrWhiteSpace(fileNameWithoutExt))
                {
                    processName = fileNameWithoutExt;
                }

                try
                {
                    expectedFullPath = Path.GetFullPath(gameExecutablePath);
                }
                catch
                {
                    expectedFullPath = null;
                }
            }

            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(processName);
            }
            catch
            {
                return false;
            }

            bool found = false;
            foreach (Process proc in processes)
            {
                using (proc)
                {
                    if (found)
                    {
                        continue;
                    }

                    if (proc.HasExited)
                    {
                        continue;
                    }

                    if (string.IsNullOrEmpty(expectedFullPath))
                    {
                        found = true;
                        continue;
                    }

                    try
                    {
                        string? mainModulePath = proc.MainModule?.FileName;
                        if (string.IsNullOrWhiteSpace(mainModulePath))
                        {
                            found = true;
                        }
                        else if (string.Equals(Path.GetFullPath(mainModulePath), expectedFullPath, StringComparison.OrdinalIgnoreCase))
                        {
                            found = true;
                        }
                    }
                    catch
                    {
                        // Protected/elevated process with matching name — assume running to avoid file-lock corruption.
                        found = true;
                    }
                }
            }

            return found;
        }

        public bool IsSteamRunning()
        {
            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(SteamProcessName);
            }
            catch
            {
                return false;
            }

            bool running = false;
            foreach (Process proc in processes)
            {
                using (proc)
                {
                    try
                    {
                        if (!running && !proc.HasExited)
                        {
                            running = true;
                        }
                    }
                    catch
                    {
                        running = true;
                    }
                }
            }

            return running;
        }
    }
}
