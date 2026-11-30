using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Newtonsoft.Json.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static Expander CreateActivityExpander(string line)
        {
            var block = AgentActivityView.Create(line) as BlockUIContainer;
            Assert(block?.Child is Border, "The activity did not produce a card: " + line);
            return (Expander)((Border)block!.Child).Child;
        }

        private static string ReadActivityHeading(Expander expander)
        {
            return ((DockPanel)expander.Header).Children.OfType<StackPanel>()
                .Single().Children.OfType<TextBlock>().First().Text;
        }

        private static IEnumerable<T> ActivityVisualChildren<T>(DependencyObject parent) where T : DependencyObject
        {
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                var child = VisualTreeHelper.GetChild(parent, index);
                if (child is T match) yield return match;
                foreach (var descendant in ActivityVisualChildren<T>(child)) yield return descendant;
            }
        }

        private static void AgentActivitySummariesDescribeProviderActions()
        {
            RunOnStaThread(() =>
            {
                var previous = CppPilotLocalizer.Language;
                try
                {
                    CppPilotLocalizer.Configure(1033, "en");
                    foreach (var item in new[]
                    {
                        ("git diff --stat", "Review Git changes"),
                        ("dotnet build App.vcxproj", "Run validation"),
                        ("ctest --test-dir build", "Run validation"),
                        ("Get-Content src/main.cpp", "Read files"),
                        ("rg --files src", "Search files"),
                        ("rg Widget src", "Search files"),
                        ("echo ready", "Inspect workspace")
                    })
                    {
                        var card = CreateActivityExpander(CodexCli.GetCommandActivityStatus(item.Item1));
                        AssertEqual(item.Item2, ReadActivityHeading(card),
                            "Codex activity has the wrong user-facing action for " + item.Item1);
                    }
                    foreach (var item in new[]
                    {
                        ("Bash", "Run command"), ("Read", "Read files"),
                        ("Grep", "Search files"), ("Glob", "Search files"),
                        ("Write", "Update files"), ("Edit", "Update files"),
                        ("MultiEdit", "Update files"), ("CustomTool", "Use tool")
                    })
                    {
                        var line = ClaudeCli.DescribeToolUse(new JObject
                        {
                            ["name"] = item.Item1,
                            ["input"] = new JObject
                            {
                                ["command"] = "git status", ["file_path"] = "src/main.cpp",
                                ["pattern"] = "Widget", ["description"] = "Inspect project"
                            }
                        });
                        AssertEqual(item.Item2, ReadActivityHeading(CreateActivityExpander(line)),
                            "Claude activity has the wrong user-facing action for " + item.Item1);
                    }
                }
                finally { CppPilotLocalizer.Configure(1033, previous); }
            });
        }

        private static void AgentActivityUnknownToolsAndMissingDetailsRemainInspectable()
        {
            RunOnStaThread(() =>
            {
                const string line = "Claude is using CustomTool...";
                var card = CreateActivityExpander(line);
                AssertEqual(line, ((TextBox)card.Content).Text,
                    "An event without a detail lost its original description.");
                var summary = ((DockPanel)card.Header).Children.OfType<StackPanel>().Single();
                Assert(summary.Children.OfType<TextBlock>().Any(text => text.Text == "CustomTool"),
                    "An unfamiliar tool cannot be identified in the collapsed card.");
                var codex = CreateActivityExpander("Codex is reading relevant code...");
                AssertEqual("Codex is reading relevant code...", ((TextBox)codex.Content).Text,
                    "A Codex event without a command lost its description.");
                foreach (var message in new[] { "Codex model: gpt-5", "Claude model: sonnet",
                    "Cancellation requested...", "Build failed: error C2065", "" })
                {
                    Assert(AgentActivityView.Create(message) == null,
                        "A status or error was incorrectly hidden as tool activity: " + message);
                }
            });
        }

        private static void AgentActivityHeadersAndAccessibilityAreLocalized()
        {
            RunOnStaThread(() =>
            {
                var previous = CppPilotLocalizer.Language;
                try
                {
                    foreach (var item in new[]
                    {
                        ("en", "Run command", "Activity details"),
                        ("fr", "Exécuter une commande", "Détails de l’activité"),
                        ("de", "Befehl ausführen", "Aktivitätsdetails"),
                        ("it", "Esegui comando", "Dettagli attività"),
                        ("es", "Ejecutar comando", "Detalles de actividad")
                    })
                    {
                        CppPilotLocalizer.Configure(1033, item.Item1);
                        var card = CreateActivityExpander("Claude is using Bash: type src/main.cpp");
                        AssertEqual(item.Item2, ReadActivityHeading(card), "Activity heading is not localized.");
                        AssertEqual("Claude: " + item.Item2, AutomationProperties.GetName(card),
                            "The accessible name omits the provider or translated action.");
                        AssertEqual(item.Item3, AutomationProperties.GetName((TextBox)card.Content),
                            "Command details have no translated accessible name.");
                        var summary = ((DockPanel)card.Header).Children.OfType<StackPanel>().Single();
                        Assert(summary.Children.OfType<TextBlock>().Any(text => text.Text == "main.cpp"),
                            "Changing interface language altered the file context.");
                        AssertEqual("type src/main.cpp", ((TextBox)card.Content).Text,
                            "Changing interface language altered the command.");
                    }
                }
                finally { CppPilotLocalizer.Configure(1033, previous); }
            });
        }

        // The plain lines around the cards and the author of the user's messages follow the
        // CppPilot language; other CLI lines are left as they are.
        private static void AgentProgressLinesAreLocalized()
        {
            var previous = CppPilotLocalizer.Language;
            try
            {
                CppPilotLocalizer.Configure(1033, "fr");
                AssertEqual("Modèle Codex : gpt-6.1-sol.", AgentActivityView.LocalizeLine("Codex model: gpt-6.1-sol."), "The Codex model line is not translated.");
                AssertEqual("Modèle Claude : claude-opus-5-5.", AgentActivityView.LocalizeLine("Claude model: claude-opus-5-5."), "The Claude model line is not translated.");
                AssertEqual("Démarrage de Codex...", AgentActivityView.LocalizeLine("Starting Codex..."), "Starting Codex is not translated.");
                AssertEqual("Démarrage de Claude...", AgentActivityView.LocalizeLine("Starting Claude..."), "Starting Claude is not translated.");
                AssertEqual("Some other CLI output", AgentActivityView.LocalizeLine("Some other CLI output"), "An unknown line was changed.");
                AssertEqual("Vous", CppPilotLocalizer.Text("You"), "The author of the user's messages is not translated.");
                CppPilotLocalizer.Configure(1033, "en");
                AssertEqual("Codex model: gpt-6.1-sol.", AgentActivityView.LocalizeLine("Codex model: gpt-6.1-sol."), "The English line changed.");
            }
            finally { CppPilotLocalizer.Configure(1033, previous); }
        }

        private static void AgentActivityTemplateOpensAndClosesDetails()
        {
            RunOnStaThread(() =>
            {
                foreach (var width in new[] { 280, 360, 600 })
                {
                    var card = CreateActivityExpander("Claude is using Bash: git status --short");
                    var host = (Border)card.Parent;
                    host.Width = width;
                    host.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("/CppPilot;component/CppPilotStyles.xaml", UriKind.Relative)
                    });
                    host.Measure(new Size(width, double.PositiveInfinity));
                    host.Arrange(new Rect(0, 0, width, host.DesiredSize.Height));
                    host.UpdateLayout();
                    var toggle = ActivityVisualChildren<ToggleButton>(card).Single();
                    var details = (ContentPresenter)card.Template.FindName("Details", card);
                    Assert(details.Visibility == Visibility.Collapsed, "The template exposed collapsed details.");
                    AssertEqual(AutomationProperties.GetName(card), AutomationProperties.GetName(toggle),
                        "The interactive header lost its accessible name.");
                    var peer = new ToggleButtonAutomationPeer(toggle);
                    var provider = (IToggleProvider)peer.GetPattern(PatternInterface.Toggle);
                    provider.Toggle();
                    host.UpdateLayout();
                    Assert(card.IsExpanded && details.Visibility == Visibility.Visible,
                        "Activating the header did not open the command at width " + width);
                    Assert(ActivityVisualChildren<TextBox>(details).Any(box => box.Text == "git status --short"),
                        "The opened template does not display its command.");
                    provider.Toggle();
                    host.UpdateLayout();
                    Assert(!card.IsExpanded && details.Visibility == Visibility.Collapsed,
                        "Activating the header again did not close the command.");
                }
            });
        }

        private static void AgentActivityCardsStayBetweenQuestionAndAnswer()
        {
            RunOnStaThread(() =>
            {
                var control = CreateChatControl("QUESTION BEFORE CARDS");
                control.AppendActivity(CodexCli.GetCommandActivityStatus("git status --short"));
                control.AppendActivity("Connection failed: retry later");
                control.AppendActivity("Claude is using Read: src/main.cpp");
                AppendChatMessage(control, new ChatHistoryMessage { Author = "Claude", Text = "ANSWER AFTER CARDS" });
                var blocks = control.ResultDocument.Document.Blocks.OfType<Section>()
                    .SelectMany(section => section.Blocks.Cast<Block>()).ToArray();
                Assert(blocks.Length == 5, "The renderer lost or duplicated conversation activity.");
                Assert(blocks[0] is Paragraph && blocks[1] is BlockUIContainer
                    && blocks[2] is Paragraph && blocks[3] is BlockUIContainer && blocks[4] is Paragraph,
                    "Activity cards changed the order of questions, errors, tools, and answers.");
                Assert(new TextRange(blocks[2].ContentStart, blocks[2].ContentEnd).Text.Contains("Connection failed"),
                    "An error between tool calls is no longer directly readable.");
                Assert(ReadDocumentText(control).Contains("QUESTION BEFORE CARDS")
                    && ReadDocumentText(control).Contains("ANSWER AFTER CARDS"),
                    "Activity cards replaced a conversation message.");
            });
        }

        private static void AgentActivityBudgetKeepsTheNewestCards()
        {
            RunOnStaThread(() =>
            {
                var control = CreateChatControl("KEEP QUESTION");
                foreach (var marker in new[] { "oldest", "middle", "newest" })
                    control.AppendActivity("Claude is using Bash: " + marker + " " + new string('x', 19_000));
                var details = control.ResultDocument.Document.Blocks.OfType<Section>()
                    .SelectMany(section => section.Blocks.OfType<BlockUIContainer>())
                    .Select(block => (TextBox)((Expander)((Border)block.Child).Child).Content).ToArray();
                Assert(details.Length == 2 && details[0].Text.StartsWith("middle ", StringComparison.Ordinal)
                    && details[1].Text.StartsWith("newest ", StringComparison.Ordinal),
                    "The transcript budget did not evict the oldest card first.");
                Assert(ReadDocumentText(control).Contains("KEEP QUESTION"),
                    "Evicting old cards removed a conversation message.");
            });
        }

        private static void AgentActivityKeepsCommandsCollapsedAndCopyable()
        {
            RunOnStaThread(() =>
            {
                const string command = "Get-Content 'C:\\src\\main.cpp'; echo 'phase: two'";
                foreach (var line in new[]
                {
                    CodexCli.GetCommandActivityStatus(command),
                    "Claude is using Bash: " + command
                })
                {
                    var block = AgentActivityView.Create(line) as BlockUIContainer;
                    Assert(block?.Child is Border, "Tool activity was not presented as a card.");
                    var expander = (Expander)((Border)block!.Child).Child;
                    Assert(!expander.IsExpanded, "Commands should be collapsed initially.");
                    expander.IsExpanded = true;
                    var detail = (TextBox)expander.Content;
                    AssertEqual(command, detail.Text,
                        "Activity presentation changed the command or split a colon within it.");
                    Assert(detail.IsReadOnly, "Activity details should not be editable.");
                    detail.SelectAll();
                    AssertEqual(command, detail.SelectedText, "The command cannot be selected for copying.");
                }
                Assert(AgentActivityView.Create("Connection failed: retry later") == null,
                    "An ordinary error was hidden in a collapsed tool card.");
                AssertEqual("main.cpp,Widget.hpp", string.Join(",", CodexCli.GetCommandFileNames(
                    "type src/main.cpp include/Widget.hpp CppPilot.csproj")),
                    "Activity context truncated a file extension or mistook a project for a C file.");
            });
        }

        private static void AgentActivityCardsRespectTheTranscriptBudget()
        {
            RunOnStaThread(() =>
            {
                var control = CreateChatControl("KEEP QUESTION");
                control.AppendActivity("Claude is using Bash: " + new string('x', 50_100));
                var cards = control.ResultDocument.Document.Blocks.OfType<Section>()
                    .SelectMany(section => section.Blocks.OfType<BlockUIContainer>());
                Assert(!cards.Any(), "Oversized activity cards escaped the transcript budget.");
                AppendChatMessage(control, new ChatHistoryMessage { Author = "Claude", Text = "KEEP ANSWER" });
                var text = ReadDocumentText(control);
                Assert(text.Contains("KEEP QUESTION") && text.Contains("KEEP ANSWER"),
                    "Trimming activity cards removed conversation messages.");
            });
        }
    }
}
