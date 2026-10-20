using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed class DteBuildBackend : IVisualStudioBuildBackend
    {
        private const int MaximumBuildOutputCharacters = 1_000_000;
        private readonly DTE2 dte;
        private readonly VisualStudioDebuggerService debugger;
        internal DteBuildBackend(DTE2 dte, VisualStudioDebuggerService debugger) { this.dte = dte; this.debugger = debugger; }

        public async Task RunOnMainThreadAsync(Func<Task> action, CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                await action();
            });
        }

        public VisualStudioBuildStatus GetStatus()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var solution = dte.Solution;
            var configuration = solution.IsOpen ? solution.SolutionBuild.ActiveConfiguration : null;
            var buildState = solution.IsOpen
                ? solution.SolutionBuild.BuildState : vsBuildState.vsBuildStateNotStarted;
            return new VisualStudioBuildStatus
            {
                SolutionOpen = solution.IsOpen, SolutionPath = solution.FullName,
                ConfigurationName = configuration?.Name ?? string.Empty,
                PlatformName = (configuration as SolutionConfiguration2)?.PlatformName ?? string.Empty,
                StateName = buildState.ToString(),
                IsRunning = buildState == vsBuildState.vsBuildStateInProgress,
                IsDebugging = debugger.GetMode() != dbgDebugMode.dbgDesignMode,
                IsFolderWorkspace = solution.IsOpen && configuration == null
                    && !string.IsNullOrEmpty(solution.FullName) && System.IO.Directory.Exists(solution.FullName),
                LastBuildFailures = ReadLastBuildFailures(buildState, () =>
                {
                    ThreadHelper.ThrowIfNotOnUIThread();
                    return solution.SolutionBuild.LastBuildInfo;
                })
            };
        }

        internal static int? ReadLastBuildFailures(vsBuildState state, Func<int> readLastBuildInfo)
        {
            // DTE throws before the first build. An unfinished build has no final result.
            return state == vsBuildState.vsBuildStateDone ? readLastBuildInfo() : (int?)null;
        }

        public bool ProjectExists(string uniqueName)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            foreach (Project project in dte.Solution.Projects)
                if (ContainsProject(project, uniqueName, 0)) return true;
            return false;
        }
        private static bool ContainsProject(Project project, string uniqueName, int depth)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (project.UniqueName == uniqueName) return true;
            if (depth >= 16 || project.Kind != ProjectKinds.vsProjectKindSolutionFolder) return false;
            var items = project.ProjectItems;
            if (items == null) return false;
            for (var index = 1; index <= items.Count; index++)
            {
                var child = items.Item(index)?.SubProject;
                if (child != null && ContainsProject(child, uniqueName, depth + 1)) return true;
            }
            return false;
        }

        public IDisposable SubscribeCompleted(Action completed)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var events = dte.Events.BuildEvents;
            _dispBuildEvents_OnBuildDoneEventHandler handler = (_, __) => completed();
            events.OnBuildDone += handler;
            return new BuildSubscription(events, handler);
        }
        private sealed class BuildSubscription : IDisposable
        {
            private readonly BuildEvents events;
            private readonly _dispBuildEvents_OnBuildDoneEventHandler handler;
            internal BuildSubscription(BuildEvents events, _dispBuildEvents_OnBuildDoneEventHandler handler)
            { this.events = events; this.handler = handler; }
            public void Dispose()
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                events.OnBuildDone -= handler;
            }
        }

        public void StartBuild(VisualStudioBuildTarget target)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (target.ProjectUniqueName == null) dte.ExecuteCommand("Build.BuildSolution");
            else dte.Solution.SolutionBuild.BuildProject(target.ConfigurationName, target.ProjectUniqueName, WaitForBuildToFinish: false);
        }
        public void CancelBuild()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try { dte.ExecuteCommand("Build.Cancel"); }
            catch (COMException) { /* The build can complete before the command runs. */ }
        }

        public string ReadOutput()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var outputWindow = dte.ToolWindows.OutputWindow;
            OutputWindowPane? pane;
            try { pane = outputWindow.OutputWindowPanes.Item("Build"); }
            catch (Exception exception)
            {
                throw new InvalidOperationException("CppPilot could not find the Build output pane. "
                    + "IntelliSense output is intentionally not analyzed.", exception);
            }
            if (pane == null) return string.Empty;
            try { return ReadBuildPaneText(pane); }
            catch (COMException)
            {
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
                        if (previousWindow != null && !ReferenceEquals(previousWindow, outputParent)) previousWindow.Activate();
                    }
                    catch (COMException) { /* The previous window may have closed. */ }
                }
            }
        }
        // Progress display only: reads the last characters without activating any window.
        public string ReadOutputTail()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var end = dte.ToolWindows.OutputWindow.OutputWindowPanes.Item("Build").TextDocument.EndPoint;
                var start = end.CreateEditPoint();
                start.MoveToAbsoluteOffset(Math.Max(1, end.AbsoluteCharOffset - 2000));
                return start.GetText(end);
            }
            catch (Exception exception) when (exception is COMException || exception is ArgumentException
                || exception is InvalidOperationException)
            {
                return string.Empty;
            }
        }

        private static string ReadBuildPaneText(OutputWindowPane pane)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var textDocument = pane.TextDocument;
            var end = textDocument.EndPoint;
            var endOffset = end.AbsoluteCharOffset;
            if (endOffset <= MaximumBuildOutputCharacters) return textDocument.StartPoint.CreateEditPoint().GetText(end);
            var start = end.CreateEditPoint();
            start.MoveToAbsoluteOffset(endOffset - MaximumBuildOutputCharacters);
            return "[Earlier Build output omitted by CppPilot to protect Visual Studio memory]"
                + Environment.NewLine + start.GetText(end);
        }
    }
}
