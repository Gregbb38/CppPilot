using System.Diagnostics;

namespace CppPilot
{
    internal static class CppPilotLinks
    {
        public const string FeedbackForm =
            "https://docs.google.com/forms/d/e/1FAIpQLSeJ_lBQPY8MFeDWjjE6A1LLe7bRgrH3avQFnCLajmIimGiIrQ/viewform?hl=en";
        public const string ReportIssue =
            "https://github.com/Gregbb38/CppPilot/issues/new?template=bug_report.yml";
        public const string Privacy =
            "https://github.com/Gregbb38/CppPilot/blob/main/PRIVACY.md";
        public const string ClaudeCodeInstallation =
            "https://code.claude.com/docs/en/getting-started#install-claude-code";

        public static void Open(string url)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
    }
}
