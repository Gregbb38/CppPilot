using System;
using System.Collections.Generic;

namespace CppPilot
{
    internal sealed class ClaudeCompatibilityResult
    {
        internal ClaudeCompatibilityResult(IReadOnlyList<string> missingCapabilities)
        {
            MissingCapabilities = missingCapabilities;
        }

        internal IReadOnlyList<string> MissingCapabilities { get; }
        internal bool IsSupported => MissingCapabilities.Count == 0;

        internal string GetErrorMessage()
        {
            return IsSupported
                ? string.Empty
                : "This Claude CLI installation is not compatible with CppPilot. "
                    + "Update Claude Code and try again. Missing capabilities: "
                    + string.Join(", ", MissingCapabilities) + ".";
        }
    }

    internal static class ClaudeCompatibility
    {
        internal static ClaudeCompatibilityResult Evaluate(string help)
        {
            var missing = new List<string>();
            RequireAny(help, new[] { "--print", "-p," }, "non-interactive print mode", missing);
            Require(help, "--input-format", "structured input", missing);
            Require(help, "--output-format", "structured output", missing);
            Require(help, "stream-json", "streaming JSON output", missing);
            Require(help, "--resume", "chat resume", missing);
            Require(help, "--model", "model selection", missing);
            Require(help, "--permission-mode", "permission modes", missing);
            Require(help, "dontAsk", "unattended read-only mode", missing);
            Require(help, "acceptEdits", "workspace edit mode", missing);
            Require(help, "manual", "host-reviewed permission mode", missing);
            Require(help, "--permission-prompts", "unattended permission handling", missing);
            Require(help, "--permission-prompt-tool", "host permission tool", missing);
            Require(help, "--add-dir", "attachment directory access", missing);
            Require(help, "--no-session-persistence", "ephemeral requests", missing);
            RequireAny(help, new[] { "--allowedTools", "--allowed-tools" }, "tool allow-list", missing);
            RequireAny(help, new[] { "--disallowedTools", "--disallowed-tools" }, "tool deny-list", missing);
            return new ClaudeCompatibilityResult(missing);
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

        private static void RequireAny(
            string help,
            IEnumerable<string> markers,
            string capability,
            ICollection<string> missing)
        {
            foreach (var marker in markers)
            {
                if (!string.IsNullOrWhiteSpace(help)
                    && help.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return;
                }
            }
            missing.Add(capability);
        }
    }
}
