using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CppPilot
{
    // One review finding split into the parts shown on its card.
    internal sealed class ReviewFinding
    {
        public ReviewFinding(string priority, string title, string location, string explanation)
        {
            Priority = priority;
            Title = title;
            Location = location;
            Explanation = explanation;
        }

        public string Priority { get; }

        public string Title { get; }

        // The location marker as written in the review, or empty.
        public string Location { get; }

        public string Explanation { get; }
    }

    internal static class ReviewFindings
    {
        internal static readonly Regex LocationMarker = new Regex(
            @"\[\[(?<file>[^|\]]+)\|(?<line>\d+)\|(?<column>\d+)\]\]",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        internal static readonly Regex FileLine = new Regex(
            @"`?(?<file>(?:[A-Za-z]:[\\/])?[^`""'<>\[\]\(\)\{\}\s:]+?\.[A-Za-z0-9_+-]{1,12}):(?<line>\d+)(?::(?<column>\d+))?(?:-(?<endLine>\d+))?`?",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex FindingStart = new Regex(
            @"^\s*(?:[-*]\s+|\d+[.)]\s+|#{1,6}\s+)?(?:\*\*)?\[?P[0-3]\]?",
            RegexOptions.Compiled
                | RegexOptions.CultureInvariant
                | RegexOptions.IgnoreCase);

        // A bullet such as "- [P2] Title — [[file|76|1]]: explanation", with or without bold.
        // Claude may write each finding as a heading, "### [P1] Title — `file:6`", with the
        // explanation in the following paragraphs.
        private static readonly Regex FindingBullet = new Regex(
            @"^\s*(?:[-*]|#{1,6})\s+(?:\*\*)?\[(?<priority>P[0-3])\](?:\*\*)?\s*(?<rest>.+)$",
            RegexOptions.Compiled
                | RegexOptions.CultureInvariant
                | RegexOptions.IgnoreCase);

        // A Markdown link, which the AI may use to write a location: [file:6](D:/repo/file:6).
        private static readonly Regex MarkdownLink = new Regex(
            @"\[(?<text>[^\[\]\r\n]+)\]\((?<target>[^()\s]+)\)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly char[] TitleTrailers = { ' ', '-', ':', ',', '.', '(', '—', '–' };
        private static readonly char[] ExplanationLeaders = { ' ', '-', ':', ',', ')', '.', '—', '–' };

        public static bool HasFindings(string review)
        {
            return NormalizeNewLines(review)
                .Split('\n')
                .Any(line => FindingStart.IsMatch(line));
        }

        // English label of a review priority, translated by the caller.
        internal static string DescribePriority(string priority)
        {
            switch (priority)
            {
                case "P0":
                    return "Critical";
                case "P1":
                    return "High";
                case "P2":
                    return "Medium";
                default:
                    return "Low";
            }
        }

        internal static bool TryParse(string line, out ReviewFinding? finding)
        {
            finding = null;
            var bullet = FindingBullet.Match(line ?? string.Empty);
            if (!bullet.Success)
            {
                return false;
            }

            var rest = UnwrapLocationLinks(bullet.Groups["rest"].Value.Trim());
            var marker = LocationMarker.Match(rest);
            var fileLine = FileLine.Match(rest);
            var location = marker.Success && (!fileLine.Success || marker.Index <= fileLine.Index)
                ? marker
                : fileLine.Success ? fileLine : null;
            string title;
            string explanation;
            if (location != null)
            {
                title = rest.Substring(0, location.Index)
                    .Replace("**", string.Empty).TrimEnd(TitleTrailers).Trim();
                explanation = rest.Substring(location.Index + location.Length)
                    .TrimStart(ExplanationLeaders).Trim();
                if (title.Length == 0)
                {
                    // File reviews often put the location before a bold title.
                    SplitTitleAndExplanation(explanation, out title, out explanation);
                }
            }
            else
            {
                SplitTitleAndExplanation(rest, out title, out explanation);
            }

            title = title.Replace("**", string.Empty).TrimEnd(TitleTrailers).Trim();
            if (title.Length == 0)
            {
                return false;
            }

            finding = new ReviewFinding(
                bullet.Groups["priority"].Value.ToUpperInvariant(),
                title,
                location?.Value ?? string.Empty,
                explanation.TrimStart(ExplanationLeaders).Trim());
            return true;
        }

        // Keeps only the location of a Markdown link that points to a file and line, so that the
        // link is read as the finding's location rather than split into title and explanation.
        private static string UnwrapLocationLinks(string text)
        {
            return MarkdownLink.Replace(text, link =>
            {
                var label = link.Groups["text"].Value.Trim('`', ' ');
                var target = link.Groups["target"].Value;
                if (FileLine.IsMatch(label))
                {
                    return label;
                }

                return FileLine.IsMatch(target) ? target : link.Value;
            });
        }

        private static void SplitTitleAndExplanation(string text, out string title, out string explanation)
        {
            if (text.StartsWith("**", System.StringComparison.Ordinal))
            {
                var boldEnd = text.IndexOf("**", 2, System.StringComparison.Ordinal);
                if (boldEnd > 2)
                {
                    title = text.Substring(2, boldEnd - 2);
                    explanation = text.Substring(boldEnd + 2);
                    return;
                }
            }

            // Without explicit title formatting, use the first sentence.
            var end = text.IndexOf(". ", System.StringComparison.Ordinal);
            title = end < 0 ? text : text.Substring(0, end);
            explanation = end < 0 ? string.Empty : text.Substring(end + 1);
        }

        // Break long explanations at sentence boundaries without splitting inline code.
        internal static IEnumerable<string> SplitExplanation(string explanation)
        {
            var start = 0;
            var inCode = false;
            for (var index = 0; index < explanation.Length; index++)
            {
                if (explanation[index] == '`')
                {
                    inCode = !inCode;
                }

                if (inCode || index - start < 180
                    || (explanation[index] != '.' && explanation[index] != '!'
                        && explanation[index] != '?')
                    || index + 1 >= explanation.Length
                    || !char.IsWhiteSpace(explanation[index + 1]))
                {
                    continue;
                }

                var next = index + 1;
                while (next < explanation.Length && char.IsWhiteSpace(explanation[next]))
                {
                    next++;
                }

                if (next < explanation.Length && char.IsUpper(explanation[next]))
                {
                    yield return explanation.Substring(start, index - start + 1).Trim();
                    start = next;
                    index = next - 1;
                }
            }

            var remaining = explanation.Substring(start).Trim();
            if (remaining.Length > 0)
            {
                yield return remaining;
            }
        }

        private static string NormalizeNewLines(string value)
        {
            return (value ?? string.Empty)
                .Replace("\r\n", "\n")
                .Replace('\r', '\n');
        }
    }
}
