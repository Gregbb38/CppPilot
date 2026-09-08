using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Documents;
using System.Xml.Linq;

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
                ThreadStartedEventCapturesSession,
                EmptyThreadIdIsIgnored,
                InvalidWindowsPathCharactersDoNotThrow,
                CommandEventWithShellCharactersDoesNotThrow,
                ChatHistoryRecoversFromBackup,
                ChatHistoryIsBounded,
                CppSourcePathRecognitionIsConservative,
                ChatHistoryCanBeCleared,
                AttachedTextFileIsAddedToThePrompt,
                BinaryChatFileIsRejected,
                ChatFileTotalSizeIsBounded,
                AttachedFilePathsSurviveHistoryRoundTrip,
                TranscriptWindowKeepsNewestMessagesInOrder,
                TranscriptWindowHonorsCharacterBudget,
                TranscriptWindowAlwaysKeepsTheNewestMessage,
                ReopeningLongChatDoesNotReuseDetachedSections,
                ChatActivityPrecedesTheFinalResponse,
                ActivityTrimmingPreservesChatMessages,
                PersistenceWorkRunsOffTheCallingThread,
                PersistenceWorkIsSerialized,
                CompleteCodexBundleIsPreferred,
                CompatibleCodexHelpIsAccepted,
                ShortImageOptionIsAccepted,
                MissingCodexCapabilityIsReported,
                ResumedChatImagesAreRequired,
                EveryMissingCapabilityIsReportedOnce,
                NavigableMsvcWarningIsParsed,
                LatestBuildSectionIsPreferred,
                TelemetryConsentIsExplicitAndResettable,
                CodexModelPreferenceIsValidatedAndPersisted,
                CodexModelOverrideIsAppliedToEveryExecShape,
                CodexModelCatalogIsParsedSafely,
                CodexSettingsExposeModelSelection,
                HomeIsShownOncePerVersion,
                HomeCodexSettingsActionRemainsVisible,
                SharedVisualStylesRemainPackaged,
                PersistentHomeNavigationRemainsAvailable,
                ResponsiveActionLayoutRemainsCompact,
                HomeChatDoesNotRequireGit,
                CodexUsageWindowsAreParsedAndFormatted,
                CodexUsageGracefullyRejectsUnsupportedResponses,
                TelemetryConnectionStringIsValidated,
                TelemetryClassificationIsCoarse,
                VisualStudioTelemetryIsCoarse,
                TelemetryPayloadContainsOnlyProvidedProperties,
                TelemetryBuildContractIsConsistent,
                LegacyChatHistorySurvivesUpgrade,
                NullLegacyMessageFieldsAreNormalized,
                LegacyPreferencesSurviveUpgrade,
                CorruptPreferencesRecoverSafely,
                VsixUpdateContractIsStable,
                VisualStudioInstallationTargetsRemainCompatible,
                CodexActionChangesPreservePreExistingOwnership,
                GitSnapshotsRecognizeUnstagedAndNewFiles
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
                    Console.Error.WriteLine("FAIL " + test.Method.Name + ": " + exception);
                }
            }

            Console.WriteLine(
                (tests.Length - failures) + "/" + tests.Length + " CppPilot regression tests passed.");
            return failures == 0 ? 0 : 1;
        }

        private static void MalformedJsonIsIgnored()
        {
            var result = Process("not-json");
            AssertEqual(string.Empty, result.Output, "Malformed JSON produced output.");
            AssertEqual(string.Empty, result.Errors, "Malformed JSON produced an error.");
        }

        private static void CodexActionChangesPreservePreExistingOwnership()
        {
            var snapshot = new GitWorkspaceSnapshot(
                "C:\\repo",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["dirty.cpp"] = " M:before",
                    ["untouched.cpp"] = " M:same"
                });
            var changes = GitCli.CompareWorkspaceStates(
                snapshot,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["dirty.cpp"] = " M:after",
                    ["untouched.cpp"] = " M:same",
                    ["new.cpp"] = "??:created"
                });

            Assert(changes.ExclusiveFiles.SequenceEqual(new[] { "new.cpp" }),
                "A newly changed file was not attributed to the Codex action.");
            Assert(changes.MixedFiles.SequenceEqual(new[] { "dirty.cpp" }),
                "A file with pre-existing changes was not kept in the mixed set.");
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner is synchronous and has no synchronization context.")]
        private static void GitSnapshotsRecognizeUnstagedAndNewFiles()
        {
            var directory = CreateTestDirectory();
            var undoDirectory = CreateTestDirectory();
            try
            {
                RunGit(directory, "init");
                RunGit(directory, "config user.email cpppilot-tests@example.invalid");
                RunGit(directory, "config user.name CppPilot.Tests");
                File.WriteAllText(Path.Combine(directory, "dirty.cpp"), "int value = 1;\n");
                File.WriteAllText(Path.Combine(directory, "clean.cpp"), "int clean = 1;\n");
                RunGit(directory, "add dirty.cpp clean.cpp");
                RunGit(directory, "commit -m baseline");

                File.WriteAllText(Path.Combine(directory, "dirty.cpp"), "int value = 2;\n");
                var git = new GitCli(undoDirectory);
                var snapshot = git.CaptureWorkspaceSnapshotAsync(
                        directory,
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

                File.WriteAllText(Path.Combine(directory, "dirty.cpp"), "int value = 3;\n");
                File.WriteAllText(Path.Combine(directory, "clean.cpp"), "int clean = 2;\n");
                File.WriteAllText(Path.Combine(directory, "new.cpp"), "int added = 1;\n");
                var changes = git.FindChangesSinceAsync(snapshot, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

                Assert(changes.ExclusiveFiles.SequenceEqual(new[] { "clean.cpp", "new.cpp" }),
                    "The Git snapshot did not recognize isolated changed files.");
                Assert(changes.MixedFiles.SequenceEqual(new[] { "dirty.cpp" }),
                    "The Git snapshot lost ownership of an unstaged pre-existing change.");

                var restored = git.RestoreActionChangesAsync(changes, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                AssertEqual(
                    "int clean = 1;\n",
                    File.ReadAllText(Path.Combine(directory, "clean.cpp"))
                        .Replace("\r\n", "\n"),
                    "Undo did not restore a tracked file to its clean baseline.");
                AssertEqual(
                    "int value = 3;\n",
                    File.ReadAllText(Path.Combine(directory, "dirty.cpp"))
                        .Replace("\r\n", "\n"),
                    "Undo overwrote a file that had pre-existing changes.");
                Assert(!File.Exists(Path.Combine(directory, "new.cpp")),
                    "Undo left a Codex-created file in the repository.");
                Assert(restored.BackupDirectory != null
                        && File.Exists(Path.Combine(restored.BackupDirectory, "new.cpp")),
                    "Undo did not preserve a recoverable copy of a new file.");

                var guardedSnapshot = git.CaptureWorkspaceSnapshotAsync(
                        directory,
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                File.WriteAllText(Path.Combine(directory, "clean.cpp"), "int clean = 4;\n");
                var guardedChanges = git.FindChangesSinceAsync(
                        guardedSnapshot,
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                File.WriteAllText(Path.Combine(directory, "clean.cpp"), "int clean = 5;\n");
                var refused = false;
                try
                {
                    git.RestoreActionChangesAsync(guardedChanges, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (InvalidOperationException)
                {
                    refused = true;
                }

                Assert(refused,
                    "Undo did not stop after an attributed file was modified again.");
                Assert(
                    File.ReadAllText(Path.Combine(directory, "clean.cpp")).Contains("5"),
                    "A refused undo still overwrote the newer user edit.");
            }
            finally
            {
                foreach (var file in Directory.EnumerateFiles(
                    directory,
                    "*",
                    SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(directory, true);
                Directory.Delete(undoDirectory, true);
            }
        }

        private static void RunGit(string workingDirectory, string arguments)
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "git.exe",
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var process = System.Diagnostics.Process.Start(startInfo)
                ?? throw new InvalidOperationException("Git could not be started for the test."))
            {
                var output = process.StandardOutput.ReadToEnd();
                var error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        "git " + arguments + " failed: " + error + output);
                }
            }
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

        private static void ThreadStartedEventCapturesSession()
        {
            string? sessionId = null;
            var result = Process(
                @"{""type"":""thread.started"",""thread_id"":""session-123""}",
                id => sessionId = id);
            AssertEqual("session-123", sessionId ?? string.Empty,
                "The Codex session identifier was not captured.");
            AssertEqual(string.Empty, result.Output,
                "A thread-start event leaked into the displayed response.");
        }

        private static void EmptyThreadIdIsIgnored()
        {
            var callbackCount = 0;
            Process(
                @"{""type"":""thread.started"",""thread_id"":""   ""}",
                _ => callbackCount++);
            AssertEqual("0", callbackCount.ToString(),
                "An empty Codex session identifier was accepted.");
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

        private static void AttachedTextFileIsAddedToThePrompt()
        {
            var directory = CreateTestDirectory();
            try
            {
                var sourceDirectory = Path.Combine(directory, "src");
                Directory.CreateDirectory(sourceDirectory);
                var filePath = Path.Combine(sourceDirectory, "build.log");
                File.WriteAllText(filePath, "compiler detail C2143");

                var prompt = ChatFileAttachments.AddToPrompt(
                    "Explain this failure.",
                    new[] { filePath },
                    directory);

                Assert(prompt.Contains("compiler detail C2143"),
                    "The attached file content was not added to the Codex prompt.");
                Assert(prompt.Contains(Path.Combine("src", "build.log")),
                    "A workspace-relative attachment name was not preserved.");
                Assert(!prompt.Contains(directory),
                    "The absolute workspace path leaked into the attachment prompt.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void BinaryChatFileIsRejected()
        {
            var directory = CreateTestDirectory();
            try
            {
                var filePath = Path.Combine(directory, "sample.bin");
                File.WriteAllBytes(filePath, new byte[] { 1, 0, 2, 0, 3 });

                Assert(!ChatFileAttachments.CanAttach(filePath, out var reason),
                    "A binary file was accepted as chat text.");
                Assert(reason.Contains("binary"),
                    "The binary-file rejection was not actionable.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void ChatFileTotalSizeIsBounded()
        {
            var directory = CreateTestDirectory();
            try
            {
                var paths = Enumerable.Range(0, 3)
                    .Select(index => Path.Combine(directory, "part-" + index + ".txt"))
                    .ToArray();
                foreach (var path in paths)
                {
                    File.WriteAllText(path, new string('x', 400_000));
                }

                try
                {
                    ChatFileAttachments.AddToPrompt("Inspect", paths, directory);
                    throw new InvalidOperationException(
                        "Attachments exceeding the total size limit were accepted.");
                }
                catch (InvalidOperationException exception)
                {
                    Assert(exception.Message.Contains("1 MB"),
                        "The total-size rejection was not actionable.");
                }
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void AttachedFilePathsSurviveHistoryRoundTrip()
        {
            var directory = CreateTestDirectory();
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                var attachmentPath = Path.Combine(directory, "diagnostic.log");
                new ChatHistoryStore(historyPath).Save(new[]
                {
                    new ChatConversation
                    {
                        WorkingDirectory = directory,
                        Messages = new List<ChatHistoryMessage>
                        {
                            new ChatHistoryMessage
                            {
                                Author = "You",
                                Text = "Inspect this file",
                                FilePaths = new List<string> { attachmentPath }
                            }
                        }
                    }
                });

                var loadedPath = new ChatHistoryStore(historyPath)
                    .Load()
                    .Single()
                    .Messages
                    .Single()
                    .FilePaths
                    .Single();
                AssertEqual(attachmentPath, loadedPath,
                    "An attached file path was lost from chat history.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void TranscriptWindowKeepsNewestMessagesInOrder()
        {
            var messages = Enumerable.Range(1, 5)
                .Select(index => new ChatHistoryMessage
                {
                    Author = "Codex",
                    Text = "message-" + index
                })
                .ToArray();

            var selected = ChatTranscriptWindow.SelectRecent(
                messages,
                maximumMessages: 3,
                maximumCharacters: 1000,
                maximumCharactersPerMessage: 1000,
                out var omitted);

            AssertEqual("2", omitted.ToString(),
                "The transcript did not report its omitted messages.");
            AssertEqual(
                "message-3,message-4,message-5",
                string.Join(",", selected.Select(message => message.Text)),
                "The transcript did not retain the newest messages in display order.");
        }

        private static void TranscriptWindowHonorsCharacterBudget()
        {
            var messages = new[]
            {
                new ChatHistoryMessage { Text = new string('a', 6) },
                new ChatHistoryMessage { Text = new string('b', 6) },
                new ChatHistoryMessage { Text = new string('c', 6) }
            };

            var selected = ChatTranscriptWindow.SelectRecent(
                messages,
                maximumMessages: 10,
                maximumCharacters: 12,
                maximumCharactersPerMessage: 100,
                out var omitted);

            AssertEqual("1", omitted.ToString(),
                "The character budget did not omit the oldest message.");
            AssertEqual("2", selected.Count.ToString(),
                "The character budget retained too many messages.");
        }

        private static void TranscriptWindowAlwaysKeepsTheNewestMessage()
        {
            var newest = new ChatHistoryMessage { Text = new string('x', 100) };
            var selected = ChatTranscriptWindow.SelectRecent(
                new[] { newest },
                maximumMessages: 10,
                maximumCharacters: 10,
                maximumCharactersPerMessage: 100,
                out var omitted);

            AssertEqual("0", omitted.ToString(),
                "A single oversized response was hidden completely.");
            Assert(ReferenceEquals(newest, selected.Single()),
                "The newest response was not retained.");
        }

        private static void ChatActivityPrecedesTheFinalResponse()
        {
            RunOnStaThread(() =>
            {
                var control = CreateChatControl("Initial question");
                control.AppendActivity("TRACE: inspecting workspace");
                AppendChatMessage(control, new ChatHistoryMessage
                {
                    Author = "Codex",
                    Text = "FINAL CONCLUSION"
                });

                var text = ReadDocumentText(control);
                var question = text.IndexOf("Initial question", StringComparison.Ordinal);
                var trace = text.IndexOf(
                    "TRACE: inspecting workspace",
                    StringComparison.Ordinal);
                var conclusion = text.IndexOf("FINAL CONCLUSION", StringComparison.Ordinal);
                Assert(question >= 0 && question < trace && trace < conclusion,
                    "Chat output was not rendered as question, activity, then conclusion.");
            });
        }

        private static void ReopeningLongChatDoesNotReuseDetachedSections()
        {
            RunOnStaThread(() =>
            {
                var messages = Enumerable.Range(1, 45)
                    .Select(index => new ChatHistoryMessage
                    {
                        Author = index % 2 == 0 ? "You" : "Codex",
                        Text = "message-" + index
                    })
                    .ToList();
                var first = new ChatConversation
                {
                    WorkingDirectory = Environment.CurrentDirectory,
                    Messages = messages
                };
                var second = new ChatConversation
                {
                    WorkingDirectory = Environment.CurrentDirectory,
                    Messages = messages.Select(CloneTestMessage).ToList()
                };
                var control = new CppPilotToolWindowControl();

                control.ShowChat(first, new[] { first, second });
                control.ShowChat(second, new[] { first, second });

                var text = ReadDocumentText(control);
                Assert(text.Contains("earlier message(s) are hidden"),
                    "The reopened bounded transcript lost its omission notice.");
                Assert(text.Contains("message-45"),
                    "The reopened transcript lost its newest message.");
            });
        }

        private static ChatHistoryMessage CloneTestMessage(ChatHistoryMessage message)
        {
            return new ChatHistoryMessage
            {
                Author = message.Author,
                Text = message.Text
            };
        }

        private static void ActivityTrimmingPreservesChatMessages()
        {
            RunOnStaThread(() =>
            {
                var control = CreateChatControl("KEEP USER MESSAGE");
                control.AppendActivity("REMOVE TRACE " + new string('x', 50_100));
                AppendChatMessage(control, new ChatHistoryMessage
                {
                    Author = "Codex",
                    Text = "KEEP FINAL RESPONSE"
                });

                var text = ReadDocumentText(control);
                Assert(text.Contains("Codex Chat"),
                    "Activity trimming removed the chat header.");
                Assert(text.Contains("KEEP USER MESSAGE"),
                    "Activity trimming removed a user message.");
                Assert(text.Contains("KEEP FINAL RESPONSE"),
                    "Activity trimming removed the final response.");
                Assert(!text.Contains("REMOVE TRACE"),
                    "An activity line above the rendering limit was not trimmed.");
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner has no UI synchronization context.")]
        private static void PersistenceWorkRunsOffTheCallingThread()
        {
            var callingThread = Thread.CurrentThread.ManagedThreadId;
            var persistenceThread = callingThread;
            new BackgroundPersistenceQueue()
                .RunAsync(() => persistenceThread = Thread.CurrentThread.ManagedThreadId)
                .GetAwaiter()
                .GetResult();

            Assert(callingThread != persistenceThread,
                "Persistence work ran on the calling thread.");
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console test runner has no UI synchronization context.")]
        private static void PersistenceWorkIsSerialized()
        {
            var queue = new BackgroundPersistenceQueue();
            using (var firstStarted = new ManualResetEventSlim())
            using (var releaseFirst = new ManualResetEventSlim())
            using (var secondStarted = new ManualResetEventSlim())
            {
                var first = queue.RunAsync(() =>
                {
                    firstStarted.Set();
                    releaseFirst.Wait();
                });
                Assert(firstStarted.Wait(TimeSpan.FromSeconds(2)),
                    "The first persistence operation did not start.");

                var second = queue.RunAsync(() => secondStarted.Set());
                Assert(!secondStarted.Wait(TimeSpan.FromMilliseconds(200)),
                    "Two persistence operations ran concurrently.");

                releaseFirst.Set();
                Task.WhenAll(first, second).GetAwaiter().GetResult();
                Assert(secondStarted.IsSet,
                    "The queued persistence operation did not run.");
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
                "--json --image");
            Assert(result.IsSupported, "A compatible Codex CLI was rejected.");
        }

        private static void ShortImageOptionIsAccepted()
        {
            var result = CodexCompatibility.Evaluate(
                "--json --sandbox --skip-git-repo-check --ephemeral -i,",
                "--uncommitted",
                "--json -i,");
            Assert(result.IsSupported,
                "A Codex CLI exposing the supported short image option was rejected.");
        }

        private static void MissingCodexCapabilityIsReported()
        {
            var result = CodexCompatibility.Evaluate(
                "--json --sandbox --skip-git-repo-check --ephemeral",
                "--uncommitted",
                "--json --image");
            Assert(!result.IsSupported, "A Codex CLI without images was accepted.");
            Assert(
                result.GetErrorMessage().Contains("image attachments"),
                "The missing Codex capability was not identified.");
        }

        private static void ResumedChatImagesAreRequired()
        {
            var result = CodexCompatibility.Evaluate(
                "--json --sandbox --skip-git-repo-check --ephemeral --image",
                "--uncommitted",
                "--json");
            Assert(!result.IsSupported,
                "A Codex CLI without resumed-chat images was accepted.");
            Assert(
                result.GetErrorMessage().Contains("images in resumed chats"),
                "The missing resumed-chat image capability was not identified.");
        }

        private static void EveryMissingCapabilityIsReportedOnce()
        {
            var result = CodexCompatibility.Evaluate(string.Empty, string.Empty, string.Empty);
            AssertEqual("8", result.MissingCapabilities.Count.ToString(),
                "The complete Codex compatibility contract is not covered.");
            AssertEqual(
                result.MissingCapabilities.Count.ToString(),
                result.MissingCapabilities.Distinct(StringComparer.Ordinal).Count().ToString(),
                "A missing Codex capability was reported more than once.");
            foreach (var capability in new[]
            {
                "JSON event output",
                "sandbox selection",
                "non-Git workspaces",
                "ephemeral tasks",
                "image attachments",
                "Git review",
                "chat resume JSON output",
                "images in resumed chats"
            })
            {
                Assert(result.MissingCapabilities.Contains(capability),
                    "The missing capability was not reported: " + capability);
            }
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

        private static void LegacyChatHistorySurvivesUpgrade()
        {
            var directory = CreateTestDirectory();
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                File.WriteAllText(
                    historyPath,
                    "[{\"Id\":\"legacy-id\",\"Title\":\"Existing chat\","
                        + "\"WorkingDirectory\":\"C:\\\\legacy\","
                        + "\"UpdatedUtc\":\"2026-07-01T12:00:00Z\","
                        + "\"Messages\":[{\"Author\":\"You\",\"Text\":\"Keep me\"}]}]");

                var conversation = new ChatHistoryStore(historyPath).Load().Single();
                AssertEqual("legacy-id", conversation.Id,
                    "An existing conversation ID changed during upgrade.");
                AssertEqual("Keep me", conversation.Messages.Single().Text,
                    "An existing message was lost during upgrade.");
                Assert(conversation.Messages.Single().ImagePaths != null,
                    "A field added by a newer version was not initialized.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void TelemetryConsentIsExplicitAndResettable()
        {
            var directory = CreateTestDirectory();
            var path = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(path);
                AssertEqual("Unknown", store.GetTelemetryConsent(),
                    "Telemetry was not disabled by default pending explicit consent.");
                Assert(store.ShouldInviteForTelemetry(),
                    "The one-time telemetry choice was not offered.");
                Assert(!store.ShouldInviteForTelemetry(),
                    "The telemetry choice was offered repeatedly.");
                store.SetTelemetryConsent(true);
                AssertEqual("Enabled", store.GetTelemetryConsent(),
                    "Telemetry consent was not persisted.");
                store.SetTelemetryConsent(false);
                AssertEqual("Disabled", store.GetTelemetryConsent(),
                    "Telemetry opt-out was not persisted.");
                store.Clear();
                AssertEqual("Unknown", store.GetTelemetryConsent(),
                    "Clearing local data did not clear telemetry consent.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void TelemetryConnectionStringIsValidated()
        {
            Assert(CppPilotTelemetryConfiguration.TryParse(null) == null,
                "An absent telemetry connection string was accepted.");
            Assert(CppPilotTelemetryConfiguration.TryParse("InstrumentationKey=abc;IngestionEndpoint=http://unsafe") == null,
                "A non-HTTPS telemetry endpoint was accepted.");
            var configuration = CppPilotTelemetryConfiguration.TryParse(
                "InstrumentationKey=test-key;IngestionEndpoint=https://example.test/");
            Assert(configuration != null, "A valid telemetry connection string was rejected.");
            AssertEqual("test-key", configuration!.InstrumentationKey,
                "The instrumentation key was parsed incorrectly.");
            AssertEqual("https://example.test/v2/track", configuration.Endpoint.AbsoluteUri,
                "The telemetry endpoint was parsed incorrectly.");
        }

        private static void CodexModelPreferenceIsValidatedAndPersisted()
        {
            var directory = CreateTestDirectory();
            var path = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(path);
                AssertEqual(string.Empty, store.GetCodexModel(),
                    "Codex did not use its default model initially.");
                store.SetCodexModel("openai/gpt-5.3-codex");
                AssertEqual("openai/gpt-5.3-codex", store.GetCodexModel(),
                    "The selected Codex model was not persisted.");
                store.SetCodexModel(string.Empty);
                AssertEqual(string.Empty, store.GetCodexModel(),
                    "The Codex default could not be restored.");

                var rejected = false;
                try
                {
                    store.SetCodexModel("model\" --dangerous");
                }
                catch (ArgumentException)
                {
                    rejected = true;
                }

                Assert(rejected, "An unsafe Codex model ID was accepted.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void CodexModelOverrideIsAppliedToEveryExecShape()
        {
            AssertEqual(
                "exec --model \"gpt-5.3-codex\" --ephemeral --json -",
                CodexCli.ApplyModelOverride(
                    "exec --ephemeral --json -",
                    "gpt-5.3-codex"),
                "The model was not added to a new Codex operation.");
            AssertEqual(
                "exec --model \"gpt-5.3-codex\" resume --json session-id -",
                CodexCli.ApplyModelOverride(
                    "exec resume --json session-id -",
                    "gpt-5.3-codex"),
                "The model was not added to a resumed Codex chat.");
            AssertEqual(
                "exec --model \"gpt-5.3-codex\" review --uncommitted",
                CodexCli.ApplyModelOverride(
                    "exec review --uncommitted",
                    "gpt-5.3-codex"),
                "The model was not added to a Codex review.");
            AssertEqual(
                "exec review --uncommitted",
                CodexCli.ApplyModelOverride("exec review --uncommitted", string.Empty),
                "The default Codex model unexpectedly changed command arguments.");
        }

        private static void CodexModelCatalogIsParsedSafely()
        {
            var models = CodexModelReader.ParseResponse(
                "{\"result\":{\"data\":["
                    + "{\"model\":\"gpt-5.3-codex\",\"hidden\":false},"
                    + "{\"model\":\"hidden-model\",\"hidden\":true},"
                    + "{\"model\":\"bad model\",\"hidden\":false}]}}" );
            Assert(models.SequenceEqual(new[] { "gpt-5.3-codex" }),
                "The visible Codex model catalog was not parsed safely.");
            Assert(CodexModelReader.ParseResponse("not-json").Count == 0,
                "An invalid Codex model catalog was accepted.");
        }

        private static void CodexSettingsExposeModelSelection()
        {
            var root = FindRepositoryRoot();
            var document = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CodexSettingsDialog.xaml"));
            var selector = document.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name"
                    && attribute.Value == "ModelComboBox"));
            Assert(
                (selector.Attribute("Style")?.Value ?? string.Empty)
                    .Contains("ComboBoxStyleKey"),
                "The Codex model selector no longer follows the Visual Studio theme.");
            Assert(document.Descendants().Any(element =>
                    (element.Attribute("Content")?.Value ?? string.Empty) == "Save model"),
                "Codex Settings no longer exposes the model save action.");
        }

        private static void HomeIsShownOncePerVersion()
        {
            var directory = CreateTestDirectory();
            var path = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(path);
                Assert(store.ShouldShowHome("1.0.1"),
                    "The Home page was not offered for a new version.");
                store.MarkHomeSeen("1.0.1");
                Assert(!store.ShouldShowHome("1.0.1"),
                    "The Home page was offered repeatedly for the same version.");
                Assert(store.ShouldShowHome("1.1.0"),
                    "The Home page was not offered after an extension update.");
                store.Clear();
                Assert(store.ShouldShowHome("1.0.1"),
                    "Clearing local data did not reset the Home page state.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void TelemetryClassificationIsCoarse()
        {
            AssertEqual("build", CppPilotTelemetry.ClassifyOperation("CheckLastBuildWarningsAsync"),
                "A build operation was classified incorrectly.");
            AssertEqual("review", CppPilotTelemetry.ClassifyOperation("ReviewBranchChangesAsync"),
                "A review operation was classified incorrectly.");
            AssertEqual("chat", CppPilotTelemetry.ClassifyOperation("SendCodexChatPromptAsync"),
                "A chat operation was classified incorrectly.");
            AssertEqual("crash", CppPilotTelemetry.ClassifyOperation("AnalyzeCurrentCrashAsync"),
                "A crash operation was classified incorrectly.");
            AssertEqual("5_to_30s", CppPilotTelemetry.BucketDuration(TimeSpan.FromSeconds(12)),
                "A telemetry duration was not bucketed.");
        }

        private static void TelemetryPayloadContainsOnlyProvidedProperties()
        {
            var payload = CppPilotTelemetry.CreatePayload(
                "test-key",
                "CppPilot.Operation",
                new Dictionary<string, string>
                {
                    ["category"] = "build",
                    ["outcome"] = "completed"
                });
            Assert(payload.Contains("CppPilot.Operation") && payload.Contains("completed"),
                "The telemetry event was not serialized.");
            Assert(!payload.Contains("source.cpp")
                && !payload.Contains("prompt")
                && !payload.Contains("workingDirectory"),
                "The minimal telemetry payload contains an unexpected sensitive field.");
        }

        private static void VisualStudioTelemetryIsCoarse()
        {
            AssertEqual("vs2019", CppPilotTelemetry.ClassifyVisualStudioVersion("16.11"),
                "Visual Studio 2019 was classified incorrectly.");
            AssertEqual("vs2022", CppPilotTelemetry.ClassifyVisualStudioVersion("17.14.3"),
                "Visual Studio 2022 was classified incorrectly.");
            AssertEqual("vs2026", CppPilotTelemetry.ClassifyVisualStudioVersion("18.0"),
                "Visual Studio 2026 was classified incorrectly.");
            AssertEqual("unknown", CppPilotTelemetry.ClassifyVisualStudioVersion("preview"),
                "An unknown Visual Studio version was not kept anonymous.");
        }

        private static void TelemetryBuildContractIsConsistent()
        {
            var root = FindRepositoryRoot();
            foreach (var relativePath in new[]
            {
                Path.Combine("src", "CppPilot", "CppPilot.csproj"),
                Path.Combine("src", "CppPilot.VS2019", "CppPilot.VS2019.csproj")
            })
            {
                var project = File.ReadAllText(Path.Combine(root, relativePath));
                Assert(project.Contains("CPPPILOT_TELEMETRY_CONNECTION_STRING")
                    && project.Contains("CppPilotTelemetryConnectionString"),
                    "A Visual Studio package cannot receive the telemetry endpoint.");
            }

            var privacy = File.ReadAllText(Path.Combine(root, "PRIVACY.md"));
            Assert(privacy.Contains("explicitly selects")
                && privacy.Contains("does not attach a stable user or device identifier"),
                "The privacy notice does not document the telemetry consent contract.");
            var workflow = File.ReadAllText(Path.Combine(
                root, ".github", "workflows", "release.yml"));
            Assert(workflow.Contains(
                    "secrets.CPPPILOT_TELEMETRY_CONNECTION_STRING"),
                "Release builds do not receive the protected telemetry configuration.");
        }

        private static void LegacyPreferencesSurviveUpgrade()
        {
            var directory = CreateTestDirectory();
            var preferencesPath = Path.Combine(directory, "preferences.json");
            try
            {
                File.WriteAllText(
                    preferencesPath,
                    "{\"SuccessfulOperations\":4,\"RemovedLegacySetting\":true}");
                var store = new CppPilotPreferencesStore(preferencesPath);
                AssertEqual("Unknown", store.GetTelemetryConsent(),
                    "Legacy preferences unexpectedly enabled telemetry.");
                AssertEqual(string.Empty, store.GetCodexModel(),
                    "Legacy preferences unexpectedly selected a Codex model.");
                store.SetTelemetryConsent(true);
                AssertEqual("Enabled", store.GetTelemetryConsent(),
                    "New preferences could not replace the legacy preference format.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void NullLegacyMessageFieldsAreNormalized()
        {
            var directory = CreateTestDirectory();
            var historyPath = Path.Combine(directory, "chat-history.json");
            try
            {
                File.WriteAllText(
                    historyPath,
                    "[{\"Id\":\"legacy-null\",\"WorkingDirectory\":\"C:\\\\legacy\","
                        + "\"Messages\":[{\"Author\":null,\"Text\":null,\"ImagePaths\":null,\"FilePaths\":null}]}]");
                var message = new ChatHistoryStore(historyPath)
                    .Load()
                    .Single()
                    .Messages
                    .Single();
                AssertEqual(string.Empty, message.Author,
                    "A null legacy author was not normalized.");
                AssertEqual(string.Empty, message.Text,
                    "A null legacy message was not normalized.");
                Assert(message.ImagePaths != null && message.ImagePaths.Count == 0,
                    "A null legacy image list was not normalized.");
                Assert(message.FilePaths != null && message.FilePaths.Count == 0,
                    "A null legacy file list was not normalized.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void CorruptPreferencesRecoverSafely()
        {
            var directory = CreateTestDirectory();
            var preferencesPath = Path.Combine(directory, "preferences.json");
            try
            {
                File.WriteAllText(preferencesPath, "{not valid json");
                var preferences = new CppPilotPreferencesStore(preferencesPath).Load();
                AssertEqual("Unknown", preferences.TelemetryConsent,
                    "Corrupt preferences did not recover to telemetry disabled by default.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void VsixUpdateContractIsStable()
        {
            var root = FindRepositoryRoot();
            AssertPackageContract(
                Path.Combine(root, "src", "CppPilot", "CppPilot.csproj"),
                Path.Combine(root, "src", "CppPilot", "source.extension.vsixmanifest"),
                "CppPilot.e2b3ac36-7184-4e7d-be91-ba4c9984df91");
            AssertPackageContract(
                Path.Combine(root, "src", "CppPilot.VS2019", "CppPilot.VS2019.csproj"),
                Path.Combine(root, "src", "CppPilot.VS2019", "source.extension.vsixmanifest"),
                "CppPilot.VS2019.e2b3ac36-7184-4e7d-be91-ba4c9984df91");
        }

        private static void AssertPackageContract(
            string projectPath,
            string manifestPath,
            string expectedIdentity)
        {
            var project = XDocument.Load(projectPath);
            var projectVersion = project.Descendants("Version").Single().Value;
            var manifest = XDocument.Load(manifestPath);
            var identity = manifest.Descendants()
                .Single(element => element.Name.LocalName == "Identity");
            AssertEqual(expectedIdentity, identity.Attribute("Id")?.Value ?? string.Empty,
                "The stable VSIX identity changed and would break Marketplace updates.");
            AssertEqual(projectVersion, identity.Attribute("Version")?.Value ?? string.Empty,
                "The project and VSIX manifest versions are not synchronized.");
            AssertEqual("1.3.0", projectVersion,
                "The update-contract test does not match the stable release.");
        }

        private static void VisualStudioInstallationTargetsRemainCompatible()
        {
            var root = FindRepositoryRoot();
            AssertInstallationTargets(
                Path.Combine(root, "src", "CppPilot", "source.extension.vsixmanifest"),
                "[17.0,19.0)",
                requiresAmd64: true);
            AssertInstallationTargets(
                Path.Combine(
                    root,
                    "src",
                    "CppPilot.VS2019",
                    "source.extension.vsixmanifest"),
                "[16.0,17.0)",
                requiresAmd64: false);
        }

        private static void HomeCodexSettingsActionRemainsVisible()
        {
            var root = FindRepositoryRoot();
            var document = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            var button = document.Descendants()
                .Single(element => element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name"
                    && attribute.Value == "HomeCodexSettingsButton"));

            Assert(
                (button.Attribute("Style")?.Value ?? string.Empty)
                    .Contains("CppPilotPrimaryButtonStyle"),
                "The Home Codex settings action no longer uses a visible primary style.");
            AssertEqual(
                "Codex Settings",
                button.Attribute("Content")?.Value ?? string.Empty,
                "The Home Codex settings action is not clearly labelled.");
            Assert(document.Descendants().Any(element =>
                    element.Attributes().Any(attribute =>
                        attribute.Name.LocalName == "Name"
                        && attribute.Value == "HomeCodexUsageRefreshButton")),
                "The Home page no longer exposes a Codex usage refresh action.");
        }

        private static void SharedVisualStylesRemainPackaged()
        {
            var root = FindRepositoryRoot();
            var styles = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotStyles.xaml"));
            var keys = styles.Descendants()
                .Attributes()
                .Where(attribute => attribute.Name.LocalName == "Key")
                .Select(attribute => attribute.Value)
                .ToArray();
            Assert(keys.Contains("CppPilotSharedButtonStyle")
                    && keys.Contains("CppPilotSharedPrimaryButtonStyle")
                    && keys.Contains("CppPilotCardStyle"),
                "The shared visual style contract is incomplete.");
            var secondaryStyle = styles.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Key"
                    && attribute.Value == "CppPilotSharedButtonStyle"));
            var secondaryBackground = secondaryStyle.Elements().Single(element =>
                element.Name.LocalName == "Setter"
                && (element.Attribute("Property")?.Value ?? string.Empty) == "Background");
            Assert(
                (secondaryBackground.Attribute("Value")?.Value ?? string.Empty)
                    .Contains("CommandBarGradientKey"),
                "Enabled secondary buttons no longer have a distinct themed surface.");

            var toolWindow = File.ReadAllText(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            Assert(toolWindow.Contains(
                    "BasedOn=\"{StaticResource CppPilotSharedButtonStyle}\""),
                "The tool-window buttons no longer inherit the shared secondary style.");

            foreach (var dialog in new[] { "CodexSettingsDialog.xaml", "CodexSetupDialog.xaml" })
            {
                var xaml = File.ReadAllText(Path.Combine(root, "src", "CppPilot", dialog));
                Assert(xaml.Contains("CppPilotStyles.xaml"),
                    dialog + " no longer imports the shared visual styles.");
            }

            var vs2019Project = File.ReadAllText(Path.Combine(
                root,
                "src",
                "CppPilot.VS2019",
                "CppPilot.VS2019.csproj"));
            Assert(vs2019Project.Contains("CppPilotStyles.xaml"),
                "The VS2019 package does not compile the shared visual styles.");
        }

        private static void PersistentHomeNavigationRemainsAvailable()
        {
            var root = FindRepositoryRoot();
            var xaml = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            var namedElements = xaml.Descendants()
                .SelectMany(element => element.Attributes())
                .Where(attribute => attribute.Name.LocalName == "Name")
                .Select(attribute => attribute.Value)
                .ToArray();
            Assert(namedElements.Contains("OperationHomeButton"),
                "Operation views no longer expose persistent Home navigation.");
            Assert(namedElements.Contains("HomeVersionText"),
                "CppPilot Home no longer displays the installed version.");

            var orchestration = File.ReadAllText(Path.Combine(
                root,
                "src",
                "CppPilot",
                "ExplainBuildErrorsCommand.cs"));
            Assert(orchestration.Contains("HomeRequested = OpenHomeAsync"),
                "The persistent Home action is not connected to the package orchestration.");
        }

        private static void ResponsiveActionLayoutRemainsCompact()
        {
            var root = FindRepositoryRoot();
            var xaml = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            XElement Find(string name) => xaml.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name" && attribute.Value == name));

            foreach (var action in new[]
            {
                "CopyButton",
                "ReviewCodexChangesButton",
                "UndoCodexChangesButton"
            })
            {
                Assert(Find(action).Ancestors().Any(element => element.Name.LocalName == "Popup"),
                    action + " should remain in the secondary action menu.");
            }

            Assert(!Find("FixBuildErrorsButton").Ancestors()
                    .Any(element => element.Name.LocalName == "Popup"),
                "The primary build-fix action was moved out of the main action bar.");
            Assert(Find("NewChatButton").Ancestors().Any(element =>
                    element.Attributes().Any(attribute =>
                        attribute.Name.LocalName == "Name"
                        && attribute.Value == "ChatHistoryPanel")),
                "New Chat should remain outside the narrow composer action row.");
            foreach (var action in new[]
            {
                "HomeCheckBuildButton",
                "HomeReviewButton",
                "HomeChatButton"
            })
            {
                AssertEqual(
                    "Right",
                    Find(action).Attribute("HorizontalAlignment")?.Value ?? string.Empty,
                    action + " is no longer stacked for narrow Home layouts.");
            }
        }

        private static void CodexUsageWindowsAreParsedAndFormatted()
        {
            const string response = @"{""id"":2,""result"":{""rateLimits"":{""limitId"":""codex"",""primary"":{""usedPercent"":25,""windowDurationMins"":300,""resetsAt"":1788202800},""secondary"":{""usedPercent"":60,""windowDurationMins"":10080,""resetsAt"":1788807600}},""rateLimitsByLimitId"":{""codex"":{""limitId"":""codex"",""primary"":{""usedPercent"":25,""windowDurationMins"":300,""resetsAt"":1788202800},""secondary"":{""usedPercent"":60,""windowDurationMins"":10080,""resetsAt"":1788807600}}}}}";
            var snapshot = CodexUsageSnapshot.ParseResponse(response);
            Assert(snapshot != null, "A valid Codex usage response was rejected.");
            AssertEqual("2", snapshot!.Windows.Count.ToString(),
                "Codex quota windows were not parsed.");
            var formatted = snapshot.Format(DateTimeOffset.FromUnixTimeSeconds(1788199200));
            Assert(formatted.Contains("75% available (5-hour limit)"),
                "The primary Codex quota was not formatted as available usage.");
            Assert(formatted.Contains("40% available (weekly limit)"),
                "The secondary Codex quota was not formatted as available usage.");
        }

        private static void HomeChatDoesNotRequireGit()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                control.ShowHome(
                    "NonGitSolution",
                    "Not a Git workspace",
                    hasSolution: true,
                    hasGitWorkspace: false,
                    hasSelectedProject: false);

                Assert(control.HomeChatButton.IsEnabled,
                    "Codex Chat was disabled for a solution outside Git.");
                Assert(!control.HomeReviewButton.IsEnabled,
                    "Git review was enabled outside a Git workspace.");
            });
        }

        private static void CodexUsageGracefullyRejectsUnsupportedResponses()
        {
            Assert(CodexUsageSnapshot.ParseResponse("not-json") == null,
                "Malformed app-server output produced a usage snapshot.");
            Assert(CodexUsageSnapshot.ParseResponse(
                @"{""id"":2,""error"":{""message"":""unsupported""}}") == null,
                "An app-server error produced a usage snapshot.");
            Assert(CodexUsageSnapshot.ParseResponse(
                @"{""id"":2,""result"":{""rateLimits"":null}}") == null,
                "An empty rate-limit response produced a usage snapshot.");
        }

        private static void AssertInstallationTargets(
            string manifestPath,
            string expectedVersionRange,
            bool requiresAmd64)
        {
            var targets = XDocument.Load(manifestPath)
                .Descendants()
                .Where(element => element.Name.LocalName == "InstallationTarget")
                .ToArray();
            AssertEqual("3", targets.Length.ToString(),
                "The Community, Professional, and Enterprise targets are not all present.");
            foreach (var target in targets)
            {
                AssertEqual(
                    expectedVersionRange,
                    target.Attribute("Version")?.Value ?? string.Empty,
                    "A Visual Studio installation range changed unexpectedly.");
                var architecture = target.Elements()
                    .FirstOrDefault(element => element.Name.LocalName == "ProductArchitecture")
                    ?.Value;
                AssertEqual(
                    requiresAmd64 ? "amd64" : string.Empty,
                    architecture ?? string.Empty,
                    "The VSIX architecture contract changed unexpectedly.");
            }
        }

        private static CppPilotToolWindowControl CreateChatControl(string userMessage)
        {
            var conversation = new ChatConversation
            {
                WorkingDirectory = Environment.CurrentDirectory,
                Messages = new List<ChatHistoryMessage>
                {
                    new ChatHistoryMessage
                    {
                        Author = "You",
                        Text = userMessage
                    }
                }
            };
            var control = new CppPilotToolWindowControl();
            control.ShowChat(conversation, new[] { conversation });
            return control;
        }

        private static void AppendChatMessage(
            CppPilotToolWindowControl control,
            ChatHistoryMessage message)
        {
            var method = typeof(CppPilotToolWindowControl).GetMethod(
                "AppendChatMessageIncrementally",
                BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException(
                    "The incremental chat renderer was not found.");
            method.Invoke(control, new object[] { message });
        }

        private static string ReadDocumentText(CppPilotToolWindowControl control)
        {
            return new TextRange(
                control.ResultDocument.Document.ContentStart,
                control.ResultDocument.Document.ContentEnd).Text;
        }

        private static void RunOnStaThread(Action action)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    failure = exception is TargetInvocationException target
                        && target.InnerException != null
                            ? target.InnerException
                            : exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(TimeSpan.FromSeconds(10)))
            {
                throw new InvalidOperationException(
                    "The WPF chat rendering test did not complete.");
            }

            if (failure != null)
            {
                throw new InvalidOperationException(
                    "The WPF chat rendering test failed.",
                    failure);
            }
        }

        private static string FindRepositoryRoot()
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(current.FullName, "CppPilot.sln")))
                {
                    return current.FullName;
                }

                current = current.Parent;
            }

            throw new InvalidOperationException("The CppPilot repository root was not found.");
        }

        private static string CreateTestDirectory()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "CppPilot.Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static ParserResult Process(
            string json,
            Action<string>? threadStarted = null)
        {
            var output = new StringBuilder();
            var errors = new StringBuilder();
            var progress = new List<string>();
            CodexCli.ProcessJsonEvent(
                json,
                output,
                errors,
                new ImmediateProgress<string>(progress.Add),
                threadStarted ?? (_ => { }),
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
