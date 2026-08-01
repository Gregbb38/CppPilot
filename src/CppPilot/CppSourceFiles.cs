using System;
using System.Collections.Generic;
using System.IO;

namespace CppPilot
{
    internal static class CppSourceFiles
    {
        private static readonly HashSet<string> Extensions =
            new HashSet<string>(
                new[]
                {
                    ".c", ".cc", ".cpp", ".cxx", ".h", ".hh", ".hpp", ".hxx",
                    ".inl", ".ixx", ".cppm"
                },
                StringComparer.OrdinalIgnoreCase);

        public static bool IsSourcePath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            try
            {
                return Extensions.Contains(Path.GetExtension(path));
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is NotSupportedException
                || exception is PathTooLongException)
            {
                return false;
            }
        }
    }
}
