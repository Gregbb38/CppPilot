using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CppPilot
{
    // Markdown tables shown as aligned columns: the result and chat views have no table layout,
    // and raw "| a | b |" lines are hard to read.
    internal static class MarkdownTables
    {
        private static readonly Regex Separator = new Regex(
            @"^\s*\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)*\|?\s*$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        // The number of lines starting at index that form a table, or 0.
        internal static int Measure(IReadOnlyList<string> lines, int index)
        {
            if (index + 1 >= lines.Count || !IsRow(lines[index])
                || !Separator.IsMatch(lines[index + 1]) || !lines[index + 1].Contains("|"))
            {
                return 0;
            }

            var end = index + 2;
            while (end < lines.Count && IsRow(lines[end]))
            {
                end++;
            }
            return end - index;
        }

        // The header line, then an underline, then one line per row, with padded columns.
        internal static IReadOnlyList<string> Format(IReadOnlyList<string> tableLines)
        {
            var rows = tableLines
                .Where((_, index) => index != 1)
                .Select(SplitCells)
                .ToList();
            var columns = rows[0].Count;
            foreach (var row in rows)
            {
                while (row.Count < columns)
                {
                    row.Add(string.Empty);
                }
            }

            var widths = Enumerable.Range(0, columns)
                .Select(column => rows.Max(row => row[column].Length))
                .ToArray();
            var result = new List<string> { Join(rows[0], widths) };
            result.Add(string.Join("  ", widths.Select(width => new string('─', Math.Max(1, width)))));
            result.AddRange(rows.Skip(1).Select(row => Join(row, widths)));
            return result;
        }

        private static bool IsRow(string line)
        {
            var trimmed = line.Trim();
            return trimmed.StartsWith("|", StringComparison.Ordinal) && trimmed.Count(character => character == '|') >= 2;
        }

        // Splits on '|' outside inline code and removes emphasis and code markers.
        private static List<string> SplitCells(string line)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("|", StringComparison.Ordinal))
            {
                trimmed = trimmed.Substring(1);
            }
            if (trimmed.EndsWith("|", StringComparison.Ordinal) && !trimmed.EndsWith("\\|", StringComparison.Ordinal))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 1);
            }

            var cells = new List<string>();
            var cell = new StringBuilder();
            var inCode = false;
            for (var index = 0; index < trimmed.Length; index++)
            {
                var character = trimmed[index];
                if (character == '\\' && index + 1 < trimmed.Length && trimmed[index + 1] == '|')
                {
                    cell.Append('|');
                    index++;
                    continue;
                }
                if (character == '`')
                {
                    inCode = !inCode;
                    continue;
                }
                if (character == '|' && !inCode)
                {
                    cells.Add(Clean(cell.ToString()));
                    cell.Clear();
                    continue;
                }
                cell.Append(character);
            }
            cells.Add(Clean(cell.ToString()));
            return cells;
        }

        private static string Clean(string cell)
        {
            return cell.Replace("**", string.Empty).Replace("__", string.Empty).Trim();
        }

        private static string Join(IReadOnlyList<string> row, int[] widths)
        {
            return string.Join("  ", row.Select((cell, column) => cell.PadRight(widths[column]))).TrimEnd();
        }
    }
}
