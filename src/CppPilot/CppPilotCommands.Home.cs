using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
    {
        private async Task ShowHomeOnFirstLaunchAsync()
        {
            try
            {
                for (var attempt = 0; attempt < 30; attempt++)
                {
                    await Task.Delay(
                        attempt == 0
                            ? TimeSpan.FromSeconds(2)
                            : TimeSpan.FromSeconds(1),
                        package.DisposalToken);
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                        package.DisposalToken);
                    var version = GetExtensionVersion();
                    var restoredWindow = package is CppPilotPackage cppPilotPackage
                        ? cppPilotPackage.FindExistingToolWindow()
                        : null;
                    if (ShouldOpenHomeOnStartup(
                            userCommandInvoked,
                            activeOperationCancellation != null,
                            preferencesStore.ShouldShowHome(version),
                            restoredWindow != null,
                            HasOpenSolution(dte),
                            debuggerService.GetMode() == dbgDebugMode.dbgDesignMode))
                    {
                        if (restoredWindow != null)
                        {
                            currentToolWindowCaption = CppPilotLocalizer.Text("CppPilot Home");
                            restoredWindow.Caption = currentToolWindowCaption;
                            var view = ConfigureToolWindow(restoredWindow);
                            await PopulateHomeAsync(view, markHomeSeen: true);
                        }
                        else
                        {
                            await OpenHomeAsync();
                        }

                        return;
                    }

                    if (userCommandInvoked || activeOperationCancellation != null)
                    {
                        return;
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not show its welcome page.", exception);
            }
        }

        internal static bool ShouldOpenHomeOnStartup(
            bool commandInvoked,
            bool operationActive,
            bool offerForVersion,
            bool restoredToolWindowExists,
            bool hasOpenSolution,
            bool isDesignMode)
        {
            return !commandInvoked
                && !operationActive
                && (restoredToolWindowExists
                    || (offerForVersion && hasOpenSolution && isDesignMode));
        }

        private void OnSolutionOpened()
        {
            _ = package.JoinableTaskFactory.RunAsync(RefreshRestoredHomeAsync);
        }

        private async Task RefreshRestoredHomeAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    package.DisposalToken);
                if (userCommandInvoked
                    || activeOperationCancellation != null
                    || !(package is CppPilotPackage cppPilotPackage))
                {
                    return;
                }

                var restoredWindow = cppPilotPackage.FindExistingToolWindow();
                if (restoredWindow == null)
                {
                    return;
                }

                currentToolWindowCaption = CppPilotLocalizer.Text("CppPilot Home");
                restoredWindow.Caption = currentToolWindowCaption;
                var view = ConfigureToolWindow(restoredWindow);
                await PopulateHomeAsync(view, markHomeSeen: true);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                CppPilotLog.Error(
                    "CppPilot could not refresh Home after opening the solution.",
                    exception);
            }
        }

        private async Task OpenHomeSafelyAsync()
        {
            try
            {
                await OpenHomeAsync();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task OpenHomeAsync()
        {
            var view = await ShowToolWindowAsync("CppPilot Home");
            await PopulateHomeAsync(view, markHomeSeen: true);
        }

        // Each Home population numbers itself: an earlier one that ends late never overwrites
        // the status shown by a later one.
        private int homePopulation;

        private async Task PopulateHomeAsync(
            CppPilotToolWindowControl view,
            bool markHomeSeen)
        {
            var population = Interlocked.Increment(ref homePopulation);
            var populateStopwatch = Stopwatch.StartNew();
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            var uiSnapshotStopwatch = Stopwatch.StartNew();
            var hasSolution = HasOpenSolution(dte);
            var hasGitWorkspace = HasGitWorkspace(dte);
            var hasSelectedProject = TryGetSelectedProject(dte, out var project)
                && IsCppProject(project);
            var solution = hasSolution
                ? Path.GetFileNameWithoutExtension(dte.Solution.FullName)
                : CppPilotLocalizer.Text("No solution open");
            if (string.IsNullOrWhiteSpace(solution))
            {
                solution = CppPilotLocalizer.Text("Unsaved solution");
            }

            var branch = CppPilotLocalizer.Text(hasGitWorkspace ? "Detecting..." : "Not a Git workspace");
            view.ShowHome(
                solution,
                branch,
                hasSolution,
                hasGitWorkspace,
                hasSelectedProject);
            var workingDirectory = GetWorkingDirectory(dte);
            uiSnapshotStopwatch.Stop();
            var providerTask = Task.Run(
                preferencesStore.GetAgentProvider,
                package.DisposalToken);
            if (markHomeSeen)
            {
                var extensionVersion = GetExtensionVersion();
                await Task.Run(
                    () => preferencesStore.MarkHomeSeen(extensionVersion),
                    package.DisposalToken).ConfigureAwait(false);
            }

            if (hasGitWorkspace)
            {
                try
                {
                    branch = await gitCli.GetCurrentBranchAsync(
                        workingDirectory,
                        package.DisposalToken);
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    branch = "Unavailable";
                    CppPilotLog.Info("CppPilot Home could not read the current Git branch.");
                }

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    package.DisposalToken);
                view.ShowHome(
                    solution,
                    branch,
                    hasSolution,
                    hasGitWorkspace,
                    hasSelectedProject);
            }

            var provider = await providerTask.ConfigureAwait(false);
            var statusTask = ReadHomeAgentCliStatusAsync(
                package.DisposalToken,
                provider);
            var usageTask = ReadHomeProviderUsageAsync(
                forceRefresh: false,
                package.DisposalToken,
                provider);
            var cloudTask = Task.Run(
                () => new
                {
                    CliDetected = CodexCli.FindInstalledExecutable(requiresSandboxHelper: false) != null
                        || ClaudeCli.FindInstalledExecutable() != null,
                    SignedIn = preferencesStore.GetCloudSignIn() != null
                },
                package.DisposalToken);
            _ = LogIfHomeStepIsSlowAsync(statusTask, "the AI CLI status");
            _ = LogIfHomeStepIsSlowAsync(usageTask, "the provider usage");
            await Task.WhenAll(statusTask, usageTask, cloudTask);
            var agentCliStatus = await statusTask;
            var providerUsage = await usageTask;
            var cloud = await cloudTask.ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            if (population != Volatile.Read(ref homePopulation))
            {
                return;
            }
            view.SetAgentProvider(provider);
            view.UpdateHomeAgentCliStatus(agentCliStatus);
            view.UpdateHomeProviderUsage(providerUsage);
            view.UpdateHomeCloud(cloud.CliDetected, cloud.SignedIn);
            populateStopwatch.Stop();
            if (populateStopwatch.ElapsedMilliseconds >= 1000
                || uiSnapshotStopwatch.ElapsedMilliseconds >= 250)
            {
                var totalMilliseconds = populateStopwatch.ElapsedMilliseconds;
                var uiMilliseconds = uiSnapshotStopwatch.ElapsedMilliseconds;
                _ = Task.Run(() => CppPilotLog.Info(
                    "CppPilot Home population took "
                        + totalMilliseconds
                        + " ms total; UI context snapshot took "
                        + uiMilliseconds
                        + " ms."));
            }
        }

        private static async Task LogIfHomeStepIsSlowAsync(Task step, string name)
        {
            if (await Task.WhenAny(step, Task.Delay(TimeSpan.FromSeconds(20))).ConfigureAwait(false) != step)
            {
                CppPilotLog.Info("CppPilot Home is still waiting for " + name + " after 20 s.");
            }
        }

        private async Task<string> ReadHomeProviderUsageAsync(
            bool forceRefresh,
            CancellationToken cancellationToken,
            string? providerOverride = null)
        {
            var provider = providerOverride ?? await Task.Run(
                    preferencesStore.GetAgentProvider,
                    cancellationToken)
                .ConfigureAwait(false);
            if (provider == AgentCliProvider.Claude)
            {
                return CppPilotLocalizer.Text("Usage is managed by Claude CLI.");
            }

            var cloud = await Task.Run(preferencesStore.GetCloudSettings, cancellationToken)
                .ConfigureAwait(false);
            if (cloud != null)
            {
                return await ReadCloudAccountStatusAsync(cloud, cancellationToken);
            }

            var installation = await CodexCli.FindInstallationAsync(
                requiresSandboxHelper: false,
                forceRefresh: false,
                cancellationToken);
            if (installation == null)
            {
                return CppPilotLocalizer.Text("Unavailable because Codex CLI was not found.");
            }

            try
            {
                var snapshot = await CodexUsageReader.ReadAsync(
                    installation.Executable,
                    forceRefresh,
                    cancellationToken);
                return snapshot?.Format(DateTimeOffset.Now)
                    ?? CppPilotLocalizer.Text(
                        "Unavailable for this Codex CLI version or authentication mode.");
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                CppPilotLog.Info("CppPilot Home could not read Codex usage.");
                return CppPilotLocalizer.Text("Usage information is temporarily unavailable.");
            }
        }

        private async Task<string> ReadHomeAgentCliStatusAsync(
            CancellationToken cancellationToken,
            string? providerOverride = null)
        {
            var provider = providerOverride ?? await Task.Run(
                    preferencesStore.GetAgentProvider,
                    cancellationToken)
                .ConfigureAwait(false);
            if (provider == AgentCliProvider.Claude)
            {
                var executable = ClaudeCli.FindInstalledExecutable();
                if (executable == null)
                {
                    return "Claude CLI not found. Open Settings to select it.";
                }

                try
                {
                    var version = await ClaudeCli.ReadVersionAsync(executable, cancellationToken);
                    var compatibility = await ClaudeCli.CheckCompatibilityAsync(
                        executable,
                        cancellationToken);
                    return CppPilotLocalizer.Text(compatibility.IsSupported ? "Claude CLI ready" : "Claude CLI update required")
                        + (version.Length == 0 ? string.Empty : "  ·  " + version);
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    CppPilotLog.Info("CppPilot Home could not verify Claude CLI.");
                    return "Claude CLI found, but the readiness check failed. Open Settings for details.";
                }
            }

            var installation = await CodexCli.FindInstallationAsync(
                requiresSandboxHelper: false,
                forceRefresh: false,
                cancellationToken);
            if (installation == null)
            {
                return "Not found. Open Settings to select or install Codex CLI.";
            }

            try
            {
                var compatibility = await CodexCli.CheckCompatibilityAsync(
                    installation.Executable,
                    cancellationToken);
                var authenticated = preferencesStore.GetCloudSettings() != null
                    || await CodexCli.CheckAuthenticationAsync(
                        installation.Executable,
                        cancellationToken);
                return CppPilotLocalizer.Text(authenticated ? "Signed in" : "Sign-in required")
                    + "  ·  "
                    + CppPilotLocalizer.Text(compatibility.IsSupported ? "Compatible" : "Update required")
                    + "  ·  "
                    + CppPilotLocalizer.Text(installation.HasSandboxHelper ? "Sandbox helper available" : "Sandbox helper missing");
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                CppPilotLog.Info("CppPilot Home could not verify Codex CLI.");
                return "Installed, but the readiness check failed. Open Settings for details.";
            }
        }

        private static string GetExtensionVersion()
        {
            return typeof(CppPilotCommands).Assembly.GetName().Version?.ToString(3)
                ?? "unknown";
        }
    }
}
