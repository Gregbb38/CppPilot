using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal enum CrashInfoBarAction
    {
        None,
        Analyze,
        DisableNotifications
    }

    internal sealed class CrashAnalysisInfoBar : IVsInfoBarUIEvents
    {
        private readonly AsyncPackage package;
        private readonly Func<Task> analyze;
        private readonly Action disableNotifications;
        private readonly string analyzeLabel;
        private readonly string disableLabel;
        private IVsInfoBarUIElement? element;
        private uint eventsCookie;

        public CrashAnalysisInfoBar(
            AsyncPackage package,
            Func<Task> analyze,
            Action disableNotifications,
            string analyzeLabel,
            string disableLabel)
        {
            this.package = package;
            this.analyze = analyze;
            this.disableNotifications = disableNotifications;
            this.analyzeLabel = analyzeLabel;
            this.disableLabel = disableLabel;
        }

        public void Attach(IVsInfoBarUIElement infoBarElement)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            element = infoBarElement;
            ErrorHandler.ThrowOnFailure(infoBarElement.Advise(this, out eventsCookie));
        }

        public void Close()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            element?.Close();
        }

        public void OnActionItemClicked(
            IVsInfoBarUIElement infoBarElement,
            IVsInfoBarActionItem actionItem)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var action = ResolveAction(actionItem.Text, analyzeLabel, disableLabel);
            if (action == CrashInfoBarAction.DisableNotifications)
            {
                disableNotifications();
                infoBarElement.Close();
                return;
            }

            if (action == CrashInfoBarAction.Analyze)
            {
                infoBarElement.Close();
                _ = package.JoinableTaskFactory.RunAsync(analyze);
            }
        }

        internal static CrashInfoBarAction ResolveAction(
            string? actionText,
            string analyzeText,
            string disableText)
        {
            if (string.Equals(actionText, analyzeText, StringComparison.Ordinal))
            {
                return CrashInfoBarAction.Analyze;
            }

            return string.Equals(actionText, disableText, StringComparison.Ordinal)
                ? CrashInfoBarAction.DisableNotifications
                : CrashInfoBarAction.None;
        }

        public void OnClosed(IVsInfoBarUIElement infoBarElement)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (eventsCookie != 0)
            {
                infoBarElement.Unadvise(eventsCookie);
                eventsCookie = 0;
            }

            element = null;
        }
    }
}
