using System;
using System.Collections.Generic;
using System.ComponentModel.Design;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Imaging;
using Microsoft.Win32;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using DiagnosticsProcess = System.Diagnostics.Process;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed class ExplainBuildErrorsCommand
    {
        internal const int MaximumCrashStackFrames = 12;
        internal const int MaximumCrashArguments = 20;
        internal const int MaximumCrashLocals = 40;
        internal const int MaximumCrashExpressionNameLength = 160;
        internal const int MaximumCrashExpressionTypeLength = 160;
        internal const int MaximumCrashExpressionValueLength = 500;

        public const int CommandId = 0x0100;
        public const int CheckLastBuildCommandId = 0x0101;
        public const int CheckSelectedProjectCommandId = 0x0102;
        public const int CheckLastBuildWarningsCommandId = 0x0103;
        public const int ReviewCurrentChangesCommandId = 0x0104;
        public const int ReviewBranchChangesCommandId = 0x0105;
        public const int ReviewEntireCurrentFileCommandId = 0x0106;
        public const int ReviewCurrentFileChangesCommandId = 0x0107;
        public const int CodexChatCommandId = 0x0108;
        public const int CodexSettingsCommandId = 0x0109;
        public const int HomeCommandId = 0x010A;
        public const int FixSelectedDiagnosticCommandId = 0x010B;
        public static readonly Guid CommandSet = new Guid("c5c49e45-18c6-4cfa-9bb7-c2e7b46f8fa6");
        private const string VisualCppProjectKind =
            "{BC8A1FFA-BEE3-4634-8014-F334798102B3}";
        private const int MaximumBuildOutputCharacters = 1_000_000;

        private readonly AsyncPackage package;
        private readonly DTE2 dte;
        private readonly CodexCli codexCli;
        private readonly GitCli gitCli = new GitCli();
        private readonly ChatHistoryStore chatHistoryStore = new ChatHistoryStore();
        private readonly BackgroundPersistenceQueue chatHistoryPersistence =
            new BackgroundPersistenceQueue();
        private readonly CppPilotPreferencesStore preferencesStore;
        private readonly List<ChatConversation> chatHistory =
            new List<ChatConversation>();
        private bool chatHistoryLoaded;
        private CppPilotToolWindowControl? toolWindowControl;
        private string? latestDiagnostics;
        private string? latestWorkingDirectory;
        private string? latestWarningWorkingDirectory;
        private string? latestReviewFindings;
        private string? latestReviewedPatch;
        private string? latestReviewScope;
        private string? latestCrashContext;
        private string? latestCrashAnalysis;
        private string? latestCrashWorkingDirectory;
        private GitActionChanges? latestCodexChanges;
        private string? codexChatSessionId;
        private string? codexChatWorkingDirectory;
        private ChatConversation? activeChatConversation;
        private Func<DTE2, CancellationToken, Task>? rebuildAfterFix;
        private string latestRebuildScope = string.Empty;
        private BuildDiagnostic? selectedVisualStudioDiagnostic;
        private IReadOnlyList<VisualStudioDiagnosticChoice> latestErrorChoices =
            Array.Empty<VisualStudioDiagnosticChoice>();
        private string latestFixContextFingerprint = string.Empty;
        private CancellationTokenSource? activeOperationCancellation;
        private readonly DebuggerEvents debuggerEvents;
        private readonly SolutionEvents solutionEvents;
        private CrashAnalysisInfoBar? crashInfoBar;
        private TelemetryConsentInfoBar? telemetryConsentInfoBar;
        private AgentPermissionInfoBar? agentPermissionInfoBar;
        private AgentPermissionDetailsWindow? agentPermissionDetailsWindow;
        private readonly AgentPermissionRequestQueue agentPermissionQueue =
            new AgentPermissionRequestQueue();
        private readonly AgentPermissionHistory agentPermissionHistory =
            new AgentPermissionHistory();
        private bool activeOperationHadError;
        private bool userCommandInvoked;
        private dbgEventReason lastDebuggerBreakReason;
        private string currentToolWindowCaption = "CppPilot";

        private CancellationToken CurrentOperationToken =>
            activeOperationCancellation?.Token ?? package.DisposalToken;

        private ExplainBuildErrorsCommand(
            AsyncPackage package,
            OleMenuCommandService commandService,
            DTE2 dte,
            CppPilotPreferencesStore preferencesStore,
            string selectedUiLanguage)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            this.package = package ?? throw new ArgumentNullException(nameof(package));
            this.dte = dte ?? throw new ArgumentNullException(nameof(dte));
            this.preferencesStore = preferencesStore
                ?? throw new ArgumentNullException(nameof(preferencesStore));
            try
            {
                CppPilotLocalizer.Configure(dte.LocaleID, selectedUiLanguage);
            }
            catch (Exception exception)
            {
                CppPilotLocalizer.Configure(0, selectedUiLanguage);
                CppPilotLog.Error("CppPilot could not read the Visual Studio UI language.", exception);
            }
            try
            {
                CppPilotTelemetry.SetVisualStudioVersion(dte.Version);
            }
            catch (Exception exception)
            {
                CppPilotTelemetry.SetVisualStudioVersion(null);
                CppPilotLog.Error("CppPilot could not identify the Visual Studio family.", exception);
            }
            codexCli = new CodexCli
            {
                MissingExecutableHandler = EnsureCodexCliAsync,
                MissingClaudeExecutableHandler = EnsureClaudeCliAsync,
                AuthenticationRequiredHandler = AuthenticateCodexCliAsync,
                PermissionRequestedHandler = RequestAgentPermissionAsync,
                ModelOverrideProvider = preferencesStore.GetAgentModel,
                ProviderProvider = preferencesStore.GetAgentProvider,
                StatusObserved = status =>
                    CppPilotTelemetry.TrackCodexStatus(preferencesStore, status)
            };
            debuggerEvents = dte.Events.DebuggerEvents;
            debuggerEvents.OnEnterBreakMode += OnEnterBreakMode;
            solutionEvents = dte.Events.SolutionEvents;
            solutionEvents.Opened += OnSolutionOpened;
            var homeCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(OpenHomeSafelyAsync);
                },
                new CommandID(CommandSet, HomeCommandId));
            homeCommand.Text = CppPilotLocalizer.Text("Home");
            homeCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(homeCommand, activeOperationCancellation == null);
            commandService.AddCommand(homeCommand);

            var command = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(CheckBuildAsync));
                },
                new CommandID(CommandSet, CommandId));
            command.Text = CppPilotLocalizer.Text("Build Solution and Check Errors");
            command.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(command, HasOpenSolution(dte));
            commandService.AddCommand(command);

            var checkLastBuildCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(CheckLastBuildAsync));
                },
                new CommandID(CommandSet, CheckLastBuildCommandId));
            checkLastBuildCommand.Text = CppPilotLocalizer.Text("Check Last Build Errors");
            checkLastBuildCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(checkLastBuildCommand, HasOpenSolution(dte));
            commandService.AddCommand(checkLastBuildCommand);

            var checkSelectedProjectCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(CheckSelectedProjectAsync));
                },
                new CommandID(CommandSet, CheckSelectedProjectCommandId));
            checkSelectedProjectCommand.Text = CppPilotLocalizer.Text(
                "Build Selected Project and Check Errors");
            checkSelectedProjectCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(
                    checkSelectedProjectCommand,
                    TryGetSelectedProject(dte, out var project) && IsCppProject(project));
            commandService.AddCommand(checkSelectedProjectCommand);

            var checkLastBuildWarningsCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(CheckLastBuildWarningsAsync));
                },
                new CommandID(CommandSet, CheckLastBuildWarningsCommandId));
            checkLastBuildWarningsCommand.Text = CppPilotLocalizer.Text(
                "Check Last Build Warnings");
            checkLastBuildWarningsCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(checkLastBuildWarningsCommand, HasOpenSolution(dte));
            commandService.AddCommand(checkLastBuildWarningsCommand);

            var fixSelectedDiagnosticCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(OpenErrorFixPickerAsync));
                },
                new CommandID(CommandSet, FixSelectedDiagnosticCommandId));
            fixSelectedDiagnosticCommand.Text = CppPilotLocalizer.Text("Fix with CppPilot");
            fixSelectedDiagnosticCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(
                    fixSelectedDiagnosticCommand,
                    VisualStudioErrorListSelection.ShouldEnableCommand(
                        HasOpenSolution(dte),
                        activeOperationCancellation != null));
            commandService.AddCommand(fixSelectedDiagnosticCommand);

            var reviewCurrentChangesCommand = new OleMenuCommand(
                (_, __) =>
                {
                    _ = package.JoinableTaskFactory.RunAsync(
                        StartCurrentChangesReviewAsync);
                },
                new CommandID(CommandSet, ReviewCurrentChangesCommandId));
            reviewCurrentChangesCommand.Text = CppPilotLocalizer.Text(
                "Review Current Changes");
            reviewCurrentChangesCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(reviewCurrentChangesCommand, HasGitWorkspace(dte));
            commandService.AddCommand(reviewCurrentChangesCommand);

            var reviewBranchChangesCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(ReviewBranchChangesAsync));
                },
                new CommandID(CommandSet, ReviewBranchChangesCommandId));
            reviewBranchChangesCommand.Text = CppPilotLocalizer.Text("Review Branch Changes");
            reviewBranchChangesCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(reviewBranchChangesCommand, HasGitWorkspace(dte));
            commandService.AddCommand(reviewBranchChangesCommand);

            var reviewEntireCurrentFileCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(ReviewEntireCurrentFileAsync));
                },
                new CommandID(CommandSet, ReviewEntireCurrentFileCommandId));
            reviewEntireCurrentFileCommand.Text = CppPilotLocalizer.Text(
                "Review Entire Current File");
            reviewEntireCurrentFileCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(
                    reviewEntireCurrentFileCommand,
                    HasActiveCppDocument(dte));
            commandService.AddCommand(reviewEntireCurrentFileCommand);

            var reviewCurrentFileChangesCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(ReviewCurrentFileChangesAsync));
                },
                new CommandID(CommandSet, ReviewCurrentFileChangesCommandId));
            reviewCurrentFileChangesCommand.Text = CppPilotLocalizer.Text(
                "Review Changes in Current File");
            reviewCurrentFileChangesCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(
                    reviewCurrentFileChangesCommand,
                    HasActiveCppDocument(dte) && HasGitWorkspace(dte));
            commandService.AddCommand(reviewCurrentFileChangesCommand);

            var codexChatCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    CppPilotLog.Info("Command invoked: AI Chat.");
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(OpenCodexChatAsync));
                },
                new CommandID(CommandSet, CodexChatCommandId));
            codexChatCommand.Text = CppPilotLocalizer.Text("AI Chat...");
            commandService.AddCommand(codexChatCommand);

            var codexSettingsCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(ConfigureCodexCliAsync));
                },
                new CommandID(CommandSet, CodexSettingsCommandId));
            codexSettingsCommand.Text = CppPilotLocalizer.Text("AI CLI Settings...");
            commandService.AddCommand(codexSettingsCommand);

            GitChangesReviewButton.Initialize(
                StartCurrentChangesReviewAsync,
                StartCommitMessageGenerationAsync,
                CancelCurrentOperationAsync,
                () => HasGitWorkspace(dte) && activeOperationCancellation == null);

            _ = package.JoinableTaskFactory.RunAsync(ShowHomeOnFirstLaunchAsync);
        }

        private Task StartCurrentChangesReviewAsync()
        {
            userCommandInvoked = true;
            return RunOperationAsync(ReviewCurrentChangesAsync);
        }

        private async Task<string?> StartCommitMessageGenerationAsync()
        {
            userCommandInvoked = true;
            string? message = null;
            var completed = await RunOperationAsync(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                var currentDte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (currentDte == null)
                {
                    throw new InvalidOperationException(
                        "Visual Studio did not provide the DTE service.");
                }

                var workingDirectory = GetWorkingDirectory(currentDte);
                var changes = await gitCli.GetCommitMessageContextAsync(
                    workingDirectory,
                    CurrentOperationToken);
                message = await codexCli.GenerateCommitMessageAsync(
                    changes,
                    CppPilotLocalizer.Language,
                    workingDirectory,
                    null,
                    CurrentOperationToken);
                CurrentOperationToken.ThrowIfCancellationRequested();
            });
            return completed ? message : null;
        }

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
                            dte.Debugger.CurrentMode == dbgDebugMode.dbgDesignMode))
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

        private async Task PopulateHomeAsync(
            CppPilotToolWindowControl view,
            bool markHomeSeen)
        {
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
                : "No solution open";
            if (string.IsNullOrWhiteSpace(solution))
            {
                solution = "Unsaved solution";
            }

            var branch = hasGitWorkspace ? "Detecting..." : "Not a Git workspace";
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
            var statusTask = ReadHomeCodexStatusAsync(
                package.DisposalToken,
                provider);
            var usageTask = ReadHomeCodexUsageAsync(
                forceRefresh: false,
                package.DisposalToken,
                provider);
            await Task.WhenAll(statusTask, usageTask);
            var codexStatus = await statusTask;
            var codexUsage = await usageTask;
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            view.SetAgentProvider(provider);
            view.UpdateHomeCodexStatus(codexStatus);
            view.UpdateHomeCodexUsage(codexUsage);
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

        private async Task<string> ReadHomeCodexUsageAsync(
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

            var installation = await CodexCli.FindInstallationAsync(
                requiresSandboxHelper: false,
                forceRefresh: false,
                cancellationToken);
            if (installation == null)
            {
                return "Unavailable because Codex CLI was not found.";
            }

            try
            {
                var snapshot = await CodexUsageReader.ReadAsync(
                    installation.Executable,
                    forceRefresh,
                    cancellationToken);
                return snapshot?.Format(DateTimeOffset.Now)
                    ?? "Unavailable for this Codex CLI version or authentication mode.";
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                CppPilotLog.Info("CppPilot Home could not read Codex usage.");
                return "Usage information is temporarily unavailable.";
            }
        }

        private async Task<string> ReadHomeCodexStatusAsync(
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
                    return "Claude CLI "
                        + (compatibility.IsSupported ? "ready" : "update required")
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
                var authenticated = await CodexCli.CheckAuthenticationAsync(
                    installation.Executable,
                    cancellationToken);
                return (authenticated ? "Signed in" : "Sign-in required")
                    + "  ·  "
                    + (compatibility.IsSupported ? "Compatible" : "Update required")
                    + "  ·  Sandbox helper "
                    + (installation.HasSandboxHelper ? "available" : "missing");
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                CppPilotLog.Info("CppPilot Home could not verify Codex CLI.");
                return "Installed, but the readiness check failed. Open Settings for details.";
            }
        }

        private static string GetExtensionVersion()
        {
            return typeof(ExplainBuildErrorsCommand).Assembly.GetName().Version?.ToString(3)
                ?? "unknown";
        }

        private void OnEnterBreakMode(
            dbgEventReason reason,
            ref dbgExecutionAction executionAction)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!ShouldOfferCrashNotification(
                    preferencesStore.GetCrashNotificationsEnabled(),
                    reason,
                    IsCppDocument(dte.ActiveDocument),
                    isConfiguredUserBreakpoint: false))
            {
                return;
            }

            lastDebuggerBreakReason = reason;
            _ = package.JoinableTaskFactory.RunAsync(
                () => ShowCrashAnalysisNotificationAsync(reason));
        }

        private async Task ShowCrashAnalysisNotificationAsync(dbgEventReason reason)
        {
            try
            {
                await ShowCrashAnalysisNotificationCoreAsync(reason);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                CppPilotLog.Error(
                    "CppPilot could not show the debugger analysis notification.",
                    exception);
            }
        }

        private async Task ShowCrashAnalysisNotificationCoreAsync(dbgEventReason reason)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            var isConfiguredUserBreakpoint = false;
            if (reason == dbgEventReason.dbgEventReasonBreakpoint)
            {
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                isConfiguredUserBreakpoint = dte != null
                    && IsConfiguredUserBreakpointHit(dte);
            }

            if (!ShouldOfferCrashNotification(
                    preferencesStore.GetCrashNotificationsEnabled(),
                    reason,
                    isCppDocument: true,
                    isConfiguredUserBreakpoint))
            {
                return;
            }

            var infoBarFactory = await package.GetServiceAsync(typeof(SVsInfoBarUIFactory))
                as IVsInfoBarUIFactory;
            var shell = await package.GetServiceAsync(typeof(SVsShell)) as IVsShell;
            if (infoBarFactory == null || shell == null)
            {
                return;
            }

            ErrorHandler.ThrowOnFailure(shell.GetProperty(
                (int)__VSSPROPID7.VSSPROPID_MainWindowInfoBarHost,
                out var hostObject));
            if (!(hostObject is IVsInfoBarHost host))
            {
                return;
            }

            crashInfoBar?.Close();
            var notificationText = reason == dbgEventReason.dbgEventReasonExceptionThrown
                || reason == dbgEventReason.dbgEventReasonExceptionNotHandled
                ? CppPilotLocalizer.Text(
                    "CppPilot detected an exception. Analyze the current call stack and local variables?")
                : CppPilotLocalizer.Text(
                    "CppPilot detected a breakpoint or native debug break. Analyze the current call stack and local variables?");
            var analyzeLabel = CppPilotLocalizer.Text("Analyze crash");
            var disableLabel = CppPilotLocalizer.Text("Don't show again");
            var model = new InfoBarModel(
                notificationText,
                new[]
                {
                    new InfoBarButton(analyzeLabel),
                    new InfoBarButton(disableLabel)
                },
                KnownMonikers.StatusInformation,
                isCloseButtonVisible: true);
            var element = infoBarFactory.CreateInfoBar(model);
            var notification = new CrashAnalysisInfoBar(
                package,
                () => RunOperationAsync(AnalyzeCurrentCrashAsync),
                () =>
                {
                    preferencesStore.SetCrashNotificationsEnabled(false);
                    crashInfoBar = null;
                },
                analyzeLabel,
                disableLabel);
            notification.Attach(element);
            crashInfoBar = notification;
            host.AddInfoBar(element);
        }

        private async Task<AgentPermissionDecision> RequestAgentPermissionAsync(
            AgentPermissionRequest request,
            CancellationToken cancellationToken)
        {
            return await agentPermissionQueue.EnqueueAsync(async () =>
            {
                var decision = AgentPermissionDecision.Deny;
                try
                {
                    if (preferencesStore.IsAgentPermissionGranted(request))
                    {
                        decision = AgentPermissionDecision.AlwaysAllowForProject;
                    }
                    else
                    {
                        decision = await ShowAgentPermissionAsync(request, cancellationToken);
                        if (decision == AgentPermissionDecision.AlwaysAllowForProject)
                        {
                            preferencesStore.RememberAgentPermission(request);
                        }
                    }
                    return decision;
                }
                finally
                {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    agentPermissionHistory.Add(new AgentPermissionHistoryEntry(
                        request,
                        decision,
                        DateTime.UtcNow));
                    agentPermissionDetailsWindow?.UpdateContent(
                        null,
                        agentPermissionHistory.Snapshot());
                }
            }, cancellationToken);
        }

        private async Task<AgentPermissionDecision> ShowAgentPermissionAsync(
            AgentPermissionRequest request,
            CancellationToken cancellationToken)
        {
            var isGitRepositoryScope = await Task.Run(
                () => CppPilotPreferencesStore.IsPermissionScopeGitRepository(
                    request.WorkingDirectory),
                cancellationToken).ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var infoBarFactory = await package.GetServiceAsync(typeof(SVsInfoBarUIFactory))
                as IVsInfoBarUIFactory;
            var shell = await package.GetServiceAsync(typeof(SVsShell)) as IVsShell;
            if (infoBarFactory == null || shell == null)
            {
                return AgentPermissionDecision.Deny;
            }

            ErrorHandler.ThrowOnFailure(shell.GetProperty(
                (int)__VSSPROPID7.VSSPROPID_MainWindowInfoBarHost,
                out var hostObject));
            if (!(hostObject is IVsInfoBarHost host))
            {
                return AgentPermissionDecision.Deny;
            }

            agentPermissionInfoBar?.Close();
            var allowOnceLabel = CppPilotLocalizer.Text("Allow once");
            var allowOperationLabel = CppPilotLocalizer.Text("Allow until this request ends");
            var alwaysAllowLabel = CreatePersistentPermissionLabel(
                request,
                isGitRepositoryScope);
            var denyLabel = CppPilotLocalizer.Text("Deny");
            var detailsLabel = CppPilotLocalizer.Text("View details");
            var details = request.Summary.Replace('\r', ' ').Replace('\n', ' ');
            if (details.Length > 360)
            {
                details = details.Substring(0, 220)
                    + " ... "
                    + details.Substring(details.Length - 120);
            }
            var message = CppPilotLocalizer.Format(
                "{0} requests permission to {1}.",
                request.Provider,
                CppPilotLocalizer.Text(request.Action));
            if (!string.IsNullOrWhiteSpace(details))
            {
                message += "  " + details.Replace('\r', ' ').Replace('\n', ' ');
            }

            var model = new InfoBarModel(
                message,
                new IVsInfoBarActionItem[]
                {
                    new InfoBarHyperlink(detailsLabel),
                    new InfoBarButton(allowOnceLabel),
                    new InfoBarButton(allowOperationLabel),
                    new InfoBarButton(alwaysAllowLabel),
                    new InfoBarButton(denyLabel)
                },
                KnownMonikers.StatusWarning,
                isCloseButtonVisible: true);
            var element = infoBarFactory.CreateInfoBar(model);
            var prompt = new AgentPermissionInfoBar(
                allowOnceLabel,
                allowOperationLabel,
                alwaysAllowLabel,
                denyLabel,
                detailsLabel,
                () => ShowAgentPermissionDetails(request));
            prompt.Attach(element);
            agentPermissionInfoBar = prompt;
            host.AddInfoBar(element);

            try
            {
                using (cancellationToken.Register(prompt.Cancel))
                {
                    var decision = await prompt.Decision;
                    cancellationToken.ThrowIfCancellationRequested();
                    return decision;
                }
            }
            finally
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (ReferenceEquals(agentPermissionInfoBar, prompt))
                {
                    agentPermissionInfoBar = null;
                }
                prompt.Close();
            }
        }

        private void ShowAgentPermissionDetails(AgentPermissionRequest request)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (agentPermissionDetailsWindow == null)
            {
                agentPermissionDetailsWindow = new AgentPermissionDetailsWindow();
                agentPermissionDetailsWindow.Closed += (_, __) =>
                    agentPermissionDetailsWindow = null;
                try
                {
#if VS2019
                    var handle = new IntPtr(dte.MainWindow.HWnd);
#else
                    var handle = dte.MainWindow.HWnd;
#endif
                    if (handle != IntPtr.Zero)
                    {
                        new System.Windows.Interop.WindowInteropHelper(
                            agentPermissionDetailsWindow).Owner = handle;
                    }
                }
                catch (Exception exception)
                {
                    CppPilotLog.Error(
                        "CppPilot could not attach the permission details window.",
                        exception);
                }
                agentPermissionDetailsWindow.Show();
            }
            agentPermissionDetailsWindow.UpdateContent(
                request,
                agentPermissionHistory.Snapshot());
            if (agentPermissionDetailsWindow.WindowState == System.Windows.WindowState.Minimized)
            {
                agentPermissionDetailsWindow.WindowState = System.Windows.WindowState.Normal;
            }
            agentPermissionDetailsWindow.Activate();
        }

        internal static string CreatePersistentPermissionLabel(
            AgentPermissionRequest request,
            bool isGitRepositoryScope)
        {
            if (request.HasReusablePersistentScope)
            {
                return CppPilotLocalizer.Format(
                    isGitRepositoryScope
                        ? "Always allow {0} when working in this repository"
                        : "Always allow {0} when working in this folder",
                    CppPilotLocalizer.Text(request.PersistentScopeDisplay));
            }

            return CppPilotLocalizer.Text(
                isGitRepositoryScope
                    ? "Remember this exact request in this repository"
                    : "Remember this exact request in this working folder");
        }

        internal static bool ShouldOfferCrashNotification(
            bool notificationsEnabled,
            dbgEventReason reason,
            bool isCppDocument,
            bool isConfiguredUserBreakpoint)
        {
            if (!notificationsEnabled || !isCppDocument)
            {
                return false;
            }

            if (reason == dbgEventReason.dbgEventReasonBreakpoint)
            {
                return !isConfiguredUserBreakpoint;
            }

            return reason == dbgEventReason.dbgEventReasonExceptionThrown
                || reason == dbgEventReason.dbgEventReasonExceptionNotHandled;
        }

        private static bool IsConfiguredUserBreakpointHit(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var breakpoint = dte.Debugger.BreakpointLastHit;
                if (breakpoint == null || !breakpoint.Enabled)
                {
                    return false;
                }

                var activeDocument = dte.ActiveDocument;
                var selection = activeDocument?.Selection as TextSelection;
                if (activeDocument != null
                    && selection != null
                    && breakpoint.FileLine == selection.ActivePoint.Line
                    && AreSameSourceFile(breakpoint.File, activeDocument.FullName))
                {
                    return true;
                }

                var breakpointFunction = breakpoint.FunctionName;
                var currentFunction = dte.Debugger.CurrentStackFrame?.FunctionName;
                return string.IsNullOrWhiteSpace(breakpoint.File)
                    && !string.IsNullOrWhiteSpace(breakpointFunction)
                    && !string.IsNullOrWhiteSpace(currentFunction)
                    && (currentFunction!.IndexOf(
                            breakpointFunction!,
                            StringComparison.OrdinalIgnoreCase) >= 0
                        || breakpointFunction!.IndexOf(
                            currentFunction!,
                            StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch (COMException)
            {
                return false;
            }
        }

        private static bool AreSameSourceFile(string breakpointFile, string documentFile)
        {
            if (string.IsNullOrWhiteSpace(breakpointFile)
                || string.IsNullOrWhiteSpace(documentFile))
            {
                return false;
            }

            try
            {
                if (Path.IsPathRooted(breakpointFile))
                {
                    return string.Equals(
                        Path.GetFullPath(breakpointFile),
                        Path.GetFullPath(documentFile),
                        StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is NotSupportedException
                || exception is PathTooLongException)
            {
                return false;
            }

            return string.Equals(
                Path.GetFileName(breakpointFile),
                Path.GetFileName(documentFile),
                StringComparison.OrdinalIgnoreCase);
        }

        private async Task AnalyzeCurrentCrashAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException(
                        "Visual Studio did not provide the DTE service.");
                }

                if (dte.Debugger.CurrentMode != dbgDebugMode.dbgBreakMode)
                {
                    throw new InvalidOperationException(
                        "The debugger is no longer paused. Reproduce the crash and try again.");
                }

                var view = await ShowToolWindowAsync("CppPilot Crash Analysis");
                ClearFixState();
                view.ShowAnalyzingCrash();
                var workingDirectory = GetWorkingDirectory(dte);
                latestWorkingDirectory = workingDirectory;
                var crashContext = CaptureDebuggerContext(dte, lastDebuggerBreakReason);
                latestCrashContext = crashContext;
                latestCrashWorkingDirectory = workingDirectory;
                var progress = CreateOperationProgress(view);
                var analysis = await codexCli.AnalyzeCrashAsync(
                    crashContext,
                    workingDirectory,
                    progress,
                    CurrentOperationToken);
                latestCrashAnalysis = analysis;

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                view.ShowCrashAnalysis(analysis);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task FixCrashAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                var crashContext = latestCrashContext;
                var crashAnalysis = latestCrashAnalysis;
                var workingDirectory = latestCrashWorkingDirectory;
                if (string.IsNullOrWhiteSpace(crashContext)
                    || string.IsNullOrWhiteSpace(crashAnalysis)
                    || string.IsNullOrWhiteSpace(workingDirectory))
                {
                    return;
                }

                var view = await ShowToolWindowAsync("CppPilot Crash Analysis");
                view.ShowFixingCrash();
                var progress = CreateOperationProgress(view);
                var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory!);
                var fixSummary = await codexCli.FixCrashAsync(
                    crashContext!,
                    crashAnalysis!,
                    workingDirectory!,
                    progress,
                    CurrentOperationToken);
                var changes = await FindCodexChangesAsync(snapshot);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                latestCrashContext = null;
                latestCrashAnalysis = null;
                latestCrashWorkingDirectory = null;
                view.ShowCrashFixApplied(fixSummary);
                OfferCodexChangesReview(view, changes);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private static string CaptureDebuggerContext(
            DTE2 dte,
            dbgEventReason reason)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var debugger = dte.Debugger;
            var currentThread = debugger.CurrentThread
                ?? throw new InvalidOperationException(
                    "Visual Studio did not expose the current debugger thread.");
            var currentFrame = debugger.CurrentStackFrame
                ?? throw new InvalidOperationException(
                    "Visual Studio did not expose the current stack frame.");
            var context = new StringBuilder();
            context.AppendLine("Break reason: " + reason);
            var activeDocument = dte.ActiveDocument;
            var selection = activeDocument?.Selection as TextSelection;
            if (activeDocument != null)
            {
                context.AppendLine(
                    "Current source: "
                    + activeDocument.FullName
                    + (selection == null
                        ? string.Empty
                        : ":" + selection.ActivePoint.Line));
            }

            context.AppendLine(
                "Current frame: "
                + FormatStackFrame(currentFrame));
            context.AppendLine();
            context.AppendLine("CALL STACK:");

            var frameCount = 0;
            try
            {
                foreach (EnvDTE.StackFrame frame in currentThread.StackFrames)
                {
                    if (frameCount >= MaximumCrashStackFrames)
                    {
                        context.AppendLine("... additional frames omitted");
                        break;
                    }

                    context.AppendLine("#" + frameCount + " " + FormatStackFrame(frame));
                    frameCount++;
                }
            }
            catch (COMException exception)
            {
                context.AppendLine("Call stack unavailable: " + exception.Message);
            }

            try
            {
                AppendExpressions(
                    context,
                    "ARGUMENTS",
                    currentFrame.Arguments,
                    MaximumCrashArguments);
            }
            catch (COMException exception)
            {
                context.AppendLine().AppendLine(
                    "ARGUMENTS unavailable: " + exception.Message);
            }

            try
            {
                AppendExpressions(
                    context,
                    "LOCALS",
                    currentFrame.Locals,
                    MaximumCrashLocals);
            }
            catch (COMException exception)
            {
                context.AppendLine().AppendLine(
                    "LOCALS unavailable: " + exception.Message);
            }

            return context.ToString();
        }

        private static string FormatStackFrame(EnvDTE.StackFrame frame)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var location = string.IsNullOrWhiteSpace(frame.Module)
                    ? string.Empty
                    : " [" + frame.Module + "]";
                return frame.FunctionName + location;
            }
            catch (COMException)
            {
                return "[frame unavailable]";
            }
        }

        private static void AppendExpressions(
            StringBuilder context,
            string title,
            Expressions expressions,
            int maximumCount)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            context.AppendLine().AppendLine(title + ":");
            var count = 0;
            foreach (Expression expression in expressions)
            {
                if (count >= maximumCount)
                {
                    context.AppendLine("... additional values omitted");
                    break;
                }

                context.AppendLine(
                    "- "
                    + TruncateDebuggerValue(
                        expression.Name,
                        MaximumCrashExpressionNameLength)
                    + " : "
                    + TruncateDebuggerValue(
                        expression.Type,
                        MaximumCrashExpressionTypeLength)
                    + " = "
                    + TruncateDebuggerValue(
                        expression.Value,
                        MaximumCrashExpressionValueLength));
                count++;
            }
        }

        internal static string TruncateDebuggerValue(string? value, int maximumLength)
        {
            var normalized = (value ?? string.Empty)
                .Replace("\r\n", " ")
                .Replace('\r', ' ')
                .Replace('\n', ' ');
            if (maximumLength <= 0)
            {
                return normalized.Length == 0 ? string.Empty : "...";
            }

            return normalized.Length <= maximumLength
                ? normalized
                : normalized.Substring(0, maximumLength).TrimEnd() + "...";
        }

        private async Task<bool> RunOperationAsync(
            Func<Task> operation,
            bool preserveChat = false,
            string? providerOverride = null)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            if (activeOperationCancellation != null)
            {
                var activeView = await ShowToolWindowAsync();
                activeView.AppendActivity(
                    "CppPilot is already running another operation.");
                return false;
            }

            var operationName = operation.Method.Name;
            var operationTimer = Stopwatch.StartNew();
            var operationOutcome = "completed";
            activeOperationHadError = false;
            CppPilotLog.Info("Operation started: " + operationName);
            using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
                package.DisposalToken))
            {
                activeOperationCancellation = cancellation;
                toolWindowControl?.HideHome();
                var provider = providerOverride ?? await Task.Run(
                        preferencesStore.GetAgentProvider,
                        cancellation.Token)
                    .ConfigureAwait(false);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    cancellation.Token);
                toolWindowControl?.SetAgentProvider(provider);
                toolWindowControl?.SetOperationActive(true);
                try
                {
                    await operation();
                    return true;
                }
                catch (OperationCanceledException)
                {
                    operationOutcome = "cancelled";
                    return false;
                }
                catch (Exception exception)
                {
                    operationOutcome = "failed";
                    CppPilotLog.Error("An unhandled CppPilot operation failed.", exception);
                    try
                    {
                        await ShowExceptionAsync(exception);
                    }
                    catch (Exception displayException)
                    {
                        CppPilotLog.Error(
                            "CppPilot could not display an operation error.",
                            displayException);
                    }

                    return false;
                }
                finally
                {
                    if (cancellation.IsCancellationRequested)
                    {
                        operationOutcome = "cancelled";
                    }

                    operationTimer.Stop();
                    if (activeOperationHadError && operationOutcome == "completed")
                    {
                        operationOutcome = "failed";
                    }

                    CppPilotLog.Info(
                        "Operation "
                            + operationOutcome
                            + ": "
                            + operationName
                            + " ("
                            + operationTimer.Elapsed
                            + ").");
                    CppPilotTelemetry.TrackOperation(
                        preferencesStore,
                        operationName,
                        operationOutcome,
                        operationTimer.Elapsed);
                    var wasCancelled = cancellation.IsCancellationRequested
                        && !package.DisposalToken.IsCancellationRequested;
                    activeOperationCancellation = null;
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    toolWindowControl?.SetOperationActive(false);
                    if (wasCancelled && !preserveChat)
                    {
                        toolWindowControl?.ShowCancelled();
                    }

                    if (operationOutcome == "completed"
                        && !cancellation.IsCancellationRequested
                        && IsTelemetryEligibleOperation(operationName)
                        && CppPilotTelemetry.IsConfigured
                        && preferencesStore.ShouldInviteForTelemetry())
                    {
                        await ShowTelemetryInvitationAsync();
                    }
                }
            }
        }

        private async Task ShowTelemetryInvitationAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                var factory = await package.GetServiceAsync(typeof(SVsInfoBarUIFactory))
                    as IVsInfoBarUIFactory;
                var shell = await package.GetServiceAsync(typeof(SVsShell)) as IVsShell;
                if (factory == null || shell == null) return;
                ErrorHandler.ThrowOnFailure(shell.GetProperty(
                    (int)__VSSPROPID7.VSSPROPID_MainWindowInfoBarHost, out var hostObject));
                if (!(hostObject is IVsInfoBarHost host)) return;

                var model = new InfoBarModel(
                    "Help improve CppPilot by sharing anonymous usage, technical failures, and AI CLI status. No code, prompts, paths, or build output are collected.",
                    new IVsInfoBarActionItem[]
                    {
                        new InfoBarButton("Enable anonymous telemetry"),
                        new InfoBarButton("No thanks"),
                        new InfoBarButton("Privacy details")
                    },
                    KnownMonikers.StatusInformation,
                    isCloseButtonVisible: true);
                var element = factory.CreateInfoBar(model);
                telemetryConsentInfoBar = new TelemetryConsentInfoBar(
                    enabled => preferencesStore.SetTelemetryConsent(enabled));
                telemetryConsentInfoBar.Attach(element);
                host.AddInfoBar(element);
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not display the telemetry choice.", exception);
            }
        }

        private static bool IsTelemetryEligibleOperation(string operationName)
        {
            return operationName.IndexOf(
                    "ConfigureCodexCli",
                    StringComparison.Ordinal) < 0
                && operationName.IndexOf(
                    "OpenCodexChat",
                    StringComparison.Ordinal) < 0;
        }

        private IProgress<string> CreateOperationProgress(
            CppPilotToolWindowControl view)
        {
            var operation = activeOperationCancellation;
            return new Progress<string>(line =>
            {
                if (operation == null
                    || !ReferenceEquals(activeOperationCancellation, operation)
                    || operation.IsCancellationRequested)
                {
                    return;
                }

                view.AppendActivity(line);
            });
        }

        private async Task<string> RunChatOperationAsync(
            string prompt,
            IReadOnlyList<string> imagePaths,
            IReadOnlyList<string> filePaths)
        {
            var result = "CppPilot is already running another operation.";
            var chatProvider = activeChatConversation?.Provider;
            await RunOperationAsync(
                async () =>
                {
                    result = await SendCodexChatPromptAsync(
                        prompt,
                        imagePaths,
                        filePaths);
                },
                preserveChat: true,
                providerOverride: chatProvider);
            return result;
        }

        private async Task CancelCurrentOperationAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var cancellation = activeOperationCancellation;
            if (cancellation == null || cancellation.IsCancellationRequested)
            {
                return;
            }

            toolWindowControl?.AppendActivity("Cancellation requested...");
            cancellation.Cancel();

            var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
            if (dte != null
                && dte.Solution.SolutionBuild.BuildState
                    == vsBuildState.vsBuildStateInProgress)
            {
                try
                {
                    dte.ExecuteCommand("Build.Cancel");
                }
                catch (COMException)
                {
                    // The build may have completed between the state check and the command.
                }
            }
        }

        private async Task<string?> EnsureCodexCliAsync(
            bool requiresSandboxHelper,
            string missingReason,
            CancellationToken cancellationToken)
        {
            while (true)
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                var setupDialog = new CodexSetupDialog(missingReason);
                if (setupDialog.ShowDialog() != true)
                {
                    activeOperationCancellation?.Cancel();
                    return null;
                }

                string? executable;
                if (setupDialog.Choice == CodexSetupChoice.Install)
                {
                    toolWindowControl?.AppendActivity(
                        "Opening the official Codex CLI installation guide...");
                    try
                    {
                        OpenCodexInstallationGuide();
                    }
                    catch (Exception exception)
                    {
                        ShowSetupMessage(
                            "CppPilot could not open the installation guide.\n\n"
                                + exception.Message,
                            OLEMSGICON.OLEMSGICON_CRITICAL);
                    }

                    continue;
                }

                executable = SelectCodexExecutable();

                if (executable == null)
                {
                    continue;
                }

                var validationError = CodexCli.GetExecutableValidationError(
                    executable,
                    requiresSandboxHelper);
                if (validationError != null)
                {
                    ShowSetupMessage(validationError, OLEMSGICON.OLEMSGICON_WARNING);
                    continue;
                }

                try
                {
                    var version = await ReadCodexVersionAsync(executable, cancellationToken);
                    var compatibility = await CodexCli.CheckCompatibilityAsync(
                        executable,
                        cancellationToken);
                    if (!compatibility.IsSupported)
                    {
                        throw new InvalidOperationException(
                            compatibility.GetErrorMessage());
                    }
                    Environment.SetEnvironmentVariable(
                        "CPPPILOT_CODEX_PATH",
                        executable,
                        EnvironmentVariableTarget.Process);
                    Environment.SetEnvironmentVariable(
                        "CPPPILOT_CODEX_PATH",
                        executable,
                        EnvironmentVariableTarget.User);
                    CodexCli.ClearInstallationCache();

                    toolWindowControl?.AppendActivity(
                        "Codex CLI verified" + (version.Length > 0 ? ": " + version : "."));
                    return executable;
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    ShowSetupMessage(
                        "CppPilot could not run the selected Codex CLI.\n\n" + exception.Message,
                        OLEMSGICON.OLEMSGICON_WARNING);
                }
            }
        }

        private async Task<string?> EnsureClaudeCliAsync(
            string missingReason,
            CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                missingReason
                    + "\n\nYes: open the official Claude Code installation guide."
                    + "\nNo: select an existing claude.exe or claude.cmd."
                    + "\nCancel: stop this operation.",
                "CppPilot: Claude CLI",
                OLEMSGICON.OLEMSGICON_INFO,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNOCANCEL,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
            if (confirmation == (int)VSConstants.MessageBoxResult.IDYES)
            {
                OpenClaudeInstallationGuide();
                activeOperationCancellation?.Cancel();
                return null;
            }
            if (confirmation != (int)VSConstants.MessageBoxResult.IDNO)
            {
                activeOperationCancellation?.Cancel();
                return null;
            }

            var executable = SelectClaudeExecutable();
            if (executable == null)
            {
                activeOperationCancellation?.Cancel();
                return null;
            }
            var validationError = ClaudeCli.GetExecutableValidationError(executable);
            if (validationError != null)
            {
                ShowSetupMessage(validationError, OLEMSGICON.OLEMSGICON_WARNING);
                return null;
            }
            await ClaudeCli.ReadVersionAsync(executable, cancellationToken);
            var compatibility = await ClaudeCli.CheckCompatibilityAsync(
                executable,
                cancellationToken);
            if (!compatibility.IsSupported)
            {
                ShowSetupMessage(
                    compatibility.GetErrorMessage(),
                    OLEMSGICON.OLEMSGICON_WARNING);
                return null;
            }
            Environment.SetEnvironmentVariable(
                ClaudeCli.ExecutableEnvironmentVariable,
                executable,
                EnvironmentVariableTarget.User);
            ClaudeCli.ClearCache();
            return executable;
        }

        private async Task ConfigureCodexCliAsync()
        {
            var forceRefresh = false;
            while (true)
            {
                var selectedProvider = await Task.Run(
                    preferencesStore.GetAgentProvider,
                    CurrentOperationToken).ConfigureAwait(false);
                var statusTask = ReadAgentCliStatusAsync(
                    forceRefresh,
                    CurrentOperationToken,
                    selectedProvider);
                var modelsTask = ReadAgentModelsAsync(
                    forceRefresh,
                    CurrentOperationToken);
                var codexInstalledTask = Task.Run(
                    () => CodexCli.FindInstalledExecutable(
                        requiresSandboxHelper: false) != null,
                    CurrentOperationToken);
                var claudeInstalledTask = Task.Run(
                    () => ClaudeCli.FindInstalledExecutable() != null,
                    CurrentOperationToken);
                var settingsTask = Task.Run(
                    () => new
                    {
                        SelectedModel = preferencesStore.GetAgentModel(selectedProvider),
                        CodexModel = preferencesStore.GetAgentModel(AgentCliProvider.Codex),
                        ClaudeModel = preferencesStore.GetAgentModel(AgentCliProvider.Claude),
                        UiLanguage = preferencesStore.GetUiLanguage(),
                        CrashNotifications = preferencesStore.GetCrashNotificationsEnabled(),
                        Permissions = preferencesStore.GetPersistentPermissions()
                    },
                    CurrentOperationToken);
                await Task.WhenAll(
                    statusTask,
                    modelsTask,
                    codexInstalledTask,
                    claudeInstalledTask,
                    settingsTask).ConfigureAwait(false);
                var status = await statusTask;
                var models = await modelsTask;
                var settings = await settingsTask;
                forceRefresh = false;

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                var dialog = new CodexSettingsDialog(
                    status,
                    settings.SelectedModel,
                    models,
                    settings.UiLanguage,
                    settings.CrashNotifications,
                    selectedProvider,
                    await codexInstalledTask,
                    await claudeInstalledTask,
                    settings.Permissions,
                    settings.CodexModel,
                    settings.ClaudeModel,
                    models);
                var choice = await dialog.ShowModelessAsync(
                    System.Windows.Application.Current?.MainWindow);
                if (choice == CodexSettingsChoice.Close)
                {
                    return;
                }

                if (choice == CodexSettingsChoice.RevokePermission)
                {
                    preferencesStore.RevokeAgentPermission(dialog.SelectedPersistentPermission!);
                    continue;
                }

                if (choice == CodexSettingsChoice.ClearPermissions)
                {
                    preferencesStore.ClearAgentPermissions();
                    continue;
                }

                if (choice == CodexSettingsChoice.Rescan)
                {
                    preferencesStore.SetAgentProvider(dialog.SelectedProvider);
                    CodexCli.ClearInstallationCache();
                    ClaudeCli.ClearCache();
                    forceRefresh = true;
                    continue;
                }

                if (choice == CodexSettingsChoice.Test)
                {
                    preferencesStore.SetAgentProvider(dialog.SelectedProvider);
                    forceRefresh = true;
                    continue;
                }

                if (choice == CodexSettingsChoice.SaveSettings)
                {
                    try
                    {
                        preferencesStore.SetAgentProvider(dialog.SelectedProvider);
                        preferencesStore.SetAgentModel(
                            dialog.SelectedProvider,
                            dialog.SelectedModel);
                        preferencesStore.SetUiLanguage(dialog.SelectedUiLanguage);
                        preferencesStore.SetCrashNotificationsEnabled(
                            dialog.CrashNotificationsEnabled);
                        if (!dialog.CrashNotificationsEnabled)
                        {
                            crashInfoBar?.Close();
                            crashInfoBar = null;
                        }
                        toolWindowControl?.AppendActivity(
                            CppPilotLocalizer.Text(
                                "Settings saved. Restart Visual Studio to apply an interface language change."));
                        return;
                    }
                    catch (ArgumentException exception)
                    {
                        ShowSetupMessage(exception.Message, OLEMSGICON.OLEMSGICON_WARNING);
                        continue;
                    }
                }

                if (choice == CodexSettingsChoice.Install)
                {
                    preferencesStore.SetAgentProvider(dialog.SelectedProvider);
                    try
                    {
                        if (dialog.SelectedProvider == AgentCliProvider.Claude)
                        {
                            OpenClaudeInstallationGuide();
                        }
                        else
                        {
                            OpenCodexInstallationGuide();
                        }
                    }
                    catch (Exception exception)
                    {
                        ShowSetupMessage(
                            "CppPilot could not open the installation guide.\n\n"
                                + exception.Message,
                            OLEMSGICON.OLEMSGICON_CRITICAL);
                    }
                    forceRefresh = true;
                    continue;
                }

                var provider = dialog.SelectedProvider;
                preferencesStore.SetAgentProvider(provider);
                var executable = provider == AgentCliProvider.Claude
                    ? SelectClaudeExecutable()
                    : SelectCodexExecutable();
                if (executable == null)
                {
                    continue;
                }

                var validationError = provider == AgentCliProvider.Claude
                    ? ClaudeCli.GetExecutableValidationError(executable)
                    : CodexCli.GetExecutableValidationError(
                        executable,
                        requiresSandboxHelper: true);
                if (validationError != null)
                {
                    ShowSetupMessage(validationError, OLEMSGICON.OLEMSGICON_WARNING);
                    continue;
                }

                try
                {
                    if (provider == AgentCliProvider.Claude)
                    {
                        await ClaudeCli.ReadVersionAsync(executable, CurrentOperationToken);
                        var compatibility = await ClaudeCli.CheckCompatibilityAsync(
                            executable,
                            CurrentOperationToken);
                        if (!compatibility.IsSupported)
                        {
                            throw new InvalidOperationException(compatibility.GetErrorMessage());
                        }
                        Environment.SetEnvironmentVariable(
                            ClaudeCli.ExecutableEnvironmentVariable,
                            executable,
                            EnvironmentVariableTarget.Process);
                        Environment.SetEnvironmentVariable(
                            ClaudeCli.ExecutableEnvironmentVariable,
                            executable,
                            EnvironmentVariableTarget.User);
                        ClaudeCli.ClearCache();
                    }
                    else
                    {
                        await ReadCodexVersionAsync(executable, CurrentOperationToken);
                        var compatibility = await CodexCli.CheckCompatibilityAsync(
                            executable,
                            CurrentOperationToken);
                        if (!compatibility.IsSupported)
                        {
                            throw new InvalidOperationException(compatibility.GetErrorMessage());
                        }
                        Environment.SetEnvironmentVariable(
                            "CPPPILOT_CODEX_PATH",
                            executable,
                            EnvironmentVariableTarget.Process);
                        Environment.SetEnvironmentVariable(
                            "CPPPILOT_CODEX_PATH",
                            executable,
                            EnvironmentVariableTarget.User);
                    }
                    CodexCli.ClearInstallationCache();
                    forceRefresh = true;
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    ShowSetupMessage(
                        "CppPilot could not run the selected CLI.\n\n"
                            + exception.Message,
                        OLEMSGICON.OLEMSGICON_WARNING);
                }
            }
        }

        private async Task<IReadOnlyList<string>> ReadAgentModelsAsync(
            bool forceRefresh,
            CancellationToken cancellationToken)
        {
            var installation = await CodexCli.FindInstallationAsync(
                requiresSandboxHelper: false,
                forceRefresh,
                cancellationToken);
            return installation == null
                ? Array.Empty<string>()
                : await CodexModelReader.ReadAsync(
                    installation.Executable,
                    forceRefresh,
                    cancellationToken);
        }

        private async Task<string> ReadAgentCliStatusAsync(
            bool forceRefresh,
            CancellationToken cancellationToken,
            string? providerOverride = null)
        {
            var provider = providerOverride ?? await Task.Run(
                preferencesStore.GetAgentProvider,
                cancellationToken).ConfigureAwait(false);
            if (provider == AgentCliProvider.Claude)
            {
                var executable = ClaudeCli.FindInstalledExecutable();
                if (executable == null)
                {
                    return "Provider: Claude\nStatus: Not found\n\n"
                        + "Install Claude Code, add claude to PATH, or use Change to select claude.exe/claude.cmd.";
                }

                try
                {
                    var version = await ClaudeCli.ReadVersionAsync(executable, cancellationToken);
                    var compatibility = await ClaudeCli.CheckCompatibilityAsync(
                        executable,
                        cancellationToken);
                    return "Provider: Claude\nPath: " + executable
                        + "\nVersion: " + (version.Length == 0 ? "Unknown" : version)
                        + "\nCppPilot compatibility: "
                        + (compatibility.IsSupported
                            ? "Supported"
                            : compatibility.GetErrorMessage())
                        + "\nStatus: Authentication is verified by Claude when a request starts";
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    return "Provider: Claude\nPath: " + executable
                        + "\nTest: Failed\nReason: " + exception.Message;
                }
            }

            var installation = await CodexCli.FindInstallationAsync(
                requiresSandboxHelper: false,
                forceRefresh,
                cancellationToken);
            if (installation == null)
            {
                return "Status: Not found\n\n"
                    + "CppPilot could not find codex.exe in the saved setting, Windows PATH, "
                    + "or an official OpenAI extension for VS Code, VS Code Insiders, or Cursor.";
            }

            var status = new StringBuilder();
            status.AppendLine("Path: " + installation.Executable);
            status.AppendLine("Source: " + installation.Source);
            status.AppendLine(
                "Windows sandbox helper: "
                    + (installation.HasSandboxHelper ? "Available" : "Missing"));

            var configuredPath = Environment.GetEnvironmentVariable("CPPPILOT_CODEX_PATH");
            if (!string.IsNullOrWhiteSpace(configuredPath)
                && !string.Equals(
                    configuredPath,
                    installation.Executable,
                    StringComparison.OrdinalIgnoreCase))
            {
                status.AppendLine("Saved path: Ignored (invalid or incomplete)");
            }

            try
            {
                var version = await ReadCodexVersionAsync(
                    installation.Executable,
                    cancellationToken);
                status.AppendLine("Version: " + (version.Length == 0 ? "Unknown" : version));
                var compatibility = await CodexCli.CheckCompatibilityAsync(
                    installation.Executable,
                    cancellationToken);
                status.AppendLine(
                    "CppPilot compatibility: "
                        + (compatibility.IsSupported
                            ? "Supported"
                            : compatibility.GetErrorMessage()));
                var authenticated = await CodexCli.CheckAuthenticationAsync(
                    installation.Executable,
                    cancellationToken);
                status.Append("Authentication: ")
                    .Append(authenticated ? "Signed in" : "Sign-in required");
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                status.AppendLine("Test: Failed");
                status.Append("Reason: ").Append(exception.Message);
            }

            return status.ToString();
        }

        private async Task<bool> AuthenticateCodexCliAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                "Codex CLI is installed but is not authenticated.\n\n"
                    + "Sign in now? Codex will open the ChatGPT authentication flow "
                    + "in your browser.",
                "CppPilot: Codex Sign In",
                OLEMSGICON.OLEMSGICON_INFO,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
            if (confirmation != (int)VSConstants.MessageBoxResult.IDYES)
            {
                activeOperationCancellation?.Cancel();
                return false;
            }

            toolWindowControl?.AppendActivity(
                "Opening the Codex sign-in flow in your browser...");
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = "login",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            var executableDirectory = Path.GetDirectoryName(executable);
            if (!string.IsNullOrWhiteSpace(executableDirectory))
            {
                startInfo.EnvironmentVariables["PATH"] = executableDirectory
                    + Path.PathSeparator
                    + (startInfo.EnvironmentVariables["PATH"] ?? string.Empty);
            }

            using (var process = DiagnosticsProcess.Start(startInfo)
                ?? throw new InvalidOperationException("codex login could not be started."))
            using (cancellationToken.Register(() =>
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                    }
                }
                catch (InvalidOperationException)
                {
                }
            }))
            {
                await Task.Run(() => process.WaitForExit(), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        "Codex sign-in exited with code " + process.ExitCode + ".");
                }
            }

            toolWindowControl?.AppendActivity("Codex sign-in completed.");
            return true;
        }

        private static void OpenCodexInstallationGuide()
        {
            _ = DiagnosticsProcess.Start(new ProcessStartInfo
            {
                FileName = "https://developers.openai.com/codex/cli/#getting-started",
                UseShellExecute = true
            }) ?? throw new InvalidOperationException(
                "The Codex CLI installation guide could not be opened.");
        }

        private static void OpenClaudeInstallationGuide()
        {
            CppPilotLinks.Open(CppPilotLinks.ClaudeCodeInstallation);
        }

        private static async Task<string> ReadCodexVersionAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = "--version",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var process = DiagnosticsProcess.Start(startInfo)
                ?? throw new InvalidOperationException("codex.exe could not be started."))
            {
                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();
                using (cancellationToken.Register(() =>
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                        }
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }))
                {
                    await Task.Run(() => process.WaitForExit(), cancellationToken);
                    await Task.WhenAll(outputTask, errorTask);
                }

                cancellationToken.ThrowIfCancellationRequested();
                var output = await outputTask;
                var error = await errorTask;
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        string.IsNullOrWhiteSpace(error)
                            ? "codex --version failed with exit code " + process.ExitCode + "."
                            : error.Trim());
                }

                return output.Trim();
            }
        }

        private static string? SelectCodexExecutable()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Select Codex CLI",
                Filter = "Codex CLI|codex.exe|Executable files|*.exe",
                FileName = "codex.exe",
                CheckFileExists = true,
                Multiselect = false
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        private static string? SelectClaudeExecutable()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Select Claude CLI",
                Filter = "Claude CLI|claude.exe;claude.cmd|Executable files|*.exe;*.cmd",
                FileName = "claude.exe",
                CheckFileExists = true,
                Multiselect = false
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        private void ShowSetupMessage(string message, OLEMSGICON icon)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            VsShellUtilities.ShowMessageBox(
                package,
                message,
                "CppPilot Setup",
                icon,
                OLEMSGBUTTON.OLEMSGBUTTON_OK,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
        }

        public static async Task InitializeAsync(AsyncPackage package)
        {
            var preferencesStore = new CppPilotPreferencesStore();
            var selectedUiLanguage = await Task.Run(
                preferencesStore.GetUiLanguage,
                package.DisposalToken).ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            var commandService = await package.GetServiceAsync(typeof(IMenuCommandService))
                as OleMenuCommandService;
            var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;

            if (commandService != null && dte != null)
            {
                _ = new ExplainBuildErrorsCommand(
                    package,
                    commandService,
                    dte,
                    preferencesStore,
                    selectedUiLanguage);
            }
        }

        private async Task CheckBuildAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var view = await ShowToolWindowAsync("CppPilot Build Check");
                ClearFixState();
                view.ShowBuilding();

                await BuildSolutionAsync(dte, CurrentOperationToken);

                await AnalyzeBuildOutputAsync(dte, view, BuildSolutionAsync, "Solution");
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task CheckLastBuildAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var view = await ShowToolWindowAsync("CppPilot Build Check");
                ClearFixState();
                await WaitForActiveBuildToFinishAsync(
                    dte,
                    view,
                    CurrentOperationToken);
                view.ShowReadingLastBuild();
                await AnalyzeBuildOutputAsync(
                    dte,
                    view,
                    rebuildAction: null,
                    rebuildScope: string.Empty);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task CheckSelectedProjectAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var project = GetSelectedProject(dte);
                var projectUniqueName = project.UniqueName;
                var projectName = project.Name;
                var configurationName = dte.Solution.SolutionBuild.ActiveConfiguration.Name;
                if (string.IsNullOrWhiteSpace(projectUniqueName)
                    || string.IsNullOrWhiteSpace(configurationName))
                {
                    throw new InvalidOperationException(
                        "CppPilot could not determine the selected project build configuration.");
                }

                var view = await ShowToolWindowAsync("CppPilot Build Check");
                ClearFixState();
                view.ShowBuildingProject(projectName);

                await BuildProjectAsync(
                    dte,
                    configurationName,
                    projectUniqueName,
                    CurrentOperationToken);

                await AnalyzeBuildOutputAsync(
                    dte,
                    view,
                    (currentDte, cancellationToken) => BuildProjectAsync(
                        currentDte,
                        configurationName,
                        projectUniqueName,
                        cancellationToken),
                    "Project: " + projectName);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task CheckLastBuildWarningsAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var view = await ShowToolWindowAsync("CppPilot Build Check");
                ClearFixState();
                await WaitForActiveBuildToFinishAsync(
                    dte,
                    view,
                    CurrentOperationToken);
                view.ShowReadingLastBuild();

                var buildOutput = await ReadBuildOutputWhenReadyAsync(
                    dte,
                    CurrentOperationToken);
                await AnalyzeWarningsAsync(dte, view, buildOutput, showNoWarnings: true);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task OpenErrorFixPickerAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                var currentDte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (currentDte == null)
                {
                    throw new InvalidOperationException(
                        "Visual Studio did not provide the DTE service.");
                }

                var workingDirectory = GetWorkingDirectory(currentDte);
                var choices = CreateErrorFixChoices(
                    currentDte,
                    workingDirectory,
                    TryReadBuildOutput(currentDte));

                PrepareErrorListFixAll(currentDte, choices, workingDirectory);
                var view = await ShowToolWindowAsync("CppPilot Build Check");
                view.ShowErrorFixChoices(
                    choices,
                    rebuildScope: latestRebuildScope);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task FixSelectedDiagnosticAsync(
            VisualStudioDiagnosticChoice choice)
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                var currentDte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (currentDte == null)
                {
                    throw new InvalidOperationException(
                        "Visual Studio did not provide the DTE service.");
                }

                var workingDirectory = GetWorkingDirectory(currentDte);
                var diagnostic = choice.Diagnostic;
                var project = TryGetProjectForDiagnostic(
                    currentDte,
                    diagnostic,
                    choice.ProjectName);
                var projectName = project?.Name ?? choice.ProjectName;
                var configurationName = currentDte.Solution.SolutionBuild
                    .ActiveConfiguration?.Name ?? string.Empty;
                var context = VisualStudioErrorListSelection.CreateContext(
                    diagnostic,
                    projectName,
                    configurationName);

                var inheritedRebuildAction = rebuildAfterFix;
                var inheritedRebuildScope = latestRebuildScope;
                var inheritedChoices = latestErrorChoices;
                var inheritedFingerprint = latestFixContextFingerprint;
                ClearFixState();
                latestErrorChoices = inheritedChoices;
                latestFixContextFingerprint = inheritedFingerprint;
                selectedVisualStudioDiagnostic = diagnostic;
                latestDiagnostics = context;
                latestWorkingDirectory = workingDirectory;
                if (project != null
                    && IsCppProject(project)
                    && !string.IsNullOrWhiteSpace(project.UniqueName)
                    && !string.IsNullOrWhiteSpace(configurationName))
                {
                    var projectUniqueName = project.UniqueName;
                    rebuildAfterFix = (dteToBuild, cancellationToken) => BuildProjectAsync(
                        dteToBuild,
                        configurationName,
                        projectUniqueName,
                        cancellationToken);
                    latestRebuildScope = "Project: " + projectName;
                }
                else
                {
                    rebuildAfterFix = inheritedRebuildAction;
                    latestRebuildScope = inheritedRebuildScope;
                }

                await FixBuildAsync();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private bool RefreshChangedFixContext(
            DTE2 dte,
            CppPilotToolWindowControl view,
            string workingDirectory)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var buildOutput = TryReadBuildOutput(dte);
            var currentChoices = CreateErrorFixChoices(
                dte,
                workingDirectory,
                buildOutput);
            var currentFingerprint = CreateFixContextFingerprint(dte, currentChoices);
            if (string.IsNullOrWhiteSpace(latestFixContextFingerprint)
                || string.Equals(
                    latestFixContextFingerprint,
                    currentFingerprint,
                    StringComparison.Ordinal))
            {
                return false;
            }

            PrepareErrorListFixAll(dte, currentChoices, workingDirectory);
            view.ShowErrorFixChoices(
                currentChoices,
                "The build errors, source files, or active configuration changed. "
                    + "CppPilot refreshed the page; review the current diagnostics before fixing.",
                context: null,
                rebuildScope: latestRebuildScope);
            return true;
        }

        private async Task AnalyzeBuildOutputAsync(
            DTE2 dte,
            CppPilotToolWindowControl view,
            Func<DTE2, CancellationToken, Task>? rebuildAction,
            string rebuildScope)
        {
            var buildOutput = await ReadBuildOutputWhenReadyAsync(
                dte,
                CurrentOperationToken);
            var diagnostics = BuildDiagnostics.Extract(buildOutput);
            if (diagnostics.Length == 0)
            {
                var analyzedWarnings = await AnalyzeWarningsAsync(
                    dte,
                    view,
                    buildOutput,
                    showNoWarnings: false);
                if (!analyzedWarnings)
                {
                    view.ShowNoErrors();
                }

                return;
            }

            latestDiagnostics = diagnostics;
            latestWorkingDirectory = GetWorkingDirectory(dte);
            rebuildAfterFix = rebuildAction;
            latestRebuildScope = rebuildScope;
            view.ShowDiagnostics(BuildDiagnostics.ParseNavigable(buildOutput));
            view.ShowAnalyzing();
            var progress = CreateOperationProgress(view);

            var explanation = await codexCli.ExplainAsync(
                diagnostics,
                latestWorkingDirectory,
                progress,
                CurrentOperationToken);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var choices = CreateErrorFixChoices(
                dte,
                latestWorkingDirectory!,
                buildOutput);
            CaptureErrorFixContext(dte, choices);
            if (rebuildAfterFix == null)
            {
                var configurationName = dte.Solution.SolutionBuild
                    .ActiveConfiguration?.Name ?? string.Empty;
                rebuildAfterFix = TryCreateProjectRebuildAction(
                    dte,
                    choices,
                    configurationName,
                    out latestRebuildScope);
            }
            view.ShowErrorFixChoices(
                choices,
                explanation,
                context: null,
                rebuildScope: latestRebuildScope);
        }

        private static string TryReadBuildOutput(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                return ReadBuildOutput(dte);
            }
            catch (InvalidOperationException)
            {
                return string.Empty;
            }
        }

        private static IReadOnlyList<VisualStudioDiagnosticChoice> CreateErrorFixChoices(
            DTE2 dte,
            string workingDirectory,
            string buildOutput)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var choices = VisualStudioErrorListSelection.ReadErrors(dte, workingDirectory);
            if (choices.Count == 0)
            {
                choices = BuildDiagnostics.ParseErrors(buildOutput)
                    .Select(diagnostic =>
                    {
                        var project = TryGetProjectForDiagnostic(dte, diagnostic, string.Empty);
                        return new VisualStudioDiagnosticChoice(
                            diagnostic,
                            project?.Name ?? string.Empty);
                    })
                    .ToArray();
            }

            return DeduplicateAndClassifyErrors(choices.Select(choice => new VisualStudioDiagnosticChoice(
                    VisualStudioErrorListSelection.EnrichFromBuildOutput(
                        choice.Diagnostic,
                        buildOutput),
                    choice.ProjectName))
                .ToArray());
        }

        internal static IReadOnlyList<VisualStudioDiagnosticChoice>
            DeduplicateAndClassifyErrors(
                IEnumerable<VisualStudioDiagnosticChoice> choices)
        {
            var distinct = choices
                .GroupBy(choice => choice.Diagnostic.Code
                    + "|" + Path.GetFileName(choice.Diagnostic.FilePath)
                    + "|" + choice.Diagnostic.Line
                    + "|" + choice.Diagnostic.Message.Trim()
                    + "|" + choice.ProjectName,
                    StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToArray();
            var rootScopes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return distinct.Select(choice =>
                {
                    var scope = choice.ProjectName
                        + "|" + choice.Diagnostic.FilePath;
                    return new VisualStudioDiagnosticChoice(
                        choice.Diagnostic,
                        choice.ProjectName,
                        rootScopes.Add(scope));
                })
                .ToArray();
        }

        internal static IReadOnlyList<VisualStudioDiagnosticChoice> SelectFixAllBatch(
            IReadOnlyList<VisualStudioDiagnosticChoice> choices,
            int maximumBatchSize)
        {
            if (maximumBatchSize <= 0)
            {
                return Array.Empty<VisualStudioDiagnosticChoice>();
            }

            var roots = choices
                .Where(choice => choice.CanFix && choice.IsLikelyRootCause)
                .Take(maximumBatchSize)
                .ToArray();
            return roots.Length > 0
                ? roots
                : choices.Where(choice => choice.CanFix)
                    .Take(maximumBatchSize)
                    .ToArray();
        }

        internal static IReadOnlyList<VisualStudioDiagnosticChoice> ApplyVerificationStates(
            IReadOnlyList<VisualStudioDiagnosticChoice> previousChoices,
            IReadOnlyList<VisualStudioDiagnosticChoice> currentChoices,
            IReadOnlyList<VisualStudioDiagnosticChoice> attemptedChoices)
        {
            var remaining = new List<VisualStudioDiagnosticChoice>(currentChoices);
            var result = new List<VisualStudioDiagnosticChoice>();
            foreach (var previous in previousChoices)
            {
                var matchIndex = remaining.FindIndex(candidate =>
                    string.Equals(
                        previous.ProjectName,
                        candidate.ProjectName,
                        StringComparison.OrdinalIgnoreCase)
                    && IsSameDiagnosticOccurrence(
                        previous.Diagnostic,
                        candidate.Diagnostic));
                var wasAttempted = attemptedChoices.Any(candidate =>
                    string.Equals(
                        previous.ProjectName,
                        candidate.ProjectName,
                        StringComparison.OrdinalIgnoreCase)
                    && IsSameDiagnosticOccurrence(
                        previous.Diagnostic,
                        candidate.Diagnostic));
                if (matchIndex >= 0)
                {
                    var current = remaining[matchIndex];
                    remaining.RemoveAt(matchIndex);
                    result.Add(current.WithState(wasAttempted
                        ? DiagnosticFixState.StillPresent
                        : DiagnosticFixState.Ready));
                }
                else
                {
                    result.Add(previous.WithState(DiagnosticFixState.Resolved));
                }
            }

            result.AddRange(remaining.Select(choice => choice.WithState(
                DiagnosticFixState.New)));
            return result;
        }

        internal static string CreateDiagnosticSignature(
            IEnumerable<VisualStudioDiagnosticChoice> choices)
        {
            return string.Join(
                "\n",
                choices
                    .Select(choice => choice.ProjectName
                        + "|" + choice.Diagnostic.Code
                        + "|" + choice.Diagnostic.FilePath
                        + "|" + choice.Diagnostic.Line
                        + "|" + choice.Diagnostic.Column
                        + "|" + choice.Diagnostic.Message.Trim())
                    .OrderBy(value => value, StringComparer.OrdinalIgnoreCase));
        }

        internal static bool IsSameDiagnosticOccurrence(
            BuildDiagnostic expected,
            BuildDiagnostic candidate)
        {
            return string.Equals(
                    expected.Code,
                    candidate.Code,
                    StringComparison.OrdinalIgnoreCase)
                && string.Equals(
                    expected.FilePath,
                    candidate.FilePath,
                    StringComparison.OrdinalIgnoreCase)
                && expected.Line == candidate.Line
                && expected.Column == candidate.Column
                && string.Equals(
                    expected.Message.Trim(),
                    candidate.Message.Trim(),
                    StringComparison.OrdinalIgnoreCase);
        }

        private static string CreateFixContextFingerprint(
            DTE2 dte,
            IReadOnlyList<VisualStudioDiagnosticChoice> choices)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var activeConfiguration = dte.Solution.SolutionBuild.ActiveConfiguration;
            var configurationName = activeConfiguration?.Name ?? string.Empty;
            if (activeConfiguration is SolutionConfiguration2 configuration)
            {
                configurationName += "|" + configuration.PlatformName;
            }
            var fileVersions = choices
                .Select(choice => choice.Diagnostic.FilePath)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(path => path + "|" + TryGetLastWriteTimeUtcTicks(path));
            return configurationName
                + "\n" + CreateDiagnosticSignature(choices)
                + "\n" + string.Join("\n", fileVersions);
        }

        private static long TryGetLastWriteTimeUtcTicks(string path)
        {
            try
            {
                return File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0;
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is IOException
                || exception is NotSupportedException
                || exception is UnauthorizedAccessException)
            {
                return 0;
            }
        }

        private void CaptureErrorFixContext(
            DTE2 dte,
            IReadOnlyList<VisualStudioDiagnosticChoice> choices)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            latestErrorChoices = choices;
            latestFixContextFingerprint = CreateFixContextFingerprint(dte, choices);
        }

        private void PrepareErrorListFixAll(
            DTE2 dte,
            IReadOnlyList<VisualStudioDiagnosticChoice> choices,
            string workingDirectory)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            ClearFixState();
            if (choices.Count == 0)
            {
                return;
            }

            var configurationName = dte.Solution.SolutionBuild
                .ActiveConfiguration?.Name ?? string.Empty;
            latestDiagnostics = string.Join(
                Environment.NewLine + Environment.NewLine,
                choices.Select(choice => VisualStudioErrorListSelection.CreateContext(
                    choice.Diagnostic,
                    choice.ProjectName,
                    configurationName)));
            latestWorkingDirectory = workingDirectory;
            CaptureErrorFixContext(dte, choices);

            rebuildAfterFix = TryCreateProjectRebuildAction(
                dte,
                choices,
                configurationName,
                out latestRebuildScope);
        }

        private static Func<DTE2, CancellationToken, Task>?
            TryCreateProjectRebuildAction(
                DTE2 dte,
                IReadOnlyList<VisualStudioDiagnosticChoice> choices,
                string configurationName,
                out string scopeLabel)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            scopeLabel = string.Empty;
            if (string.IsNullOrWhiteSpace(configurationName))
            {
                return null;
            }

            var projects = new List<Project>();
            var projectNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var choice in choices)
            {
                var project = TryGetProjectForDiagnostic(
                    dte,
                    choice.Diagnostic,
                    choice.ProjectName);
                if (project != null
                    && IsCppProject(project)
                    && projectNames.Add(project.UniqueName))
                {
                    projects.Add(project);
                }
            }

            if (projects.Count > 0)
            {
                var projectBuilds = new List<KeyValuePair<string, string>>();
                foreach (var project in projects)
                {
                    projectBuilds.Add(new KeyValuePair<string, string>(
                        project.Name,
                        project.UniqueName));
                }

                scopeLabel = projectBuilds.Count == 1
                    ? "Project: " + projectBuilds[0].Key
                    : "Projects: " + string.Join(", ", projectBuilds.Select(project => project.Key));
                return async (dteToBuild, cancellationToken) =>
                {
                    foreach (var project in projectBuilds)
                    {
                        await BuildProjectAsync(
                            dteToBuild,
                            configurationName,
                            project.Value,
                            cancellationToken);
                    }
                };
            }

            return null;
        }

        private async Task ReviewCurrentChangesAsync()
        {
            await ReviewChangesAsync(uncommitted: true, baseBranch: null);
        }

        private async Task ReviewBranchChangesAsync()
        {
            await ReviewChangesAsync(uncommitted: false, baseBranch: null);
        }

        private async Task ReviewEntireCurrentFileAsync()
        {
            await ReviewCurrentFileAsync(changesOnly: false);
        }

        private async Task ReviewCurrentFileChangesAsync()
        {
            await ReviewCurrentFileAsync(changesOnly: true);
        }

        private async Task OpenCodexChatAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var workingDirectory = GetWorkingDirectory(dte);
                var chatWorkspace = workingDirectory;
                try
                {
                    chatWorkspace = await gitCli.GetRepositoryRootAsync(
                        workingDirectory,
                        CurrentOperationToken);
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    // Git context improves Codex navigation, but it is not required for
                    // free-form chat. Keep the solution, project, or document directory.
                    CppPilotLog.Info(
                        "CppPilot Chat is using the workspace directory without Git context: "
                            + exception.Message);
                }

                await EnsureChatHistoryLoadedAsync(CurrentOperationToken);
                var selectedProvider = await Task.Run(
                    preferencesStore.GetAgentProvider,
                    CurrentOperationToken).ConfigureAwait(false);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                var resumesExistingSession = activeChatConversation != null
                    && string.Equals(
                        codexChatWorkingDirectory,
                        chatWorkspace,
                        StringComparison.OrdinalIgnoreCase)
                    && string.Equals(
                        activeChatConversation.Provider,
                        selectedProvider,
                        StringComparison.Ordinal);
                if (!resumesExistingSession)
                {
                    activeChatConversation = chatHistory
                        .Where(conversation => string.Equals(
                            conversation.WorkingDirectory,
                            chatWorkspace,
                            StringComparison.OrdinalIgnoreCase)
                            && string.Equals(
                                conversation.Provider,
                                selectedProvider,
                                StringComparison.Ordinal))
                        .OrderByDescending(conversation => conversation.UpdatedUtc)
                        .FirstOrDefault()
                        ?? CreateChatConversation(chatWorkspace, selectedProvider);
                    codexChatSessionId = activeChatConversation.SessionId;
                    codexChatWorkingDirectory = activeChatConversation.WorkingDirectory;
                }

                var view = await ShowToolWindowAsync("CppPilot Chat");
                ClearFixState();
                latestWorkingDirectory = chatWorkspace;
                view.ShowChat(activeChatConversation!, GetCurrentChatHistory());
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task<string> SendCodexChatPromptAsync(
            string prompt,
            IReadOnlyList<string> imagePaths,
            IReadOnlyList<string> filePaths)
        {
            try
            {
                var workingDirectory = codexChatWorkingDirectory;
                var conversation = activeChatConversation;
                if (workingDirectory == null
                    || workingDirectory.Length == 0
                    || conversation == null)
                {
                    return "CppPilot has no active AI Chat workspace. Reopen AI Chat.";
                }

                var view = await ShowToolWindowAsync("CppPilot Chat");
                view.SetAgentProvider(conversation.Provider);
                var progress = CreateOperationProgress(view);
                latestCodexChanges = null;
                view.HideCodexChangesReview();
                var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory);
                var codexPrompt = await Task.Run(
                    () => ChatFileAttachments.AddToPrompt(
                        prompt,
                        filePaths,
                        workingDirectory),
                    CurrentOperationToken);
                var chatModel = await Task.Run(
                    () => preferencesStore.GetAgentModel(conversation.Provider),
                    CurrentOperationToken).ConfigureAwait(false);
                var turn = await codexCli.ChatAsync(
                    codexPrompt,
                    codexChatSessionId,
                    imagePaths,
                    workingDirectory,
                    progress,
                    CurrentOperationToken,
                    conversation.Provider,
                    chatModel);
                codexChatSessionId = turn.SessionId;
                if (activeChatConversation != null)
                {
                    activeChatConversation.SessionId = turn.SessionId;
                }

                await RememberCodexChangesAsync(snapshot, view);

                return turn.Response;
            }
            catch (OperationCanceledException)
            {
                return "The AI turn was cancelled.";
            }
            catch (Exception exception)
            {
                return "CppPilot could not complete the AI turn: " + exception.Message;
            }
        }

        private async Task StartNewCodexChatAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var workingDirectory = codexChatWorkingDirectory;
            if (string.IsNullOrWhiteSpace(workingDirectory))
            {
                return;
            }

            var selectedProvider = await Task.Run(
                preferencesStore.GetAgentProvider,
                CurrentOperationToken).ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                CurrentOperationToken);
            activeChatConversation = CreateChatConversation(
                workingDirectory!,
                selectedProvider);
            codexChatSessionId = null;
            toolWindowControl?.ShowChat(activeChatConversation, GetCurrentChatHistory());
            await SaveChatHistoryAsync();
        }

        private async Task UpdateChatTranscriptAsync(
            IReadOnlyList<ChatHistoryMessage> messages)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                CurrentOperationToken);
            var conversation = activeChatConversation;
            if (conversation == null)
            {
                return;
            }

            conversation.Messages = messages.Select(CloneChatMessage).ToList();
            conversation.SessionId = codexChatSessionId;
            conversation.UpdatedUtc = DateTime.UtcNow;
            var firstPrompt = conversation.Messages.FirstOrDefault(
                message => string.Equals(
                    message.Author,
                    "You",
                    StringComparison.OrdinalIgnoreCase));
            if (firstPrompt != null)
            {
                conversation.Title = CreateChatTitle(firstPrompt.Text);
            }

            await SaveChatHistoryAsync();
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            RefreshChatHistorySelector();
        }

        private async Task SelectChatConversationAsync(string conversationId)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                CurrentOperationToken);
            var conversation = chatHistory.FirstOrDefault(
                candidate => candidate.Id == conversationId);
            if (conversation == null
                || !string.Equals(
                    conversation.WorkingDirectory,
                    codexChatWorkingDirectory,
                    StringComparison.OrdinalIgnoreCase)
                || (activeChatConversation != null
                    && !string.Equals(
                        conversation.Provider,
                        activeChatConversation.Provider,
                        StringComparison.Ordinal)))
            {
                return;
            }

            activeChatConversation = conversation;
            codexChatSessionId = conversation.SessionId;
            codexChatWorkingDirectory = conversation.WorkingDirectory;
            latestWorkingDirectory = conversation.WorkingDirectory;
            toolWindowControl?.ShowChat(conversation, GetCurrentChatHistory());
        }

        private async Task DeleteChatConversationAsync(string conversationId)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var conversation = chatHistory.FirstOrDefault(
                candidate => candidate.Id == conversationId);
            if (conversation == null)
            {
                return;
            }

            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                "Delete this conversation from CppPilot history?\n\n"
                    + conversation.Title,
                "CppPilot: Delete Conversation",
                OLEMSGICON.OLEMSGICON_WARNING,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_SECOND);
            if (confirmation != (int)VSConstants.MessageBoxResult.IDYES)
            {
                return;
            }

            chatHistory.Remove(conversation);
            var replacement = GetCurrentChatHistory().FirstOrDefault();
            if (replacement == null)
            {
                replacement = CreateChatConversation(
                    codexChatWorkingDirectory ?? conversation.WorkingDirectory,
                    conversation.Provider);
            }

            activeChatConversation = replacement;
            codexChatSessionId = replacement.SessionId;
            codexChatWorkingDirectory = replacement.WorkingDirectory;
            toolWindowControl?.ShowChat(replacement, GetCurrentChatHistory());
            await SaveChatHistoryAsync();
        }

        private async Task ClearLocalDataAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                "Delete all CppPilot conversations, pasted images, undo backups, local preferences, and diagnostic logs from this computer?",
                "CppPilot: Clear Local Data",
                OLEMSGICON.OLEMSGICON_WARNING,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_SECOND);
            if (confirmation != (int)VSConstants.MessageBoxResult.IDYES)
            {
                return;
            }

            await chatHistoryPersistence.RunAsync(() =>
            {
                chatHistoryStore.Clear();
                gitCli.ClearUndoBackups();
                preferencesStore.Clear();
                CppPilotLog.Clear();
            }).ConfigureAwait(false);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            chatHistory.Clear();
            chatHistoryLoaded = true;
            var workingDirectory = codexChatWorkingDirectory
                ?? activeChatConversation?.WorkingDirectory
                ?? Environment.CurrentDirectory;
            var selectedProvider = await Task.Run(
                preferencesStore.GetAgentProvider,
                package.DisposalToken).ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            activeChatConversation = CreateChatConversation(
                workingDirectory,
                selectedProvider);
            codexChatSessionId = null;
            codexChatWorkingDirectory = workingDirectory;
            toolWindowControl?.ShowChat(activeChatConversation, GetCurrentChatHistory());
            toolWindowControl?.AppendActivity("Local CppPilot data was cleared.");
        }

        private ChatConversation CreateChatConversation(
            string workingDirectory,
            string? provider = null)
        {
            var conversation = new ChatConversation
            {
                Provider = AgentCliProvider.Normalize(
                    provider ?? preferencesStore.GetConfiguredAgentProvider()),
                WorkingDirectory = workingDirectory
            };
            chatHistory.Add(conversation);
            return conversation;
        }

        private async Task EnsureChatHistoryLoadedAsync(CancellationToken cancellationToken)
        {
            if (chatHistoryLoaded)
            {
                return;
            }

            var loadedHistory = await Task.Run(
                chatHistoryStore.Load,
                cancellationToken).ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (chatHistoryLoaded)
            {
                return;
            }

            chatHistory.AddRange(loadedHistory);
            chatHistoryLoaded = true;
        }

        private IReadOnlyList<ChatConversation> GetCurrentChatHistory()
        {
            var workingDirectory = codexChatWorkingDirectory
                ?? activeChatConversation?.WorkingDirectory;
            var provider = activeChatConversation?.Provider
                ?? preferencesStore.GetConfiguredAgentProvider();
            return chatHistory
                .Where(conversation => string.Equals(
                    conversation.WorkingDirectory,
                    workingDirectory,
                    StringComparison.OrdinalIgnoreCase)
                    && string.Equals(
                        conversation.Provider,
                        provider,
                        StringComparison.Ordinal))
                .OrderByDescending(conversation => conversation.UpdatedUtc)
                .ToArray();
        }

        private async Task SaveChatHistoryAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            var snapshotStopwatch = Stopwatch.StartNew();
            var snapshot = chatHistory.Select(CloneChatConversation).ToArray();
            snapshotStopwatch.Stop();
            if (snapshotStopwatch.ElapsedMilliseconds >= 250)
            {
                CppPilotLog.Info(
                    "Snapshot chat history took "
                    + snapshotStopwatch.ElapsedMilliseconds
                    + " ms on the UI thread.");
            }

            var saveStopwatch = Stopwatch.StartNew();
            await chatHistoryPersistence.RunAsync(
                () => chatHistoryStore.Save(snapshot)).ConfigureAwait(false);

            saveStopwatch.Stop();
            if (saveStopwatch.ElapsedMilliseconds >= 250)
            {
                CppPilotLog.Info(
                    "Save chat history took "
                    + saveStopwatch.ElapsedMilliseconds
                    + " ms off the UI thread.");
            }
        }

        private static ChatConversation CloneChatConversation(ChatConversation conversation)
        {
            return new ChatConversation
            {
                Id = conversation.Id,
                Title = conversation.Title,
                SessionId = conversation.SessionId,
                Provider = conversation.Provider,
                WorkingDirectory = conversation.WorkingDirectory,
                UpdatedUtc = conversation.UpdatedUtc,
                Messages = conversation.Messages.Select(CloneChatMessage).ToList()
            };
        }

        private void RefreshChatHistorySelector()
        {
            var conversation = activeChatConversation;
            if (conversation != null)
            {
                toolWindowControl?.UpdateChatHistoryList(
                    conversation.Id,
                    GetCurrentChatHistory());
            }
        }

        private static ChatHistoryMessage CloneChatMessage(ChatHistoryMessage message)
        {
            return new ChatHistoryMessage
            {
                Author = message.Author,
                Text = message.Text,
                ImagePaths = message.ImagePaths.ToList(),
                FilePaths = message.FilePaths.ToList()
            };
        }

        private static string CreateChatTitle(string prompt)
        {
            var title = string.Join(
                " ",
                (prompt ?? string.Empty)
                    .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            const int maximumLength = 60;
            return title.Length <= maximumLength
                ? (title.Length == 0 ? "New conversation" : title)
                : title.Substring(0, maximumLength).TrimEnd() + "...";
        }

        private async Task ReviewCurrentFileAsync(bool changesOnly)
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var view = await ShowToolWindowAsync("CppPilot Review");
                ClearFixState();
                var activeFile = GetActiveFilePath(dte);
                var context = await gitCli.GetFileReviewContextAsync(
                    activeFile,
                    GetWorkingDirectory(dte),
                    changesOnly,
                    CurrentOperationToken);
                latestWorkingDirectory = context.RepositoryRoot;

                var scopeLabel = changesOnly ? "Changes in current file" : "Entire file";
                view.ShowReviewing(
                    "Reviewing | Scope: "
                        + scopeLabel
                        + " | File: "
                        + context.RelativePath
                        + "...");
                if (changesOnly && string.IsNullOrWhiteSpace(context.Patch))
                {
                    view.ShowReviewResult(
                        "Review | Scope: Changes in current file | File: "
                            + context.RelativePath,
                        "No Git changes were found in the current file.",
                        canFix: false);
                    return;
                }

                var progress = CreateOperationProgress(view);
                var review = changesOnly
                    ? await codexCli.ReviewFileChangesAsync(
                        context.RelativePath,
                        context.Patch,
                        CppPilotLocalizer.Language,
                        context.RepositoryRoot,
                        progress,
                        CurrentOperationToken)
                    : await codexCli.ReviewEntireFileAsync(
                        context.RelativePath,
                        CppPilotLocalizer.Language,
                        context.RepositoryRoot,
                        progress,
                        CurrentOperationToken);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var hasFindings = ReviewFindings.HasFindings(review);
                latestReviewFindings = hasFindings ? review : null;
                latestReviewedPatch = hasFindings && changesOnly ? context.Patch : null;
                latestReviewScope = hasFindings
                    ? scopeLabel + ": " + context.RelativePath
                    : null;
                view.ShowReviewResult(
                    "Review | Scope: "
                        + scopeLabel
                        + " | File: "
                        + context.RelativePath,
                    review,
                    canFix: hasFindings);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task ReviewChangesAsync(bool uncommitted, string? baseBranch)
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var view = await ShowToolWindowAsync("CppPilot Review");
                ClearFixState();
                var workingDirectory = GetWorkingDirectory(dte);
                latestWorkingDirectory = workingDirectory;
                string? currentBranch = null;

                if (!uncommitted)
                {
                    view.ShowReviewing("Detecting the closest parent branch...");
                    try
                    {
                        var branchContext = await gitCli.DetectBranchContextAsync(
                            workingDirectory,
                            CurrentOperationToken);
                        currentBranch = branchContext.CurrentBranch;
                        baseBranch = branchContext.BaseBranch;
                    }
                    catch (GitParentSelectionRequiredException selection)
                    {
                        currentBranch = selection.CurrentBranch;
                        var reason = selection.Message;
                        string? previousSelection = null;
                        while (true)
                        {
                            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                                CurrentOperationToken);
                            var dialog = new BranchParentSelectionDialog(
                                currentBranch,
                                reason,
                                selection.Candidates,
                                previousSelection);
#if VS2019
                            var ownerHandle = new IntPtr(dte.MainWindow.HWnd);
#else
                            var ownerHandle = dte.MainWindow.HWnd;
#endif
                            if (ownerHandle == IntPtr.Zero)
                            {
                                throw new InvalidOperationException(
                                    "Visual Studio did not provide a window handle for the review dialog.");
                            }

                            new System.Windows.Interop.WindowInteropHelper(dialog)
                                .Owner = ownerHandle;
                            if (dialog.ShowDialog() != true)
                            {
                                view.ShowCancelled();
                                return;
                            }

                            previousSelection = dialog.SelectedParent;
                            try
                            {
                                await gitCli.ValidateBranchReviewBaseAsync(
                                    previousSelection,
                                    workingDirectory,
                                    CurrentOperationToken);
                                baseBranch = previousSelection;
                                break;
                            }
                            catch (InvalidOperationException invalidSelection)
                            {
                                reason = invalidSelection.Message;
                            }
                        }
                    }
                }

                var reviewTitle = uncommitted
                    ? "Reviewing current Git changes..."
                    : "Reviewing | Current: "
                        + currentBranch
                        + " | Parent: "
                        + baseBranch
                        + "...";
                view.ShowReviewing(reviewTitle);
                string? branchDiff = null;
                if (!uncommitted)
                {
                    branchDiff = await gitCli.GetBranchDiffAsync(
                        baseBranch!,
                        workingDirectory,
                        CurrentOperationToken);
                    if (string.IsNullOrWhiteSpace(branchDiff))
                    {
                        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                            CurrentOperationToken);
                        view.ShowReviewResult(
                            "Branch review | Current: "
                                + currentBranch
                                + " | Parent: "
                                + baseBranch,
                            "No committed branch changes were found.",
                            canFix: false);
                        return;
                    }
                }

                var progress = CreateOperationProgress(view);
                var review = await codexCli.ReviewAsync(
                    uncommitted,
                    baseBranch,
                    branchDiff,
                    CppPilotLocalizer.Language,
                    workingDirectory,
                    progress,
                    CurrentOperationToken);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var hasFindings = ReviewFindings.HasFindings(review);
                latestReviewFindings = hasFindings ? review : null;
                latestReviewedPatch = hasFindings ? branchDiff : null;
                latestReviewScope = hasFindings
                    ? (uncommitted
                        ? "current staged, unstaged, and untracked changes"
                        : "branch diff " + baseBranch + "...HEAD")
                    : null;
                view.ShowReviewResult(
                    uncommitted
                        ? "Current changes review"
                        : "Branch review | Current: "
                            + currentBranch
                            + " | Parent: "
                            + baseBranch,
                    review,
                    canFix: hasFindings);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task<bool> AnalyzeWarningsAsync(
            DTE2 dte,
            CppPilotToolWindowControl view,
            string buildOutput,
            bool showNoWarnings)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var warnings = BuildDiagnostics.ExtractWarnings(buildOutput);
            if (warnings.Length == 0)
            {
                if (showNoWarnings)
                {
                    view.ShowNoWarnings();
                }

                return false;
            }

            latestWarningWorkingDirectory = GetWorkingDirectory(dte);
            view.ShowDiagnostics(BuildDiagnostics.ParseNavigableWarnings(buildOutput));
            view.ShowAnalyzingWarnings();
            var progress = CreateOperationProgress(view);
            var explanation = await codexCli.ExplainWarningsAsync(
                warnings,
                latestWarningWorkingDirectory,
                progress,
                CurrentOperationToken);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            view.ShowWarningExplanation(explanation);
            return true;
        }

        private async Task FixBuildAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var workingDirectory = latestWorkingDirectory;
                var rebuildAction = rebuildAfterFix;
                var selectedDiagnostic = selectedVisualStudioDiagnostic;
                if (workingDirectory == null
                    || workingDirectory.Length == 0)
                {
                    ClearFixState();
                    return;
                }

                var view = await ShowToolWindowAsync("CppPilot Build Check");
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var contextRefreshStopwatch = Stopwatch.StartNew();
                var contextChanged = RefreshChangedFixContext(
                    dte,
                    view,
                    workingDirectory);
                contextRefreshStopwatch.Stop();
                LogFixPhase("refresh diagnostic context", contextRefreshStopwatch.Elapsed);
                if (contextChanged)
                {
                    return;
                }

                if (selectedDiagnostic == null)
                {
                    await FixAllProgressivelyAsync(
                        dte,
                        view,
                        workingDirectory,
                        rebuildAction);
                    return;
                }

                await FixOneDiagnosticAsync(
                    dte,
                    view,
                    workingDirectory,
                    rebuildAction,
                    selectedDiagnostic);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task FixOneDiagnosticAsync(
            DTE2 dte,
            CppPilotToolWindowControl view,
            string workingDirectory,
            Func<DTE2, CancellationToken, Task>? rebuildAction,
            BuildDiagnostic selectedDiagnostic)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var previousChoices = latestErrorChoices;
            var attemptedChoices = previousChoices
                .Where(choice => IsSameDiagnosticOccurrence(
                    selectedDiagnostic,
                    choice.Diagnostic))
                .Take(1)
                .ToArray();
            if (attemptedChoices.Length == 0)
            {
                attemptedChoices = new[]
                {
                    new VisualStudioDiagnosticChoice(selectedDiagnostic, string.Empty)
                };
            }

            var fixingChoices = SetAttemptedState(
                previousChoices,
                attemptedChoices,
                DiagnosticFixState.Fixing);
            view.ShowErrorFixProgress(
                fixingChoices,
                "Fixing " + selectedDiagnostic.Code + " with the selected AI CLI...",
                "CppPilot is applying a scoped correction to the selected diagnostic.",
                latestRebuildScope);
            var progress = CreateOperationProgress(view);
            var snapshotStopwatch = Stopwatch.StartNew();
            var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory);
            snapshotStopwatch.Stop();
            LogFixPhase("capture Git state", snapshotStopwatch.Elapsed);
            var aiStopwatch = Stopwatch.StartNew();
            var fixSummary = await codexCli.FixVisualStudioDiagnosticAsync(
                latestDiagnostics ?? selectedDiagnostic.RawLine,
                workingDirectory,
                progress,
                CurrentOperationToken);
            aiStopwatch.Stop();
            LogFixPhase("AI correction", aiStopwatch.Elapsed);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            if (rebuildAction == null)
            {
                selectedVisualStudioDiagnostic = null;
                var unverified = SetAttemptedState(
                    previousChoices,
                    attemptedChoices,
                    DiagnosticFixState.NotVerified);
                view.ShowErrorFixChoices(
                    unverified,
                    fixSummary + Environment.NewLine + Environment.NewLine
                        + "CppPilot could not identify a build scope. Rebuild manually to verify the change.",
                    context: null,
                    rebuildScope: null);
                await RememberCodexChangesAsync(snapshot, view);
                return;
            }

            view.ShowErrorFixProgress(
                SetAttemptedState(
                    previousChoices,
                    attemptedChoices,
                    DiagnosticFixState.Verifying),
                "Building to verify the fix...",
                fixSummary,
                latestRebuildScope);
            var rebuildStopwatch = Stopwatch.StartNew();
            await rebuildAction(dte, CurrentOperationToken);
            rebuildStopwatch.Stop();
            LogFixPhase("verification build", rebuildStopwatch.Elapsed);
            var verificationStopwatch = Stopwatch.StartNew();
            var verification = await ReadVerifiedErrorChoicesAsync(
                dte,
                workingDirectory);
            verificationStopwatch.Stop();
            LogFixPhase("read verification diagnostics", verificationStopwatch.Elapsed);
            var displayedChoices = ApplyVerificationStates(
                previousChoices,
                verification.Choices,
                attemptedChoices);
            StoreCurrentErrorChoices(
                dte,
                verification.Choices,
                workingDirectory,
                rebuildAction);
            var selectedRemains = verification.Choices.Any(choice =>
                IsSameDiagnosticOccurrence(
                    selectedDiagnostic,
                    choice.Diagnostic));
            var summary = fixSummary + Environment.NewLine + Environment.NewLine
                + (selectedRemains
                    ? "The selected error is still present."
                    : "The selected error was resolved.")
                + (verification.Choices.Count == 0
                    ? " No build errors remain."
                    : " " + verification.Choices.Count + " build error"
                        + (verification.Choices.Count == 1 ? " remains." : "s remain."));
            view.ShowErrorFixChoices(
                displayedChoices,
                summary,
                context: null,
                rebuildScope: latestRebuildScope,
                canRebuildAgain: verification.Choices.Count > 0);
            var changesStopwatch = Stopwatch.StartNew();
            await RememberCodexChangesAsync(snapshot, view);
            changesStopwatch.Stop();
            LogFixPhase("compare Git state", changesStopwatch.Elapsed);
        }

        private static void LogFixPhase(string phase, TimeSpan elapsed)
        {
            CppPilotLog.Info(
                "Fix phase " + phase + " completed in " + elapsed + ".");
        }

        private async Task FixAllProgressivelyAsync(
            DTE2 dte,
            CppPilotToolWindowControl view,
            string workingDirectory,
            Func<DTE2, CancellationToken, Task>? rebuildAction)
        {
            const int maximumPasses = 8;
            const int maximumBatchSize = 8;
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var currentChoices = latestErrorChoices
                .Where(choice => choice.CanFix)
                .ToArray();
            if (currentChoices.Length == 0)
            {
                return;
            }

            var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory);
            var summaries = new List<string>();
            var resolvedHistory = new List<VisualStudioDiagnosticChoice>();
            IReadOnlyList<VisualStudioDiagnosticChoice> displayedChoices = currentChoices;
            for (var pass = 1; pass <= maximumPasses && currentChoices.Length > 0; pass++)
            {
                var attemptedChoices = SelectFixAllBatch(
                    currentChoices,
                    maximumBatchSize);

                var fixingChoices = SetAttemptedState(
                    currentChoices,
                    attemptedChoices,
                    DiagnosticFixState.Fixing);
                view.ShowErrorFixProgress(
                    fixingChoices,
                    "Fix all: pass " + pass + " of " + maximumPasses,
                    "CppPilot is correcting a batch of " + attemptedChoices.Count
                        + " independent error"
                        + (attemptedChoices.Count == 1 ? "." : "s."),
                    latestRebuildScope);
                var progress = CreateOperationProgress(view);
                var fixSummary = await codexCli.FixAsync(
                    CreateFixPrompt(dte, attemptedChoices),
                    workingDirectory,
                    progress,
                    CurrentOperationToken);
                summaries.Add("Pass " + pass + ": " + fixSummary);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                if (rebuildAction == null)
                {
                    displayedChoices = SetAttemptedState(
                        currentChoices,
                        attemptedChoices,
                        DiagnosticFixState.NotVerified);
                    view.ShowErrorFixChoices(
                        displayedChoices,
                        string.Join(Environment.NewLine + Environment.NewLine, summaries)
                            + Environment.NewLine + Environment.NewLine
                            + "CppPilot could not identify a build scope. Rebuild manually to verify the changes.",
                        context: null,
                        rebuildScope: null);
                    await RememberCodexChangesAsync(snapshot, view);
                    return;
                }

                view.ShowErrorFixProgress(
                    SetAttemptedState(
                        currentChoices,
                        attemptedChoices,
                        DiagnosticFixState.Verifying),
                    "Verifying pass " + pass + " of " + maximumPasses + "...",
                    "CppPilot is rebuilding " + latestRebuildScope + ".",
                    latestRebuildScope);
                var previousSignature = CreateDiagnosticSignature(currentChoices);
                await rebuildAction(dte, CurrentOperationToken);
                var verification = await ReadVerifiedErrorChoicesAsync(
                    dte,
                    workingDirectory);
                displayedChoices = ApplyVerificationStates(
                    currentChoices,
                    verification.Choices,
                    attemptedChoices);
                resolvedHistory.RemoveAll(resolved => verification.Choices.Any(current =>
                    IsSameDiagnosticOccurrence(
                        resolved.Diagnostic,
                        current.Diagnostic)));
                foreach (var resolved in displayedChoices.Where(choice =>
                    choice.FixState == DiagnosticFixState.Resolved))
                {
                    if (!resolvedHistory.Any(existing =>
                        IsSameDiagnosticOccurrence(
                            existing.Diagnostic,
                            resolved.Diagnostic)))
                    {
                        resolvedHistory.Add(resolved);
                    }
                }

                displayedChoices = resolvedHistory
                    .Concat(displayedChoices.Where(choice =>
                        choice.FixState != DiagnosticFixState.Resolved))
                    .ToArray();
                StoreCurrentErrorChoices(
                    dte,
                    verification.Choices,
                    workingDirectory,
                    rebuildAction);
                if (verification.Choices.Count == 0)
                {
                    currentChoices = Array.Empty<VisualStudioDiagnosticChoice>();
                    break;
                }

                var nextChoices = verification.Choices.ToArray();
                if (string.Equals(
                    previousSignature,
                    CreateDiagnosticSignature(nextChoices),
                    StringComparison.Ordinal))
                {
                    currentChoices = nextChoices;
                    summaries.Add("CppPilot stopped because the rebuild did not change the diagnostics.");
                    break;
                }

                currentChoices = nextChoices;
            }

            var remainingCount = currentChoices.Length;
            var resultSummary = string.Join(
                    Environment.NewLine + Environment.NewLine,
                    summaries)
                + Environment.NewLine + Environment.NewLine
                + (remainingCount == 0
                    ? "No build errors remain."
                    : remainingCount + " build error"
                        + (remainingCount == 1 ? " remains." : "s remain."));
            view.ShowErrorFixChoices(
                displayedChoices,
                resultSummary,
                context: null,
                rebuildScope: latestRebuildScope,
                canRebuildAgain: remainingCount > 0);
            await RememberCodexChangesAsync(snapshot, view);
        }

        private static IReadOnlyList<VisualStudioDiagnosticChoice> SetAttemptedState(
            IReadOnlyList<VisualStudioDiagnosticChoice> choices,
            IReadOnlyList<VisualStudioDiagnosticChoice> attemptedChoices,
            DiagnosticFixState state)
        {
            return choices.Select(choice => attemptedChoices.Any(attempted =>
                    string.Equals(
                        choice.ProjectName,
                        attempted.ProjectName,
                        StringComparison.OrdinalIgnoreCase)
                    && IsSameDiagnosticOccurrence(
                        choice.Diagnostic,
                        attempted.Diagnostic))
                    ? choice.WithState(state)
                    : choice)
                .ToArray();
        }

        private static string CreateFixPrompt(
            DTE2 dte,
            IReadOnlyList<VisualStudioDiagnosticChoice> choices)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var configurationName = dte.Solution.SolutionBuild
                .ActiveConfiguration?.Name ?? string.Empty;
            return string.Join(
                Environment.NewLine + Environment.NewLine,
                choices.Select(choice => VisualStudioErrorListSelection.CreateContext(
                    choice.Diagnostic,
                    choice.ProjectName,
                    configurationName)));
        }

        private async Task<(string BuildOutput, IReadOnlyList<VisualStudioDiagnosticChoice> Choices)>
            ReadVerifiedErrorChoicesAsync(
                DTE2 dte,
                string workingDirectory)
        {
            await WaitForErrorListToStabilizeAsync(
                dte,
                workingDirectory,
                CurrentOperationToken);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var buildOutput = await ReadBuildOutputWhenReadyAsync(
                dte,
                CurrentOperationToken);
            return (
                buildOutput,
                CreateErrorFixChoices(dte, workingDirectory, buildOutput));
        }

        private void StoreCurrentErrorChoices(
            DTE2 dte,
            IReadOnlyList<VisualStudioDiagnosticChoice> choices,
            string workingDirectory,
            Func<DTE2, CancellationToken, Task>? rebuildAction)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            selectedVisualStudioDiagnostic = null;
            latestDiagnostics = CreateFixPrompt(dte, choices);
            latestWorkingDirectory = workingDirectory;
            rebuildAfterFix = rebuildAction;
            CaptureErrorFixContext(dte, choices);
        }

        private async Task RebuildAndRefreshAsync()
        {
            var rebuildAction = rebuildAfterFix;
            var workingDirectory = latestWorkingDirectory;
            var rebuildScope = latestRebuildScope;
            if (rebuildAction == null || string.IsNullOrWhiteSpace(workingDirectory))
            {
                return;
            }

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
            if (dte == null)
            {
                throw new InvalidOperationException(
                    "Visual Studio did not provide the DTE service.");
            }

            var view = await ShowToolWindowAsync("CppPilot Build Check");
            var previousChoices = latestErrorChoices;
            view.ShowErrorFixProgress(
                previousChoices.Select(choice => choice.WithState(
                    DiagnosticFixState.Verifying)).ToArray(),
                "Building to refresh errors...",
                "Rebuilding the configured verification scope.",
                rebuildScope);
            await rebuildAction(dte, CurrentOperationToken);
            var verification = await ReadVerifiedErrorChoicesAsync(
                dte,
                workingDirectory!);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var displayedChoices = ApplyVerificationStates(
                previousChoices,
                verification.Choices,
                Array.Empty<VisualStudioDiagnosticChoice>());
            StoreCurrentErrorChoices(
                dte,
                verification.Choices,
                workingDirectory!,
                rebuildAction);
            latestRebuildScope = rebuildScope;
            view.ShowErrorFixChoices(
                displayedChoices,
                verification.Choices.Count == 0
                    ? "The verification rebuild completed successfully. No build errors remain."
                    : "The rebuild completed and " + verification.Choices.Count
                        + " build error"
                        + (verification.Choices.Count == 1 ? " remains." : "s remain."),
                context: null,
                rebuildScope: rebuildScope,
                canRebuildAgain: verification.Choices.Count > 0);
        }

        private static async Task WaitForErrorListToStabilizeAsync(
            DTE2 dte,
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            string? previousSignature = null;
            var stableSamples = 0;
            for (var attempt = 0; attempt < 8; attempt++)
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    cancellationToken);
                var signature = string.Join(
                    "\n",
                    VisualStudioErrorListSelection.ReadErrors(dte, workingDirectory)
                        .Select(choice => choice.Diagnostic.Code
                            + "|" + choice.Diagnostic.FilePath
                            + "|" + choice.Diagnostic.Line
                            + "|" + choice.Diagnostic.Message));
                if (string.Equals(signature, previousSignature, StringComparison.Ordinal))
                {
                    stableSamples++;
                    if (stableSamples >= 2)
                    {
                        return;
                    }
                }
                else
                {
                    previousSignature = signature;
                    stableSamples = 0;
                }

                await Task.Delay(250, cancellationToken);
            }
        }

        private async Task FixSelectedWarningAsync(BuildDiagnostic warning)
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var workingDirectory = latestWarningWorkingDirectory;
                if (workingDirectory == null || workingDirectory.Length == 0)
                {
                    return;
                }

                var view = await ShowToolWindowAsync("CppPilot Build Check");
                view.ShowFixingWarning(warning);
                var progress = CreateOperationProgress(view);
                var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory);
                var fixSummary = await codexCli.FixWarningAsync(
                    warning,
                    workingDirectory,
                    progress,
                    CurrentOperationToken);
                var changes = await FindCodexChangesAsync(snapshot);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                latestWarningWorkingDirectory = null;
                view.ShowWarningFixApplied(fixSummary);
                OfferCodexChangesReview(view, changes);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task FixReviewFindingsAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var findings = latestReviewFindings;
                var workingDirectory = latestWorkingDirectory;
                var reviewScope = latestReviewScope;
                if (findings == null
                    || findings.Length == 0
                    || workingDirectory == null
                    || workingDirectory.Length == 0
                    || reviewScope == null
                    || reviewScope.Length == 0)
                {
                    return;
                }

                var view = await ShowToolWindowAsync("CppPilot Review");
                view.ShowFixingReview();
                var progress = CreateOperationProgress(view);
                var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory);
                var fixSummary = await codexCli.FixReviewAsync(
                    findings,
                    latestReviewedPatch,
                    reviewScope,
                    CppPilotLocalizer.Language,
                    workingDirectory,
                    progress,
                    CurrentOperationToken);
                var changes = await FindCodexChangesAsync(snapshot);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                ClearFixState();
                view.ShowReviewFixApplied(fixSummary);
                OfferCodexChangesReview(view, changes);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task<GitWorkspaceSnapshot?> TryCaptureWorkspaceSnapshotAsync(
            string workingDirectory)
        {
            try
            {
                return await gitCli.CaptureWorkspaceSnapshotAsync(
                    workingDirectory,
                    CurrentOperationToken);
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                CppPilotLog.Info(
                    "CppPilot could not capture the Git state before an AI action: "
                        + exception.Message);
                return null;
            }
        }

        private async Task<GitActionChanges?> FindCodexChangesAsync(
            GitWorkspaceSnapshot? snapshot)
        {
            if (snapshot == null)
            {
                return null;
            }

            try
            {
                return await gitCli.FindChangesSinceAsync(snapshot, CurrentOperationToken);
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                CppPilotLog.Info(
                    "CppPilot could not compare the Git state after an AI action: "
                        + exception.Message);
                return null;
            }
        }

        private async Task RememberCodexChangesAsync(
            GitWorkspaceSnapshot? snapshot,
            CppPilotToolWindowControl view)
        {
            var changes = await FindCodexChangesAsync(snapshot);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            OfferCodexChangesReview(view, changes);
        }

        private void OfferCodexChangesReview(
            CppPilotToolWindowControl view,
            GitActionChanges? changes)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (changes == null || !changes.HasChanges)
            {
                return;
            }

            latestCodexChanges = changes;
            view.OfferCodexChangesReview(
                changes.ExclusiveFiles.Count,
                changes.MixedFiles.Count);
            view.AppendActivity(CreateCodexChangesActivity(
                changes.ExclusiveFiles.Count,
                changes.MixedFiles.Count));
        }

        internal static string CreateCodexChangesActivity(
            int isolatedFileCount,
            int mixedFileCount)
        {
            var message = "Detected "
                + (isolatedFileCount + mixedFileCount)
                + " file(s) changed during this AI action.";
            if (mixedFileCount > 0)
            {
                message += " Files with pre-existing changes will be excluded from the isolated review.";
            }

            return message + (isolatedFileCount > 0
                ? " Review and undo actions are available under More actions."
                : " Inspect mixed changes is available under More actions.");
        }

        private async Task ReviewLatestCodexChangesAsync()
        {
            var changes = latestCodexChanges;
            if (changes == null || !changes.HasChanges)
            {
                return;
            }

            var view = await ShowToolWindowAsync("CppPilot Review");
            if (changes.ExclusiveFiles.Count == 0)
            {
                view.ShowReviewResult(
                    "AI changes cannot be isolated",
                    "The AI changed only files that already had local modifications. CppPilot "
                        + "will not attribute their complete Git diff to the AI. Run Review Changes "
                        + "to review the combined worktree instead.\n\nFiles: "
                        + string.Join(", ", changes.MixedFiles),
                    canFix: false);
                return;
            }

            view.ShowReviewing(
                "Reviewing " + changes.ExclusiveFiles.Count + " AI-changed file(s)...");
            var patch = await gitCli.GetChangesPatchAsync(changes, CurrentOperationToken);
            if (string.IsNullOrWhiteSpace(patch))
            {
                view.ShowReviewResult(
                    "AI changes review",
                    "No remaining isolated patch was found. The files may have been restored or committed.",
                    canFix: false);
                return;
            }

            var review = await codexCli.ReviewCodexChangesAsync(
                patch,
                CppPilotLocalizer.Language,
                changes.RepositoryRoot,
                CreateOperationProgress(view),
                CurrentOperationToken);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var hasFindings = ReviewFindings.HasFindings(review);
            latestReviewFindings = hasFindings ? review : null;
            latestReviewedPatch = hasFindings ? patch : null;
            latestReviewScope = hasFindings ? "latest isolated AI action" : null;
            latestWorkingDirectory = changes.RepositoryRoot;
            view.ShowReviewResult("AI changes review", review, canFix: hasFindings);
        }

        private async Task UndoLatestCodexChangesAsync()
        {
            var changes = latestCodexChanges;
            if (changes == null || changes.ExclusiveFiles.Count == 0)
            {
                return;
            }

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                "Undo changes in "
                    + changes.ExclusiveFiles.Count
                    + " file(s) from the latest AI action?\n\n"
                    + "Files modified again since that action will make the operation stop. "
                    + "Files with pre-existing changes are excluded. Newly created files are "
                    + "moved to a recoverable local backup.",
                "CppPilot: Undo AI Changes",
                OLEMSGICON.OLEMSGICON_WARNING,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_SECOND);
            if (confirmation != (int)VSConstants.MessageBoxResult.IDYES)
            {
                return;
            }

            var view = await ShowToolWindowAsync("CppPilot");
            view.ShowUndoingCodexChanges();
            var result = await gitCli.RestoreActionChangesAsync(
                changes,
                CurrentOperationToken);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            latestCodexChanges = null;
            var details = result.RestoredFiles.Count
                + " file(s) restored."
                + (result.BackupDirectory == null
                    ? string.Empty
                    : "\n\nNew files were moved to this backup:\n" + result.BackupDirectory)
                + (changes.MixedFiles.Count == 0
                    ? string.Empty
                    : "\n\n"
                        + changes.MixedFiles.Count
                        + " mixed file(s) were left untouched.");
            view.ShowCodexChangesUndone(details);
        }

        private void ClearFixState()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            latestDiagnostics = null;
            latestWorkingDirectory = null;
            latestWarningWorkingDirectory = null;
            latestReviewFindings = null;
            latestReviewedPatch = null;
            latestReviewScope = null;
            latestCrashContext = null;
            latestCrashAnalysis = null;
            latestCrashWorkingDirectory = null;
            rebuildAfterFix = null;
            latestRebuildScope = string.Empty;
            selectedVisualStudioDiagnostic = null;
            latestErrorChoices = Array.Empty<VisualStudioDiagnosticChoice>();
            latestFixContextFingerprint = string.Empty;
        }

        private async Task<CppPilotToolWindowControl> ShowToolWindowAsync(
            string? caption = null)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            if (!string.IsNullOrWhiteSpace(caption))
            {
                currentToolWindowCaption = CppPilotLocalizer.Text(caption!);
            }

            var window = await package.ShowToolWindowAsync(
                    typeof(CppPilotToolWindow),
                    0,
                    create: true,
                    package.DisposalToken)
                as CppPilotToolWindow;
            if (window == null)
            {
                throw new InvalidOperationException("CppPilot could not create its result window.");
            }

            window.Caption = currentToolWindowCaption;
            return ConfigureToolWindow(window);
        }

        private CppPilotToolWindowControl ConfigureToolWindow(
            CppPilotToolWindow window)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            window.Control.FixRequested = () => RunOperationAsync(FixBuildAsync);
            window.Control.FixReviewRequested = () => RunOperationAsync(FixReviewFindingsAsync);
            window.Control.ReviewCodexChangesRequested =
                () => RunOperationAsync(ReviewLatestCodexChangesAsync);
            window.Control.UndoCodexChangesRequested =
                () => RunOperationAsync(UndoLatestCodexChangesAsync);
            window.Control.FixCrashRequested = () => RunOperationAsync(FixCrashAsync);
            window.Control.ChatPromptRequested = RunChatOperationAsync;
            window.Control.NewChatRequested = StartNewCodexChatAsync;
            window.Control.ChatTranscriptChanged = UpdateChatTranscriptAsync;
            window.Control.ChatHistorySelectionRequested = SelectChatConversationAsync;
            window.Control.DeleteChatHistoryRequested = DeleteChatConversationAsync;
            window.Control.FixWarningRequested =
                warning => RunOperationAsync(() => FixSelectedWarningAsync(warning));
            window.Control.FixDiagnosticRequested =
                choice => RunOperationAsync(() => FixSelectedDiagnosticAsync(choice));
            window.Control.RebuildRequested =
                () => RunOperationAsync(RebuildAndRefreshAsync);
            window.Control.OpenDiagnosticRequested = OpenDiagnosticAsync;
            window.Control.CancelRequested = CancelCurrentOperationAsync;
            window.Control.ClearLocalDataRequested = ClearLocalDataAsync;
            window.Control.TelemetrySettingsRequested = ConfigureTelemetryAsync;
            window.Control.HomeCheckBuildRequested =
                () => RunOperationAsync(CheckLastBuildAsync);
            window.Control.HomeReviewRequested =
                () => RunOperationAsync(ReviewCurrentChangesAsync);
            window.Control.HomeChatRequested =
                () => RunOperationAsync(OpenCodexChatAsync);
            window.Control.HomeBuildProjectRequested =
                () => RunOperationAsync(CheckSelectedProjectAsync);
            window.Control.HomeReviewBranchRequested =
                () => RunOperationAsync(ReviewBranchChangesAsync);
            window.Control.HomeCodexSettingsRequested = async () =>
            {
                await RunOperationAsync(ConfigureCodexCliAsync);
                await OpenHomeAsync();
            };
            window.Control.HomeCodexUsageRefreshRequested = async () =>
            {
                var usage = await ReadHomeCodexUsageAsync(
                    forceRefresh: true,
                    package.DisposalToken);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    package.DisposalToken);
                window.Control.UpdateHomeCodexUsage(usage);
            };
            window.Control.HomeRequested = OpenHomeAsync;
            window.Control.UiExceptionRaised = ShowExceptionAsync;
            toolWindowControl = window.Control;
            window.Control.SetAgentProvider(preferencesStore.GetConfiguredAgentProvider());
            window.Control.SetOperationActive(activeOperationCancellation != null);
            return window.Control;
        }

        private async Task ConfigureTelemetryAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            if (!CppPilotTelemetry.IsConfigured)
            {
                VsShellUtilities.ShowMessageBox(
                    package,
                    "Anonymous telemetry is not configured in this CppPilot build, so no usage data is sent.",
                    "CppPilot: Anonymous Telemetry",
                    OLEMSGICON.OLEMSGICON_INFO,
                    OLEMSGBUTTON.OLEMSGBUTTON_OK,
                    OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
                return;
            }

            var current = preferencesStore.GetTelemetryConsent();
            var result = VsShellUtilities.ShowMessageBox(
                package,
                "Current setting: " + current + "\n\n"
                    + "Share anonymous feature category, completion outcome, coarse duration, technical error category/HRESULT, and AI CLI status?\n\n"
                    + "No code, prompts, responses, paths, project names, build output, Git data, images, call stacks, variables, account identifiers, or tokens are collected.\n\n"
                    + "Choose Yes to enable, No to disable, or Cancel to keep the current setting.",
                "CppPilot: Anonymous Telemetry",
                OLEMSGICON.OLEMSGICON_INFO,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNOCANCEL,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_THIRD);
            if (result == (int)VSConstants.MessageBoxResult.IDYES)
            {
                preferencesStore.SetTelemetryConsent(true);
            }
            else if (result == (int)VSConstants.MessageBoxResult.IDNO)
            {
                preferencesStore.SetTelemetryConsent(false);
            }
        }

        private async Task ShowExceptionAsync(Exception exception)
        {
            activeOperationHadError = true;
            CppPilotTelemetry.TrackFailure(preferencesStore, exception);
            CppPilotLog.Error("A CppPilot operation failed.", exception);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (toolWindowControl != null)
            {
                toolWindowControl.ShowError(exception.Message, latestDiagnostics != null);
                return;
            }

            VsShellUtilities.ShowMessageBox(
                package,
                exception.Message,
                "CppPilot",
                OLEMSGICON.OLEMSGICON_CRITICAL,
                OLEMSGBUTTON.OLEMSGBUTTON_OK,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
        }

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
