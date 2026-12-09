using System;
using System.Threading.Tasks;
using System.Windows;

namespace CppPilot
{
    // The page that sends a problem report to the GitHub repository or by email, shown inside
    // the CppPilot tool window like the AI CLI settings. Both ways copy the diagnostics to the
    // clipboard first and open the browser or the email app with the versions filled in.
    public partial class ProblemReportView : System.Windows.Controls.UserControl
    {
        private readonly TaskCompletionSource<bool> completion = new TaskCompletionSource<bool>();
        private readonly ProblemReportInfo info;

        internal ProblemReportView(ProblemReportInfo info)
        {
            this.info = info;
            InitializeComponent();
            CppPilotLocalizer.Apply(this);
            CppPilotVersionText.Text = info.CppPilot;
            VisualStudioVersionText.Text = info.VisualStudio;
            WindowsVersionText.Text = info.Windows;
            AiCliVersionText.Text = info.AiCli;
        }

        // Completes when the page is closed.
        internal Task Completion => completion.Task;

        // Replaced by the tests, which neither open a browser nor touch the clipboard.
        internal Action<string> OpenLink { get; set; } = CppPilotLinks.Open;

        internal Func<string> CreateDiagnostics { get; set; } = CppPilotLog.CreateDiagnosticReport;

        internal Action<string> CopyText { get; set; } = Clipboard.SetText;

        internal void Cancel()
        {
            IsEnabled = false;
            completion.TrySetResult(true);
        }

        private void GitHubButton_Click(object sender, RoutedEventArgs e)
        {
            Send(
                ProblemReport.CreateIssueUrl(info),
                "GitHub",
                CppPilotLocalizer.Text("Diagnostics copied to the clipboard. Describe the problem in the issue that opened in your browser, then paste the diagnostics in its last field."),
                CppPilotLocalizer.Format("CppPilot could not open your browser. Open {0} and paste the diagnostics from the clipboard.", ProblemReport.Repository + "/issues"));
        }

        private void EmailButton_Click(object sender, RoutedEventArgs e)
        {
            Send(
                ProblemReport.CreateEmailUrl(info),
                "email",
                CppPilotLocalizer.Text("Diagnostics copied to the clipboard. Describe the problem in the email that opened, then paste the diagnostics at its end."),
                CppPilotLocalizer.Format("CppPilot could not open your email app. Write to {0} and paste the diagnostics from the clipboard.", ProblemReport.SupportAddress));
        }

        private void Send(string link, string channel, string sent, string failed)
        {
            var copied = false;
            try
            {
                CopyText(CreateDiagnostics());
                copied = true;
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not copy diagnostics for a problem report.", exception);
            }

            try
            {
                OpenLink(link);
                CppPilotLog.Info("A problem report was started by " + channel + ".");
                ShowStatus(copied
                    ? sent
                    : CppPilotLocalizer.Text("CppPilot could not copy its diagnostics. Use Copy diagnostics in More actions, then paste them into your report."));
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not open the problem report by " + channel + ".", exception);
                ShowStatus(failed);
            }
        }

        private void ShowStatus(string text)
        {
            ReportStatusText.Text = text;
            ReportStatusText.Visibility = Visibility.Visible;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Cancel();
    }
}
