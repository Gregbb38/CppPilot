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
        private readonly CppPilotPreferencesStore preferencesStore =
            new CppPilotPreferencesStore();
        private readonly List<ChatConversation> chatHistory;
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
        private CancellationTokenSource? activeOperationCancellation;
        private readonly DebuggerEvents debuggerEvents;
        private CrashAnalysisInfoBar? crashInfoBar;
        private TelemetryConsentInfoBar? telemetryConsentInfoBar;
        private bool activeOperationHadError;
        private bool userCommandInvoked;
        private dbgEventReason lastDebuggerBreakReason;
        private string currentToolWindowCaption = "CppPilot";

        private CancellationToken CurrentOperationToken =>
            activeOperationCancellation?.Token ?? package.DisposalToken;

        private ExplainBuildErrorsCommand(
            AsyncPackage package,
            OleMenuCommandService commandService,
            DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            this.package = package ?? throw new ArgumentNullException(nameof(package));
            this.dte = dte ?? throw new ArgumentNullException(nameof(dte));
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
                AuthenticationRequiredHandler = AuthenticateCodexCliAsync,
                ModelOverrideProvider = preferencesStore.GetCodexModel,
                StatusObserved = status =>
                    CppPilotTelemetry.TrackCodexStatus(preferencesStore, status)
            };
            chatHistory = chatHistoryStore.Load();
            debuggerEvents = dte.Events.DebuggerEvents;
            debuggerEvents.OnEnterBreakMode += OnEnterBreakMode;
            var homeCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(OpenHomeSafelyAsync);
                },
                new CommandID(CommandSet, HomeCommandId));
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
            checkLastBuildWarningsCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(checkLastBuildWarningsCommand, HasOpenSolution(dte));
            commandService.AddCommand(checkLastBuildWarningsCommand);

            var reviewCurrentChangesCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(ReviewCurrentChangesAsync));
                },
                new CommandID(CommandSet, ReviewCurrentChangesCommandId));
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
            reviewCurrentFileChangesCommand.BeforeQueryStatus += (_, __) =>
                SetCommandAvailability(
                    reviewCurrentFileChangesCommand,
                    HasActiveCppDocument(dte) && HasGitWorkspace(dte));
            commandService.AddCommand(reviewCurrentFileChangesCommand);

            var codexChatCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    CppPilotLog.Info("Command invoked: Codex Chat.");
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(OpenCodexChatAsync));
                },
                new CommandID(CommandSet, CodexChatCommandId));
            commandService.AddCommand(codexChatCommand);

            var codexSettingsCommand = new OleMenuCommand(
                (_, __) =>
                {
                    userCommandInvoked = true;
                    _ = package.JoinableTaskFactory.RunAsync(
                        () => RunOperationAsync(ConfigureCodexCliAsync));
                },
                new CommandID(CommandSet, CodexSettingsCommandId));
            commandService.AddCommand(codexSettingsCommand);

            _ = package.JoinableTaskFactory.RunAsync(ShowHomeOnFirstLaunchAsync);
        }

        private async Task ShowHomeOnFirstLaunchAsync()
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), package.DisposalToken);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    package.DisposalToken);
                var version = GetExtensionVersion();
                if (userCommandInvoked
                    || activeOperationCancellation != null
                    || !preferencesStore.ShouldShowHome(version)
                    || !HasOpenSolution(dte)
                    || dte.Debugger.CurrentMode != dbgDebugMode.dbgDesignMode)
                {
                    return;
                }

                await OpenHomeAsync();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not show its welcome page.", exception);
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
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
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
            var view = await ShowToolWindowAsync("CppPilot Home");
            view.ShowHome(
                solution,
                branch,
                hasSolution,
                hasGitWorkspace,
                hasSelectedProject);
            preferencesStore.MarkHomeSeen(GetExtensionVersion());

            var workingDirectory = GetWorkingDirectory(dte);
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

            var codexStatus = await ReadHomeCodexStatusAsync(package.DisposalToken);
            var codexUsage = await ReadHomeCodexUsageAsync(
                forceRefresh: false,
                package.DisposalToken);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            view.UpdateHomeCodexStatus(codexStatus);
            view.UpdateHomeCodexUsage(codexUsage);
        }

        private static async Task<string> ReadHomeCodexUsageAsync(
            bool forceRefresh,
            CancellationToken cancellationToken)
        {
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

        private static async Task<string> ReadHomeCodexStatusAsync(
            CancellationToken cancellationToken)
        {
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
            if (reason != dbgEventReason.dbgEventReasonBreakpoint
                && reason != dbgEventReason.dbgEventReasonExceptionThrown
                && reason != dbgEventReason.dbgEventReasonExceptionNotHandled)
            {
                return;
            }

            if (!IsCppDocument(dte.ActiveDocument))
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
            if (reason == dbgEventReason.dbgEventReasonBreakpoint)
            {
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte != null && IsConfiguredUserBreakpointHit(dte))
                {
                    return;
                }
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
            var reasonLabel = reason == dbgEventReason.dbgEventReasonExceptionThrown
                || reason == dbgEventReason.dbgEventReasonExceptionNotHandled
                ? "an exception"
                : "a breakpoint or native debug break";
            var model = new InfoBarModel(
                "CppPilot detected " + reasonLabel
                    + ". Analyze the current call stack and local variables?",
                new[] { new InfoBarButton("Analyze Crash") },
                KnownMonikers.StatusInformation,
                isCloseButtonVisible: true);
            var element = infoBarFactory.CreateInfoBar(model);
            var notification = new CrashAnalysisInfoBar(
                package,
                () => RunOperationAsync(AnalyzeCurrentCrashAsync));
            notification.Attach(element);
            crashInfoBar = notification;
            host.AddInfoBar(element);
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
                    if (frameCount >= 12)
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
                AppendExpressions(context, "ARGUMENTS", currentFrame.Arguments, 20);
            }
            catch (COMException exception)
            {
                context.AppendLine().AppendLine(
                    "ARGUMENTS unavailable: " + exception.Message);
            }

            try
            {
                AppendExpressions(context, "LOCALS", currentFrame.Locals, 40);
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
                    + TruncateDebuggerValue(expression.Name, 160)
                    + " : "
                    + TruncateDebuggerValue(expression.Type, 160)
                    + " = "
                    + TruncateDebuggerValue(expression.Value, 500));
                count++;
            }
        }

        private static string TruncateDebuggerValue(string? value, int maximumLength)
        {
            var normalized = (value ?? string.Empty)
                .Replace("\r\n", " ")
                .Replace('\r', ' ')
                .Replace('\n', ' ');
            return normalized.Length <= maximumLength
                ? normalized
                : normalized.Substring(0, maximumLength).TrimEnd() + "...";
        }

        private async Task<bool> RunOperationAsync(
            Func<Task> operation,
            bool preserveChat = false)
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
                    "Help improve CppPilot by sharing anonymous usage, technical failures, and Codex CLI status. No code, prompts, paths, or build output are collected.",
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
            await RunOperationAsync(
                async () =>
                {
                    result = await SendCodexChatPromptAsync(
                        prompt,
                        imagePaths,
                        filePaths);
                },
                preserveChat: true);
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

        private async Task ConfigureCodexCliAsync()
        {
            var forceRefresh = false;
            while (true)
            {
                var status = await ReadCodexStatusAsync(
                    forceRefresh,
                    CurrentOperationToken);
                var models = await ReadCodexModelsAsync(
                    forceRefresh,
                    CurrentOperationToken);
                forceRefresh = false;

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                var dialog = new CodexSettingsDialog(
                    status,
                    preferencesStore.GetCodexModel(),
                    models);
                if (dialog.ShowDialog() != true
                    || dialog.Choice == CodexSettingsChoice.Close)
                {
                    return;
                }

                if (dialog.Choice == CodexSettingsChoice.Rescan)
                {
                    CodexCli.ClearInstallationCache();
                    forceRefresh = true;
                    continue;
                }

                if (dialog.Choice == CodexSettingsChoice.Test)
                {
                    forceRefresh = true;
                    continue;
                }

                if (dialog.Choice == CodexSettingsChoice.SaveModel)
                {
                    try
                    {
                        preferencesStore.SetCodexModel(dialog.SelectedModel);
                        toolWindowControl?.AppendActivity(
                            string.IsNullOrWhiteSpace(dialog.SelectedModel)
                                ? "Codex model reset to the Codex default."
                                : "Codex model set to " + dialog.SelectedModel + ".");
                        return;
                    }
                    catch (ArgumentException exception)
                    {
                        ShowSetupMessage(exception.Message, OLEMSGICON.OLEMSGICON_WARNING);
                        continue;
                    }
                }

                var executable = SelectCodexExecutable();
                if (executable == null)
                {
                    continue;
                }

                var validationError = CodexCli.GetExecutableValidationError(
                    executable,
                    requiresSandboxHelper: true);
                if (validationError != null)
                {
                    ShowSetupMessage(validationError, OLEMSGICON.OLEMSGICON_WARNING);
                    continue;
                }

                try
                {
                    await ReadCodexVersionAsync(executable, CurrentOperationToken);
                    var compatibility = await CodexCli.CheckCompatibilityAsync(
                        executable,
                        CurrentOperationToken);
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
                    forceRefresh = true;
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    ShowSetupMessage(
                        "CppPilot could not run the selected Codex CLI.\n\n"
                            + exception.Message,
                        OLEMSGICON.OLEMSGICON_WARNING);
                }
            }
        }

        private static async Task<IReadOnlyList<string>> ReadCodexModelsAsync(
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

        private static async Task<string> ReadCodexStatusAsync(
            bool forceRefresh,
            CancellationToken cancellationToken)
        {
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
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            var commandService = await package.GetServiceAsync(typeof(IMenuCommandService))
                as OleMenuCommandService;
            var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;

            if (commandService != null && dte != null)
            {
                _ = new ExplainBuildErrorsCommand(package, commandService, dte);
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

                await AnalyzeBuildOutputAsync(dte, view, BuildSolutionAsync);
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
                await AnalyzeBuildOutputAsync(dte, view, rebuildAction: null);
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
                        cancellationToken));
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

        private async Task AnalyzeBuildOutputAsync(
            DTE2 dte,
            CppPilotToolWindowControl view,
            Func<DTE2, CancellationToken, Task>? rebuildAction)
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
            view.ShowDiagnostics(BuildDiagnostics.ParseNavigable(buildOutput));
            view.ShowAnalyzing();
            var progress = CreateOperationProgress(view);

            var explanation = await codexCli.ExplainAsync(
                diagnostics,
                latestWorkingDirectory,
                progress,
                CurrentOperationToken);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            view.ShowExplanation(explanation);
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

                var resumesExistingSession = activeChatConversation != null
                    && string.Equals(
                        codexChatWorkingDirectory,
                        chatWorkspace,
                        StringComparison.OrdinalIgnoreCase);
                if (!resumesExistingSession)
                {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                        CurrentOperationToken);
                    activeChatConversation = chatHistory
                        .Where(conversation => string.Equals(
                            conversation.WorkingDirectory,
                            chatWorkspace,
                            StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(conversation => conversation.UpdatedUtc)
                        .FirstOrDefault()
                        ?? CreateChatConversation(chatWorkspace);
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
                if (workingDirectory == null || workingDirectory.Length == 0)
                {
                    return "CppPilot has no active Codex Chat workspace. Reopen Codex Chat.";
                }

                var view = await ShowToolWindowAsync("CppPilot Chat");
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
                var turn = await codexCli.ChatAsync(
                    codexPrompt,
                    codexChatSessionId,
                    imagePaths,
                    workingDirectory,
                    progress,
                    CurrentOperationToken);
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
                return "The Codex turn was cancelled.";
            }
            catch (Exception exception)
            {
                return "CppPilot could not complete the Codex turn: " + exception.Message;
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

            activeChatConversation = CreateChatConversation(workingDirectory!);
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
                    StringComparison.OrdinalIgnoreCase))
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
                    codexChatWorkingDirectory ?? conversation.WorkingDirectory);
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
            var workingDirectory = codexChatWorkingDirectory
                ?? activeChatConversation?.WorkingDirectory
                ?? Environment.CurrentDirectory;
            activeChatConversation = CreateChatConversation(workingDirectory);
            codexChatSessionId = null;
            codexChatWorkingDirectory = workingDirectory;
            toolWindowControl?.ShowChat(activeChatConversation, GetCurrentChatHistory());
            toolWindowControl?.AppendActivity("Local CppPilot data was cleared.");
        }

        private ChatConversation CreateChatConversation(string workingDirectory)
        {
            var conversation = new ChatConversation
            {
                WorkingDirectory = workingDirectory
            };
            chatHistory.Add(conversation);
            return conversation;
        }

        private IReadOnlyList<ChatConversation> GetCurrentChatHistory()
        {
            var workingDirectory = codexChatWorkingDirectory
                ?? activeChatConversation?.WorkingDirectory;
            return chatHistory
                .Where(conversation => string.Equals(
                    conversation.WorkingDirectory,
                    workingDirectory,
                    StringComparison.OrdinalIgnoreCase))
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
                        context.RepositoryRoot,
                        progress,
                        CurrentOperationToken)
                    : await codexCli.ReviewEntireFileAsync(
                        context.RelativePath,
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
                    var branchContext = await gitCli.DetectBranchContextAsync(
                        workingDirectory,
                        CurrentOperationToken);
                    currentBranch = branchContext.CurrentBranch;
                    baseBranch = branchContext.BaseBranch;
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
                var diagnosticsToFix = latestDiagnostics;
                var workingDirectory = latestWorkingDirectory;
                var rebuildAction = rebuildAfterFix;
                if (diagnosticsToFix == null
                    || diagnosticsToFix.Length == 0
                    || workingDirectory == null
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

                view.ShowFixing();
                var progress = CreateOperationProgress(view);
                var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory);

                var fixSummary = await codexCli.FixAsync(
                    diagnosticsToFix,
                    workingDirectory,
                    progress,
                    CurrentOperationToken);
                var changes = await FindCodexChangesAsync(snapshot);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                if (rebuildAction == null)
                {
                    ClearFixState();
                    view.ShowFixApplied(fixSummary);
                    OfferCodexChangesReview(view, changes);
                    return;
                }

                view.ShowRebuilding(fixSummary);

                await rebuildAction(dte, CurrentOperationToken);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var rebuiltOutput = await ReadBuildOutputWhenReadyAsync(
                    dte,
                    CurrentOperationToken);
                var remainingDiagnostics = BuildDiagnostics.Extract(rebuiltOutput);
                if (remainingDiagnostics.Length == 0)
                {
                    ClearFixState();
                    var analyzedWarnings = await AnalyzeWarningsAsync(
                        dte,
                        view,
                        rebuiltOutput,
                        showNoWarnings: false);
                    if (!analyzedWarnings)
                    {
                        view.ShowSuccess(fixSummary);
                    }
                }
                else
                {
                    latestDiagnostics = remainingDiagnostics;
                    latestWorkingDirectory = GetWorkingDirectory(dte);
                    view.ShowRemainingErrors(
                        fixSummary,
                        BuildDiagnostics.ParseNavigable(rebuiltOutput));
                }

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
                    "CppPilot could not capture the Git state before a Codex action: "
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
                    "CppPilot could not compare the Git state after a Codex action: "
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
            view.AppendActivity(
                "Detected "
                    + (changes.ExclusiveFiles.Count + changes.MixedFiles.Count)
                    + " file(s) changed during this Codex action."
                    + (changes.MixedFiles.Count == 0
                        ? string.Empty
                        : " Files with pre-existing changes will be excluded from the isolated review.")
                    + " Review and undo actions are available under More actions.");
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
                    "Codex changes cannot be isolated",
                    "Codex changed only files that already had local modifications. CppPilot "
                        + "will not attribute their complete Git diff to Codex. Run Review Changes "
                        + "to review the combined worktree instead.\n\nFiles: "
                        + string.Join(", ", changes.MixedFiles),
                    canFix: false);
                return;
            }

            view.ShowReviewing(
                "Reviewing " + changes.ExclusiveFiles.Count + " Codex-changed file(s)...");
            var patch = await gitCli.GetChangesPatchAsync(changes, CurrentOperationToken);
            if (string.IsNullOrWhiteSpace(patch))
            {
                view.ShowReviewResult(
                    "Codex changes review",
                    "No remaining isolated patch was found. The files may have been restored or committed.",
                    canFix: false);
                return;
            }

            var review = await codexCli.ReviewCodexChangesAsync(
                patch,
                changes.RepositoryRoot,
                CreateOperationProgress(view),
                CurrentOperationToken);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var hasFindings = ReviewFindings.HasFindings(review);
            latestReviewFindings = hasFindings ? review : null;
            latestReviewedPatch = hasFindings ? patch : null;
            latestReviewScope = hasFindings ? "latest isolated Codex action" : null;
            latestWorkingDirectory = changes.RepositoryRoot;
            view.ShowReviewResult("Codex changes review", review, canFix: hasFindings);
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
                    + " file(s) from the latest Codex action?\n\n"
                    + "Files modified again since that action will make the operation stop. "
                    + "Files with pre-existing changes are excluded. Newly created files are "
                    + "moved to a recoverable local backup.",
                "CppPilot: Undo Codex Changes",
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
        }

        private async Task<CppPilotToolWindowControl> ShowToolWindowAsync(
            string? caption = null)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            if (!string.IsNullOrWhiteSpace(caption))
            {
                currentToolWindowCaption = caption!;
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
                    + "Share anonymous feature category, completion outcome, coarse duration, technical error category/HRESULT, and Codex CLI status?\n\n"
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
