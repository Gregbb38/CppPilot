using System;
using System.Collections.Generic;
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
                var message = AgentPrompts.CreateSelectionExplanationMessage("src/widget.cpp", selection);
                AssertEqual("Explain src/widget.cpp, lines 12-15\n\n```cpp\nint scale(int v)\n{\n    return v * 2;\n}\n```",
                    message, "The explanation shown in the transcript changed.");
                AssertEqual("Explain src/widget.cpp, lines 12-15",
                    CppPilotCommands.CreateChatTitle(message, ChatConversation.ExplanationOrigin),
                    "An explanation was not titled by its file and lines.");
                Assert(CppPilotCommands.CreateChatTitle(message).Contains("int scale"),
                    "Ordinary conversation titles changed.");

                CppPilotLocalizer.Configure(1036);
                AssertEqual("Expliquer a.cpp, ligne 7",
                    CppPilotCommands.CreateChatTitle(
                        AgentPrompts.CreateSelectionExplanationMessage("a.cpp", single),
                        ChatConversation.ExplanationOrigin),
                    "The explanation message was not translated.");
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
                ("ExplainSelectionCommand", CppPilotCommands.ExplainSelectionCommandId)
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

        // Visual Studio ignores the translated OleMenuCommand.Text unless TextChanges is set.
        private static void ExtensionsMenuTextsAreTranslated()
        {
            var table = XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "CppPilot", "Commands.vsct"));
            XNamespace ns = "http://schemas.microsoft.com/VisualStudio/2005-10-18/CommandTable";
            var items = table.Descendants(ns + "Button")
                .Concat(table.Descendants(ns + "Menu")
                    .Where(menu => (string?)menu.Attribute("id") != "CppPilotMenu" && (string?)menu.Attribute("id") != "SolutionExplorerMenu"))
                .ToArray();
            Assert(items.Length == 20, "The Extensions menu items changed; review their translations.");
            foreach (var item in items)
            {
                var id = (string?)item.Attribute("id") ?? string.Empty;
                Assert(item.Elements(ns + "CommandFlag").Any(flag => flag.Value == "TextChanges"),
                    id + " always shows its English text.");
                var text = item.Element(ns + "Strings")?.Element(ns + "ButtonText")?.Value ?? string.Empty;
                foreach (var language in new[] { "fr", "de", "it", "es" })
                {
                    Assert(CppPilotLocalizer.Translations[language].ContainsKey(text),
                        id + " has no " + language + " translation for \"" + text + "\".");
                }
            }
            var package = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "CppPilot", "CppPilotCommands.cs"));
            Assert(package.Contains("BuildCheckMenuId, \"Build & Check\"") && package.Contains("ReviewMenuId, \"Review\"")
                && package.Contains("ProjectAnalysisMenuId, \"Project & Solution\""),
                "The translated submenus are not registered with Visual Studio.");
            var symbols = table.Descendants(ns + "IDSymbol")
                .ToDictionary(element => (string)element.Attribute("name")!, element => (string)element.Attribute("value")!);
            AssertEqual("0x" + CppPilotCommands.BuildCheckMenuId.ToString("X4"), symbols["BuildCheckMenu"],
                "The Build & Check submenu ID differs between the command table and the package.");
            AssertEqual("0x" + CppPilotCommands.ReviewMenuId.ToString("X4"), symbols["ReviewMenu"],
                "The Review submenu ID differs between the command table and the package.");
            AssertEqual("0x" + CppPilotCommands.ProjectAnalysisMenuId.ToString("X4"), symbols["ProjectAnalysisMenu"],
                "The Project & Solution submenu ID differs between the command table and the package.");
        }

        private static void ExplanationHistoryKeepsFiveUnfollowedExplanations()
        {
            var start = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
            ChatConversation Create(string title, int minutes, string? origin, int userMessages)
            {
                return new ChatConversation
                {
                    Title = title,
                    WorkingDirectory = title.StartsWith("B", StringComparison.Ordinal) ? @"C:\b" : @"C:\a",
                    Origin = origin,
                    UpdatedUtc = start.AddMinutes(minutes),
                    Messages = Enumerable.Range(0, userMessages)
                        .SelectMany(index => new[]
                        {
                            new ChatHistoryMessage { Author = "You", Text = "question " + index },
                            new ChatHistoryMessage { Author = "Codex", Text = "answer " + index }
                        })
                        .ToList()
                };
            }

            var history = new List<ChatConversation>
            {
                Create("Long design discussion", 0, null, 12),
                Create("Explain 1", 1, ChatConversation.ExplanationOrigin, 1),
                Create("Explain 2", 2, ChatConversation.ExplanationOrigin, 1),
                Create("Continued explanation", 3, ChatConversation.ExplanationOrigin, 3),
                Create("B Explain 3", 4, ChatConversation.ExplanationOrigin, 1),
                Create("Explain 4", 5, ChatConversation.ExplanationOrigin, 1),
                Create("Explain 5", 6, ChatConversation.ExplanationOrigin, 1),
                Create("Explain 6", 7, ChatConversation.ExplanationOrigin, 1)
            };
            var opening = Create("Explain 7", 8, ChatConversation.ExplanationOrigin, 0);
            history.Add(opening);

            var removed = ChatHistoryStore.RemoveOldExplanations(history, opening);
            AssertEqual("Explain 1, Explain 2",
                string.Join(", ", removed.Select(conversation => conversation.Title).OrderBy(title => title)),
                "The oldest unfollowed explanations were not the ones removed.");
            AssertEqual("5", history.Count(ChatHistoryStore.IsUnfollowedExplanation).ToString(),
                "More than five unfollowed explanations remain, including the one being opened.");
            Assert(history.Contains(opening)
                    && history.Any(conversation => conversation.Title == "Long design discussion")
                    && history.Any(conversation => conversation.Title == "Continued explanation")
                    && history.Any(conversation => conversation.Title == "B Explain 3"),
                "An ordinary conversation, a continued explanation, or a recent explanation from "
                    + "another workspace was removed.");
            AssertEqual("0", ChatHistoryStore.RemoveOldExplanations(history, opening).Count.ToString(),
                "Removing explanations again changed a history that was already within the limit.");
        }

        private static void ExplanationOriginSurvivesHistoryRoundTrip()
        {
            var directory = CreateTestDirectory();
            try
            {
                var historyPath = Path.Combine(directory, "chat-history.json");
                new ChatHistoryStore(historyPath).Save(new[]
                {
                    new ChatConversation { Title = "Explanation", WorkingDirectory = directory, Origin = ChatConversation.ExplanationOrigin },
                    new ChatConversation { Title = "Ordinary", WorkingDirectory = directory }
                });
                var loaded = new ChatHistoryStore(historyPath).Load();
                AssertEqual(ChatConversation.ExplanationOrigin,
                    loaded.Single(conversation => conversation.Title == "Explanation").Origin ?? "(none)",
                    "An explanation lost its origin after a Visual Studio restart.");
                Assert(loaded.Single(conversation => conversation.Title == "Ordinary").Origin == null,
                    "An ordinary conversation gained an origin.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        private static void ChatConversationCopiesKeepEveryProperty()
        {
            // The history is saved from copies; a property missing from the copy is lost on disk.
            var clone = typeof(CppPilotCommands).GetMethod(
                "CloneChatConversation",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
            var original = new ChatConversation
            {
                Title = "Explain widget",
                SessionId = "session-9",
                Provider = AgentCliProvider.Claude,
                WorkingDirectory = @"C:\repo",
                UpdatedUtc = new DateTime(2026, 10, 7, 12, 0, 0, DateTimeKind.Utc),
                Origin = ChatConversation.ExplanationOrigin,
                Messages = new List<ChatHistoryMessage> { new ChatHistoryMessage { Author = "You", Text = "q" } }
            };
            var copy = (ChatConversation)clone.Invoke(null, new object[] { original })!;
            foreach (var property in typeof(ChatConversation).GetProperties()
                .Where(property => property.CanWrite && property.Name != nameof(ChatConversation.Messages)))
            {
                AssertEqual(Convert.ToString(property.GetValue(original)) ?? string.Empty,
                    Convert.ToString(property.GetValue(copy)) ?? string.Empty,
                    "Saving the chat history drops ChatConversation." + property.Name + ".");
            }

            Assert(!ReferenceEquals(original.Messages, copy.Messages)
                    && copy.Messages.Single().Text == "q",
                "The conversation copy shares or loses its messages.");
        }

        private static void ChatSendsComposedMessages()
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
                control.SendChatTextAsync("Explain a.cpp, line 7", "FULL INSTRUCTIONS for a.cpp")
                    .GetAwaiter().GetResult();
                AssertEqual("FULL INSTRUCTIONS for a.cpp", sent ?? "(nothing sent)",
                    "The AI CLI did not receive the complete composed prompt.");
                var transcript = ReadDocumentText(control);
                Assert(transcript.Contains("Explain a.cpp, line 7") && transcript.Contains("Composed answer"),
                    "The composed message or its answer is missing from the transcript.");
                Assert(!transcript.Contains("FULL INSTRUCTIONS"),
                    "The transcript shows the AI CLI instructions instead of the short message.");
                AssertEqual(string.Empty, control.ChatInput.Text, "The composer was not cleared after sending.");
            });
        }

        private static void ChatShowsWhenTheAiIsWorking()
        {
            RunOnStaThread(() =>
            {
                var control = CreateChatControl("Earlier question");
                AssertEqual(System.Windows.Visibility.Collapsed.ToString(), control.ChatWorkingPanel.Visibility.ToString(),
                    "The working banner shows before anything was sent.");
                var duringTurn = new List<string>();
                control.ChatPromptRequested = (prompt, images, files) =>
                {
                    // Synchronous: the test blocks the dispatcher, so the turn cannot await it.
                    duringTurn.Add("working " + control.ChatWorkingPanel.Visibility);
                    var question = new AgentQuestion(
                        "q1", "Choice", "Which one?", Array.Empty<AgentQuestionOption>(),
                        multiSelect: false, allowOther: true);
                    var answers = control.AskQuestionsAsync(
                        new AgentQuestionRequest("Codex", new[] { question }),
                        System.Threading.CancellationToken.None);
                    duringTurn.Add("asking " + control.ChatWorkingPanel.Visibility);
                    control.SkipQuestionsButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Assert(answers.IsCompleted, "Skipping did not complete the questions.");
                    duringTurn.Add("answered " + control.ChatWorkingPanel.Visibility);
                    return Task.FromResult("Answer");
                };
                control.SendChatTextAsync("Fix it", "Fix it").GetAwaiter().GetResult();
                AssertEqual("working Visible|asking Collapsed|answered Visible", string.Join("|", duringTurn),
                    "The working banner does not follow the turn and its questions.");
                Assert(control.ChatWorkingText.Text.Length > 0, "The working banner has no text.");
                AssertEqual(System.Windows.Visibility.Collapsed.ToString(), control.ChatWorkingPanel.Visibility.ToString(),
                    "The working banner stays after the answer arrived.");
            });
        }
    }
}
