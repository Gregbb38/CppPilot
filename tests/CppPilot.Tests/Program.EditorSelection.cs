using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static void EditorSelectionIsNormalized()
        {
            var partial = EditorSelection.Create(
                @"C:\repo\src\widget.cpp", "int a;\r\nint b;", 12, 13, 7, "unused");
            AssertEqual("12-13", partial.StartLine + "-" + partial.EndLine,
                "A partial selection lost its lines.");
            AssertEqual("int a;\nint b;", partial.Text, "Selected line endings were not normalized.");

            // Selecting whole lines leaves the caret at column 1 of the following line.
            var wholeLines = EditorSelection.Create(
                @"C:\repo\src\widget.cpp", "int a;\r\nint b;\r\n", 12, 14, 1, "unused");
            AssertEqual("12-13", wholeLines.StartLine + "-" + wholeLines.EndLine,
                "A whole-line selection included the line after it.");
            AssertEqual("int a;\nint b;", wholeLines.Text, "A whole-line selection kept its trailing newline.");

            var caretLine = EditorSelection.Create(
                @"C:\repo\src\widget.cpp", string.Empty, 30, 30, 5, "    return value;\r\n");
            AssertEqual("30-30", caretLine.StartLine + "-" + caretLine.EndLine,
                "An empty selection did not stand for the caret line.");
            AssertEqual("    return value;", caretLine.Text, "The caret line was not used.");
            Assert(!caretLine.IsEmpty, "The caret line was treated as an empty selection.");
            Assert(EditorSelection.Create(@"C:\repo\a.cpp", "  ", 3, 3, 3, "\t").IsEmpty,
                "A blank line was not treated as empty.");

            var tooManyLines = EditorSelection.Create(
                @"C:\repo\a.cpp",
                string.Join("\n", Enumerable.Repeat("x;", EditorSelection.MaximumLines + 1)),
                1, EditorSelection.MaximumLines + 1, 3, string.Empty);
            Assert(tooManyLines.IsTooLarge, "A selection over the line limit was accepted.");
            var tooManyCharacters = EditorSelection.Create(
                @"C:\repo\a.cpp", new string('x', EditorSelection.MaximumCharacters + 1), 1, 1, 9, string.Empty);
            Assert(tooManyCharacters.IsTooLarge, "A selection over the character limit was accepted.");
            Assert(!partial.IsTooLarge, "A small selection was rejected.");

            AssertEqual("src/widget.cpp", partial.GetDisplayPath(@"C:\repo"),
                "A workspace file was not shown relative to the repository.");
            AssertEqual("src/widget.cpp", partial.GetDisplayPath(@"C:\REPO\"),
                "The repository root comparison is case or separator sensitive.");
            AssertEqual(@"C:\repo\src\widget.cpp", partial.GetDisplayPath(@"C:\other"),
                "A file outside the workspace lost its full path.");
            AssertEqual(@"C:\repo\src\widget.cpp", partial.GetDisplayPath(@"C:\re"),
                "A sibling folder sharing the root prefix was treated as the workspace.");
            AssertEqual(@"C:\repo\src\widget.cpp", partial.GetDisplayPath(null),
                "A selection without a workspace lost its path.");
        }

        private static void SelectionPromptsQuoteCodeSafely()
        {
            var selection = EditorSelection.Create(
                @"C:\repo\src\widget.cpp", "int scale(int v)\n{\n    return v * 2;\n}", 12, 15, 2, string.Empty);
            var explain = AgentPrompts.CreateSelectionExplanationPrompt("src/widget.cpp", selection, "fr");
            Assert(explain.Contains("src/widget.cpp (lines 12-15)")
                    && explain.Contains("Do not modify any files.")
                    && explain.Contains("Write your answer in French.")
                    && explain.EndsWith("```cpp\nint scale(int v)\n{\n    return v * 2;\n}\n```", StringComparison.Ordinal),
                "The explanation request lost its location, safety rule, language, or code: " + explain);
            Assert(AgentPrompts.CreateSelectionExplanationPrompt("a.cpp", selection, "en")
                    .Contains("Write your answer in English."),
                "The English explanation request lost its language.");

            var single = EditorSelection.Create(@"C:\repo\a.cpp", "x();", 7, 7, 5, string.Empty);
            Assert(AgentPrompts.CreateSelectionExplanationPrompt("a.cpp", single, "en").Contains("a.cpp (line 7)"),
                "A one-line selection was not described as a single line.");

            // Code that contains a Markdown fence must not close the quoted block early.
            var fenced = EditorSelection.Create(
                @"C:\repo\a.cpp", "auto doc = R\"(```text```)\";", 3, 3, 9, string.Empty);
            var prompt = AgentPrompts.CreateSelectionExplanationPrompt("a.cpp", fenced, "en");
            Assert(prompt.Contains("````cpp\n") && prompt.EndsWith("\n````", StringComparison.Ordinal),
                "Code containing a Markdown fence was not quoted with a longer fence: " + prompt);

            try
            {
                CppPilotLocalizer.Configure(1033);
                AssertEqual("About src/widget.cpp, lines 12-15:\n\n```cpp\nint scale(int v)\n{\n    return v * 2;\n}\n```\n\n",
                    AgentPrompts.CreateSelectionQuestionDraft("src/widget.cpp", selection),
                    "The question draft changed.");
                CppPilotLocalizer.Configure(1036);
                Assert(AgentPrompts.CreateSelectionQuestionDraft("a.cpp", single)
                        .StartsWith("À propos de a.cpp, ligne 7 :\n\n```cpp\nx();\n```", StringComparison.Ordinal),
                    "The question draft was not localized.");
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
            }
        }

        private static void EditorSelectionCommandsArePlacedInCodeEditor()
        {
            var table = XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "CppPilot", "Commands.vsct"));
            XNamespace ns = "http://schemas.microsoft.com/VisualStudio/2005-10-18/CommandTable";
            var group = table.Descendants(ns + "Group")
                .Single(element => (string?)element.Attribute("id") == "EditorSelectionGroup");
            AssertEqual("IDM_VS_CTXT_CODEWIN", (string?)group.Element(ns + "Parent")?.Attribute("id") ?? string.Empty,
                "The selection commands are not in the code editor context menu.");
            var symbols = table.Descendants(ns + "IDSymbol")
                .ToDictionary(element => (string)element.Attribute("name")!, element => (string)element.Attribute("value")!);
            foreach (var (id, value) in new[]
            {
                ("ExplainSelectionCommand", CppPilotCommands.ExplainSelectionCommandId),
                ("AskAboutSelectionCommand", CppPilotCommands.AskAboutSelectionCommandId)
            })
            {
                var button = table.Descendants(ns + "Button")
                    .Single(element => (string?)element.Attribute("id") == id);
                AssertEqual("EditorSelectionGroup", (string?)button.Element(ns + "Parent")?.Attribute("id") ?? string.Empty,
                    id + " is not placed in the editor selection group.");
                var flags = button.Elements(ns + "CommandFlag").Select(flag => flag.Value).ToArray();
                Assert(flags.Contains("DynamicVisibility") && flags.Contains("TextChanges"),
                    id + " cannot hide outside C++ files or show its translated text.");
                AssertEqual("0x" + value.ToString("X4"), symbols[id],
                    id + " has a different ID in the command table and the package.");
            }
        }

        private static void ChatAcceptsComposedAndDraftedMessages()
        {
            RunOnStaThread(() =>
            {
                var control = CreateChatControl("Earlier question");
                string? sent = null;
                control.ChatPromptRequested = (prompt, images, files) =>
                {
                    sent = prompt;
                    return Task.FromResult("Composed answer");
                };
                control.SendChatTextAsync("Explain this code").GetAwaiter().GetResult();
                AssertEqual("Explain this code", sent ?? "(nothing sent)",
                    "A composed message was not sent through the chat.");
                var transcript = ReadDocumentText(control);
                Assert(transcript.Contains("Explain this code") && transcript.Contains("Composed answer"),
                    "A composed message or its answer is missing from the transcript.");
                AssertEqual(string.Empty, control.ChatInput.Text, "The composer was not cleared after sending.");

                sent = null;
                const string draft = "About a.cpp, line 7:\n\n```cpp\nx();\n```\n\n";
                control.DraftChatText(draft);
                AssertEqual(draft, control.ChatInput.Text, "The question draft was not placed in the composer.");
                AssertEqual(draft.Length.ToString(), control.ChatInput.CaretIndex.ToString(),
                    "The caret was not placed after the drafted code.");
                Assert(control.SendChatButton.IsEnabled, "A drafted question cannot be sent.");
                Assert(sent == null, "A draft was sent before the user wrote the question.");
            });
        }
    }
}
