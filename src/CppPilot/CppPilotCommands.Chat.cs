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
    internal sealed partial class CppPilotCommands
    {
        private Task OpenChatAsync()
        {
            return OpenChatAsync(startNewConversation: false);
        }

        private async Task OpenChatAsync(bool startNewConversation, string? origin = null)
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
                        chatWorkingDirectory,
                        chatWorkspace,
                        StringComparison.OrdinalIgnoreCase)
                    && string.Equals(
                        activeChatConversation.Provider,
                        selectedProvider,
                        StringComparison.Ordinal);
                if (startNewConversation)
                {
                    activeChatConversation = CreateChatConversation(chatWorkspace, selectedProvider);
                    activeChatConversation.Origin = origin;
                    ChatHistoryStore.RemoveOldExplanations(chatHistory, activeChatConversation);
                    chatSessionId = null;
                    chatWorkingDirectory = chatWorkspace;
                }
                else if (!resumesExistingSession)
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
                    chatSessionId = activeChatConversation.SessionId;
                    chatWorkingDirectory = activeChatConversation.WorkingDirectory;
                }

                var view = await ShowToolWindowAsync("CppPilot Chat");
                ClearFixState();
                latestWorkingDirectory = chatWorkspace;
                view.ShowChat(activeChatConversation!, GetCurrentChatHistory());
                if (startNewConversation)
                {
                    await SaveChatHistoryAsync();
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                        CurrentOperationToken);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                await ShowExceptionAsync(exception);
            }
        }

        // Codex and Claude ask their questions during a chat turn; the answers go back to them.
        private async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?> AskAgentQuestionsAsync(
            AgentQuestionRequest request,
            CancellationToken cancellationToken)
        {
            if (request.Questions.Count == 0)
            {
                return null;
            }

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var view = await ShowToolWindowAsync("CppPilot Chat");
            CppPilotLog.Info(request.Provider + " asked " + request.Questions.Count + " question(s) in the chat.");
            return await view.AskQuestionsAsync(request, cancellationToken);
        }

        private async Task<string> SendChatMessageAsync(
            string prompt,
            IReadOnlyList<string> imagePaths,
            IReadOnlyList<string> filePaths)
        {
            try
            {
                var workingDirectory = chatWorkingDirectory;
                var conversation = activeChatConversation;
                if (workingDirectory == null
                    || workingDirectory.Length == 0
                    || conversation == null)
                {
                    return CppPilotLocalizer.Text("CppPilot has no active AI Chat workspace. Reopen AI Chat.");
                }

                var view = await ShowToolWindowAsync("CppPilot Chat");
                view.SetAgentProvider(conversation.Provider);
                var progress = CreateOperationProgress(view);
                latestAgentChanges = null;
                view.HideAgentChangesReview();
                // Each step is logged: a request that never answers shows where it stopped.
                var snapshotTimer = System.Diagnostics.Stopwatch.StartNew();
                var snapshot = await TryCaptureWorkspaceSnapshotAsync(workingDirectory);
                CppPilotLog.Info("Chat phase capture Git state completed in " + snapshotTimer.Elapsed + ".");
                // A new Continue in chat session starts from the result it continues.
                var followUp = string.Equals(conversation.Origin, ChatConversation.FollowUpOrigin, StringComparison.Ordinal)
                    && string.IsNullOrEmpty(chatSessionId)
                    ? conversation.Messages.FirstOrDefault(message => message.Author == AgentPrompts.FollowUpAuthor)
                    : null;
                if (followUp != null)
                {
                    prompt = AgentPrompts.CreateFollowUpPrompt(followUp.Text, prompt);
                }
                var chatPrompt = await Task.Run(
                    () => ChatFileAttachments.AddToPrompt(
                        prompt,
                        filePaths,
                        workingDirectory),
                    CurrentOperationToken);
                var chatModel = await Task.Run(
                    () => preferencesStore.GetAgentModel(conversation.Provider),
                    CurrentOperationToken).ConfigureAwait(false);
                CppPilotLog.Info("Chat phase starting " + conversation.Provider + ".");
                var turn = await agentCli.ChatAsync(
                    chatPrompt,
                    chatSessionId,
                    imagePaths,
                    workingDirectory,
                    progress,
                    CurrentOperationToken,
                    conversation.Provider,
                    chatModel);
                chatSessionId = turn.SessionId;
                if (activeChatConversation != null)
                {
                    activeChatConversation.SessionId = turn.SessionId;
                }

                await RememberAgentChangesAsync(snapshot, view);

                return turn.Response;
            }
            catch (OperationCanceledException)
            {
                return CppPilotLocalizer.Text("The AI turn was cancelled.");
            }
            catch (Exception exception)
            {
                return CppPilotLocalizer.Format("CppPilot could not complete the AI turn: {0}", exception.Message);
            }
        }

        private async Task StartNewChatAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var workingDirectory = chatWorkingDirectory;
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
            chatSessionId = null;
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
            conversation.SessionId = chatSessionId;
            conversation.UpdatedUtc = DateTime.UtcNow;
            var firstPrompt = conversation.Messages.FirstOrDefault(
                message => string.Equals(
                    message.Author,
                    "You",
                    StringComparison.OrdinalIgnoreCase));
            // A follow-up keeps the title of the result it continues.
            if (firstPrompt != null
                && !string.Equals(conversation.Origin, ChatConversation.FollowUpOrigin, StringComparison.Ordinal))
            {
                conversation.Title = CreateChatTitle(firstPrompt.Text, conversation.Origin);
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
                    chatWorkingDirectory,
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
            chatSessionId = conversation.SessionId;
            chatWorkingDirectory = conversation.WorkingDirectory;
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
                CppPilotLocalizer.Format("Delete this conversation from CppPilot history?\n\n{0}", conversation.Title),
                CppPilotLocalizer.Text("CppPilot: Delete Conversation"),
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
                    chatWorkingDirectory ?? conversation.WorkingDirectory,
                    conversation.Provider);
            }

            activeChatConversation = replacement;
            chatSessionId = replacement.SessionId;
            chatWorkingDirectory = replacement.WorkingDirectory;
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
            var workingDirectory = chatWorkingDirectory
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
                Origin = conversation.Origin,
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

        // An explanation is titled by its first line, which names the file and lines; the
        // quoted code below it would make every explanation title look alike.
        internal static string CreateChatTitle(string prompt, string? origin = null)
        {
            var text = prompt ?? string.Empty;
            if (string.Equals(origin, ChatConversation.ExplanationOrigin, StringComparison.Ordinal))
            {
                text = text.Split('\n')[0];
            }

            var title = string.Join(
                " ",
                text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            const int maximumLength = 60;
            return title.Length <= maximumLength
                ? (title.Length == 0 ? CppPilotLocalizer.Text("New conversation") : title)
                : title.Substring(0, maximumLength).TrimEnd() + "...";
        }
    }
}
