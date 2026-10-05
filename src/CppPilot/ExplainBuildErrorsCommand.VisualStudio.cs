using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class ExplainBuildErrorsCommand
    {
        private async Task OpenDiagnosticAsync(BuildDiagnostic diagnostic)
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var filePath = diagnostic.FilePath.Trim().Trim('"');
                var workingDirectory = latestWorkingDirectory ?? latestWarningWorkingDirectory;
                if (!Path.IsPathRooted(filePath) && workingDirectory != null)
                {
                    filePath = Path.GetFullPath(Path.Combine(workingDirectory, filePath));
                }

                if (!File.Exists(filePath))
                {
                    throw new FileNotFoundException(
                        "CppPilot could not find the diagnostic source file.",
                        filePath);
                }

                var window = dte.ItemOperations.OpenFile(filePath, EnvDTE.Constants.vsViewKindTextView);
                window.Activate();
                var selection = dte.ActiveDocument?.Selection as TextSelection;
                if (selection != null)
                {
                    selection.MoveToLineAndOffset(
                        Math.Max(1, diagnostic.Line),
                        Math.Max(1, diagnostic.Column),
                        Extend: false);
                }
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private static async Task BuildSolutionAsync(DTE2 dte, CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            var completion = new TaskCompletionSource<bool>();
            var buildEvents = dte.Events.BuildEvents;
            _dispBuildEvents_OnBuildDoneEventHandler? onBuildDone = null;
            onBuildDone = (_, __) => completion.TrySetResult(true);
            buildEvents.OnBuildDone += onBuildDone;

            try
            {
                if (dte.Solution.SolutionBuild.BuildState != vsBuildState.vsBuildStateInProgress)
                {
                    dte.ExecuteCommand("Build.BuildSolution");
                }

                using (cancellationToken.Register(() => completion.TrySetCanceled()))
                {
                    await completion.Task;
                }
            }
            finally
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                buildEvents.OnBuildDone -= onBuildDone;
            }
        }

        private static async Task WaitForActiveBuildToFinishAsync(
            DTE2 dte,
            CppPilotToolWindowControl view,
            CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (dte.Solution.SolutionBuild.BuildState != vsBuildState.vsBuildStateInProgress)
            {
                return;
            }

            view.ShowWaitingForBuild();

            var completion = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var buildEvents = dte.Events.BuildEvents;
            _dispBuildEvents_OnBuildDoneEventHandler? onBuildDone = null;
            onBuildDone = (_, __) => completion.TrySetResult(true);
            buildEvents.OnBuildDone += onBuildDone;

            try
            {
                // The build can finish between the first state check and event subscription.
                if (dte.Solution.SolutionBuild.BuildState != vsBuildState.vsBuildStateInProgress)
                {
                    return;
                }

                using (cancellationToken.Register(() => completion.TrySetCanceled()))
                {
                    await completion.Task;
                }

                // Let Visual Studio finish publishing the final lines to the Output window.
                await Task.Delay(250, cancellationToken);
            }
            finally
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                buildEvents.OnBuildDone -= onBuildDone;
            }
        }

        private static async Task BuildProjectAsync(
            DTE2 dte,
            string configurationName,
            string projectUniqueName,
            CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (dte.Solution.SolutionBuild.BuildState == vsBuildState.vsBuildStateInProgress)
            {
                throw new InvalidOperationException(
                    "A build is already running. Wait for it to finish before building the selected project.");
            }

            var completion = new TaskCompletionSource<bool>();
            var buildEvents = dte.Events.BuildEvents;
            _dispBuildEvents_OnBuildDoneEventHandler? onBuildDone = null;
            onBuildDone = (_, __) => completion.TrySetResult(true);
            buildEvents.OnBuildDone += onBuildDone;

            try
            {
                dte.Solution.SolutionBuild.BuildProject(
                    configurationName,
                    projectUniqueName,
                    WaitForBuildToFinish: false);

                using (cancellationToken.Register(() => completion.TrySetCanceled()))
                {
                    await completion.Task;
                }
            }
            finally
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                buildEvents.OnBuildDone -= onBuildDone;
            }
        }

        private static Project GetSelectedProject(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (TryGetSelectedProject(dte, out var project))
            {
                return project!;
            }

            throw new InvalidOperationException(
                "Select a project in Solution Explorer, then run "
                + "CppPilot: Build Selected Project and Check Errors.");
        }

        private static bool TryGetSelectedVisualStudioDiagnostic(
            DTE2 dte,
            string workingDirectory,
            out BuildDiagnostic? diagnostic)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return VisualStudioErrorListSelection.TryReadSelected(
                    dte,
                    workingDirectory,
                    out diagnostic)
                || VisualStudioErrorListSelection.TryReadSelected(
                    ServiceProvider.GlobalProvider,
                    workingDirectory,
                    out diagnostic);
        }

        private static Project? TryGetProjectForDiagnostic(
            DTE2 dte,
            BuildDiagnostic diagnostic,
            string selectedProjectName)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var containingProject = dte.Solution.FindProjectItem(diagnostic.FilePath)
                    ?.ContainingProject;
                if (containingProject != null)
                {
                    return containingProject;
                }

                return string.IsNullOrWhiteSpace(selectedProjectName)
                    ? null
                    : FindProjectByName(dte.Solution.Projects, selectedProjectName);
            }
            catch (Exception exception) when (
                exception is COMException
                || exception is ArgumentException
                || exception is NotSupportedException)
            {
                return null;
            }
        }

        private static Project? FindProjectByName(
            Projects projects,
            string projectName)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            for (var index = 1; index <= projects.Count; index++)
            {
                var project = projects.Item(index);
                if (project == null)
                {
                    continue;
                }

                if (string.Equals(project.Name, projectName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(
                        project.UniqueName,
                        projectName,
                        StringComparison.OrdinalIgnoreCase)
                    || string.Equals(
                        Path.GetFileNameWithoutExtension(project.UniqueName),
                        projectName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return project;
                }

                var items = project.ProjectItems;
                if (items == null)
                {
                    continue;
                }

                for (var itemIndex = 1; itemIndex <= items.Count; itemIndex++)
                {
                    var nested = items.Item(itemIndex)?.SubProject;
                    if (nested == null)
                    {
                        continue;
                    }

                    if (string.Equals(
                            nested.Name,
                            projectName,
                            StringComparison.OrdinalIgnoreCase)
                        || string.Equals(
                            nested.UniqueName,
                            projectName,
                            StringComparison.OrdinalIgnoreCase)
                        || string.Equals(
                            Path.GetFileNameWithoutExtension(nested.UniqueName),
                            projectName,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return nested;
                    }
                }
            }

            return null;
        }

        private static bool TryGetSelectedProject(DTE2 dte, out Project? project)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                return TryGetSelectedProjectCore(dte, out project);
            }
            catch (COMException)
            {
                project = null;
                return false;
            }
        }

        private static bool TryGetSelectedProjectCore(DTE2 dte, out Project? project)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            project = null;
            var selectedItems = dte.SelectedItems;
            if (selectedItems != null)
            {
                for (var index = 1; index <= selectedItems.Count; index++)
                {
                    var selectedItem = selectedItems.Item(index);
                    var candidate = selectedItem.Project
                        ?? selectedItem.ProjectItem?.ContainingProject;
                    if (candidate != null && !string.IsNullOrWhiteSpace(candidate.UniqueName))
                    {
                        project = candidate;
                        return true;
                    }
                }
            }

            var activeProjects = dte.ActiveSolutionProjects as Array;
            if (activeProjects != null)
            {
                foreach (var item in activeProjects)
                {
                    if (item is Project candidate
                        && !string.IsNullOrWhiteSpace(candidate.UniqueName))
                    {
                        project = candidate;
                        return true;
                    }
                }
            }

            project = null;
            return false;
        }

        private static void SetCommandAvailability(OleMenuCommand command, bool available)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            command.Visible = available;
            command.Enabled = available;
        }

        private static bool IsCppDocument(Document? document)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                return document != null && CppSourceFiles.IsSourcePath(document.FullName);
            }
            catch (COMException)
            {
                return false;
            }
        }

        private static bool HasActiveCppDocument(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return IsCppDocument(dte.ActiveDocument);
        }

        private static bool IsCppProject(Project? project)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                if (project == null)
                {
                    return false;
                }

                if (string.Equals(
                    project.Kind,
                    VisualCppProjectKind,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                return string.Equals(
                    Path.GetExtension(project.FullName),
                    ".vcxproj",
                    StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception exception) when (
                exception is COMException
                || exception is ArgumentException
                || exception is NotSupportedException)
            {
                return false;
            }
        }

        private static bool HasOpenSolution(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                return dte.Solution != null && dte.Solution.IsOpen;
            }
            catch (COMException)
            {
                return false;
            }
        }

        private static bool HasGitWorkspace(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var directory = GetWorkingDirectory(dte);
                var current = new DirectoryInfo(directory);
                while (current != null)
                {
                    var marker = Path.Combine(current.FullName, ".git");
                    if (Directory.Exists(marker) || File.Exists(marker))
                    {
                        return true;
                    }

                    current = current.Parent;
                }

                return false;
            }
            catch (Exception exception) when (
                exception is COMException
                || exception is ArgumentException
                || exception is NotSupportedException
                || exception is PathTooLongException)
            {
                return false;
            }
        }

        private static string ReadBuildOutput(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var outputWindow = dte.ToolWindows.OutputWindow;
            OutputWindowPane? pane = null;

            try
            {
                pane = outputWindow.OutputWindowPanes.Item("Build");
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(
                    "CppPilot could not find the Build output pane. "
                    + "IntelliSense output is intentionally not analyzed.",
                    exception);
            }

            if (pane == null)
            {
                return string.Empty;
            }

            try
            {
                return ReadBuildPaneText(pane);
            }
            catch (COMException)
            {
                // Visual Studio can expose the Build pane before its text document is
                // initialized. The documented EnvDTE access pattern activates the Output
                // window first. Do this only as a fallback and restore the previous window.
                Window? previousWindow = null;
                Window? outputParent = null;
                try
                {
                    previousWindow = dte.ActiveWindow;
                    outputParent = outputWindow.Parent;
                    outputParent?.Activate();
                    pane.Activate();
                    return ReadBuildPaneText(pane);
                }
                finally
                {
                    try
                    {
                        if (previousWindow != null
                            && !ReferenceEquals(previousWindow, outputParent))
                        {
                            previousWindow.Activate();
                        }
                    }
                    catch (COMException)
                    {
                        // The previous window may have closed while the Output pane was read.
                    }
                }
            }
        }

        private static string ReadBuildPaneText(OutputWindowPane pane)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var textDocument = pane.TextDocument;
            var end = textDocument.EndPoint;
            var endOffset = end.AbsoluteCharOffset;
            if (endOffset <= MaximumBuildOutputCharacters)
            {
                return textDocument.StartPoint.CreateEditPoint().GetText(end);
            }

            var start = end.CreateEditPoint();
            start.MoveToAbsoluteOffset(endOffset - MaximumBuildOutputCharacters);
            return "[Earlier Build output omitted by CppPilot to protect Visual Studio memory]"
                + Environment.NewLine
                + start.GetText(end);
        }

        private static async Task<string> ReadBuildOutputWhenReadyAsync(
            DTE2 dte,
            CancellationToken cancellationToken)
        {
            const int maximumAttempts = 8;
            Exception? lastUnavailableException = null;
            for (var attempt = 1; attempt <= maximumAttempts; attempt++)
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                try
                {
                    return ReadBuildOutput(dte);
                }
                catch (Exception exception) when (
                    exception is COMException || exception.InnerException is COMException)
                {
                    lastUnavailableException = exception;
                    // The Build pane can remain briefly unavailable just after OnBuildDone.
                    if (attempt == maximumAttempts)
                    {
                        break;
                    }
                }

                await Task.Delay(Math.Min(100 * attempt, 500), cancellationToken);
            }

            throw new InvalidOperationException(
                "CppPilot could not access the Visual Studio Build output. "
                    + "Open View > Output, select 'Build' in the output source list, "
                    + "then try Check Last Build Errors again.",
                lastUnavailableException);
        }

        private static string GetWorkingDirectory(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var solutionPath = dte.Solution?.FullName;
            if (!string.IsNullOrWhiteSpace(solutionPath))
            {
                var directory = Path.GetDirectoryName(solutionPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    return directory;
                }
            }

            try
            {
                var documentPath = dte.ActiveDocument?.FullName;
                if (!string.IsNullOrWhiteSpace(documentPath))
                {
                    var documentDirectory = Path.GetDirectoryName(documentPath);
                    if (!string.IsNullOrWhiteSpace(documentDirectory))
                    {
                        return documentDirectory;
                    }
                }

                if (TryGetSelectedProject(dte, out var selectedProject))
                {
                    var projectPath = selectedProject?.FullName;
                    if (!string.IsNullOrWhiteSpace(projectPath))
                    {
                        var projectDirectory = Path.GetDirectoryName(projectPath);
                        if (!string.IsNullOrWhiteSpace(projectDirectory))
                        {
                            return projectDirectory;
                        }
                    }
                }
            }
            catch (Exception exception) when (
                exception is COMException
                || exception is ArgumentException
                || exception is NotSupportedException
                || exception is PathTooLongException)
            {
                // Fall back to the Visual Studio process directory below.
            }

            return Environment.CurrentDirectory;
        }

        private static string GetActiveFilePath(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var activeDocument = dte.ActiveDocument;
            var filePath = activeDocument?.FullName;
            if (filePath == null || filePath.Trim().Length == 0)
            {
                throw new InvalidOperationException(
                    "Open and save a source file before running a current-file review.");
            }

            if (activeDocument != null && !activeDocument.Saved)
            {
                throw new InvalidOperationException(
                    "Save the active document before running a current-file review.");
            }

            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException(
                    "The active document must be saved before CppPilot can review it.",
                    filePath);
            }

            return filePath;
        }
    }
}
