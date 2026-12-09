using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CppPilot
{
    // The versions a problem report starts with. Each value is one line of plain text.
    internal sealed class ProblemReportInfo
    {
        internal ProblemReportInfo(string cppPilot, string visualStudio, string windows, string aiCli)
        {
            CppPilot = cppPilot;
            VisualStudio = visualStudio;
            Windows = windows;
            AiCli = aiCli;
        }

        internal string CppPilot { get; }

        internal string VisualStudio { get; }

        internal string Windows { get; }

        internal string AiCli { get; }
    }

    // Builds the GitHub issue and the email a user sends to report a problem. Neither carries the
    // diagnostics: they go to the clipboard, so the user reads them before pasting them, and a
    // link never grows past what a browser or an email app accepts.
    internal static class ProblemReport
    {
        internal const string Repository = "https://github.com/Gregbb38/CppPilot";
        internal const string SupportAddress = "contact@cpppilot.com";
        internal const string EmailSubject = "CppPilot problem report";

        // The ids are those of .github/ISSUE_TEMPLATE/bug_report.yml.
        internal static string CreateIssueUrl(ProblemReportInfo info)
        {
            var parameters = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("template", "bug_report.yml"),
                new KeyValuePair<string, string>("cpppilot-version", info.CppPilot),
                new KeyValuePair<string, string>("visual-studio", info.VisualStudio),
                new KeyValuePair<string, string>("windows", info.Windows),
                new KeyValuePair<string, string>("ai-cli", info.AiCli)
            };
            var query = new StringBuilder();
            foreach (var parameter in parameters)
            {
                if (parameter.Value.Length == 0)
                {
                    continue;
                }

                query.Append(query.Length == 0 ? '?' : '&')
                    .Append(parameter.Key)
                    .Append('=')
                    .Append(Uri.EscapeDataString(parameter.Value));
            }

            return Repository + "/issues/new" + query;
        }

        internal static string CreateEmailBody(ProblemReportInfo info)
        {
            return "What happened:\r\n\r\n\r\n"
                + "Steps to reproduce:\r\n\r\n\r\n"
                + "CppPilot: " + info.CppPilot + "\r\n"
                + "Visual Studio: " + info.VisualStudio + "\r\n"
                + "Windows: " + info.Windows + "\r\n"
                + "AI CLI: " + info.AiCli + "\r\n\r\n"
                + "Diagnostics (copied to the clipboard by CppPilot; review them, then paste them here):\r\n";
        }

        internal static string CreateEmailUrl(ProblemReportInfo info)
        {
            return "mailto:" + SupportAddress
                + "?subject=" + Uri.EscapeDataString(EmailSubject)
                + "&body=" + Uri.EscapeDataString(CreateEmailBody(info));
        }

        // dte.Version is "16.0" for Visual Studio 2019, "17.0" for 2022 and "18.0" for 2026.
        internal static string DescribeVisualStudio(string dteVersion, string edition, string productVersion)
        {
            var major = dteVersion.Split('.')[0];
            var name = major switch
            {
                "16" => "Visual Studio 2019",
                "17" => "Visual Studio 2022",
                "18" => "Visual Studio 2026",
                _ => "Visual Studio " + dteVersion
            };
            if (edition.Length > 0)
            {
                name += " " + edition;
            }

            return productVersion.Length > 0 ? name + " (" + productVersion + ")" : name;
        }

        // productName is the registry's, which still says Windows 10 on Windows 11: the build tells.
        internal static string DescribeWindows(string productName, string displayVersion, int build, int revision)
        {
            var name = productName.Length > 0 ? productName : "Windows";
            if (build >= 22000)
            {
                name = name.Replace("Windows 10", "Windows 11");
            }

            if (displayVersion.Length > 0)
            {
                name += " " + displayVersion;
            }

            return build <= 0
                ? name
                : string.Format(
                    CultureInfo.InvariantCulture,
                    revision > 0 ? "{0} (build {1}.{2})" : "{0} (build {1})",
                    name,
                    build,
                    revision);
        }
    }
}
