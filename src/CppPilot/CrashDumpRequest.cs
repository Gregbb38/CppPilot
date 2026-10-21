using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CppPilot
{
    // The debugger symbol settings before a dump session, saved in the preferences.
    public sealed class CrashDumpSymbolBackup
    {
        public string? Path { get; set; }
        public string? State { get; set; }
        public int ProcessId { get; set; }
        // Visual Studio's settings root: each version and hive has its own symbol settings.
        public string? RegistryRoot { get; set; }
    }

    // A crash dump to open in the native debugger, with the folders that hold its symbols.
    internal sealed class CrashDumpRequest
    {
        internal static readonly string[] DumpExtensions = { ".dmp", ".mdmp", ".hdmp" };

        internal CrashDumpRequest(string dumpPath, IReadOnlyList<string> symbolFolders)
        {
            DumpPath = dumpPath;
            SymbolFolders = symbolFolders;
        }

        internal string DumpPath { get; }

        internal IReadOnlyList<string> SymbolFolders { get; }

        // "dump" or "dump|folder;folder", for the command argument used by automation.
        internal static CrashDumpRequest Parse(string argument)
        {
            var parts = (argument ?? string.Empty).Split(new[] { '|' }, 2);
            return new CrashDumpRequest(
                Unquote(parts[0]),
                parts.Length > 1 ? SplitFolders(parts[1]) : Array.Empty<string>());
        }

        // Folders separated by ';' or line breaks, without quotes, duplicates, or blanks.
        internal static IReadOnlyList<string> SplitFolders(string? text)
        {
            return (text ?? string.Empty)
                .Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(Unquote)
                .Where(folder => folder.Length > 0)
                .Select(folder => folder.TrimEnd('\\', '/').Length == 0 ? folder : folder.TrimEnd('\\', '/'))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        // The English message to show, or null when the request can be opened.
        internal string? Validate(Func<string, bool> fileExists, Func<string, bool> directoryExists)
        {
            if (DumpPath.Length == 0)
            {
                return "Choose the crash dump file to analyze.";
            }
            if (!Path.IsPathRooted(DumpPath) || !fileExists(DumpPath))
            {
                return "The crash dump file does not exist.";
            }
            if (!DumpExtensions.Contains(Path.GetExtension(DumpPath), StringComparer.OrdinalIgnoreCase))
            {
                return "Choose a crash dump file (.dmp, .mdmp, or .hdmp).";
            }
            var missing = SymbolFolders.FirstOrDefault(folder => !Path.IsPathRooted(folder) || !directoryExists(folder));
            return missing == null ? null : "A symbol folder does not exist: " + missing;
        }

        // The requested folders first and enabled, then the existing entries with their own
        // enabled state. Visual Studio keeps one '1' or '0' per symbol path entry.
        internal static (string Path, string State) CombineSymbolSettings(
            IEnumerable<string> folders, string? existingPath, string? existingState)
        {
            var entries = new List<(string Entry, char Enabled)>();
            foreach (var folder in folders)
            {
                Add(entries, folder, '1');
            }
            var existing = (existingPath ?? string.Empty).Split(';');
            for (var index = 0; index < existing.Length; index++)
            {
                var enabled = existingState != null && index < existingState.Length ? existingState[index] : '1';
                Add(entries, existing[index], enabled);
            }
            return (string.Join(";", entries.Select(entry => entry.Entry)),
                new string(entries.Select(entry => entry.Enabled).ToArray()));
        }

        private static void Add(List<(string Entry, char Enabled)> entries, string entry, char enabled)
        {
            var trimmed = entry.Trim();
            if (trimmed.Length > 0 && !entries.Any(existing => string.Equals(existing.Entry, trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                entries.Add((trimmed, enabled));
            }
        }

        // Translates a Validate message; "Text: detail" keeps the detail (a path) unchanged.
        internal static string Localize(string message)
        {
            var separator = message.IndexOf(": ", StringComparison.Ordinal);
            return separator < 0
                ? CppPilotLocalizer.Text(message)
                : CppPilotLocalizer.Text(message.Substring(0, separator)) + message.Substring(separator);
        }

        // The symbol settings saved by an instance that may have ended during a dump session.
        internal static bool ShouldRestoreInterruptedSession(
            CrashDumpSymbolBackup backup, int currentProcessId, string currentRegistryRoot, Func<int, bool> isRunning)
        {
            return backup.ProcessId != currentProcessId
                && string.Equals(backup.RegistryRoot, currentRegistryRoot, StringComparison.OrdinalIgnoreCase)
                && !isRunning(backup.ProcessId);
        }

        private static string Unquote(string value)
        {
            return value.Trim().Trim('"').Trim();
        }
    }
}
