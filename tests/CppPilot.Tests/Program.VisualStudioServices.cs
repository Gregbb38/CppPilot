using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private sealed class FakeDiagnosticsBackend : IVisualStudioDiagnosticsBackend
        {
            internal readonly List<VisualStudioDiagnosticEntry> Entries = new List<VisualStudioDiagnosticEntry>();
            internal int Reads;
            internal Exception? Failure;
            public int GetCount() { if (Failure != null) throw Failure; return Entries.Count; }
            public VisualStudioDiagnosticEntry? ReadEntry(int index, vsBuildErrorLevel? severity)
            {
                Reads++;
                var entry = Entries[index - 1];
                return severity == null || entry.Severity == severity ? entry : null;
            }
        }
        private static VisualStudioDiagnosticEntry ServiceDiagnostic(int line, vsBuildErrorLevel severity = vsBuildErrorLevel.vsBuildErrorLevelHigh)
            => new VisualStudioDiagnosticEntry { FilePath = "src\\Widget.cpp", Line = line, Column = 2,
                ProjectName = "Library", Description = "error C2065: missing identifier", Severity = severity };

        private static void SharedDiagnosticsKeepsCorrectionErrorsBeyondMcpLimit()
        {
            var backend = new FakeDiagnosticsBackend();
            backend.Entries.AddRange(Enumerable.Range(1, 230).Select(line => ServiceDiagnostic(line)));
            var service = new VisualStudioDiagnosticsService(backend);
            var display = service.ReadSnapshot(200);
            Assert(display.Entries.Count == 200 && display.TotalCount == 230 && display.Truncated,
                "MCP diagnostics did not retain their display limit and total count.");
            Assert(backend.Reads == 200, "The limited MCP snapshot read entries it will not display.");
            var errors = service.ReadErrors("C:\\work");
            Assert(errors.Count == 230 && errors.Last().Diagnostic.Line == 230,
                "The MCP limit silently removed errors from the correction workflow.");
            AssertEqual("C:\\work\\src\\Widget.cpp", errors[0].Diagnostic.FilePath,
                "The shared diagnostics service lost workspace path normalization.");
        }

        private static void SharedDiagnosticsFiltersSeverityAndDeduplicatesOccurrences()
        {
            var backend = new FakeDiagnosticsBackend();
            backend.Entries.Add(ServiceDiagnostic(42));
            backend.Entries.Add(ServiceDiagnostic(42));
            var otherProject = ServiceDiagnostic(42);
            otherProject.ProjectName = "Other";
            backend.Entries.Add(otherProject);
            backend.Entries.Add(ServiceDiagnostic(43));
            backend.Entries.Add(ServiceDiagnostic(44, vsBuildErrorLevel.vsBuildErrorLevelMedium));
            backend.Entries.Add(ServiceDiagnostic(45, vsBuildErrorLevel.vsBuildErrorLevelLow));
            var service = new VisualStudioDiagnosticsService(backend);
            Assert(service.ReadSnapshot(200).Entries.Count == 6, "MCP dropped warnings, messages, or duplicate rows.");
            var errors = service.ReadErrors("C:\\work");
            Assert(errors.Count == 3 && errors.All(error => error.Diagnostic.Line < 44),
                "Correction included warnings/messages or failed to deduplicate errors.");
            Assert(errors.Count(error => error.Diagnostic.Line == 42) == 2,
                "The shared service merged diagnostics belonging to different projects.");
        }

        private static void SharedDiagnosticsRetainsNormalizationAndHandlesUnavailableErrorList()
        {
            var backend = new FakeDiagnosticsBackend();
            var invalidPosition = ServiceDiagnostic(-5);
            invalidPosition.Column = -1;
            invalidPosition.Description += new string('x', 5000);
            backend.Entries.Add(invalidPosition);
            var service = new VisualStudioDiagnosticsService(backend);
            var normalized = service.ReadErrors("C:\\work").Single().Diagnostic;
            Assert(normalized.Line == 1 && normalized.Column == 1 && normalized.Message.Length <= 4000,
                "Extracting diagnostics removed position normalization or message bounds.");
            Assert(service.ReadSnapshot(0).Truncated && backend.Reads == 1,
                "A zero-entry snapshot unexpectedly read diagnostics.");
            foreach (var error in new Exception[] { new COMException(), new IOException(), new ArgumentException() })
            {
                backend.Failure = error;
                Assert(service.ReadErrors("C:\\work").Count == 0, "Unavailable Error List handling changed in correction.");
                var surfaced = false;
                try { service.ReadSnapshot(200); } catch (Exception actual) { surfaced = ReferenceEquals(actual, error); }
                Assert(surfaced, "MCP reported an unavailable Error List as a clean snapshot.");
            }
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console regression runner without UI synchronization context.")]
        private static void SharedDiagnosticsReadsErrorsInBatchesThatYieldToVisualStudio()
        {
            var backend = new FakeDiagnosticsBackend();
            backend.Entries.AddRange(Enumerable.Range(1, 120).Select(line => ServiceDiagnostic(line,
                line % 3 == 0 ? vsBuildErrorLevel.vsBuildErrorLevelMedium : vsBuildErrorLevel.vsBuildErrorLevelHigh)));
            var service = new VisualStudioDiagnosticsService(backend);
            var yields = 0;
            var entries = service.ReadErrorEntriesAsync(() => { yields++; return Task.CompletedTask; },
                CancellationToken.None, batchSize: 50).GetAwaiter().GetResult();
            Assert(yields == 2, "A long Error List was read without yielding to Visual Studio between batches.");
            AssertEqual("80", entries.Count.ToString(), "Batched reading lost or kept the wrong severities.");
            AssertEqual(service.ReadErrors("C:\\work").Count.ToString(),
                VisualStudioDiagnosticsService.CreateErrorChoices(entries, "C:\\work").Count.ToString(),
                "Batched and direct reading produced different corrections.");

            // The Error List can shrink while CppPilot yields; reading must stop instead of failing.
            var shrunk = service.ReadErrorEntriesAsync(() =>
            {
                backend.Entries.RemoveRange(60, backend.Entries.Count - 60);
                return Task.CompletedTask;
            }, CancellationToken.None, batchSize: 50).GetAwaiter().GetResult();
            Assert(shrunk.Count > 0 && shrunk.Count <= 60, "A refreshed Error List broke batched reading.");

            backend.Failure = new COMException();
            Assert(service.ReadErrorEntriesAsync(() => Task.CompletedTask, CancellationToken.None)
                .GetAwaiter().GetResult().Count == 0, "An unavailable Error List failed batched reading.");
        }

        private sealed class FakeDebuggerBackend : IVisualStudioDebuggerBackend
        {
            internal dbgDebugMode Mode = dbgDebugMode.dbgBreakMode;
            internal string Context = "CALL STACK: example\nLOCALS: value = 1";
            internal int Captures;
            internal dbgEventReason CapturedReason;
            internal Action? DuringCapture;
            public dbgDebugMode GetMode() => Mode;
            public string CaptureContext(dbgEventReason reason)
            {
                Captures++;
                CapturedReason = reason;
                DuringCapture?.Invoke();
                return Context;
            }
        }

        private static void SharedDebuggerDoesNotCaptureWhileRunningOrStopped()
        {
            var backend = new FakeDebuggerBackend();
            var service = new VisualStudioDebuggerService(backend);
            foreach (var mode in new[] { dbgDebugMode.dbgRunMode, dbgDebugMode.dbgDesignMode })
            {
                backend.Mode = mode;
                var snapshot = service.ReadContext(dbgEventReason.dbgEventReasonBreakpoint);
                Assert(!snapshot.Available && snapshot.Mode == mode && backend.Captures == 0,
                    "A read-only debugger request attempted to capture locals outside break mode.");
                ExpectBuildStateError(() => service.CaptureRequiredContext(dbgEventReason.dbgEventReasonBreakpoint));
            }
        }

        private static void SharedDebuggerRejectsSnapshotIfExecutionResumesDuringCapture()
        {
            var backend = new FakeDebuggerBackend();
            var service = new VisualStudioDebuggerService(backend);
            backend.DuringCapture = () => backend.Mode = dbgDebugMode.dbgRunMode;
            var snapshot = service.ReadContext(dbgEventReason.dbgEventReasonExceptionThrown);
            Assert(!snapshot.Available && snapshot.Context == null && snapshot.Mode == dbgDebugMode.dbgRunMode,
                "MCP returned a stale debugger snapshot after execution resumed.");
            Assert(backend.CapturedReason == dbgEventReason.dbgEventReasonExceptionThrown,
                "The shared debugger service lost the break reason.");
            backend.Mode = dbgDebugMode.dbgBreakMode;
            ExpectBuildStateError(() => service.CaptureRequiredContext(dbgEventReason.dbgEventReasonExceptionThrown));
        }

        private static void SharedDebuggerUsesSameSnapshotAndBoundsForCrashAndMcp()
        {
            var backend = new FakeDebuggerBackend();
            var service = new VisualStudioDebuggerService(backend);
            var reason = dbgEventReason.dbgEventReasonExceptionNotHandled;
            AssertEqual(service.ReadContext(reason).Context!, service.CaptureRequiredContext(reason),
                "Crash analysis and MCP formatted the same debugger context differently.");
            backend.Context = new string('x', VisualStudioDebuggerService.MaximumSnapshotCharacters + 100);
            var bounded = service.CaptureRequiredContext(reason);
            Assert(bounded.Length == VisualStudioDebuggerService.MaximumSnapshotCharacters && bounded.EndsWith("omitted by CppPilot]", StringComparison.Ordinal),
                "The debugger snapshot is unbounded or silently drops context.");
            backend.Context = new string('x', VisualStudioDebuggerService.MaximumSnapshotCharacters);
            AssertEqual(backend.Context, service.CaptureRequiredContext(reason), "An exact-budget snapshot was truncated.");
            AssertEqual("first second", VisualStudioDebuggerService.TruncateValue("first\r\nsecond", 100),
                "Moving debugger formatting changed multiline normalization.");
        }
    }
}
