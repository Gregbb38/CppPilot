using System.Runtime.InteropServices;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
    {
        // Opens a new AI Chat conversation that explains the code selected in the C++ editor,
        // or the caret line.
        private async Task ExplainSelectionAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            var selection = TryCaptureSelection(dte);
            if (selection == null || selection.IsEmpty)
            {
                return;
            }

            if (selection.IsTooLarge)
            {
                VsShellUtilities.ShowMessageBox(
                    package,
                    CppPilotLocalizer.Format(
                        "Select at most {0} lines and {1} characters to ask CppPilot about code.",
                        EditorSelection.MaximumLines,
                        EditorSelection.MaximumCharacters),
                    "CppPilot",
                    OLEMSGICON.OLEMSGICON_INFO,
                    OLEMSGBUTTON.OLEMSGBUTTON_OK,
                    OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
                return;
            }

            if (!await RunOperationAsync(
                    () => OpenChatAsync(
                        startNewConversation: true,
                        origin: ChatConversation.ExplanationOrigin),
                    operationName: nameof(OpenChatAsync))
                || activeChatConversation == null)
            {
                return;
            }

            var view = await ShowToolWindowAsync("CppPilot Chat");
            var displayPath = selection.GetDisplayPath(chatWorkingDirectory);
            await view.SendChatTextAsync(
                AgentPrompts.CreateSelectionExplanationMessage(displayPath, selection),
                AgentPrompts.CreateSelectionExplanationPrompt(
                    displayPath,
                    selection,
                    CppPilotLocalizer.Language));
        }

        // Opens a new AI Chat conversation that starts from the displayed operation result.
        private async Task ContinueInChatAsync(string title, string result)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            if (!await RunOperationAsync(
                    () => OpenChatAsync(
                        startNewConversation: true,
                        origin: ChatConversation.FollowUpOrigin),
                    operationName: nameof(OpenChatAsync))
                || activeChatConversation == null)
            {
                return;
            }

            activeChatConversation.Title = CreateChatTitle(title);
            var view = await ShowToolWindowAsync("CppPilot Chat");
            await view.ShowChatFollowUpAsync(title, result);
        }

        private static EditorSelection? TryCaptureSelection(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var document = dte.ActiveDocument;
                if (!IsCppDocument(document) || !(document.Selection is TextSelection selection))
                {
                    return null;
                }

                var caretLine = string.Empty;
                if (selection.IsEmpty)
                {
                    var line = selection.ActivePoint.Line;
                    caretLine = selection.ActivePoint.CreateEditPoint().GetLines(line, line + 1);
                }

                return EditorSelection.Create(
                    document.FullName,
                    selection.Text,
                    selection.TopLine,
                    selection.BottomLine,
                    selection.BottomPoint.LineCharOffset,
                    caretLine);
            }
            catch (COMException)
            {
                return null;
            }
        }
    }
}
