using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class ExplainBuildErrorsCommand
    {
        private async Task OpenCodexChatAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var dte = await package.GetServiceAsync(typeof(DTE)) as DTE2;
                if (dte == null)
                {
                    throw new InvalidOperationException("Visual Studio did not provide the DTE service.");
                }

                var workingDirectory = GetWorkingDirectory(dte);
                var chatWorkspace = workingDirectory;
                try
                {
                    chatWorkspace = await gitCli.GetRepositoryRootAsync(
                        workingDirectory,
                        CurrentOperationToken);
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    // Git context improves Codex navigation, but it is not required for
                    // free-form chat. Keep the solution, project, or document directory.
                    CppPilotLog.Info(
                        "CppPilot Chat is using the workspace directory without Git context: "
                            + exception.Message);
                }

                await EnsureChatHistoryLoadedAsync(CurrentOperationToken);
                var selectedProvider = await Task.Run(
                    preferencesStore.GetAgentProvider,
                    CurrentOperationToken).ConfigureAwait(false);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                var resumesExistingSession = activeChatConversation != null
                    && string.Equals(
                        codexChatWorkingDirectory,
                        chatWorkspace,
                        StringComparison.OrdinalIgnoreCase)
                    && string.Equals(
                        activeChatConversation.Provider,
                        selectedProvider,
                        StringComparison.Ordinal);
                if (!resumesExistingSession)
                {
                    activeChatConversation = chatHistory
                        .Where(conversation => string.Equals(
                            conversation.WorkingDirectory,
                            chatWorkspace,
                            StringComparison.OrdinalIgnoreCase)
                            && string.Equals(
                                conversation.Provider,
                                selectedProvider,
                                StringComparison.Ordinal))
                        .OrderByDescending(conversation => conversation.UpdatedUtc)
                        .FirstOrDefault()
                        ?? CreateChatConversation(chatWorkspace, selectedProvider);
                    codexChatSessionId = activeChatConversation.SessionId;
                    codexChatWorkingDirectory = activeChatConversation.WorkingDirectory;
                }

                var view = await ShowToolWindowAsync("CppPilot Chat");
                ClearFixState();
                latestWorkingDirectory = chatWorkspace;
                view.ShowChat(activeChatConversation!, GetCurrentChatHistory());
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        private async Task<string> SendCodexChatPromptAsync(
            string prompt,
            IReadOnlyList<string> imagePaths,
            IReadOnlyList<string> filePaths)
        {
            try
            {
                var workingDirectory = codexChatWorkingDirectory;
                var conversation = activeChatConversation;
                if (workingDirectory == null
                    || workingDirectory.Length == 0
                    || conversation == null)
                {
                    return "CppPilot has no active AI Chat workspace. Reopen AI Chat.";
                }

                var view = await ShowToolWindowAsync("CppPilot Chat");
                view.SetAgentProvider(conversation.Provider);
                var progress = CreateOperationProgress(view);
                latestCodexChanges = null;
                view.HideCodexChangesReview();
                var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory);
                var codexPrompt = await Task.Run(
                    () => ChatFileAttachments.AddToPrompt(
                        prompt,
                        filePaths,
                        workingDirectory),
                    CurrentOperationToken);
                var chatModel = await Task.Run(
                    () => preferencesStore.GetAgentModel(conversation.Provider),
                    CurrentOperationToken).ConfigureAwait(false);
                var turn = await codexCli.ChatAsync(
                    codexPrompt,
                    codexChatSessionId,
                    imagePaths,
                    workingDirectory,
                    progress,
                    CurrentOperationToken,
                    conversation.Provider,
                    chatModel);
                codexChatSessionId = turn.SessionId;
                if (activeChatConversation != null)
                {
                    activeChatConversation.SessionId = turn.SessionId;
                }

                await RememberCodexChangesAsync(snapshot, view);

                return turn.Response;
            }
            catch (OperationCanceledException)
            {
                return "The AI turn was cancelled.";
            }
            catch (Exception exception)
            {
                return "CppPilot could not complete the AI turn: " + exception.Message;
            }
        }

        private async Task StartNewCodexChatAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var workingDirectory = codexChatWorkingDirectory;
            if (string.IsNullOrWhiteSpace(workingDirectory))
            {
                return;
            }

            var selectedProvider = await Task.Run(
                preferencesStore.GetAgentProvider,
                CurrentOperationToken).ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                CurrentOperationToken);
            activeChatConversation = CreateChatConversation(
                workingDirectory!,
                selectedProvider);
            codexChatSessionId = null;
            toolWindowControl?.ShowChat(activeChatConversation, GetCurrentChatHistory());
            await SaveChatHistoryAsync();
        }

        private async Task UpdateChatTranscriptAsync(
            IReadOnlyList<ChatHistoryMessage> messages)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                CurrentOperationToken);
            var conversation = activeChatConversation;
            if (conversation == null)
            {
                return;
            }

            conversation.Messages = messages.Select(CloneChatMessage).ToList();
            conversation.SessionId = codexChatSessionId;
            conversation.UpdatedUtc = DateTime.UtcNow;
            var firstPrompt = conversation.Messages.FirstOrDefault(
                message => string.Equals(
                    message.Author,
                    "You",
                    StringComparison.OrdinalIgnoreCase));
            if (firstPrompt != null)
            {
                conversation.Title = CreateChatTitle(firstPrompt.Text);
            }

            await SaveChatHistoryAsync();
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            RefreshChatHistorySelector();
        }

        private async Task SelectChatConversationAsync(string conversationId)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                CurrentOperationToken);
            var conversation = chatHistory.FirstOrDefault(
                candidate => candidate.Id == conversationId);
            if (conversation == null
                || !string.Equals(
                    conversation.WorkingDirectory,
                    codexChatWorkingDirectory,
                    StringComparison.OrdinalIgnoreCase)
                || (activeChatConversation != null
                    && !string.Equals(
                        conversation.Provider,
                        activeChatConversation.Provider,
                        StringComparison.Ordinal)))
            {
                return;
            }

            activeChatConversation = conversation;
            codexChatSessionId = conversation.SessionId;
            codexChatWorkingDirectory = conversation.WorkingDirectory;
            latestWorkingDirectory = conversation.WorkingDirectory;
            toolWindowControl?.ShowChat(conversation, GetCurrentChatHistory());
        }

        private async Task DeleteChatConversationAsync(string conversationId)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var conversation = chatHistory.FirstOrDefault(
                candidate => candidate.Id == conversationId);
            if (conversation == null)
            {
                return;
            }

            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                "Delete this conversation from CppPilot history?\n\n"
                    + conversation.Title,
                "CppPilot: Delete Conversation",
                OLEMSGICON.OLEMSGICON_WARNING,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_SECOND);
            if (confirmation != (int)VSConstants.MessageBoxResult.IDYES)
            {
                return;
            }

            chatHistory.Remove(conversation);
            var replacement = GetCurrentChatHistory().FirstOrDefault();
            if (replacement == null)
            {
                replacement = CreateChatConversation(
                    codexChatWorkingDirectory ?? conversation.WorkingDirectory,
                    conversation.Provider);
            }

            activeChatConversation = replacement;
            codexChatSessionId = replacement.SessionId;
            codexChatWorkingDirectory = replacement.WorkingDirectory;
            toolWindowControl?.ShowChat(replacement, GetCurrentChatHistory());
            await SaveChatHistoryAsync();
        }

        private ChatConversation CreateChatConversation(
            string workingDirectory,
            string? provider = null)
        {
            var conversation = new ChatConversation
            {
                Provider = AgentCliProvider.Normalize(
                    provider ?? preferencesStore.GetConfiguredAgentProvider()),
                WorkingDirectory = workingDirectory
            };
            chatHistory.Add(conversation);
            return conversation;
        }

        private async Task EnsureChatHistoryLoadedAsync(CancellationToken cancellationToken)
        {
            if (chatHistoryLoaded)
            {
                return;
            }

            var loadedHistory = await Task.Run(
                chatHistoryStore.Load,
                cancellationToken).ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (chatHistoryLoaded)
            {
                return;
            }

            chatHistory.AddRange(loadedHistory);
            chatHistoryLoaded = true;
        }

        private IReadOnlyList<ChatConversation> GetCurrentChatHistory()
        {
            var workingDirectory = codexChatWorkingDirectory
                ?? activeChatConversation?.WorkingDirectory;
            var provider = activeChatConversation?.Provider
                ?? preferencesStore.GetConfiguredAgentProvider();
            return chatHistory
                .Where(conversation => string.Equals(
                    conversation.WorkingDirectory,
                    workingDirectory,
                    StringComparison.OrdinalIgnoreCase)
                    && string.Equals(
                        conversation.Provider,
                        provider,
                        StringComparison.Ordinal))
                .OrderByDescending(conversation => conversation.UpdatedUtc)
                .ToArray();
        }

        private async Task SaveChatHistoryAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                package.DisposalToken);
            var snapshotStopwatch = Stopwatch.StartNew();
            var snapshot = chatHistory.Select(CloneChatConversation).ToArray();
            snapshotStopwatch.Stop();
            if (snapshotStopwatch.ElapsedMilliseconds >= 250)
            {
                CppPilotLog.Info(
                    "Snapshot chat history took "
                    + snapshotStopwatch.ElapsedMilliseconds
                    + " ms on the UI thread.");
            }

            var saveStopwatch = Stopwatch.StartNew();
            await chatHistoryPersistence.RunAsync(
                () => chatHistoryStore.Save(snapshot)).ConfigureAwait(false);

            saveStopwatch.Stop();
            if (saveStopwatch.ElapsedMilliseconds >= 250)
            {
                CppPilotLog.Info(
                    "Save chat history took "
                    + saveStopwatch.ElapsedMilliseconds
                    + " ms off the UI thread.");
            }
        }

        private static ChatConversation CloneChatConversation(ChatConversation conversation)
        {
            return new ChatConversation
            {
                Id = conversation.Id,
                Title = conversation.Title,
                SessionId = conversation.SessionId,
                Provider = conversation.Provider,
                WorkingDirectory = conversation.WorkingDirectory,
                UpdatedUtc = conversation.UpdatedUtc,
                Messages = conversation.Messages.Select(CloneChatMessage).ToList()
            };
        }

        private void RefreshChatHistorySelector()
        {
            var conversation = activeChatConversation;
            if (conversation != null)
            {
                toolWindowControl?.UpdateChatHistoryList(
                    conversation.Id,
                    GetCurrentChatHistory());
            }
        }

        private static ChatHistoryMessage CloneChatMessage(ChatHistoryMessage message)
        {
            return new ChatHistoryMessage
            {
                Author = message.Author,
                Text = message.Text,
                ImagePaths = message.ImagePaths.ToList(),
                FilePaths = message.FilePaths.ToList()
            };
        }

        private static string CreateChatTitle(string prompt)
        {
            var title = string.Join(
                " ",
                (prompt ?? string.Empty)
                    .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            const int maximumLength = 60;
            return title.Length <= maximumLength
                ? (title.Length == 0 ? "New conversation" : title)
                : title.Substring(0, maximumLength).TrimEnd() + "...";
        }
    }
}
