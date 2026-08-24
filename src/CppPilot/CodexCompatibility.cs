using System;
using System.Collections.Generic;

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
            string resumeHelp)
        {
            var missing = new List<string>();
            Require(execHelp, "--json", "JSON event output", missing);
            Require(execHelp, "--sandbox", "sandbox selection", missing);
            Require(execHelp, "--skip-git-repo-check", "non-Git workspaces", missing);
            Require(execHelp, "--ephemeral", "ephemeral tasks", missing);
            Require(execHelp, "--image", "image attachments", missing);
            Require(reviewHelp, "--uncommitted", "Git review", missing);
            Require(resumeHelp, "--json", "chat resume JSON output", missing);

            return new CodexCompatibilityResult(missing);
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
