using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        // Claude's AskUserQuestion was handled as a permission, and Claude never got an answer.
        private static void ClaudeQuestionsAreAnsweredThroughTheirInput()
        {
            var input = JObject.Parse(
                "{\"questions\":[{\"question\":\"Which standard?\",\"header\":\"Standard\","
                    + "\"multiSelect\":false,\"options\":[{\"label\":\"C++17\",\"description\":\"Current\"},"
                    + "{\"label\":\"C++20\",\"description\":\"Modules\"}]},"
                    + "{\"question\":\"Which targets?\",\"header\":\"Targets\",\"multiSelect\":true,"
                    + "\"options\":[{\"label\":\"x64\",\"description\":\"\"},{\"label\":\"ARM64\",\"description\":\"\"}]}]}");
            var request = AgentQuestions.FromClaude(input);
            AssertEqual("Claude", request.Provider, "Claude questions did not name their provider.");
            Assert(request.Questions.Count == 2
                    && request.Questions[0].Id == "Which standard?"
                    && request.Questions[0].Options.Select(option => option.Label).SequenceEqual(new[] { "C++17", "C++20" })
                    && request.Questions[0].Options[1].Description == "Modules"
                    && !request.Questions[0].MultiSelect
                    && request.Questions[1].MultiSelect
                    && request.Questions.All(question => question.AllowOther),
                "Claude questions were not read with their options.");

            var answered = AgentQuestions.CreateClaudeInput(input, new Dictionary<string, IReadOnlyList<string>>
            {
                ["Which standard?"] = new[] { "C++20" },
                ["Which targets?"] = new[] { "x64", "ARM64" }
            });
            var allow = ClaudeCli.CreateQuestionResponse("req-1", answered, AgentQuestions.SkippedMessage)["response"]!;
            AssertEqual("req-1", allow.Value<string>("request_id"), "The answer did not reply to Claude's request.");
            AssertEqual("allow", allow["response"]!.Value<string>("behavior"), "Answered questions were not allowed.");
            var answers = allow["response"]!["updatedInput"]!["answers"]!;
            Assert(answers.Value<string>("Which standard?") == "C++20"
                    && answers.Value<string>("Which targets?") == "x64, ARM64"
                    && allow["response"]!["updatedInput"]!["questions"] is JArray,
                "Claude did not receive the answers keyed by question with its questions.");

            var skipped = ClaudeCli.CreateQuestionResponse("req-2", null, AgentQuestions.SkippedMessage)["response"]!["response"]!;
            Assert(skipped.Value<string>("behavior") == "deny"
                    && skipped.Value<string>("message") == AgentQuestions.SkippedMessage,
                "Skipped questions did not tell Claude to continue on its own.");
        }

        // Codex's request_user_input was an unsupported server request that failed the turn.
        [SuppressMessage("Usage", "VSTHRD002", Justification = "The synchronous console regression runner has no UI synchronization context.")]
        private static void CodexQuestionsAreAnsweredInsteadOfFailingTheTurn()
        {
            var request = JObject.Parse(
                "{\"id\":12,\"method\":\"item/tool/requestUserInput\",\"params\":{\"threadId\":\"t\","
                    + "\"turnId\":\"u\",\"itemId\":\"i\",\"isBlocking\":true,\"questions\":["
                    + "{\"id\":\"standard\",\"header\":\"Standard\",\"question\":\"Which standard?\","
                    + "\"isOther\":true,\"options\":[{\"label\":\"C++20\",\"description\":\"Modules\"}]},"
                    + "{\"id\":\"name\",\"header\":\"Name\",\"question\":\"Which name?\",\"options\":null}]}}");
            Task<AgentPermissionDecision> NoPermissionAsync(AgentPermissionRequest permission, CancellationToken token) =>
                throw new InvalidOperationException("A question was handled as a permission.");
            AgentQuestionRequest? asked = null;

            var response = CodexAppServerClient.CreateServerResponseAsync(
                    request,
                    NoPermissionAsync,
                    new HashSet<string>(),
                    @"C:\work\repo",
                    CancellationToken.None,
                    questionRequested: (questions, token) =>
                    {
                        asked = questions;
                        return Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>?>(
                            new Dictionary<string, IReadOnlyList<string>>
                            {
                                ["standard"] = new[] { "C++20" },
                                ["name"] = new[] { "widget" }
                            });
                    })
                .GetAwaiter().GetResult();
            Assert(asked != null
                    && asked.Provider == "Codex"
                    && asked.Questions.Count == 2
                    && asked.Questions[0].AllowOther
                    && asked.Questions[1].AllowOther
                    && asked.Questions[1].Options.Count == 0,
                "Codex questions were not read with their free answers.");
            AssertEqual(12, response.Value<int>("id"), "The answer did not reply to Codex's request.");
            Assert(response["result"]!["answers"]!["standard"]!["answers"]!.ToObject<string[]>()!.SequenceEqual(new[] { "C++20" })
                    && response["result"]!["answers"]!["name"]!["answers"]!.ToObject<string[]>()!.SequenceEqual(new[] { "widget" }),
                "Codex did not receive the answers keyed by question id.");

            var outsideChat = CodexAppServerClient.CreateServerResponseAsync(
                    request, NoPermissionAsync, new HashSet<string>(), @"C:\work\repo", CancellationToken.None)
                .GetAwaiter().GetResult();
            Assert(outsideChat["result"]!["answers"] is JObject unanswered && !unanswered.HasValues,
                "Outside the chat, Codex questions did not get an empty answer.");
        }

        // Since Codex 0.180 the questions come in an agent message that does not wait for them,
        // so the panel never showed and the turn ran until it was cancelled.
        [SuppressMessage("Usage", "VSTHRD002", Justification = "The synchronous console regression runner has no UI synchronization context.")]
        private static void CodexAsyncQuestionsAreAnsweredInTheTurn()
        {
            var notification = JObject.Parse(
                "{\"method\":\"item/completed\",\"params\":{\"threadId\":\"t\",\"turnId\":\"u\",\"item\":{"
                    + "\"type\":\"agentMessage\",\"id\":\"call_1\",\"text\":\"Which C++ standard do you prefer?\","
                    + "\"phase\":\"final_answer\",\"delivery\":\"async\",\"questions\":["
                    + "{\"title\":\"Which C++ standard do you prefer?\",\"options\":[\"C++17\",\"C++20\"]},"
                    + "{\"title\":\"Which name?\",\"options\":null},{\"title\":\" \"}]}}}");
            var request = AgentQuestions.FromCodexAsync(notification);
            Assert(request != null
                    && request.Provider == "Codex"
                    && request.Questions.Count == 2
                    && request.Questions[0].Id == "1"
                    && request.Questions[0].Text == "Which C++ standard do you prefer?"
                    && request.Questions[0].Options.Select(option => option.Label).SequenceEqual(new[] { "C++17", "C++20" })
                    && request.Questions[0].AllowOther
                    && request.Questions[1].Options.Count == 0,
                "The questions of a Codex async message were not read.");

            var ordinary = (JObject)notification.DeepClone();
            ordinary["params"]!["item"]!["delivery"] = null;
            Assert(AgentQuestions.FromCodexAsync(ordinary) == null,
                "An ordinary Codex message was read as questions.");

            AssertEqual(
                "My answers to your questions:\n- Which C++ standard do you prefer? C++20\n- Which name? (no answer)",
                AgentQuestions.CreateCodexAsyncAnswer(request!, new Dictionary<string, IReadOnlyList<string>>
                {
                    ["1"] = new[] { "C++20" }
                }),
                "The answers were not written for Codex.");
            AssertEqual(AgentQuestions.SkippedMessage, AgentQuestions.CreateCodexAsyncAnswer(request!, null),
                "Skipped questions did not tell Codex to continue on its own.");

            var sent = new List<string>();
            Task<bool> SendAsync(string text, CancellationToken token)
            {
                sent.Add(text);
                return Task.FromResult(true);
            }
            CodexAppServerClient.AnswerAsyncQuestionsAsync(
                    request!,
                    (questions, token) => Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>?>(
                        new Dictionary<string, IReadOnlyList<string>> { ["1"] = new[] { "C++17" } }),
                    SendAsync,
                    CancellationToken.None)
                .GetAwaiter().GetResult();
            Assert(sent.Count == 1 && sent[0].Contains("C++17"), "The answers did not go back into the Codex turn.");

            // When the turn ends while the questions are shown, they are withdrawn and nothing is sent.
            using (var turnEnded = new CancellationTokenSource())
            {
                var shown = new TaskCompletionSource<IReadOnlyDictionary<string, IReadOnlyList<string>>?>();
                var answering = CodexAppServerClient.AnswerAsyncQuestionsAsync(
                    request!,
                    (questions, token) =>
                    {
                        token.Register(() => shown.TrySetCanceled());
                        return shown.Task;
                    },
                    SendAsync,
                    turnEnded.Token);
                turnEnded.Cancel();
                answering.GetAwaiter().GetResult();
            }
            AssertEqual(1, sent.Count, "Answers were sent after the Codex turn ended.");
        }
    }
}
