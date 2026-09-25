using System;
using System.Collections.Generic;
using System.Linq;

namespace CppPilot
{
    internal sealed class CodexCompatibilityResult
    {
        public CodexCompatibilityResult(IReadOnlyList<string> missingCapabilities)
        {
            MissingCapabilities = missingCapabilities
                ?? throw new ArgumentNullException(nameof(missingCapabilities));
        }

        public IReadOnlyList<string> MissingCapabilities { get; }

        public bool IsSupported => MissingCapabilities.Count == 0;

        public string GetErrorMessage()
        {
            return IsSupported
                ? string.Empty
                : "This Codex CLI installation is not compatible with CppPilot. "
                    + "Update Codex CLI and try again. Missing capabilities: "
                    + string.Join(", ", MissingCapabilities)
                    + ".";
        }
    }

    internal static class CodexCompatibility
    {
        public static CodexCompatibilityResult Evaluate(
            string execHelp,
            string reviewHelp,
            string resumeHelp,
            string appServerHelp)
        {
            var missing = new List<string>();
            Require(execHelp, "--json", "JSON event output", missing);
            Require(execHelp, "--sandbox", "sandbox selection", missing);
            Require(execHelp, "--skip-git-repo-check", "non-Git workspaces", missing);
            Require(execHelp, "--ephemeral", "ephemeral tasks", missing);
            RequireAny(execHelp, new[] { "--image", "-i," }, "image attachments", missing);
            Require(reviewHelp, "--uncommitted", "Git review", missing);
            Require(resumeHelp, "--json", "chat resume JSON output", missing);
            RequireAny(
                resumeHelp,
                new[] { "--image", "-i," },
                "images in resumed chats",
                missing);
            Require(appServerHelp, "--listen", "interactive approval protocol", missing);

            return new CodexCompatibilityResult(missing);
        }

        private static void RequireAny(
            string help,
            IEnumerable<string> markers,
            string capability,
            ICollection<string> missing)
        {
            if (string.IsNullOrWhiteSpace(help)
                || !markers.Any(marker => help.IndexOf(
                    marker,
                    StringComparison.OrdinalIgnoreCase) >= 0))
            {
                missing.Add(capability);
            }
        }

        private static void Require(
            string help,
            string marker,
            string capability,
            ICollection<string> missing)
        {
            if (string.IsNullOrWhiteSpace(help)
                || help.IndexOf(marker, StringComparison.OrdinalIgnoreCase) < 0)
            {
                missing.Add(capability);
            }
        }
    }
}
