using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    internal interface IVisualStudioDebuggerBackend
    {
        dbgDebugMode GetMode();
        string CaptureContext(dbgEventReason reason);
        // Evaluates in a frame of the current thread, 0 being the current frame.
        JObject Evaluate(string expression, int frame);
        JArray ListBreakpoints(int maximumCount);
        JObject AddBreakpoint(string file, int line, string? condition);
        int RemoveBreakpoints(string file, int line);
        // continue, step_over, step_into, step_out, or break; returns at once.
        void Execute(string action);
        // The function, file, and line of the current frame.
        JObject CurrentLocation();
        JObject ListThreads(int maximumThreads, int maximumFrames);
    }
    internal sealed class VisualStudioDebuggerSnapshot
    {
        internal VisualStudioDebuggerSnapshot(dbgDebugMode mode, string? context)
        { Mode = mode; Context = context; }
        internal dbgDebugMode Mode { get; }
        internal string? Context { get; }
        internal bool Available => Context != null;
    }
    internal sealed class VisualStudioDebuggerService
    {
        internal const int MaximumCrashStackFrames = 12;
        internal const int MaximumCrashArguments = 20;
        internal const int MaximumCrashLocals = 40;
        internal const int MaximumCrashExpressionNameLength = 160;
        internal const int MaximumCrashExpressionTypeLength = 160;
        internal const int MaximumCrashExpressionValueLength = 500;
        internal const int MaximumSnapshotCharacters = 32000;
        private readonly IVisualStudioDebuggerBackend backend;
        internal VisualStudioDebuggerService(IVisualStudioDebuggerBackend backend) { this.backend = backend; }
        internal dbgDebugMode GetMode() => backend.GetMode();
        internal VisualStudioDebuggerSnapshot ReadContext(dbgEventReason reason)
        {
            var mode = backend.GetMode();
            if (mode != dbgDebugMode.dbgBreakMode) return new VisualStudioDebuggerSnapshot(mode, null);
            var context = backend.CaptureContext(reason);
            mode = backend.GetMode();
            // Debugging can resume while COM is collecting a snapshot. Do not return stale state.
            if (mode != dbgDebugMode.dbgBreakMode) return new VisualStudioDebuggerSnapshot(mode, null);
            const string omitted = "\n[Additional debugger context omitted by CppPilot]";
            return new VisualStudioDebuggerSnapshot(mode, context.Length <= MaximumSnapshotCharacters ? context
                : context.Substring(0, MaximumSnapshotCharacters - omitted.Length) + omitted);
        }
        // Reads a value while the debugger is paused; the expression is checked first so that it
        // cannot change the program.
        internal JObject Evaluate(string expression, int frame)
        {
            var refused = VisualStudioDebuggerExpressions.Validate(expression);
            if (refused != null) throw VisualStudioToolError.Mark(new ArgumentException(refused));
            if (frame < 0 || frame > VisualStudioDebuggerExpressions.MaximumFrame)
                throw VisualStudioToolError.Mark(new ArgumentException(
                    "frame must be between 0 and " + VisualStudioDebuggerExpressions.MaximumFrame + "."));
            if (backend.GetMode() != dbgDebugMode.dbgBreakMode)
                throw VisualStudioToolError.Mark(new InvalidOperationException(
                    "The debugger is not paused. Ask the user to break at the location to inspect."));
            var result = backend.Evaluate(expression, frame);
            if (backend.GetMode() != dbgDebugMode.dbgBreakMode)
                throw VisualStudioToolError.Mark(new InvalidOperationException(
                    "Execution resumed during the evaluation; the value is no longer current."));
            return result;
        }

        internal static readonly string[] ControlActions = { "continue", "step_over", "step_into", "step_out", "break" };
        internal const int MaximumThreads = 100;
        internal const int MaximumThreadFrames = 20;

        // Steps, continues, or pauses the program being debugged, then waits briefly for it to
        // pause again. Debugging is never started or stopped this way.
        internal async Task<JObject> ControlAsync(string action, Func<int, CancellationToken, Task> delay, CancellationToken token)
        {
            if (!ControlActions.Contains(action))
                throw VisualStudioToolError.Mark(new ArgumentException("action must be one of: " + string.Join(", ", ControlActions) + "."));
            var mode = backend.GetMode();
            if (mode == dbgDebugMode.dbgDesignMode)
                throw VisualStudioToolError.Mark(new InvalidOperationException(
                    "No program is being debugged. debugger_control does not start debugging: ask the user to start it."));
            if (action == "break" && mode != dbgDebugMode.dbgRunMode)
                throw VisualStudioToolError.Mark(new InvalidOperationException("The program is already paused."));
            if (action != "break" && mode != dbgDebugMode.dbgBreakMode)
                throw VisualStudioToolError.Mark(new InvalidOperationException(
                    "The program is running: pause it with the action break first."));
            backend.Execute(action);
            // A step over a long call, or a continue to the next breakpoint, can take a while.
            var wait = action == "break" ? 5000 : action == "continue" ? 10000 : 30000;
            for (var waited = 0; waited < wait && backend.GetMode() == dbgDebugMode.dbgRunMode; waited += 100)
            {
                await delay(100, token);
            }
            mode = backend.GetMode();
            var result = new JObject { ["action"] = action, ["mode"] = mode.ToString() };
            if (mode == dbgDebugMode.dbgBreakMode)
                result["location"] = backend.CurrentLocation();
            else if (mode == dbgDebugMode.dbgRunMode)
                result["note"] = "The program is still running. Call debugger_status later, or debugger_control with break to pause it.";
            else
                result["note"] = "The program ended.";
            return result;
        }

        internal JObject ListThreads(int frames)
        {
            if (frames < 0 || frames > MaximumThreadFrames)
                throw VisualStudioToolError.Mark(new ArgumentException("frames must be between 0 and " + MaximumThreadFrames + "."));
            if (backend.GetMode() != dbgDebugMode.dbgBreakMode)
                throw VisualStudioToolError.Mark(new InvalidOperationException(
                    "The debugger is not paused. Ask the user to break, or use debugger_control with break."));
            return backend.ListThreads(MaximumThreads, frames);
        }

        internal JArray ListBreakpoints(int maximumCount) => backend.ListBreakpoints(maximumCount);
        internal JObject AddBreakpoint(string file, int line, string? condition) => backend.AddBreakpoint(file, line, condition);
        internal int RemoveBreakpoints(string file, int line) => backend.RemoveBreakpoints(file, line);

        internal string CaptureRequiredContext(dbgEventReason reason)
            => ReadContext(reason).Context ?? throw new InvalidOperationException(
                "The debugger is no longer paused. Reproduce the crash and try again.");
        internal static string TruncateValue(string? value, int maximumLength)
        {
            var normalized = (value ?? string.Empty).Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
            if (maximumLength <= 0) return normalized.Length == 0 ? string.Empty : "...";
            return normalized.Length <= maximumLength ? normalized : normalized.Substring(0, maximumLength).TrimEnd() + "...";
        }
    }
}
