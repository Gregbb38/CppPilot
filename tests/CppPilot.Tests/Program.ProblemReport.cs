using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static readonly ProblemReportInfo SampleProblemReport = new ProblemReportInfo(
            "1.14.1",
            "Visual Studio 2026 Enterprise (18.0.11205.157)",
            "Windows 11 Pro 25H2 (build 26300.7171), 64-bit",
            "Codex CLI 0.98.0 with CppPilot Cloud");

        // The issue fills in the fields of the repository's bug report form, and the email the
        // same versions; neither carries the diagnostics, which go through the clipboard.
        private static void ProblemReportLinksCarryTheVersions()
        {
            var issue = ProblemReport.CreateIssueUrl(SampleProblemReport);
            Assert(issue.StartsWith("https://github.com/Gregbb38/CppPilot/issues/new?template=bug_report.yml&", StringComparison.Ordinal),
                "The problem report opens a new issue from the bug report form: " + issue);
            var fields = new Uri(issue).Query.TrimStart('?').Split('&')
                .Select(pair => pair.Split('='))
                .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));
            Assert(fields["cpppilot-version"] == SampleProblemReport.CppPilot
                && fields["visual-studio"] == SampleProblemReport.VisualStudio
                && fields["windows"] == SampleProblemReport.Windows
                && fields["ai-cli"] == SampleProblemReport.AiCli,
                "The issue fills in every version: " + issue);
            Assert(!issue.Contains(" ") && !issue.Contains("(") && !issue.Contains(","),
                "The issue link escapes the versions: " + issue);

            var form = File.ReadAllText(Path.Combine(FindRepositoryRoot(), ".github", "ISSUE_TEMPLATE", "bug_report.yml"));
            var ids = new HashSet<string>(Regex.Matches(form, @"^\s+id:\s*(\S+)\s*$", RegexOptions.Multiline)
                .Cast<Match>().Select(match => match.Groups[1].Value));
            foreach (var field in fields.Keys.Where(key => key != "template"))
            {
                Assert(ids.Contains(field), "The bug report form has no field " + field + ".");
                Assert(Regex.IsMatch(form, @"- type: input\s+id: " + Regex.Escape(field) + @"\s"),
                    "GitHub fills in only text fields from a link; " + field + " must be an input.");
            }

            var email = ProblemReport.CreateEmailUrl(SampleProblemReport);
            Assert(email.StartsWith("mailto:contact@cpppilot.com?subject=CppPilot%20problem%20report&body=", StringComparison.Ordinal),
                "The email goes to the support address: " + email);
            var body = Uri.UnescapeDataString(email.Substring(email.IndexOf("&body=", StringComparison.Ordinal) + 6));
            Assert(body == ProblemReport.CreateEmailBody(SampleProblemReport)
                && body.Contains("Visual Studio: " + SampleProblemReport.VisualStudio + "\r\n")
                && body.Contains("AI CLI: " + SampleProblemReport.AiCli + "\r\n"),
                "The email lists the versions: " + body);
            Assert(email.Length < 1500 && issue.Length < 1500,
                "The links stay short enough for every browser and email app.");
        }

        private static void ProblemReportDescribesVisualStudioAndWindows()
        {
            Assert(ProblemReport.DescribeVisualStudio("16.0", "Professional", "16.11.42.0") == "Visual Studio 2019 Professional (16.11.42.0)", "Visual Studio 2019");
            Assert(ProblemReport.DescribeVisualStudio("17.0", "Community", string.Empty) == "Visual Studio 2022 Community", "Visual Studio 2022");
            Assert(ProblemReport.DescribeVisualStudio("18.0", string.Empty, "18.0.11205.157") == "Visual Studio 2026 (18.0.11205.157)", "Visual Studio 2026");
            Assert(ProblemReport.DescribeVisualStudio("19.0", string.Empty, string.Empty) == "Visual Studio 19.0", "A later Visual Studio");
            Assert(ProblemReport.DescribeWindows("Windows 10 Pro", "25H2", 26300, 7171) == "Windows 11 Pro 25H2 (build 26300.7171)",
                "The registry's Windows 10 name is corrected from the build");
            Assert(ProblemReport.DescribeWindows("Windows 10 Enterprise", "22H2", 19045, 0) == "Windows 10 Enterprise 22H2 (build 19045)", "Windows 10");
            Assert(ProblemReport.DescribeWindows(string.Empty, string.Empty, 0, 0) == "Windows", "Unknown Windows");
        }

        // Each button copies the diagnostics, opens its link and says what to do next; a link that
        // cannot open names the address to use instead.
        private static void ProblemReportPageCopiesDiagnosticsAndOpensTheLink()
        {
            RunOnStaThread(() =>
            {
                var page = new ProblemReportView(SampleProblemReport);
                var opened = new List<string>();
                var copied = new List<string>();
                page.OpenLink = opened.Add;
                page.CopyText = copied.Add;
                page.CreateDiagnostics = () => "diagnostic report";
                Assert(page.VisualStudioVersionText.Text == SampleProblemReport.VisualStudio
                    && page.AiCliVersionText.Text == SampleProblemReport.AiCli,
                    "The page shows the versions it sends.");
                Assert(page.ReportStatusText.Visibility == Visibility.Collapsed, "No status before a button is used.");

                page.GitHubButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert(opened.SequenceEqual(new[] { ProblemReport.CreateIssueUrl(SampleProblemReport) })
                    && copied.SequenceEqual(new[] { "diagnostic report" }),
                    "On GitHub copies the diagnostics and opens the issue.");
                Assert(page.ReportStatusText.Visibility == Visibility.Visible
                    && page.ReportStatusText.Text.StartsWith("Diagnostics copied", StringComparison.Ordinal),
                    "The page says the diagnostics are on the clipboard.");

                page.OpenLink = _ => throw new InvalidOperationException("No email app.");
                page.EmailButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert(copied.Count == 2 && page.ReportStatusText.Text.Contains("contact@cpppilot.com"),
                    "Without an email app the page names the address: " + page.ReportStatusText.Text);

                page.OpenLink = opened.Add;
                page.CopyText = _ => throw new InvalidOperationException("Clipboard busy.");
                page.EmailButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert(opened.Last() == ProblemReport.CreateEmailUrl(SampleProblemReport)
                    && page.ReportStatusText.Text.Contains("Copy diagnostics"),
                    "A busy clipboard still opens the email and points to Copy diagnostics.");

                Assert(!page.Completion.IsCompleted, "The page stays open after sending.");
                page.ReportCloseButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert(page.Completion.IsCompleted && !page.IsEnabled, "Close completes the page.");

                var control = new CppPilotToolWindowControl();
                Assert(control.ReportProblemMenuItem.Content as string == "Report a problem..."
                    && control.HomeReportProblemButton.Content as string == "Report a problem...",
                    "More actions and Home offer the problem report.");
                control.SetOperationActive(true);
                Assert(!control.ReportProblemMenuItem.IsEnabled, "The problem report waits for the current operation.");
                control.SetOperationActive(false);
                Assert(control.ReportProblemMenuItem.IsEnabled, "The problem report is offered again after the operation.");
            });
        }
    }
}
