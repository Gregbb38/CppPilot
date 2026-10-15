using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace CppPilot
{
    internal static class CppPilotLog
    {
        private const int RetainedLogDays = 14;
        private const int DiagnosticLineCount = 250;
        private const long MaximumLogBytes = 5 * 1024 * 1024;
        private static readonly object SyncRoot = new object();
        // Settable so the regression tests never write into the user's real log.
        internal static string LogDirectory { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CppPilot",
            "logs");

        public static string CurrentLogPath => Path.Combine(
            LogDirectory,
            "cpppilot-" + DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");

        public static void Info(string message)
        {
            Write("INFO", message, null);
        }

        public static void Error(string message, Exception exception)
        {
            Write("ERROR", message, exception);
        }

        public static string CreateDiagnosticReport()
        {
            var report = new StringBuilder();
            report.AppendLine("CppPilot diagnostic information");
            report.AppendLine("Generated: " + DateTime.Now.ToString("O", CultureInfo.InvariantCulture));
            report.AppendLine("Extension: " + GetExtensionVersion());
            report.AppendLine("Runtime: " + Environment.Version);
            report.AppendLine("OS: " + Environment.OSVersion);
            report.AppendLine("64-bit process: " + Environment.Is64BitProcess);
            report.AppendLine("Log: " + CurrentLogPath);
            report.AppendLine();
            report.AppendLine("Recent log entries:");

            try
            {
                lock (SyncRoot)
                {
                    if (!File.Exists(CurrentLogPath))
                    {
                        report.AppendLine("(no log entries)");
                        return report.ToString();
                    }

                    foreach (var line in ReadLastLines(CurrentLogPath, DiagnosticLineCount))
                    {
                        report.AppendLine(line);
                    }
                }
            }
            catch (Exception exception)
            {
                report.AppendLine("(log unavailable: " + exception.Message + ")");
            }

            return report.ToString();
        }

        public static void Clear()
        {
            lock (SyncRoot)
            {
                if (!Directory.Exists(LogDirectory))
                {
                    return;
                }

                foreach (var file in Directory.EnumerateFiles(LogDirectory, "cpppilot-*.log"))
                {
                    try
                    {
                        File.Delete(file);
                    }
                    catch
                    {
                        // A log in use can be removed the next time local data is cleared.
                    }
                }
            }
        }

        private static void Write(string level, string message, Exception? exception)
        {
            try
            {
                lock (SyncRoot)
                {
                    Directory.CreateDirectory(LogDirectory);
                    LimitCurrentLogSize();
                    var entry = new StringBuilder()
                        .Append(DateTime.Now.ToString("O", CultureInfo.InvariantCulture))
                        .Append(" [")
                        .Append(level)
                        .Append("] ")
                        .AppendLine(message ?? string.Empty);
                    if (exception != null)
                    {
                        entry.AppendLine(exception.ToString());
                    }

                    File.AppendAllText(CurrentLogPath, entry.ToString(), Encoding.UTF8);
                    DeleteExpiredLogs();
                }
            }
            catch
            {
                // Logging is a safety boundary and must never affect Visual Studio.
            }
        }

        private static string GetExtensionVersion()
        {
            return typeof(CppPilotLog).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion
                ?? typeof(CppPilotLog).Assembly.GetName().Version?.ToString()
                ?? "unknown";
        }

        private static IEnumerable<string> ReadLastLines(string path, int maximumLines)
        {
            var queue = new Queue<string>(maximumLines);
            foreach (var line in File.ReadLines(path))
            {
                if (queue.Count == maximumLines)
                {
                    queue.Dequeue();
                }

                queue.Enqueue(line);
            }

            return queue;
        }

        private static void DeleteExpiredLogs()
        {
            var cutoff = DateTime.UtcNow.AddDays(-RetainedLogDays);
            foreach (var file in Directory.EnumerateFiles(LogDirectory, "cpppilot-*.log"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < cutoff)
                    {
                        File.Delete(file);
                    }
                }
                catch
                {
                    // A locked old log can be retried during a later write.
                }
            }
        }

        private static void LimitCurrentLogSize()
        {
            if (!File.Exists(CurrentLogPath)
                || new FileInfo(CurrentLogPath).Length <= MaximumLogBytes)
            {
                return;
            }

            File.WriteAllText(
                CurrentLogPath,
                "CppPilot log was truncated after reaching the 5 MB safety limit."
                    + Environment.NewLine,
                Encoding.UTF8);
        }
    }
}
