using System;
using System.IO;

namespace CppPilot
{
    // The code a user selected in the editor, normalized for an AI CLI request.
    internal sealed class EditorSelection
    {
        internal const int MaximumLines = 400;
        internal const int MaximumCharacters = 40_000;

        private EditorSelection(string filePath, string text, int startLine, int endLine)
        {
            FilePath = filePath;
            Text = text;
            StartLine = startLine;
            EndLine = endLine;
        }

        public string FilePath { get; }

        public string Text { get; }

        public int StartLine { get; }

        public int EndLine { get; }

        public int LineCount => EndLine - StartLine + 1;

        // An empty selection stands for the caret's line. A selection that ends at the start of
        // a line, as a full-line selection does, does not include that line.
        internal static EditorSelection Create(
            string filePath,
            string selectedText,
            int topLine,
            int bottomLine,
            int bottomLineCharacterOffset,
            string caretLineText)
        {
            var text = Normalize(selectedText);
            if (text.Trim().Length == 0)
            {
                return new EditorSelection(filePath, Normalize(caretLineText), topLine, topLine);
            }

            var endLine = bottomLine > topLine && bottomLineCharacterOffset <= 1
                ? bottomLine - 1
                : bottomLine;
            return new EditorSelection(filePath, text, topLine, endLine);
        }

        internal bool IsTooLarge => LineCount > MaximumLines || Text.Length > MaximumCharacters;

        internal bool IsEmpty => Text.Trim().Length == 0;

        // Repository-relative with forward slashes when the file is inside the workspace.
        internal string GetDisplayPath(string? workspace)
        {
            if (!string.IsNullOrWhiteSpace(workspace))
            {
                try
                {
                    var root = Path.GetFullPath(workspace!).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                    var file = Path.GetFullPath(FilePath);
                    if (file.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    {
                        return file.Substring(root.Length).Replace('\\', '/');
                    }
                }
                catch (Exception exception) when (
                    exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException)
                {
                    // Fall back to the path Visual Studio reported.
                }
            }

            return FilePath;
        }

        private static string Normalize(string? text)
        {
            return (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
        }
    }
}
