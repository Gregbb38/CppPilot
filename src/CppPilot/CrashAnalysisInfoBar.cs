using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed class CrashAnalysisInfoBar : IVsInfoBarUIEvents
    {
        private readonly AsyncPackage package;
        private readonly Func<Task> analyze;
        private IVsInfoBarUIElement? element;
        private uint eventsCookie;

        public CrashAnalysisInfoBar(AsyncPackage package, Func<Task> analyze)
        {
            this.package = package;
            this.analyze = analyze;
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
            infoBarElement.Close();
            _ = package.JoinableTaskFactory.RunAsync(analyze);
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
