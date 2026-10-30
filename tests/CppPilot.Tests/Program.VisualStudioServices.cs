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
using Newtonsoft.Json.Linq;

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
            internal int Evaluations;
            internal Action? DuringEvaluation;
            public dbgDebugMode GetMode() => Mode;
            public string CaptureContext(dbgEventReason reason)
            {
                Captures++;
                CapturedReason = reason;
                DuringCapture?.Invoke();
                return Context;
            }
            public JObject Evaluate(string expression, int frame)
            {
                Evaluations++;
                DuringEvaluation?.Invoke();
                return new JObject { ["expression"] = expression, ["frame"] = frame, ["valid"] = true, ["value"] = "3" };
            }
            public JArray ListBreakpoints(int maximumCount) => new JArray();
            public JObject AddBreakpoint(string file, int line, string? condition) => new JObject { ["added"] = true };
            public int RemoveBreakpoints(string file, int line) => 0;
            internal readonly List<string> Actions = new List<string>();
            // The mode the program reaches after an action, once the given number of polls has passed.
            internal dbgDebugMode ModeAfterAction = dbgDebugMode.dbgBreakMode;
            internal int PollsBeforeModeChange;
            public void Execute(string action)
            {
                Actions.Add(action);
                Mode = dbgDebugMode.dbgRunMode;
                if (PollsBeforeModeChange == 0) Mode = ModeAfterAction;
            }
            internal void Poll()
            {
                if (Mode == dbgDebugMode.dbgRunMode && --PollsBeforeModeChange <= 0) Mode = ModeAfterAction;
            }
            public JObject CurrentLocation() => new JObject { ["function"] = "CalculateTotal", ["file"] = @"C:\src\main.cpp", ["line"] = 19 };
            public JObject ListThreads(int maximumThreads, int maximumFrames) => new JObject { ["threads"] = new JArray(), ["frames"] = maximumFrames };
        }

        // debugger_control steps only a paused program, never starts debugging, and waits for the next pause.
        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void DebuggerControlStepsOnlyWhileDebugging()
        {
            var backend = new FakeDebuggerBackend();
            var service = new VisualStudioDebuggerService(backend);
            var polls = 0;
            Task DelayAsync(int milliseconds, CancellationToken token)
            {
                polls++;
                backend.Poll();
                return Task.CompletedTask;
            }
            JObject Control(string action) => service.ControlAsync(action, DelayAsync, CancellationToken.None).GetAwaiter().GetResult();

            backend.PollsBeforeModeChange = 3;
            var step = Control("step_over");
            Assert(step.Value<string>("mode") == "dbgBreakMode" && step["location"]!.Value<int>("line") == 19 && polls == 3,
                "A step did not wait for the next pause and report its location: " + step);
            backend.ModeAfterAction = dbgDebugMode.dbgRunMode;
            backend.PollsBeforeModeChange = 0;
            polls = 0;
            var running = Control("continue");
            Assert(running.Value<string>("mode") == "dbgRunMode" && running["note"] != null && polls == 100,
                "A continue that does not pause again did not stop waiting after 10 seconds: " + running);
            ExpectUserFacing(() => Control("step_into"), "A running program was stepped.");
            backend.ModeAfterAction = dbgDebugMode.dbgBreakMode;
            AssertEqual("dbgBreakMode", Control("break").Value<string>("mode")!, "break did not pause the running program.");
            ExpectUserFacing(() => Control("break"), "A paused program was paused again.");
            backend.ModeAfterAction = dbgDebugMode.dbgDesignMode;
            Assert(Control("step_out")["note"]!.Value<string>()!.Contains("ended"), "The end of the program was not reported.");
            var actions = backend.Actions.Count;
            ExpectUserFacing(() => Control("continue"), "debugger_control started debugging.");
            ExpectUserFacing(() => Control("stop"), "An unknown action reached the debugger.");
            Assert(backend.Actions.Count == actions, "A refused action reached the debugger.");

            backend.Mode = dbgDebugMode.dbgRunMode;
            ExpectUserFacing(() => service.ListThreads(5), "Threads were read while the program was running.");
            backend.Mode = dbgDebugMode.dbgBreakMode;
            AssertEqual(5, service.ListThreads(5).Value<int>("frames"), "The number of frames per thread was not passed on.");
            ExpectUserFacing(() => service.ListThreads(VisualStudioDebuggerService.MaximumThreadFrames + 1), "Too many frames were accepted.");
        }

        // debugger_evaluate only reads values, and only while the debugger is paused.
        private static void DebuggerEvaluationOnlyReadsWhilePaused()
        {
            foreach (var expression in new[]
            {
                "count", "items[3]", "node->next->value", "*pointer", "(int)flags", "static_cast<int>(kind)",
                "values,10", "mask,x", "a == b", "a != b", "a <= b", "a >= b", "sizeof(Widget)", "!ready && size > 0",
                "name,s8", "matrix[i][j]", "&object"
            })
            {
                AssertEqual(string.Empty, VisualStudioDebuggerExpressions.Validate(expression) ?? string.Empty,
                    "A read-only expression was refused: " + expression);
            }
            foreach (var expression in new[]
            {
                "", " ", "count = 3", "count += 1", "x <<= 2", "x >>= 1", "count++", "--count", "reset()", "items.size()",
                "Widget::Create (1)", "new Widget", "delete pointer", "throw 1", "a; b", "{ a }", "\"text\"", "'c'",
                "a\nb", new string('a', VisualStudioDebuggerExpressions.MaximumExpressionLength + 1), "(*callback)(1)", "table[0](2)"
            })
            {
                Assert(VisualStudioDebuggerExpressions.Validate(expression) != null,
                    "An expression that can change the program was accepted: " + expression);
            }

            var backend = new FakeDebuggerBackend();
            var service = new VisualStudioDebuggerService(backend);
            AssertEqual("3", service.Evaluate("count", 0).Value<string>("value"), "A paused evaluation did not return its value.");
            foreach (var mode in new[] { dbgDebugMode.dbgRunMode, dbgDebugMode.dbgDesignMode })
            {
                backend.Mode = mode;
                ExpectUserFacing(() => service.Evaluate("count", 0), "An expression was evaluated while the debugger was not paused.");
            }
            backend.Mode = dbgDebugMode.dbgBreakMode;
            backend.DuringEvaluation = () => backend.Mode = dbgDebugMode.dbgRunMode;
            ExpectUserFacing(() => service.Evaluate("count", 0), "A value read while execution resumed was returned.");
            backend.Mode = dbgDebugMode.dbgBreakMode;
            backend.DuringEvaluation = null;
            var before = backend.Evaluations;
            ExpectUserFacing(() => service.Evaluate("count = 0", 0), "An assignment reached the debugger.");
            ExpectUserFacing(() => service.Evaluate("count", VisualStudioDebuggerExpressions.MaximumFrame + 1), "An unknown frame reached the debugger.");
            Assert(backend.Evaluations == before, "A refused expression reached the debugger.");
        }

        private static void ExpectUserFacing(Action action, string message)
        {
            try
            {
                action();
            }
            catch (Exception exception) when (VisualStudioToolError.IsUserFacing(exception))
            {
                return;
            }
            throw new InvalidOperationException(message);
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
