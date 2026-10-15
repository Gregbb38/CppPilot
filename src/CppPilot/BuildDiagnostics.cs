using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CppPilot
{
    public sealed class BuildDiagnostic
    {
        public BuildDiagnostic(
            string filePath,
            int line,
            int column,
            string code,
            string message,
            string rawLine)
        {
            FilePath = filePath;
            Line = line;
            Column = column;
            Code = code;
            Message = message;
            RawLine = rawLine;
        }

        public string FilePath { get; }
        public int Line { get; }
        public int Column { get; }
        public string Code { get; }
        public string Message { get; }
        public string RawLine { get; }

        public string Location => Path.GetFileName(FilePath)
            + " (" + Line + (Column > 0 ? "," + Column : string.Empty) + ")";
    }

    internal static class BuildDiagnostics
    {
        private const int ContextLines = 2;
        private const int MaxCharacters = 30_000;

        private static readonly Regex DiagnosticPattern = new Regex(
            @"(?ix)
              \b(?:fatal\s+)?error\s+(?:C|LNK|MSB)\d{4,5}\b
              |
              \b(?:C|LNK|MSB)\d{4,5}\s*:\s*(?:fatal\s+)?error\b
              |
              \berror\s*:\s",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex WarningPattern = new Regex(
            @"\bwarning\s+(?:C|LNK|MSB)\d{4,5}\b",
            RegexOptions.Compiled
            | RegexOptions.CultureInvariant
            | RegexOptions.IgnoreCase);

        private static readonly Regex BuildSummaryPattern = new Regex(
            @"^\s*={5,}.*\b(?:build|rebuild|compilation|g.n.ration)\s*:",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private static readonly Regex NavigableDiagnosticPattern = new Regex(
            @"^\s*(?:\d+>)?(?<file>.+?)"
            + @"\((?<line>\d+)(?:,(?<column>\d+))?\)"
            + @"\s*:\s*(?:fatal\s+)?error\s+"
            + @"(?<code>(?:C|LNK|MSB)\d{4,5})\s*:\s*(?<message>.+)$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private static readonly Regex NavigableWarningPattern = new Regex(
            @"^\s*(?:\d+>)?(?<file>.+?)"
            + @"\((?<line>\d+)(?:,(?<column>\d+))?\)"
            + @"\s*:\s*warning\s+"
            + @"(?<code>(?:C|LNK|MSB)\d{4,5})\s*:\s*(?<message>.+)$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        // Linker and MSBuild diagnostics name a file without a line: "main.obj : error LNK2019: ...".
        private static readonly Regex FileLevelDiagnosticPattern = new Regex(
            @"^\s*(?:\d+>)?(?<file>.+?)\s+:\s+(?:fatal\s+)?(?:error|warning)\s+"
            + @"(?<code>(?:C|LNK|MSB)\d{4,5})\s*:\s*(?<message>.+?)(?:\s+\[[^\]]+\])?\s*$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private static readonly Regex DiagnosticCodePattern = new Regex(
            @"\b(?<code>(?:C|LNK|MSB)\d{4,5})\b",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private static readonly Regex ProjectSuffixPattern = new Regex(
            @"\[(?<project>[^\]]+\.(?:vcxproj|sln))\]\s*$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        public static string Extract(string buildOutput)
        {
            return ExtractMatching(buildOutput, DiagnosticPattern);
        }

        public static string ExtractWarnings(string buildOutput)
        {
            return ExtractMatching(buildOutput, WarningPattern);
        }

        private static string ExtractMatching(string buildOutput, Regex pattern)
        {
            if (string.IsNullOrWhiteSpace(buildOutput))
            {
                return string.Empty;
            }

            var lines = buildOutput
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n');

            var sectionStart = FindLatestBuildSectionStart(lines);
            var indexes = new SortedSet<int>();
            for (var index = sectionStart; index < lines.Length; index++)
            {
                if (!pattern.IsMatch(lines[index]))
                {
                    continue;
                }

                var start = Math.Max(sectionStart, index - ContextLines);
                var end = Math.Min(lines.Length - 1, index + ContextLines);
                for (var contextIndex = start; contextIndex <= end; contextIndex++)
                {
                    indexes.Add(contextIndex);
                }
            }

            var extracted = indexes.Count == 0
                ? string.Empty
                : string.Join(Environment.NewLine, indexes.Select(index => lines[index]));

            if (extracted.Length <= MaxCharacters)
            {
                return extracted;
            }

            return extracted.Substring(0, MaxCharacters)
                + Environment.NewLine
                + "[Output truncated by CppPilot]";
        }

        public static IReadOnlyList<BuildDiagnostic> ParseNavigable(string buildOutput)
        {
            return ParseNavigable(buildOutput, NavigableDiagnosticPattern);
        }

        public static IReadOnlyList<BuildDiagnostic> ParseNavigableWarnings(string buildOutput)
        {
            return ParseNavigable(buildOutput, NavigableWarningPattern);
        }

        // Line 1, column 1: the position Visual Studio's Error List reports for these diagnostics.
        internal static IReadOnlyList<BuildDiagnostic> ParseFileLevelDiagnostics(string buildOutput)
        {
            if (string.IsNullOrWhiteSpace(buildOutput))
            {
                return Array.Empty<BuildDiagnostic>();
            }

            var lines = buildOutput
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n');
            var diagnostics = new List<BuildDiagnostic>();
            for (var index = FindLatestBuildSectionStart(lines); index < lines.Length; index++)
            {
                var match = FileLevelDiagnosticPattern.Match(lines[index]);
                if (match.Success)
                {
                    diagnostics.Add(new BuildDiagnostic(
                        match.Groups["file"].Value.Trim(),
                        1,
                        1,
                        match.Groups["code"].Value.ToUpperInvariant(),
                        match.Groups["message"].Value.Trim(),
                        lines[index].Trim()));
                }
            }

            return diagnostics;
        }

        internal static IReadOnlyList<BuildDiagnostic> ParseErrors(string buildOutput)
        {
            var diagnostics = ParseNavigable(buildOutput).ToList();
            if (string.IsNullOrWhiteSpace(buildOutput))
            {
                return diagnostics;
            }

            var lines = buildOutput
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n');
            var sectionStart = FindLatestBuildSectionStart(lines);
            var rawLines = new HashSet<string>(
                diagnostics.Select(diagnostic => diagnostic.RawLine.Trim()),
                StringComparer.OrdinalIgnoreCase);
            for (var index = sectionStart; index < lines.Length; index++)
            {
                var rawLine = lines[index].Trim();
                if (!DiagnosticPattern.IsMatch(rawLine) || rawLines.Contains(rawLine))
                {
                    continue;
                }

                var codeMatch = DiagnosticCodePattern.Match(rawLine);
                var projectMatch = ProjectSuffixPattern.Match(rawLine);
                diagnostics.Add(new BuildDiagnostic(
                    projectMatch.Success
                        ? projectMatch.Groups["project"].Value.Trim()
                        : "Build output",
                    1,
                    1,
                    codeMatch.Success ? codeMatch.Groups["code"].Value : "BUILD",
                    rawLine,
                    rawLine));
                rawLines.Add(rawLine);
            }

            return diagnostics;
        }

        private static IReadOnlyList<BuildDiagnostic> ParseNavigable(
            string buildOutput,
            Regex pattern)
        {
            if (string.IsNullOrWhiteSpace(buildOutput))
            {
                return Array.Empty<BuildDiagnostic>();
            }

            var lines = buildOutput
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n');
            var sectionStart = FindLatestBuildSectionStart(lines);
            var diagnostics = new List<BuildDiagnostic>();
            for (var index = sectionStart; index < lines.Length; index++)
            {
                var match = pattern.Match(lines[index]);
                if (!match.Success
                    || !int.TryParse(match.Groups["line"].Value, out var line))
                {
                    continue;
                }

                _ = int.TryParse(match.Groups["column"].Value, out var column);
                diagnostics.Add(new BuildDiagnostic(
                    match.Groups["file"].Value.Trim(),
                    line,
                    column,
                    match.Groups["code"].Value,
                    match.Groups["message"].Value.Trim(),
                    lines[index]));
            }

            return diagnostics;
        }

        private static int FindLatestBuildSectionStart(string[] lines)
        {
            var previousSummary = -1;
            var lastSummary = -1;
            for (var index = 0; index < lines.Length; index++)
            {
                if (!BuildSummaryPattern.IsMatch(lines[index]))
                {
                    continue;
                }

                previousSummary = lastSummary;
                lastSummary = index;
            }

            return previousSummary >= 0 ? previousSummary + 1 : 0;
        }
    }
}
