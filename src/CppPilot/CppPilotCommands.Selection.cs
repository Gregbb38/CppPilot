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
        // Opens a new AI Chat conversation on the code selected in the C++ editor. Explain sends a ready-made
        // request; otherwise the code is left in the composer for the user's question.
        private async Task AskAboutSelectionAsync(bool explain)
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
                    () => OpenChatAsync(startNewConversation: true),
                    operationName: nameof(OpenChatAsync))
                || activeChatConversation == null)
            {
                return;
            }

            var view = await ShowToolWindowAsync("CppPilot Chat");
            var displayPath = selection.GetDisplayPath(chatWorkingDirectory);
            if (explain)
            {
                await view.SendChatTextAsync(AgentPrompts.CreateSelectionExplanationPrompt(
                    displayPath,
                    selection,
                    CppPilotLocalizer.Language));
            }
            else
            {
                view.DraftChatText(AgentPrompts.CreateSelectionQuestionDraft(displayPath, selection));
            }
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
