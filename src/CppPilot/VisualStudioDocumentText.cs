using System;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    // Editor text for document_active and document_text: what the user sees, saved or not.
    internal static class VisualStudioDocumentText
    {
        internal const int MaximumLines = 2000;
        internal const int MaximumCharacters = 200_000;
        internal const int MaximumSelectionCharacters = 20_000;

        // readLines(first, last) returns the editor text of lines first..last, inclusive.
        internal static JObject Create(string path, bool saved, int lineCount, int? startLine, int? endLine,
            Func<int, int, string> readLines)
        {
            lineCount = Math.Max(1, lineCount);
            var first = startLine ?? 1;
            if (first > lineCount)
            {
                throw VisualStudioToolError.Mark(new ArgumentException(
                    "startLine is after the end of the document, which has " + lineCount + " lines."));
            }

            var last = Math.Min(endLine ?? lineCount, lineCount);
            var truncated = false;
            if (last - first + 1 > MaximumLines)
            {
                last = first + MaximumLines - 1;
                truncated = true;
            }

            var text = readLines(first, last);
            if (text.Length > MaximumCharacters)
            {
                text = text.Substring(0, MaximumCharacters);
                truncated = true;
            }

            var result = new JObject
            {
                ["path"] = path,
                ["saved"] = saved,
                ["lineCount"] = lineCount,
                ["startLine"] = first,
                ["endLine"] = last,
                ["text"] = text,
                ["truncated"] = truncated
            };
            if (truncated && last < lineCount)
            {
                result["nextStartLine"] = last + 1;
            }
            return result;
        }

        internal static JObject Selection(int startLine, int startColumn, int endLine, int endColumn, string text)
        {
            var truncated = text.Length > MaximumSelectionCharacters;
            return new JObject
            {
                ["startLine"] = startLine,
                ["startColumn"] = startColumn,
                ["endLine"] = endLine,
                ["endColumn"] = endColumn,
                ["text"] = truncated ? text.Substring(0, MaximumSelectionCharacters) : text,
                ["truncated"] = truncated
            };
        }
    }
}
