using System;
using System.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private const string SampleTable =
            "| | Codex | **Claude** |\n"
            + "|---|:---:|---:|\n"
            + "| VS2019 | 46/46 | `a|b` |\n"
            + "| VS2026 | 45/46 |";

        // The result and chat views have no table layout: tables become aligned columns.
        private static void MarkdownTablesAreAlignedInResultsAndChat()
        {
            var lines = ("Results:\n" + SampleTable + "\nAfter the table.").Split('\n');
            AssertEqual("0", MarkdownTables.Measure(lines, 0).ToString(), "A sentence was taken for a table.");
            AssertEqual("4", MarkdownTables.Measure(lines, 1).ToString(), "The table rows were not all detected.");
            AssertEqual("0", MarkdownTables.Measure(new[] { "| not | a table |", "plain text" }, 0).ToString(),
                "Pipes without a separator line were taken for a table.");

            var formatted = MarkdownTables.Format(SampleTable.Split('\n'));
            Assert(formatted.SequenceEqual(new[]
                {
                    "        Codex  Claude",
                    "──────  ─────  ──────",
                    "VS2019  46/46  a|b",
                    "VS2026  45/46"
                }),
                "The table was not aligned:\n" + string.Join("\n", formatted));

            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                control.ShowCrashAnalysis("Results:\n" + SampleTable + "\nAfter the table.");
                var result = ReadDocumentText(control);
                Assert(result.Contains("VS2019  46/46  a|b") && !result.Contains("|---") && result.Contains("After the table."),
                    "The result view did not show the table as aligned columns:\n" + result);

                var chat = CreateChatControl("Compare the campaigns.");
                AppendChatMessage(chat, new ChatHistoryMessage { Author = "Codex", Text = "Results:\n" + SampleTable });
                var transcript = ReadDocumentText(chat);
                Assert(transcript.Contains("VS2026  45/46") && !transcript.Contains("|---"),
                    "The chat did not show the table as aligned columns:\n" + transcript);
            });
        }

        // Explanations, crash analyses, and fix summaries answer in the Visual Studio language.
        private static void OperationPromptsAnswerInTheInterfaceLanguage()
        {
            var diagnostic = new BuildDiagnostic(@"C:\src\a.cpp", 3, 1, "C2065", "'cout': undeclared identifier",
                @"C:\src\a.cpp(3,1): error C2065: 'cout': undeclared identifier");
            var prompts = new Func<string, string>[]
            {
                language => AgentPrompts.CreateExplainPrompt("diagnostics", language),
                language => AgentPrompts.CreateCrashAnalysisPrompt("context", language),
                language => AgentPrompts.CreateCrashFixPrompt("context", "analysis", language),
                language => AgentPrompts.CreateFixPrompt("diagnostics", language),
                language => AgentPrompts.CreateFixVisualStudioDiagnosticPrompt("diagnostic", language),
                language => AgentPrompts.CreateExplainWarningsPrompt("warnings", language),
                language => AgentPrompts.CreateFixWarningsPrompt(new[] { diagnostic }, language)
            };
            foreach (var prompt in prompts)
            {
                var french = prompt("fr");
                Assert(french.Contains("Write your answer in French.") && !french.Contains("in English"),
                    "An operation prompt does not ask for the interface language:\n" + french);
                Assert(french.IndexOf("Write your answer in French.", StringComparison.Ordinal)
                        < french.IndexOf("\n\n", StringComparison.Ordinal),
                    "The language instruction was placed in the untrusted data.");
                Assert(prompt("de").Contains("in German") && prompt(null).Contains("Write your answer in English."),
                    "An operation prompt ignored the requested or default language.");
            }
        }
    }
}
