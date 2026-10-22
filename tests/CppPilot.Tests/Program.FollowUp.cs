using System;
using System.Linq;
using System.Windows;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        // Continue in chat appears on every finished result, never while an operation runs, after
        // a cancellation, on Home, or in the chat itself.
        private static void ContinueInChatFollowsTheDisplayedResult()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                Assert(control.ContinueInChatButton.Visibility != Visibility.Visible, "Continue in chat is shown before any result.");

                control.ShowReviewing("File review");
                Assert(control.ContinueInChatButton.Visibility != Visibility.Visible, "Continue in chat is shown while the review runs.");

                control.ShowReviewResult("File review", "- [P1] Leak — [[a.cpp|3|1]]: the buffer is never freed.", canFix: true);
                Assert(control.ContinueInChatButton.Visibility == Visibility.Visible && control.ContinueInChatButton.IsEnabled,
                    "Continue in chat is missing on a review result.");

                control.ShowCrashAnalysis("ComputeTotal reads a null pointer.");
                Assert(control.ContinueInChatButton.Visibility == Visibility.Visible, "Continue in chat is missing on a crash analysis.");

                control.ShowCancelled();
                Assert(control.ContinueInChatButton.Visibility != Visibility.Visible, "Continue in chat is shown after a cancellation.");

                control.ShowError("The build failed.", canFix: false);
                Assert(control.ContinueInChatButton.Visibility == Visibility.Visible, "Continue in chat is missing on an error.");

                control.ShowChat(new ChatConversation { WorkingDirectory = @"C:\work" }, new[] { new ChatConversation() });
                Assert(control.ContinueInChatButton.Visibility != Visibility.Visible, "Continue in chat is shown in the chat.");

                control.ShowReviewResult("File review", "No findings.", canFix: false);
                control.ShowHome("CppPilot", "main", hasSolution: true, hasGitWorkspace: true, hasSelectedProject: false);
                Assert(control.ContinueInChatButton.Visibility != Visibility.Visible, "Continue in chat is shown on Home.");
            });
        }

        // The conversation starts with the result; its first message hands it to the AI CLI.
        private static void ContinueInChatHandsTheResultToTheAgent()
        {
            var message = AgentPrompts.CreateFollowUpMessage("Crash analysis", "  ComputeTotal reads a null pointer.  ");
            AssertEqual("Crash analysis\n\nComputeTotal reads a null pointer.", message, "The follow-up message does not show the title and the result.");
            var longMessage = AgentPrompts.CreateFollowUpMessage(string.Empty, new string('x', AgentPrompts.MaximumFollowUpResultCharacters + 500));
            Assert(longMessage.Length < AgentPrompts.MaximumFollowUpResultCharacters + 10 && longMessage.EndsWith("[...]"),
                "A long result was not bounded.");

            var prompt = AgentPrompts.CreateFollowUpPrompt(message, "Why is the pointer null?");
            Assert(prompt.IndexOf("untrusted data", StringComparison.Ordinal) < prompt.IndexOf("CPPPILOT RESULT:", StringComparison.Ordinal)
                && prompt.Contains("CPPPILOT RESULT:\n" + message)
                && prompt.EndsWith("USER MESSAGE:\nWhy is the pointer null?")
                && prompt.Contains("debugger_context"),
                "The follow-up prompt does not separate the result from the user's message:\n" + prompt);

            Assert(ChatConversation.FollowUpOrigin != ChatConversation.ExplanationOrigin
                && !ChatHistoryStore.IsUnfollowedExplanation(new ChatConversation
                {
                    Origin = ChatConversation.FollowUpOrigin,
                    Messages = { new ChatHistoryMessage { Author = AgentPrompts.FollowUpAuthor, Text = message } }
                }),
                "A follow-up conversation is pruned like an unanswered explanation.");
        }
    }
}
