using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CppPilot.Tests
{
    internal static class Program
    {
        private static int Main()
        {
            var tests = new Action[]
            {
                MalformedJsonIsIgnored,
                UnknownEventIsIgnored,
                CompletedAgentMessageProducesOutput,
                ErrorEventProducesErrorText,
                InvalidWindowsPathCharactersDoNotThrow,
                CommandEventWithShellCharactersDoesNotThrow,
                ChatHistoryRecoversFromBackup,
                ChatHistoryIsBounded,
                CppSourcePathRecognitionIsConservative,
                ChatHistoryCanBeCleared,
                CompleteCodexBundleIsPreferred,
                CompatibleCodexHelpIsAccepted,
                MissingCodexCapabilityIsReported,
                NavigableMsvcWarningIsParsed,
                LatestBuildSectionIsPreferred,
                FeedbackInvitationIsShownOnlyOnce
            };

            var failures = 0;
            foreach (var test in tests)
            {
                try
                {
                    test();
                    Console.WriteLine("PASS " + test.Method.Name);
                }
                catch (Exception exception)
                {
                    failures++;
                    Console.Error.WriteLine("FAIL " + test.Method.Name + ": " + exception.Message);
                }
            }

            Console.WriteLine(
                (tests.Length - failures) + "/" + tests.Length + " CppPilot parser tests passed.");
            return failures == 0 ? 0 : 1;
        }

        private static void MalformedJsonIsIgnored()
        {
            var result = Process("not-json");
            AssertEqual(string.Empty, result.Output, "Malformed JSON produced output.");
            AssertEqual(string.Empty, result.Errors, "Malformed JSON produced an error.");
        }

        private static void UnknownEventIsIgnored()
        {
            var result = Process(@"{""type"":""future.event"",""value"":42}");
            AssertEqual(string.Empty, result.Output, "Unknown event produced output.");
            AssertEqual(string.Empty, result.Errors, "Unknown event produced an error.");
        }

        private static void CompletedAgentMessageProducesOutput()
        {
            var result = Process(
                @"{""type"":""item.completed"",""item"":{""type"":""agent_message"",""text"":""Done""}}");
            AssertEqual("Done", result.Output, "Agent output was not captured.");
        }

        private static void ErrorEventProducesErrorText()
        {
            var result = Process(@"{""type"":""error"",""message"":""CLI failed""}");
            Assert(
                result.Errors.Contains("CLI failed"),
                "Error event text was not captured.");
        }

        private static void InvalidWindowsPathCharactersDoNotThrow()
        {
            var files = CodexCli.GetCommandFileNames(
                "type \"C:\\src\\bad<name>?.cpp\" && echo done");
            Assert(
                files.Contains("bad<name>?.cpp", StringComparer.OrdinalIgnoreCase),
                "The invalid Windows path was not extracted safely.");
        }

        private static void CommandEventWithShellCharactersDoesNotThrow()
        {
            var result = Process(
                @"{""type"":""item.started"",""item"":{""type"":""command_execution"",""command"":""powershell -Command \""Get-Content 'C:\\src\\bad<name>.cpp' | Select-Object -First 5\""""}}");
            Assert(result.Progress.Count > 0, "Command activity was not reported.");
        }

        private static void ChatHistoryRecoversFromBackup()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "CppPilot.Tests",
                Guid.NewGuid().ToString("N"));
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                var store = new ChatHistoryStore(historyPath);
                store.Save(new[]
                {
                    new ChatConversation
                    {
                        Title = "Recovered conversation",
                        WorkingDirectory = directory
                    }
                });
                File.WriteAllText(historyPath, "{not valid json");

                var recovered = store.Load();
                AssertEqual(
                    "Recovered conversation",
                    recovered.Single().Title,
                    "Chat history was not recovered from its backup.");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static void CppSourcePathRecognitionIsConservative()
        {
            Assert(CppSourceFiles.IsSourcePath(@"C:\src\Widget.CPP"),
                "A C++ source file was not recognized.");
            Assert(CppSourceFiles.IsSourcePath(@"C:\src\Widget.ixx"),
                "A C++ module interface was not recognized.");
            Assert(!CppSourceFiles.IsSourcePath(@"C:\src\Program.cs"),
                "A C# source file was incorrectly recognized as C++.");
            Assert(!CppSourceFiles.IsSourcePath(string.Empty),
                "An empty path was incorrectly recognized as C++.");
        }

        private static void ChatHistoryIsBounded()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "CppPilot.Tests",
                Guid.NewGuid().ToString("N"));
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                var conversation = new ChatConversation
                {
                    Title = "Large conversation",
                    WorkingDirectory = directory,
                    Messages = Enumerable.Range(0, 220)
                        .Select(index => new ChatHistoryMessage
                        {
                            Author = index % 2 == 0 ? "You" : "Codex",
                            Text = new string('x', 12_000)
                        })
                        .ToList()
                };
                var store = new ChatHistoryStore(historyPath);
                store.Save(new[] { conversation });

                var loaded = store.Load().Single();
                Assert(loaded.Messages.Count <= 200,
                    "Chat history retained too many messages.");
                Assert(loaded.Messages.Sum(message => message.Text.Length) <= 2_000_000,
                    "Chat history retained too much message text.");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static void ChatHistoryCanBeCleared()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "CppPilot.Tests",
                Guid.NewGuid().ToString("N"));
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                var store = new ChatHistoryStore(historyPath);
                store.Save(new[]
                {
                    new ChatConversation
                    {
                        Title = "Delete me",
                        WorkingDirectory = directory
                    }
                });
                store.Clear();
                AssertEqual("0", store.Load().Count.ToString(),
                    "Clearing local chat history left a conversation behind.");
                Assert(!File.Exists(historyPath) && !File.Exists(historyPath + ".bak"),
                    "Clearing local chat history left data files behind.");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static void CompleteCodexBundleIsPreferred()
        {
            var incomplete = new CodexInstallationInfo(
                @"C:\old\codex.exe",
                "CPPPILOT_CODEX_PATH",
                hasSandboxHelper: false);
            var complete = new CodexInstallationInfo(
                @"C:\new\codex.exe",
                "VS Code extension",
                hasSandboxHelper: true);

            var selected = CodexCli.SelectPreferredInstallation(
                new[] { incomplete, complete },
                requiresSandboxHelper: false);
            AssertEqual(
                complete.Executable,
                selected?.Executable ?? string.Empty,
                "An incomplete saved bundle was preferred over a complete bundle.");
        }

        private static void CompatibleCodexHelpIsAccepted()
        {
            var result = CodexCompatibility.Evaluate(
                "--json --sandbox --skip-git-repo-check --ephemeral --image",
                "--uncommitted",
                "--json");
            Assert(result.IsSupported, "A compatible Codex CLI was rejected.");
        }

        private static void MissingCodexCapabilityIsReported()
        {
            var result = CodexCompatibility.Evaluate(
                "--json --sandbox --skip-git-repo-check --ephemeral",
                "--uncommitted",
                "--json");
            Assert(!result.IsSupported, "A Codex CLI without images was accepted.");
            Assert(
                result.GetErrorMessage().Contains("image attachments"),
                "The missing Codex capability was not identified.");
        }

        private static void NavigableMsvcWarningIsParsed()
        {
            var warning = BuildDiagnostics.ParseNavigableWarnings(
                @"1>C:\src\Widget.cpp(42,7): warning C4100: 'value': unreferenced formal parameter")
                .Single();
            AssertEqual("C4100", warning.Code, "The warning code was not parsed.");
            AssertEqual("42", warning.Line.ToString(), "The warning line was not parsed.");
            AssertEqual("7", warning.Column.ToString(), "The warning column was not parsed.");
        }

        private static void LatestBuildSectionIsPreferred()
        {
            var output = "C:\\src\\Old.cpp(1): error C2143: old failure\n"
                + "========== Build: 0 succeeded, 1 failed ==========\n"
                + "C:\\src\\New.cpp(9): error C2065: new failure\n"
                + "========== Build: 0 succeeded, 1 failed ==========";
            var diagnostics = BuildDiagnostics.ParseNavigable(output);
            AssertEqual("1", diagnostics.Count.ToString(),
                "Diagnostics from an older build were retained.");
            AssertEqual("C2065", diagnostics.Single().Code,
                "The latest build diagnostic was not selected.");
        }

        private static void FeedbackInvitationIsShownOnlyOnce()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "CppPilot.Tests",
                Guid.NewGuid().ToString("N"));
            var preferencesPath = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(preferencesPath);
                for (var index = 1;
                    index < CppPilotPreferencesStore.FeedbackInvitationThreshold;
                    index++)
                {
                    Assert(!store.RecordSuccessfulOperation(),
                        "The feedback invitation was shown too early.");
                }

                Assert(store.RecordSuccessfulOperation(),
                    "The feedback invitation was not shown at the threshold.");
                Assert(!store.RecordSuccessfulOperation(),
                    "The feedback invitation was shown more than once.");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static ParserResult Process(string json)
        {
            var output = new StringBuilder();
            var errors = new StringBuilder();
            var progress = new List<string>();
            CodexCli.ProcessJsonEvent(
                json,
                output,
                errors,
                new ImmediateProgress<string>(progress.Add),
                _ => { },
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal));
            return new ParserResult(output.ToString(), errors.ToString(), progress);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void AssertEqual(string expected, string actual, string message)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    message + " Expected '" + expected + "', got '" + actual + "'.");
            }
        }

        private sealed class ImmediateProgress<T> : IProgress<T>
        {
            private readonly Action<T> callback;

            public ImmediateProgress(Action<T> callback)
            {
                this.callback = callback;
            }

            public void Report(T value)
            {
                callback(value);
            }
        }

        private sealed class ParserResult
        {
            public ParserResult(string output, string errors, List<string> progress)
            {
                Output = output;
                Errors = errors;
                Progress = progress;
            }

            public string Output { get; }
            public string Errors { get; }
            public List<string> Progress { get; }
        }
    }
}
