using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.Language.Intellisense;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    // Adds "Fix with CppPilot" to the light bulb (Ctrl+.) of C and C++ lines that have an error or
    // a warning of the latest build. The fix itself runs in the CppPilot tool window, like the
    // Fix buttons of the error and warning cards.
    [Export(typeof(ISuggestedActionsSourceProvider))]
    [Name("CppPilot build error fixes")]
    [ContentType("C/C++")]
    internal sealed class CppPilotSuggestedActionsSourceProvider : ISuggestedActionsSourceProvider
    {
        [Import]
        internal ITextDocumentFactoryService DocumentFactory { get; set; } = null!;

        public ISuggestedActionsSource? CreateSuggestedActionsSource(ITextView textView, ITextBuffer textBuffer)
        {
            return textView == null || textBuffer == null || textBuffer != textView.TextBuffer
                ? null
                : new CppPilotSuggestedActionsSource(textBuffer, DocumentFactory);
        }
    }

    internal sealed class CppPilotSuggestedActionsSource : ISuggestedActionsSource
    {
        private readonly ITextBuffer buffer;
        private readonly ITextDocumentFactoryService documentFactory;
        private int trackedGeneration = -1;
        private IReadOnlyList<KeyValuePair<ITrackingSpan, BuildDiagnostic>> tracked =
            Array.Empty<KeyValuePair<ITrackingSpan, BuildDiagnostic>>();
        private bool disposed;

        internal CppPilotSuggestedActionsSource(ITextBuffer buffer, ITextDocumentFactoryService documentFactory)
        {
            this.buffer = buffer;
            this.documentFactory = documentFactory;
            CppPilotCommands.EditorBuildErrorsChanged += OnEditorBuildErrorsChanged;
        }

        public event EventHandler<EventArgs>? SuggestedActionsChanged;

        public async Task<bool> HasSuggestedActionsAsync(
            ISuggestedActionCategorySet requestedActionCategories,
            SnapshotSpan range,
            CancellationToken cancellationToken)
        {
            var commands = CppPilotCommands.Current;
            if (disposed || commands == null || !WantsCodeFixes(requestedActionCategories))
            {
                return false;
            }

            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                var (generation, errors) = await commands.ReadEditorBuildErrorsAsync(cancellationToken);
                if (disposed)
                {
                    return false;
                }

                if (generation != trackedGeneration)
                {
                    Track(generation, errors, range.Snapshot);
                }

                return commands.CanFixFromEditor && FindErrors(range).Any();
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not read the build errors for the light bulb.", exception);
                return false;
            }
        }

        public IEnumerable<SuggestedActionSet> GetSuggestedActions(
            ISuggestedActionCategorySet requestedActionCategories,
            SnapshotSpan range,
            CancellationToken cancellationToken)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var commands = CppPilotCommands.Current;
            if (disposed
                || commands == null
                || !WantsCodeFixes(requestedActionCategories)
                || !commands.CanFixFromEditor)
            {
                return Enumerable.Empty<SuggestedActionSet>();
            }

            if (trackedGeneration != commands.EditorBuildErrorsGeneration)
            {
                // Ctrl+. can ask for the actions before HasSuggestedActionsAsync has seen the
                // latest build; the Build output is then read here, once for that build.
                try
                {
                    var (generation, errors) = ThreadHelper.JoinableTaskFactory.Run(
                        () => commands.ReadEditorBuildErrorsAsync(cancellationToken));
                    Track(generation, errors, range.Snapshot);
                }
                catch (OperationCanceledException)
                {
                    return Enumerable.Empty<SuggestedActionSet>();
                }
                catch (Exception exception)
                {
                    CppPilotLog.Error("CppPilot could not read the build errors for the light bulb.", exception);
                    return Enumerable.Empty<SuggestedActionSet>();
                }
            }

            var found = FindErrors(range).Take(EditorErrorFixes.MaximumActionsPerLine).ToArray();
            if (found.Length == 0)
            {
                return Enumerable.Empty<SuggestedActionSet>();
            }

            var actions = found
                .Select(item => (ISuggestedAction)new CppPilotFixErrorAction(item.Value))
                .ToArray();
            return new[]
            {
                new SuggestedActionSet(
                    PredefinedSuggestedActionCategoryNames.CodeFix,
                    actions,
                    title: null,
                    priority: SuggestedActionSetPriority.Low,
                    applicableToSpan: found[0].Key.GetSpan(range.Snapshot).Span)
            };
        }

        public bool TryGetTelemetryId(out Guid telemetryId)
        {
            telemetryId = Guid.Empty;
            return false;
        }

        public void Dispose()
        {
            disposed = true;
            CppPilotCommands.EditorBuildErrorsChanged -= OnEditorBuildErrorsChanged;
        }

        private void OnEditorBuildErrorsChanged(object sender, EventArgs e)
        {
            SuggestedActionsChanged?.Invoke(this, EventArgs.Empty);
        }

        private static bool WantsCodeFixes(ISuggestedActionCategorySet categories)
        {
            return categories == null
                || categories.Contains(PredefinedSuggestedActionCategoryNames.CodeFix)
                || categories.Contains(PredefinedSuggestedActionCategoryNames.Any);
        }

        // The lines are tracked from the first request after a build, so the light bulb follows the
        // error when lines are added or removed above it.
        private void Track(int generation, IReadOnlyList<BuildDiagnostic> errors, ITextSnapshot snapshot)
        {
            var items = new List<KeyValuePair<ITrackingSpan, BuildDiagnostic>>();
            if (documentFactory.TryGetTextDocument(buffer, out var document))
            {
                foreach (var error in EditorErrorFixes.ForFile(errors, document.FilePath))
                {
                    if (error.Line > snapshot.LineCount)
                    {
                        continue;
                    }

                    var line = snapshot.GetLineFromLineNumber(error.Line - 1);
                    items.Add(new KeyValuePair<ITrackingSpan, BuildDiagnostic>(
                        snapshot.CreateTrackingSpan(line.Extent, SpanTrackingMode.EdgeInclusive),
                        error));
                }
            }

            tracked = items;
            trackedGeneration = generation;
        }

        private IEnumerable<KeyValuePair<ITrackingSpan, BuildDiagnostic>> FindErrors(SnapshotSpan range)
        {
            var snapshot = range.Snapshot;
            var firstLine = snapshot.GetLineNumberFromPosition(range.Start);
            var lastLine = snapshot.GetLineNumberFromPosition(range.End);
            foreach (var item in tracked)
            {
                var span = item.Key.GetSpan(snapshot);
                var line = snapshot.GetLineNumberFromPosition(span.Start);
                if (line >= firstLine && line <= lastLine)
                {
                    yield return item;
                }
            }
        }
    }

    internal sealed class CppPilotFixErrorAction : ISuggestedAction
    {
        private readonly BuildDiagnostic error;

        internal CppPilotFixErrorAction(BuildDiagnostic error)
        {
            this.error = error;
            DisplayText = EditorErrorFixes.CreateActionText(error);
        }

        public string DisplayText { get; }
        public bool HasActionSets => false;
        public bool HasPreview => false;
        public ImageMoniker IconMoniker => default;
        public string? IconAutomationText => null;
        public string? InputGestureText => null;

        public Task<IEnumerable<SuggestedActionSet>?> GetActionSetsAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult<IEnumerable<SuggestedActionSet>?>(null);
        }

        public Task<object?> GetPreviewAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult<object?>(null);
        }

        public void Invoke(CancellationToken cancellationToken)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            CppPilotCommands.Current?.FixFromEditor(error);
        }

        public bool TryGetTelemetryId(out Guid telemetryId)
        {
            telemetryId = Guid.Empty;
            return false;
        }

        public void Dispose()
        {
        }
    }
}
