using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CppPilot
{
    internal sealed class AgentPermissionInfoBar : IVsInfoBarUIEvents
    {
        private readonly TaskCompletionSource<AgentPermissionDecision> completion =
            new TaskCompletionSource<AgentPermissionDecision>(
                TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly string allowOnceLabel;
        private readonly string allowOperationLabel;
        private readonly string alwaysAllowLabel;
        private readonly string denyLabel;
        private readonly string detailsLabel;
        private readonly Action showDetails;
        private IVsInfoBarUIElement? element;
        private uint eventsCookie;
        private int decided;

        public AgentPermissionInfoBar(
            string allowOnceLabel,
            string allowOperationLabel,
            string alwaysAllowLabel,
            string denyLabel,
            string detailsLabel,
            Action showDetails)
        {
            this.allowOnceLabel = allowOnceLabel;
            this.allowOperationLabel = allowOperationLabel;
            this.alwaysAllowLabel = alwaysAllowLabel;
            this.denyLabel = denyLabel;
            this.detailsLabel = detailsLabel;
            this.showDetails = showDetails ?? throw new ArgumentNullException(nameof(showDetails));
        }

        public Task<AgentPermissionDecision> Decision => completion.Task;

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

        public void Cancel()
        {
            if (Interlocked.Exchange(ref decided, 1) == 0)
            {
                completion.TrySetResult(AgentPermissionDecision.Deny);
            }
        }

        public void OnActionItemClicked(
            IVsInfoBarUIElement infoBarElement,
            IVsInfoBarActionItem actionItem)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (IsDetailsAction(actionItem.Text, detailsLabel))
            {
                showDetails();
                return;
            }
            CompleteOnUIThread(
                ResolveAction(
                    actionItem.Text,
                    allowOnceLabel,
                    allowOperationLabel,
                    alwaysAllowLabel,
                    denyLabel),
                close: true);
        }

        internal static AgentPermissionDecision ResolveAction(
            string? actionText,
            string allowOnceText,
            string allowOperationText,
            string alwaysAllowText,
            string denyText)
        {
            if (string.Equals(actionText, allowOnceText, StringComparison.Ordinal))
            {
                return AgentPermissionDecision.AllowOnce;
            }

            if (string.Equals(actionText, allowOperationText, StringComparison.Ordinal))
            {
                return AgentPermissionDecision.AllowForOperation;
            }

            if (string.Equals(actionText, alwaysAllowText, StringComparison.Ordinal))
            {
                return AgentPermissionDecision.AlwaysAllowForProject;
            }

            return AgentPermissionDecision.Deny;
        }

        internal static bool IsDetailsAction(string? actionText, string detailsText) =>
            string.Equals(actionText, detailsText, StringComparison.Ordinal);

        public void OnClosed(IVsInfoBarUIElement infoBarElement)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (eventsCookie != 0)
            {
                infoBarElement.Unadvise(eventsCookie);
                eventsCookie = 0;
            }

            element = null;
            CompleteOnUIThread(AgentPermissionDecision.Deny, close: false);
        }

        private void CompleteOnUIThread(AgentPermissionDecision decision, bool close)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (Interlocked.Exchange(ref decided, 1) != 0)
            {
                return;
            }

            completion.TrySetResult(decision);
            if (close)
            {
                element?.Close();
            }
        }
    }
}
