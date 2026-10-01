using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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
        private const int MaximumCommitMessageContextCharacters = 200_000;
        private readonly string undoRoot;

        public GitCli()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CppPilot",
                "undo"))
        {
        }

        internal GitCli(string undoRoot)
        {
            this.undoRoot = undoRoot ?? throw new ArgumentNullException(nameof(undoRoot));
        }

        public void ClearUndoBackups()
        {
            if (Directory.Exists(undoRoot))
            {
                Directory.Delete(undoRoot, recursive: true);
            }
        }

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

        public async Task<GitWorkspaceSnapshot> CaptureWorkspaceSnapshotAsync(
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            var repositoryRoot = await RunRequiredAsync(
                "rev-parse --show-toplevel",
                workingDirectory,
                cancellationToken).ConfigureAwait(false);
            var root = Path.GetFullPath(repositoryRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var states = await ReadWorkspaceStatesAsync(root, cancellationToken)
                .ConfigureAwait(false);
            return new GitWorkspaceSnapshot(root, states);
        }

        public async Task<GitActionChanges> FindChangesSinceAsync(
            GitWorkspaceSnapshot snapshot,
            CancellationToken cancellationToken)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            var current = await ReadWorkspaceStatesAsync(
                snapshot.RepositoryRoot,
                cancellationToken).ConfigureAwait(false);
            return CompareWorkspaceStates(snapshot, current);
        }

        internal static GitActionChanges CompareWorkspaceStates(
            GitWorkspaceSnapshot snapshot,
            IReadOnlyDictionary<string, string> current)
        {
            var paths = new HashSet<string>(snapshot.FileStates.Keys, StringComparer.OrdinalIgnoreCase);
            paths.UnionWith(current.Keys);
            var exclusive = new List<string>();
            var mixed = new List<string>();
            foreach (var path in paths.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
            {
                snapshot.FileStates.TryGetValue(path, out var before);
                current.TryGetValue(path, out var after);
                if (string.Equals(before, after, StringComparison.Ordinal))
                {
                    continue;
                }

                if (before == null)
                {
                    exclusive.Add(path);
                }
                else
                {
                    mixed.Add(path);
                }
            }

            return new GitActionChanges(snapshot.RepositoryRoot, exclusive, mixed, current);
        }

        public async Task<GitRestoreResult> RestoreActionChangesAsync(
            GitActionChanges changes,
            CancellationToken cancellationToken)
        {
            if (changes == null)
            {
                throw new ArgumentNullException(nameof(changes));
            }

            var current = await ReadWorkspaceStatesAsync(
                changes.RepositoryRoot,
                cancellationToken);
            var changedAgain = new List<string>();
            foreach (var path in changes.ExclusiveFiles)
            {
                changes.AfterStates.TryGetValue(path, out var expected);
                current.TryGetValue(path, out var actual);
                if (expected == null || !string.Equals(expected, actual, StringComparison.Ordinal))
                {
                    changedAgain.Add(path);
                }
            }

            if (changedAgain.Count > 0)
            {
                throw new InvalidOperationException(
                    "CppPilot did not undo the Codex action because these files changed again: "
                        + string.Join(", ", changedAgain));
            }

            var restored = new List<string>();
            string? backupDirectory = null;
            foreach (var path in changes.ExclusiveFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var existedAtHead = await TryRunAsync(
                    "cat-file -e " + QuoteArgument("HEAD:" + path),
                    changes.RepositoryRoot,
                    cancellationToken);
                if (existedAtHead != null)
                {
                    await RunRequiredAsync(
                        "restore --source=HEAD --staged --worktree -- " + QuoteArgument(path),
                        changes.RepositoryRoot,
                        cancellationToken);
                    restored.Add(path);
                    continue;
                }

                var tracked = await TryRunAsync(
                    "ls-files --error-unmatch -- " + QuoteArgument(path),
                    changes.RepositoryRoot,
                    cancellationToken);
                if (tracked != null)
                {
                    await RunRequiredAsync(
                        "restore --staged -- " + QuoteArgument(path),
                        changes.RepositoryRoot,
                        cancellationToken);
                }

                var fullPath = GetRepositoryFilePath(changes.RepositoryRoot, path);
                if (!File.Exists(fullPath))
                {
                    continue;
                }

                if (backupDirectory == null)
                {
                    backupDirectory = Path.Combine(
                        undoRoot,
                        DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")
                            + "-"
                            + Guid.NewGuid().ToString("N"));
                }

                var backupPath = Path.Combine(
                    backupDirectory,
                    path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(backupPath) ?? backupDirectory);
                File.Move(fullPath, backupPath);
                restored.Add(path);
            }

            return new GitRestoreResult(restored, backupDirectory);
        }

        public async Task<string> GetChangesPatchAsync(
            GitActionChanges changes,
            CancellationToken cancellationToken)
        {
            if (changes == null)
            {
                throw new ArgumentNullException(nameof(changes));
            }

            if (changes.ExclusiveFiles.Count == 0)
            {
                return string.Empty;
            }

            var builder = new StringBuilder();
            foreach (var path in changes.ExclusiveFiles)
            {
                var trackedPatch = await RunRequiredAsync(
                    "-c core.quotePath=false diff --no-ext-diff --no-renames --unified=0 "
                        + "HEAD -- "
                        + QuoteArgument(path),
                    changes.RepositoryRoot,
                    cancellationToken);
                if (!string.IsNullOrWhiteSpace(trackedPatch))
                {
                    if (builder.Length > 0)
                    {
                        builder.AppendLine().AppendLine();
                    }

                    builder.Append(trackedPatch);
                }

                var fullPath = Path.Combine(
                    changes.RepositoryRoot,
                    path.Replace('/', Path.DirectorySeparatorChar));
                var untracked = await TryRunAsync(
                    "ls-files --others --exclude-standard -- " + QuoteArgument(path),
                    changes.RepositoryRoot,
                    cancellationToken);
                if (!string.IsNullOrWhiteSpace(untracked) && File.Exists(fullPath))
                {
                    if (builder.Length > 0)
                    {
                        builder.AppendLine().AppendLine();
                    }

                    builder.Append(CreateUntrackedFilePatch(fullPath, path));
                }
            }

            return builder.ToString().Trim();
        }

        public async Task<string> GetCommitMessageContextAsync(
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            var repositoryRoot = await RunRequiredAsync(
                "rev-parse --show-toplevel",
                workingDirectory,
                cancellationToken);
            var stagedPatch = await RunRequiredAsync(
                "-c core.quotePath=false diff --cached --no-ext-diff "
                    + "--find-renames --unified=2 HEAD --",
                repositoryRoot,
                cancellationToken);
            if (!string.IsNullOrWhiteSpace(stagedPatch))
            {
                return LimitCommitMessageContext("Staged changes:\n" + stagedPatch);
            }

            var trackedPatch = await RunRequiredAsync(
                "-c core.quotePath=false diff --no-ext-diff "
                    + "--find-renames --unified=2 HEAD --",
                repositoryRoot,
                cancellationToken);
            var untrackedPaths = await RunRawRequiredAsync(
                "-c core.quotePath=false ls-files --others --exclude-standard -z",
                repositoryRoot,
                cancellationToken);
            var context = new StringBuilder("Current unstaged and untracked changes:\n");
            context.Append(trackedPatch);
            foreach (var path in untrackedPaths.Split(
                new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var fullPath = GetRepositoryFilePath(repositoryRoot, path);
                if (!File.Exists(fullPath))
                {
                    continue;
                }

                context.Append("\n\nUntracked file: ").AppendLine(path);
                var file = new FileInfo(fullPath);
                if (file.Length > 32_000)
                {
                    context.AppendLine("[File content omitted because it is large.]");
                    continue;
                }

                var bytes = File.ReadAllBytes(fullPath);
                if (Array.IndexOf(bytes, (byte)0) >= 0)
                {
                    context.AppendLine("[Binary file content omitted.]");
                    continue;
                }

                context.AppendLine(File.ReadAllText(fullPath));
            }

            if (string.IsNullOrWhiteSpace(trackedPatch)
                && context.ToString().Trim() == "Current unstaged and untracked changes:")
            {
                throw new InvalidOperationException(
                    "There are no Git changes to describe in a commit message.");
            }

            return LimitCommitMessageContext(context.ToString());
        }

        private static string LimitCommitMessageContext(string context)
        {
            if (context.Length > MaximumCommitMessageContextCharacters)
            {
                throw new InvalidOperationException(
                    "The Git changes are too large for an automatic commit message. "
                        + "Stage a smaller set of changes and try again.");
            }

            return context.Trim();
        }

        private static async Task<Dictionary<string, string>> ReadWorkspaceStatesAsync(
            string repositoryRoot,
            CancellationToken cancellationToken)
        {
            var status = await RunRawRequiredAsync(
                "-c core.quotePath=false status --porcelain=v1 -z --untracked-files=all",
                repositoryRoot,
                cancellationToken).ConfigureAwait(false);
            var states = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var entries = status.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
            for (var index = 0; index < entries.Length; index++)
            {
                var entry = entries[index];
                if (entry.Length < 4)
                {
                    continue;
                }

                var code = entry.Substring(0, 2);
                var path = entry.Substring(3).Replace('\\', '/');
                states[path] = code + ":" + GetFileFingerprint(repositoryRoot, path);
                if ((code[0] == 'R' || code[0] == 'C') && index + 1 < entries.Length)
                {
                    var sourcePath = entries[++index].Replace('\\', '/');
                    states[sourcePath] = code + ":" + GetFileFingerprint(repositoryRoot, sourcePath);
                }
            }

            return states;
        }

        private static string GetFileFingerprint(string repositoryRoot, string relativePath)
        {
            var fullPath = GetRepositoryFilePath(repositoryRoot, relativePath);
            if (!File.Exists(fullPath))
            {
                return "missing";
            }

            using (var stream = File.OpenRead(fullPath))
            using (var hash = SHA256.Create())
            {
                return Convert.ToBase64String(hash.ComputeHash(stream));
            }
        }

        private static string GetRepositoryFilePath(string repositoryRoot, string relativePath)
        {
            var root = Path.GetFullPath(repositoryRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(
                root,
                relativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (!fullPath.StartsWith(
                root + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Git returned a path outside the repository workspace.");
            }

            return fullPath;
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

            var trackingRemote = await TryRunAsync(
                "config --get " + QuoteArgument("branch." + currentBranch + ".remote"),
                repositoryRoot,
                cancellationToken);
            var remoteName = string.IsNullOrWhiteSpace(trackingRemote)
                ? "origin"
                : trackingRemote!.Trim();
            var defaultBranchRef = await TryRunAsync(
                "symbolic-ref --quiet "
                    + QuoteArgument("refs/remotes/" + remoteName + "/HEAD"),
                repositoryRoot,
                cancellationToken);
            if (string.IsNullOrWhiteSpace(defaultBranchRef))
            {
                var remoteRefs = await RunRequiredAsync(
                    "for-each-ref --format=\"%(refname)\" "
                        + QuoteArgument("refs/remotes/" + remoteName + "/"),
                    repositoryRoot,
                    cancellationToken);
                var remoteBranches = remoteRefs.Split(
                        new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Where(reference => !reference.EndsWith(
                        "/HEAD", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                if (remoteBranches.Length == 1)
                {
                    defaultBranchRef = remoteBranches[0];
                }
                else if (remoteBranches.Length > 1)
                {
                    throw new GitParentSelectionRequiredException(
                        "CppPilot cannot identify the tracked remote's default "
                            + "branch because its HEAD reference is missing and "
                            + "multiple remote branches exist.",
                        currentBranch,
                        remoteBranches.Select(reference => reference.Substring(
                            "refs/remotes/".Length)).ToArray());
                }
            }
            string? baseTag = null;
            string? tagForkCommit = null;
            if (!string.IsNullOrWhiteSpace(defaultBranchRef))
            {
                var currentCommit = await RunRequiredAsync(
                    "rev-parse HEAD",
                    repositoryRoot,
                    cancellationToken);
                var defaultCommit = await TryRunAsync(
                    "rev-parse --verify --quiet "
                        + QuoteArgument(defaultBranchRef!.Trim() + "^{commit}"),
                    repositoryRoot,
                    cancellationToken);
                if (string.Equals(currentCommit.Trim(), defaultCommit?.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "CppPilot cannot review the repository's default branch "
                            + "against a parent branch because it has no parent.");
                }

                var forkCommit = await TryRunAsync(
                    "merge-base HEAD " + QuoteArgument(defaultBranchRef.Trim()),
                    repositoryRoot,
                    cancellationToken);
                if (string.Equals(forkCommit?.Trim(), currentCommit.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                {
                    var defaultOnlyHistory = await RunRequiredAsync(
                        "rev-list --first-parent "
                            + QuoteArgument(defaultBranchRef.Trim())
                            + " --not HEAD",
                        repositoryRoot,
                        cancellationToken);
                    var oldestDefaultCommit = defaultOnlyHistory.Split(
                            new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .LastOrDefault();
                    if (!string.IsNullOrWhiteSpace(oldestDefaultCommit))
                    {
                        var firstParentBeforeMerge = await TryRunAsync(
                            "rev-parse --verify --quiet "
                                + QuoteArgument(oldestDefaultCommit + "^1"),
                            repositoryRoot,
                            cancellationToken);
                        if (!string.IsNullOrWhiteSpace(firstParentBeforeMerge))
                        {
                            forkCommit = firstParentBeforeMerge;
                        }
                    }
                }
                if (!string.IsNullOrWhiteSpace(forkCommit))
                {
                    var tags = await TryRunAsync(
                        "tag --points-at " + QuoteArgument(forkCommit!.Trim()),
                        repositoryRoot,
                        cancellationToken);
                    baseTag = (tags ?? string.Empty)
                        .Replace("\r\n", "\n")
                        .Replace('\r', '\n')
                        .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(baseTag))
                    {
                        tagForkCommit = forkCommit.Trim();
                    }
                }
            }

            HashSet<string>? firstParentCommits = null;
            HashSet<string>? firstParentMergeCommits = null;
            if (tagForkCommit != null)
            {
                var firstParentHistory = await RunRequiredAsync(
                    "rev-list --first-parent --parents HEAD",
                    repositoryRoot,
                    cancellationToken);
                firstParentCommits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                firstParentMergeCommits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var historyLine in firstParentHistory.Split(
                    new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var commits = historyLine.Split(new[] { ' ' },
                        StringSplitOptions.RemoveEmptyEntries);
                    firstParentCommits.Add(commits[0]);
                    if (commits.Length > 2)
                    {
                        firstParentMergeCommits.Add(commits[0]);
                    }
                }
            }

            int? tagDistance = null;
            if (tagForkCommit != null)
            {
                var countText = await TryRunAsync(
                    "rev-list --count " + QuoteArgument(tagForkCommit + "..HEAD"),
                    repositoryRoot,
                    cancellationToken);
                if (int.TryParse(countText, out var distance))
                {
                    tagDistance = distance;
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
            int? ambiguousDistance = null;
            string? ambiguousBranch = null;
            var ambiguousBranches = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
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
                    || (IsCurrentBranchRef(fullName, shortName, currentBranch)
                        && !string.Equals(fullName, defaultBranchRef,
                            StringComparison.OrdinalIgnoreCase)))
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
                if (firstParentCommits != null
                    && !firstParentCommits.Contains(mergeBase))
                {
                    continue;
                }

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

                if (tagDistance.HasValue
                    && distance < tagDistance.Value
                    && firstParentMergeCommits != null
                    && firstParentMergeCommits.Contains(mergeBase))
                {
                    if (!ambiguousDistance.HasValue
                        || distance < ambiguousDistance.Value)
                    {
                        ambiguousDistance = distance;
                        ambiguousBranch = shortName;
                    }
                    ambiguousBranches.Add(shortName);
                    if (!string.Equals(mergeBase, tipCommit,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }

                var candidate = new ParentBranchCandidate(
                    shortName,
                    distance,
                    string.Equals(
                        fullName,
                        defaultBranchRef,
                        StringComparison.OrdinalIgnoreCase),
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

            if (ambiguousDistance.HasValue
                && best != null
                && !best.IsRemote
                && best.TipIsAncestor
                && best.Distance == ambiguousDistance.Value)
            {
                var upstreamRef = await TryRunAsync(
                    "for-each-ref --format=\"%(upstream)\" "
                        + QuoteArgument("refs/heads/" + best.Name),
                    repositoryRoot,
                    cancellationToken);
                var upstream = upstreamRef?.Trim();
                if (upstream != null
                    && upstream.StartsWith("refs/remotes/", StringComparison.Ordinal)
                    && ambiguousBranches.Contains(
                        upstream.Substring("refs/remotes/".Length)))
                {
                    var localTip = await TryRunAsync(
                        "rev-parse --verify --quiet "
                            + QuoteArgument("refs/heads/" + best.Name + "^{commit}"),
                        repositoryRoot,
                        cancellationToken);
                    var upstreamFork = await TryRunAsync(
                        "merge-base HEAD " + QuoteArgument(upstream),
                        repositoryRoot,
                        cancellationToken);
                    if (!string.IsNullOrWhiteSpace(localTip)
                        && string.Equals(localTip!.Trim(), upstreamFork?.Trim(),
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return new GitBranchContext(
                            currentBranch,
                            upstream.Substring("refs/remotes/".Length));
                    }
                }
            }

            if (ambiguousDistance.HasValue
                && (best == null
                    || !best.TipIsAncestor
                    || best.Distance >= ambiguousDistance.Value))
            {
                throw new GitParentSelectionRequiredException(
                    "CppPilot cannot unambiguously detect a parent branch from "
                    + "this Git graph. Tag '" + baseTag + "' and branch '"
                        + ambiguousBranch + "' at a later merge both fit.",
                    currentBranch,
                    new[] { baseTag! }
                        .Concat(ambiguousBranches)
                        .Concat(best == null ? Array.Empty<string>() : new[] { best.Name })
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray());
            }

            if (tagForkCommit != null)
            {
                if (tagDistance.HasValue
                    && (best == null || tagDistance.Value <= best.Distance))
                {
                    return new GitBranchContext(currentBranch, baseTag!.Trim());
                }
            }

            if (best != null)
            {
                return new GitBranchContext(currentBranch, best.Name);
            }

            throw new GitParentSelectionRequiredException(
                "CppPilot could not detect a parent branch from the Git graph. "
                + "Choose a branch or tag for this review.",
                currentBranch,
                Array.Empty<string>());
        }

        public async Task ValidateBranchReviewBaseAsync(
            string baseBranch,
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(baseBranch)
                || baseBranch.Length > 256
                || baseBranch.IndexOfAny(new[] { '\r', '\n' }) >= 0)
            {
                throw new InvalidOperationException(
                    "Enter a branch, tag, or commit for the review base.");
            }

            var repositoryRoot = await RunRequiredAsync(
                "rev-parse --show-toplevel",
                workingDirectory,
                cancellationToken);
            var baseCommit = await TryRunAsync(
                "rev-parse --verify --quiet "
                    + QuoteArgument(baseBranch.Trim() + "^{commit}"),
                repositoryRoot,
                cancellationToken);
            if (string.IsNullOrWhiteSpace(baseCommit))
            {
                throw new InvalidOperationException(
                    "Git cannot resolve '" + baseBranch.Trim()
                        + "' to a branch, tag, or commit.");
            }

            var commonCommit = await TryRunAsync(
                "merge-base HEAD " + QuoteArgument(baseCommit!.Trim()),
                repositoryRoot,
                cancellationToken);
            if (string.IsNullOrWhiteSpace(commonCommit))
            {
                throw new InvalidOperationException(
                    "The selected review base has no shared Git history with the current branch.");
            }

            var currentCommit = await RunRequiredAsync(
                "rev-parse HEAD",
                repositoryRoot,
                cancellationToken);
            if (string.Equals(commonCommit!.Trim(), currentCommit.Trim(),
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "The selected review base contains the current branch tip. "
                        + "Choose an earlier branch or tag.");
            }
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
            var result = await RunAsync(arguments, workingDirectory, cancellationToken)
                .ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    string.IsNullOrWhiteSpace(result.Error)
                        ? "Git command failed: git " + arguments
                        : result.Error);
            }

            return result.Output.Trim();
        }

        private static async Task<string> RunRawRequiredAsync(
            string arguments,
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            var result = await RunAsync(arguments, workingDirectory, cancellationToken)
                .ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    string.IsNullOrWhiteSpace(result.Error)
                        ? "Git command failed: git " + arguments
                        : result.Error);
            }

            return result.Output;
        }

        private static async Task<string?> TryRunAsync(
            string arguments,
            string workingDirectory,
            CancellationToken cancellationToken)
        {
            var result = await RunAsync(arguments, workingDirectory, cancellationToken)
                .ConfigureAwait(false);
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
                    await Task.Run(() => process.WaitForExit(), cancellationToken)
                        .ConfigureAwait(false);
                }

                var output = await outputTask.ConfigureAwait(false);
                var error = await errorTask.ConfigureAwait(false);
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
                bool isDefaultBranch,
                bool tipIsAncestor,
                bool isRemote)
            {
                Name = name;
                Distance = distance;
                IsDefaultBranch = isDefaultBranch;
                TipIsAncestor = tipIsAncestor;
                IsRemote = isRemote;
            }

            public string Name { get; }
            public int Distance { get; }
            public bool IsDefaultBranch { get; }
            public bool TipIsAncestor { get; }
            public bool IsRemote { get; }

            public bool IsBetterThan(ParentBranchCandidate other)
            {
                if (Distance != other.Distance)
                {
                    return Distance < other.Distance;
                }

                if (IsDefaultBranch != other.IsDefaultBranch)
                {
                    return IsDefaultBranch;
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

    internal sealed class GitParentSelectionRequiredException : InvalidOperationException
    {
        public GitParentSelectionRequiredException(
            string message,
            string currentBranch,
            IReadOnlyList<string> candidates)
            : base(message)
        {
            CurrentBranch = currentBranch;
            Candidates = candidates;
        }

        public string CurrentBranch { get; }
        public IReadOnlyList<string> Candidates { get; }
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

    internal sealed class GitWorkspaceSnapshot
    {
        public GitWorkspaceSnapshot(
            string repositoryRoot,
            IReadOnlyDictionary<string, string> fileStates)
        {
            RepositoryRoot = repositoryRoot;
            FileStates = fileStates;
        }

        public string RepositoryRoot { get; }
        public IReadOnlyDictionary<string, string> FileStates { get; }
    }

    internal sealed class GitActionChanges
    {
        public GitActionChanges(
            string repositoryRoot,
            IReadOnlyList<string> exclusiveFiles,
            IReadOnlyList<string> mixedFiles,
            IReadOnlyDictionary<string, string>? afterStates = null)
        {
            RepositoryRoot = repositoryRoot;
            ExclusiveFiles = exclusiveFiles;
            MixedFiles = mixedFiles;
            AfterStates = afterStates
                ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public string RepositoryRoot { get; }
        public IReadOnlyList<string> ExclusiveFiles { get; }
        public IReadOnlyList<string> MixedFiles { get; }
        public IReadOnlyDictionary<string, string> AfterStates { get; }
        public bool HasChanges => ExclusiveFiles.Count > 0 || MixedFiles.Count > 0;
    }

    internal sealed class GitRestoreResult
    {
        public GitRestoreResult(IReadOnlyList<string> restoredFiles, string? backupDirectory)
        {
            RestoredFiles = restoredFiles;
            BackupDirectory = backupDirectory;
        }

        public IReadOnlyList<string> RestoredFiles { get; }
        public string? BackupDirectory { get; }
    }
}
