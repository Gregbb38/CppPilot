using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    // Codex-specific installation discovery, compatibility and sign-in checks, command-line
    // arguments, and JSON event parsing.
    internal static class CodexCli
    {
        internal const string ExecutableEnvironmentVariable = "CPPPILOT_CODEX_PATH";

        private static readonly object InstallationCacheLock = new object();

        private static readonly TimeSpan InstallationCacheDuration = TimeSpan.FromMinutes(2);

        private static CodexInstallationInfo? cachedInstallation;

        private static DateTime cachedInstallationUtc;

        private static readonly object CompatibilityCacheLock = new object();

        private static string? compatibleExecutable;

        private static DateTime compatibleExecutableTimestampUtc;

        private const int MaximumDetailedActivities = 8;

        private const int MaximumFinalOutputCharacters = 1_000_000;

        private const int MaximumEventErrorCharacters = 64_000;

        private const int MaximumStandardErrorCharacters = 128_000;

        private static readonly Regex CommandFilePath = new Regex(
            @"(?:""(?<double>[^""]+\.(?:c|cc|cpp|cxx|h|hh|hpp|hxx|ini|json|xml|yml|yaml|toml|md|txt|cmake|vcxproj|sln|props|targets))"""
                + @"|'(?<single>[^']+\.(?:c|cc|cpp|cxx|h|hh|hpp|hxx|ini|json|xml|yml|yaml|toml|md|txt|cmake|vcxproj|sln|props|targets))'"
                + @"|(?<plain>(?:[A-Za-z]:)?[A-Za-z0-9_./\\-]+\.(?:c|cc|cpp|cxx|h|hh|hpp|hxx|ini|json|xml|yml|yaml|toml|md|txt|cmake|vcxproj|sln|props|targets)))",
            RegexOptions.Compiled
                | RegexOptions.CultureInvariant
                | RegexOptions.IgnoreCase);

        private static readonly Regex ConfiguredModel = new Regex(
            @"(?m)^\s*model\s*=\s*[""'](?<model>[^""']+)[""']",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static string? FindInstalledExecutable(bool requiresSandboxHelper)
        {
            try
            {
                return ResolveInstallation(requiresSandboxHelper, forceRefresh: false).Executable;
            }
            catch (FileNotFoundException)
            {
                return null;
            }
        }

        public static Task<CodexInstallationInfo?> FindInstallationAsync(
            bool requiresSandboxHelper,
            bool forceRefresh,
            CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return ResolveInstallation(requiresSandboxHelper, forceRefresh);
                }
                catch (FileNotFoundException)
                {
                    return null;
                }
            }, cancellationToken);
        }

        public static void ClearInstallationCache()
        {
            lock (InstallationCacheLock)
            {
                cachedInstallation = null;
                cachedInstallationUtc = DateTime.MinValue;
            }

            lock (CompatibilityCacheLock)
            {
                compatibleExecutable = null;
                compatibleExecutableTimestampUtc = DateTime.MinValue;
            }
        }

        public static async Task<CodexCompatibilityResult> CheckCompatibilityAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            var timestamp = File.GetLastWriteTimeUtc(executable);
            lock (CompatibilityCacheLock)
            {
                if (string.Equals(
                        compatibleExecutable,
                        executable,
                        StringComparison.OrdinalIgnoreCase)
                    && compatibleExecutableTimestampUtc == timestamp)
                {
                    return new CodexCompatibilityResult(Array.Empty<string>());
                }
            }

            var execHelpTask = ReadHelpAsync(executable, "exec --help", cancellationToken);
            var reviewHelpTask = ReadHelpAsync(
                executable,
                "exec review --help",
                cancellationToken);
            var resumeHelpTask = ReadHelpAsync(
                executable,
                "exec resume --help",
                cancellationToken);
            var appServerHelpTask = ReadHelpAsync(
                executable,
                "app-server --help",
                cancellationToken);
            await Task.WhenAll(
                execHelpTask,
                reviewHelpTask,
                resumeHelpTask,
                appServerHelpTask);

            var result = CodexCompatibility.Evaluate(
                await execHelpTask,
                await reviewHelpTask,
                await resumeHelpTask,
                await appServerHelpTask);
            if (result.IsSupported)
            {
                lock (CompatibilityCacheLock)
                {
                    compatibleExecutable = executable;
                    compatibleExecutableTimestampUtc = timestamp;
                }
            }

            return result;
        }

        public static string? GetExecutableValidationError(
            string executable,
            bool requiresSandboxHelper)
        {
            if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
            {
                return "The selected codex.exe does not exist.";
            }

            if (requiresSandboxHelper && !HasWindowsSandboxHelper(executable))
            {
                return "This Codex installation is incomplete. "
                    + "codex-windows-sandbox-setup.exe must be located next to codex.exe.";
            }

            return null;
        }

        internal static string CreateUncommittedReviewArguments(string? responseLanguage)
        {
            // Codex rejects a positional prompt (including stdin via "-") when
            // --uncommitted selects the native review scope. A per-invocation developer
            // instruction preserves CppPilot's output language without changing that scope.
            return "exec -c approval_policy=\"on-request\" -c "
                + QuoteArgument(
                    "developer_instructions="
                        + AgentPrompts.CreateReviewLanguageInstruction(responseLanguage))
                + " review --ephemeral --json --uncommitted";
        }

        internal static string CreateExecArguments(string sandbox)
        {
            if (!string.Equals(sandbox, "read-only", StringComparison.Ordinal)
                && !string.Equals(sandbox, "workspace-write", StringComparison.Ordinal))
            {
                throw new ArgumentOutOfRangeException(nameof(sandbox));
            }

            return "exec --ephemeral -c approval_policy=\"on-request\" --sandbox " + sandbox
                + " --skip-git-repo-check --color never --json -";
        }

        internal static string CreateReviewArguments()
        {
            return "exec -c approval_policy=\"on-request\" review --ephemeral --json -";
        }

        internal static string CreateChatArguments(
            string? sessionId,
            IReadOnlyList<string> imagePaths)
        {
            if (imagePaths == null)
            {
                throw new ArgumentNullException(nameof(imagePaths));
            }

            var imageArguments = CreateImageArguments(imagePaths);
            return string.IsNullOrWhiteSpace(sessionId)
                ? "exec -c approval_policy=\"on-request\" "
                    + "--sandbox workspace-write --skip-git-repo-check "
                    + "--color never --json"
                    + imageArguments
                    + " -"
                : "exec resume -c approval_policy=\"on-request\" --json"
                    + imageArguments
                    + " "
                    + QuoteArgument(sessionId!)
                    + " -";
        }

        // Runs one request through codex exec, streaming its JSON events. Visual Studio
        // always attaches a permission handler, which selects app-server instead.
        internal static async Task<string> RunExecAsync(
            string executable,
            string arguments,
            string prompt,
            string emptyOutputMessage,
            string workingDirectory,
            IProgress<string>? progress,
            Action<string>? threadStarted,
            CancellationToken cancellationToken)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            AddCodexDirectoryToPath(startInfo, executable);

            using (var process = new Process { StartInfo = startInfo })
            {
                try
                {
                    process.Start();
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException(
                        "Unable to start the Codex CLI. Install it, add it to PATH, "
                        + "or set CPPPILOT_CODEX_PATH to the location of codex.exe.",
                        exception);
                }

                var finalOutput = new StringBuilder();
                var eventErrors = new StringBuilder();
                var error = new StringBuilder();
                var finalOutputWasTruncated = false;
                var reportedStatuses = new HashSet<string>(StringComparer.Ordinal);
                var reportedContextMessages = new HashSet<string>(StringComparer.Ordinal);
                var reportedActivities = new HashSet<string>(StringComparer.Ordinal);
                var outputCompleted = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                var errorCompleted = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

                process.OutputDataReceived += (_, eventArgs) =>
                {
                    if (eventArgs.Data == null)
                    {
                        outputCompleted.TrySetResult(true);
                        return;
                    }

                    try
                    {
                        ProcessJsonEvent(
                            eventArgs.Data,
                            finalOutput,
                            eventErrors,
                            progress,
                            threadStarted,
                            reportedStatuses,
                            reportedContextMessages,
                            reportedActivities);
                        finalOutputWasTruncated |= LimitToLastCharacters(
                            finalOutput,
                            MaximumFinalOutputCharacters);
                        LimitToLastCharacters(
                            eventErrors,
                            MaximumEventErrorCharacters);
                    }
                    catch (Exception exception)
                    {
                        // DataReceived callbacks run on a ThreadPool thread. An exception
                        // escaping here terminates devenv.exe, so malformed or unexpected
                        // CLI events must never propagate outside the extension.
                        eventErrors.AppendLine(
                            "CppPilot ignored an unsupported Codex event: "
                                + exception.Message);
                        CppPilotLog.Error(
                            "An unsupported Codex stdout event was ignored.",
                            exception);
                    }
                };
                process.ErrorDataReceived += (_, eventArgs) =>
                {
                    if (eventArgs.Data == null)
                    {
                        errorCompleted.TrySetResult(true);
                        return;
                    }

                    try
                    {
                        AppendLineLimited(
                            error,
                            eventArgs.Data,
                            MaximumStandardErrorCharacters);
                    }
                    catch
                    {
                        // Never let asynchronous process output terminate Visual Studio.
                        CppPilotLog.Info("A Codex stderr event could not be recorded.");
                    }
                };
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                var promptBytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                    .GetBytes(prompt);
                await process.StandardInput.BaseStream.WriteAsync(
                    promptBytes,
                    0,
                    promptBytes.Length,
                    cancellationToken);
                process.StandardInput.BaseStream.Close();

                using (cancellationToken.Register(() => TryKill(process)))
                {
                    await Task.Run(() => process.WaitForExit(), cancellationToken);
                }

                await Task.WhenAll(outputCompleted.Task, errorCompleted.Task);

                cancellationToken.ThrowIfCancellationRequested();
                if (process.ExitCode != 0)
                {
                    var errorText = error.ToString();
                    if (string.IsNullOrWhiteSpace(errorText))
                    {
                        errorText = eventErrors.ToString();
                    }

                    throw new InvalidOperationException(
                        string.IsNullOrWhiteSpace(errorText)
                            ? $"The Codex CLI exited with code {process.ExitCode}."
                            : errorText.Trim());
                }

                var outputText = finalOutput.ToString();
                if (finalOutputWasTruncated)
                {
                    outputText = "[Earlier Codex output omitted to protect Visual Studio memory]"
                        + Environment.NewLine
                        + outputText;
                }

                return string.IsNullOrWhiteSpace(outputText)
                    ? emptyOutputMessage
                    : outputText.Trim();
            }
        }

        internal static async Task<bool> CheckAuthenticationAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = "login status",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            AddCodexDirectoryToPath(startInfo, executable);

            using (var process = new Process { StartInfo = startInfo })
            {
                try
                {
                    process.Start();
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException(
                        "CppPilot could not check Codex CLI authentication.",
                        exception);
                }

                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();
                using (cancellationToken.Register(() => TryKill(process)))
                {
                    await Task.Run(() => process.WaitForExit(), cancellationToken);
                    await Task.WhenAll(outputTask, errorTask);
                }

                cancellationToken.ThrowIfCancellationRequested();
                return process.ExitCode == 0;
            }
        }

        internal static void ProcessJsonEvent(
            string jsonLine,
            StringBuilder finalOutput,
            StringBuilder eventErrors,
            IProgress<string>? progress,
            Action<string>? threadStarted,
            ISet<string> reportedStatuses,
            ISet<string> reportedContextMessages,
            ISet<string> reportedActivities)
        {
            JObject json;
            try
            {
                json = JObject.Parse(jsonLine);
            }
            catch
            {
                // Do not display unstructured stdout because it could contain an input echo.
                return;
            }

            var eventType = json.Value<string>("type") ?? string.Empty;
            if (eventType == "thread.started")
            {
                var threadId = json.Value<string>("thread_id");
                if (threadId != null && threadId.Trim().Length > 0)
                {
                    threadStarted?.Invoke(threadId);
                }

                return;
            }

            if (eventType == "error" || eventType == "turn.failed")
            {
                var errorMessage = ReadErrorMessage(json);
                if (!string.IsNullOrWhiteSpace(errorMessage))
                {
                    eventErrors.AppendLine(errorMessage);
                    ReportProgress(progress, "Codex error: " + errorMessage);
                }

                return;
            }

            if (!eventType.StartsWith("item.", StringComparison.Ordinal))
            {
                return;
            }

            var item = json["item"] as JObject;
            if (item == null)
            {
                return;
            }

            var itemType = item.Value<string>("type") ?? string.Empty;
            var isCompleted = eventType == "item.completed";
            switch (itemType)
            {
                case "agent_message":
                    var message = item.Value<string>("text");
                    if (message != null && message.Trim().Length > 0)
                    {
                        if (isCompleted)
                        {
                            ReportProgressOnce(
                                progress,
                                reportedStatuses,
                                "Codex is preparing the result...");
                            if (finalOutput.Length > 0)
                            {
                                finalOutput.AppendLine().AppendLine();
                            }

                            finalOutput.Append(message);
                        }
                    }

                    break;

                case "reasoning":
                    ReportProgressOnce(
                        progress,
                        reportedStatuses,
                        "Codex is planning and analyzing...");
                    if (isCompleted)
                    {
                        ReportReasoningSummary(
                            progress,
                            reportedContextMessages,
                            item.Value<string>("text"));
                    }

                    break;

                case "command_execution":
                    if (!isCompleted)
                    {
                        ReportDetailedActivity(
                            progress,
                            reportedActivities,
                            GetCommandActivityStatus(
                                item.Value<string>("command") ?? string.Empty),
                            item.Value<string>("id"));
                    }
                    else
                    {
                        var exitCode = item["exit_code"]?.ToString();
                        if (!string.IsNullOrWhiteSpace(exitCode) && exitCode != "0")
                        {
                            ReportProgressOnce(
                                progress,
                                reportedStatuses,
                                "A workspace check was inconclusive; "
                                    + "Codex is trying another approach...");
                        }
                    }

                    break;

                case "file_change":
                    ReportDetailedActivity(
                        progress,
                        reportedActivities,
                        GetFileChangeActivityStatus(item, isCompleted));
                    break;

                case "mcp_tool_call":
                    ReportProgressOnce(
                        progress,
                        reportedStatuses,
                        "Codex is consulting an external tool...");
                    break;
            }
        }

        private static void AppendLineLimited(
            StringBuilder builder,
            string value,
            int maximumCharacters)
        {
            builder.AppendLine(value);
            LimitToLastCharacters(builder, maximumCharacters);
        }

        private static bool LimitToLastCharacters(
            StringBuilder builder,
            int maximumCharacters)
        {
            if (builder.Length <= maximumCharacters)
            {
                return false;
            }

            builder.Remove(0, builder.Length - maximumCharacters);
            return true;
        }

        private static void ReportDetailedActivity(
            IProgress<string>? progress,
            ISet<string> reportedActivities,
            string activity,
            string? itemId = null)
        {
            lock (reportedActivities)
            {
                if (reportedActivities.Count >= MaximumDetailedActivities
                    || !reportedActivities.Add(
                        string.IsNullOrWhiteSpace(itemId)
                            ? activity
                            : "item:" + itemId))
                {
                    return;
                }
            }

            ReportProgress(progress, activity);
        }

        private static void ReportProgressOnce(
            IProgress<string>? progress,
            ISet<string> reportedStatuses,
            string status)
        {
            lock (reportedStatuses)
            {
                if (!reportedStatuses.Add(status))
                {
                    return;
                }
            }

            ReportProgress(progress, status);
        }

        private static void ReportReasoningSummary(
            IProgress<string>? progress,
            ISet<string> reportedContextMessages,
            string? text)
        {
            var summary = CreateReasoningSummary(text);
            if (summary == null)
            {
                return;
            }

            lock (reportedContextMessages)
            {
                if (reportedContextMessages.Count >= 3
                    || !reportedContextMessages.Add(summary))
                {
                    return;
                }
            }

            ReportProgress(progress, "Context: " + summary);
        }

        private static string? CreateReasoningSummary(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var prose = text!;
            var codeFence = prose.IndexOf("```", StringComparison.Ordinal);
            if (codeFence >= 0)
            {
                prose = prose.Substring(0, codeFence);
            }

            var summary = Regex.Replace(prose, @"\s+", " ")
                .Trim()
                .TrimStart('#', '-', '*', ' ');
            if (summary.Length == 0)
            {
                return null;
            }

            const int maximumLength = 220;
            if (summary.Length > maximumLength)
            {
                var lastSpace = summary.LastIndexOf(' ', maximumLength);
                if (lastSpace < maximumLength / 2)
                {
                    lastSpace = maximumLength;
                }

                summary = summary.Substring(0, lastSpace).TrimEnd() + "...";
            }

            return summary;
        }

        internal static string GetCommandActivityStatus(string command)
        {
            var commandSummary = SummarizeCommand(command);
            var fileNames = GetCommandFileNames(command);
            var fileLabel = FormatFileNames(fileNames);
            string status;
            if (ContainsAny(
                command,
                "git diff",
                "git status",
                "git log",
                "git show",
                "git merge-base",
                "git rev-list"))
            {
                status = fileLabel == null
                    ? "Codex is examining Git history and branch changes..."
                    : "Codex is checking Git changes for " + fileLabel + "...";
            }
            else if (ContainsAny(
                command,
                "msbuild",
                "dotnet build",
                "dotnet test",
                "cmake --build",
                "ctest",
                "ninja",
                "pytest",
                "npm test"))
            {
                status = fileLabel == null
                    ? "Codex is running a targeted validation..."
                    : "Codex is validating " + fileLabel + "...";
            }
            else if (ContainsAny(
                command,
                "get-content",
                "select-string",
                "findstr",
                "readfile"))
            {
                status = fileLabel == null
                    ? "Codex is reading relevant code..."
                    : "Codex is inspecting " + fileLabel + "...";
            }
            else if (ContainsAny(command, "rg --files", "get-childitem", "dir "))
            {
                status = fileLabel == null
                    ? "Codex is locating relevant files..."
                    : "Codex is locating " + fileLabel + "...";
            }
            else if (ContainsAny(command, "rg ", "findstr", "select-string"))
            {
                status = fileLabel == null
                    ? "Codex is searching for relevant symbols and references..."
                    : "Codex is searching references in " + fileLabel + "...";
            }
            else
            {
                status = fileLabel == null
                    ? "Codex is inspecting workspace context..."
                    : "Codex is working with " + fileLabel + "...";
            }

            return commandSummary.Length == 0
                ? status
                : status.TrimEnd('.') + ": " + commandSummary;
        }

        private static string SummarizeCommand(string? command)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                return string.Empty;
            }

            const int maximumLength = 180;
            var summary = new StringBuilder(Math.Min(command!.Length, maximumLength));
            var previousWasSpace = false;
            foreach (var character in command)
            {
                if (char.IsWhiteSpace(character) || char.IsControl(character))
                {
                    if (!previousWasSpace && summary.Length > 0)
                    {
                        summary.Append(' ');
                    }
                    previousWasSpace = true;
                }
                else
                {
                    summary.Append(character);
                    previousWasSpace = false;
                }

                if (summary.Length >= maximumLength)
                {
                    return summary.ToString().TrimEnd() + "...";
                }
            }

            return summary.ToString().TrimEnd();
        }

        private static string GetFileChangeActivityStatus(
            JObject item,
            bool isCompleted)
        {
            var changes = item["changes"] as JArray;
            var fileNames = changes?
                .OfType<JObject>()
                .Select(change => change.Value<string>("path"))
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => GetFileNameFromUntrustedText(path!))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray()
                ?? Array.Empty<string>();
            var fileLabel = FormatFileNames(fileNames);
            if (fileLabel == null)
            {
                return isCompleted
                    ? "File changes applied."
                    : "Codex is preparing file changes...";
            }

            if (!isCompleted)
            {
                return "Codex is preparing changes to " + fileLabel + "...";
            }

            var kinds = changes?
                .OfType<JObject>()
                .Select(change => change.Value<string>("kind") ?? string.Empty)
                .Where(kind => kind.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray()
                ?? Array.Empty<string>();
            var verb = kinds.Length > 0
                && kinds.All(kind => string.Equals(
                    kind,
                    "add",
                    StringComparison.OrdinalIgnoreCase))
                ? "Added "
                : kinds.Length > 0
                    && kinds.All(kind => string.Equals(
                        kind,
                        "delete",
                        StringComparison.OrdinalIgnoreCase))
                    ? "Deleted "
                    : "Updated ";
            return verb + fileLabel + ".";
        }

        internal static IReadOnlyList<string> GetCommandFileNames(string command)
        {
            var result = new List<string>();
            foreach (Match match in CommandFilePath.Matches(command ?? string.Empty))
            {
                var path = match.Groups["double"].Success
                    ? match.Groups["double"].Value
                    : match.Groups["single"].Success
                        ? match.Groups["single"].Value
                        : match.Groups["plain"].Value;
                var fileName = GetFileNameFromUntrustedText(path);
                if (fileName.Length > 0
                    && !result.Contains(fileName, StringComparer.OrdinalIgnoreCase))
                {
                    result.Add(fileName);
                }
            }

            return result;
        }

        private static string GetFileNameFromUntrustedText(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            // Codex reports command text, not necessarily a valid Windows path.
            // Extracting the last segment manually avoids Path.GetFileName throwing
            // for quotes, wildcards, shell operators, or other invalid path characters.
            var trimmed = path.Trim().Trim('"', '\'');
            var separatorIndex = Math.Max(
                trimmed.LastIndexOf('/'),
                trimmed.LastIndexOf('\\'));
            return separatorIndex >= 0 && separatorIndex + 1 < trimmed.Length
                ? trimmed.Substring(separatorIndex + 1)
                : separatorIndex < 0
                    ? trimmed
                    : string.Empty;
        }

        internal static string GetConfiguredModel(string workingDirectory)
        {
            var model = ReadConfiguredModel(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".codex",
                "config.toml"));
            if (!string.IsNullOrWhiteSpace(workingDirectory))
            {
                var projectModel = ReadConfiguredModel(Path.Combine(
                    workingDirectory,
                    ".codex",
                    "config.toml"));
                if (!string.IsNullOrWhiteSpace(projectModel))
                {
                    model = projectModel;
                }
            }

            return string.IsNullOrWhiteSpace(model) ? "account default" : model!;
        }

        internal static string ApplyModelOverride(string arguments, string? model)
        {
            var normalized = model?.Trim() ?? string.Empty;
            if (normalized.Length == 0)
            {
                return arguments;
            }

            if (!CppPilotPreferencesStore.IsValidCodexModel(normalized))
            {
                throw new ArgumentException("Invalid Codex model ID.", nameof(model));
            }

            if (string.Equals(arguments, "exec", StringComparison.Ordinal))
            {
                return "exec --model \"" + normalized + "\"";
            }

            if (!arguments.StartsWith("exec ", StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "CppPilot can only apply a model to a Codex exec command.",
                    nameof(arguments));
            }

            return "exec --model \"" + normalized + "\" " + arguments.Substring(5);
        }

        private static string? ReadConfiguredModel(string configPath)
        {
            try
            {
                if (!File.Exists(configPath))
                {
                    return null;
                }

                var match = ConfiguredModel.Match(File.ReadAllText(configPath));
                return match.Success ? match.Groups["model"].Value.Trim() : null;
            }
            catch (Exception exception)
            {
                CppPilotLog.Error(
                    "CppPilot could not read the Codex model configuration.",
                    exception);
                return null;
            }
        }

        private static string? FormatFileNames(IReadOnlyList<string> fileNames)
        {
            if (fileNames.Count == 0)
            {
                return null;
            }

            const int displayedFileCount = 3;
            var displayed = fileNames.Take(displayedFileCount).ToArray();
            var label = displayed.Length == 1
                ? displayed[0]
                : displayed.Length == 2
                    ? displayed[0] + " and " + displayed[1]
                    : displayed[0] + ", " + displayed[1] + ", and " + displayed[2];
            var remaining = fileNames.Count - displayed.Length;
            return remaining > 0
                ? label + " and " + remaining + " more"
                : label;
        }

        private static bool ContainsAny(string value, params string[] candidates)
        {
            return candidates.Any(candidate => value.IndexOf(
                candidate,
                StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static string ReadErrorMessage(JObject json)
        {
            var directMessage = json.Value<string>("message");
            if (directMessage != null && directMessage.Trim().Length > 0)
            {
                return directMessage;
            }

            var error = json["error"];
            return error?.Value<string>("message")
                ?? error?.ToString()
                ?? string.Empty;
        }

        internal static void ReportProgress(IProgress<string>? progress, string line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                progress?.Report(line);
            }
        }

        private static CodexInstallationInfo ResolveInstallation(
            bool requiresSandboxHelper,
            bool forceRefresh)
        {
            if (!forceRefresh)
            {
                lock (InstallationCacheLock)
                {
                    if (cachedInstallation != null
                        && DateTime.UtcNow - cachedInstallationUtc < InstallationCacheDuration
                        && File.Exists(cachedInstallation.Executable)
                        && (!requiresSandboxHelper || cachedInstallation.HasSandboxHelper))
                    {
                        return cachedInstallation;
                    }
                }
            }

            var candidates = new List<CodexInstallationInfo>();
            var configuredPath = Environment.GetEnvironmentVariable(ExecutableEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
            {
                candidates.Add(new CodexInstallationInfo(
                    configuredPath,
                    "CPPPILOT_CODEX_PATH",
                    HasWindowsSandboxHelper(configuredPath)));
            }

            candidates.AddRange(FindAllOnPath("codex.exe")
                .Select(path => new CodexInstallationInfo(
                    path,
                    "Windows PATH",
                    HasWindowsSandboxHelper(path))));

            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            candidates.AddRange(FindKnownWindowsInstallations(
                userProfile,
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)));

            var extensionDirectories = new[]
            {
                Path.Combine(userProfile, ".vscode", "extensions"),
                Path.Combine(userProfile, ".vscode-insiders", "extensions"),
                Path.Combine(userProfile, ".cursor", "extensions")
            };

            candidates.AddRange(extensionDirectories
                .Where(Directory.Exists)
                .SelectMany(directory => EnumerateCodexExecutables(directory))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .Select(path => new CodexInstallationInfo(
                    path,
                    GetEditorSource(path),
                    HasWindowsSandboxHelper(path))));

            var distinctCandidates = candidates
                .GroupBy(candidate => candidate.Executable, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToArray();
            var match = SelectPreferredInstallation(
                distinctCandidates,
                requiresSandboxHelper);

            if (match != null)
            {
                lock (InstallationCacheLock)
                {
                    cachedInstallation = match;
                    cachedInstallationUtc = DateTime.UtcNow;
                }

                return match;
            }

            throw new FileNotFoundException(
                requiresSandboxHelper
                    ? "CppPilot could not find a complete Codex installation containing "
                        + "codex-windows-sandbox-setup.exe."
                    : "CppPilot could not find the Codex CLI.");
        }

        internal static IReadOnlyList<CodexInstallationInfo> FindKnownWindowsInstallations(
            string userProfile,
            string localApplicationData,
            string applicationData)
        {
            var candidates = new List<CodexInstallationInfo>();
            void Add(string path, string source)
            {
                if (File.Exists(path))
                {
                    candidates.Add(new CodexInstallationInfo(
                        path,
                        source,
                        HasWindowsSandboxHelper(path)));
                }
            }

            if (!string.IsNullOrWhiteSpace(localApplicationData))
            {
                Add(Path.Combine(localApplicationData,
                        "Programs", "OpenAI", "Codex", "bin", "codex.exe"),
                    "Codex Windows installer");
                Add(Path.Combine(localApplicationData,
                        "Microsoft", "WinGet", "Links", "codex.exe"),
                    "WinGet");
            }
            if (!string.IsNullOrWhiteSpace(userProfile))
            {
                Add(Path.Combine(userProfile, ".local", "bin", "codex.exe"),
                    "Codex user installation");
            }
            if (!string.IsNullOrWhiteSpace(applicationData))
            {
                var npmDirectory = Path.Combine(applicationData, "npm");
                Add(Path.Combine(npmDirectory, "codex.exe"), "npm");
                var npmPackageDirectory = Path.Combine(
                    npmDirectory,
                    "node_modules",
                    "@openai",
                    "codex");
                candidates.AddRange(EnumerateExecutables(npmPackageDirectory, "codex.exe")
                    .Select(path => new CodexInstallationInfo(
                        path,
                        "npm package",
                        HasWindowsSandboxHelper(path))));
            }

            return candidates;
        }

        internal static CodexInstallationInfo? SelectPreferredInstallation(
            IEnumerable<CodexInstallationInfo> candidates,
            bool requiresSandboxHelper)
        {
            var available = candidates.ToArray();
            return available.FirstOrDefault(candidate => candidate.HasSandboxHelper)
                ?? (requiresSandboxHelper ? null : available.FirstOrDefault());
        }

        private static string GetEditorSource(string path)
        {
            if (path.IndexOf("\\.vscode-insiders\\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "VS Code Insiders extension";
            }

            if (path.IndexOf("\\.vscode\\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "VS Code extension";
            }

            return "Cursor extension";
        }

        private static bool HasWindowsSandboxHelper(string executable)
        {
            if (!Path.IsPathRooted(executable))
            {
                return false;
            }

            var executableDirectory = Path.GetDirectoryName(executable);
            if (string.IsNullOrWhiteSpace(executableDirectory))
            {
                return false;
            }

            return File.Exists(Path.Combine(
                executableDirectory,
                "codex-windows-sandbox-setup.exe"));
        }

        private static System.Collections.Generic.IEnumerable<string> EnumerateCodexExecutables(
            string extensionsDirectory)
        {
            try
            {
                // Searching every installed editor extension recursively can stall Visual
                // Studio on machines with large extension caches. Codex is only shipped in
                // OpenAI's ChatGPT extension, so narrow the recursive walk to those bundles.
                return Directory
                    .EnumerateDirectories(
                        extensionsDirectory,
                        "openai.chatgpt-*",
                        SearchOption.TopDirectoryOnly)
                    .SelectMany(directory => EnumerateExecutables(directory, "codex.exe"))
                    .ToArray();
            }
            catch (UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
            catch (IOException)
            {
                return Array.Empty<string>();
            }
        }

        private static System.Collections.Generic.IEnumerable<string> EnumerateExecutables(
            string directory,
            string fileName)
        {
            try
            {
                return Directory
                    .EnumerateFiles(directory, fileName, SearchOption.AllDirectories)
                    .ToArray();
            }
            catch (UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
            catch (IOException)
            {
                return Array.Empty<string>();
            }
        }

        internal static void AddCodexDirectoryToPath(
            ProcessStartInfo startInfo,
            string executable)
        {
            if (!Path.IsPathRooted(executable))
            {
                return;
            }

            var executableDirectory = Path.GetDirectoryName(executable);
            if (string.IsNullOrWhiteSpace(executableDirectory))
            {
                return;
            }

            var inheritedPath = startInfo.EnvironmentVariables["PATH"] ?? string.Empty;
            startInfo.EnvironmentVariables["PATH"] = executableDirectory
                + Path.PathSeparator
                + inheritedPath;
        }

        private static IEnumerable<string> FindAllOnPath(string fileName)
        {
            var paths = new[]
            {
                Environment.GetEnvironmentVariable(
                    "PATH",
                    EnvironmentVariableTarget.Process),
                Environment.GetEnvironmentVariable(
                    "PATH",
                    EnvironmentVariableTarget.User),
                Environment.GetEnvironmentVariable(
                    "PATH",
                    EnvironmentVariableTarget.Machine)
            };

            var matches = new List<string>();
            foreach (var rawDirectory in paths
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .SelectMany(path => path!.Split(Path.PathSeparator)))
            {
                var directory = rawDirectory.Trim().Trim('"');
                if (directory.Length == 0)
                {
                    continue;
                }

                try
                {
                    var candidate = Path.Combine(directory, fileName);
                    if (File.Exists(candidate))
                    {
                        matches.Add(candidate);
                    }
                }
                catch (ArgumentException)
                {
                    // Ignore malformed PATH entries and continue searching.
                }
            }

            return matches;
        }

        internal static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string CreateImageArguments(IReadOnlyList<string> imagePaths)
        {
            if (imagePaths == null || imagePaths.Count == 0)
            {
                return string.Empty;
            }

            var arguments = new StringBuilder();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawPath in imagePaths)
            {
                var path = Path.GetFullPath(rawPath);
                if (!visited.Add(path))
                {
                    continue;
                }

                if (!File.Exists(path))
                {
                    throw new FileNotFoundException(
                        "CppPilot could not find an attached image.",
                        path);
                }

                arguments.Append(" -i ").Append(QuoteArgument(path));
            }

            return arguments.ToString();
        }

        private static void TryKill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (InvalidOperationException)
            {
            }
        }

        private static async Task<string> ReadHelpAsync(
            string executable,
            string arguments,
            CancellationToken cancellationToken)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            AddCodexDirectoryToPath(startInfo, executable);

            using (var process = new Process
            {
                StartInfo = startInfo,
                EnableRaisingEvents = true
            })
            using (cancellationToken.Register(() => TryKill(process)))
            {
                try
                {
                    process.Start();
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException(
                        "CppPilot could not inspect the selected Codex CLI.",
                        exception);
                }

                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();
                var exitTask = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                process.Exited += (_, __) => exitTask.TrySetResult(true);
                if (process.HasExited)
                {
                    exitTask.TrySetResult(true);
                }

                await Task.WhenAll(outputTask, errorTask, exitTask.Task);
                cancellationToken.ThrowIfCancellationRequested();
                return await outputTask + Environment.NewLine + await errorTask;
            }
        }
    }
}
