using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace CppPilot
{
    // Finds the file a location names: a full path, a path relative to the workspace, or, as the
    // AI often writes it, a file name alone or a path relative to some folder of the repository.
    internal static class SourceFileLocator
    {
        internal const int MaximumDirectories = 20000;

        // Build outputs, package caches, and tool folders hold copies, never the source to open.
        private static readonly HashSet<string> SkippedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bin", "obj", "Debug", "Release", "x64", "Win32", "ARM64", "ipch", "packages", "node_modules"
        };

        // The path as the location writes it, with Windows separators, or null when it cannot name a file.
        internal static string? Normalize(string path)
        {
            path = path.Trim().Trim('"').Replace('/', '\\');
            return path.Length == 0 || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || path.EndsWith("\\", StringComparison.Ordinal)
                ? null
                : path;
        }

        // The file found without walking the repository: the path itself, the path in the
        // workspace, or the file Visual Studio finds in the solution under that name.
        internal static string? Resolve(string path, string? workingDirectory, Func<string, string?> findInSolution)
        {
            if (Path.IsPathRooted(path))
            {
                return File.Exists(path) ? Path.GetFullPath(path) : null;
            }

            if (!string.IsNullOrEmpty(workingDirectory))
            {
                var candidate = Path.GetFullPath(Path.Combine(workingDirectory, path));
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            var fromSolution = findInSolution(path);
            return fromSolution != null && File.Exists(fromSolution) && EndsWithPath(fromSolution, path)
                ? Path.GetFullPath(fromSolution)
                : null;
        }

        // The shallowest folder of the workspace that holds the path, skipping build outputs and
        // hidden folders, within a bounded number of folders.
        internal static string? Search(string root, string path, CancellationToken cancellationToken)
        {
            if (Path.IsPathRooted(path) || path.StartsWith("..", StringComparison.Ordinal) || !Directory.Exists(root))
            {
                return null;
            }

            var pending = new Queue<string>();
            pending.Enqueue(root);
            var visited = 0;
            while (pending.Count > 0 && visited++ < MaximumDirectories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var directory = pending.Dequeue();
                var candidate = Path.Combine(directory, path);
                if (File.Exists(candidate))
                {
                    return Path.GetFullPath(candidate);
                }

                try
                {
                    foreach (var child in Directory.EnumerateDirectories(directory))
                    {
                        var name = Path.GetFileName(child);
                        if (!name.StartsWith(".", StringComparison.Ordinal) && !SkippedDirectories.Contains(name)
                            && (File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
                        {
                            pending.Enqueue(child);
                        }
                    }
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    // A folder that cannot be read is skipped.
                }
            }

            return null;
        }

        private static bool EndsWithPath(string fullPath, string path)
        {
            while (path.StartsWith(".\\", StringComparison.Ordinal))
            {
                path = path.Substring(2);
            }

            return fullPath.EndsWith("\\" + path, StringComparison.OrdinalIgnoreCase);
        }
    }
}
