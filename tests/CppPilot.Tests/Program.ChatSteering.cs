using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        // A message written while the AI works joins the running turn, or waits for the next one.
        [SuppressMessage("Usage", "VSTHRD002", Justification = "The synchronous console regression runner has no UI synchronization context.")]
        private static void ChatMessagesJoinTheRunningTurn()
        {
            var steering = new AgentChatSteering();
            Assert(!steering.TrySendAsync("later", CancellationToken.None).GetAwaiter().GetResult(),
                "A message was taken while no turn was running.");
            string? received = null;
            Func<string, CancellationToken, Task<bool>> turn = (text, token) =>
            {
                received = text;
                return Task.FromResult(true);
            };
            steering.Attach(turn);
            Assert(steering.TrySendAsync("also check the tests", CancellationToken.None).GetAwaiter().GetResult()
                    && received == "also check the tests",
                "The running turn did not take the message.");
            steering.Detach(turn);
            Assert(!steering.TrySendAsync("too late", CancellationToken.None).GetAwaiter().GetResult(),
                "A message was taken after the turn ended.");

            var steer = CodexAppServerClient.CreateSteerRequest(1_000_001, "thread-1", "turn-1", "also check the tests");
            Assert(steer.Value<string>("method") == "turn/steer"
                    && steer["params"]!.Value<string>("threadId") == "thread-1"
                    && steer["params"]!.Value<string>("expectedTurnId") == "turn-1"
                    && steer["params"]!["input"]![0]!.Value<string>("type") == "text"
                    && steer["params"]!["input"]![0]!.Value<string>("text") == "also check the tests",
                "Codex did not receive the message in its running turn.");

            Assert(ClaudeCli.CreateArguments(true, null, null, requestPermissions: true, replayUserMessages: true)
                    .Contains("--replay-user-messages"),
                "Claude does not report when it takes in a message.");
            Assert(ClaudeCli.IsReplayedUserMessage(
                    "{\"type\":\"user\",\"message\":{\"role\":\"user\",\"content\":\"also check the tests\"}}"),
                "A replayed message was not recognized.");
            Assert(!ClaudeCli.IsReplayedUserMessage(
                    "{\"type\":\"user\",\"message\":{\"role\":\"user\",\"content\":[{\"type\":\"tool_result\",\"content\":\"ok\"}]}}"),
                "A tool result was taken for a replayed message.");

            // A message sent too late for the first answer gets a second one.
            var output = new StringBuilder();
            string? session = null;
            ClaudeCli.ProcessEvent("{\"type\":\"result\",\"result\":\"First answer.\"}", output, null, ref session);
            ClaudeCli.ProcessEvent("{\"type\":\"result\",\"result\":\"Second answer.\"}", output, null, ref session);
            AssertEqual("First answer.\n\nSecond answer.", output.ToString(),
                "The answers of one request were not kept apart.");
        }
    }
}
