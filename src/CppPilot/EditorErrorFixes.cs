using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CppPilot
{
    // The build errors and warnings the editor's light bulb offers to fix: those of the latest
    // build in the Build output, so IntelliSense errors, which a rebuild cannot verify, are left
    // out. Errors come first.
    internal static class EditorErrorFixes
    {
        internal const int MaximumActionsPerLine = 5;
        private const int MaximumMessageLength = 70;

        internal static IReadOnlyList<BuildDiagnostic> ReadBuildDiagnostics(
            string buildOutput,
            string workingDirectory)
        {
            var errors = new List<BuildDiagnostic>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var error in BuildDiagnostics.ParseNavigable(buildOutput)
                .Concat(BuildDiagnostics.ParseNavigableWarnings(buildOutput)))
            {
                var filePath = TryGetFullPath(error.FilePath, workingDirectory);
                if (filePath == null
                    || !CppSourceFiles.IsSourcePath(filePath)
                    || error.Line < 1
                    || !seen.Add(error.Code + "|" + filePath + "|" + error.Line + "|" + error.Column
                        + "|" + error.Message.Trim()))
                {
                    continue;
                }

                errors.Add(string.Equals(filePath, error.FilePath, StringComparison.Ordinal)
                    ? error
                    : new BuildDiagnostic(filePath, error.Line, error.Column, error.Code,
                        error.Message, error.RawLine));
            }

            return errors;
        }

        // A warning's raw line is the Build output line it was read from.
        internal static bool IsWarning(BuildDiagnostic diagnostic)
        {
            return BuildDiagnostics.ParseNavigableWarnings(diagnostic.RawLine).Count > 0;
        }

        internal static IReadOnlyList<BuildDiagnostic> ForFile(
            IReadOnlyList<BuildDiagnostic> errors,
            string? filePath)
        {
            var fullPath = TryGetFullPath(filePath, string.Empty);
            if (fullPath == null)
            {
                return Array.Empty<BuildDiagnostic>();
            }

            return errors
                .Where(error => string.Equals(error.FilePath, fullPath, StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }

        internal static string CreateActionText(BuildDiagnostic error)
        {
            var message = error.Message.Trim();
            if (message.Length > MaximumMessageLength)
            {
                message = message.Substring(0, MaximumMessageLength - 1).TrimEnd() + "…";
            }

            return CppPilotLocalizer.Format(
                "Fix with CppPilot: {0}",
                string.Equals(error.Code, "VS", StringComparison.OrdinalIgnoreCase) || message.Length == 0
                    ? message
                    : error.Code + " " + message);
        }

        private static string? TryGetFullPath(string? path, string workingDirectory)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            try
            {
                var trimmed = path!.Trim().Trim('"');
                if (!Path.IsPathRooted(trimmed))
                {
                    if (string.IsNullOrWhiteSpace(workingDirectory))
                    {
                        return null;
                    }

                    trimmed = Path.Combine(workingDirectory, trimmed);
                }

                return Path.GetFullPath(trimmed);
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is NotSupportedException
                || exception is PathTooLongException
                || exception is System.Security.SecurityException)
            {
                return null;
            }
        }
    }
}
