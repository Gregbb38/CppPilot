using System;
using System.Collections.Generic;
using System.IO;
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
    }
}
