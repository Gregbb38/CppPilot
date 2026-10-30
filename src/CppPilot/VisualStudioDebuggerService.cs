using System;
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
