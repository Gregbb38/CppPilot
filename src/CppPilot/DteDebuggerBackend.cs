using System;
using System.Runtime.InteropServices;
using System.Text;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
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

    }
}
