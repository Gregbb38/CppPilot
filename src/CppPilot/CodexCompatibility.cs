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
        // CppPilot runs every Codex request through app-server over WebSocket, so this is the
        // only command-line capability it needs. Protocol support is checked per request.
        public static CodexCompatibilityResult Evaluate(string appServerHelp)
        {
            var missing = new List<string>();
            Require(appServerHelp, "--listen", "interactive approval protocol", missing);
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
