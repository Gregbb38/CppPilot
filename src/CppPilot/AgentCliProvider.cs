using System;

namespace CppPilot
{
    internal static class AgentCliProvider
    {
        internal const string Codex = "Codex";
        internal const string Claude = "Claude";

        internal static string Normalize(string? provider)
        {
            return string.Equals(provider?.Trim(), Claude, StringComparison.OrdinalIgnoreCase)
                ? Claude
                : Codex;
        }

        internal static string ResolveAvailable(
            string? preferredProvider,
            bool codexAvailable,
            bool claudeAvailable)
        {
            var preferred = Normalize(preferredProvider);
            if (preferred == Codex && !codexAvailable && claudeAvailable)
            {
                return Claude;
            }

            if (preferred == Claude && !claudeAvailable && codexAvailable)
            {
                return Codex;
            }

            return preferred;
        }
    }
}
