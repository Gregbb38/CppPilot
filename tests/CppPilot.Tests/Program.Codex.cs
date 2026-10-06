using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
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
            Assert(result.Progress.Any(line => line.Contains("Get-Content")
                && line.Contains("bad<name>.cpp")),
                "Codex CLI activity did not include the command.");
            var longActivity = CodexCli.GetCommandActivityStatus(
                "git status\n" + new string('x', 300));
            Assert(longActivity.Length < 270 && longActivity.EndsWith("..."),
                "Codex CLI command activity was not bounded to one short line.");
        }

        private static void RepeatedCodexCommandsRemainVisible()
        {
            var progress = new List<string>();
            var activities = new HashSet<string>(StringComparer.Ordinal);
            var output = new StringBuilder();
            var errors = new StringBuilder();
            var statuses = new HashSet<string>(StringComparer.Ordinal);
            var context = new HashSet<string>(StringComparer.Ordinal);
            foreach (var itemId in new[] { "command-1", "command-1", "command-2" })
            {
                CodexCli.ProcessJsonEvent(
                    "{\"type\":\"item.started\",\"item\":{\"type\":\"command_execution\","
                        + "\"id\":\"" + itemId + "\",\"command\":\"git status --short\"}}",
                    output,
                    errors,
                    new ImmediateProgress<string>(progress.Add),
                    null,
                    statuses,
                    context,
                    activities);
            }

            Assert(progress.Count(line => line.Contains("git status --short")) == 2,
                "Separate Codex executions of the same command were collapsed.");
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

        private static void KnownCodexWindowsInstallationsAreDetected()
        {
            var directory = CreateTestDirectory();
            try
            {
                var localAppData = Path.Combine(directory, "LocalAppData");
                var applicationData = Path.Combine(directory, "AppData");
                var nativeExecutable = Path.Combine(
                    localAppData,
                    "Programs",
                    "OpenAI",
                    "Codex",
                    "bin",
                    "codex.exe");
                var npmExecutable = Path.Combine(
                    applicationData,
                    "npm",
                    "node_modules",
                    "@openai",
                    "codex",
                    "vendor",
                    "codex.exe");
                Directory.CreateDirectory(Path.GetDirectoryName(nativeExecutable)!);
                Directory.CreateDirectory(Path.GetDirectoryName(npmExecutable)!);
                File.WriteAllText(nativeExecutable, string.Empty);
                File.WriteAllText(npmExecutable, string.Empty);

                var installations = CodexCli.FindKnownWindowsInstallations(
                    directory,
                    localAppData,
                    applicationData);
                Assert(installations.Any(item =>
                        string.Equals(item.Executable, nativeExecutable,
                            StringComparison.OrdinalIgnoreCase)
                        && item.Source == "Codex Windows installer"),
                    "The native Codex Windows installation was not detected outside PATH.");
                Assert(installations.Any(item =>
                        string.Equals(item.Executable, npmExecutable,
                            StringComparison.OrdinalIgnoreCase)
                        && item.Source == "npm package"),
                    "The Codex npm package executable was not detected outside PATH.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        private static void CompatibleCodexHelpIsAccepted()
        {
            var result = CodexCompatibility.Evaluate(
                "--json --sandbox --skip-git-repo-check --ephemeral --image",
                "--uncommitted",
                "--json --image",
                "--listen");
            Assert(result.IsSupported, "A compatible Codex CLI was rejected.");
        }

        private static void CodexCompatibilityAcceptsCapabilityEquivalentVersions()
        {
            foreach (var helpSuffix in new[]
            {
                string.Empty,
                " --future-option --experimental-feature",
                "\r\nCodex CLI next release"
            })
            {
                var result = CodexCompatibility.Evaluate(
                    "--json --sandbox --skip-git-repo-check --ephemeral --image" + helpSuffix,
                    "--uncommitted" + helpSuffix,
                    "--json --image" + helpSuffix,
                    "--listen" + helpSuffix);
                Assert(result.IsSupported,
                    "A capability-equivalent Codex CLI version was rejected.");
            }

            Assert(!CodexCompatibility.Evaluate(
                    "--json --sandbox --skip-git-repo-check --ephemeral --image",
                    "--uncommitted",
                    "--json --image",
                    "serve over stdio")
                .IsSupported,
                "A Codex version without the WebSocket approval transport was accepted.");
        }

        private static void ShortImageOptionIsAccepted()
        {
            var result = CodexCompatibility.Evaluate(
                "--json --sandbox --skip-git-repo-check --ephemeral -i,",
                "--uncommitted",
                "--json -i,",
                "--listen");
            Assert(result.IsSupported,
                "A Codex CLI exposing the supported short image option was rejected.");
        }

        private static void MissingCodexCapabilityIsReported()
        {
            var result = CodexCompatibility.Evaluate(
                "--json --sandbox --skip-git-repo-check --ephemeral",
                "--uncommitted",
                "--json --image",
                "--listen");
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
                "--json",
                "--listen");
            Assert(!result.IsSupported,
                "A Codex CLI without resumed-chat images was accepted.");
            Assert(
                result.GetErrorMessage().Contains("images in resumed chats"),
                "The missing resumed-chat image capability was not identified.");
        }

        private static void EveryMissingCapabilityIsReportedOnce()
        {
            var result = CodexCompatibility.Evaluate(
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty);
            AssertEqual("9", result.MissingCapabilities.Count.ToString(),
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
                "images in resumed chats",
                "interactive approval protocol"
            })
            {
                Assert(result.MissingCapabilities.Contains(capability),
                    "The missing capability was not reported: " + capability);
            }
        }

        private static void CodexCommandProfilesCoverEveryRequestMode()
        {
            var analysis = CodexCli.CreateExecArguments("read-only");
            Assert(analysis.StartsWith("exec --ephemeral ", StringComparison.Ordinal)
                    && analysis.Contains("--sandbox read-only")
                    && analysis.Contains("approval_policy=\"on-request\"")
                    && analysis.Contains("--skip-git-repo-check")
                    && analysis.EndsWith("--json -", StringComparison.Ordinal),
                "Codex analysis, explanation, warning, or crash requests lost their read-only profile.");

            var fix = CodexCli.CreateExecArguments("workspace-write");
            Assert(fix.Contains("--sandbox workspace-write")
                    && fix.Contains("--ephemeral")
                    && fix.EndsWith("--json -", StringComparison.Ordinal),
                "Codex fix requests lost their ephemeral workspace-write profile.");

            var review = CodexCli.CreateReviewArguments();
            Assert(review.Contains(" review --ephemeral --json -")
                    && !review.Contains("--sandbox workspace-write"),
                "Codex file and branch reviews no longer use the native ephemeral review command.");

            var uncommittedReview = CodexCli.CreateUncommittedReviewArguments("en");
            Assert(uncommittedReview.Contains(" review --ephemeral --json --uncommitted")
                    && !uncommittedReview.EndsWith(" -", StringComparison.Ordinal),
                "Codex uncommitted review no longer uses its prompt-free native scope.");

            var directory = CreateTestDirectory();
            try
            {
                var firstImage = Path.Combine(directory, "first screenshot.png");
                var followUpImage = Path.Combine(directory, "follow-up.png");
                File.WriteAllBytes(firstImage, new byte[] { 1 });
                File.WriteAllBytes(followUpImage, new byte[] { 2 });

                var newChat = CodexCli.CreateChatArguments(null, new[] { firstImage });
                Assert(newChat.StartsWith("exec ", StringComparison.Ordinal)
                        && !newChat.StartsWith("exec resume ", StringComparison.Ordinal)
                        && newChat.Contains("--sandbox workspace-write")
                        && newChat.Contains("-i \"" + firstImage + "\"")
                        && newChat.EndsWith(" -", StringComparison.Ordinal),
                    "A new Codex chat lost its writable mode, image, or stdin prompt.");

                var resumedChat = CodexCli.CreateChatArguments(
                    "session-123",
                    new[] { followUpImage });
                Assert(resumedChat.StartsWith("exec resume ", StringComparison.Ordinal)
                        && resumedChat.Contains("\"session-123\"")
                        && resumedChat.Contains("-i \"" + followUpImage + "\"")
                        && resumedChat.EndsWith(" -", StringComparison.Ordinal),
                    "A resumed Codex chat lost its session, image, or stdin prompt.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        private static void CodexAppServerPermissionDecisionsMatchProtocol()
        {
            AssertEqual("accept",
                CodexAppServerClient.ToCodexDecision(AgentPermissionDecision.AllowOnce),
                "Codex one-time approval uses the wrong app-server decision.");
            AssertEqual("accept",
                CodexAppServerClient.ToCodexDecision(AgentPermissionDecision.AllowForOperation),
                "Codex operation-scoped approval uses the wrong app-server decision.");
            AssertEqual("decline",
                CodexAppServerClient.ToCodexDecision(AgentPermissionDecision.Deny),
                "Codex denial uses the wrong app-server decision.");
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void CodexAppServerApprovalRequestsAreHandledEndToEnd()
        {
            var approvals = new HashSet<string>(StringComparer.Ordinal);
            var handlerCalls = 0;
            AgentPermissionRequest? observed = null;
            Func<AgentPermissionRequest, CancellationToken, Task<AgentPermissionDecision>> handler =
                (request, _) =>
                {
                    handlerCalls++;
                    observed = request;
                    return Task.FromResult(handlerCalls == 1
                        ? AgentPermissionDecision.AllowForOperation
                        : AgentPermissionDecision.Deny);
                };
            var commandRequest = Newtonsoft.Json.Linq.JObject.Parse(
                "{\"id\":7,\"method\":\"item/commandExecution/requestApproval\","
                    + "\"params\":{\"command\":\"dotnet test\",\"cwd\":\"C:\\\\work\\\\repo\","
                    + "\"reason\":\"verify changes\",\"itemId\":\"item-1\","
                    + "\"turnId\":\"turn-1\",\"startedAtMs\":1}}");
            var first = CodexAppServerClient.CreateServerResponseAsync(
                    commandRequest,
                    handler,
                    approvals,
                    @"C:\work\repo",
                    CancellationToken.None)
                .GetAwaiter().GetResult();
            var repeatedRequest = (Newtonsoft.Json.Linq.JObject)commandRequest.DeepClone();
            repeatedRequest["id"] = 8;
            repeatedRequest["params"]!["itemId"] = "item-2";
            repeatedRequest["params"]!["turnId"] = "turn-2";
            repeatedRequest["params"]!["startedAtMs"] = 2;
            var repeated = CodexAppServerClient.CreateServerResponseAsync(
                    repeatedRequest,
                    handler,
                    approvals,
                    @"C:\work\repo",
                    CancellationToken.None)
                .GetAwaiter().GetResult();
            AssertEqual("1", handlerCalls.ToString(),
                "An identical Codex request was presented twice after operation approval.");
            AssertEqual("accept", first["result"]?.Value<string>("decision") ?? string.Empty,
                "Codex did not receive the approved command decision.");
            AssertEqual("accept", repeated["result"]?.Value<string>("decision") ?? string.Empty,
                "Codex did not reuse the exact approved request.");
            Assert(observed != null
                    && observed.Details.Contains("dotnet test")
                    && observed.Summary == "dotnet test"
                    && observed.WorkingDirectory == @"C:\work\repo"
                    && observed.Reason == "verify changes",
                "Codex permission context lost its command, directory, or reason.");

            var changedRequest = Newtonsoft.Json.Linq.JObject.Parse(
                "{\"id\":9,\"method\":\"item/commandExecution/requestApproval\","
                    + "\"params\":{\"command\":\"dotnet publish\",\"reason\":\"publish\"}}");
            var changed = CodexAppServerClient.CreateServerResponseAsync(
                    changedRequest,
                    handler,
                    approvals,
                    @"C:\work\repo",
                    CancellationToken.None)
                .GetAwaiter().GetResult();
            AssertEqual("decline", changed["result"]?.Value<string>("decision") ?? string.Empty,
                "A different Codex command reused an unrelated operation approval.");
            AssertEqual("2", handlerCalls.ToString(),
                "Codex did not request approval for a different command scope.");

            var fileResponse = CodexAppServerClient.CreateServerResponseAsync(
                    Newtonsoft.Json.Linq.JObject.Parse(
                        "{\"id\":10,\"method\":\"item/fileChange/requestApproval\","
                            + "\"params\":{\"grantRoot\":\"C:\\\\work\\\\repo\","
                            + "\"reason\":\"update source\"}}"),
                    (_, __) => Task.FromResult(AgentPermissionDecision.AllowForOperation),
                    approvals,
                    @"C:\work\repo",
                    CancellationToken.None)
                .GetAwaiter().GetResult();
            AssertEqual("acceptForSession",
                fileResponse["result"]?.Value<string>("decision") ?? string.Empty,
                "Codex was not asked to limit repeated file approval to the same files.");

            try
            {
                CodexAppServerClient.CreateServerResponseAsync(
                        Newtonsoft.Json.Linq.JObject.Parse(
                            "{\"id\":11,\"method\":\"future/approval\",\"params\":{}}"),
                        handler,
                        approvals,
                        @"C:\work\repo",
                        CancellationToken.None)
                    .GetAwaiter().GetResult();
                throw new InvalidOperationException(
                    "An unknown Codex permission protocol request was accepted.");
            }
            catch (InvalidOperationException exception)
            {
                Assert(exception.Message.Contains("Update Codex CLI and CppPilot"),
                    "A Codex protocol mismatch did not provide update guidance.");
            }
        }

        private static void CodexAppServerAgentDeltasAreCollected()
        {
            var output = new StringBuilder();
            CodexAppServerClient.ProcessNotification(
                Newtonsoft.Json.Linq.JObject.Parse(
                    "{\"method\":\"item/agentMessage/delta\",\"params\":{\"delta\":\"first \"}}"),
                output,
                null);
            CodexAppServerClient.ProcessNotification(
                Newtonsoft.Json.Linq.JObject.Parse(
                    "{\"method\":\"item/agentMessage/delta\",\"params\":{\"delta\":\"second\"}}"),
                output,
                null);
            AssertEqual("first second", output.ToString(),
                "Codex app-server response deltas were not collected in order.");
        }

        private static void CodexAppServerCommandsShowTheirArguments()
        {
            var progress = new List<string>();
            var sink = new ImmediateProgress<string>(progress.Add);
            CodexAppServerClient.ProcessNotification(
                Newtonsoft.Json.Linq.JObject.Parse(
                    "{\"method\":\"item/started\",\"params\":{\"item\":{"
                        + "\"type\":\"commandExecution\",\"command\":\"git status --short\"}}}"),
                null,
                sink);
            CodexAppServerClient.ProcessNotification(
                Newtonsoft.Json.Linq.JObject.Parse(
                    "{\"method\":\"item/started\",\"params\":{\"item\":{"
                        + "\"type\":\"commandExecution\",\"command\":[\"rg\",\"--files\"]}}}"),
                null,
                sink);
            Assert(progress.Any(line => line.Contains("git status --short"))
                && progress.Any(line => line.Contains("rg --files")),
                "Codex app-server activity hid command arguments.");
        }

        private static void CodexAppServerResponseIsBounded()
        {
            var output = new StringBuilder("existing");
            CodexAppServerClient.ProcessNotification(
                new Newtonsoft.Json.Linq.JObject
                {
                    ["method"] = "item/agentMessage/delta",
                    ["params"] = new Newtonsoft.Json.Linq.JObject
                    {
                        ["delta"] = new string(
                            'x',
                            CodexAppServerClient.MaximumResponseCharacters + 4096)
                    }
                },
                output,
                null);
            AssertEqual(
                CodexAppServerClient.MaximumResponseCharacters.ToString(),
                output.Length.ToString(),
                "Codex app-server response deltas were retained without a memory bound.");
        }

        private static void CodexAppServerAdvertisesCurrentVersion()
        {
            var initialize = CodexAppServerClient.CreateInitializeRequest(42);
            AssertEqual("42", initialize.Value<long>("id").ToString(),
                "Codex app-server initialization lost its request identifier.");
            AssertEqual("initialize", initialize.Value<string>("method") ?? string.Empty,
                "Codex app-server initialization lost its protocol method.");
            AssertEqual(
                typeof(CodexAppServerClient).Assembly.GetName().Version?.ToString(3)
                    ?? "unknown",
                initialize["params"]?["clientInfo"]?.Value<string>("version")
                    ?? string.Empty,
                "Codex app-server advertised a stale hard-coded extension version.");
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void CodexAppServerFilePathsAreCorrelated()
        {
            var details = new Dictionary<string, string>(StringComparer.Ordinal);
            CodexAppServerClient.ProcessNotification(
                Newtonsoft.Json.Linq.JObject.Parse(
                    "{\"method\":\"item/started\",\"params\":{\"item\":{"
                        + "\"type\":\"fileChange\",\"id\":\"change-1\",\"changes\":["
                        + "{\"path\":\"src/a.cpp\"},{\"path\":\"src/b.h\"}]}}}"),
                null,
                null,
                details);
            AgentPermissionRequest? observed = null;
            CodexAppServerClient.CreateServerResponseAsync(
                    Newtonsoft.Json.Linq.JObject.Parse(
                        "{\"id\":12,\"method\":\"item/fileChange/requestApproval\","
                            + "\"params\":{\"itemId\":\"change-1\","
                            + "\"reason\":\"apply patch\"}}"),
                    (request, _) =>
                    {
                        observed = request;
                        return Task.FromResult(AgentPermissionDecision.Deny);
                    },
                    new HashSet<string>(StringComparer.Ordinal),
                    @"C:\work\repo",
                    CancellationToken.None,
                    details)
                .GetAwaiter().GetResult();
            Assert(observed != null
                    && observed.Summary.Contains("src/a.cpp")
                    && observed.Summary.Contains("src/b.h")
                    && observed.Details.Contains("Affected files:"),
                "Codex file approval did not expose the affected paths.");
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

        private static void CodexModelCatalogDeduplicatesVisibleModels()
        {
            var models = CodexModelReader.ParseResponse(
                "{\"result\":{\"data\":["
                    + "{\"model\":\" gpt-5.3-codex \"},"
                    + "{\"model\":\"GPT-5.3-CODEX\"},"
                    + "{\"model\":\"openai/gpt-5.4\",\"hidden\":false},"
                    + "{\"model\":\"private-model\",\"hidden\":true}]}}" );

            Assert(models.SequenceEqual(new[] { "gpt-5.3-codex", "openai/gpt-5.4" }),
                "The Codex model selector did not trim, filter, and deduplicate the catalog.");
            Assert(CodexModelReader.ParseResponse(
                    "{\"error\":{\"message\":\"not signed in\"}}").Count == 0,
                "An app-server model error was exposed as a selectable model.");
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

        private static void CodexUsageFollowsInterfaceLanguage()
        {
            const string response = @"{""id"":2,""result"":{""rateLimitsByLimitId"":{""codex"":{""limitId"":""codex"",""primary"":{""usedPercent"":12.5,""windowDurationMins"":300,""resetsAt"":1788202800},""secondary"":{""usedPercent"":60,""windowDurationMins"":10080,""resetsAt"":1788807600}},""burst"":{""limitId"":""burst"",""primary"":{""usedPercent"":10,""windowDurationMins"":90}},""named"":{""limitId"":""named"",""limitName"":""Team pool"",""primary"":{""usedPercent"":20,""windowDurationMins"":45}}}}}";
            var snapshot = CodexUsageSnapshot.ParseResponse(response);
            Assert(snapshot != null, "A multi-limit Codex usage response was rejected.");
            var now = DateTimeOffset.FromUnixTimeSeconds(1788199200);
            try
            {
                CppPilotLocalizer.Configure(1033);
                var english = snapshot!.Format(now);
                Assert(english.Contains("87.5% available (5-hour limit)")
                        && english.Contains("40% available (weekly limit)")
                        && english.Contains("90% available (burst)")
                        && english.Contains("80% available (Team pool)")
                        && english.Contains(" · resets "),
                    "English Codex usage text changed: " + english);

                CppPilotLocalizer.Configure(1036);
                var french = snapshot.Format(now);
                Assert(french.Contains("87,5 % disponible (limite de 5 h)")
                        && french.Contains("40 % disponible (limite hebdomadaire)")
                        && french.Contains("80 % disponible (Team pool)")
                        && french.Contains("réinitialisation : ")
                        && french.Contains("sept."),
                    "Codex usage was not formatted in French: " + french);
                Assert(!french.Contains("available") && !french.Contains("resets"),
                    "French Codex usage still contains English words: " + french);

                CppPilotLocalizer.Configure(1031);
                Assert(snapshot.Format(now).Contains("40 % verfügbar (Wochenlimit)"),
                    "Codex usage was not formatted in German.");
                CppPilotLocalizer.Configure(1040);
                Assert(snapshot.Format(now).Contains("40% disponibile (limite settimanale)"),
                    "Codex usage was not formatted in Italian.");
                CppPilotLocalizer.Configure(3082);
                Assert(snapshot.Format(now).Contains("40 % disponible (límite semanal)"),
                    "Codex usage was not formatted in Spanish.");
            }
            finally
            {
                CppPilotLocalizer.Configure(1033);
            }

            var minuteOnly = CodexUsageSnapshot.ParseResponse(
                @"{""id"":2,""result"":{""rateLimits"":{""limitId"":""codex"",""primary"":{""usedPercent"":0,""windowDurationMins"":90}}}}");
            Assert(minuteOnly != null
                    && minuteOnly.Format(now) == "100% available (90-minute limit)",
                "An unnamed Codex limit lost its generic minute label.");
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
    }
}
