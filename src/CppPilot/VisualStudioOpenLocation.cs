using System;
using System.Collections.Generic;
using System.IO;

namespace CppPilot
{
    // Files CppPilot may show in the editor, for open_location and Open location on build cards.
    internal static class VisualStudioOpenLocation
    {
        internal static readonly HashSet<string> BinaryExtensions = new HashSet<string>(
            new[] { ".exe", ".dll", ".lib", ".obj", ".pdb", ".ilk", ".exp", ".pch", ".idb", ".res" },
            StringComparer.OrdinalIgnoreCase);

        // Opening these could load a solution or a project instead of showing text.
        private static readonly HashSet<string> SolutionAndProjectExtensions = new HashSet<string>(
            new[] { ".sln", ".slnx", ".slnf", ".vcxproj", ".vcproj", ".vcxitems", ".csproj", ".vbproj", ".fsproj", ".shproj" },
            StringComparer.OrdinalIgnoreCase);

        // Returns why path cannot be opened, or null.
        internal static string? Validate(string path)
        {
            string extension;
            try
            {
                if (!Path.IsPathRooted(path))
                {
                    return "Use the absolute path of the file to open.";
                }
                extension = Path.GetExtension(path);
            }
            catch (ArgumentException)
            {
                return "The path is not valid.";
            }
            if (BinaryExtensions.Contains(extension))
            {
                return "Binary files such as " + extension + " cannot be shown in the editor.";
            }
            if (SolutionAndProjectExtensions.Contains(extension))
            {
                return "Solution and project files are not opened, as this could reload them; read them from disk instead.";
            }
            return null;
        }

        // Keeps the requested position inside the document.
        internal static (int Line, int Column) Clamp(int? line, int? column, int lineCount, Func<int, int> lineLength)
        {
            var clampedLine = Math.Min(Math.Max(1, line ?? 1), Math.Max(1, lineCount));
            var clampedColumn = Math.Min(Math.Max(1, column ?? 1), lineLength(clampedLine) + 1);
            return (clampedLine, clampedColumn);
        }
    }
}
