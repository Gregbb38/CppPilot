using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
    }
}
