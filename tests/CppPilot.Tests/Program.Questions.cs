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
    }
}
