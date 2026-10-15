using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
    {
        private async Task<GitWorkspaceSnapshot?> TryCaptureWorkspaceSnapshotAsync(
            string workingDirectory)
        {
            try
            {
                return await gitCli.CaptureWorkspaceSnapshotAsync(
                    workingDirectory,
                    CurrentOperationToken);
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                CppPilotLog.Info(
                    "CppPilot could not capture the Git state before an AI action: "
                        + exception.Message);
                return null;
            }
        }

        private async Task<GitActionChanges?> FindAgentChangesAsync(
            GitWorkspaceSnapshot? snapshot)
        {
            if (snapshot == null)
            {
                return null;
            }

            try
            {
                return await gitCli.FindChangesSinceAsync(snapshot, CurrentOperationToken);
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                CppPilotLog.Info(
                    "CppPilot could not compare the Git state after an AI action: "
                        + exception.Message);
                return null;
            }
        }

        private async Task RememberAgentChangesAsync(
            GitWorkspaceSnapshot? snapshot,
            CppPilotToolWindowControl view)
        {
            var changes = await FindAgentChangesAsync(snapshot);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            OfferAgentChangesReview(view, changes);
        }

        private void OfferAgentChangesReview(
            CppPilotToolWindowControl view,
            GitActionChanges? changes)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (changes == null || !changes.HasChanges)
            {
                return;
            }

            latestAgentChanges = changes;
            view.OfferAgentChangesReview(
                changes.ExclusiveFiles.Count,
                changes.MixedFiles.Count);
            view.AppendActivity(CreateAgentChangesActivity(
                changes.ExclusiveFiles.Count,
                changes.MixedFiles.Count));
        }

        internal static string CreateAgentChangesActivity(
            int isolatedFileCount,
            int mixedFileCount)
        {
            var message = "Detected "
                + (isolatedFileCount + mixedFileCount)
                + " file(s) changed during this AI action.";
            if (mixedFileCount > 0)
            {
                message += " Files with pre-existing changes will be excluded from the isolated review.";
            }

            return message + (isolatedFileCount > 0
                ? " Review and undo actions are available under More actions."
                : " Inspect mixed changes is available under More actions.");
        }

        private async Task ReviewLatestAgentChangesAsync()
        {
            var changes = latestAgentChanges;
            if (changes == null || !changes.HasChanges)
            {
                return;
            }

            var view = await ShowToolWindowAsync("CppPilot Review");
            if (changes.ExclusiveFiles.Count == 0)
            {
                view.ShowReviewResult(
                    "AI changes review",
                    "AI changes cannot be isolated.\n\n"
                        + "The AI changed only files that already had local modifications. CppPilot "
                        + "will not attribute their complete Git diff to the AI. Run Review Changes "
                        + "to review the combined worktree instead.\n\nFiles: "
                        + string.Join(", ", changes.MixedFiles),
                    canFix: false);
                return;
            }

            var reviewTitle = "AI changes review | Files: " + changes.ExclusiveFiles.Count;
            view.ShowReviewing(reviewTitle);
            var patch = await gitCli.GetChangesPatchAsync(changes, CurrentOperationToken);
            if (string.IsNullOrWhiteSpace(patch))
            {
                view.ShowReviewResult(
                    reviewTitle,
                    "No remaining isolated patch was found. The files may have been restored or committed.",
                    canFix: false);
                return;
            }

            var review = await agentCli.ReviewAgentChangesAsync(
                patch,
                CppPilotLocalizer.Language,
                changes.RepositoryRoot,
                CreateOperationProgress(view),
                CurrentOperationToken);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var hasFindings = ReviewFindings.HasFindings(review);
            latestReviewFindings = hasFindings ? review : null;
            latestReviewedPatch = hasFindings ? patch : null;
            latestReviewScope = hasFindings ? "latest isolated AI action" : null;
            latestWorkingDirectory = changes.RepositoryRoot;
            view.ShowReviewResult(reviewTitle, review, canFix: hasFindings);
        }

        private async Task UndoLatestAgentChangesAsync()
        {
            var changes = latestAgentChanges;
            if (changes == null || changes.ExclusiveFiles.Count == 0)
            {
                return;
            }

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                CppPilotLocalizer.Format(
                    "Undo changes in {0} file(s) from the latest AI action?\n\n"
                        + "Files modified again since that action will make the operation stop. "
                        + "Files with pre-existing changes are excluded. Newly created files are "
                        + "moved to a recoverable local backup.",
                    changes.ExclusiveFiles.Count),
                CppPilotLocalizer.Text("CppPilot: Undo AI Changes"),
                OLEMSGICON.OLEMSGICON_WARNING,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_SECOND);
            if (confirmation != (int)VSConstants.MessageBoxResult.IDYES)
            {
                return;
            }

            var view = await ShowToolWindowAsync("CppPilot");
            view.ShowUndoingAgentChanges();
            var result = await gitCli.RestoreActionChangesAsync(
                changes,
                CurrentOperationToken);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            latestAgentChanges = null;
            var details = result.RestoredFiles.Count
                + " file(s) restored."
                + (result.BackupDirectory == null
                    ? string.Empty
                    : "\n\nNew files were moved to this backup:\n" + result.BackupDirectory)
                + (changes.MixedFiles.Count == 0
                    ? string.Empty
                    : "\n\n"
                        + changes.MixedFiles.Count
                        + " mixed file(s) were left untouched.");
            view.ShowAgentChangesUndone(details);
        }
    }
}
