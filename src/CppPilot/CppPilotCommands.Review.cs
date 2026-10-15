using System;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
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
                var reviewTitle = "File review | " + CppPilotLocalizer.Format("Scope: {0}", CppPilotLocalizer.Text(scopeLabel))
                    + " | " + CppPilotLocalizer.Format("File: {0}", context.RelativePath);
                view.ShowReviewing(reviewTitle);
                if (changesOnly && string.IsNullOrWhiteSpace(context.Patch))
                {
                    view.ShowReviewResult(
                        reviewTitle,
                        "No Git changes were found in the current file.",
                        canFix: false);
                    return;
                }

                var progress = CreateOperationProgress(view);
                var review = changesOnly
                    ? await agentCli.ReviewFileChangesAsync(
                        context.RelativePath,
                        context.Patch,
                        CppPilotLocalizer.Language,
                        context.RepositoryRoot,
                        progress,
                        CurrentOperationToken)
                    : await agentCli.ReviewEntireFileAsync(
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
                    reviewTitle,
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
                    ? "Current changes review"
                    : "Branch review | " + CppPilotLocalizer.Format("Current: {0}", currentBranch ?? string.Empty)
                        + " | " + CppPilotLocalizer.Format("Parent: {0}", baseBranch ?? string.Empty);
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
                            reviewTitle,
                            "No committed branch changes were found.",
                            canFix: false);
                        return;
                    }
                }

                var progress = CreateOperationProgress(view);
                var review = await agentCli.ReviewAsync(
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
                    reviewTitle,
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
                var fixSummary = await agentCli.FixReviewAsync(
                    findings,
                    latestReviewedPatch,
                    reviewScope,
                    CppPilotLocalizer.Language,
                    workingDirectory,
                    progress,
                    CurrentOperationToken);
                var changes = await FindAgentChangesAsync(snapshot);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                ClearFixState();
                view.ShowReviewFixApplied(fixSummary);
                OfferAgentChangesReview(view, changes);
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
