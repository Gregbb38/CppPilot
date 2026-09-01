using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot
{
    internal sealed class GitCli
    {
        private const int MaximumGitOutputCharacters = 8 * 1024 * 1024;
        private const int MaximumGitErrorCharacters = 256 * 1024;
        private const long MaximumUntrackedSourceBytes = 4 * 1024 * 1024;

        public async Task<string> GetRepositoryRootAsync(
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            return await RunRequiredAsync(
                "rev-parse --show-toplevel",
                workingDirectory,
                cancellationToken);
        }

        public async Task<string> GetCurrentBranchAsync(
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            var branch = await RunRequiredAsync(
                "branch --show-current",
                workingDirectory,
                cancellationToken);
            return string.IsNullOrWhiteSpace(branch) ? "Detached HEAD" : branch;
        }

        public async Task<GitBranchContext> DetectBranchContextAsync(
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            var repositoryRoot = await RunRequiredAsync(
                "rev-parse --show-toplevel",
                workingDirectory,
                cancellationToken);
            var currentBranch = await RunRequiredAsync(
                "branch --show-current",
                repositoryRoot,
                cancellationToken);
            if (string.IsNullOrWhiteSpace(currentBranch))
            {
                throw new InvalidOperationException(
                    "CppPilot cannot review a branch while Git is in detached HEAD state.");
            }

            var configuredBase = await TryRunAsync(
                "config --get cpppilot.baseBranch",
                repositoryRoot,
                cancellationToken);
            if (configuredBase != null
                && configuredBase.Trim().Length > 0
                && !IsCurrentBranch(configuredBase, currentBranch))
            {
                var configuredCommit = await TryRunAsync(
                    "rev-parse --verify --quiet "
                        + QuoteArgument(configuredBase + "^{commit}"),
                    repositoryRoot,
                    cancellationToken);
                if (!string.IsNullOrWhiteSpace(configuredCommit))
                {
                    return new GitBranchContext(
                        currentBranch,
                        configuredBase.Trim());
                }
            }

            var refs = await RunRequiredAsync(
                "for-each-ref --sort=-committerdate "
                    + "--format=\"%(refname)%09%(refname:short)%09%(objectname)\" "
                    + "refs/heads refs/remotes",
                repositoryRoot,
                cancellationToken);
            var distances = new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase);
            ParentBranchCandidate? best = null;
            foreach (var line in refs
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n'))
            {
                var fields = line.Split('\t');
                if (fields.Length < 3)
                {
                    continue;
                }

                var fullName = fields[0].Trim();
                var shortName = fields[1].Trim();
                var tipCommit = fields[2].Trim();
                if (shortName.Length == 0
                    || tipCommit.Length == 0
                    || fullName.EndsWith("/HEAD", StringComparison.OrdinalIgnoreCase)
                    || IsCurrentBranchRef(fullName, shortName, currentBranch))
                {
                    continue;
                }

                var mergeBaseText = await TryRunAsync(
                    "merge-base HEAD " + QuoteArgument(shortName),
                    repositoryRoot,
                    cancellationToken);
                if (mergeBaseText == null || mergeBaseText.Trim().Length == 0)
                {
                    continue;
                }

                var mergeBase = mergeBaseText.Trim();
                if (!distances.TryGetValue(mergeBase, out var distance))
                {
                    var countText = await TryRunAsync(
                        "rev-list --count "
                            + QuoteArgument(mergeBase + "..HEAD"),
                        repositoryRoot,
                        cancellationToken);
                    if (!int.TryParse(countText, out distance))
                    {
                        continue;
                    }

                    distances[mergeBase] = distance;
                }

                if (distance <= 0)
                {
                    continue;
                }

                var candidate = new ParentBranchCandidate(
                    shortName,
                    distance,
                    string.Equals(
                        mergeBase,
                        tipCommit,
                        StringComparison.OrdinalIgnoreCase),
                    fullName.StartsWith(
                        "refs/remotes/",
                        StringComparison.OrdinalIgnoreCase));
                if (best == null || candidate.IsBetterThan(best))
                {
                    best = candidate;
                }
            }

            if (best != null)
            {
                return new GitBranchContext(currentBranch, best.Name);
            }

            throw new InvalidOperationException(
                "CppPilot could not detect a parent branch from the Git graph. "
                + "Configure it explicitly for this repository with: "
                + "git config cpppilot.baseBranch <branch>");
        }

        public async Task<string> GetBranchDiffAsync(
            string baseBranch,
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(baseBranch))
            {
                throw new ArgumentException("A base branch is required.", nameof(baseBranch));
            }

            return await RunRequiredAsync(
                "-c core.quotePath=false diff --no-ext-diff --find-renames --unified=0 "
                    + QuoteArgument(baseBranch + "...HEAD")
                    + " --",
                workingDirectory,
                cancellationToken);
        }

        public async Task<GitFileReviewContext> GetFileReviewContextAsync(
            string filePath,
            string workingDirectory,
            bool includeChanges,
            CancellationToken cancellationToken)
        {
            var repositoryRoot = await RunRequiredAsync(
                "rev-parse --show-toplevel",
                workingDirectory,
                cancellationToken);
            var root = Path.GetFullPath(repositoryRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullPath = Path.GetFullPath(filePath);
            if (!fullPath.StartsWith(
                    root + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "The active file is outside the current Git repository.");
            }

            var relativePath = fullPath
                .Substring(root.Length + 1)
                .Replace('\\', '/');
            if (!includeChanges)
            {
                return new GitFileReviewContext(root, relativePath, string.Empty);
            }

            var diff = await RunRequiredAsync(
                "-c core.quotePath=false diff --no-ext-diff --find-renames --unified=0 "
                    + "HEAD -- "
                    + QuoteArgument(relativePath),
                root,
                cancellationToken);
            if (diff.Length == 0)
            {
                var status = await TryRunAsync(
                    "status --porcelain --untracked-files=all -- "
                        + QuoteArgument(relativePath),
                    root,
                    cancellationToken);
                if (status != null
                    && status.StartsWith("??", StringComparison.Ordinal))
                {
                    diff = CreateUntrackedFilePatch(fullPath, relativePath);
                }
            }

            return new GitFileReviewContext(root, relativePath, diff);
        }

        private static bool IsCurrentBranch(string candidate, string currentBranch)
        {
            return string.Equals(candidate, currentBranch, StringComparison.OrdinalIgnoreCase)
                || candidate.EndsWith(
                    "/" + currentBranch,
                    StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsCurrentBranchRef(
            string fullName,
            string shortName,
            string currentBranch)
        {
            if (string.Equals(
                fullName,
                "refs/heads/" + currentBranch,
                StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return fullName.StartsWith(
                    "refs/remotes/",
                    StringComparison.OrdinalIgnoreCase)
                && shortName.EndsWith(
                    "/" + currentBranch,
                    StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<string> RunRequiredAsync(
            string arguments,
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            var result = await RunAsync(arguments, workingDirectory, cancellationToken);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    string.IsNullOrWhiteSpace(result.Error)
                        ? "Git command failed: git " + arguments
                        : result.Error);
            }

            return result.Output.Trim();
        }

        private static async Task<string?> TryRunAsync(
            string arguments,
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            var result = await RunAsync(arguments, workingDirectory, cancellationToken);
            return result.ExitCode == 0 ? result.Output.Trim() : null;
        }

        private static async Task<GitResult> RunAsync(
            string arguments,
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "git.exe",
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using (var process = new Process { StartInfo = startInfo })
            {
                try
                {
                    process.Start();
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException(
                        "CppPilot could not start Git. Ensure git.exe is available in PATH.",
                        exception);
                }

                var outputTask = ReadLimitedAsync(
                    process.StandardOutput,
                    MaximumGitOutputCharacters);
                var errorTask = ReadLimitedAsync(
                    process.StandardError,
                    MaximumGitErrorCharacters);
                using (cancellationToken.Register(() => TryKill(process)))
                {
                    await Task.Run(() => process.WaitForExit(), cancellationToken);
                }

                var output = await outputTask;
                var error = await errorTask;
                cancellationToken.ThrowIfCancellationRequested();
                if (output.WasTruncated)
                {
                    throw new InvalidOperationException(
                        "CppPilot stopped the Git operation because its output exceeded 8 MB. "
                            + "Narrow the review scope and try again.");
                }

                var errorText = error.Text.Trim();
                if (error.WasTruncated)
                {
                    errorText += Environment.NewLine
                        + "[Earlier Git error output omitted by CppPilot]";
                }

                return new GitResult(process.ExitCode, output.Text, errorText);
            }
        }

        private static async Task<LimitedText> ReadLimitedAsync(
            StreamReader reader,
            int maximumCharacters)
        {
            var builder = new StringBuilder(Math.Min(maximumCharacters, 64 * 1024));
            var buffer = new char[8192];
            var wasTruncated = false;
            int read;
            while ((read = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
            {
                var remaining = maximumCharacters - builder.Length;
                if (remaining > 0)
                {
                    builder.Append(buffer, 0, Math.Min(read, remaining));
                }

                if (read > remaining)
                {
                    wasTruncated = true;
                }
            }

            return new LimitedText(builder.ToString(), wasTruncated);
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string CreateUntrackedFilePatch(
            string fullPath,
            string relativePath)
        {
            if (new FileInfo(fullPath).Length > MaximumUntrackedSourceBytes)
            {
                throw new InvalidOperationException(
                    "CppPilot cannot review this untracked file because it exceeds 4 MB.");
            }

            var bytes = File.ReadAllBytes(fullPath);
            if (Array.IndexOf(bytes, (byte)0) >= 0)
            {
                throw new InvalidOperationException(
                    "CppPilot cannot review an untracked binary file as source text.");
            }

            var lines = File.ReadAllLines(fullPath);
            var patch = new StringBuilder()
                .Append("diff --git a/").Append(relativePath)
                .Append(" b/").AppendLine(relativePath)
                .AppendLine("new file mode 100644")
                .AppendLine("--- /dev/null")
                .Append("+++ b/").AppendLine(relativePath);
            if (lines.Length > 0)
            {
                patch.Append("@@ -0,0 +1,")
                    .Append(lines.Length)
                    .AppendLine(" @@");
                foreach (var line in lines)
                {
                    patch.Append('+').AppendLine(line);
                }
            }

            return patch.ToString().TrimEnd();
        }

        private static void TryKill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (InvalidOperationException)
            {
            }
        }

        private sealed class GitResult
        {
            public GitResult(int exitCode, string output, string error)
            {
                ExitCode = exitCode;
                Output = output;
                Error = error;
            }

            public int ExitCode { get; }
            public string Output { get; }
            public string Error { get; }
        }

        private sealed class LimitedText
        {
            public LimitedText(string text, bool wasTruncated)
            {
                Text = text;
                WasTruncated = wasTruncated;
            }

            public string Text { get; }
            public bool WasTruncated { get; }
        }

        private sealed class ParentBranchCandidate
        {
            public ParentBranchCandidate(
                string name,
                int distance,
                bool tipIsAncestor,
                bool isRemote)
            {
                Name = name;
                Distance = distance;
                TipIsAncestor = tipIsAncestor;
                IsRemote = isRemote;
            }

            public string Name { get; }
            public int Distance { get; }
            public bool TipIsAncestor { get; }
            public bool IsRemote { get; }

            public bool IsBetterThan(ParentBranchCandidate other)
            {
                if (Distance != other.Distance)
                {
                    return Distance < other.Distance;
                }

                if (TipIsAncestor != other.TipIsAncestor)
                {
                    return TipIsAncestor;
                }

                return IsRemote != other.IsRemote && !IsRemote;
            }
        }
    }

    internal sealed class GitBranchContext
    {
        public GitBranchContext(string currentBranch, string baseBranch)
        {
            CurrentBranch = currentBranch;
            BaseBranch = baseBranch;
        }

        public string CurrentBranch { get; }
        public string BaseBranch { get; }
    }

    internal sealed class GitFileReviewContext
    {
        public GitFileReviewContext(
            string repositoryRoot,
            string relativePath,
            string patch)
        {
            RepositoryRoot = repositoryRoot;
            RelativePath = relativePath;
            Patch = patch;
        }

        public string RepositoryRoot { get; }
        public string RelativePath { get; }
        public string Patch { get; }
    }
}
