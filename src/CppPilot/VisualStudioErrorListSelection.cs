using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using EnvDTE80;

namespace CppPilot
{
    internal enum DiagnosticFixState
    {
        Ready,
        Fixing,
        Verifying,
        Resolved,
        StillPresent,
        New,
        NotVerified
    }

    internal sealed class VisualStudioDiagnosticChoice
    {
        internal VisualStudioDiagnosticChoice(
            BuildDiagnostic diagnostic,
            string projectName,
            bool isLikelyRootCause = true,
            DiagnosticFixState fixState = DiagnosticFixState.Ready,
            bool isWarning = false)
        {
            Diagnostic = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
            ProjectName = projectName?.Trim() ?? string.Empty;
            IsLikelyRootCause = isLikelyRootCause;
            FixState = fixState;
            IsWarning = isWarning;
        }

        public BuildDiagnostic Diagnostic { get; }
        public string ProjectName { get; }
        public bool IsLikelyRootCause { get; }
        public DiagnosticFixState FixState { get; }
        public bool IsWarning { get; }
        public string ProjectLabel
        {
            get
            {
                if (string.IsNullOrWhiteSpace(ProjectName))
                {
                    return CppPilotLocalizer.Text("Project unknown");
                }

                try
                {
                    var normalized = ProjectName.Replace('/', Path.DirectorySeparatorChar);
                    var extension = Path.GetExtension(normalized);
                    var displayName = string.Equals(
                        extension,
                        ".vcxproj",
                        StringComparison.OrdinalIgnoreCase)
                            ? Path.GetFileNameWithoutExtension(normalized)
                            : ProjectName;
                    return CppPilotLocalizer.Format("Project: {0}", displayName);
                }
                catch (ArgumentException)
                {
                    return CppPilotLocalizer.Format("Project: {0}", ProjectName);
                }
            }
        }
        public string StatusLabel
        {
            get
            {
                switch (FixState)
                {
                    case DiagnosticFixState.Fixing:
                        return CppPilotLocalizer.Text("Correction in progress...");
                    case DiagnosticFixState.Verifying:
                        return CppPilotLocalizer.Text("Verifying...");
                    case DiagnosticFixState.Resolved:
                        return "\u2713 " + CppPilotLocalizer.Text("Resolved");
                    case DiagnosticFixState.StillPresent:
                        return CppPilotLocalizer.Text("Still present");
                    case DiagnosticFixState.New:
                        return CppPilotLocalizer.Text(IsWarning ? "New warning" : "New error");
                    case DiagnosticFixState.NotVerified:
                        return CppPilotLocalizer.Text("Not verified");
                    default:
                        return CppPilotLocalizer.Text("Ready to fix");
                }
            }
        }
        public string FixButtonLabel => FixState == DiagnosticFixState.StillPresent
            ? CppPilotLocalizer.Text("Try another fix")
            : CppPilotLocalizer.Text("Fix");
        public string OpenLocationLabel => CppPilotLocalizer.Text("Open location");
        public bool IsResolved => FixState == DiagnosticFixState.Resolved;
        public bool CanFix => FixState != DiagnosticFixState.Fixing
            && FixState != DiagnosticFixState.Verifying
            && FixState != DiagnosticFixState.Resolved;
        // Linker diagnostics point at binaries, which the code editor cannot show.
        private static readonly HashSet<string> BinaryExtensions = new HashSet<string>(
            new[] { ".exe", ".dll", ".lib", ".obj", ".pdb", ".ilk", ".exp", ".pch", ".idb", ".res" },
            StringComparer.OrdinalIgnoreCase);

        public bool CanOpenLocation
        {
            get
            {
                try
                {
                    return Path.IsPathRooted(Diagnostic.FilePath)
                        && !BinaryExtensions.Contains(Path.GetExtension(Diagnostic.FilePath));
                }
                catch (ArgumentException)
                {
                    return false;
                }
            }
        }

        internal VisualStudioDiagnosticChoice WithState(DiagnosticFixState state)
        {
            return new VisualStudioDiagnosticChoice(
                Diagnostic,
                ProjectName,
                IsLikelyRootCause,
                state,
                IsWarning);
        }
    }

    internal static class VisualStudioErrorListSelection
    {
        private static readonly HashSet<string> BuildDefinitionExtensions =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".cmake",
                ".props",
                ".sln",
                ".targets",
                ".vcxproj"
            };

        private static readonly Regex DiagnosticCode = new Regex(
            @"\b(?<code>[A-Z][A-Z0-9]{0,7}\d{3,6})\b",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        internal static bool ShouldEnableCommand(bool hasOpenSolution, bool operationActive)
        {
            return hasOpenSolution && !operationActive;
        }

        internal static bool TryReadSelected(
            DTE2 dte,
            string workingDirectory,
            out BuildDiagnostic? diagnostic)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            diagnostic = null;
            try
            {
                var selectedItems = dte.ToolWindows.ErrorList.SelectedItems;
                if (selectedItems is ErrorItem single)
                {
                    return TryCreateDiagnostic(
                        single.FileName,
                        Math.Max(0, single.Line - 1),
                        Math.Max(0, single.Column - 1),
                        single.Description,
                        workingDirectory,
                        out diagnostic);
                }

                if (!(selectedItems is IEnumerable items))
                {
                    return false;
                }

                foreach (var item in items)
                {
                    if (item is ErrorItem selected)
                    {
                        return TryCreateDiagnostic(
                            selected.FileName,
                            Math.Max(0, selected.Line - 1),
                            Math.Max(0, selected.Column - 1),
                            selected.Description,
                            workingDirectory,
                            out diagnostic);
                    }
                }

                return false;
            }
            catch (Exception exception) when (
                exception is COMException
                || exception is ArgumentException
                || exception is IOException
                || exception is NotSupportedException)
            {
                return false;
            }
        }

        internal static bool TryReadSelected(
            IServiceProvider serviceProvider,
            string workingDirectory,
            out BuildDiagnostic? diagnostic)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            diagnostic = null;
            try
            {
                var taskList = serviceProvider.GetService(typeof(SVsErrorList))
                    as IVsTaskList2;
                if (taskList == null
                    || ErrorHandler.Failed(taskList.GetSelectionCount(out var count))
                    || count <= 0
                    || ErrorHandler.Failed(taskList.GetCaretPos(out var task))
                    || task == null)
                {
                    return false;
                }

                if (ErrorHandler.Failed(task.get_Text(out var text))
                    || ErrorHandler.Failed(task.Document(out var document))
                    || ErrorHandler.Failed(task.Line(out var zeroBasedLine))
                    || ErrorHandler.Failed(task.Column(out var zeroBasedColumn)))
                {
                    return false;
                }

                return TryCreateDiagnostic(
                    document,
                    zeroBasedLine,
                    zeroBasedColumn,
                    text,
                    workingDirectory,
                    out diagnostic);
            }
            catch (Exception exception) when (
                exception is COMException
                || exception is ArgumentException
                || exception is IOException
                || exception is NotSupportedException)
            {
                return false;
            }
        }

        internal static bool TryCreateDiagnostic(
            string? document,
            int zeroBasedLine,
            int zeroBasedColumn,
            string? text,
            string workingDirectory,
            out BuildDiagnostic? diagnostic)
        {
            return TryCreateDiagnosticCore(
                document,
                zeroBasedLine,
                zeroBasedColumn,
                text,
                workingDirectory,
                requireSupportedPath: true,
                out diagnostic);
        }

        internal static bool TryCreateDiagnosticCore(
            string? document,
            int zeroBasedLine,
            int zeroBasedColumn,
            string? text,
            string workingDirectory,
            bool requireSupportedPath,
            out BuildDiagnostic? diagnostic)
        {
            diagnostic = null;
            if (string.IsNullOrWhiteSpace(text)
                || (requireSupportedPath && string.IsNullOrWhiteSpace(document)))
            {
                return false;
            }

            var filePath = string.IsNullOrWhiteSpace(document)
                ? "Visual Studio Error List"
                : document!.Trim().Trim('"');
            try
            {
                if (!Path.IsPathRooted(filePath)
                    && !string.IsNullOrWhiteSpace(workingDirectory))
                {
                    filePath = Path.GetFullPath(Path.Combine(workingDirectory, filePath));
                }
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is NotSupportedException
                || exception is PathTooLongException)
            {
                return false;
            }

            if (requireSupportedPath && !IsSupportedDiagnosticPath(filePath))
            {
                return false;
            }

            var normalizedText = text!.Trim();
            if (normalizedText.Length > 4_000)
            {
                normalizedText = normalizedText.Substring(0, 4_000);
            }

            var codeMatch = DiagnosticCode.Match(normalizedText.ToUpperInvariant());
            var code = codeMatch.Success
                ? codeMatch.Groups["code"].Value
                : "VS";
            var line = Math.Max(0, zeroBasedLine) + 1;
            var column = Math.Max(0, zeroBasedColumn) + 1;
            var rawLine = filePath + "(" + line + "," + column + "): "
                + code + ": " + normalizedText;
            diagnostic = new BuildDiagnostic(
                filePath,
                line,
                column,
                code,
                normalizedText,
                rawLine);
            return true;
        }

        internal static bool IsSupportedDiagnosticPath(string filePath)
        {
            return CppSourceFiles.IsSourcePath(filePath)
                || BuildDefinitionExtensions.Contains(Path.GetExtension(filePath));
        }

        internal static string CreateContext(
            BuildDiagnostic diagnostic,
            string projectName,
            string configurationName)
        {
            return "Source: Visual Studio Error List\n"
                + "Project: " + (string.IsNullOrWhiteSpace(projectName)
                    ? "Unknown"
                    : projectName) + "\n"
                + "Configuration: " + (string.IsNullOrWhiteSpace(configurationName)
                    ? "Unknown"
                    : configurationName) + "\n"
                + "Diagnostic: " + diagnostic.RawLine;
        }

        internal static BuildDiagnostic EnrichFromBuildOutput(
            BuildDiagnostic selected,
            string buildOutput)
        {
            return EnrichFromBuildOutput(selected, ParseEnrichmentCandidates(buildOutput));
        }

        // Parse the Build output once per refresh: it can reach 1 MB and is read on the UI thread.
        internal static IReadOnlyList<BuildDiagnostic> ParseEnrichmentCandidates(string buildOutput)
        {
            return BuildDiagnostics.ParseNavigable(buildOutput)
                .Concat(BuildDiagnostics.ParseNavigableWarnings(buildOutput))
                .Concat(BuildDiagnostics.ParseFileLevelDiagnostics(buildOutput))
                .ToArray();
        }

        internal static BuildDiagnostic EnrichFromBuildOutput(
            BuildDiagnostic selected,
            IReadOnlyList<BuildDiagnostic> candidates)
        {
            var selectedFile = Path.GetFileName(selected.FilePath);
            var match = candidates
                .FirstOrDefault(candidate =>
                    string.Equals(
                        selectedFile,
                        Path.GetFileName(candidate.FilePath),
                        StringComparison.OrdinalIgnoreCase)
                    && candidate.Line == selected.Line
                    && (candidate.Message.IndexOf(
                            selected.Message,
                            StringComparison.OrdinalIgnoreCase) >= 0
                        || selected.Message.IndexOf(
                            candidate.Message,
                            StringComparison.OrdinalIgnoreCase) >= 0));
            if (match == null)
            {
                return selected;
            }

            // Linker output may name "main.obj" alone; keep the Error List's full path.
            return IsRootedPath(match.FilePath) || !IsRootedPath(selected.FilePath)
                ? match
                : new BuildDiagnostic(selected.FilePath, match.Line, match.Column, match.Code,
                    match.Message, match.RawLine);
        }

        private static bool IsRootedPath(string path)
        {
            try
            {
                return Path.IsPathRooted(path);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

    }
}
