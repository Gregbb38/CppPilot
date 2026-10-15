using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
    {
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

                var target = buildService.CaptureTarget();
                await buildService.BuildAsync(target, CurrentOperationToken);

                await AnalyzeBuildOutputAsync(dte, view,
                    (_, cancellationToken) => buildService.BuildAsync(target, cancellationToken), "Solution");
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

                var target = buildService.CaptureTarget(projectUniqueName);

                var view = await ShowToolWindowAsync("CppPilot Build Check");
                ClearFixState();
                view.ShowBuildingProject(projectName);

                await buildService.BuildAsync(target, CurrentOperationToken);

                await AnalyzeBuildOutputAsync(
                    dte,
                    view,
                    (_, cancellationToken) => buildService.BuildAsync(target, cancellationToken),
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
                // Show the page first; the reads below yield to Visual Studio between batches.
                var view = await ShowToolWindowAsync("CppPilot Build Check");
                view.ShowReadingErrors();
                var phase = Stopwatch.StartNew();
                var buildOutput = TryReadBuildOutput(currentDte);
                LogFixPhase("picker: read Build output (" + buildOutput.Length + " characters)", phase.Elapsed);
                phase.Restart();
                var choices = await CreateErrorFixChoicesAsync(
                    currentDte,
                    workingDirectory,
                    buildOutput);
                LogFixPhase("picker: read " + choices.Count + " errors", phase.Elapsed);
                phase.Restart();
                await PrepareErrorListFixAllAsync(currentDte, choices, workingDirectory);
                LogFixPhase("picker: resolve rebuild scope", phase.Elapsed);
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
                    rebuildAfterFix = CreateProjectRebuildAction(projectUniqueName);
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

        private async Task<bool> RefreshChangedFixContextAsync(
            DTE2 dte,
            CppPilotToolWindowControl view,
            string workingDirectory)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var buildOutput = TryReadBuildOutput(dte);
            var currentChoices = await CreateErrorFixChoicesAsync(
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

            await PrepareErrorListFixAllAsync(dte, currentChoices, workingDirectory);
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

            var explanation = await agentCli.ExplainAsync(
                diagnostics,
                latestWorkingDirectory,
                progress,
                CurrentOperationToken);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var choices = await CreateErrorFixChoicesAsync(
                dte,
                latestWorkingDirectory!,
                buildOutput);
            CaptureErrorFixContext(dte, choices);
            if (rebuildAfterFix == null)
            {
                var configurationName = dte.Solution.SolutionBuild
                    .ActiveConfiguration?.Name ?? string.Empty;
                (rebuildAfterFix, latestRebuildScope) = await TryCreateProjectRebuildActionAsync(
                    dte,
                    choices,
                    configurationName);
            }
            view.ShowErrorFixChoices(
                choices,
                explanation,
                context: null,
                rebuildScope: latestRebuildScope);
        }

        private string TryReadBuildOutput(DTE2 dte)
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

        // COM reads stay on the UI thread in yielding batches; parsing and normalization run in the
        // background, so a large Error List or Build output no longer freezes Visual Studio.
        // Returns on the UI thread.
        private async Task<IReadOnlyList<VisualStudioDiagnosticChoice>> CreateErrorFixChoicesAsync(
            DTE2 dte,
            string workingDirectory,
            string buildOutput)
        {
            var cancellationToken = CurrentOperationToken;
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var entries = await diagnosticsService.ReadErrorEntriesAsync(YieldToUserInputAsync, cancellationToken);

            await TaskScheduler.Default;
            var choices = VisualStudioDiagnosticsService.CreateErrorChoices(entries, workingDirectory);
            var candidates = VisualStudioErrorListSelection.ParseEnrichmentCandidates(buildOutput);
            if (choices.Count == 0)
            {
                var parsed = BuildDiagnostics.ParseErrors(buildOutput);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                var resolved = new List<VisualStudioDiagnosticChoice>();
                foreach (var diagnostic in parsed)
                {
                    var project = TryGetProjectForDiagnostic(dte, diagnostic, string.Empty);
                    resolved.Add(new VisualStudioDiagnosticChoice(diagnostic, project?.Name ?? string.Empty));
                    await YieldToUserInputAsync();
                }
                choices = resolved;
                await TaskScheduler.Default;
            }

            var result = DeduplicateAndClassifyErrors(choices.Select(choice => new VisualStudioDiagnosticChoice(
                    VisualStudioErrorListSelection.EnrichFromBuildOutput(
                        choice.Diagnostic,
                        candidates),
                    choice.ProjectName))
                .ToArray());
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            return result;
        }

        // Lets Visual Studio handle input between batches of COM calls that must stay on the UI thread.
        private static async Task YieldToUserInputAsync()
        {
            await ThreadHelper.JoinableTaskFactory
                .WithPriority(VsTaskRunContext.UIThreadBackgroundPriority)
                .SwitchToMainThreadAsync(alwaysYield: true);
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
                    var isFirstInScope = rootScopes.Add(scope);
                    // LNK1120 only counts the unresolved externals reported by LNK2019 or LNK2001.
                    return new VisualStudioDiagnosticChoice(
                        choice.Diagnostic,
                        choice.ProjectName,
                        isFirstInScope && !IsUnresolvedExternalsCount(choice.Diagnostic));
                })
                // Stable sort: the count follows the symbols it summarizes.
                .OrderBy(choice => IsUnresolvedExternalsCount(choice.Diagnostic))
                .ToArray();
        }

        private static bool IsUnresolvedExternalsCount(BuildDiagnostic diagnostic)
        {
            return string.Equals(diagnostic.Code, "LNK1120", StringComparison.OrdinalIgnoreCase);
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

        // Incremental C++ builds recompile only changed files, so a warning missing from the new
        // output is resolved only when its file changed; warnings in untouched files keep their state.
        internal static IReadOnlyList<VisualStudioDiagnosticChoice> ApplyWarningVerificationStates(
            IReadOnlyList<VisualStudioDiagnosticChoice> previousChoices,
            IReadOnlyList<VisualStudioDiagnosticChoice> currentChoices,
            IReadOnlyList<VisualStudioDiagnosticChoice> attemptedChoices,
            ISet<string> changedFiles)
        {
            var remaining = new List<VisualStudioDiagnosticChoice>(currentChoices);
            var result = new List<VisualStudioDiagnosticChoice>();
            foreach (var previous in previousChoices)
            {
                var wasAttempted = attemptedChoices.Any(candidate =>
                    IsSameDiagnosticOccurrence(previous.Diagnostic, candidate.Diagnostic));
                var matchIndex = remaining.FindIndex(candidate =>
                    IsSameDiagnosticOccurrence(previous.Diagnostic, candidate.Diagnostic));
                if (matchIndex < 0 && wasAttempted)
                {
                    // An edit above the warning moves it; the same warning on another line is not a fix.
                    matchIndex = remaining.FindIndex(candidate =>
                        IsSameWarningIgnoringPosition(previous.Diagnostic, candidate.Diagnostic));
                }

                if (matchIndex >= 0)
                {
                    var current = remaining[matchIndex];
                    remaining.RemoveAt(matchIndex);
                    result.Add(new VisualStudioDiagnosticChoice(
                        current.Diagnostic,
                        previous.ProjectName,
                        previous.IsLikelyRootCause,
                        wasAttempted ? DiagnosticFixState.StillPresent : previous.FixState,
                        isWarning: true));
                }
                else if (changedFiles.Contains(previous.Diagnostic.FilePath))
                {
                    result.Add(previous.WithState(DiagnosticFixState.Resolved));
                }
                else
                {
                    result.Add(previous.WithState(wasAttempted
                        ? DiagnosticFixState.NotVerified
                        : previous.FixState));
                }
            }

            result.AddRange(remaining
                .Where(current => changedFiles.Contains(current.Diagnostic.FilePath))
                .Select(current => current.WithState(DiagnosticFixState.New)));
            return result;
        }

        private static bool IsSameWarningIgnoringPosition(BuildDiagnostic expected, BuildDiagnostic candidate)
        {
            return string.Equals(expected.Code, candidate.Code, StringComparison.OrdinalIgnoreCase)
                && string.Equals(expected.FilePath, candidate.FilePath, StringComparison.OrdinalIgnoreCase)
                && string.Equals(expected.Message.Trim(), candidate.Message.Trim(), StringComparison.OrdinalIgnoreCase);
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

        private async Task PrepareErrorListFixAllAsync(
            DTE2 dte,
            IReadOnlyList<VisualStudioDiagnosticChoice> choices,
            string workingDirectory)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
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

            (rebuildAfterFix, latestRebuildScope) = await TryCreateProjectRebuildActionAsync(
                dte,
                choices,
                configurationName);
        }

        private async Task<(Func<DTE2, CancellationToken, Task>? Action, string Scope)>
            TryCreateProjectRebuildActionAsync(
                DTE2 dte,
                IReadOnlyList<VisualStudioDiagnosticChoice> choices,
                string configurationName)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var scopeLabel = string.Empty;
            if (string.IsNullOrWhiteSpace(configurationName))
            {
                return (null, scopeLabel);
            }

            var projects = new List<Project>();
            var projectNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // FindProjectItem walks the whole solution; look each source file up only once.
            var resolvedScopes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var choice in choices)
            {
                if (!resolvedScopes.Add(choice.Diagnostic.FilePath + "|" + choice.ProjectName))
                {
                    continue;
                }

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

                await YieldToUserInputAsync();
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
                VisualStudioBuildTarget[] targets;
                try
                {
                    targets = projectBuilds.Select(project => buildService.CaptureTarget(project.Value)).ToArray();
                }
                catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
                {
                    // Fall back to the solution rebuild, as when no project can be resolved.
                    return (null, string.Empty);
                }
                return (async (_, cancellationToken) =>
                {
                    foreach (var target in targets)
                    {
                        await buildService.BuildAsync(target, cancellationToken);
                    }
                }, scopeLabel);
            }

            return (null, string.Empty);
        }
    }
}
