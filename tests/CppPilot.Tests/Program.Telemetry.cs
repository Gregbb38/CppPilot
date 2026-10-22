using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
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
            AssertEqual("build", CppPilotTelemetry.ClassifyOperation("FixSelectedDiagnosticAsync"),
                "A Visual Studio diagnostic operation was classified incorrectly.");
            AssertEqual("review", CppPilotTelemetry.ClassifyOperation("ReviewBranchChangesAsync"),
                "A review operation was classified incorrectly.");
            AssertEqual("chat", CppPilotTelemetry.ClassifyOperation("SendChatMessageAsync"),
                "A chat operation was classified incorrectly.");
            AssertEqual("crash", CppPilotTelemetry.ClassifyOperation("AnalyzeCurrentCrashAsync"),
                "A crash operation was classified incorrectly.");
            AssertEqual("5_to_30s", CppPilotTelemetry.BucketDuration(TimeSpan.FromSeconds(12)),
                "A telemetry duration was not bucketed.");
        }

        private static void EveryOperationHasStableTelemetryCategory()
        {
            // Operation names drive logs, telemetry categories, and the consent invitation.
            // A new or renamed operation must be added here with its intended category.
            var expected = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["AnalyzeCurrentCrashAsync"] = "crash",
                ["AnalyzeCrashDumpAsync"] = "crash",
                ["FixCrashAsync"] = "crash",
                ["CheckBuildAsync"] = "build",
                ["CheckLastBuildAsync"] = "build",
                ["CheckLastBuildWarningsAsync"] = "build",
                ["CheckSelectedProjectAsync"] = "build",
                ["AnalyzeSolutionAsync"] = "build",
                ["AnalyzeSelectedProjectAsync"] = "build",
                ["AnalyzeBuildPerformanceAsync"] = "build",
                ["OpenErrorFixPickerAsync"] = "build",
                ["FixBuildAsync"] = "build",
                ["FixWarningChoiceAsync"] = "build",
                ["FixAllWarningsAsync"] = "build",
                ["FixSelectedDiagnosticAsync"] = "build",
                ["RebuildAndRefreshAsync"] = "build",
                ["ReviewCurrentChangesAsync"] = "review",
                ["ReviewBranchChangesAsync"] = "review",
                ["ReviewCurrentFileChangesAsync"] = "review",
                ["ReviewEntireCurrentFileAsync"] = "review",
                ["FixReviewFindingsAsync"] = "review",
                ["ReviewLatestAgentChangesAsync"] = "review",
                ["UndoLatestAgentChangesAsync"] = "settings",
                ["StartCommitMessageGenerationAsync"] = "settings",
                ["OpenChatAsync"] = "chat",
                ["SendChatMessageAsync"] = "chat",
                ["ConfigureAgentCliAsync"] = "settings"
            };
            var source = ReadCommandSource(FindRepositoryRoot());
            var found = new HashSet<string>(StringComparer.Ordinal);
            const string call = "RunOperationAsync(";
            for (var index = source.IndexOf(call, StringComparison.Ordinal);
                index >= 0;
                index = source.IndexOf(call, index + call.Length, StringComparison.Ordinal))
            {
                if (source.Substring(Math.Max(0, index - 11), 11) == "Task<bool> ")
                {
                    continue;
                }

                var start = index + call.Length;
                var end = start;
                for (var depth = 1; depth > 0; end++)
                {
                    depth += source[end] == '(' ? 1 : source[end] == ')' ? -1 : 0;
                }

                var arguments = source.Substring(start, end - start - 1).Trim();
                var methodGroup = new string(arguments
                    .TakeWhile(character => char.IsLetterOrDigit(character) || character == '_')
                    .ToArray());
                var rest = arguments.Substring(methodGroup.Length).TrimStart();
                string name;
                if (methodGroup.Length > 0 && (rest.Length == 0 || rest[0] == ','))
                {
                    name = methodGroup;
                }
                else
                {
                    const string explicitName = "operationName: nameof(";
                    var nameIndex = arguments.IndexOf(explicitName, StringComparison.Ordinal);
                    Assert(nameIndex >= 0,
                        "An operation lambda does not pass an explicit operationName: "
                            + arguments.Substring(0, Math.Min(80, arguments.Length)));
                    var nameStart = nameIndex + explicitName.Length;
                    name = arguments.Substring(
                        nameStart,
                        arguments.IndexOf(')', nameStart) - nameStart);
                }

                found.Add(name);
            }

            var commandType = typeof(CppPilotCommands);
            foreach (var name in found)
            {
                Assert(expected.ContainsKey(name),
                    "Operation " + name + " has no expected telemetry category.");
                Assert(commandType
                        .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
                        .Any(method => method.Name == name),
                    "Operation " + name + " does not name a command method.");
                AssertEqual(expected[name], CppPilotTelemetry.ClassifyOperation(name),
                    "Operation " + name + " has an unexpected telemetry category.");
                var opensOnly = name == "ConfigureAgentCliAsync" || name == "OpenChatAsync";
                AssertEqual((!opensOnly).ToString(),
                    CppPilotCommands.IsTelemetryEligibleOperation(name).ToString(),
                    "Operation " + name + " has an unexpected telemetry invitation eligibility.");
            }

            foreach (var name in expected.Keys)
            {
                Assert(found.Contains(name),
                    "Expected operation " + name + " is no longer started by CppPilot.");
            }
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
    }
}
