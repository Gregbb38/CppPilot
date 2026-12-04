using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        // A Codex CLI waiting for an update or sign-in once kept a chat request running for
        // almost 15 hours. Startup steps now give up with an explanation.
        [SuppressMessage("Usage", "VSTHRD002", Justification = "The synchronous console regression runner has no UI synchronization context.")]
        private static void CodexStartupStepsDoNotWaitForever()
        {
            var directory = CreateTestDirectory();
            var previousTimeout = AgentProcessTree.StartupTimeout;
            try
            {
                var executable = Path.Combine(directory, "codex.cmd");
                File.WriteAllText(executable, "@ping -n 60 127.0.0.1 >nul\r\n");
                AgentProcessTree.StartupTimeout = TimeSpan.FromSeconds(2);
                foreach (var step in new Func<Task>[]
                {
                    () => CodexCli.CheckAuthenticationAsync(executable, CancellationToken.None),
                    () => CodexCli.CheckCompatibilityAsync(executable, CancellationToken.None)
                })
                {
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    string? message = null;
                    try
                    {
                        step().GetAwaiter().GetResult();
                    }
                    catch (InvalidOperationException exception)
                    {
                        message = exception.Message;
                    }
                    Assert(message != null && message.Contains("did not answer within 2 seconds"),
                        "A Codex startup step that never answers did not time out: " + (message ?? "no error"));
                    Assert(timer.Elapsed < TimeSpan.FromSeconds(20),
                        "A Codex startup step took " + timer.Elapsed.TotalSeconds + " seconds to give up.");
                }
            }
            finally
            {
                AgentProcessTree.StartupTimeout = previousTimeout;
                Directory.Delete(directory, true);
            }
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
            // Codex app-server reports each command through this summary.
            var activity = CodexCli.GetCommandActivityStatus(
                "powershell -Command \"Get-Content 'C:\\src\\bad<name>.cpp' | Select-Object -First 5\"");
            Assert(activity.Contains("Get-Content") && activity.Contains("bad<name>.cpp"),
                "Codex CLI activity did not include the command: " + activity);
            var longActivity = CodexCli.GetCommandActivityStatus(
                "git status\n" + new string('x', 300));
            Assert(longActivity.Length < 270 && longActivity.EndsWith("..."),
                "Codex CLI command activity was not bounded to one short line.");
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

        private static void NewestCodexIsPreferred()
        {
            AssertEqual("0.173.0", CodexCli.ParseVersion("codex-cli 0.173.0-alpha.4.1")?.ToString() ?? "null",
                "A prerelease Codex version was not read.");
            AssertEqual("null", CodexCli.ParseVersion("codex-cli")?.ToString() ?? "null",
                "A Codex without a version number was given one.");

            var installed = new CodexInstallationInfo(@"C:\installer\codex.exe", "Codex Windows installer", hasSandboxHelper: true);
            var editor = new CodexInstallationInfo(@"C:\vscode\codex.exe", "VS Code extension", hasSandboxHelper: true);
            var incomplete = new CodexInstallationInfo(@"C:\npm\codex.exe", "npm", hasSandboxHelper: false);
            var unknown = new CodexInstallationInfo(@"C:\unknown\codex.exe", "Cursor extension", hasSandboxHelper: true);
            var versions = new Dictionary<string, Version?>(StringComparer.OrdinalIgnoreCase)
            {
                [installed.Executable] = new Version(0, 163, 0),
                [editor.Executable] = new Version(0, 173, 0),
                [incomplete.Executable] = new Version(0, 180, 0),
                [unknown.Executable] = null
            };
            Version? VersionOf(string path) => versions[path];

            AssertEqual(editor.Executable,
                CodexCli.SelectPreferredInstallation(new[] { installed, incomplete, editor, unknown }, true, VersionOf)?.Executable ?? "null",
                "The newest complete Codex was not preferred.");
            AssertEqual(installed.Executable,
                CodexCli.SelectPreferredInstallation(new[] { unknown, installed }, true, VersionOf)?.Executable ?? "null",
                "A Codex of unknown version was preferred over one of known version.");
            versions[editor.Executable] = new Version(0, 163, 0);
            AssertEqual(installed.Executable,
                CodexCli.SelectPreferredInstallation(new[] { installed, editor }, true, VersionOf)?.Executable ?? "null",
                "Two Codex of the same version did not keep their order.");

            var configured = new CodexInstallationInfo(@"C:\chosen\codex.exe", CodexCli.ExecutableEnvironmentVariable, hasSandboxHelper: true);
            versions[configured.Executable] = new Version(0, 100, 0);
            versions[editor.Executable] = new Version(0, 173, 0);
            AssertEqual(configured.Executable,
                CodexCli.SelectPreferredInstallation(new[] { configured, editor }, true, VersionOf)?.Executable ?? "null",
                "A newer Codex replaced the one chosen in AI CLI Settings.");

            Assert(CodexDownload.IsNewerThan(installed, new Version(0, 163, 0)),
                "No Codex update was offered for an older Codex.");
            Assert(!CodexDownload.IsNewerThan(installed, CodexCli.ParseVersion(CodexDownload.Version))
                    && !CodexDownload.IsNewerThan(installed, null)
                    && !CodexDownload.IsNewerThan(configured, new Version(0, 100, 0)),
                "A Codex update was offered for a current, unknown or chosen Codex.");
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
            foreach (var help in new[]
            {
                "--listen",
                "Usage: codex app-server [OPTIONS]\r\n  --listen <URL>  Serve over WebSocket",
                "--listen --future-option --experimental-feature\r\nCodex CLI next release"
            })
            {
                Assert(CodexCompatibility.Evaluate(help).IsSupported,
                    "A Codex CLI with the app-server WebSocket transport was rejected: " + help);
            }
        }

        private static void MissingCodexCapabilityIsReported()
        {
            foreach (var help in new[] { string.Empty, "serve over stdio" })
            {
                var result = CodexCompatibility.Evaluate(help);
                Assert(!result.IsSupported,
                    "A Codex version without the WebSocket approval transport was accepted.");
                AssertEqual("1", result.MissingCapabilities.Count.ToString(),
                    "Codex compatibility no longer checks only the transport CppPilot uses.");
                Assert(result.GetErrorMessage().Contains("interactive approval protocol")
                        && result.GetErrorMessage().Contains("Update Codex CLI"),
                    "The missing Codex capability was not explained.");
            }
        }

        private static void CodexProtocolErrorsAreExplained()
        {
            foreach (var code in new[] { -32601, -32602 })
            {
                var error = Newtonsoft.Json.Linq.JObject.Parse(
                    "{\"code\":" + code + ",\"message\":\"unknown field `approvalsReviewer`\"}");
                var message = CodexAppServerClient.CreateRequestException(error).Message;
                Assert(message.Contains("Update Codex CLI")
                        && message.Contains("unknown field `approvalsReviewer`"),
                    "An outdated Codex protocol error was not explained: " + message);
            }

            AssertEqual("thread not found",
                CodexAppServerClient.CreateRequestException(Newtonsoft.Json.Linq.JObject.Parse(
                    "{\"code\":-32600,\"message\":\"thread not found\"}")).Message,
                "An ordinary Codex request error was reported as an outdated version.");
            AssertEqual("Codex app-server request failed.",
                CodexAppServerClient.CreateRequestException(new Newtonsoft.Json.Linq.JValue("bad")).Message,
                "A malformed Codex error was not handled.");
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
            // Older Codex versions send deltas without item IDs: keep all text in order.
            var output = new AgentMessageBuffer();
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
            AssertEqual("first second", output.Text,
                "Codex app-server response deltas were not collected in order.");
        }

        private static void CodexProgressNotesStayOutOfTheAnswer()
        {
            var progress = new List<string>();
            var sink = new ImmediateProgress<string>(progress.Add);
            var answer = new AgentMessageBuffer();
            void Notify(string json)
            {
                CodexAppServerClient.ProcessNotification(Newtonsoft.Json.Linq.JObject.Parse(json), answer, sink);
            }

            Notify("{\"method\":\"item/agentMessage/delta\",\"params\":{\"itemId\":\"m1\",\"delta\":\"I'll review the patch.\\n\"}}");
            Notify("{\"method\":\"item/agentMessage/delta\",\"params\":{\"itemId\":\"m1\",\"delta\":\"I won't modify files.\"}}");
            Notify("{\"method\":\"item/completed\",\"params\":{\"item\":{\"type\":\"agentMessage\",\"id\":\"m1\",\"text\":\"I'll review the patch.\\nI won't modify files.\"}}}");
            Notify("{\"method\":\"item/agentMessage/delta\",\"params\":{\"itemId\":\"m2\",\"delta\":\"- [P2] Clear the \"}}");
            Notify("{\"method\":\"item/agentMessage/delta\",\"params\":{\"itemId\":\"m2\",\"delta\":\"polygon\"}}");
            AssertEqual("- [P2] Clear the polygon", answer.Text,
                "A Codex progress note was joined to the answer.");
            Assert(progress.SequenceEqual(new[] { "I'll review the patch. I won't modify files." }),
                "The Codex progress note was not reported as one activity line: " + string.Join(" | ", progress));

            Notify("{\"method\":\"item/completed\",\"params\":{\"item\":{\"type\":\"agentMessage\",\"id\":\"m2\",\"text\":\"- [P2] Clear the displayed polygon.\\n\\nDetails.\"}}}");
            AssertEqual("- [P2] Clear the displayed polygon.\n\nDetails.", answer.Text,
                "The completed Codex answer did not replace its streamed text.");

            // A message completed without streamed parts still replaces the previous one.
            Notify("{\"method\":\"item/completed\",\"params\":{\"item\":{\"type\":\"agentMessage\",\"id\":\"m3\",\"text\":\"Final summary.\"}}}");
            AssertEqual("Final summary.", answer.Text, "A completed-only Codex message was ignored.");
            AssertEqual("2", progress.Count.ToString(), "The replaced Codex message was not reported as progress.");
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
            var output = new AgentMessageBuffer();
            output.Append(null, "existing");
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
                output.Text.Length.ToString(),
                "Codex app-server response deltas were retained without a memory bound.");

            output.Complete("final", new string('y', CodexAppServerClient.MaximumResponseCharacters + 4096));
            AssertEqual(
                CodexAppServerClient.MaximumResponseCharacters.ToString(),
                output.Text.Length.ToString(),
                "A completed Codex answer was retained without a memory bound.");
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
