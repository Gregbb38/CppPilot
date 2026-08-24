using System;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CppPilot
{
    internal sealed class TelemetryConsentInfoBar : IVsInfoBarUIEvents
    {
        private readonly Action<bool> setConsent;
        private uint eventsCookie;

        public TelemetryConsentInfoBar(Action<bool> setConsent)
        {
            this.setConsent = setConsent;
        }

        public void Attach(IVsInfoBarUIElement element)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            ErrorHandler.ThrowOnFailure(element.Advise(this, out eventsCookie));
        }

        public void OnActionItemClicked(IVsInfoBarUIElement element,
            IVsInfoBarActionItem actionItem)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (actionItem.Text == "Privacy details")
            {
                try
                {
                    CppPilotLinks.Open(CppPilotLinks.Privacy);
                }
                catch (Exception exception)
                {
                    CppPilotLog.Error("CppPilot could not open the privacy notice.", exception);
                }
                return;
            }

            if (actionItem.Text == "Enable anonymous telemetry") setConsent(true);
            else if (actionItem.Text == "No thanks") setConsent(false);
            element.Close();
        }

        public void OnClosed(IVsInfoBarUIElement element)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (eventsCookie != 0)
            {
                element.Unadvise(eventsCookie);
                eventsCookie = 0;
            }
        }
    }
}
