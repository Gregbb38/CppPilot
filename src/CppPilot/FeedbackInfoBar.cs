using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CppPilot
{
    internal sealed class FeedbackInfoBar : IVsInfoBarUIEvents
    {
        private IVsInfoBarUIElement? element;
        private uint eventsCookie;

        public void Attach(IVsInfoBarUIElement infoBarElement)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            element = infoBarElement;
            ErrorHandler.ThrowOnFailure(infoBarElement.Advise(this, out eventsCookie));
        }

        public void OnActionItemClicked(
            IVsInfoBarUIElement infoBarElement,
            IVsInfoBarActionItem actionItem)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            infoBarElement.Close();
            if (actionItem.Text == "Send feedback")
            {
                try
                {
                    CppPilotLinks.Open(CppPilotLinks.FeedbackForm);
                }
                catch (System.Exception exception)
                {
                    CppPilotLog.Error(
                        "CppPilot could not open the feedback form.",
                        exception);
                }
            }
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
