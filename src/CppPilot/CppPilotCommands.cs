using System;
using System.Collections.Generic;
using System.ComponentModel.Design;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
    {
        internal const int MaximumCrashStackFrames = VisualStudioDebuggerService.MaximumCrashStackFrames;
        internal const int MaximumCrashArguments = VisualStudioDebuggerService.MaximumCrashArguments;
        internal const int MaximumCrashLocals = VisualStudioDebuggerService.MaximumCrashLocals;
        internal const int MaximumCrashExpressionNameLength = VisualStudioDebuggerService.MaximumCrashExpressionNameLength;
        internal const int MaximumCrashExpressionTypeLength = VisualStudioDebuggerService.MaximumCrashExpressionTypeLength;
        internal const int MaximumCrashExpressionValueLength = VisualStudioDebuggerService.MaximumCrashExpressionValueLength;

        public const int CommandId = 0x0100;
        public const int CheckLastBuildCommandId = 0x0101;
        public const int CheckSelectedProjectCommandId = 0x0102;
        public const int CheckLastBuildWarningsCommandId = 0x0103;
        public const int ReviewCurrentChangesCommandId = 0x0104;
        public const int ReviewBranchChangesCommandId = 0x0105;
        public const int ReviewEntireCurrentFileCommandId = 0x0106;
        public const int ReviewCurrentFileChangesCommandId = 0x0107;
        public const int ChatCommandId = 0x0108;
        public const int AgentCliSettingsCommandId = 0x0109;
        public const int HomeCommandId = 0x010A;
        public const int FixSelectedDiagnosticCommandId = 0x010B;
        public const int ExplainSelectionCommandId = 0x010C;
        public const int AnalyzeCrashDumpCommandId = 0x010D;
        public const int AnalyzeSolutionCommandId = 0x010E;
        public const int AnalyzeSelectedProjectCommandId = 0x010F;
        public const int AnalyzeBuildPerformanceCommandId = 0x0110;
        public const int BuildCheckMenuId = 0x1050;
        public const int ReviewMenuId = 0x1070;
        public const int ProjectAnalysisMenuId = 0x10A0;
        public static readonly Guid CommandSet = new Guid("c5c49e45-18c6-4cfa-9bb7-c2e7b46f8fa6");
        private const string VisualCppProjectKind =
            "{BC8A1FFA-BEE3-4634-8014-F334798102B3}";

        private readonly AsyncPackage package;
        private readonly DTE2 dte;
        private readonly AgentCli agentCli;
        private readonly VisualStudioBuildService buildService;
        private readonly VisualStudioDiagnosticsService diagnosticsService;
        private readonly VisualStudioDebuggerService debuggerService;
        private readonly VisualStudioMcpHost visualStudioMcp;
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
        private IReadOnlyList<VisualStudioDiagnosticChoice> latestWarningChoices =
            Array.Empty<VisualStudioDiagnosticChoice>();
        private Func<DTE2, CancellationToken, Task>? warningRebuildAction;
        private string latestWarningRebuildScope = string.Empty;
        private string? latestReviewFindings;
        private string? latestReviewedPatch;
        private string? latestReviewScope;
        private string? latestCrashContext;
        private string? latestCrashAnalysis;
        private string? latestCrashWorkingDirectory;
        private GitActionChanges? latestAgentChanges;
        private string? chatSessionId;
        private string? chatWorkingDirectory;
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
        // Updated on every break, unlike lastDebuggerBreakReason which follows crash notifications.
        private dbgEventReason currentDebuggerBreakReason;
        private string currentToolWindowCaption = "CppPilot";

        private CancellationToken CurrentOperationToken =>
            activeOperationCancellation?.Token ?? package.DisposalToken;

        private CppPilotCommands(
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
            diagnosticsService = new VisualStudioDiagnosticsService(new DteDiagnosticsBackend(dte));
            debuggerService = new VisualStudioDebuggerService(new DteDebuggerBackend(dte));
            buildService = new VisualStudioBuildService(new DteBuildBackend(dte, debuggerService));
            visualStudioMcp = new VisualStudioMcpHost(ExecuteVisualStudioMcpToolAsync);
            package.DisposalToken.Register(visualStudioMcp.Dispose);
            agentCli = new AgentCli
            {
                MissingExecutableHandler = EnsureCodexCliAsync,
                MissingClaudeExecutableHandler = EnsureClaudeCliAsync,
                AuthenticationRequiredHandler = AuthenticateCodexCliAsync,
                PermissionRequestedHandler = RequestAgentPermissionAsync,
                ModelOverrideProvider = preferencesStore.GetAgentModel,
                ProviderProvider = preferencesStore.GetAgentProvider,
                McpConfigurationPathProvider = () => visualStudioMcp.GetConfigurationPath(
                    preferencesStore.GetMcpConfigurationPath(), preferencesStore.GetVisualStudioMcpEnabled()),
                StatusObserved = status =>
                    CppPilotTelemetry.TrackAgentCliStatus(preferencesStore, status)
            };
            debuggerEvents = dte.Events.DebuggerEvents;
            debuggerEvents.OnEnterBreakMode += OnEnterBreakMode;
            debuggerEvents.OnEnterDesignMode += OnEnterDesignMode;
            try
            {
                RestoreInterruptedCrashDumpSymbols();
            }
            catch (Exception exception) when (exception is System.Runtime.InteropServices.COMException
                || exception is InvalidOperationException)
            {
                CppPilotLog.Error("CppPilot could not restore the symbol path of an interrupted crash dump session.", exception);
            }
            solutionEvents = dte.Events.SolutionEvents;
            solutionEvents.Opened += OnSolutionOpened;
            // Submenus have no handler; registering them lets Visual Studio read their
            // translated text (TextChanges in Commands.vsct).
            foreach (var submenu in new[]
            {
                new KeyValuePair<int, string>(BuildCheckMenuId, "Build & Check"),
                new KeyValuePair<int, string>(ReviewMenuId, "Review"),
                new KeyValuePair<int, string>(ProjectAnalysisMenuId, "Project & Solution")
            })
            {
                commandService.AddCommand(new OleMenuCommand(null, new CommandID(CommandSet, submenu.Key))
                {
                    Text = CppPilotLocalizer.Text(submenu.Value)
                });
            }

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

            var chatCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    CppPilotLog.Info("Command invoked: AI Chat.");
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(OpenChatAsync));
                },
                new CommandID(CommandSet, ChatCommandId));
            chatCommand.Text = CppPilotLocalizer.Text("AI Chat...");
            commandService.AddCommand(chatCommand);

            var explainSelectionCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        ExplainSelectionAsync);
                },
                new CommandID(CommandSet, ExplainSelectionCommandId));
            explainSelectionCommand.Text = CppPilotLocalizer.Text("Explain with CppPilot");
            explainSelectionCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(explainSelectionCommand, HasActiveCppDocument(dte));
            commandService.AddCommand(explainSelectionCommand);

            // Accepts "dump|folder;folder" as an argument, for automation; otherwise asks.
            var analyzeCrashDumpCommand = new OleMenuCommand(
                (_, args) =>
                {
                    userCommandInvoked = true;
                    var argument = (args as OleMenuCmdEventArgs)?.InValue as string;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(
                            () => AnalyzeCrashDumpAsync(argument),
                            operationName: nameof(AnalyzeCrashDumpAsync)));
                },
                new CommandID(CommandSet, AnalyzeCrashDumpCommandId));
            analyzeCrashDumpCommand.Text = CppPilotLocalizer.Text("Analyze Crash Dump...");
            analyzeCrashDumpCommand.ParametersDescription = "$";
            analyzeCrashDumpCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(analyzeCrashDumpCommand, activeOperationCancellation == null);
            commandService.AddCommand(analyzeCrashDumpCommand);

            foreach (var (id, text, run, available) in new (int, string, Func<Task<bool>>, Func<bool>)[]
            {
                (AnalyzeSolutionCommandId, "Analyze Solution",
                    () => RunOperationAsync(AnalyzeSolutionAsync),
                    () => HasOpenSolution(dte)),
                (AnalyzeSelectedProjectCommandId, "Analyze Selected Project",
                    () => RunOperationAsync(AnalyzeSelectedProjectAsync),
                    () => TryGetSelectedProject(dte, out var project) && IsCppProject(project)),
                (AnalyzeBuildPerformanceCommandId, "Build Performance and Modernization",
                    () => RunOperationAsync(AnalyzeBuildPerformanceAsync),
                    () => HasOpenSolution(dte))
            })
            {
                var projectCommand = new OleMenuCommand(
                    (_, __) =>
                    {
                        userCommandInvoked = true;
                        _ = package.JoinableTaskFactory.RunAsync(run);
                    },
                    new CommandID(CommandSet, id));
                projectCommand.Text = CppPilotLocalizer.Text(text);
                projectCommand.BeforeQueryStatus += (_, __) =>
                    SetCommandAvailability(projectCommand, available());
                commandService.AddCommand(projectCommand);
            }

            var agentCliSettingsCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(ConfigureAgentCliAsync));
                },
                new CommandID(CommandSet, AgentCliSettingsCommandId));
            agentCliSettingsCommand.Text = CppPilotLocalizer.Text("AI CLI Settings...");
            commandService.AddCommand(agentCliSettingsCommand);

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
                message = await agentCli.GenerateCommitMessageAsync(
                    changes,
                    CppPilotLocalizer.Language,
                    workingDirectory,
                    null,
                    CurrentOperationToken);
                CurrentOperationToken.ThrowIfCancellationRequested();
            },
            operationName: nameof(StartCommitMessageGenerationAsync));
            return completed ? message : null;
        }

        private async Task<bool> RunOperationAsync(
            Func<Task> operation,
            bool preserveChat = false,
            string? providerOverride = null,
            string? operationName = null)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            if (activeOperationCancellation != null)
            {
                var activeView = await ShowToolWindowAsync();
                activeView.AppendActivity(
                    "CppPilot is already running another operation.");
                return false;
            }

            // Lambdas compile to generated method names, so their callers pass a stable name
            // for logs and telemetry classification.
            operationName ??= operation.Method.Name;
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
                    CppPilotLocalizer.Text("Help improve CppPilot by sharing anonymous usage, technical failures, and AI CLI status. No code, prompts, paths, or build output are collected."),
                    new IVsInfoBarActionItem[]
                    {
                        new InfoBarButton(CppPilotLocalizer.Text("Enable anonymous telemetry")),
                        new InfoBarButton(CppPilotLocalizer.Text("No thanks")),
                        new InfoBarButton(CppPilotLocalizer.Text("Privacy details"))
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

        // Opening settings or the chat is not a completed task worth a consent invitation.
        internal static bool IsTelemetryEligibleOperation(string operationName)
        {
            return !string.Equals(
                    operationName,
                    nameof(ConfigureAgentCliAsync),
                    StringComparison.Ordinal)
                && !string.Equals(
                    operationName,
                    nameof(OpenChatAsync),
                    StringComparison.Ordinal);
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
                    result = await SendChatMessageAsync(
                        prompt,
                        imagePaths,
                        filePaths);
                },
                preserveChat: true,
                providerOverride: chatProvider,
                operationName: nameof(SendChatMessageAsync));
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

            await buildService.CancelAsync();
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
                _ = new CppPilotCommands(
                    package,
                    commandService,
                    dte,
                    preferencesStore,
                    selectedUiLanguage);
            }
        }

        private async Task ClearLocalDataAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                CppPilotLocalizer.Text("Delete all CppPilot conversations, pasted images, undo backups, local preferences, and diagnostic logs from this computer?"),
                CppPilotLocalizer.Text("CppPilot: Clear Local Data"),
                OLEMSGICON.OLEMSGICON_WARNING,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_SECOND);
            if (confirmation != (int)VSConstants.MessageBoxResult.IDYES)
            {
                return;
            }

            await chatHistoryPersistence.RunAsync(() =>
            {
                visualStudioMcp.GetConfigurationPath(null, enabled: false);
                chatHistoryStore.Clear();
                gitCli.ClearUndoBackups();
                preferencesStore.Clear();
                CppPilotLog.Clear();
            }).ConfigureAwait(false);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            chatHistory.Clear();
            chatHistoryLoaded = true;
            var workingDirectory = chatWorkingDirectory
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
            chatSessionId = null;
            chatWorkingDirectory = workingDirectory;
            toolWindowControl?.ShowChat(activeChatConversation, GetCurrentChatHistory());
            toolWindowControl?.AppendActivity("Local CppPilot data was cleared.");
        }

        private void ClearFixState()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            latestDiagnostics = null;
            latestWorkingDirectory = null;
            latestWarningWorkingDirectory = null;
            latestWarningChoices = Array.Empty<VisualStudioDiagnosticChoice>();
            warningRebuildAction = null;
            latestWarningRebuildScope = string.Empty;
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
            window.Control.ReviewAgentChangesRequested =
                () => RunOperationAsync(ReviewLatestAgentChangesAsync);
            window.Control.UndoAgentChangesRequested =
                () => RunOperationAsync(UndoLatestAgentChangesAsync);
            window.Control.FixCrashRequested = () => RunOperationAsync(FixCrashAsync);
            window.Control.ContinueInChatRequested = ContinueInChatAsync;
            window.Control.ChatPromptRequested = RunChatOperationAsync;
            window.Control.NewChatRequested = StartNewChatAsync;
            window.Control.ChatTranscriptChanged = UpdateChatTranscriptAsync;
            window.Control.ChatHistorySelectionRequested = SelectChatConversationAsync;
            window.Control.DeleteChatHistoryRequested = DeleteChatConversationAsync;
            window.Control.FixWarningChoiceRequested =
                choice => RunOperationAsync(
                    () => FixWarningChoiceAsync(choice),
                    operationName: nameof(FixWarningChoiceAsync));
            window.Control.FixAllWarningsRequested =
                () => RunOperationAsync(FixAllWarningsAsync);
            window.Control.FixDiagnosticRequested =
                choice => RunOperationAsync(
                    () => FixSelectedDiagnosticAsync(choice),
                    operationName: nameof(FixSelectedDiagnosticAsync));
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
                () => RunOperationAsync(OpenChatAsync);
            window.Control.HomeBuildProjectRequested =
                () => RunOperationAsync(CheckSelectedProjectAsync);
            window.Control.HomeReviewBranchRequested =
                () => RunOperationAsync(ReviewBranchChangesAsync);
            window.Control.HomeAgentCliSettingsRequested = async () =>
            {
                await RunOperationAsync(ConfigureAgentCliAsync);
                await OpenHomeAsync();
            };
            window.Control.HomeProviderUsageRefreshRequested = async () =>
            {
                var usage = await ReadHomeProviderUsageAsync(
                    forceRefresh: true,
                    package.DisposalToken);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    package.DisposalToken);
                window.Control.UpdateHomeProviderUsage(usage);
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
                    CppPilotLocalizer.Text("Anonymous telemetry is not configured in this CppPilot build, so no usage data is sent."),
                    CppPilotLocalizer.Text("CppPilot: Anonymous Telemetry"),
                    OLEMSGICON.OLEMSGICON_INFO,
                    OLEMSGBUTTON.OLEMSGBUTTON_OK,
                    OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
                return;
            }

            var current = preferencesStore.GetTelemetryConsent();
            var result = VsShellUtilities.ShowMessageBox(
                package,
                CppPilotLocalizer.Format(
                    "Current setting: {0}\n\n"
                        + "Share anonymous feature category, completion outcome, coarse duration, technical error category/HRESULT, and AI CLI status?\n\n"
                        + "No code, prompts, responses, paths, project names, build output, Git data, images, call stacks, variables, account identifiers, or tokens are collected.\n\n"
                        + "Choose Yes to enable, No to disable, or Cancel to keep the current setting.",
                    current),
                CppPilotLocalizer.Text("CppPilot: Anonymous Telemetry"),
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
    }
}
