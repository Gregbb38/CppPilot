using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Shell;
using Microsoft.Win32;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
    {
        private ProblemReportView? openProblemReport;

        // From the first click until the page closes: reading the versions takes a moment, and
        // a second click meanwhile must not open a second page.
        private bool problemReportStarted;

        // Not an operation: the page only reads versions, and an operation would reset the
        // status of the result shown under it. An operation that starts closes it.
        private async Task ReportProblemAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            if (activeOperationCancellation != null || problemReportStarted)
            {
                return;
            }

            problemReportStarted = true;
            var previousCaption = currentToolWindowCaption;
            var token = package.DisposalToken;
            CppPilotToolWindowControl? view = null;
            try
            {
                view = await ShowToolWindowAsync("Report a problem");
                var visualStudio = DescribeVisualStudio();
                var aiCli = await DescribeAiCliAsync(token);
                var windows = await Task.Run(DescribeWindows, token);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(token);
                if (activeOperationCancellation != null)
                {
                    return;
                }

                var page = new ProblemReportView(
                    new ProblemReportInfo(GetExtensionVersion(), visualStudio, windows, aiCli));
                openProblemReport = page;
                view.ShowSettings(page);
                using (token.Register(page.Cancel))
                {
                    await page.Completion;
                }
            }
            finally
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                problemReportStarted = false;
                if (openProblemReport != null)
                {
                    openProblemReport = null;
                    view?.HideSettings();
                }

                if (view != null && activeOperationCancellation == null)
                {
                    await ShowToolWindowAsync(previousCaption);
                }
            }
        }

        // Called when an operation starts, which takes the tool window over.
        private void CloseProblemReport()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var page = openProblemReport;
            if (page == null)
            {
                return;
            }

            openProblemReport = null;
            toolWindowControl?.HideSettings();
            page.Cancel();
        }

        private string DescribeVisualStudio()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            string version = string.Empty, edition = string.Empty, build = string.Empty;
            try
            {
                version = dte.Version ?? string.Empty;
                edition = dte.Edition ?? string.Empty;
                using (var process = Process.GetCurrentProcess())
                {
                    build = (process.MainModule?.FileVersionInfo.FileVersion ?? string.Empty)
                        .Split(' ')[0];
                }
            }
            catch (Exception exception)
            {
                CppPilotLog.Info("CppPilot could not read the Visual Studio version: " + exception.Message);
            }

            return ProblemReport.DescribeVisualStudio(version, edition, build);
        }

        private static string DescribeWindows()
        {
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int.TryParse(key?.GetValue("CurrentBuild") as string, out var build);
                    var revision = key?.GetValue("UBR") is int ubr ? ubr : 0;
                    return ProblemReport.DescribeWindows(
                        key?.GetValue("ProductName") as string ?? string.Empty,
                        key?.GetValue("DisplayVersion") as string ?? string.Empty,
                        build,
                        revision)
                        + (Environment.Is64BitOperatingSystem ? ", 64-bit" : string.Empty);
                }
            }
            catch (Exception exception)
            {
                CppPilotLog.Info("CppPilot could not read the Windows version: " + exception.Message);
                return Environment.OSVersion.ToString();
            }
        }

        private async Task<string> DescribeAiCliAsync(CancellationToken cancellationToken)
        {
            var provider = await Task.Run(preferencesStore.GetAgentProvider, cancellationToken)
                .ConfigureAwait(false);
            try
            {
                if (provider == AgentCliProvider.Claude)
                {
                    var executable = ClaudeCli.FindInstalledExecutable();
                    if (executable == null)
                    {
                        return "Claude CLI not found";
                    }

                    var version = await ClaudeCli.ReadVersionAsync(executable, cancellationToken);
                    return "Claude CLI " + (version.Length > 0 ? version : "(version unknown)");
                }

                var cloud = await Task.Run(() => preferencesStore.GetCloudSettings() != null, cancellationToken)
                    .ConfigureAwait(false);
                var installation = await CodexCli.FindInstallationAsync(
                    requiresSandboxHelper: false,
                    forceRefresh: false,
                    cancellationToken);
                if (installation == null)
                {
                    return cloud ? "CppPilot Cloud (Codex CLI not installed yet)" : "Codex CLI not found";
                }

                var codexVersion = await Task.Run(
                    () => CodexCli.ReadInstalledVersion(installation.Executable),
                    cancellationToken).ConfigureAwait(false);
                return "Codex CLI "
                    + (codexVersion?.ToString() ?? "(version unknown)")
                    + (cloud ? " with CppPilot Cloud" : string.Empty);
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                CppPilotLog.Info("CppPilot could not read the AI CLI version: " + exception.Message);
                return provider == AgentCliProvider.Claude ? "Claude CLI (version unknown)" : "Codex CLI (version unknown)";
            }
        }
    }
}
