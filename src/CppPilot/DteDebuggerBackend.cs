using System;
using System.Runtime.InteropServices;
using System.Text;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Newtonsoft.Json.Linq;
using static CppPilot.VisualStudioDebuggerService;

namespace CppPilot
{
    internal sealed class DteDebuggerBackend : IVisualStudioDebuggerBackend
    {
        private readonly DTE2 dte;
        internal DteDebuggerBackend(DTE2 dte) { this.dte = dte; }
        public dbgDebugMode GetMode()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return dte.Debugger.CurrentMode;
        }

        public string CaptureContext(dbgEventReason reason)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var debugger = dte.Debugger;
            var currentThread = debugger.CurrentThread
                ?? throw new InvalidOperationException(
                    "Visual Studio did not expose the current debugger thread.");
            var currentFrame = debugger.CurrentStackFrame
                ?? throw new InvalidOperationException(
                    "Visual Studio did not expose the current stack frame.");
            var context = new StringBuilder();
            context.AppendLine("Break reason: " + reason);
            var activeDocument = dte.ActiveDocument;
            var selection = activeDocument?.Selection as TextSelection;
            if (activeDocument != null)
            {
                context.AppendLine(
                    "Current source: "
                    + activeDocument.FullName
                    + (selection == null
                        ? string.Empty
                        : ":" + selection.ActivePoint.Line));
            }

            context.AppendLine(
                "Current frame: "
                + FormatStackFrame(currentFrame));
            context.AppendLine();
            context.AppendLine("CALL STACK:");

            var frameCount = 0;
            try
            {
                foreach (EnvDTE.StackFrame frame in currentThread.StackFrames)
                {
                    if (frameCount >= MaximumCrashStackFrames)
                    {
                        context.AppendLine("... additional frames omitted");
                        break;
                    }

                    context.AppendLine("#" + frameCount + " " + FormatStackFrame(frame));
                    frameCount++;
                }
            }
            catch (COMException exception)
            {
                context.AppendLine("Call stack unavailable: " + exception.Message);
            }

            try
            {
                AppendExpressions(
                    context,
                    "ARGUMENTS",
                    currentFrame.Arguments,
                    MaximumCrashArguments);
            }
            catch (COMException exception)
            {
                context.AppendLine().AppendLine(
                    "ARGUMENTS unavailable: " + exception.Message);
            }

            try
            {
                AppendExpressions(
                    context,
                    "LOCALS",
                    currentFrame.Locals,
                    MaximumCrashLocals);
            }
            catch (COMException exception)
            {
                context.AppendLine().AppendLine(
                    "LOCALS unavailable: " + exception.Message);
            }

            return context.ToString();
        }

        private static string FormatStackFrame(EnvDTE.StackFrame frame)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var location = string.IsNullOrWhiteSpace(frame.Module)
                    ? string.Empty
                    : " [" + VisualStudioDebuggerService.TruncateValue(frame.Module, 160) + "]";
                return VisualStudioDebuggerService.TruncateValue(frame.FunctionName, 500) + location;
            }
            catch (COMException)
            {
                return "[frame unavailable]";
            }
        }

        private static void AppendExpressions(
            StringBuilder context,
            string title,
            Expressions expressions,
            int maximumCount)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            context.AppendLine().AppendLine(title + ":");
            var count = 0;
            foreach (Expression expression in expressions)
            {
                if (count >= maximumCount)
                {
                    context.AppendLine("... additional values omitted");
                    break;
                }

                context.AppendLine(
                    "- "
                    + VisualStudioDebuggerService.TruncateValue(
                        expression.Name,
                        MaximumCrashExpressionNameLength)
                    + " : "
                    + VisualStudioDebuggerService.TruncateValue(
                        expression.Type,
                        MaximumCrashExpressionTypeLength)
                    + " = "
                    + VisualStudioDebuggerService.TruncateValue(
                        expression.Value,
                        MaximumCrashExpressionValueLength));
                count++;
            }
        }

        public JObject Evaluate(string expression, int frame)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var debugger = dte.Debugger;
            var original = debugger.CurrentStackFrame
                ?? throw new InvalidOperationException("Visual Studio did not expose the current stack frame.");
            EnvDTE.StackFrame? target = null;
            if (frame > 0)
            {
                var index = 0;
                foreach (EnvDTE.StackFrame candidate in debugger.CurrentThread.StackFrames)
                {
                    if (index++ == frame)
                    {
                        target = candidate;
                        break;
                    }
                }
                if (target == null)
                {
                    throw VisualStudioToolError.Mark(new ArgumentException(
                        "The current thread has only " + index + " frames."));
                }
                // Visual Studio evaluates in its current frame: the user's frame is restored after.
                debugger.CurrentStackFrame = target;
            }
            try
            {
                var value = debugger.GetExpression(expression, true, VisualStudioDebuggerExpressions.EvaluationTimeoutMilliseconds);
                var result = new JObject
                {
                    ["expression"] = expression,
                    ["frame"] = frame,
                    ["function"] = FormatStackFrame(target ?? original),
                    ["valid"] = value.IsValidValue,
                    ["type"] = TruncateValue(value.Type, MaximumCrashExpressionTypeLength),
                    ["value"] = TruncateValue(value.Value, 2000)
                };
                if (value.IsValidValue)
                {
                    var members = new JArray();
                    var truncated = false;
                    foreach (Expression member in value.DataMembers)
                    {
                        if (members.Count >= VisualStudioDebuggerExpressions.MaximumMembers)
                        {
                            truncated = true;
                            break;
                        }
                        members.Add(new JObject
                        {
                            ["name"] = TruncateValue(member.Name, MaximumCrashExpressionNameLength),
                            ["type"] = TruncateValue(member.Type, MaximumCrashExpressionTypeLength),
                            ["value"] = TruncateValue(member.Value, MaximumCrashExpressionValueLength)
                        });
                    }
                    if (members.Count > 0)
                    {
                        result["members"] = members;
                        result["membersTruncated"] = truncated;
                    }
                }
                return result;
            }
            finally
            {
                if (target != null)
                {
                    debugger.CurrentStackFrame = original;
                }
            }
        }

        public JArray ListBreakpoints(int maximumCount)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var result = new JArray();
            foreach (Breakpoint breakpoint in dte.Debugger.Breakpoints)
            {
                if (result.Count >= maximumCount)
                {
                    break;
                }
                var item = new JObject { ["enabled"] = breakpoint.Enabled, ["hits"] = breakpoint.CurrentHits };
                if (!string.IsNullOrEmpty(breakpoint.File))
                {
                    item["file"] = breakpoint.File;
                    item["line"] = breakpoint.FileLine;
                }
                if (!string.IsNullOrEmpty(breakpoint.FunctionName))
                {
                    item["function"] = TruncateValue(breakpoint.FunctionName, 500);
                }
                if (!string.IsNullOrEmpty(breakpoint.Condition))
                {
                    item["condition"] = TruncateValue(breakpoint.Condition, 500);
                }
                result.Add(item);
            }
            return result;
        }

        public JObject AddBreakpoint(string file, int line, string? condition)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            foreach (Breakpoint existing in dte.Debugger.Breakpoints)
            {
                if (IsAt(existing, file, line))
                {
                    return new JObject { ["added"] = false, ["file"] = file, ["line"] = line, ["reason"] = "A breakpoint already exists at this line." };
                }
            }
            dte.Debugger.Breakpoints.Add(
                Function: string.Empty,
                File: file,
                Line: line,
                Column: 1,
                Condition: condition ?? string.Empty,
                ConditionType: dbgBreakpointConditionType.dbgBreakpointConditionTypeWhenTrue);
            var added = new JObject { ["added"] = true, ["file"] = file, ["line"] = line };
            if (!string.IsNullOrEmpty(condition))
            {
                added["condition"] = condition;
            }
            return added;
        }

        public int RemoveBreakpoints(string file, int line)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var matching = new System.Collections.Generic.List<Breakpoint>();
            foreach (Breakpoint breakpoint in dte.Debugger.Breakpoints)
            {
                if (IsAt(breakpoint, file, line))
                {
                    matching.Add(breakpoint);
                }
            }
            foreach (var breakpoint in matching)
            {
                breakpoint.Delete();
            }
            return matching.Count;
        }

        private static bool IsAt(Breakpoint breakpoint, string file, int line)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return breakpoint.FileLine == line
                && string.Equals(breakpoint.File, file, StringComparison.OrdinalIgnoreCase);
        }

    }
}
