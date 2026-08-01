using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace CppPilot
{
    internal static class ReviewFindings
    {
        private static readonly Regex FindingStart = new Regex(
            @"^\s*(?:[-*]\s+|\d+[.)]\s+)?(?:\*\*)?\[?P[0-3]\]?",
            RegexOptions.Compiled
                | RegexOptions.CultureInvariant
                | RegexOptions.IgnoreCase);

        public static bool HasFindings(string review)
        {
            return NormalizeNewLines(review)
                .Split('\n')
                .Any(line => FindingStart.IsMatch(line));
        }

        private static string NormalizeNewLines(string value)
        {
            return (value ?? string.Empty)
                .Replace("\r\n", "\n")
                .Replace('\r', '\n');
        }
    }
}
