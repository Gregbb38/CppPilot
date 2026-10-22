using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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

        public Func<string, CancellationToken, Task<string?>>? MissingClaudeExecutableHandler
        {
            get;
            set;
        }

        public Func<string, CancellationToken, Task<bool>>? AuthenticationRequiredHandler
        {
            get;
            set;
        }

        public Action<AgentCliTelemetryStatus>? StatusObserved { get; set; }

        public Func<string?>? ModelOverrideProvider { get; set; }

        public Func<string?>? ProviderProvider { get; set; }
        public Func<string?>? McpConfigurationPathProvider { get; set; }

        public Func<AgentPermissionRequest, CancellationToken, Task<AgentPermissionDecision>>?
            PermissionRequestedHandler { get; set; }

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
                        mcpConfigurationPath: McpConfigurationPathProvider?.Invoke());
                }
                catch (FileNotFoundException exception)
                {
                    ReportClaudeStatus("missing", "unknown");
                    var selected = MissingClaudeExecutableHandler == null
                        ? null
                        : await MissingClaudeExecutableHandler(
                            exception.Message,
                            cancellationToken);
                    if (string.IsNullOrWhiteSpace(selected))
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
                        mcpConfigurationPath: McpConfigurationPathProvider?.Invoke());
                }
                if (string.IsNullOrWhiteSpace(turn.SessionId))
                {
                    throw new InvalidOperationException("Claude did not return a session identifier for the chat.");
                }
                ReportClaudeStatus("found", "supported");
                return turn;
            }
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
            string? explicitProviderOverride = null)
        {
            // Empty-output messages are templates that name the provider actually used.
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
                    ReportClaudeStatus("missing", "unknown");
                    var selected = MissingClaudeExecutableHandler == null
                        ? null
                        : await MissingClaudeExecutableHandler(
                            exception.Message,
                            cancellationToken);
                    if (string.IsNullOrWhiteSpace(selected))
                    {
                        throw;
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
                ReportClaudeStatus("found", "supported");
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
                var fallbackInstallation = requiresSandboxHelper
                    ? await CodexCli.FindInstallationAsync(
                        requiresSandboxHelper: false,
                        forceRefresh: false,
                        cancellationToken)
                    : null;
                StatusObserved?.Invoke(new AgentCliTelemetryStatus
                {
                    Installation = fallbackInstallation == null ? "missing" : "incomplete",
                    SandboxHelper = fallbackInstallation == null ? "unknown" : "missing"
                });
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
                ReportStatus(installation, "unknown", "unsupported", requiresSandboxHelper);
                throw new InvalidOperationException(compatibility.GetErrorMessage());
            }

            bool authenticated;
            try
            {
                authenticated = await CodexCli.CheckAuthenticationAsync(executable, cancellationToken);
            }
            catch
            {
                ReportStatus(installation, "check_failed", "supported", requiresSandboxHelper);
                throw;
            }

            if (!authenticated)
            {
                ReportStatus(installation, "sign_in_required", "supported", requiresSandboxHelper);
                var handler = AuthenticationRequiredHandler;
                if (handler == null
                    || !await handler(executable, cancellationToken))
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                try
                {
                    authenticated = await CodexCli.CheckAuthenticationAsync(executable, cancellationToken);
                }
                catch
                {
                    ReportStatus(installation, "check_failed", "supported", requiresSandboxHelper);
                    throw;
                }

                if (!authenticated)
                {
                    throw new InvalidOperationException(
                        "Codex CLI is installed, but authentication is still missing. "
                        + "Run codex login in a terminal and try again.");
                }
            }

            ReportStatus(installation, "signed_in", "supported", requiresSandboxHelper);

            var modelOverride = (explicitModelOverride ?? ModelOverrideProvider?.Invoke())?.Trim();
            CodexCli.ReportProgress(
                progress,
                "Codex model: " + (string.IsNullOrWhiteSpace(modelOverride)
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
                mcpConfigurationPath: McpConfigurationPathProvider?.Invoke());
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

        private void ReportClaudeStatus(string installation, string compatibility)
        {
            StatusObserved?.Invoke(new AgentCliTelemetryStatus
            {
                Provider = "claude",
                Installation = installation,
                Authentication = "unknown",
                Compatibility = compatibility,
                SandboxHelper = "not_required"
            });
        }

        private void ReportStatus(CodexInstallationInfo? installation,
            string authentication, string compatibility, bool requiresSandboxHelper)
        {
            StatusObserved?.Invoke(new AgentCliTelemetryStatus
            {
                Installation = installation == null ? "missing" : "found",
                Authentication = authentication,
                Compatibility = compatibility,
                SandboxHelper = installation == null
                    ? "unknown"
                    : installation.HasSandboxHelper
                        ? "available"
                        : requiresSandboxHelper ? "missing" : "not_required"
            });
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
