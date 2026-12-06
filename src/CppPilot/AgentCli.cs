using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot
{
    // Entry point for every AI operation: builds the request, then runs it through Codex or
    // Claude Code according to the selected provider, handling a missing CLI, compatibility,
    // and sign-in.
    internal sealed class AgentCli
    {
        public Func<bool, string, CancellationToken, Task<string?>>? MissingExecutableHandler
        {
            get;
            set;
        }

        // Returned by MissingClaudeExecutableHandler when the user chose CppPilot Cloud instead
        // of installing Claude Code: the action then runs through CppPilot Cloud.
        internal const string UseCloudInstead = "cpppilot:cloud";

        // Receives the reason Claude CLI is missing and whether CppPilot Cloud can replace it, and
        // returns the claude.exe to use, UseCloudInstead, or null to stop.
        public Func<string, bool, CancellationToken, Task<string?>>? MissingClaudeExecutableHandler
        {
            get;
            set;
        }

        public Func<string, CancellationToken, Task<bool>>? AuthenticationRequiredHandler
        {
            get;
            set;
        }

        public Func<string?>? ModelOverrideProvider { get; set; }

        public Func<string?>? ProviderProvider { get; set; }
        public Func<string?>? McpConfigurationPathProvider { get; set; }
        public Func<CppPilotCloudSettings?>? CloudSettingsProvider { get; set; }

        // Called when the user's own Codex or Claude plan reached its usage limit, with the
        // provider name. True when CppPilot Cloud is ready to run the same request instead.
        public Func<string, CancellationToken, Task<bool>>? UsageLimitReachedHandler { get; set; }

        // Whether the CppPilot Cloud plan of these settings includes the AI chat.
        public Func<CppPilotCloudSettings, CancellationToken, Task<bool>>? CloudChatAllowedProvider { get; set; }

        // The used-up allowance of the CppPilot Cloud plan, or null: checked before Codex starts,
        // because Codex retries a refused request for about forty seconds before failing.
        public Func<CppPilotCloudSettings, CancellationToken, Task<CppPilotCloudQuota?>>? CloudQuotaProvider { get; set; }

        // Called once when Codex refuses its model, with the message CppPilot reports; it may offer
        // to choose another model.
        public Func<string, CancellationToken, Task>? ModelUnavailableHandler { get; set; }

        // Called when Codex starts an action with CppPilot Cloud, with the action's name; the
        // service counts the actions of its users.
        public Action<CppPilotCloudSettings, string>? CloudActionStarted { get; set; }

        // The actions CppPilot Cloud counts, by the AgentCli method that runs them.
        private static readonly Dictionary<string, string> CloudActionNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [nameof(ExplainAsync)] = "explain-errors",
            [nameof(FixAsync)] = "fix-build",
            [nameof(FixVisualStudioDiagnosticAsync)] = "fix-diagnostic",
            [nameof(ExplainWarningsAsync)] = "explain-warnings",
            [nameof(FixWarningsAsync)] = "fix-warnings",
            [nameof(AnalyzeCrashAsync)] = "analyze-crash",
            [nameof(FixCrashAsync)] = "fix-crash",
            [nameof(ReviewAsync)] = "review-changes",
            [nameof(ReviewEntireFileAsync)] = "review-file",
            [nameof(ReviewFileChangesAsync)] = "review-file-changes",
            [nameof(ReviewAgentChangesAsync)] = "review-ai-changes",
            [nameof(FixReviewAsync)] = "fix-review",
            [nameof(AnalyzeProjectConfigurationAsync)] = "analyze-project",
            [nameof(GenerateCommitMessageAsync)] = "commit-message",
            [nameof(ChatAsync)] = "chat"
        };

        // Called once when CppPilot Cloud refuses a request because an allowance is used up,
        // before the refusal is reported; it may offer the upgrade.
        public Func<CppPilotCloudQuota, CancellationToken, Task>? CloudQuotaExceededHandler { get; set; }

        public Func<AgentPermissionRequest, CancellationToken, Task<AgentPermissionDecision>>?
            PermissionRequestedHandler { get; set; }

        // Answers the questions Codex or Claude ask during a chat turn; other actions cannot ask.
        internal Func<AgentQuestionRequest, CancellationToken, Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?>>? QuestionRequestedHandler { get; set; }

        // Takes the messages the user sends in the chat while a chat turn runs.
        internal AgentChatSteering ChatSteering { get; } = new AgentChatSteering();

        public async Task<string> ExplainAsync(
            string diagnostics,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateExplainPrompt(diagnostics),
                "read-only",
                CppPilotLocalizer.Text("{0} returned no explanation."),
                workingDirectory,
                progress,
                cancellationToken);
        }

        public async Task<string> FixAsync(
            string diagnostics,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateFixPrompt(diagnostics),
                "workspace-write",
                CppPilotLocalizer.Text("{0} returned no fix summary."),
                workingDirectory,
                progress,
                cancellationToken);
        }

        public async Task<string> FixVisualStudioDiagnosticAsync(
            string diagnosticContext,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateFixVisualStudioDiagnosticPrompt(diagnosticContext),
                "workspace-write",
                CppPilotLocalizer.Text("{0} returned no diagnostic fix summary."),
                workingDirectory,
                progress,
                cancellationToken);
        }

        public async Task<string> ExplainWarningsAsync(
            string warnings,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateExplainWarningsPrompt(warnings),
                "read-only",
                CppPilotLocalizer.Text("{0} returned no warning analysis."),
                workingDirectory,
                progress,
                cancellationToken);
        }

        public async Task<string> AnalyzeCrashAsync(
            string crashContext,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateCrashAnalysisPrompt(crashContext),
                "read-only",
                CppPilotLocalizer.Text("{0} returned no crash analysis."),
                workingDirectory,
                progress,
                cancellationToken);
        }

        public async Task<string> FixCrashAsync(
            string crashContext,
            string crashAnalysis,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateCrashFixPrompt(crashContext, crashAnalysis),
                "workspace-write",
                CppPilotLocalizer.Text("{0} completed the crash fix without a summary."),
                workingDirectory,
                progress,
                cancellationToken);
        }

        public async Task<string> FixWarningsAsync(
            IReadOnlyList<BuildDiagnostic> warnings,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateFixWarningsPrompt(warnings),
                "workspace-write",
                CppPilotLocalizer.Text("{0} returned no warning fix summary."),
                workingDirectory,
                progress,
                cancellationToken);
        }

        public async Task<string> FixReviewAsync(
            string findings,
            string? reviewedPatch,
            string reviewScope,
            string responseLanguage,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateFixReviewPrompt(
                    findings,
                    reviewedPatch,
                    reviewScope,
                    responseLanguage),
                "workspace-write",
                CppPilotLocalizer.Text("{0} returned no review fix summary."),
                workingDirectory,
                progress,
                cancellationToken);
        }

        public async Task<string> ReviewEntireFileAsync(
            string relativePath,
            string responseLanguage,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateEntireFileReviewPrompt(relativePath, responseLanguage),
                "read-only",
                CppPilotLocalizer.Text("{0} returned no review findings."),
                workingDirectory,
                progress,
                cancellationToken,
                requireCommandSandboxHelper: true);
        }

        public async Task<string> AnalyzeProjectConfigurationAsync(
            string scope,
            bool performance,
            string candidateFindings,
            string settings,
            string responseLanguage,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateProjectAnalysisPrompt(scope, performance, candidateFindings, settings, responseLanguage),
                "read-only",
                CppPilotLocalizer.Text("{0} returned no review findings."),
                workingDirectory,
                progress,
                cancellationToken,
                requireCommandSandboxHelper: true);
        }

        public async Task<string> ReviewFileChangesAsync(
            string relativePath,
            string patch,
            string responseLanguage,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateFileChangesReviewPrompt(relativePath, patch, responseLanguage),
                "read-only",
                CppPilotLocalizer.Text("{0} returned no review findings."),
                workingDirectory,
                progress,
                cancellationToken,
                requireCommandSandboxHelper: true);
        }

        public async Task<string> ReviewAgentChangesAsync(
            string patch,
            string responseLanguage,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            return await ExecuteAsync(
                AgentPrompts.CreateAgentChangesReviewPrompt(patch, responseLanguage),
                "read-only",
                CppPilotLocalizer.Text("{0} returned no review findings."),
                workingDirectory,
                progress,
                cancellationToken,
                requireCommandSandboxHelper: true);
        }

        public async Task<ChatTurnResult> ChatAsync(
            string prompt,
            string? sessionId,
            IReadOnlyList<string> imagePaths,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken,
            string? providerOverride = null,
            string? modelOverride = null)
        {
            string? startedSessionId = sessionId;
            var selectedModel = modelOverride ?? ModelOverrideProvider?.Invoke();
            if (UsesClaude(providerOverride))
            {
                var attachmentPrompt = imagePaths.Count == 0
                    ? prompt
                    : prompt + Environment.NewLine + Environment.NewLine
                        + "Image attachments available in the workspace: "
                        + string.Join(", ", imagePaths.Select(CodexCli.QuoteArgument))
                        + ". Inspect them with the Read tool.";
                ChatTurnResult turn;
                var attachmentDirectories = imagePaths
                    .Select(Path.GetDirectoryName)
                    .Where(path => !string.IsNullOrWhiteSpace(path))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Cast<string>()
                    .ToArray();
                try
                {
                    turn = await ClaudeCli.ExecuteAsync(
                        attachmentPrompt,
                        allowEdits: true,
                        CppPilotLocalizer.Format("{0} returned no response.", AgentCliProvider.Claude),
                        workingDirectory,
                        selectedModel,
                        sessionId,
                        progress,
                        cancellationToken,
                        persistSession: true,
                        additionalDirectories: attachmentDirectories,
                        allowCommands: true,
                        permissionRequested: PermissionRequestedHandler,
                        mcpConfigurationPath: McpConfigurationPathProvider?.Invoke(),
                        questionRequested: QuestionRequestedHandler,
                        steering: ChatSteering);
                }
                catch (FileNotFoundException exception)
                {
                    // CppPilot Cloud runs Codex, which cannot continue a Claude chat.
                    var selected = MissingClaudeExecutableHandler == null
                        ? null
                        : await MissingClaudeExecutableHandler(
                            exception.Message,
                            false,
                            cancellationToken);
                    if (string.IsNullOrWhiteSpace(selected) || selected == UseCloudInstead)
                    {
                        throw;
                    }
                    Environment.SetEnvironmentVariable(
                        ClaudeCli.ExecutableEnvironmentVariable,
                        selected,
                        EnvironmentVariableTarget.Process);
                    ClaudeCli.ClearCache();
                    turn = await ClaudeCli.ExecuteAsync(
                        attachmentPrompt,
                        allowEdits: true,
                        CppPilotLocalizer.Format("{0} returned no response.", AgentCliProvider.Claude),
                        workingDirectory,
                        selectedModel,
                        sessionId,
                        progress,
                        cancellationToken,
                        persistSession: true,
                        additionalDirectories: attachmentDirectories,
                        allowCommands: true,
                        permissionRequested: PermissionRequestedHandler,
                        mcpConfigurationPath: McpConfigurationPathProvider?.Invoke(),
                        questionRequested: QuestionRequestedHandler,
                        steering: ChatSteering);
                }
                if (string.IsNullOrWhiteSpace(turn.SessionId))
                {
                    throw new InvalidOperationException("Claude did not return a session identifier for the chat.");
                }
                return turn;
            }
            // CppPilot Cloud plans may exclude the chat: nothing is sent then.
            await EnsureCloudChatAllowedAsync(
                UsesClaude(providerOverride) ? null : CloudSettingsProvider?.Invoke(), cancellationToken);
            var response = await ExecuteAsync(
                prompt,
                "workspace-write",
                CppPilotLocalizer.Text("{0} returned no response."),
                workingDirectory,
                progress,
                cancellationToken,
                requireCommandSandboxHelper: true,
                threadStarted: id => startedSessionId = id,
                appServerSessionId: sessionId,
                appServerImagePaths: imagePaths,
                persistAppServerSession: true,
                explicitModelOverride: selectedModel,
                explicitProviderOverride: providerOverride);
            if (startedSessionId == null || startedSessionId.Trim().Length == 0)
            {
                throw new InvalidOperationException(
                    "Codex did not return a session identifier for the chat.");
            }

            return new ChatTurnResult(response, startedSessionId);
        }

        public async Task<string> ReviewAsync(
            bool uncommitted,
            string? baseBranch,
            string? branchDiff,
            string responseLanguage,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            if (!uncommitted)
            {
                var review = await ExecuteAsync(
                    AgentPrompts.CreateBranchReviewPrompt(
                        baseBranch ?? throw new ArgumentNullException(nameof(baseBranch)),
                        branchDiff ?? throw new ArgumentNullException(nameof(branchDiff)),
                        responseLanguage),
                    "read-only",
                    CppPilotLocalizer.Text("{0} returned no review findings."),
                    workingDirectory,
                    progress,
                    cancellationToken,
                    requireCommandSandboxHelper: true);
                return review;
            }

            if (UsesClaude())
            {
                return await ExecuteAsync(
                    "Review all staged, unstaged, and untracked changes in this repository. "
                        + "Report only actionable correctness, security, or regression findings with file and line references. "
                        + AgentPrompts.CreateReviewLanguageInstruction(responseLanguage),
                    "read-only",
                    CppPilotLocalizer.Text("{0} returned no review findings."),
                    workingDirectory,
                    progress,
                    cancellationToken);
            }

            return await ExecuteAsync(
                "Review all staged, unstaged, and untracked changes in this repository. "
                    + "Report only actionable correctness, security, or regression findings "
                    + "with file and line references. "
                    + AgentPrompts.CreateReviewLanguageInstruction(responseLanguage),
                "read-only",
                CppPilotLocalizer.Text("{0} returned no review findings."),
                workingDirectory,
                progress,
                cancellationToken,
                requireCommandSandboxHelper: true);
        }

        public async Task<string> GenerateCommitMessageAsync(
            string changes,
            string responseLanguage,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(changes))
            {
                throw new ArgumentException("Git changes are required.", nameof(changes));
            }

            var response = await ExecuteAsync(
                "Write a Git commit message for the following changes. "
                    + "Use only the supplied changes; do not inspect or modify the repository. "
                    + "Return the commit message only, with no Markdown or explanation. "
                    + "Write a specific imperative subject of at most 72 characters. "
                    + "For complex changes, add a blank line and a short body. "
                    + "Write natural language in "
                    + AgentPrompts.CreateCommitMessageLanguage(responseLanguage)
                    + "; keep code identifiers unchanged.\n\n"
                    + changes,
                "read-only",
                string.Empty,
                workingDirectory,
                progress,
                cancellationToken);
            return NormalizeCommitMessage(response);
        }

        internal static string NormalizeCommitMessage(string response)
        {
            var message = (response ?? string.Empty).Trim();
            if (message.StartsWith("```", StringComparison.Ordinal))
            {
                var firstLineEnd = message.IndexOf('\n');
                var closingFence = message.LastIndexOf("```", StringComparison.Ordinal);
                if (firstLineEnd >= 0 && closingFence > firstLineEnd)
                {
                    message = message.Substring(
                        firstLineEnd + 1,
                        closingFence - firstLineEnd - 1).Trim();
                }
            }

            if (message.Length == 0 || message.Length > 2_000)
            {
                throw new InvalidOperationException(
                    "The AI CLI did not return a usable commit message.");
            }

            return message;
        }

        private async Task<string> ExecuteAsync(
            string prompt,
            string sandbox,
            string emptyOutputMessage,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken,
            bool requireCommandSandboxHelper = false,
            Action<string>? threadStarted = null,
            string? appServerSessionId = null,
            IReadOnlyList<string>? appServerImagePaths = null,
            bool persistAppServerSession = false,
            string? explicitModelOverride = null,
            string? explicitProviderOverride = null,
            [CallerMemberName] string caller = "")
        {
            var action = CloudActionNames.TryGetValue(caller, out var name) ? name : null;
            try
            {
                return await ExecuteWithUsageLimitOfferAsync(prompt, sandbox, emptyOutputMessage, workingDirectory,
                    progress, cancellationToken, requireCommandSandboxHelper, threadStarted,
                    appServerSessionId, appServerImagePaths, persistAppServerSession,
                    explicitModelOverride, explicitProviderOverride, action);
            }
            catch (Exception exception) when (
                !cancellationToken.IsCancellationRequested
                && CloudQuotaOf(exception) != null)
            {
                var quota = CloudQuotaOf(exception)!;
                if (CloudQuotaExceededHandler != null)
                {
                    await CloudQuotaExceededHandler(quota, cancellationToken);
                }
                throw exception as CppPilotCloudQuotaException ?? new CppPilotCloudQuotaException(quota, exception);
            }
            catch (Exception exception) when (
                !cancellationToken.IsCancellationRequested
                && DescribeUnavailableModel(exception) != null)
            {
                var message = DescribeUnavailableModel(exception)!;
                if (ModelUnavailableHandler != null)
                {
                    await ModelUnavailableHandler(message, cancellationToken);
                }
                throw new InvalidOperationException(message, exception);
            }
        }

        private async Task<string> ExecuteWithUsageLimitOfferAsync(
            string prompt,
            string sandbox,
            string emptyOutputMessage,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken,
            bool requireCommandSandboxHelper,
            Action<string>? threadStarted,
            string? appServerSessionId,
            IReadOnlyList<string>? appServerImagePaths,
            bool persistAppServerSession,
            string? explicitModelOverride,
            string? explicitProviderOverride,
            string? action)
        {
            try
            {
                return await ExecuteOnceAsync(prompt, sandbox, emptyOutputMessage, workingDirectory,
                    progress, cancellationToken, requireCommandSandboxHelper, threadStarted,
                    appServerSessionId, appServerImagePaths, persistAppServerSession,
                    explicitModelOverride, explicitProviderOverride, action);
            }
            // Chat turns are not offered CppPilot Cloud: its plans do not include the chat.
            catch (Exception exception) when (
                IsUsageLimit(exception)
                && !persistAppServerSession
                && UsageLimitReachedHandler != null
                && CloudSettingsProvider?.Invoke() == null
                && !cancellationToken.IsCancellationRequested)
            {
                var provider = UsesClaude(explicitProviderOverride) ? AgentCliProvider.Claude : AgentCliProvider.Codex;
                if (!await UsageLimitReachedHandler(provider, cancellationToken))
                {
                    throw;
                }
                // CppPilot Cloud runs Codex, which also resumes a Codex chat from the same history.
                return await ExecuteOnceAsync(prompt, sandbox, emptyOutputMessage, workingDirectory,
                    progress, cancellationToken, requireCommandSandboxHelper, threadStarted,
                    appServerSessionId, appServerImagePaths, persistAppServerSession,
                    explicitModelOverride: null, explicitProviderOverride: AgentCliProvider.Codex, action: action);
            }
        }

        // The plan is checked again once Codex is ready: a missing Codex or a missing ChatGPT
        // sign-in offers CppPilot Cloud during the turn, after the chat was checked without it.
        private async Task EnsureCloudChatAllowedAsync(CppPilotCloudSettings? cloud, CancellationToken cancellationToken)
        {
            if (cloud != null && CloudChatAllowedProvider != null
                && !await CloudChatAllowedProvider(cloud, cancellationToken))
            {
                throw new InvalidOperationException(CppPilotLocalizer.Text(
                    "The AI chat is not included in your CppPilot Cloud plan. The other CppPilot actions remain available. "
                    + "To chat, turn off CppPilot Cloud in AI CLI Settings and use your own Codex or Claude account."));
            }
        }

        private static readonly System.Text.RegularExpressions.Regex RefusedModelPattern =
            new System.Text.RegularExpressions.Regex(
                @"The '(?<model>[^']+)' model is not supported",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        private static readonly System.Text.RegularExpressions.Regex RefusedClaudeModelPattern =
            new System.Text.RegularExpressions.Regex(
                @"There's an issue with the selected model \((?<model>[^)]+)\)",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        // Codex reports a model the account cannot use, for example one set in config.toml by a
        // newer Codex, as a raw JSON error, and Claude Code a model that does not exist or that
        // the account cannot use in English: CppPilot explains both in the interface language.
        internal static string? DescribeUnavailableModel(Exception exception)
        {
            var text = exception.Message ?? string.Empty;
            var claude = RefusedClaudeModelPattern.Match(text);
            if (claude.Success)
            {
                return CppPilotLocalizer.Format(
                    "Claude Code refused the model {0}: it does not exist or your account cannot use it. Choose another model in AI CLI Settings, or update Claude Code with claude update.",
                    claude.Groups["model"].Value);
            }
            if (text.IndexOf("model_not_found", StringComparison.Ordinal) < 0
                && text.IndexOf("model is not supported when using Codex", StringComparison.Ordinal) < 0)
            {
                return null;
            }
            var refused = RefusedModelPattern.Match(text);
            return refused.Success
                ? CppPilotLocalizer.Format(
                    "Codex refused the model {0}: your account cannot use it with this version of Codex CLI. Choose another model in AI CLI Settings, or update Codex CLI.",
                    refused.Groups["model"].Value)
                : CppPilotLocalizer.Text(
                    "Codex refused the configured model: your account cannot use it with this version of Codex CLI. Choose another model in AI CLI Settings, or update Codex CLI.");
        }

        internal static CppPilotCloudQuota? CloudQuotaOf(Exception exception) =>
            (exception as CppPilotCloudQuotaException)?.Quota
            ?? CppPilotCloudQuota.Parse(exception.Message, DateTimeOffset.UtcNow);

        // The messages Codex and Claude Code show when a ChatGPT or Claude plan is used up. A
        // rate limit, such as "Rate limit reached for gpt-5 ... on tokens per min", only asks to
        // slow down for a few seconds: it is not a used-up plan and never offers CppPilot Cloud.
        internal static bool IsUsageLimit(Exception exception)
        {
            var message = exception.Message ?? string.Empty;
            if (Contains(message, "insufficient_quota")
                || Contains(message, "usage limit")
                || Contains(message, "usage_limit"))
            {
                return true;
            }
            return Contains(message, "limit reached")
                && !Contains(message, "rate limit")
                && !Contains(message, "rate_limit");
        }

        private static bool Contains(string text, string value) =>
            text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;

        private async Task<string> ExecuteOnceAsync(
            string prompt,
            string sandbox,
            string emptyOutputMessage,
            string workingDirectory,
            IProgress<string>? progress,
            CancellationToken cancellationToken,
            bool requireCommandSandboxHelper,
            Action<string>? threadStarted,
            string? appServerSessionId,
            IReadOnlyList<string>? appServerImagePaths,
            bool persistAppServerSession,
            string? explicitModelOverride,
            string? explicitProviderOverride,
            string? action)
        {
            // Empty-output messages are templates that name the provider actually used.
            var emptyOutputTemplate = emptyOutputMessage;
            emptyOutputMessage = string.Format(
                CultureInfo.CurrentCulture,
                emptyOutputMessage,
                UsesClaude(explicitProviderOverride) ? AgentCliProvider.Claude : AgentCliProvider.Codex);
            if (UsesClaude(explicitProviderOverride))
            {
                ChatTurnResult result;
                try
                {
                    result = await ClaudeCli.ExecuteAsync(
                        prompt,
                        string.Equals(sandbox, "workspace-write", StringComparison.Ordinal),
                        emptyOutputMessage,
                        workingDirectory,
                        explicitModelOverride ?? ModelOverrideProvider?.Invoke(),
                        sessionId: null,
                        progress,
                        cancellationToken,
                        persistSession: false,
                        permissionRequested: PermissionRequestedHandler,
                        mcpConfigurationPath: McpConfigurationPathProvider?.Invoke());
                }
                catch (FileNotFoundException exception)
                {
                    var selected = MissingClaudeExecutableHandler == null
                        ? null
                        : await MissingClaudeExecutableHandler(
                            exception.Message,
                            true,
                            cancellationToken);
                    if (string.IsNullOrWhiteSpace(selected))
                    {
                        throw;
                    }
                    if (selected == UseCloudInstead)
                    {
                        return await ExecuteOnceAsync(prompt, sandbox, emptyOutputTemplate, workingDirectory,
                            progress, cancellationToken, requireCommandSandboxHelper, threadStarted,
                            appServerSessionId, appServerImagePaths, persistAppServerSession,
                            explicitModelOverride: null, explicitProviderOverride: AgentCliProvider.Codex, action: action);
                    }
                    Environment.SetEnvironmentVariable(
                        ClaudeCli.ExecutableEnvironmentVariable,
                        selected,
                        EnvironmentVariableTarget.Process);
                    ClaudeCli.ClearCache();
                    result = await ClaudeCli.ExecuteAsync(
                        prompt,
                        string.Equals(sandbox, "workspace-write", StringComparison.Ordinal),
                        emptyOutputMessage,
                        workingDirectory,
                        explicitModelOverride ?? ModelOverrideProvider?.Invoke(),
                        sessionId: null,
                        progress,
                        cancellationToken,
                        persistSession: false,
                        permissionRequested: PermissionRequestedHandler,
                        mcpConfigurationPath: McpConfigurationPathProvider?.Invoke());
                }
                return result.Response;
            }

            var requiresSandboxHelper = requireCommandSandboxHelper
                || string.Equals(
                    sandbox,
                    "workspace-write",
                    StringComparison.Ordinal);
            string executable;
            CodexInstallationInfo? installation = null;
            try
            {
                installation = await CodexCli.FindInstallationAsync(
                    requiresSandboxHelper,
                    forceRefresh: false,
                    cancellationToken);
                executable = installation?.Executable ?? throw new FileNotFoundException(
                        requiresSandboxHelper
                            ? "CppPilot could not find a complete Codex installation containing "
                                + "codex-windows-sandbox-setup.exe."
                            : "CppPilot could not find the Codex CLI.");
            }
            catch (FileNotFoundException exception)
            {
                var handler = MissingExecutableHandler;
                if (handler == null)
                {
                    throw;
                }

                var selectedExecutable = await handler(
                    requiresSandboxHelper,
                    exception.Message,
                    cancellationToken);
                if (string.IsNullOrWhiteSpace(selectedExecutable))
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                Environment.SetEnvironmentVariable(
                    CodexCli.ExecutableEnvironmentVariable,
                    selectedExecutable,
                    EnvironmentVariableTarget.Process);
                CodexCli.ClearInstallationCache();
                installation = await CodexCli.FindInstallationAsync(
                    requiresSandboxHelper,
                    forceRefresh: true,
                    cancellationToken);
                executable = installation?.Executable
                    ?? throw new FileNotFoundException("CppPilot could not use the selected Codex CLI.");
            }

            var compatibility = await CodexCli.CheckCompatibilityAsync(
                executable,
                cancellationToken);
            if (!compatibility.IsSupported)
            {
                throw new InvalidOperationException(compatibility.GetErrorMessage());
            }

            // CppPilot Cloud authenticates with its own token and chooses the model of the plan.
            var cloud = CloudSettingsProvider?.Invoke();
            var authenticated = cloud != null
                || await CodexCli.CheckAuthenticationAsync(executable, cancellationToken);
            if (!authenticated)
            {
                var handler = AuthenticationRequiredHandler;
                if (handler == null
                    || !await handler(executable, cancellationToken))
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                // The user may have chosen CppPilot Cloud instead of signing in.
                cloud = CloudSettingsProvider?.Invoke();
                authenticated = cloud != null
                    || await CodexCli.CheckAuthenticationAsync(executable, cancellationToken);
                if (!authenticated)
                {
                    throw new InvalidOperationException(
                        "Codex CLI is installed, but authentication is still missing. "
                        + "Run codex login in a terminal and try again.");
                }
            }

            if (persistAppServerSession)
            {
                await EnsureCloudChatAllowedAsync(cloud, cancellationToken);
            }
            if (cloud != null && CloudQuotaProvider != null
                && await CloudQuotaProvider(cloud, cancellationToken) is CppPilotCloudQuota quota)
            {
                throw new CppPilotCloudQuotaException(quota);
            }
            if (cloud != null && action != null)
            {
                CloudActionStarted?.Invoke(cloud, action);
            }

            var modelOverride = cloud != null
                ? null
                : (explicitModelOverride ?? ModelOverrideProvider?.Invoke())?.Trim();
            CodexCli.ReportProgress(
                progress,
                "Codex model: " + (cloud != null
                    ? "CppPilot Cloud"
                    : string.IsNullOrWhiteSpace(modelOverride)
                        ? CodexCli.GetConfiguredModel(workingDirectory)
                        : modelOverride!) + ".");
            CodexCli.ReportProgress(progress, "Starting Codex...");

            var appServerResult = await CodexAppServerClient.ExecuteAsync(
                executable,
                prompt,
                sandbox,
                workingDirectory,
                modelOverride,
                appServerSessionId,
                appServerImagePaths ?? Array.Empty<string>(),
                persistAppServerSession,
                PermissionRequestedHandler ?? DenyPermissionAsync,
                progress,
                cancellationToken,
                mcpConfigurationPath: McpConfigurationPathProvider?.Invoke(),
                cloud: cloud,
                questionRequested: persistAppServerSession ? QuestionRequestedHandler : null,
                steering: persistAppServerSession ? ChatSteering : null);
            threadStarted?.Invoke(appServerResult.ThreadId);
            return string.IsNullOrWhiteSpace(appServerResult.Response)
                ? emptyOutputMessage
                : appServerResult.Response;
        }

        // An unattended session has nobody to answer an approval request.
        private static Task<AgentPermissionDecision> DenyPermissionAsync(
            AgentPermissionRequest request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(AgentPermissionDecision.Deny);
        }

        private bool UsesClaude(string? providerOverride = null)
        {
            return UsesClaudeProvider(providerOverride, ProviderProvider?.Invoke());
        }

        internal static bool UsesClaudeProvider(
            string? providerOverride,
            string? configuredProvider)
        {
            return string.Equals(
                AgentCliProvider.Normalize(providerOverride ?? configuredProvider),
                AgentCliProvider.Claude,
                StringComparison.Ordinal);
        }
    }

    internal sealed class ChatTurnResult
    {
        public ChatTurnResult(string response, string sessionId)
        {
            Response = response;
            SessionId = sessionId;
        }

        public string Response { get; }
        public string SessionId { get; }
    }
}
