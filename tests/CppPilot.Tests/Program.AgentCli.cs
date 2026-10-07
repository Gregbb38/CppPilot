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
        private const string AgentRequestsGoldenFile = "agent-cli-requests.txt";
        private const string UpdateGoldenVariable = "CPPPILOT_UPDATE_GOLDEN";

        private enum AgentAccess
        {
            ReadOnly,
            Write,
            Chat
        }

        private sealed class AgentScenario
        {
            public AgentScenario(
                string name,
                AgentAccess access,
                string marker,
                Func<AgentCli, string, Task<string>> run)
            {
                Name = name;
                Access = access;
                Marker = marker;
                Run = run;
            }

            public string Name { get; }

            public AgentAccess Access { get; }

            public string Marker { get; }

            public Func<AgentCli, string, Task<string>> Run { get; }
        }

        private sealed class AgentCall
        {
            public AgentCall(string cli, string arguments, string prompt)
            {
                Cli = cli;
                Arguments = arguments;
                Prompt = prompt;
            }

            public string Cli { get; }

            public string Arguments { get; }

            public string Prompt { get; }
        }

        // Every operation exposed by the AI CLI facade, with a marker that must reach the prompt.
        private static IReadOnlyList<AgentScenario> CreateAgentScenarios(string imagePath)
        {
            var none = CancellationToken.None;
            return new[]
            {
                new AgentScenario("Explain build errors", AgentAccess.ReadOnly, "DIAG-EXPLAIN",
                    (cli, work) => cli.ExplainAsync("DIAG-EXPLAIN", work, null, none)),
                new AgentScenario("Explain Error List diagnostic", AgentAccess.ReadOnly, "VSDIAG-EXPLAIN",
                    (cli, work) => cli.ExplainVisualStudioDiagnosticAsync("VSDIAG-EXPLAIN", work, null, none)),
                new AgentScenario("Fix build errors", AgentAccess.Write, "DIAG-FIX",
                    (cli, work) => cli.FixAsync("DIAG-FIX", work, null, none)),
                new AgentScenario("Fix Error List diagnostic", AgentAccess.Write, "VSDIAG-FIX",
                    (cli, work) => cli.FixVisualStudioDiagnosticAsync("VSDIAG-FIX", work, null, none)),
                new AgentScenario("Explain warnings", AgentAccess.ReadOnly, "WARN-EXPLAIN",
                    (cli, work) => cli.ExplainWarningsAsync("WARN-EXPLAIN", work, null, none)),
                new AgentScenario("Fix warning", AgentAccess.Write, "WARN-FIX",
                    (cli, work) => cli.FixWarningAsync(
                        new BuildDiagnostic(
                            Path.Combine(work, "src", "widget.cpp"),
                            42,
                            7,
                            "C4244",
                            "WARN-FIX conversion from 'double' to 'int'",
                            "widget.cpp(42,7): warning C4244: WARN-FIX"),
                        work,
                        null,
                        none)),
                new AgentScenario("Analyze crash", AgentAccess.ReadOnly, "CRASH-ANALYZE",
                    (cli, work) => cli.AnalyzeCrashAsync("CRASH-ANALYZE", work, null, none)),
                new AgentScenario("Fix crash", AgentAccess.Write, "CRASH-FIX",
                    (cli, work) => cli.FixCrashAsync("CRASH-FIX", "ANALYSIS-FIX", work, null, none)),
                new AgentScenario("Review entire file", AgentAccess.ReadOnly, "src/review-entire.cpp",
                    (cli, work) => cli.ReviewEntireFileAsync("src/review-entire.cpp", "fr", work, null, none)),
                new AgentScenario("Review file changes", AgentAccess.ReadOnly, "PATCH-FILE",
                    (cli, work) => cli.ReviewFileChangesAsync(
                        "src/review-changes.cpp", "PATCH-FILE", "en", work, null, none)),
                new AgentScenario("Review AI changes", AgentAccess.ReadOnly, "PATCH-AGENT",
                    (cli, work) => cli.ReviewAgentChangesAsync("PATCH-AGENT", "en", work, null, none)),
                new AgentScenario("Review current changes", AgentAccess.ReadOnly, "German",
                    (cli, work) => cli.ReviewAsync(true, null, null, "de", work, null, none)),
                new AgentScenario("Review branch", AgentAccess.ReadOnly, "DIFF-BRANCH",
                    (cli, work) => cli.ReviewAsync(false, "release/1.0", "DIFF-BRANCH", "en", work, null, none)),
                new AgentScenario("Fix review findings", AgentAccess.Write, "FINDINGS-FIX",
                    (cli, work) => cli.FixReviewAsync(
                        "FINDINGS-FIX", "PATCH-REVIEWED", "branch release/1.0", "es", work, null, none)),
                new AgentScenario("Generate commit message", AgentAccess.ReadOnly, "CHANGES-COMMIT",
                    (cli, work) => cli.GenerateCommitMessageAsync("CHANGES-COMMIT", "it", work, null, none)),
                new AgentScenario("Start chat with image", AgentAccess.Chat, "CHAT-NEW",
                    async (cli, work) =>
                    {
                        var turn = await cli.ChatAsync(
                            "CHAT-NEW", null, new[] { imagePath }, work, null, none);
                        return turn.Response + " | session " + turn.SessionId;
                    }),
                new AgentScenario("Resume chat", AgentAccess.Chat, "CHAT-RESUME",
                    async (cli, work) =>
                    {
                        var turn = await cli.ChatAsync(
                            "CHAT-RESUME", "session-1", Array.Empty<string>(), work, null, none);
                        return turn.Response + " | session " + turn.SessionId;
                    })
            };
        }

        private sealed class RecordedAgentRequest
        {
            public RecordedAgentRequest(AgentScenario scenario, string provider, AgentCall call, string result)
            {
                Scenario = scenario;
                Provider = provider;
                Call = call;
                Result = result;
            }

            public AgentScenario Scenario { get; }

            public string Provider { get; }

            public AgentCall Call { get; }

            public string Result { get; }
        }

        // Every scenario is run once per provider and shared by the tests that inspect it.
        private static readonly Lazy<IReadOnlyList<RecordedAgentRequest>> RecordedAgentRequests =
            new Lazy<IReadOnlyList<RecordedAgentRequest>>(RecordAgentRequests);

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static IReadOnlyList<RecordedAgentRequest> RecordAgentRequests()
        {
            var recorded = new List<RecordedAgentRequest>();
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                foreach (var provider in new[] { AgentCliProvider.Codex, AgentCliProvider.Claude })
                {
                    cli.ProviderProvider = () => provider;
                    foreach (var scenario in CreateAgentScenarios(imagePath))
                    {
                        var result = scenario.Run(cli, work).GetAwaiter().GetResult();
                        var calls = readCalls();
                        AssertEqual("1", calls.Count.ToString(),
                            scenario.Name + " with " + provider + " did not start exactly one AI CLI request.");
                        recorded.Add(new RecordedAgentRequest(scenario, provider, calls[0], result));
                    }
                }
            });
            return recorded;
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliRequestsMatchRecordedContract()
        {
            // Characterization of what each operation sends to each provider. Run with
            // CPPPILOT_UPDATE_GOLDEN=1 to accept an intentional change, then review the diff.
            var transcript = new StringBuilder();
            foreach (var request in RecordedAgentRequests.Value)
            {
                transcript.Append("### ").Append(request.Scenario.Name).Append(" | ").Append(request.Provider).Append('\n')
                    .Append("cli: ").Append(request.Call.Cli).Append('\n')
                    .Append("args: ").Append(request.Call.Arguments).Append('\n')
                    .Append("prompt:\n").Append(request.Call.Prompt).Append('\n')
                    .Append("result: ").Append(request.Result).Append("\n\n");
            }

            var actual = transcript.ToString().Replace("\r\n", "\n");
            var goldenPath = Path.Combine(
                FindRepositoryRoot(), "tests", "CppPilot.Tests", "Golden", AgentRequestsGoldenFile);
            if (Environment.GetEnvironmentVariable(UpdateGoldenVariable) == "1")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(goldenPath)!);
                File.WriteAllText(goldenPath, actual, new UTF8Encoding(false));
                Console.WriteLine("Updated " + goldenPath);
                return;
            }

            Assert(File.Exists(goldenPath),
                "The recorded AI CLI contract is missing. Run once with " + UpdateGoldenVariable + "=1.");
            var expected = File.ReadAllText(goldenPath).Replace("\r\n", "\n");
            if (expected == actual)
            {
                return;
            }

            var expectedLines = expected.Split('\n');
            var actualLines = actual.Split('\n');
            var line = 0;
            while (line < expectedLines.Length && line < actualLines.Length
                && expectedLines[line] == actualLines[line])
            {
                line++;
            }

            var section = actualLines.Take(line + 1)
                .LastOrDefault(text => text.StartsWith("### ", StringComparison.Ordinal)) ?? "(start)";
            Assert(false,
                "AI CLI requests differ from " + AgentRequestsGoldenFile + " in " + section
                    + " at line " + (line + 1) + ". Expected: "
                    + (line < expectedLines.Length ? expectedLines[line] : "(end)")
                    + " | Actual: " + (line < actualLines.Length ? actualLines[line] : "(end)"));
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliOperationsKeepTheirAccessLevel()
        {
            // These rules hold even when the recorded contract is regenerated.
            foreach (var request in RecordedAgentRequests.Value)
            {
                var provider = request.Provider;
                var call = request.Call;
                var label = request.Scenario.Name + " with " + provider;
                AssertEqual(provider.ToLowerInvariant(), call.Cli, label + " used the wrong AI CLI.");
                Assert(call.Prompt.Contains(request.Scenario.Marker),
                    label + " did not send its input to the AI CLI.");
                Assert(request.Result.StartsWith(provider.ToLowerInvariant() + " response", StringComparison.Ordinal),
                    label + " did not return the AI CLI response: " + request.Result);
                if (provider == AgentCliProvider.Codex)
                {
                    AssertCodexAccess(request.Scenario.Access, call.Arguments, label);
                }
                else
                {
                    AssertClaudeAccess(request.Scenario.Access, call.Arguments, label);
                }
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliChatStaysWithItsProvider()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                var none = CancellationToken.None;
                cli.ProviderProvider = () => AgentCliProvider.Claude;
                var codexTurn = cli.ChatAsync(
                        "CHAT-OVERRIDE", "codex-thread", Array.Empty<string>(), work, null, none,
                        providerOverride: AgentCliProvider.Codex)
                    .GetAwaiter().GetResult();
                var codexCall = readCalls().Single();
                AssertEqual("codex", codexCall.Cli,
                    "A Codex conversation was resumed through the configured Claude CLI.");
                Assert(codexCall.Arguments.StartsWith("app-server thread/resume ", StringComparison.Ordinal)
                        && codexCall.Arguments.Contains(" threadId=codex-thread "),
                    "A Codex conversation did not resume its own thread: " + codexCall.Arguments);
                AssertEqual("codex-thread", codexTurn.SessionId,
                    "The resumed Codex session identifier was lost.");

                cli.ProviderProvider = () => AgentCliProvider.Codex;
                var claudeTurn = cli.ChatAsync(
                        "CHAT-OVERRIDE", "claude-session", Array.Empty<string>(), work, null, none,
                        providerOverride: AgentCliProvider.Claude, modelOverride: "claude-model")
                    .GetAwaiter().GetResult();
                var claudeCall = readCalls().Single();
                AssertEqual("claude", claudeCall.Cli,
                    "A Claude conversation was resumed through the configured Codex CLI.");
                Assert(claudeCall.Arguments.Contains("--resume \"claude-session\"")
                        && claudeCall.Arguments.Contains("--model \"claude-model\""),
                    "A Claude conversation lost its session or model: " + claudeCall.Arguments);
                AssertEqual("claude-session", claudeTurn.SessionId,
                    "The resumed Claude session identifier was lost.");

                cli.ModelOverrideProvider = () => "codex-model";
                cli.ExplainAsync("DIAG-MODEL", work, null, none).GetAwaiter().GetResult();
                Assert(readCalls().Single().Arguments.Contains(" model=codex-model "),
                    "The configured Codex model was not applied to an analysis request.");
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliSignsInToCodexOnlyWhenNeeded()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                var none = CancellationToken.None;
                var marker = Path.Combine(FakeCliDirectory(), "calls.log.signed-in");
                var statuses = new List<string>();
                var prompts = 0;
                cli.ProviderProvider = () => AgentCliProvider.Codex;
                cli.StatusObserved = status => statuses.Add(DescribeStatus(status));
                cli.AuthenticationRequiredHandler = (executable, _) =>
                {
                    prompts++;
                    Assert(executable.EndsWith("codex.cmd", StringComparison.OrdinalIgnoreCase),
                        "The sign-in prompt did not receive the Codex executable: " + executable);
                    File.WriteAllText(marker, string.Empty);
                    return Task.FromResult(true);
                };
                using (new FakeCliMode(FakeAgentCli.SignedOutMode))
                {
                    AssertEqual("codex response",
                        cli.ExplainAsync("DIAG-SIGNIN", work, null, none).GetAwaiter().GetResult(),
                        "A Codex request did not continue after sign-in.");
                    AssertEqual("1", prompts.ToString(), "Codex sign-in was not requested exactly once.");
                    Assert(readCalls().Single().Prompt.Contains("DIAG-SIGNIN"),
                        "The request was not sent after sign-in.");
                    Assert(statuses.Contains("codex/found/sign_in_required/supported/available")
                            && statuses.Last() == "codex/found/signed_in/supported/available",
                        "Codex sign-in states were not reported: " + string.Join(" | ", statuses));

                    cli.ExplainAsync("DIAG-SIGNED-IN", work, null, none).GetAwaiter().GetResult();
                    AssertEqual("1", prompts.ToString(), "A signed-in Codex CLI asked to sign in again.");
                    readCalls();

                    File.Delete(marker);
                    cli.AuthenticationRequiredHandler = (_, __) => Task.FromResult(false);
                    var declined = false;
                    try
                    {
                        cli.ExplainAsync("DIAG-DECLINED", work, null, none).GetAwaiter().GetResult();
                    }
                    catch (OperationCanceledException)
                    {
                        declined = true;
                    }

                    Assert(declined, "Declining Codex sign-in did not cancel the operation.");
                    AssertEqual("0", readCalls().Count.ToString(),
                        "A request was sent to Codex after sign-in was declined.");
                }
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliRejectsIncompatibleCodexBeforeSending()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                var none = CancellationToken.None;
                var statuses = new List<string>();
                cli.StatusObserved = status => statuses.Add(DescribeStatus(status));
                using (new FakeCliMode(FakeAgentCli.IncompatibleMode))
                {
                    cli.ProviderProvider = () => AgentCliProvider.Codex;
                    string? error = null;
                    try
                    {
                        cli.FixAsync("DIAG-INCOMPATIBLE", work, null, none).GetAwaiter().GetResult();
                    }
                    catch (InvalidOperationException exception)
                    {
                        error = exception.Message;
                    }

                    Assert(error != null
                            && error.Contains("not compatible")
                            && error.Contains("interactive approval protocol"),
                        "An incompatible Codex CLI was not reported with its missing capability: " + error);
                    AssertEqual("0", readCalls().Count.ToString(),
                        "A request was sent to an incompatible Codex CLI.");
                    AssertEqual("codex/found/unknown/unsupported/available", statuses.LastOrDefault() ?? "(none)",
                        "The incompatible Codex CLI was not reported to telemetry.");

                    cli.ProviderProvider = () => AgentCliProvider.Claude;
                    AssertEqual("claude response",
                        cli.FixAsync("DIAG-CLAUDE", work, null, none).GetAwaiter().GetResult(),
                        "An incompatible Codex CLI blocked a Claude request.");
                    AssertEqual("claude", readCalls().Single().Cli,
                        "The Claude request did not reach Claude.");
                    AssertEqual("claude/found/unknown/supported/not_required", statuses.Last(),
                        "The Claude CLI status was not reported to telemetry.");
                }
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliUsesAppServerWithoutPermissionHandler()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                // Without a Visual Studio handler, Codex still runs through app-server and any
                // approval request is denied, as an unattended session cannot answer it.
                cli.PermissionRequestedHandler = null;
                cli.ProviderProvider = () => AgentCliProvider.Codex;
                var none = CancellationToken.None;
                AssertEqual("codex response",
                    cli.ReviewEntireFileAsync("src/unattended.cpp", "en", work, null, none)
                        .GetAwaiter().GetResult(),
                    "An unattended Codex review did not complete.");
                var review = readCalls().Single();
                Assert(review.Arguments.StartsWith("app-server thread/start sandbox=read-only ", StringComparison.Ordinal),
                    "An unattended Codex review did not use app-server: " + review.Arguments);
                var chat = cli.ChatAsync("CHAT-UNATTENDED", "session-2", Array.Empty<string>(), work, null, none)
                    .GetAwaiter().GetResult();
                Assert(readCalls().Single().Arguments.StartsWith("app-server thread/resume ", StringComparison.Ordinal)
                        && chat.SessionId == "session-2",
                    "An unattended Codex chat did not resume its app-server thread.");
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliExplainsOutdatedCodexProtocol()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                cli.ProviderProvider = () => AgentCliProvider.Codex;
                using (new FakeCliMode(FakeAgentCli.OutdatedProtocolMode))
                {
                    string? error = null;
                    try
                    {
                        cli.ExplainAsync("DIAG-OUTDATED", work, null, CancellationToken.None)
                            .GetAwaiter().GetResult();
                    }
                    catch (InvalidOperationException exception)
                    {
                        error = exception.Message;
                    }

                    Assert(error != null
                            && error.Contains("Update Codex CLI")
                            && error.Contains("approvalsReviewer"),
                        "A Codex version that rejects CppPilot's request was not explained: " + error);
                    AssertEqual("0", readCalls().Count.ToString(),
                        "A prompt was sent after Codex rejected the thread request.");
                }
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliRoutesCodexApprovalsToVisualStudio()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                var none = CancellationToken.None;
                cli.ProviderProvider = () => AgentCliProvider.Codex;
                using (new FakeCliMode(FakeAgentCli.ApprovalMode))
                {
                    AgentPermissionRequest? observed = null;
                    cli.PermissionRequestedHandler = (request, _) =>
                    {
                        observed = request;
                        return Task.FromResult(AgentPermissionDecision.AllowOnce);
                    };
                    AssertEqual("codex response (decision: accept)",
                        cli.FixAsync("DIAG-APPROVE", work, null, none).GetAwaiter().GetResult(),
                        "An approved Codex command was not accepted.");
                    Assert(observed != null
                            && observed.Provider == "Codex"
                            && observed.Action == "run a command"
                            && observed.Summary == "dotnet test"
                            && observed.Reason == "verify the fix"
                            && observed.WorkingDirectory == work,
                        "The Codex approval request reached Visual Studio incomplete.");
                    readCalls();

                    cli.PermissionRequestedHandler = (request, _) => Task.FromResult(AgentPermissionDecision.Deny);
                    AssertEqual("codex response (decision: decline)",
                        cli.FixAsync("DIAG-DENY", work, null, none).GetAwaiter().GetResult(),
                        "A denied Codex command was not declined.");
                    readCalls();

                    cli.PermissionRequestedHandler = null;
                    AssertEqual("codex response (decision: decline)",
                        cli.FixAsync("DIAG-UNATTENDED", work, null, none).GetAwaiter().GetResult(),
                        "An unattended Codex session approved a command.");
                    readCalls();
                }
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliReportsCodexTurnOutcome()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                var none = CancellationToken.None;
                cli.ProviderProvider = () => AgentCliProvider.Codex;
                using (new FakeCliMode(FakeAgentCli.FailedTurnMode))
                {
                    string? error = null;
                    try
                    {
                        cli.ExplainAsync("DIAG-FAILED", work, null, none).GetAwaiter().GetResult();
                    }
                    catch (InvalidOperationException exception)
                    {
                        error = exception.Message;
                    }

                    AssertEqual("The model is overloaded.", error ?? "(no error)",
                        "A failed Codex turn did not surface its error.");
                    readCalls();
                }

                using (new FakeCliMode(FakeAgentCli.InterruptedTurnMode))
                {
                    var cancelled = false;
                    try
                    {
                        cli.ExplainAsync("DIAG-INTERRUPTED", work, null, none).GetAwaiter().GetResult();
                    }
                    catch (OperationCanceledException)
                    {
                        cancelled = true;
                    }

                    Assert(cancelled, "An interrupted Codex turn was not reported as cancelled.");
                    readCalls();
                }
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliCancelsCodexRequestPromptly()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                cli.ProviderProvider = () => AgentCliProvider.Codex;
                using (new FakeCliMode(FakeAgentCli.UnresponsiveMode))
                using (var cancellation = new CancellationTokenSource())
                {
                    var request = cli.ExplainAsync("DIAG-CANCEL", work, null, cancellation.Token);
                    Assert(!request.Wait(TimeSpan.FromSeconds(3)),
                        "The unresponsive Codex turn completed on its own.");
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    cancellation.Cancel();
                    var cancelled = false;
                    try
                    {
                        request.GetAwaiter().GetResult();
                    }
                    catch (OperationCanceledException)
                    {
                        cancelled = true;
                    }

                    Assert(cancelled, "Cancelling a Codex request did not cancel the operation.");
                    Assert(timer.Elapsed < TimeSpan.FromSeconds(10),
                        "Cancelling a Codex request took " + timer.Elapsed.TotalSeconds + " seconds.");
                    AssertEqual("1", readCalls().Count.ToString(),
                        "The cancelled Codex request was not the only request sent.");
                }
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliNamesTheProviderWhenNothingIsReturned()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                var none = CancellationToken.None;
                using (new FakeCliMode(FakeAgentCli.EmptyResponseMode))
                {
                    try
                    {
                        foreach (var provider in new[] { AgentCliProvider.Codex, AgentCliProvider.Claude })
                        {
                            cli.ProviderProvider = () => provider;
                            AssertEqual(provider + " returned no explanation.",
                                cli.ExplainAsync("DIAG-EMPTY", work, null, none).GetAwaiter().GetResult(),
                                "An empty explanation did not name " + provider + ".");
                            AssertEqual(provider + " completed the crash fix without a summary.",
                                cli.FixCrashAsync("CRASH-EMPTY", "ANALYSIS", work, null, none).GetAwaiter().GetResult(),
                                "An empty crash fix did not name " + provider + ".");
                            AssertEqual(provider + " returned no review findings.",
                                cli.ReviewAsync(true, null, null, "en", work, null, none).GetAwaiter().GetResult(),
                                "An empty current-changes review did not name " + provider + ".");
                            AssertEqual(provider + " returned no response.",
                                cli.ChatAsync("CHAT-EMPTY", null, Array.Empty<string>(), work, null, none)
                                    .GetAwaiter().GetResult().Response,
                                "An empty chat answer did not name " + provider + ".");
                        }

                        readCalls();
                        CppPilotLocalizer.Configure(1036);
                        cli.ProviderProvider = () => AgentCliProvider.Claude;
                        AssertEqual("Claude n’a renvoyé aucune explication.",
                            cli.ExplainAsync("DIAG-EMPTY", work, null, none).GetAwaiter().GetResult(),
                            "An empty explanation was not translated.");
                        AssertEqual("Codex n’a renvoyé aucune réponse.",
                            cli.ChatAsync("CHAT-EMPTY", "codex-thread", Array.Empty<string>(), work, null, none,
                                    providerOverride: AgentCliProvider.Codex)
                                .GetAwaiter().GetResult().Response,
                            "An empty Codex chat answer did not name the conversation's provider.");
                    }
                    finally
                    {
                        CppPilotLocalizer.Configure(1033);
                    }
                }
            });
        }

        private static string DescribeStatus(AgentCliTelemetryStatus status)
        {
            return status.Provider + "/" + status.Installation + "/" + status.Authentication + "/"
                + status.Compatibility + "/" + status.SandboxHelper;
        }

        private static string FakeCliDirectory()
        {
            return Path.GetDirectoryName(Environment.GetEnvironmentVariable("CPPPILOT_CODEX_PATH"))!;
        }

        // Selects a fake CLI behavior for the processes started while it is in scope.
        private sealed class FakeCliMode : IDisposable
        {
            public FakeCliMode(string mode)
            {
                Environment.SetEnvironmentVariable(FakeAgentCli.ModeVariable, mode, EnvironmentVariableTarget.Process);
                CodexCli.ClearInstallationCache();
            }

            public void Dispose()
            {
                Environment.SetEnvironmentVariable(FakeAgentCli.ModeVariable, null, EnvironmentVariableTarget.Process);
                CodexCli.ClearInstallationCache();
            }
        }

        private static void AssertCodexAccess(AgentAccess access, string arguments, string label)
        {
            switch (access)
            {
                case AgentAccess.ReadOnly:
                    Assert(arguments.StartsWith("app-server thread/start sandbox=read-only ", StringComparison.Ordinal)
                            && arguments.Contains(" ephemeral=true "),
                        label + " is no longer a read-only ephemeral Codex thread: " + arguments);
                    break;
                case AgentAccess.Write:
                    Assert(arguments.StartsWith("app-server thread/start sandbox=workspace-write ", StringComparison.Ordinal)
                            && arguments.Contains(" ephemeral=true "),
                        label + " is no longer an ephemeral workspace-write Codex thread: " + arguments);
                    break;
                default:
                    Assert((arguments.StartsWith("app-server thread/start sandbox=workspace-write ", StringComparison.Ordinal)
                                && arguments.Contains(" ephemeral=false "))
                            || (arguments.StartsWith("app-server thread/resume sandbox=workspace-write ", StringComparison.Ordinal)
                                && arguments.Contains(" threadId=session-1 ")),
                        label + " lost its persistent writable Codex chat thread: " + arguments);
                    break;
            }

            Assert(arguments.Contains(" approvalPolicy=on-request approvalsReviewer=user "),
                label + " no longer routes Codex approvals to Visual Studio: " + arguments);
        }

        private static void AssertClaudeAccess(AgentAccess access, string arguments, string label)
        {
            Assert(arguments.Contains("--input-format stream-json")
                    && arguments.Contains("--permission-prompt-tool stdio")
                    && arguments.Contains("--permission-mode manual"),
                label + " no longer routes Claude approvals to Visual Studio: " + arguments);
            switch (access)
            {
                case AgentAccess.ReadOnly:
                    Assert(arguments.Contains("--disallowedTools Edit Write NotebookEdit")
                            && arguments.Contains("--no-session-persistence"),
                        label + " is no longer read-only and ephemeral for Claude: " + arguments);
                    break;
                case AgentAccess.Write:
                    Assert(!arguments.Contains("--disallowedTools")
                            && arguments.Contains("--no-session-persistence"),
                        label + " lost its ephemeral editable Claude profile: " + arguments);
                    break;
                default:
                    Assert(!arguments.Contains("--disallowedTools")
                            && !arguments.Contains("--no-session-persistence"),
                        label + " lost its persistent Claude chat profile: " + arguments);
                    break;
            }
        }

        // Runs the facade against codex.cmd and claude.cmd wrappers around FakeAgentCli, which
        // answers the capability checks, records each request, and returns fixed output.
        private static void UsingFakeAgentClis(
            Action<AgentCli, string, string, Func<IReadOnlyList<AgentCall>>> body)
        {
            var root = CreateTestDirectory();
            var work = Path.Combine(root, "work space");
            var tools = Path.Combine(root, "fake cli");
            Directory.CreateDirectory(work);
            Directory.CreateDirectory(Path.Combine(work, "images"));
            Directory.CreateDirectory(tools);
            var imagePath = Path.Combine(work, "images", "screen shot.png");
            File.WriteAllBytes(imagePath, new byte[] { 0x89, 0x50, 0x4E, 0x47 });
            var log = Path.Combine(tools, "calls.log");
            var codex = Path.Combine(tools, "codex.cmd");
            var claude = Path.Combine(tools, "claude.cmd");
            File.WriteAllBytes(Path.Combine(tools, "codex-windows-sandbox-setup.exe"), new byte[] { 0 });
            File.WriteAllText(codex, CreateFakeCliScript("codex"));
            File.WriteAllText(claude, CreateFakeCliScript("claude"));

            const string codexVariable = "CPPPILOT_CODEX_PATH";
            var previousCodex = Environment.GetEnvironmentVariable(codexVariable, EnvironmentVariableTarget.Process);
            var previousClaude = Environment.GetEnvironmentVariable(
                ClaudeCli.ExecutableEnvironmentVariable, EnvironmentVariableTarget.Process);
            try
            {
                Environment.SetEnvironmentVariable(codexVariable, codex, EnvironmentVariableTarget.Process);
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable, claude, EnvironmentVariableTarget.Process);
                CodexCli.ClearInstallationCache();
                ClaudeCli.ClearCache();

                IReadOnlyList<AgentCall> ReadCalls()
                {
                    if (!File.Exists(log))
                    {
                        return Array.Empty<AgentCall>();
                    }

                    var text = File.ReadAllText(log, Encoding.UTF8).Replace("\r\n", "\n");
                    File.Delete(log);
                    return text
                        .Split(new[] { "===CALL " }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(entry =>
                        {
                            var end = entry.LastIndexOf("\n===END", StringComparison.Ordinal);
                            var header = entry.Substring(0, entry.IndexOf('\n'));
                            var prompt = entry.Substring(header.Length + 1, end - header.Length - 1);
                            var separator = header.IndexOf(' ');
                            return new AgentCall(
                                header.Substring(0, separator),
                                NormalizeAgentText(header.Substring(separator + 1).Trim(), work, tools),
                                NormalizeAgentText(prompt.TrimEnd('\n'), work, tools));
                        })
                        .ToArray();
                }

                var permissionRequests = 0;
                var cli = new AgentCli
                {
                    // Visual Studio always attaches a handler, which selects the interactive
                    // protocols (Codex app-server, Claude stream-json) exercised here.
                    PermissionRequestedHandler = (request, _) =>
                    {
                        permissionRequests++;
                        return Task.FromResult(AgentPermissionDecision.Deny);
                    }
                };
                body(cli, work, imagePath, ReadCalls);
                AssertEqual("0", permissionRequests.ToString(),
                    "The fake AI CLIs unexpectedly requested a permission.");
            }
            finally
            {
                Environment.SetEnvironmentVariable(codexVariable, previousCodex, EnvironmentVariableTarget.Process);
                Environment.SetEnvironmentVariable(
                    ClaudeCli.ExecutableEnvironmentVariable, previousClaude, EnvironmentVariableTarget.Process);
                CodexCli.ClearInstallationCache();
                ClaudeCli.ClearCache();
                DeleteTestDirectoryWithRetry(root);
            }
        }

        private static string CreateFakeCliScript(string name)
        {
            var executable = typeof(Program).Assembly.Location;
            return "@echo off\r\n"
                + "set \"" + FakeAgentCli.LogVariable + "=%~dp0calls.log\"\r\n"
                + "\"" + executable + "\" --fake-cli " + name + " %*\r\n";
        }

        private static string NormalizeAgentText(string text, string work, string tools)
        {
            return text
                .Replace(tools, "<CLI>")
                .Replace(work, "<WORK>")
                .Replace(work.Replace("\\", "\\\\"), "<WORK>");
        }
    }
}
