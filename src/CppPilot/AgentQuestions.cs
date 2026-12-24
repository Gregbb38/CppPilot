using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    internal sealed class AgentQuestionOption
    {
        public AgentQuestionOption(string label, string description)
        {
            Label = label;
            Description = description;
        }

        public string Label { get; }
        public string Description { get; }
    }

    internal sealed class AgentQuestion
    {
        public AgentQuestion(
            string id,
            string header,
            string text,
            IReadOnlyList<AgentQuestionOption> options,
            bool multiSelect,
            bool allowOther)
        {
            Id = id;
            Header = header;
            Text = text;
            Options = options;
            MultiSelect = multiSelect;
            AllowOther = allowOther || options.Count == 0;
        }

        public string Id { get; }
        public string Header { get; }
        public string Text { get; }
        public IReadOnlyList<AgentQuestionOption> Options { get; }
        public bool MultiSelect { get; }

        // A free answer, typed instead of or besides the options.
        public bool AllowOther { get; }
    }

    internal sealed class AgentQuestionRequest
    {
        public AgentQuestionRequest(string provider, IReadOnlyList<AgentQuestion> questions)
        {
            Provider = provider;
            Questions = questions;
        }

        public string Provider { get; }
        public IReadOnlyList<AgentQuestion> Questions { get; }
    }

    // Questions the AI asks while it works: Claude's AskUserQuestion tool and Codex's
    // request_user_input (or, since Codex 0.180, request_user_input_async). Answers are keyed by
    // question id; null means the user skipped them.
    internal static class AgentQuestions
    {
        internal const string ClaudeToolName = "AskUserQuestion";
        internal const string CodexMethod = "item/tool/requestUserInput";

        // Sent to the AI when nobody can answer: outside the chat, or when the user skips.
        internal const string SkippedMessage =
            "The user did not answer these questions in CppPilot. Continue with your best judgment "
            + "and state the assumptions you made.";

        internal const string UnavailableMessage =
            "CppPilot cannot ask the user questions during this action. Continue with your best "
            + "judgment and state the assumptions you made.";

        // Claude identifies each question by its text.
        internal static AgentQuestionRequest FromClaude(JObject input)
        {
            var questions = (input["questions"] as JArray ?? new JArray())
                .OfType<JObject>()
                .Select(question =>
                {
                    var text = question.Value<string>("question") ?? string.Empty;
                    return new AgentQuestion(
                        text,
                        question.Value<string>("header") ?? string.Empty,
                        text,
                        ReadOptions(question["options"]),
                        question.Value<bool?>("multiSelect") ?? false,
                        allowOther: true);
                })
                .Where(question => question.Text.Length > 0)
                .ToArray();
            return new AgentQuestionRequest("Claude", questions);
        }

        internal static JObject CreateClaudeInput(
            JObject input,
            IReadOnlyDictionary<string, IReadOnlyList<string>> answers)
        {
            var updated = (JObject)input.DeepClone();
            var values = new JObject();
            foreach (var answer in answers)
            {
                values[answer.Key] = string.Join(", ", answer.Value);
            }
            updated["answers"] = values;
            return updated;
        }

        internal static AgentQuestionRequest FromCodex(JObject parameters)
        {
            var questions = (parameters["questions"] as JArray ?? new JArray())
                .OfType<JObject>()
                .Select(question => new AgentQuestion(
                    question.Value<string>("id") ?? string.Empty,
                    question.Value<string>("header") ?? string.Empty,
                    question.Value<string>("question") ?? string.Empty,
                    ReadOptions(question["options"]),
                    multiSelect: false,
                    question.Value<bool?>("isOther") ?? false))
                .Where(question => question.Id.Length > 0)
                .ToArray();
            return new AgentQuestionRequest("Codex", questions);
        }

        // Since Codex 0.180 the questions come in an agent message that does not wait: Codex
        // expects the answers as a new user message in the same turn.
        internal static AgentQuestionRequest? FromCodexAsync(JObject notification)
        {
            if (!string.Equals(notification.Value<string>("method"), "item/completed", StringComparison.Ordinal))
            {
                return null;
            }
            var item = notification["params"]?["item"];
            if (!string.Equals(item?.Value<string>("type"), "agentMessage", StringComparison.Ordinal)
                || !string.Equals(item?.Value<string>("delivery"), "async", StringComparison.Ordinal))
            {
                return null;
            }
            var questions = (item?["questions"] as JArray ?? new JArray())
                .OfType<JObject>()
                .Where(question => (question.Value<string>("title") ?? string.Empty).Trim().Length > 0)
                .Select((question, index) => new AgentQuestion(
                    (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    string.Empty,
                    question.Value<string>("title")!.Trim(),
                    (question["options"] as JArray ?? new JArray())
                        .Where(option => option.Type == JTokenType.String)
                        .Select(option => option.Value<string>()!.Trim())
                        .Where(label => label.Length > 0)
                        .Select(label => new AgentQuestionOption(label, string.Empty))
                        .ToArray(),
                    multiSelect: false,
                    // Codex always takes a free answer besides its options.
                    allowOther: true))
                .ToArray();
            return questions.Length == 0 ? null : new AgentQuestionRequest("Codex", questions);
        }

        internal static string CreateCodexAsyncAnswer(
            AgentQuestionRequest request,
            IReadOnlyDictionary<string, IReadOnlyList<string>>? answers)
        {
            if (answers == null)
            {
                return SkippedMessage;
            }
            var lines = request.Questions.Select(question =>
                "- " + question.Text + " " + (answers.TryGetValue(question.Id, out var answer) && answer.Count > 0
                    ? string.Join(", ", answer)
                    : "(no answer)"));
            return "My answers to your questions:\n" + string.Join("\n", lines);
        }

        internal static JObject CreateCodexResult(IReadOnlyDictionary<string, IReadOnlyList<string>>? answers)
        {
            var values = new JObject();
            foreach (var answer in answers ?? new Dictionary<string, IReadOnlyList<string>>())
            {
                values[answer.Key] = new JObject { ["answers"] = new JArray(answer.Value) };
            }
            return new JObject { ["answers"] = values };
        }

        private static IReadOnlyList<AgentQuestionOption> ReadOptions(JToken? options)
        {
            return (options as JArray ?? new JArray())
                .OfType<JObject>()
                .Select(option => new AgentQuestionOption(
                    option.Value<string>("label") ?? string.Empty,
                    option.Value<string>("description") ?? string.Empty))
                .Where(option => option.Label.Length > 0)
                .ToArray();
        }
    }
}
