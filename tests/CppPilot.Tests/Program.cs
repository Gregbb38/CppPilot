using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
                CompleteCodexBundleIsPreferred,
                CompatibleCodexHelpIsAccepted,
                ShortImageOptionIsAccepted,
                MissingCodexCapabilityIsReported,
                ResumedChatImagesAreRequired,
                EveryMissingCapabilityIsReportedOnce,
                NavigableMsvcWarningIsParsed,
                LatestBuildSectionIsPreferred,
                TelemetryConsentIsExplicitAndResettable,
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
                VisualStudioInstallationTargetsRemainCompatible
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
                (tests.Length - failures) + "/" + tests.Length + " CppPilot regression tests passed.");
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
                        + "\"Messages\":[{\"Author\":null,\"Text\":null,\"ImagePaths\":null}]}]");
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
            AssertEqual("0.9.0", projectVersion,
                "The update-contract test does not match the 0.9 release candidate.");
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
