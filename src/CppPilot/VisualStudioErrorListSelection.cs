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
            DiagnosticFixState fixState = DiagnosticFixState.Ready)
        {
            Diagnostic = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
            ProjectName = projectName?.Trim() ?? string.Empty;
            IsLikelyRootCause = isLikelyRootCause;
            FixState = fixState;
        }

        public BuildDiagnostic Diagnostic { get; }
        public string ProjectName { get; }
        public bool IsLikelyRootCause { get; }
        public DiagnosticFixState FixState { get; }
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
                        return CppPilotLocalizer.Text("New error");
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
        public bool CanOpenLocation
        {
            get
            {
                try
                {
                    return Path.IsPathRooted(Diagnostic.FilePath);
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
                state);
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

        internal static IReadOnlyList<VisualStudioDiagnosticChoice> ReadErrors(
            DTE2 dte,
            string workingDirectory)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var choices = new List<VisualStudioDiagnosticChoice>();
            try
            {
                var items = dte.ToolWindows.ErrorList.ErrorItems;
                for (var index = 1; index <= items.Count; index++)
                {
                    var item = items.Item(index);
                    if (item == null
                        || item.ErrorLevel != vsBuildErrorLevel.vsBuildErrorLevelHigh
                        || !TryCreateDiagnosticCore(
                            item.FileName,
                            Math.Max(0, item.Line - 1),
                            Math.Max(0, item.Column - 1),
                            item.Description,
                            workingDirectory,
                            requireSupportedPath: false,
                            out var diagnostic)
                        || diagnostic == null)
                    {
                        continue;
                    }

                    choices.Add(new VisualStudioDiagnosticChoice(
                        diagnostic,
                        item.Project));
                }
            }
            catch (Exception exception) when (
                exception is COMException
                || exception is ArgumentException
                || exception is IOException
                || exception is NotSupportedException)
            {
                return Array.Empty<VisualStudioDiagnosticChoice>();
            }

            return choices
                .GroupBy(
                    choice => choice.Diagnostic.Code
                        + "|" + choice.Diagnostic.FilePath
                        + "|" + choice.Diagnostic.Line
                        + "|" + choice.Diagnostic.Column
                        + "|" + choice.Diagnostic.Message
                        + "|" + choice.ProjectName,
                    StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToArray();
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

        internal static string GetSelectedProjectName(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var selectedItems = dte.ToolWindows.ErrorList.SelectedItems;
                if (selectedItems is ErrorItem single)
                {
                    return single.Project?.Trim() ?? string.Empty;
                }

                if (!(selectedItems is IEnumerable items))
                {
                    return string.Empty;
                }

                foreach (var item in items)
                {
                    if (item is ErrorItem selected)
                    {
                        return selected.Project?.Trim() ?? string.Empty;
                    }
                }
            }
            catch (Exception exception) when (
                exception is COMException
                || exception is ArgumentException
                || exception is NotSupportedException)
            {
            }

            return string.Empty;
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

        private static bool TryCreateDiagnosticCore(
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
            var selectedFile = Path.GetFileName(selected.FilePath);
            var match = BuildDiagnostics.ParseNavigable(buildOutput)
                .Concat(BuildDiagnostics.ParseNavigableWarnings(buildOutput))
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
            return match ?? selected;
        }

        internal static bool IsSameDiagnostic(
            BuildDiagnostic expected,
            BuildDiagnostic candidate)
        {
            var expectedFile = Path.GetFileName(expected.FilePath);
            var candidateFile = Path.GetFileName(candidate.FilePath);
            if (!string.Equals(expected.Code, candidate.Code, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(expectedFile, candidateFile, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return !string.Equals(expected.Code, "VS", StringComparison.OrdinalIgnoreCase)
                || string.Equals(
                    expected.Message.Trim(),
                    candidate.Message.Trim(),
                    StringComparison.OrdinalIgnoreCase);
        }
    }
}
