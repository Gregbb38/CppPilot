using System;
using System.IO;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class ExplainBuildErrorsCommand
    {
        private async Task ReviewCurrentChangesAsync()
        {
            await ReviewChangesAsync(uncommitted: true, baseBranch: null);
        }

        private async Task ReviewBranchChangesAsync()
        {
            await ReviewChangesAsync(uncommitted: false, baseBranch: null);
        }

        private async Task ReviewEntireCurrentFileAsync()
        {
            await ReviewCurrentFileAsync(changesOnly: false);
        }

        private async Task ReviewCurrentFileChangesAsync()
        {
            await ReviewCurrentFileAsync(changesOnly: true);
        }

        private async Task ReviewCurrentFileAsync(bool changesOnly)
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var view = await ShowToolWindowAsync("CppPilot Review");
                ClearFixState();
                var activeFile = GetActiveFilePath(dte);
                var context = await gitCli.GetFileReviewContextAsync(
                    activeFile,
                    GetWorkingDirectory(dte),
                    changesOnly,
                    CurrentOperationToken);
                latestWorkingDirectory = context.RepositoryRoot;

                var scopeLabel = changesOnly ? "Changes in current file" : "Entire file";
                view.ShowReviewing(
                    "Reviewing | Scope: "
                        + scopeLabel
                        + " | File: "
                        + context.RelativePath
                        + "...");
                if (changesOnly && string.IsNullOrWhiteSpace(context.Patch))
                {
                    view.ShowReviewResult(
                        "Review | Scope: Changes in current file | File: "
                            + context.RelativePath,
                        "No Git changes were found in the current file.",
                        canFix: false);
                    return;
                }

                var progress = CreateOperationProgress(view);
                var review = changesOnly
                    ? await codexCli.ReviewFileChangesAsync(
                        context.RelativePath,
                        context.Patch,
                        CppPilotLocalizer.Language,
                        context.RepositoryRoot,
                        progress,
                        CurrentOperationToken)
                    : await codexCli.ReviewEntireFileAsync(
                        context.RelativePath,
                        CppPilotLocalizer.Language,
                        context.RepositoryRoot,
                        progress,
                        CurrentOperationToken);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var hasFindings = ReviewFindings.HasFindings(review);
                latestReviewFindings = hasFindings ? review : null;
                latestReviewedPatch = hasFindings && changesOnly ? context.Patch : null;
                latestReviewScope = hasFindings
                    ? scopeLabel + ": " + context.RelativePath
                    : null;
                view.ShowReviewResult(
                    "Review | Scope: "
                        + scopeLabel
                        + " | File: "
                        + context.RelativePath,
                    review,
                    canFix: hasFindings);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task ReviewChangesAsync(bool uncommitted, string? baseBranch)
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var view = await ShowToolWindowAsync("CppPilot Review");
                ClearFixState();
                var workingDirectory = GetWorkingDirectory(dte);
                latestWorkingDirectory = workingDirectory;
                string? currentBranch = null;

                if (!uncommitted)
                {
                    view.ShowReviewing("Detecting the closest parent branch...");
                    try
                    {
                        var branchContext = await gitCli.DetectBranchContextAsync(
                            workingDirectory,
                            CurrentOperationToken);
                        currentBranch = branchContext.CurrentBranch;
                        baseBranch = branchContext.BaseBranch;
                    }
                    catch (GitParentSelectionRequiredException selection)
                    {
                        currentBranch = selection.CurrentBranch;
                        var reason = selection.Message;
                        string? previousSelection = null;
                        while (true)
                        {
                            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                                CurrentOperationToken);
                            var dialog = new BranchParentSelectionDialog(
                                currentBranch,
                                reason,
                                selection.Candidates,
                                previousSelection);
#if VS2019
                            var ownerHandle = new IntPtr(dte.MainWindow.HWnd);
#else
                            var ownerHandle = dte.MainWindow.HWnd;
#endif
                            if (ownerHandle == IntPtr.Zero)
                            {
                                throw new InvalidOperationException(
                                    "Visual Studio did not provide a window handle for the review dialog.");
                            }

                            new System.Windows.Interop.WindowInteropHelper(dialog)
                                .Owner = ownerHandle;
                            if (dialog.ShowDialog() != true)
                            {
                                view.ShowCancelled();
                                return;
                            }

                            previousSelection = dialog.SelectedParent;
                            try
                            {
                                await gitCli.ValidateBranchReviewBaseAsync(
                                    previousSelection,
                                    workingDirectory,
                                    CurrentOperationToken);
                                baseBranch = previousSelection;
                                break;
                            }
                            catch (InvalidOperationException invalidSelection)
                            {
                                reason = invalidSelection.Message;
                            }
                        }
                    }
                }

                var reviewTitle = uncommitted
                    ? "Reviewing current Git changes..."
                    : "Reviewing | Current: "
                        + currentBranch
                        + " | Parent: "
                        + baseBranch
                        + "...";
                view.ShowReviewing(reviewTitle);
                string? branchDiff = null;
                if (!uncommitted)
                {
                    branchDiff = await gitCli.GetBranchDiffAsync(
                        baseBranch!,
                        workingDirectory,
                        CurrentOperationToken);
                    if (string.IsNullOrWhiteSpace(branchDiff))
                    {
                        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                            CurrentOperationToken);
                        view.ShowReviewResult(
                            "Branch review | Current: "
                                + currentBranch
                                + " | Parent: "
                                + baseBranch,
                            "No committed branch changes were found.",
                            canFix: false);
                        return;
                    }
                }

                var progress = CreateOperationProgress(view);
                var review = await codexCli.ReviewAsync(
                    uncommitted,
                    baseBranch,
                    branchDiff,
                    CppPilotLocalizer.Language,
                    workingDirectory,
                    progress,
                    CurrentOperationToken);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var hasFindings = ReviewFindings.HasFindings(review);
                latestReviewFindings = hasFindings ? review : null;
                latestReviewedPatch = hasFindings ? branchDiff : null;
                latestReviewScope = hasFindings
                    ? (uncommitted
                        ? "current staged, unstaged, and untracked changes"
                        : "branch diff " + baseBranch + "...HEAD")
                    : null;
                view.ShowReviewResult(
                    uncommitted
                        ? "Current changes review"
                        : "Branch review | Current: "
                            + currentBranch
                            + " | Parent: "
                            + baseBranch,
                    review,
                    canFix: hasFindings);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task FixReviewFindingsAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var findings = latestReviewFindings;
                var workingDirectory = latestWorkingDirectory;
                var reviewScope = latestReviewScope;
                if (findings == null
                    || findings.Length == 0
                    || workingDirectory == null
                    || workingDirectory.Length == 0
                    || reviewScope == null
                    || reviewScope.Length == 0)
                {
                    return;
                }

                var view = await ShowToolWindowAsync("CppPilot Review");
                view.ShowFixingReview();
                var progress = CreateOperationProgress(view);
                var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory);
                var fixSummary = await codexCli.FixReviewAsync(
                    findings,
                    latestReviewedPatch,
                    reviewScope,
                    CppPilotLocalizer.Language,
                    workingDirectory,
                    progress,
                    CurrentOperationToken);
                var changes = await FindCodexChangesAsync(snapshot);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                ClearFixState();
                view.ShowReviewFixApplied(fixSummary);
                OfferCodexChangesReview(view, changes);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }
    }
}
