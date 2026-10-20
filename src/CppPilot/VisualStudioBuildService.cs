using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot
{
    internal sealed class VisualStudioBuildStatus
    {
        internal string SolutionPath { get; set; } = string.Empty;
        internal string ConfigurationName { get; set; } = string.Empty;
        internal string PlatformName { get; set; } = string.Empty;
        internal string StateName { get; set; } = string.Empty;
        internal bool SolutionOpen { get; set; }
        internal bool IsRunning { get; set; }
        internal bool IsDebugging { get; set; }
        internal int? LastBuildFailures { get; set; }
        // A folder opened without a solution, as with CMake: Visual Studio builds it without the
        // solution build manager, so CppPilot can neither start nor follow those builds.
        internal bool IsFolderWorkspace { get; set; }
    }

    internal sealed class VisualStudioBuildTarget
    {
        internal VisualStudioBuildTarget(VisualStudioBuildStatus status, string? projectUniqueName)
        {
            SolutionPath = status.SolutionPath;
            ConfigurationName = status.ConfigurationName;
            PlatformName = status.PlatformName;
            ProjectUniqueName = projectUniqueName;
        }
        internal string SolutionPath { get; }
        internal string ConfigurationName { get; }
        internal string PlatformName { get; }
        internal string? ProjectUniqueName { get; }
    }

    // Accessors are used only inside the backend's UI dispatch, or by a UI-thread caller.
    internal interface IVisualStudioBuildBackend
    {
        Task RunOnMainThreadAsync(Func<Task> action, CancellationToken cancellationToken);
        VisualStudioBuildStatus GetStatus();
        bool ProjectExists(string uniqueName);
        IDisposable SubscribeCompleted(Action completed);
        void StartBuild(VisualStudioBuildTarget target);
        void CancelBuild();
        string ReadOutput();
        string ReadOutputTail();
    }

    // Marks messages written by CppPilot itself, which MCP may return to the agent verbatim.
    internal static class VisualStudioToolError
    {
        private const string Key = "CppPilot.UserFacing";
        internal static T Mark<T>(T exception) where T : Exception
        {
            exception.Data[Key] = true;
            return exception;
        }
        internal static bool IsUserFacing(Exception exception) => exception.Data[Key] is bool marked && marked;
    }

    internal sealed class VisualStudioBuildService
    {
        private readonly IVisualStudioBuildBackend backend;
        private readonly Func<int, CancellationToken, Task> delay;
        internal VisualStudioBuildService(IVisualStudioBuildBackend backend,
            Func<int, CancellationToken, Task>? delay = null)
        {
            this.backend = backend;
            this.delay = delay ?? Task.Delay;
        }

        internal VisualStudioBuildStatus GetStatus() => backend.GetStatus();
        internal string ReadOutput() => backend.ReadOutput();

        // Latest non-empty Build output line, for progress display; empty when unavailable.
        internal string ReadLatestOutputLine()
        {
            var lines = backend.ReadOutputTail().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (var index = lines.Length - 1; index >= 0; index--)
            {
                var line = lines[index].Trim();
                if (line.Length > 0) return line.Length <= 300 ? line : line.Substring(0, 300) + "...";
            }
            return string.Empty;
        }

        internal const string FolderWorkspaceMessage =
            "This folder is open without a Visual Studio solution, as with CMake. CppPilot cannot start "
                + "its builds: build it with Build > Build All, then use Check Last Build Errors.";

        internal VisualStudioBuildTarget CaptureTarget(string? projectUniqueName = null)
        {
            var status = backend.GetStatus();
            if (status.IsFolderWorkspace)
                throw VisualStudioToolError.Mark(new InvalidOperationException(FolderWorkspaceMessage));
            if (!status.SolutionOpen || string.IsNullOrWhiteSpace(status.SolutionPath)
                || string.IsNullOrWhiteSpace(status.ConfigurationName))
                throw VisualStudioToolError.Mark(new InvalidOperationException("CppPilot could not determine the solution build configuration."));
            if (projectUniqueName != null
                && (string.IsNullOrWhiteSpace(projectUniqueName) || !backend.ProjectExists(projectUniqueName)))
                throw VisualStudioToolError.Mark(new ArgumentException("Use an exact unique project name from the current solution."));
            return new VisualStudioBuildTarget(status, projectUniqueName);
        }

        private VisualStudioBuildStatus ValidateTarget(VisualStudioBuildTarget target)
        {
            var status = backend.GetStatus();
            if (!status.SolutionOpen || !string.Equals(status.SolutionPath, target.SolutionPath, StringComparison.OrdinalIgnoreCase)
                || status.ConfigurationName != target.ConfigurationName || status.PlatformName != target.PlatformName)
                throw VisualStudioToolError.Mark(new InvalidOperationException("The solution, configuration, or platform changed. Select the original build target and retry."));
            if (target.ProjectUniqueName != null && !backend.ProjectExists(target.ProjectUniqueName))
                throw VisualStudioToolError.Mark(new InvalidOperationException("The project is no longer present in the original solution."));
            return status;
        }

        // MCP returns immediately; the guided correction workflow uses BuildAsync to wait.
        // Only MCP requires design mode: the agent must not end the user's debugging session, while
        // user commands keep Visual Studio's own prompt to stop debugging before building.
        internal void StartBuild(VisualStudioBuildTarget target, CancellationToken cancellationToken,
            bool requireDesignMode = false)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureCanStart(target, requireDesignMode);
            backend.StartBuild(target);
            // Logged for every build, including MCP requests, so the log shows what CppPilot started.
            CppPilotLog.Info("Build started for " + (target.ProjectUniqueName ?? "solution")
                + " (" + target.ConfigurationName + "|" + target.PlatformName + ").");
        }

        // Lets MCP reject an impossible build before asking the user for permission.
        internal void EnsureCanStart(VisualStudioBuildTarget target, bool requireDesignMode = false)
        {
            var status = ValidateTarget(target);
            if (status.IsRunning)
                throw VisualStudioToolError.Mark(new InvalidOperationException("A build is already running. Wait for it to finish before building the selected project."));
            if (requireDesignMode && status.IsDebugging)
                throw VisualStudioToolError.Mark(new InvalidOperationException("Stop the debugger before starting a build."));
        }

        internal Task BuildAsync(VisualStudioBuildTarget target, CancellationToken cancellationToken)
        {
            return backend.RunOnMainThreadAsync(async () =>
            {
                var status = ValidateTarget(target);
                if (status.IsRunning && target.ProjectUniqueName != null)
                    throw VisualStudioToolError.Mark(new InvalidOperationException("A build is already running. Wait for it to finish before building the selected project."));
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var scope = target.ProjectUniqueName ?? "solution";
                using (backend.SubscribeCompleted(() => completion.TrySetResult(true)))
                {
                    // A solution build request joins an existing build instead of starting a second one.
                    if (!status.IsRunning) StartBuild(target, cancellationToken);
                    else if (!backend.GetStatus().IsRunning) return;
                    else CppPilotLog.Info("Waiting for the running build instead of starting " + scope + ".");
                    using (cancellationToken.Register(() => completion.TrySetCanceled()))
                        CppPilotLog.Info("Build finished for " + scope + ": "
                            + await WaitForCompletionAsync(completion, cancellationToken) + ".");
                }
            }, cancellationToken);
        }

        // OnBuildDone is the normal signal, but a missed DTE event must not leave CppPilot waiting
        // forever: also poll the build state and stop once a build that was seen running is idle.
        [SuppressMessage("Usage", "VSTHRD003",
            Justification = "BuildAsync creates this completion source in the same context; a DTE event completes it.")]
        private async Task<string> WaitForCompletionAsync(TaskCompletionSource<bool> completion, CancellationToken cancellationToken)
        {
            const int pollMilliseconds = 500;
            const int maximumPollsBeforeStart = 30;
            var sawRunning = false;
            var idlePolls = 0;
            while (true)
            {
                var finished = await Task.WhenAny(completion.Task, delay(pollMilliseconds, cancellationToken));
                if (finished == completion.Task)
                {
                    await completion.Task;
                    return "completion event";
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (backend.GetStatus().IsRunning)
                {
                    sawRunning = true;
                    idlePolls = 0;
                    continue;
                }
                idlePolls++;
                // Two idle samples let Visual Studio raise a late event before falling back.
                if (sawRunning && idlePolls >= 2) return "build state polling (no completion event)";
                if (!sawRunning && idlePolls >= maximumPollsBeforeStart)
                    return "build state polling (the build was never seen running)";
            }
        }

        internal Task WaitForActiveBuildAsync(CancellationToken cancellationToken, Action? waiting = null)
        {
            return backend.RunOnMainThreadAsync(async () =>
            {
                if (!backend.GetStatus().IsRunning) return;
                waiting?.Invoke();
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (backend.SubscribeCompleted(() => completion.TrySetResult(true)))
                {
                    // Completion can race the initial state check and event subscription.
                    if (!backend.GetStatus().IsRunning) return;
                    using (cancellationToken.Register(() => completion.TrySetCanceled()))
                        await completion.Task;
                    await delay(250, cancellationToken);
                }
            }, cancellationToken);
        }

        internal Task CancelAsync()
        {
            return backend.RunOnMainThreadAsync(() =>
            {
                if (backend.GetStatus().IsRunning) backend.CancelBuild();
                return Task.CompletedTask;
            }, CancellationToken.None);
        }

        internal async Task<string> ReadOutputWhenReadyAsync(CancellationToken cancellationToken)
        {
            Exception? lastUnavailableException = null;
            for (var attempt = 1; attempt <= 8; attempt++)
            {
                string output = string.Empty;
                try
                {
                    await backend.RunOnMainThreadAsync(() =>
                    {
                        output = backend.ReadOutput();
                        return Task.CompletedTask;
                    }, cancellationToken);
                    return output;
                }
                catch (Exception exception) when (exception is COMException || exception.InnerException is COMException)
                {
                    lastUnavailableException = exception;
                    if (attempt == 8) break;
                }
                await delay(Math.Min(100 * attempt, 500), cancellationToken);
            }
            throw new InvalidOperationException("CppPilot could not access the Visual Studio Build output. "
                + "Open View > Output, select 'Build' in the output source list, "
                + "then try Check Last Build Errors again.", lastUnavailableException);
        }
    }
}
