using System;
using System.Collections.Generic;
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
    // The editor's light bulb: "Fix with CppPilot" on a line with an error of the latest build.
    internal sealed partial class CppPilotCommands
    {
        private static CppPilotCommands? current;
        private BuildEvents? editorBuildEvents;
        private IReadOnlyList<BuildDiagnostic>? editorBuildErrors;
        private int editorBuildErrorsGeneration = 1;
        private bool editorBuildRunning;

        // Null until the package has initialized; the light bulb offers nothing before.
        internal static CppPilotCommands? Current => current;

        // Raised on the UI thread when a build begins or ends, so open editors ask again.
        internal static event EventHandler? EditorBuildErrorsChanged;

        internal int EditorBuildErrorsGeneration
        {
            get
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                return editorBuildErrorsGeneration;
            }
        }

        private void RegisterEditorErrorFixes()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            editorBuildEvents = dte.Events.BuildEvents;
            editorBuildEvents.OnBuildBegin += (_, __) =>
            {
                editorBuildRunning = true;
                InvalidateEditorBuildErrors();
            };
            editorBuildEvents.OnBuildDone += (_, __) =>
            {
                editorBuildRunning = false;
                InvalidateEditorBuildErrors();
            };
            current = this;
        }

        private void InvalidateEditorBuildErrors()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            editorBuildErrorsGeneration++;
            editorBuildErrors = null;
            try
            {
                EditorBuildErrorsChanged?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not refresh the editor's light bulbs.", exception);
            }
        }

        // The Build output is read once per build; returns on the UI thread.
        internal async Task<(int Generation, IReadOnlyList<BuildDiagnostic> Errors)> ReadEditorBuildErrorsAsync(
            CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var generation = editorBuildErrorsGeneration;
            if (editorBuildRunning || !HasOpenSolution(dte))
            {
                return (generation, Array.Empty<BuildDiagnostic>());
            }

            if (editorBuildErrors != null)
            {
                return (generation, editorBuildErrors);
            }

            var buildOutput = TryReadBuildOutput(dte);
            var workingDirectory = GetWorkingDirectory(dte);
            await TaskScheduler.Default;
            var errors = EditorErrorFixes.ReadBuildErrors(buildOutput, workingDirectory);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (generation == editorBuildErrorsGeneration)
            {
                editorBuildErrors = errors;
            }

            return (generation, errors);
        }

        internal bool CanFixFromEditor
        {
            get
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                return activeOperationCancellation == null && !editorBuildRunning && HasOpenSolution(dte);
            }
        }

        internal void FixFromEditor(BuildDiagnostic error)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            userCommandInvoked = true;
            _ = package.JoinableTaskFactory.RunAsync(() => RunOperationAsync(
                () => FixFromEditorAsync(error),
                operationName: nameof(FixFromEditorAsync)));
        }

        // Shows the errors of the build as the Error List command does, then fixes the chosen one
        // and rebuilds its project to verify it.
        private async Task FixFromEditorAsync(BuildDiagnostic error)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var currentDte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
            if (currentDte == null)
            {
                throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
            }

            var workingDirectory = GetWorkingDirectory(currentDte);
            var view = await ShowToolWindowAsync("CppPilot Build Check");
            view.ShowReadingErrors();
            var choices = await CreateErrorFixChoicesAsync(
                currentDte,
                workingDirectory,
                TryReadBuildOutput(currentDte));
            await PrepareErrorListFixAllAsync(currentDte, choices, workingDirectory);
            var choice = choices.FirstOrDefault(candidate =>
                    IsSameDiagnosticOccurrence(error, candidate.Diagnostic))
                ?? new VisualStudioDiagnosticChoice(error, string.Empty);
            await FixSelectedDiagnosticAsync(choice);
        }
    }
}
