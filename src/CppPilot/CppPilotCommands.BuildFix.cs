using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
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
            var explanation = await agentCli.ExplainWarningsAsync(
                warnings,
                latestWarningWorkingDirectory,
                progress,
                CurrentOperationToken);

            var choices = await CreateWarningChoicesAsync(
                dte,
                buildOutput,
                Array.Empty<VisualStudioDiagnosticChoice>());
            var configurationName = dte.Solution.SolutionBuild.ActiveConfiguration?.Name ?? string.Empty;
            (warningRebuildAction, latestWarningRebuildScope) = await TryCreateProjectRebuildActionAsync(
                dte,
                choices,
                configurationName);
            latestWarningChoices = choices;
            view.ShowWarningFixChoices(choices, explanation, latestWarningRebuildScope);
            return true;
        }

        // Warning cards come from the Build output: unlike errors, Visual Studio keeps no stable
        // list of them. Returns on the UI thread.
        private async Task<IReadOnlyList<VisualStudioDiagnosticChoice>> CreateWarningChoicesAsync(
            DTE2 dte,
            string buildOutput,
            IReadOnlyList<VisualStudioDiagnosticChoice> known)
        {
            var cancellationToken = CurrentOperationToken;
            await TaskScheduler.Default;
            var warnings = BuildDiagnostics.ParseNavigableWarnings(buildOutput)
                .GroupBy(warning => warning.Code + "|" + warning.FilePath + "|" + warning.Line
                    + "|" + warning.Column + "|" + warning.Message.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToArray();
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var projects = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var choice in known)
            {
                projects[choice.Diagnostic.FilePath] = choice.ProjectName;
            }

            var choices = new List<VisualStudioDiagnosticChoice>();
            foreach (var warning in warnings)
            {
                if (!projects.TryGetValue(warning.FilePath, out var projectName))
                {
                    projectName = TryGetProjectForDiagnostic(dte, warning, string.Empty)?.Name ?? string.Empty;
                    projects[warning.FilePath] = projectName;
                    await YieldToUserInputAsync();
                }

                choices.Add(new VisualStudioDiagnosticChoice(warning, projectName, isWarning: true));
            }

            return choices;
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
                var contextChanged = await RefreshChangedFixContextAsync(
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
                CppPilotLocalizer.Format("Fixing {0} with the selected AI CLI...", selectedDiagnostic.Code),
                "CppPilot is applying a scoped correction to the selected diagnostic.",
                latestRebuildScope);
            var progress = CreateOperationProgress(view);
            var snapshotStopwatch = Stopwatch.StartNew();
            var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory);
            snapshotStopwatch.Stop();
            LogFixPhase("capture Git state", snapshotStopwatch.Elapsed);
            var aiStopwatch = Stopwatch.StartNew();
            var fixSummary = await agentCli.FixVisualStudioDiagnosticAsync(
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
                        + CppPilotLocalizer.Text("CppPilot could not identify a build scope. Rebuild manually to verify the change."),
                    context: null,
                    rebuildScope: null);
                await RememberAgentChangesAsync(snapshot, view);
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
            await RunVerificationBuildAsync(rebuildAction, dte, view);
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
                + CppPilotLocalizer.Text(selectedRemains
                    ? "The selected error is still present."
                    : "The selected error was resolved.")
                + " " + DescribeRemainingErrors(verification.Choices.Count);
            view.ShowErrorFixChoices(
                displayedChoices,
                summary,
                context: null,
                rebuildScope: latestRebuildScope,
                canRebuildAgain: verification.Choices.Count > 0);
            var changesStopwatch = Stopwatch.StartNew();
            await RememberAgentChangesAsync(snapshot, view);
            changesStopwatch.Stop();
            LogFixPhase("compare Git state", changesStopwatch.Elapsed);
        }

        // Refreshes the build duration and latest Build output line every second while waiting.
        private async Task RunVerificationBuildAsync(
            Func<DTE2, CancellationToken, Task> rebuildAction,
            DTE2 dte,
            CppPilotToolWindowControl view)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var stopwatch = Stopwatch.StartNew();
            var build = rebuildAction(dte, CurrentOperationToken);
            try
            {
                while (!build.IsCompleted)
                {
                    view.ShowBuildProgress(stopwatch.Elapsed, buildService.ReadLatestOutputLine());
                    // No cancellation token: the build task itself completes when the operation is cancelled.
                    await Task.WhenAny(build, Task.Delay(1000));
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                }

                await build;
            }
            finally
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                view.HideBuildProgress();
            }
        }

        private static string DescribeRemainingErrors(int count)
        {
            return count == 0
                ? CppPilotLocalizer.Text("No build errors remain.")
                : CppPilotLocalizer.Format(count == 1 ? "{0} build error remains." : "{0} build errors remain.", count);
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
                    CppPilotLocalizer.Format("Fix all: pass {0} of {1}", pass, maximumPasses),
                    CppPilotLocalizer.Format(attemptedChoices.Count == 1
                        ? "CppPilot is correcting a batch of {0} independent error."
                        : "CppPilot is correcting a batch of {0} independent errors.", attemptedChoices.Count),
                    latestRebuildScope);
                var progress = CreateOperationProgress(view);
                var fixSummary = await agentCli.FixAsync(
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
                            + CppPilotLocalizer.Text("CppPilot could not identify a build scope. Rebuild manually to verify the changes."),
                        context: null,
                        rebuildScope: null);
                    await RememberAgentChangesAsync(snapshot, view);
                    return;
                }

                view.ShowErrorFixProgress(
                    SetAttemptedState(
                        currentChoices,
                        attemptedChoices,
                        DiagnosticFixState.Verifying),
                    CppPilotLocalizer.Format("Verifying pass {0} of {1}...", pass, maximumPasses),
                    CppPilotLocalizer.Format("CppPilot is rebuilding {0}.",
                        CppPilotToolWindowControl.LocalizeContext(latestRebuildScope)),
                    latestRebuildScope);
                var previousSignature = CreateDiagnosticSignature(currentChoices);
                await RunVerificationBuildAsync(rebuildAction, dte, view);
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
                    summaries.Add(CppPilotLocalizer.Text("CppPilot stopped because the rebuild did not change the diagnostics."));
                    break;
                }

                currentChoices = nextChoices;
            }

            var remainingCount = currentChoices.Length;
            var resultSummary = string.Join(
                    Environment.NewLine + Environment.NewLine,
                    summaries)
                + Environment.NewLine + Environment.NewLine
                + DescribeRemainingErrors(remainingCount);
            view.ShowErrorFixChoices(
                displayedChoices,
                resultSummary,
                context: null,
                rebuildScope: latestRebuildScope,
                canRebuildAgain: remainingCount > 0);
            await RememberAgentChangesAsync(snapshot, view);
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
            var choices = await CreateErrorFixChoicesAsync(dte, workingDirectory, buildOutput);
            return (buildOutput, choices);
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
            await RunVerificationBuildAsync(rebuildAction, dte, view);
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
                    ? CppPilotLocalizer.Text("The verification rebuild completed successfully. No build errors remain.")
                    : CppPilotLocalizer.Format(verification.Choices.Count == 1
                        ? "The rebuild completed and {0} build error remains."
                        : "The rebuild completed and {0} build errors remain.", verification.Choices.Count),
                context: null,
                rebuildScope: rebuildScope,
                canRebuildAgain: verification.Choices.Count > 0);
        }

        private async Task WaitForErrorListToStabilizeAsync(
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
                var entries = await diagnosticsService.ReadErrorEntriesAsync(
                    YieldToUserInputAsync,
                    cancellationToken);
                await TaskScheduler.Default;
                var signature = string.Join(
                    "\n",
                    VisualStudioDiagnosticsService.CreateErrorChoices(entries, workingDirectory)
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

        private Task FixWarningChoiceAsync(VisualStudioDiagnosticChoice choice)
        {
            return RunWarningFixAsync(async (dte, view, workingDirectory) =>
            {
                var attempted = latestWarningChoices
                    .Where(candidate => IsSameDiagnosticOccurrence(candidate.Diagnostic, choice.Diagnostic))
                    .Take(1)
                    .DefaultIfEmpty(choice)
                    .ToArray();
                var pass = await FixWarningBatchAsync(
                    dte,
                    view,
                    workingDirectory,
                    attempted,
                    CppPilotLocalizer.Format("Fixing {0} with the selected AI CLI...", choice.Diagnostic.Code));
                var selectedResolved = pass.Choices.Any(candidate =>
                    IsSameDiagnosticOccurrence(candidate.Diagnostic, choice.Diagnostic)
                    && candidate.FixState == DiagnosticFixState.Resolved);
                return pass.Summary + Environment.NewLine + Environment.NewLine
                    + CppPilotLocalizer.Text(!pass.Verified
                        ? "CppPilot could not verify the change. Rebuild the project and check the warnings again."
                        : selectedResolved
                            ? "The selected warning was resolved."
                            : "The selected warning was not resolved.");
            });
        }

        private Task FixAllWarningsAsync()
        {
            const int maximumPasses = 8;
            const int maximumBatchSize = 8;
            return RunWarningFixAsync(async (dte, view, workingDirectory) =>
            {
                var attemptedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var summaries = new List<string>();
                for (var pass = 1; pass <= maximumPasses; pass++)
                {
                    // Each warning gets one attempt; Fix on its card retries a remaining one.
                    var batch = latestWarningChoices
                        .Where(candidate => candidate.CanFix
                            && !attemptedKeys.Contains(CreateDiagnosticSignature(new[] { candidate })))
                        .Take(maximumBatchSize)
                        .ToArray();
                    if (batch.Length == 0)
                    {
                        break;
                    }

                    foreach (var attempted in batch)
                    {
                        attemptedKeys.Add(CreateDiagnosticSignature(new[] { attempted }));
                    }

                    var result = await FixWarningBatchAsync(
                        dte,
                        view,
                        workingDirectory,
                        batch,
                        CppPilotLocalizer.Format("Fix all warnings: pass {0} of {1}", pass, maximumPasses));
                    summaries.Add(CppPilotLocalizer.Format("Pass {0}: {1}", pass, result.Summary));
                    if (!result.Verified)
                    {
                        break;
                    }
                }

                var remaining = latestWarningChoices.Count(candidate => candidate.FixState != DiagnosticFixState.Resolved);
                return string.Join(Environment.NewLine + Environment.NewLine, summaries)
                    + Environment.NewLine + Environment.NewLine
                    + (remaining == 0
                        ? CppPilotLocalizer.Text("No build warnings remain.")
                        : CppPilotLocalizer.Format(remaining == 1
                            ? "{0} build warning remains."
                            : "{0} build warnings remain.", remaining));
            });
        }

        // Shared by the warning fix commands: the fix returns the summary shown above the cards.
        private async Task RunWarningFixAsync(
            Func<DTE2, CppPilotToolWindowControl, string, Task<string>> fixAsync)
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var workingDirectory = latestWarningWorkingDirectory;
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (string.IsNullOrEmpty(workingDirectory) || dte == null)
                {
                    return;
                }

                var view = await ShowToolWindowAsync("CppPilot Build Check");
                var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory!);
                var summary = await fixAsync(dte, view, workingDirectory!);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                view.ShowWarningFixChoices(latestWarningChoices, summary, latestWarningRebuildScope);
                await RememberAgentChangesAsync(snapshot, view);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        // Fixes the attempted warnings in one AI request, rebuilds the warning scope and updates
        // latestWarningChoices. Verified is false when no build scope could be rebuilt.
        private async Task<(IReadOnlyList<VisualStudioDiagnosticChoice> Choices, string Summary, bool Verified)>
            FixWarningBatchAsync(
                DTE2 dte,
                CppPilotToolWindowControl view,
                string workingDirectory,
                IReadOnlyList<VisualStudioDiagnosticChoice> attempted,
                string localizedTitle)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var previous = latestWarningChoices;
            view.ShowWarningFixProgress(
                SetAttemptedState(previous, attempted, DiagnosticFixState.Fixing),
                localizedTitle,
                CppPilotLocalizer.Text("CppPilot is applying a behavior-preserving correction."),
                latestWarningRebuildScope);
            var files = previous.Concat(attempted)
                .Select(candidate => candidate.Diagnostic.FilePath)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var before = files.ToDictionary(file => file, TryGetLastWriteTimeUtcTicks, StringComparer.OrdinalIgnoreCase);
            var progress = CreateOperationProgress(view);
            var summary = await agentCli.FixWarningsAsync(
                attempted.Select(candidate => candidate.Diagnostic).ToArray(),
                workingDirectory,
                progress,
                CurrentOperationToken);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var changed = new HashSet<string>(
                files.Where(file => TryGetLastWriteTimeUtcTicks(file) != before[file]),
                StringComparer.OrdinalIgnoreCase);
            var rebuildAction = warningRebuildAction;
            if (rebuildAction == null)
            {
                latestWarningChoices = SetAttemptedState(previous, attempted, DiagnosticFixState.NotVerified);
                return (latestWarningChoices, summary, false);
            }

            view.ShowWarningFixProgress(
                SetAttemptedState(previous, attempted, DiagnosticFixState.Verifying),
                CppPilotLocalizer.Text("Building to verify the fix..."),
                summary,
                latestWarningRebuildScope);
            await RunVerificationBuildAsync(rebuildAction, dte, view);
            var buildOutput = await ReadBuildOutputWhenReadyAsync(dte, CurrentOperationToken);
            var current = await CreateWarningChoicesAsync(dte, buildOutput, previous);
            latestWarningChoices = ApplyWarningVerificationStates(previous, current, attempted, changed);
            return (latestWarningChoices, summary, true);
        }

    }
}
