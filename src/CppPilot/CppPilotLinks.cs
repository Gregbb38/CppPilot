using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CppPilot
{
    internal static class CppPilotLinks
    {
        public const string FeedbackForm =
            "https://docs.google.com/forms/d/e/1FAIpQLSeJ_lBQPY8MFeDWjjE6A1LLe7bRgrH3avQFnCLajmIimGiIrQ/viewform?hl=en";
        public const string ReportIssue =
            "https://github.com/Gregbb38/CppPilot/issues/new?template=bug_report.yml";
        public const string ClaudeCodeInstallation =
            "https://code.claude.com/docs/en/getting-started#install-claude-code";
        public const string CodexInstallation =
            "https://developers.openai.com/codex/cli/#getting-started";
        public const string CloudPricing = "https://cpppilot.com/pricing";

        private const int AnyProcess = -1;

        // Windows keeps a running browser behind Visual Studio when it receives the address,
        // unless the foreground process, Visual Studio after the user's click, lets it come
        // to the front.
        public static void Open(string url)
        {
            AllowSetForegroundWindow(AnyProcess);
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowSetForegroundWindow(int processId);
    }
}
