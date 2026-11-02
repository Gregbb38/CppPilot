using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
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

                // The AI writes D:/repo/file.cpp, src/file.cpp, or file.cpp alone; Visual Studio 2019
                // matches documents by their Windows path.
                var path = SourceFileLocator.Normalize(diagnostic.FilePath);
                var workingDirectory = latestWorkingDirectory ?? latestWarningWorkingDirectory;
                var filePath = path == null ? null : SourceFileLocator.Resolve(path, workingDirectory, name =>
                {
                    ThreadHelper.ThrowIfNotOnUIThread();
                    try
                    {
                        var item = dte.Solution.FindProjectItem(name);
                        return item != null && item.FileCount > 0 ? item.FileNames[1] : null;
                    }
                    catch (Exception exception) when (exception is COMException || exception is ArgumentException)
                    {
                        return null;
                    }
                });
                if (filePath == null && path != null && workingDirectory != null)
                {
                    var token = CurrentOperationToken;
                    filePath = await Task.Run(() => SourceFileLocator.Search(workingDirectory, path, token), token);
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(token);
                }

                if (filePath == null)
                {
                    CppPilotLog.Info("CppPilot did not find the linked file " + diagnostic.FilePath + ".");
                    await ShowStatusAsync(CppPilotLocalizer.Text("CppPilot could not find the diagnostic source file.")
                        + " " + diagnostic.FilePath);
                    return;
                }

                var window = dte.ItemOperations.OpenFile(filePath, EnvDTE.Constants.vsViewKindTextView);
                window.Activate();
                // Visual Studio 2019 can still report the previous document as active here.
                var selection = (window.Document?.Selection ?? dte.ActiveDocument?.Selection) as TextSelection;
                if (selection != null)
                {
                    // The AI may name a line the file no longer has: the position stays inside it.
                    var text = selection.Parent;
                    var position = VisualStudioOpenLocation.Clamp(diagnostic.Line, diagnostic.Column, text.EndPoint.Line, line =>
                    {
                        ThreadHelper.ThrowIfNotOnUIThread();
                        var point = text.StartPoint.CreateEditPoint();
                        point.MoveToLineAndOffset(line, 1);
                        return point.LineLength;
                    });
                    selection.MoveToLineAndOffset(position.Line, position.Column, Extend: false);
                }
            }
            catch (OperationCanceledException)
            {
            }
            // A link that cannot be opened leaves the result or the conversation in place.
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not open a location.", exception);
                await ShowStatusAsync(exception.Message);
            }
        }

        private async Task ShowStatusAsync(string text)
        {
            var service = await package.GetServiceAsync(typeof(SVsStatusbar));
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (service is IVsStatusbar statusBar)
            {
                statusBar.SetText(text);
            }
        }

        private Task WaitForActiveBuildToFinishAsync(
            DTE2 dte,
            CppPilotToolWindowControl view,
            CancellationToken cancellationToken)
        {
            return buildService.WaitForActiveBuildAsync(cancellationToken, view.ShowWaitingForBuild);
        }

        private Func<DTE2, CancellationToken, Task> CreateProjectRebuildAction(string projectUniqueName)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var target = buildService.CaptureTarget(projectUniqueName);
            return (_, cancellationToken) => buildService.BuildAsync(target, cancellationToken);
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

        private string ReadBuildOutput(DTE2 dte) => buildService.ReadOutput();

        private Task<string> ReadBuildOutputWhenReadyAsync(
            DTE2 dte,
            CancellationToken cancellationToken)
        {
            return buildService.ReadOutputWhenReadyAsync(cancellationToken);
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
