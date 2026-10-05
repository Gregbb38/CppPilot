using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class ExplainBuildErrorsCommand
    {
        private async Task<AgentPermissionDecision> RequestAgentPermissionAsync(
            AgentPermissionRequest request,
            CancellationToken cancellationToken)
        {
            return await agentPermissionQueue.EnqueueAsync(async () =>
            {
                var decision = AgentPermissionDecision.Deny;
                try
                {
                    if (preferencesStore.IsAgentPermissionGranted(request))
                    {
                        decision = AgentPermissionDecision.AlwaysAllowForProject;
                    }
                    else
                    {
                        decision = await ShowAgentPermissionAsync(request, cancellationToken);
                        if (decision == AgentPermissionDecision.AlwaysAllowForProject)
                        {
                            preferencesStore.RememberAgentPermission(request);
                        }
                    }
                    return decision;
                }
                finally
                {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    agentPermissionHistory.Add(new AgentPermissionHistoryEntry(
                        request,
                        decision,
                        DateTime.UtcNow));
                    agentPermissionDetailsWindow?.UpdateContent(
                        null,
                        agentPermissionHistory.Snapshot());
                }
            }, cancellationToken);
        }

        private async Task<AgentPermissionDecision> ShowAgentPermissionAsync(
            AgentPermissionRequest request,
            CancellationToken cancellationToken)
        {
            var isGitRepositoryScope = await Task.Run(
                () => CppPilotPreferencesStore.IsPermissionScopeGitRepository(
                    request.WorkingDirectory),
                cancellationToken).ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var infoBarFactory = await package.GetServiceAsync(typeof(SVsInfoBarUIFactory))
                as IVsInfoBarUIFactory;
            var shell = await package.GetServiceAsync(typeof(SVsShell)) as IVsShell;
            if (infoBarFactory == null || shell == null)
            {
                return AgentPermissionDecision.Deny;
            }

            ErrorHandler.ThrowOnFailure(shell.GetProperty(
                (int)__VSSPROPID7.VSSPROPID_MainWindowInfoBarHost,
                out var hostObject));
            if (!(hostObject is IVsInfoBarHost host))
            {
                return AgentPermissionDecision.Deny;
            }

            agentPermissionInfoBar?.Close();
            var allowOnceLabel = CppPilotLocalizer.Text("Allow once");
            var allowOperationLabel = CppPilotLocalizer.Text("Allow until this request ends");
            var alwaysAllowLabel = CreatePersistentPermissionLabel(
                request,
                isGitRepositoryScope);
            var denyLabel = CppPilotLocalizer.Text("Deny");
            var detailsLabel = CppPilotLocalizer.Text("View details");
            var details = request.Summary.Replace('\r', ' ').Replace('\n', ' ');
            if (details.Length > 360)
            {
                details = details.Substring(0, 220)
                    + " ... "
                    + details.Substring(details.Length - 120);
            }
            var message = CppPilotLocalizer.Format(
                "{0} requests permission to {1}.",
                request.Provider,
                CppPilotLocalizer.Text(request.Action));
            if (!string.IsNullOrWhiteSpace(details))
            {
                message += "  " + details.Replace('\r', ' ').Replace('\n', ' ');
            }

            var model = new InfoBarModel(
                message,
                new IVsInfoBarActionItem[]
                {
                    new InfoBarHyperlink(detailsLabel),
                    new InfoBarButton(allowOnceLabel),
                    new InfoBarButton(allowOperationLabel),
                    new InfoBarButton(alwaysAllowLabel),
                    new InfoBarButton(denyLabel)
                },
                KnownMonikers.StatusWarning,
                isCloseButtonVisible: true);
            var element = infoBarFactory.CreateInfoBar(model);
            var prompt = new AgentPermissionInfoBar(
                allowOnceLabel,
                allowOperationLabel,
                alwaysAllowLabel,
                denyLabel,
                detailsLabel,
                () => ShowAgentPermissionDetails(request));
            prompt.Attach(element);
            agentPermissionInfoBar = prompt;
            host.AddInfoBar(element);

            try
            {
                using (cancellationToken.Register(prompt.Cancel))
                {
                    var decision = await prompt.Decision;
                    cancellationToken.ThrowIfCancellationRequested();
                    return decision;
                }
            }
            finally
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (ReferenceEquals(agentPermissionInfoBar, prompt))
                {
                    agentPermissionInfoBar = null;
                }
                prompt.Close();
            }
        }

        private void ShowAgentPermissionDetails(AgentPermissionRequest request)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (agentPermissionDetailsWindow == null)
            {
                agentPermissionDetailsWindow = new AgentPermissionDetailsWindow();
                agentPermissionDetailsWindow.Closed += (_, __) =>
                    agentPermissionDetailsWindow = null;
                try
                {
#if VS2019
                    var handle = new IntPtr(dte.MainWindow.HWnd);
#else
                    var handle = dte.MainWindow.HWnd;
#endif
                    if (handle != IntPtr.Zero)
                    {
                        new System.Windows.Interop.WindowInteropHelper(
                            agentPermissionDetailsWindow).Owner = handle;
                    }
                }
                catch (Exception exception)
                {
                    CppPilotLog.Error(
                        "CppPilot could not attach the permission details window.",
                        exception);
                }
                agentPermissionDetailsWindow.Show();
            }
            agentPermissionDetailsWindow.UpdateContent(
                request,
                agentPermissionHistory.Snapshot());
            if (agentPermissionDetailsWindow.WindowState == System.Windows.WindowState.Minimized)
            {
                agentPermissionDetailsWindow.WindowState = System.Windows.WindowState.Normal;
            }
            agentPermissionDetailsWindow.Activate();
        }

        internal static string CreatePersistentPermissionLabel(
            AgentPermissionRequest request,
            bool isGitRepositoryScope)
        {
            if (request.HasReusablePersistentScope)
            {
                return CppPilotLocalizer.Format(
                    isGitRepositoryScope
                        ? "Always allow {0} when working in this repository"
                        : "Always allow {0} when working in this folder",
                    CppPilotLocalizer.Text(request.PersistentScopeDisplay));
            }

            return CppPilotLocalizer.Text(
                isGitRepositoryScope
                    ? "Remember this exact request in this repository"
                    : "Remember this exact request in this working folder");
        }
    }
}
