using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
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
    internal sealed partial class ExplainBuildErrorsCommand
    {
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
    }
}
