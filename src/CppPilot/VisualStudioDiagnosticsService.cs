using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE80;

namespace CppPilot
{
    internal sealed class VisualStudioDiagnosticEntry
    {
        internal string Description { get; set; } = string.Empty;
        internal string FilePath { get; set; } = string.Empty;
        internal string ProjectName { get; set; } = string.Empty;
        internal int Line { get; set; }
        internal int Column { get; set; }
        internal vsBuildErrorLevel Severity { get; set; }
    }
    internal sealed class VisualStudioDiagnosticsSnapshot
    {
        internal VisualStudioDiagnosticsSnapshot(IReadOnlyList<VisualStudioDiagnosticEntry> entries, int totalCount)
        { Entries = entries; TotalCount = totalCount; }
        internal IReadOnlyList<VisualStudioDiagnosticEntry> Entries { get; }
        internal int TotalCount { get; }
        internal bool Truncated => Entries.Count < TotalCount;
    }
    internal interface IVisualStudioDiagnosticsBackend
    {
        int GetCount();
        VisualStudioDiagnosticEntry? ReadEntry(int oneBasedIndex, vsBuildErrorLevel? requiredSeverity);
    }
    internal sealed class VisualStudioDiagnosticsService
    {
        private readonly IVisualStudioDiagnosticsBackend backend;
        internal VisualStudioDiagnosticsService(IVisualStudioDiagnosticsBackend backend) { this.backend = backend; }

        // Called on the UI thread; callers choose their own display/filtering limits.
        internal VisualStudioDiagnosticsSnapshot ReadSnapshot(int maximumEntries, vsBuildErrorLevel? requiredSeverity = null)
        {
            if (maximumEntries < 0) throw new ArgumentOutOfRangeException(nameof(maximumEntries));
            var count = backend.GetCount();
            var entries = new List<VisualStudioDiagnosticEntry>();
            for (var index = 1; index <= Math.Min(count, maximumEntries); index++)
            {
                var entry = backend.ReadEntry(index, requiredSeverity);
                if (entry != null) entries.Add(entry);
            }
            return new VisualStudioDiagnosticsSnapshot(entries, count);
        }

        internal IReadOnlyList<VisualStudioDiagnosticChoice> ReadErrors(string workingDirectory)
        {
            try
            {
                // Correction must not silently drop errors beyond the MCP display limit.
                return CreateErrorChoices(ReadSnapshot(int.MaxValue, vsBuildErrorLevel.vsBuildErrorLevelHigh).Entries,
                    workingDirectory);
            }
            catch (Exception exception) when (exception is COMException || exception is ArgumentException
                || exception is IOException || exception is NotSupportedException)
            {
                return Array.Empty<VisualStudioDiagnosticChoice>();
            }
        }

        // Reads the errors on the UI thread in small batches. yieldAsync runs between batches so Visual
        // Studio keeps handling input; normalize the result with CreateErrorChoices off the UI thread.
        internal async Task<IReadOnlyList<VisualStudioDiagnosticEntry>> ReadErrorEntriesAsync(
            Func<Task> yieldAsync, CancellationToken cancellationToken, int batchSize = 50)
        {
            var entries = new List<VisualStudioDiagnosticEntry>();
            try
            {
                var count = backend.GetCount();
                for (var index = 1; index <= count; index++)
                {
                    if (index % batchSize == 0)
                    {
                        await yieldAsync();
                        cancellationToken.ThrowIfCancellationRequested();
                        // The Error List can be refreshed while CppPilot yields.
                        count = Math.Min(count, backend.GetCount());
                        if (index > count) break;
                    }
                    var entry = backend.ReadEntry(index, vsBuildErrorLevel.vsBuildErrorLevelHigh);
                    if (entry != null) entries.Add(entry);
                }
            }
            catch (Exception exception) when (exception is COMException || exception is ArgumentException
                || exception is IOException || exception is NotSupportedException)
            {
                return Array.Empty<VisualStudioDiagnosticEntry>();
            }
            return entries;
        }

        // Pure normalization: safe on any thread.
        internal static IReadOnlyList<VisualStudioDiagnosticChoice> CreateErrorChoices(
            IEnumerable<VisualStudioDiagnosticEntry> entries, string workingDirectory)
        {
            var choices = new List<VisualStudioDiagnosticChoice>();
            foreach (var entry in entries)
            {
                try
                {
                    if (entry.Severity != vsBuildErrorLevel.vsBuildErrorLevelHigh
                        || !VisualStudioErrorListSelection.TryCreateDiagnosticCore(entry.FilePath,
                            Math.Max(0, entry.Line - 1), Math.Max(0, entry.Column - 1), entry.Description,
                            workingDirectory, requireSupportedPath: false, out var diagnostic) || diagnostic == null) continue;
                    choices.Add(new VisualStudioDiagnosticChoice(diagnostic, entry.ProjectName));
                }
                catch (Exception exception) when (exception is ArgumentException || exception is IOException
                    || exception is NotSupportedException)
                {
                    // One malformed path must not hide the other errors.
                }
            }
            return choices.GroupBy(choice => choice.Diagnostic.Code + "|" + choice.Diagnostic.FilePath
                + "|" + choice.Diagnostic.Line + "|" + choice.Diagnostic.Column + "|" + choice.Diagnostic.Message
                + "|" + choice.ProjectName, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToArray();
        }
    }
}
