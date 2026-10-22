using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static void ReviewFindingsAreSplitIntoCardParts()
        {
            var longSentence = "When the geometry is cleared, the previous overlay remains visible "
                + "and interactive because the update is skipped, leaving stale hit areas "
                + "on the screen until another valid geometry arrives.";
            var codeSentence = " The code `First. Second` must remain together.";
            var conclusion = " Clear the overlay when geometry becomes unavailable.";
            var explanationParts = ReviewFindings.SplitExplanation(
                longSentence + codeSentence + conclusion).ToArray();
            Assert(explanationParts.Length == 2
                    && explanationParts[0] == longSentence
                    && explanationParts[1] == (codeSentence + conclusion).Trim(),
                "Long explanations were not split at sentence boundaries with inline code preserved.");
            Assert(!ReviewFindings.SplitExplanation(string.Empty).Any(),
                "An empty explanation gained an empty paragraph.");

            Assert(ReviewFindings.TryParse(
                    "- [P2] Clear the displayed polygon when geometry becomes unavailable — "
                        + "[[src/DopplerWindowItem.cpp|76|1]]: When an existing item receives `nullptr`, "
                        + "the guard skips the update.",
                    out var marked)
                    && marked!.Priority == "P2"
                    && marked.Title == "Clear the displayed polygon when geometry becomes unavailable"
                    && marked.Location == "[[src/DopplerWindowItem.cpp|76|1]]"
                    && marked.Explanation == "When an existing item receives `nullptr`, the guard skips the update.",
                "A finding with a location marker was not split into title, location, and explanation.");

            Assert(ReviewFindings.TryParse(
                    "* **[P1] Leak in loader** (`src/loader.cpp:12`). The handle is never closed.",
                    out var bold)
                    && bold!.Priority == "P1"
                    && bold.Title == "Leak in loader"
                    && bold.Location == "`src/loader.cpp:12`"
                    && bold.Explanation == "The handle is never closed.",
                "A bold finding with a file:line location was not split correctly.");

            // Codex may write the location as a Markdown link to the file.
            Assert(ReviewFindings.TryParse(
                    "- [P1] Fix the out-of-bounds array access — [projects/CleanLibrary/clean.cpp:6]"
                        + "(D:/work/projects/CleanLibrary/clean.cpp:6). The condition `index <= 2` runs a third iteration.",
                    out var linked)
                    && linked!.Title == "Fix the out-of-bounds array access"
                    && linked.Location == "projects/CleanLibrary/clean.cpp:6"
                    && linked.Explanation == "The condition `index <= 2` runs a third iteration.",
                "A location written as a Markdown link was split into the title and the explanation.");
            Assert(ReviewFindings.TryParse(
                    "- [P2] Unchecked result — [`loader.cpp`](src/loader.cpp:12): the handle is never closed.",
                    out var targetOnly)
                    && targetOnly!.Title == "Unchecked result"
                    && targetOnly.Location == "src/loader.cpp:12"
                    && targetOnly.Explanation == "the handle is never closed.",
                "A Markdown link whose target holds the line was not read as the location.");
            Assert(ReviewFindings.TryParse(
                    "- [P3] See [the guide](https://example.com/guide) for `src/a.cpp:4`. Details follow.",
                    out var webLink)
                    && webLink!.Location == "`src/a.cpp:4`"
                    && webLink.Title.Contains("[the guide](https://example.com/guide)"),
                "A Markdown link that is not a location was changed.");

            Assert(ReviewFindings.TryParse("- [p3] Prefer const. The value never changes.", out var plain)
                    && plain!.Priority == "P3"
                    && plain.Title == "Prefer const"
                    && plain.Location.Length == 0
                    && plain.Explanation == "The value never changes.",
                "A finding without a location did not use its first sentence as the title.");

            foreach (var location in new[] { "[[src/DopplerWindowItem.cpp|333|1]]", "`src/DopplerWindowItem.cpp:333:1`" })
            {
                foreach (var title in new[]
                {
                    "**Cancel active dragging when geometry is cleared.**",
                    "Cancel active dragging when geometry is cleared."
                })
                {
                    Assert(ReviewFindings.TryParse(
                            "- [P1] " + location + " " + title
                                + " `SetDopplerGeometry(nullptr)` leaves `m_Follow` active.",
                            out var locationFirst)
                            && locationFirst!.Title == "Cancel active dragging when geometry is cleared"
                            && locationFirst.Location == location
                            && locationFirst.Explanation == "`SetDopplerGeometry(nullptr)` leaves `m_Follow` active.",
                        "A location-first file finding lost its title, location, or explanation.");
                }
            }

            // Claude 2.1 writes findings as headings, with the explanation in later paragraphs.
            const string claudeReview = "## Revue des modifications\n\n"
                + "### [P1] Lecture hors limites du tableau `values` — `projects/CleanLibrary/clean.cpp:6`\n\n"
                + "`values` contient deux éléments.\n\n### Résumé\n\nUn problème bloquant.";
            Assert(ReviewFindings.HasFindings(claudeReview),
                "A review with heading findings was not offered for fixing.");
            Assert(ReviewFindings.TryParse(
                    "### [P1] Lecture hors limites du tableau `values` — `projects/CleanLibrary/clean.cpp:6`",
                    out var heading)
                    && heading!.Priority == "P1"
                    && heading.Title == "Lecture hors limites du tableau `values`"
                    && heading.Location == "`projects/CleanLibrary/clean.cpp:6`",
                "A heading finding was not shown as a card with its title and location.");
            Assert(!ReviewFindings.HasFindings("## Revue des modifications\n\n### Résumé\n\nAucun problème."),
                "Ordinary headings were taken for findings.");

            foreach (var other in new[]
            {
                "- An ordinary bullet",
                "### Résumé",
                "[P2] Not a bullet",
                "Overall the patch looks correct.",
                "- [P2] "
            })
            {
                Assert(!ReviewFindings.TryParse(other, out _),
                    "Text that is not a review finding was turned into a card: " + other);
            }
        }

        private static void ReviewResultsShowFindingCards()
        {
            foreach (var title in new[]
            {
                "Branch review | Current: topic | Parent: main",
                "File review | Scope: Entire file | File: src/Doppler.cpp",
                "File review | Scope: Changes in current file | File: src/Doppler.cpp",
                "Current changes review",
                "AI changes review | Files: 2",
                "AI changes review"
            })
            {
                CheckReviewResultPresentation(title);
            }
        }

        private static void CheckReviewResultPresentation(string title)
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                control.ShowReviewing("Branch review | Current: previous | Parent: stale");
                control.ShowReviewing(title);
                var heading = title.Split('|')[0].Trim();
                string Text(System.Windows.Documents.TextElement element) =>
                    new System.Windows.Documents.TextRange(element.ContentStart, element.ContentEnd).Text;
                string DocumentText() => new System.Windows.Documents.TextRange(
                    control.ResultDocument.Document.ContentStart,
                    control.ResultDocument.Document.ContentEnd).Text;
                AssertEqual(heading, control.OperationTitleText.Text,
                    "A running review uses a different header from its results.");
                Assert(!DocumentText().Contains(heading),
                    "A running review repeats its header inside the document.");
                Assert(!control.OperationMetadataText.Text.Contains("previous"),
                    "A running review retained the scope of an earlier review.");
                control.ShowReviewResult(
                    title,
                    "I found two issues.\n\n"
                        + (title.StartsWith("File review", StringComparison.Ordinal)
                            ? "- [P2] [[src/Doppler.cpp|76|1]] **Clear the displayed polygon.** The guard skips the update.\n"
                            : "- [P2] Clear the displayed polygon — [[src/Doppler.cpp|76|1]]: The guard skips the update.\n")
                        + "- [P3] Prefer const. The value never changes.",
                    canFix: true);
                var document = control.ResultDocument.Document;
                AssertEqual("1200", document.MaxPageWidth.ToString(),
                    "Review results are not limited to a readable width.");
                var cards = document.Blocks.OfType<System.Windows.Documents.Section>().ToArray();
                AssertEqual("2", cards.Length.ToString(), "Each review finding was not shown as a card.");
                var first = cards[0].Blocks.Cast<System.Windows.Documents.Paragraph>().ToArray();
                Assert(first.Length == 4
                        && Text(first[0]).Contains("P2 · Medium")
                        && Text(first[1]).Contains("Clear the displayed polygon")
                        && first[2].Inlines.OfType<System.Windows.Documents.Hyperlink>().Any()
                        && Text(first[3]) == "The guard skips the update.",
                    "A finding card lost its title, clickable location, or explanation.");
                Assert(!Text(cards[0]).Contains("[[") && !Text(cards[0]).Contains(" — "),
                    "A finding card still shows raw location markup.");
                AssertEqual("3", cards[1].Blocks.Count.ToString(),
                    "A finding without a location gained an empty location line.");
                var paragraphs = document.Blocks.OfType<System.Windows.Documents.Paragraph>().Select(Text).ToArray();
                Assert(paragraphs.Contains("I found two issues."),
                    "Text around the findings was lost.");
                Assert(!paragraphs.Any(text => text.Contains(title)),
                    "The review title is repeated inside the results.");
                AssertEqual(title.Split('|')[0].Trim(), control.OperationTitleText.Text,
                    "The review header did not separate its title from its scope.");
                AssertEqual("0", control.ResultDocumentPanel.BorderThickness.Left.ToString(),
                    "The review results still have an outer frame.");
                control.ShowFixingReview();
                Assert(!DocumentText().Contains(control.OperationTitleText.Text),
                    "The review fix page repeats its heading inside the document.");
                control.ShowReviewFixApplied("The overlay is cleared.");
                Assert(DocumentText().Contains("The overlay is cleared.")
                        && !DocumentText().Contains(control.OperationTitleText.Text),
                    "The review fix summary does not use the common review presentation.");
            });
        }

        private static void ReviewFixesKeepTheReviewedScope()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                control.ShowReviewResult(
                    "Branch review | Current: topic | Parent: main", "- [P2] Fix it. Details.", canFix: true);
                AssertEqual("Branch review", control.OperationTitleText.Text,
                    "The review header still contains the review scope.");
                Assert(control.OperationMetadataText.Text.Contains("Current: topic · Parent: main"),
                    "The review scope is missing from the header details.");
                control.ShowFixingReview();
                Assert(control.OperationMetadataText.Text.Contains("Current: topic · Parent: main"),
                    "The branch disappeared from the header while its findings were being fixed.");
                control.ShowReviewFixApplied("Fixed.");
                Assert(control.OperationMetadataText.Text.Contains("Current: topic · Parent: main"),
                    "The branch disappeared from the header after its findings were fixed.");
                control.ShowReviewing("Current changes review");
                Assert(!control.OperationMetadataText.Text.Contains("topic"),
                    "A new review kept the scope of the previous one.");
            });
        }

        private static void CodexActionChangesPreservePreExistingOwnership()
        {
            var snapshot = new GitWorkspaceSnapshot(
                "C:\\repo",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["dirty.cpp"] = " M:before",
                    ["untouched.cpp"] = " M:same"
                });
            var changes = GitCli.CompareWorkspaceStates(
                snapshot,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["dirty.cpp"] = " M:after",
                    ["untouched.cpp"] = " M:same",
                    ["new.cpp"] = "??:created"
                });

            Assert(changes.ExclusiveFiles.SequenceEqual(new[] { "new.cpp" }),
                "A newly changed file was not attributed to the Codex action.");
            Assert(changes.MixedFiles.SequenceEqual(new[] { "dirty.cpp" }),
                "A file with pre-existing changes was not kept in the mixed set.");
        }

        private static void CodexChangeActionsAreDescribedAccurately()
        {
            var mixedOnly = CppPilotCommands.CreateAgentChangesActivity(
                isolatedFileCount: 0,
                mixedFileCount: 1);
            Assert(mixedOnly.IndexOf("undo", StringComparison.OrdinalIgnoreCase) < 0,
                "CppPilot announced Undo when no isolated file can be restored.");
            Assert(mixedOnly.Contains("Inspect mixed changes"),
                "CppPilot did not announce the only action available for mixed changes.");

            var isolated = CppPilotCommands.CreateAgentChangesActivity(
                isolatedFileCount: 1,
                mixedFileCount: 0);
            Assert(isolated.Contains("Review and undo actions"),
                "CppPilot did not announce Review and Undo for an isolated Codex change.");
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner is synchronous and has no synchronization context.")]
        private static void GitSnapshotsRecognizeUnstagedAndNewFiles()
        {
            var directory = CreateTestDirectory();
            var undoDirectory = CreateTestDirectory();
            try
            {
                RunGit(directory, "init");
                RunGit(directory, "config user.email cpppilot-tests@example.invalid");
                RunGit(directory, "config user.name CppPilot.Tests");
                File.WriteAllText(Path.Combine(directory, "dirty.cpp"), "int value = 1;\n");
                File.WriteAllText(Path.Combine(directory, "clean.cpp"), "int clean = 1;\n");
                RunGit(directory, "add dirty.cpp clean.cpp");
                RunGit(directory, "commit -m baseline");

                File.WriteAllText(Path.Combine(directory, "dirty.cpp"), "int value = 2;\n");
                var git = new GitCli(undoDirectory);
                var snapshot = git.CaptureWorkspaceSnapshotAsync(
                        directory,
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

                File.WriteAllText(Path.Combine(directory, "dirty.cpp"), "int value = 3;\n");
                File.WriteAllText(Path.Combine(directory, "clean.cpp"), "int clean = 2;\n");
                File.WriteAllText(Path.Combine(directory, "new.cpp"), "int added = 1;\n");
                var changes = git.FindChangesSinceAsync(snapshot, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

                Assert(changes.ExclusiveFiles.SequenceEqual(new[] { "clean.cpp", "new.cpp" }),
                    "The Git snapshot did not recognize isolated changed files.");
                Assert(changes.MixedFiles.SequenceEqual(new[] { "dirty.cpp" }),
                    "The Git snapshot lost ownership of an unstaged pre-existing change.");

                var restored = git.RestoreActionChangesAsync(changes, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                AssertEqual(
                    "int clean = 1;\n",
                    File.ReadAllText(Path.Combine(directory, "clean.cpp"))
                        .Replace("\r\n", "\n"),
                    "Undo did not restore a tracked file to its clean baseline.");
                AssertEqual(
                    "int value = 3;\n",
                    File.ReadAllText(Path.Combine(directory, "dirty.cpp"))
                        .Replace("\r\n", "\n"),
                    "Undo overwrote a file that had pre-existing changes.");
                Assert(!File.Exists(Path.Combine(directory, "new.cpp")),
                    "Undo left a Codex-created file in the repository.");
                Assert(restored.BackupDirectory != null
                        && File.Exists(Path.Combine(restored.BackupDirectory, "new.cpp")),
                    "Undo did not preserve a recoverable copy of a new file.");

                var guardedSnapshot = git.CaptureWorkspaceSnapshotAsync(
                        directory,
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                File.WriteAllText(Path.Combine(directory, "clean.cpp"), "int clean = 4;\n");
                var guardedChanges = git.FindChangesSinceAsync(
                        guardedSnapshot,
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                File.WriteAllText(Path.Combine(directory, "clean.cpp"), "int clean = 5;\n");
                var refused = false;
                try
                {
                    git.RestoreActionChangesAsync(guardedChanges, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException)
                {
                    refused = true;
                }

                Assert(refused,
                    "Undo did not stop after an attributed file was modified again.");
                Assert(
                    File.ReadAllText(Path.Combine(directory, "clean.cpp")).Contains("5"),
                    "A refused undo still overwrote the newer user edit.");
            }
            finally
            {
                foreach (var file in Directory.EnumerateFiles(
                    directory,
                    "*",
                    SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(directory, true);
                Directory.Delete(undoDirectory, true);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner is synchronous and has no synchronization context.")]
        private static void BranchReviewPrefersTrackedDefaultAfterSiblingMerge()
        {
            var directory = CreateTestDirectory();
            try
            {
                RunGit(directory, "init");
                RunGit(directory, "config user.email cpppilot-tests@example.invalid");
                RunGit(directory, "config user.name CppPilot.Tests");
                File.WriteAllText(Path.Combine(directory, "code.cpp"), "int value = 1;\n");
                RunGit(directory, "add code.cpp");
                RunGit(directory, "commit -m baseline");
                RunGit(directory, "branch -M master");
                RunGit(directory, "checkout -b feature");
                File.WriteAllText(Path.Combine(directory, "code.cpp"), "int value = 2;\n");
                RunGit(directory, "commit -am feature");
                RunGit(directory, "checkout -b sibling master");
                File.WriteAllText(Path.Combine(directory, "sonar.cpp"), "int sonar = 1;\n");
                RunGit(directory, "add sonar.cpp");
                RunGit(directory, "commit -m sonar");
                RunGit(directory, "checkout -b integrated-master master");
                RunGit(directory, "merge --no-ff sibling -m merge-sonar");
                RunGit(directory, "update-ref refs/remotes/origin/master HEAD");
                RunGit(directory,
                    "symbolic-ref refs/remotes/origin/HEAD refs/remotes/origin/master");
                RunGit(directory, "checkout feature");
                RunGit(directory, "branch -D integrated-master");
                RunGit(directory, "config branch.feature.remote origin");

                var git = new GitCli();
                var context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.CurrentBranch == "feature", "The current branch was not detected.");
                Assert(context.BaseBranch == "origin/master",
                    "The review chose a sibling branch over the tracked default branch.");
                var selectedPatch = git.GetBranchDiffAsync(
                        context.BaseBranch, directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(selectedPatch.Contains("int value = 2;"),
                    "The detected default branch did not produce the feature patch.");

                RunGit(directory, "branch -m feature opaque-work");
                RunGit(directory, "branch -m sibling opaque-sibling");
                RunGit(directory,
                    "update-ref refs/remotes/origin/arbitrary-base refs/remotes/origin/master");
                RunGit(directory,
                    "symbolic-ref refs/remotes/origin/HEAD refs/remotes/origin/arbitrary-base");
                RunGit(directory, "update-ref -d refs/remotes/origin/master");
                context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.CurrentBranch == "opaque-work"
                    && context.BaseBranch == "origin/arbitrary-base",
                    "Renaming refs without changing commits changed the selected branch parent.");

                RunGit(directory, "config cpppilot.baseBranch opaque-sibling");
                context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.BaseBranch == "opaque-sibling",
                    "An explicitly configured base branch was not honored.");
                RunGit(directory, "config --unset cpppilot.baseBranch");
                RunGit(directory, "branch stacked-parent");
                File.WriteAllText(Path.Combine(directory, "code.cpp"), "int value = 3;\n");
                RunGit(directory, "commit -am more-feature");
                context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.BaseBranch == "stacked-parent",
                    "A genuinely closer stacked branch did not take precedence.");
                RunGit(directory, "branch -m stacked-parent opaque-ancestor");
                context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.BaseBranch == "opaque-ancestor",
                    "Renaming a stacked parent changed its graph-based priority.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner is synchronous and has no synchronization context.")]
        private static void ParentDetectionUsesTrackedRemoteWithoutNameHints()
        {
            var directory = CreateTestDirectory();
            try
            {
                RunGit(directory, "init");
                RunGit(directory, "config user.email cpppilot-tests@example.invalid");
                RunGit(directory, "config user.name CppPilot.Tests");
                File.WriteAllText(Path.Combine(directory, "base.cpp"), "int baseValue = 1;\n");
                RunGit(directory, "add base.cpp");
                RunGit(directory, "commit -m baseline");
                RunGit(directory, "branch -M arbitrary-mainline");
                RunGit(directory, "branch decoy");
                RunGit(directory, "checkout -b opaque-work");
                File.WriteAllText(Path.Combine(directory, "work.cpp"), "int work = 2;\n");
                RunGit(directory, "add work.cpp");
                RunGit(directory, "commit -m work");
                RunGit(directory, "checkout arbitrary-mainline");
                File.WriteAllText(Path.Combine(directory, "mainline.cpp"), "int mainline = 3;\n");
                RunGit(directory, "add mainline.cpp");
                RunGit(directory, "commit -m mainline");
                RunGit(directory, "update-ref refs/remotes/upstream/trunk HEAD");
                RunGit(directory,
                    "symbolic-ref refs/remotes/upstream/HEAD refs/remotes/upstream/trunk");
                RunGit(directory, "checkout decoy");
                File.WriteAllText(Path.Combine(directory, "decoy.cpp"), "int decoy = 4;\n");
                RunGit(directory, "add decoy.cpp");
                RunGit(directory, "commit -m decoy");
                RunGit(directory, "tag misleading-tag");
                RunGit(directory, "update-ref refs/remotes/origin/main HEAD");
                RunGit(directory,
                    "symbolic-ref refs/remotes/origin/HEAD refs/remotes/origin/main");
                RunGit(directory, "checkout opaque-work");
                RunGit(directory, "config branch.opaque-work.remote upstream");

                var git = new GitCli();
                var context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.CurrentBranch == "opaque-work"
                    && context.BaseBranch == "upstream/trunk",
                    "The tracked remote's default branch did not win over an unrelated remote or tag.");

                RunGit(directory, "branch -m decoy unrelated-topic");
                RunGit(directory, "branch -m opaque-work trunk");
                RunGit(directory, "config branch.trunk.remote upstream");
                context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.CurrentBranch == "trunk"
                    && context.BaseBranch == "upstream/trunk",
                    "A branch sharing the default branch's name lost its graph-based parent.");
                RunGit(directory,
                    "update-ref refs/remotes/upstream/other refs/remotes/origin/main");
                RunGit(directory, "symbolic-ref --delete refs/remotes/upstream/HEAD");
                var missingRemoteHeadRejected = false;
                try
                {
                    git.DetectBranchContextAsync(directory, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (GitParentSelectionRequiredException exception)
                {
                    missingRemoteHeadRejected = exception.CurrentBranch == "trunk"
                        && exception.Message.Contains("multiple remote branches")
                        && exception.Candidates.Contains("upstream/trunk")
                        && exception.Candidates.Contains("upstream/other");
                }
                Assert(missingRemoteHeadRejected,
                    "Several remote branches without a HEAD produced a guessed parent.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner is synchronous and has no synchronization context.")]
        private static void ParentDetectionRejectsMissingParentAndDetachedHead()
        {
            var directory = CreateTestDirectory();
            try
            {
                RunGit(directory, "init");
                RunGit(directory, "config user.email cpppilot-tests@example.invalid");
                RunGit(directory, "config user.name CppPilot.Tests");
                File.WriteAllText(Path.Combine(directory, "base.cpp"), "int baseValue = 1;\n");
                RunGit(directory, "add base.cpp");
                RunGit(directory, "commit -m baseline");

                var git = new GitCli();
                var missingParentRejected = false;
                try
                {
                    git.DetectBranchContextAsync(directory, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException exception)
                {
                    missingParentRejected = exception.Message.Contains("could not detect a parent");
                }
                Assert(missingParentRejected,
                    "A repository with only one branch was assigned an invented parent.");

                RunGit(directory, "checkout --detach");
                var detachedHeadRejected = false;
                try
                {
                    git.DetectBranchContextAsync(directory, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException exception)
                {
                    detachedHeadRejected = exception.Message.Contains("detached HEAD");
                }
                Assert(detachedHeadRejected,
                    "Detached HEAD was treated as a branch with a parent.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner is synchronous and has no synchronization context.")]
        private static void ParentDetectionRejectsRenamedDefaultAtSameCommit()
        {
            var directory = CreateTestDirectory();
            try
            {
                RunGit(directory, "init");
                RunGit(directory, "config user.email cpppilot-tests@example.invalid");
                RunGit(directory, "config user.name CppPilot.Tests");
                File.WriteAllText(Path.Combine(directory, "base.cpp"), "int baseValue = 1;\n");
                RunGit(directory, "add base.cpp");
                RunGit(directory, "commit -m baseline");
                RunGit(directory, "branch -M trunk");
                RunGit(directory, "branch sibling");
                File.WriteAllText(Path.Combine(directory, "trunk.cpp"), "int trunk = 2;\n");
                RunGit(directory, "add trunk.cpp");
                RunGit(directory, "commit -m trunk-work");
                RunGit(directory, "update-ref refs/remotes/origin/trunk HEAD");
                RunGit(directory,
                    "symbolic-ref refs/remotes/origin/HEAD refs/remotes/origin/trunk");
                RunGit(directory, "checkout sibling");
                File.WriteAllText(Path.Combine(directory, "sibling.cpp"), "int sibling = 3;\n");
                RunGit(directory, "add sibling.cpp");
                RunGit(directory, "commit -m sibling-work");
                RunGit(directory, "checkout trunk");
                RunGit(directory, "branch -m trunk renamed-default");

                var rejected = false;
                try
                {
                    new GitCli().DetectBranchContextAsync(directory, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException exception)
                {
                    rejected = exception.Message.Contains("no parent");
                }
                Assert(rejected,
                    "Renaming the default branch let a sibling branch become its parent.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner is synchronous and has no synchronization context.")]
        private static void ParentDetectionUsesTrackedRemoteAtExactFork()
        {
            var directory = CreateTestDirectory();
            try
            {
                RunGit(directory, "init");
                RunGit(directory, "config user.email cpppilot-tests@example.invalid");
                RunGit(directory, "config user.name CppPilot.Tests");
                File.WriteAllText(Path.Combine(directory, "base.cpp"), "int baseValue = 1;\n");
                RunGit(directory, "add base.cpp");
                RunGit(directory, "commit -m baseline");
                RunGit(directory, "branch -M trunk");
                RunGit(directory, "tag start-tag");
                RunGit(directory,
                    "config remote.origin.url https://example.invalid/repo.git");
                RunGit(directory,
                    "config remote.origin.fetch +refs/heads/*:refs/remotes/origin/*");
                RunGit(directory, "update-ref refs/remotes/origin/trunk HEAD");
                RunGit(directory,
                    "symbolic-ref refs/remotes/origin/HEAD refs/remotes/origin/trunk");
                RunGit(directory, "checkout -b staging");
                RunGit(directory, "checkout -b topic");
                File.WriteAllText(Path.Combine(directory, "topic.cpp"), "int topic = 2;\n");
                RunGit(directory, "add topic.cpp");
                RunGit(directory, "commit -m topic");
                RunGit(directory, "checkout staging");
                RunGit(directory, "merge --no-ff topic -m merge-topic");
                RunGit(directory, "update-ref refs/remotes/origin/staging HEAD");
                RunGit(directory, "branch --set-upstream-to=origin/staging staging");
                RunGit(directory, "checkout -b work");
                File.WriteAllText(Path.Combine(directory, "work.cpp"), "int work = 3;\n");
                RunGit(directory, "add work.cpp");
                RunGit(directory, "commit -m work");
                RunGit(directory, "checkout staging");
                File.WriteAllText(Path.Combine(directory, "followup.cpp"),
                    "int followup = 4;\n");
                RunGit(directory, "add followup.cpp");
                RunGit(directory, "commit -m followup");
                RunGit(directory, "update-ref refs/remotes/origin/staging HEAD");
                RunGit(directory, "checkout work");
                RunGit(directory, "branch -f staging staging~1");
                Assert(RunGit(directory,
                    "for-each-ref --format=\"%(upstream)\" refs/heads/staging")
                        .Trim() == "refs/remotes/origin/staging",
                    "The test release branch does not track its remote counterpart.");

                var git = new GitCli();
                var context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.CurrentBranch == "work"
                    && context.BaseBranch == "origin/staging",
                    "A tracked remote that advanced after the exact local fork was treated as ambiguous with an older tag.");
                var patch = git.GetBranchDiffAsync(
                        context.BaseBranch, directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(patch.Contains("work.cpp")
                    && !patch.Contains("topic.cpp")
                    && !patch.Contains("followup.cpp"),
                    "The detected tracked remote produced an incorrect branch patch.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner is synchronous and has no synchronization context.")]
        private static void TaggedForkOutranksMergedTopicRegardlessOfNames()
        {
            var directory = CreateTestDirectory();
            try
            {
                RunGit(directory, "init");
                RunGit(directory, "config user.email cpppilot-tests@example.invalid");
                RunGit(directory, "config user.name CppPilot.Tests");
                File.WriteAllText(Path.Combine(directory, "baseline.cpp"), "int baseValue = 1;\n");
                RunGit(directory, "add baseline.cpp");
                RunGit(directory, "commit -m baseline");
                RunGit(directory, "branch -M master");
                RunGit(directory, "tag \"4.10.1_(R1)\"");
                RunGit(directory, "checkout -b maintenance");
                RunGit(directory, "checkout -b first-topic");
                File.WriteAllText(Path.Combine(directory, "first.cpp"), "int first = 1;\n");
                RunGit(directory, "add first.cpp");
                RunGit(directory, "commit -m first-topic");
                RunGit(directory, "checkout maintenance");
                RunGit(directory, "merge --no-ff first-topic -m merge-first");
                RunGit(directory, "tag \"4.10.1_(R2)\"");
                RunGit(directory, "checkout -b second-topic");
                File.WriteAllText(Path.Combine(directory, "second.cpp"), "int second = 2;\n");
                RunGit(directory, "add second.cpp");
                RunGit(directory, "commit -m second-topic");
                RunGit(directory, "checkout maintenance");
                RunGit(directory, "merge --no-ff second-topic -m merge-second");
                File.WriteAllText(Path.Combine(directory, "release-followup.cpp"), "int release = 4;\n");
                RunGit(directory, "add release-followup.cpp");
                RunGit(directory, "commit -m release-followup");
                RunGit(directory, "checkout master");
                File.WriteAllText(Path.Combine(directory, "main.cpp"), "int mainValue = 3;\n");
                RunGit(directory, "add main.cpp");
                RunGit(directory, "commit -m mainline");
                RunGit(directory, "update-ref refs/remotes/origin/master HEAD");
                RunGit(directory,
                    "symbolic-ref refs/remotes/origin/HEAD refs/remotes/origin/master");
                RunGit(directory, "checkout maintenance");

                var git = new GitCli();
                var context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.CurrentBranch == "maintenance",
                    "The test did not exercise a branch with a name unrelated to its tag.");
                Assert(context.BaseBranch == "4.10.1_(R1)",
                    "The release review selected a merged topic or newer tag instead of its starting tag.");
                var patch = git.GetBranchDiffAsync(
                        context.BaseBranch, directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(patch.Contains("first.cpp") && patch.Contains("second.cpp"),
                    "The release review omitted changes made since the starting tag.");
                RunGit(directory, "checkout second-topic");
                RunGit(directory, "merge --ff-only maintenance~1");
                File.WriteAllText(Path.Combine(directory, "topic-followup.cpp"), "int followup = 3;\n");
                RunGit(directory, "add topic-followup.cpp");
                RunGit(directory, "commit -m topic-followup");
                RunGit(directory, "checkout maintenance");
                var ambiguityRejected = false;
                try
                {
                    git.DetectBranchContextAsync(directory, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (GitParentSelectionRequiredException exception)
                {
                    ambiguityRejected = exception.CurrentBranch == "maintenance"
                        && exception.Message.Contains("unambiguously")
                        && exception.Candidates.Contains("4.10.1_(R1)")
                        && exception.Candidates.Contains("second-topic");
                }
                Assert(ambiguityRejected,
                    "A tag was selected where an advanced parent branch also fits the graph.");
                git.ValidateBranchReviewBaseAsync(
                        "4.10.1_(R1)", directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                var selectedPatch = git.GetBranchDiffAsync(
                        "4.10.1_(R1)", directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(selectedPatch.Contains("first.cpp")
                    && selectedPatch.Contains("second.cpp"),
                    "Selecting the starting tag did not review the full branch diff.");
                var invalidSelectionRejected = false;
                try
                {
                    git.ValidateBranchReviewBaseAsync(
                            "unknown-review-base", directory, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException)
                {
                    invalidSelectionRejected = true;
                }
                Assert(invalidSelectionRejected,
                    "An unresolvable parent selection was accepted.");
                invalidSelectionRejected = false;
                try
                {
                    git.ValidateBranchReviewBaseAsync(
                            "maintenance", directory, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException)
                {
                    invalidSelectionRejected = true;
                }
                Assert(invalidSelectionRejected,
                    "The current branch was accepted as its own review parent.");
                RunGit(directory, "config cpppilot.baseBranch \"4.10.1_(R1)\"");
                context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.BaseBranch == "4.10.1_(R1)",
                    "An explicit base did not resolve an ambiguous Git graph.");
                RunGit(directory, "config --unset cpppilot.baseBranch");
                RunGit(directory, "branch -D second-topic");
                RunGit(directory, "branch stopped-at-merge maintenance~1");
                ambiguityRejected = false;
                try
                {
                    git.DetectBranchContextAsync(directory, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException exception)
                {
                    ambiguityRejected = exception.Message.Contains("unambiguously");
                }
                Assert(ambiguityRejected,
                    "A branch stopped at a later merge was accepted as a certain parent.");
                RunGit(directory, "branch -D stopped-at-merge");
                RunGit(directory, "symbolic-ref --delete refs/remotes/origin/HEAD");
                context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.BaseBranch == "4.10.1_(R1)",
                    "A missing remote HEAD made a merged topic replace the fork tag.");
                RunGit(directory,
                    "symbolic-ref refs/remotes/origin/HEAD refs/remotes/origin/master");
                RunGit(directory, "branch -m maintenance \"4.10.1_(R2)/release\"");
                context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.BaseBranch == "4.10.1_(R1)",
                    "A branch name matching a newer tag overrode the actual fork point.");
                RunGit(directory, "branch -m \"4.10.1_(R2)/release\" opaque-release");
                RunGit(directory, "tag arbitrary-start \"4.10.1_(R1)\"");
                RunGit(directory, "tag -d \"4.10.1_(R1)\"");
                context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.CurrentBranch == "opaque-release"
                    && context.BaseBranch == "arbitrary-start",
                    "Renaming the branch and its fork tag changed the detected commit.");
                RunGit(directory, "checkout -b feature-from-maintenance");
                File.WriteAllText(Path.Combine(directory, "feature.cpp"), "int feature = 4;\n");
                RunGit(directory, "add feature.cpp");
                RunGit(directory, "commit -m feature");
                context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.BaseBranch == "opaque-release",
                    "A branch stacked on the tagged release selected the older tag.");
                RunGit(directory, "checkout master");
                RunGit(directory, "merge --no-ff opaque-release -m merge-release");
                RunGit(directory, "update-ref refs/remotes/origin/master HEAD");
                RunGit(directory, "checkout opaque-release");
                context = git.DetectBranchContextAsync(directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.BaseBranch == "arbitrary-start",
                    "A release already merged into the default branch selected a merged topic.");
                RunGit(directory, "checkout master");
                var defaultBranchWasRejected = false;
                try
                {
                    git.DetectBranchContextAsync(directory, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException exception)
                {
                    defaultBranchWasRejected = exception.Message.Contains("no parent");
                }
                Assert(defaultBranchWasRejected,
                    "The repository default branch was assigned a parent.");
                RunGit(directory, "branch -m master opaque-mainline");
                RunGit(directory,
                    "update-ref refs/remotes/origin/opaque-mainline refs/remotes/origin/master");
                RunGit(directory,
                    "symbolic-ref refs/remotes/origin/HEAD refs/remotes/origin/opaque-mainline");
                RunGit(directory, "update-ref -d refs/remotes/origin/master");
                defaultBranchWasRejected = false;
                try
                {
                    git.DetectBranchContextAsync(directory, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException exception)
                {
                    defaultBranchWasRejected = exception.Message.Contains("no parent");
                }
                Assert(defaultBranchWasRejected,
                    "Renaming the default branch caused it to acquire a parent.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner is synchronous and has no synchronization context.")]
        private static void CodexReviewPatchExcludesPreExistingChanges()
        {
            var directory = CreateTestDirectory();
            try
            {
                RunGit(directory, "init");
                RunGit(directory, "config user.email cpppilot-tests@example.invalid");
                RunGit(directory, "config user.name CppPilot.Tests");
                File.WriteAllText(Path.Combine(directory, "owned.cpp"), "int owned = 1;\n");
                File.WriteAllText(Path.Combine(directory, "mixed.cpp"), "int mixed = 1;\n");
                RunGit(directory, "add owned.cpp mixed.cpp");
                RunGit(directory, "commit -m baseline");

                File.WriteAllText(Path.Combine(directory, "mixed.cpp"), "int mixed = 2;\n");
                var git = new GitCli();
                var snapshot = git.CaptureWorkspaceSnapshotAsync(
                        directory,
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                File.WriteAllText(Path.Combine(directory, "owned.cpp"), "int owned = 2;\n");
                File.WriteAllText(Path.Combine(directory, "mixed.cpp"), "int mixed = 3;\n");

                var changes = git.FindChangesSinceAsync(snapshot, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                var patch = git.GetChangesPatchAsync(changes, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

                Assert(patch.Contains("owned.cpp"),
                    "The isolated Codex review omitted an attributed file.");
                Assert(!patch.Contains("mixed.cpp") && !patch.Contains("mixed = 3"),
                    "The isolated Codex review leaked a pre-existing user change.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner is synchronous and has no synchronization context.")]
        private static void CodexCreatedFileUndoIsGuarded()
        {
            var directory = CreateTestDirectory();
            var undoDirectory = CreateTestDirectory();
            try
            {
                RunGit(directory, "init");
                RunGit(directory, "config user.email cpppilot-tests@example.invalid");
                RunGit(directory, "config user.name CppPilot.Tests");
                File.WriteAllText(Path.Combine(directory, "baseline.cpp"), "int baseline = 1;\n");
                RunGit(directory, "add baseline.cpp");
                RunGit(directory, "commit -m baseline");

                var git = new GitCli(undoDirectory);
                var snapshot = git.CaptureWorkspaceSnapshotAsync(
                        directory,
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                var createdPath = Path.Combine(directory, "created.cpp");
                File.WriteAllText(createdPath, "int generated = 1;\n");
                var changes = git.FindChangesSinceAsync(snapshot, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                File.WriteAllText(createdPath, "int userEdit = 2;\n");

                var refused = false;
                try
                {
                    git.RestoreActionChangesAsync(changes, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException)
                {
                    refused = true;
                }

                Assert(refused,
                    "Undo removed a Codex-created file after the user edited it.");
                Assert(File.Exists(createdPath)
                        && File.ReadAllText(createdPath).Contains("userEdit"),
                    "A refused undo did not preserve the user's newer file contents.");
            }
            finally
            {
                DeleteTestDirectory(directory);
                DeleteTestDirectory(undoDirectory);
            }
        }

        private static string RunGit(string workingDirectory, string arguments)
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "git.exe",
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var process = System.Diagnostics.Process.Start(startInfo)
                ?? throw new InvalidOperationException("Git could not be started for the test."))
            {
                var output = process.StandardOutput.ReadToEnd();
                var error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        "git " + arguments + " failed: " + error + output);
                }

                return output;
            }
        }

        private static void GitChangesWindowReviewUsesExistingWorkflow()
        {
            Assert(
                GitChangesReviewButton.IsPendingChangesViewType(
                    GitChangesReviewButton.PendingChangesViewTypeName),
                "The Visual Studio Git Changes view is not recognized.");
            Assert(
                !GitChangesReviewButton.IsPendingChangesViewType(
                    "Microsoft.TeamFoundation.Git.Provider.GitWindow.GitWindowView"),
                "The review button would be injected outside the commit page.");

            var root = FindRepositoryRoot();
            var commandSource = ReadCommandSource(root);
            Assert(
                commandSource.Contains("GitChangesReviewButton.Initialize(")
                && commandSource.Contains("StartCurrentChangesReviewAsync,")
                && commandSource.Contains(
                    "return RunOperationAsync(ReviewCurrentChangesAsync);"),
                "The Git Changes button no longer reuses the current-changes review workflow.");

            try
            {
                CppPilotLocalizer.Configure(1036);
                AssertEqual("Revoir avec CppPilot", CppPilotLocalizer.Text("Review with CppPilot"),
                    "The Git Changes action is not localized in French.");
                CppPilotLocalizer.Configure(1031);
                AssertEqual("Mit CppPilot prüfen", CppPilotLocalizer.Text("Review with CppPilot"),
                    "The Git Changes action is not localized in German.");
                CppPilotLocalizer.Configure(1040);
                AssertEqual("Rivedi con CppPilot", CppPilotLocalizer.Text("Review with CppPilot"),
                    "The Git Changes action is not localized in Italian.");
                CppPilotLocalizer.Configure(3082);
                AssertEqual("Revisar con CppPilot", CppPilotLocalizer.Text("Review with CppPilot"),
                    "The Git Changes action is not localized in Spanish.");
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
            }
        }

        private static void ReviewOutputFollowsUiLanguage()
        {
            var expectedLanguages = new Dictionary<string, string>
            {
                ["en"] = "English",
                ["fr"] = "French",
                ["de"] = "German",
                ["it"] = "Italian",
                ["es"] = "Spanish",
                ["unsupported"] = "English"
            };
            foreach (var expected in expectedLanguages)
            {
                var instruction = AgentPrompts.CreateReviewLanguageInstruction(expected.Key);
                Assert(
                    instruction.Contains("in " + expected.Value)
                    && instruction.Contains("file paths")
                    && instruction.Contains("[P0]"),
                    "The review-language instruction is incomplete for " + expected.Key + ".");
            }

            try
            {
                CppPilotLocalizer.Configure(1036);
                AssertEqual(
                    "Revue des modifications actuelles",
                    CppPilotLocalizer.Text("Current changes review"),
                    "The current-changes review title is not localized.");
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
            }
        }

        private static void GitChangesButtonInjectionIsIdempotent()
        {
            RunOnStaThread(() =>
            {
                try
                {
                    CppPilotLocalizer.Configure(1036);
                    var view = new System.Windows.Controls.UserControl();
                    var names = new System.Windows.NameScope();
                    System.Windows.NameScope.SetNameScope(view, names);
                    var originalEditor = new System.Windows.Controls.TextBox();
                    var commitArea = new System.Windows.Controls.Border
                    {
                        Child = originalEditor
                    };
                    view.Content = commitArea;
                    names.RegisterName(GitChangesReviewButton.CommitAreaName, commitArea);

                    Assert(GitChangesReviewButton.TryInstall(view),
                        "The review button was not injected into the Git commit area.");
                    Assert(!GitChangesReviewButton.TryInstall(view),
                        "The review button was injected more than once.");

                    var layout = commitArea.Child as System.Windows.Controls.Grid;
                    Assert(layout != null && layout.RowDefinitions.Count == 2,
                        "The injected Git commit layout is invalid.");
                    Assert(ReferenceEquals(layout!.Children[0], originalEditor),
                        "The existing Git commit editor was replaced.");
                    var actions = layout.Children
                        .OfType<System.Windows.Controls.WrapPanel>()
                        .Single();
                    var buttons = actions.Children
                        .OfType<System.Windows.Controls.Button>()
                        .ToDictionary(button => button.Name);
                    Assert(buttons.Count == 2
                        && buttons.ContainsKey(GitChangesReviewButton.ReviewButtonName)
                        && buttons.ContainsKey(GitChangesReviewButton.GenerateButtonName),
                        "The Git commit area does not contain both adjacent CppPilot actions.");
                    var button = buttons[GitChangesReviewButton.ReviewButtonName];
                    var chrome = button.Content as System.Windows.Controls.Border;
                    var buttonContent = chrome?.Child as System.Windows.Controls.StackPanel;
                    var label = buttonContent?.Children
                        .OfType<System.Windows.Controls.TextBlock>()
                        .SingleOrDefault();
                    AssertEqual(
                        "Revoir avec CppPilot",
                        label?.Text ?? string.Empty,
                        "The injected Git review button does not use the selected language.");
                    AssertEqual(
                        GitChangesReviewButton.ReviewButtonName,
                        button.Name,
                        "The injected Git review action lost its stable UI identity.");
                    Assert(button.HorizontalAlignment == System.Windows.HorizontalAlignment.Right
                            && button.BorderThickness == new System.Windows.Thickness(0)
                            && chrome != null
                            && chrome.CornerRadius.TopLeft > 0
                            && buttonContent?.Children
                                .OfType<System.Windows.Controls.Border>()
                                .Any() == true,
                        "The Git review action is no longer a compact themed secondary button.");
                    var generate = buttons[GitChangesReviewButton.GenerateButtonName];
                    var generateLabel = ((System.Windows.Controls.StackPanel)
                            ((System.Windows.Controls.Border)generate.Content).Child)
                        .Children.OfType<System.Windows.Controls.TextBlock>().Single();
                    AssertEqual("Générer le message", generateLabel.Text,
                        "The commit-message action is not localized in French.");
                    Assert(GitChangesReviewButton.TryApplyGeneratedMessage(
                            originalEditor, string.Empty, "Corriger le démarrage")
                        && originalEditor.Text == "Corriger le démarrage",
                        "A generated commit message was not inserted in the existing editor.");
                    originalEditor.Text = "Mon message";
                    Assert(!GitChangesReviewButton.TryApplyGeneratedMessage(
                            originalEditor, "Ancien message", "Écraser")
                        && originalEditor.Text == "Mon message",
                        "A generated message overwrote a draft edited during generation.");
                }
                finally
                {
                    CppPilotLocalizer.Configure(1033);
                }
            });
        }

        private static void LocalizedReviewKeepsTechnicalTokens()
        {
            var french = AgentPrompts.CreateReviewLanguageInstruction("fr");
            Assert(
                french.Contains("French")
                && french.Contains("identifiers")
                && french.Contains("compiler diagnostics"),
                "The French review instruction could alter technical tokens.");
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner is synchronous and has no synchronization context.")]
        private static void CommitMessageContextMatchesStaging()
        {
            var directory = CreateTestDirectory();
            try
            {
                RunGit(directory, "init");
                RunGit(directory, "config user.email cpppilot-tests@example.invalid");
                RunGit(directory, "config user.name CppPilot.Tests");
                var tracked = Path.Combine(directory, "tracked.cpp");
                var untracked = Path.Combine(directory, "new.cpp");
                File.WriteAllText(tracked, "int value = 1;\n");
                RunGit(directory, "add tracked.cpp");
                RunGit(directory, "commit -m baseline");
                File.WriteAllText(tracked, "int stagedValue = 2;\n");
                RunGit(directory, "add tracked.cpp");
                File.AppendAllText(tracked, "int unstagedValue = 3;\n");
                File.WriteAllText(untracked, "int untrackedValue = 4;\n");

                var git = new GitCli();
                var context = git.GetCommitMessageContextAsync(
                        directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.Contains("Staged changes:")
                    && context.Contains("stagedValue")
                    && !context.Contains("unstagedValue")
                    && !context.Contains("untrackedValue"),
                    "The commit message included changes outside the staged set.");

                RunGit(directory, "reset HEAD -- tracked.cpp");
                context = git.GetCommitMessageContextAsync(
                        directory, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Assert(context.Contains("Current unstaged and untracked changes:")
                    && context.Contains("unstagedValue")
                    && context.Contains("untrackedValue"),
                    "The commit message omitted unstaged or new files when nothing was staged.");

                RunGit(directory, "reset --hard HEAD");
                File.Delete(untracked);
                var emptyRejected = false;
                try
                {
                    git.GetCommitMessageContextAsync(directory, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException)
                {
                    emptyRejected = true;
                }
                Assert(emptyRejected,
                    "Commit message generation accepted a repository with no changes.");

                AssertEqual("Fix registration loop",
                    AgentCli.NormalizeCommitMessage("```text\nFix registration loop\n```"),
                    "The generated message kept a Markdown code fence.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        private static void GitChangesButtonSkipsUnsupportedLayouts()
        {
            RunOnStaThread(() =>
            {
                var viewWithoutCommitArea = new System.Windows.Controls.UserControl
                {
                    Content = new System.Windows.Controls.Grid()
                };
                Assert(!GitChangesReviewButton.TryInstall(viewWithoutCommitArea),
                    "The Git integration modified an unrelated Visual Studio view.");

                var viewWithEmptyCommitArea = new System.Windows.Controls.UserControl();
                var names = new System.Windows.NameScope();
                System.Windows.NameScope.SetNameScope(viewWithEmptyCommitArea, names);
                var emptyCommitArea = new System.Windows.Controls.Border();
                viewWithEmptyCommitArea.Content = emptyCommitArea;
                names.RegisterName(GitChangesReviewButton.CommitAreaName, emptyCommitArea);
                Assert(!GitChangesReviewButton.TryInstall(viewWithEmptyCommitArea),
                    "The Git integration accepted a commit area without an editor.");
                Assert(emptyCommitArea.Child == null,
                    "The unsupported Git commit layout was unexpectedly changed.");
            });
        }

        private static void GitChangesInitialDiscoveryIsTimeSliced()
        {
            RunOnStaThread(() =>
            {
                var root = new System.Windows.Controls.Grid();
                for (var index = 0; index < 200; index++)
                {
                    root.Children.Add(new System.Windows.Controls.Border
                    {
                        Child = new System.Windows.Controls.TextBlock
                        {
                            Text = index.ToString()
                        }
                    });
                }

                var pending = new Queue<System.Windows.DependencyObject>();
                pending.Enqueue(root);
                var hasMore = GitChangesReviewButton.ProcessVisualTreeBatch(
                    pending,
                    GitChangesReviewButton.VisualTreeNodesPerIdlePass,
                    out var installed);

                Assert(hasMore && pending.Count > 0 && !installed,
                    "Initial Git Changes discovery traversed the complete Visual Studio tree in one UI pass.");
                Assert(GitChangesReviewButton.VisualTreeNodesPerIdlePass <= 64,
                    "The Git Changes discovery slice can monopolize the Visual Studio UI thread.");
            });
        }
    }
}
