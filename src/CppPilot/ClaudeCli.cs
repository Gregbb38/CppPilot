using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    internal sealed class ClaudeCli
    {
        internal const string ExecutableEnvironmentVariable = "CPPPILOT_CLAUDE_PATH";
        internal const int MaximumOutputCharacters = 1_000_000;
        internal const int MaximumErrorCharacters = 128_000;
        private static readonly TimeSpan ControlInitializationTimeout =
            TimeSpan.FromSeconds(15);
        private static readonly object CacheLock = new object();
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(2);
        private static string? cachedExecutable;
        private static DateTime cachedAtUtc;
        private static string? compatibleExecutable;
        private static DateTime compatibleTimestampUtc;

        internal static string? FindInstalledExecutable(bool forceRefresh = false)
        {
            lock (CacheLock)
            {
                if (!forceRefresh && DateTime.UtcNow - cachedAtUtc < CacheDuration)
                {
                    return cachedExecutable;
                }
            }

            var executable = FindInstalledExecutableCore();
            lock (CacheLock)
            {
                cachedExecutable = executable;
                cachedAtUtc = DateTime.UtcNow;
            }
            return executable;
        }

        internal static void ClearCache()
        {
            lock (CacheLock)
            {
                cachedExecutable = null;
                cachedAtUtc = DateTime.MinValue;
                compatibleExecutable = null;
                compatibleTimestampUtc = DateTime.MinValue;
            }
        }

        private static string? FindInstalledExecutableCore()
        {
            var configured = Environment.GetEnvironmentVariable(ExecutableEnvironmentVariable);
            if (IsExecutable(configured))
            {
                return Path.GetFullPath(configured!);
            }

            return FindOnPath(CurrentPath)
                ?? FindKnownInstalledExecutable(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        }

        // Visual Studio keeps the PATH it started with: the user and machine PATH from the
        // registry also show a Claude, or a Node.js for claude.cmd, installed since then.
        internal static string CurrentPath => MergePaths(
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Process),
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User),
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine));

        internal static string MergePaths(params string?[] paths)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var directories = new List<string>();
            foreach (var directory in paths
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .SelectMany(path => path!.Split(new[] { Path.PathSeparator }, StringSplitOptions.RemoveEmptyEntries)))
            {
                var trimmed = directory.Trim();
                if (trimmed.Length > 0 && seen.Add(trimmed.Trim('"').TrimEnd('\\')))
                {
                    directories.Add(trimmed);
                }
            }

            return string.Join(Path.PathSeparator.ToString(), directories);
        }

        internal static string? FindOnPath(string path)
        {
            var names = new[] { "claude.exe", "claude.cmd" };
            foreach (var directory in path
                .Split(new[] { Path.PathSeparator }, StringSplitOptions.RemoveEmptyEntries))
            {
                foreach (var name in names)
                {
                    try
                    {
                        var candidate = Path.Combine(directory.Trim().Trim('"'), name);
                        if (File.Exists(candidate))
                        {
                            return Path.GetFullPath(candidate);
                        }
                    }
                    catch (Exception exception) when (
                        exception is ArgumentException
                        || exception is NotSupportedException
                        || exception is PathTooLongException)
                    {
                    }
                }
            }

            return null;
        }

        internal static string? FindKnownInstalledExecutable(
            string userProfile,
            string localApplicationData,
            string applicationData)
        {
            var candidates = new[]
            {
                Path.Combine(userProfile ?? string.Empty, ".local", "bin", "claude.exe"),
                Path.Combine(userProfile ?? string.Empty, ".local", "bin", "claude.cmd"),
                Path.Combine(localApplicationData ?? string.Empty,
                    "Microsoft", "WinGet", "Links", "claude.exe"),
                Path.Combine(applicationData ?? string.Empty, "npm", "claude.cmd"),
                Path.Combine(applicationData ?? string.Empty, "npm", "claude.exe")
            };
            return candidates.FirstOrDefault(File.Exists);
        }

        internal static async Task<ClaudeCompatibilityResult> CheckCompatibilityAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            var timestamp = File.GetLastWriteTimeUtc(executable);
            lock (CacheLock)
            {
                if (string.Equals(compatibleExecutable, executable, StringComparison.OrdinalIgnoreCase)
                    && compatibleTimestampUtc == timestamp)
                {
                    return new ClaudeCompatibilityResult(Array.Empty<string>());
                }
            }

            var help = await ReadCommandOutputAsync(executable, "--help", cancellationToken);
            var result = ClaudeCompatibility.Evaluate(help);
            if (result.IsSupported)
            {
                lock (CacheLock)
                {
                    compatibleExecutable = executable;
                    compatibleTimestampUtc = timestamp;
                }
            }
            return result;
        }

        internal static string? GetExecutableValidationError(string executable)
        {
            if (!IsExecutable(executable))
            {
                return "The selected Claude CLI executable does not exist or is not claude.exe/claude.cmd.";
            }

            return null;
        }

        internal static ProcessStartInfo CreateStartInfo(
            string executable,
            string arguments,
            string? workingDirectory = null)
        {
            var isCommandFile = string.Equals(
                Path.GetExtension(executable),
                ".cmd",
                StringComparison.OrdinalIgnoreCase);
            var startInfo = new ProcessStartInfo
            {
                FileName = isCommandFile ? Environment.GetEnvironmentVariable("COMSPEC") ?? "cmd.exe" : executable,
                Arguments = isCommandFile
                    ? "/d /s /c \"\"" + executable.Replace("\"", "\"\"") + "\" " + arguments + "\""
                    : arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            if (!string.IsNullOrWhiteSpace(workingDirectory))
            {
                startInfo.WorkingDirectory = workingDirectory;
            }
            startInfo.EnvironmentVariables["PATH"] = CurrentPath;

            return startInfo;
        }

        internal static async Task<string> ReadVersionAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                var token = timeout.Token;
                var startInfo = CreateStartInfo(executable, "--version");
                using (var process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException("Claude CLI could not be started."))
                using (token.Register(() => TryKill(process)))
                {
                    process.StandardInput.Close();
                    var outputTask = ReadBoundedAsync(
                        process.StandardOutput,
                        MaximumErrorCharacters);
                    var errorTask = ReadBoundedAsync(
                        process.StandardError,
                        MaximumErrorCharacters);
                    await Task.Run(() => process.WaitForExit());
                    await Task.WhenAll(outputTask, errorTask);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (token.IsCancellationRequested)
                    {
                        throw new InvalidOperationException(
                            "claude --version did not finish within 10 seconds.");
                    }
                    if (process.ExitCode != 0)
                    {
                        throw new InvalidOperationException(
                            string.IsNullOrWhiteSpace(await errorTask)
                                ? "claude --version failed with exit code " + process.ExitCode + "."
                                : (await errorTask).Trim());
                    }

                    return (await outputTask).Trim();
                }
            }
        }

        private static async Task<string> ReadCommandOutputAsync(
            string executable,
            string arguments,
            CancellationToken cancellationToken)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                var token = timeout.Token;
                var startInfo = CreateStartInfo(executable, arguments);
                using (var process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException("Claude CLI could not be started."))
                using (token.Register(() => TryKill(process)))
                {
                    process.StandardInput.Close();
                    var outputTask = ReadBoundedAsync(
                        process.StandardOutput,
                        MaximumErrorCharacters);
                    var errorTask = ReadBoundedAsync(
                        process.StandardError,
                        MaximumErrorCharacters);
                    await Task.Run(() => process.WaitForExit());
                    await Task.WhenAll(outputTask, errorTask);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (token.IsCancellationRequested)
                    {
                        throw new InvalidOperationException(
                            "claude " + arguments + " did not finish within 10 seconds.");
                    }
                    if (process.ExitCode != 0)
                    {
                        throw new InvalidOperationException(
                            string.IsNullOrWhiteSpace(await errorTask)
                                ? "claude " + arguments + " failed with exit code " + process.ExitCode + "."
                                : (await errorTask).Trim());
                    }
                    return (await outputTask) + Environment.NewLine + (await errorTask);
                }
            }
        }

        internal static async Task<ChatTurnResult> ExecuteAsync(
            string prompt,
            bool allowEdits,
            string emptyOutputMessage,
            string workingDirectory,
            string? model,
            string? sessionId,
            IProgress<string>? progress,
            CancellationToken cancellationToken,
            bool persistSession = true,
            IReadOnlyList<string>? additionalDirectories = null,
            bool allowCommands = false,
            Func<AgentPermissionRequest, CancellationToken, Task<AgentPermissionDecision>>?
                permissionRequested = null,
            string? mcpConfigurationPath = null,
            Func<AgentQuestionRequest, CancellationToken, Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?>>?
                questionRequested = null,
            AgentChatSteering? steering = null)
        {
            var executable = FindInstalledExecutable();
            // Messages sent during the turn go through the stream-json input.
            steering = permissionRequested == null ? null : steering;
            if (executable == null)
            {
                throw new FileNotFoundException(
                    "CppPilot could not find Claude CLI. Install Claude Code, add claude to PATH, "
                        + "or set CPPPILOT_CLAUDE_PATH.");
            }

            var compatibility = await CheckCompatibilityAsync(executable, cancellationToken);
            if (!compatibility.IsSupported)
            {
                throw new InvalidOperationException(compatibility.GetErrorMessage());
            }

            var arguments = CreateArguments(
                allowEdits,
                model,
                sessionId,
                persistSession,
                additionalDirectories,
                allowCommands,
                requestPermissions: permissionRequested != null,
                mcpConfigurationPath: mcpConfigurationPath,
                replayUserMessages: steering != null);

            progress?.Report("Starting Claude...");
            var startInfo = CreateStartInfo(executable, arguments, workingDirectory);
            using (var process = new Process { StartInfo = startInfo })
            using (cancellationToken.Register(() => TryKill(process)))
            {
                try
                {
                    process.Start();
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException(
                        "Unable to start Claude CLI. Install Claude Code, add it to PATH, "
                            + "or set CPPPILOT_CLAUDE_PATH.",
                        exception);
                }

                Func<string, CancellationToken, Task<bool>>? sendDuringTurn = null;
                try
                {
                    var output = new StringBuilder();
                    var operationApprovals = new HashSet<string>(StringComparer.Ordinal);
                    string? startedSessionId = sessionId;
                    var resultReceived = 0;
                    // Claude replays each user message when it takes it in. A message sent too
                    // late for the current turn starts another one: the input stays open for it.
                    var sentMessages = 1;
                    var replayedMessages = 0;
                    var inputClosed = false;
                    var inputGate = GetInputGate(process);
                    sendDuringTurn = async (text, token) =>
                    {
                        await inputGate.WaitAsync(token);
                        try
                        {
                            if (inputClosed)
                            {
                                return false;
                            }
                            Interlocked.Increment(ref sentMessages);
                            await WriteJsonLineCoreAsync(process, CreateUserMessage(text), token);
                            return true;
                        }
                        finally
                        {
                            inputGate.Release();
                        }
                    };
                    if (permissionRequested != null)
                    {
                        startedSessionId = await InitializeControlProtocolAsync(
                            process,
                            output,
                            progress,
                            startedSessionId,
                            cancellationToken);
                    }
                    var outputTask = Task.Run(async () =>
                    {
                        string? line;
                        while ((line = await process.StandardOutput.ReadLineAsync()) != null)
                        {
                            if (await TryHandlePermissionRequestAsync(
                                    line,
                                    process,
                                    permissionRequested,
                                    operationApprovals,
                                    workingDirectory,
                                    cancellationToken,
                                    questionRequested))
                            {
                                continue;
                            }
                            if (steering != null && IsReplayedUserMessage(line))
                            {
                                Interlocked.Increment(ref replayedMessages);
                                continue;
                            }
                            ProcessEvent(line, output, progress, ref startedSessionId);
                            if (IsResultEvent(line))
                            {
                                Interlocked.Exchange(ref resultReceived, 1);
                                await inputGate.WaitAsync();
                                try
                                {
                                    var sent = Volatile.Read(ref sentMessages);
                                    if (steering == null
                                        || sent == 1
                                        || Volatile.Read(ref replayedMessages) >= sent)
                                    {
                                        inputClosed = true;
                                        steering?.Detach(sendDuringTurn!);
                                        process.StandardInput.Close();
                                    }
                                }
                                finally
                                {
                                    inputGate.Release();
                                }
                            }
                        }
                    }, cancellationToken);
                    var errorTask = ReadBoundedAsync(
                        process.StandardError,
                        MaximumErrorCharacters);

                    if (permissionRequested == null)
                    {
                        var bytes = new UTF8Encoding(false).GetBytes(prompt);
                        try
                        {
                            await process.StandardInput.BaseStream.WriteAsync(
                                bytes,
                                0,
                                bytes.Length,
                                cancellationToken);
                            process.StandardInput.Close();
                        }
                        catch (Exception exception) when (
                            (exception is ObjectDisposedException || exception is IOException)
                            && Volatile.Read(ref resultReceived) == 1)
                        {
                            // Claude answered before the end of the prompt was written, and the
                            // output reader already closed its input.
                        }
                    }
                    else
                    {
                        await WriteJsonLineAsync(
                            process,
                            CreateUserMessage(prompt),
                            cancellationToken);
                        steering?.Attach(sendDuringTurn);
                    }
                    var exitTask = Task.Run(() => process.WaitForExit());
                    var firstCompleted = await Task.WhenAny(exitTask, outputTask);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (ReferenceEquals(firstCompleted, outputTask))
                    {
                        // Propagate a permission-handler or protocol failure immediately. Claude
                        // may otherwise remain blocked waiting for a control response forever.
                        await outputTask;
                    }
                    await exitTask;
                    await outputTask;
                    var errorText = (await errorTask).Trim();
                    cancellationToken.ThrowIfCancellationRequested();
                    if (process.ExitCode != 0)
                    {
                        throw new InvalidOperationException(
                            errorText.Length == 0
                                ? "Claude CLI exited with code " + process.ExitCode + "."
                                : CreateActionableError(errorText));
                    }

                    var response = output.ToString().Trim();
                    return new ChatTurnResult(
                        response.Length == 0 ? emptyOutputMessage : response,
                        startedSessionId ?? string.Empty);
                }
                finally
                {
                    if (sendDuringTurn != null)
                    {
                        steering?.Detach(sendDuringTurn);
                    }
                    TryKill(process);
                }
            }
        }

        private static JObject CreateUserMessage(string text)
        {
            return new JObject
            {
                ["type"] = "user",
                ["message"] = new JObject
                {
                    ["role"] = "user",
                    ["content"] = text
                },
                ["parent_tool_use_id"] = JValue.CreateNull(),
                ["session_id"] = "default"
            };
        }

        // CppPilot sends its messages as text; tool results come back as user events too, but
        // with a list of blocks.
        internal static bool IsReplayedUserMessage(string line)
        {
            try
            {
                var value = JObject.Parse(line);
                return string.Equals(value.Value<string>("type"), "user", StringComparison.Ordinal)
                    && value["message"]?["content"]?.Type == JTokenType.String;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        internal static string CreateArguments(
            bool allowEdits,
            string? model,
            string? sessionId,
            bool persistSession = true,
            IReadOnlyList<string>? additionalDirectories = null,
            bool allowCommands = false,
            bool requestPermissions = false,
            string? mcpConfigurationPath = null,
            bool replayUserMessages = false)
        {
            var allowedTools = "Read Glob Grep "
                + "\"Bash(git diff:*)\" \"Bash(git status:*)\" \"Bash(git ls-files:*)\"";
            if (AgentMcpConfiguration.ContainsIntegratedServer(mcpConfigurationPath))
            {
                // The integrated Visual Studio tools are read-only except build_project, which
                // Visual Studio approves itself; a Claude prompt would ask twice for one build.
                allowedTools += " mcp__" + VisualStudioMcpProtocol.ServerName;
            }
            if (allowCommands && !requestPermissions)
            {
                // Chat is an explicit user-directed workflow. Pre-approve command tools because
                // print mode has no interactive permission UI; automated analysis remains on the
                // narrow read-only allow-list above.
                allowedTools += " Bash PowerShell";
            }

            var arguments = "-p --input-format "
                + (requestPermissions ? "stream-json" : "text")
                + " --output-format stream-json --verbose "
                + (requestPermissions
                    ? "--permission-prompt-tool stdio"
                    : "--permission-prompts none")
                + " --permission-mode "
                + (allowEdits
                    ? (requestPermissions ? "manual" : "acceptEdits")
                        + " --allowedTools " + allowedTools
                    : (requestPermissions ? "manual" : "dontAsk")
                        + " --allowedTools " + allowedTools + " "
                        + "--disallowedTools Edit Write NotebookEdit");
            if (replayUserMessages)
            {
                arguments += " --replay-user-messages";
            }
            if (!persistSession)
            {
                arguments += " --no-session-persistence";
            }
            foreach (var directory in additionalDirectories
                ?? Array.Empty<string>())
            {
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    arguments += " --add-dir " + QuoteArgument(directory);
                }
            }
            if (!string.IsNullOrWhiteSpace(model))
            {
                arguments += " --model " + QuoteArgument(model!);
            }
            if (!string.IsNullOrWhiteSpace(sessionId))
            {
                arguments += " --resume " + QuoteArgument(sessionId!);
            }
            return arguments + AgentMcpConfiguration.CreateClaudeArguments(mcpConfigurationPath);
        }

        internal static JObject CreateInitializeRequest()
        {
            return new JObject
            {
                ["type"] = "control_request",
                ["request_id"] = "cpppilot-initialize",
                ["request"] = new JObject
                {
                    ["subtype"] = "initialize",
                    ["hooks"] = JValue.CreateNull()
                }
            };
        }

        private static async Task<string?> InitializeControlProtocolAsync(
            Process process,
            StringBuilder output,
            IProgress<string>? progress,
            string? sessionId,
            CancellationToken cancellationToken)
        {
            await WriteJsonLineAsync(process, CreateInitializeRequest(), cancellationToken);
            while (true)
            {
                var readTask = process.StandardOutput.ReadLineAsync();
                var completed = await Task.WhenAny(
                    readTask,
                    Task.Delay(ControlInitializationTimeout, cancellationToken));
                cancellationToken.ThrowIfCancellationRequested();
                if (!ReferenceEquals(completed, readTask))
                {
                    throw CreatePermissionProtocolException(
                        "the CLI did not acknowledge initialization within 15 seconds");
                }
                var line = await readTask;
                if (line == null)
                {
                    throw CreatePermissionProtocolException(
                        "the CLI closed before acknowledging initialization");
                }

                JObject value;
                try
                {
                    value = JObject.Parse(line);
                }
                catch (JsonException)
                {
                    continue;
                }

                if (!string.Equals(
                        value.Value<string>("type"),
                        "control_response",
                        StringComparison.Ordinal)
                    || !string.Equals(
                        value["response"]?.Value<string>("request_id"),
                        "cpppilot-initialize",
                        StringComparison.Ordinal))
                {
                    ProcessEvent(line, output, progress, ref sessionId);
                    continue;
                }

                if (!string.Equals(
                    value["response"]?.Value<string>("subtype"),
                    "success",
                    StringComparison.Ordinal))
                {
                    throw CreatePermissionProtocolException(
                        value["response"]?.Value<string>("error")
                            ?? "initialization was rejected");
                }

                return sessionId;
            }
        }

        private static async Task<bool> TryHandlePermissionRequestAsync(
            string line,
            Process process,
            Func<AgentPermissionRequest, CancellationToken, Task<AgentPermissionDecision>>?
                permissionRequested,
            ISet<string> operationApprovals,
            string workingDirectory,
            CancellationToken cancellationToken,
            Func<AgentQuestionRequest, CancellationToken, Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?>>?
                questionRequested = null)
        {
            JObject value;
            try
            {
                value = JObject.Parse(line);
            }
            catch (JsonException)
            {
                return false;
            }

            if (!string.Equals(value.Value<string>("type"), "control_request", StringComparison.Ordinal))
            {
                return false;
            }

            var subtype = value["request"]?.Value<string>("subtype");
            if (!string.Equals(subtype, "can_use_tool", StringComparison.Ordinal))
            {
                throw CreatePermissionProtocolException(
                    "unsupported control request '" + (subtype ?? "<missing>") + "'");
            }

            var requestId = value.Value<string>("request_id");
            var request = value["request"] as JObject ?? new JObject();
            var toolName = request.Value<string>("tool_name");
            var input = request["input"] as JObject;
            if (string.IsNullOrWhiteSpace(requestId)
                || string.IsNullOrWhiteSpace(toolName)
                || input == null)
            {
                throw CreatePermissionProtocolException("incomplete can_use_tool request");
            }

            if (string.Equals(toolName, AgentQuestions.ClaudeToolName, StringComparison.Ordinal))
            {
                var answers = questionRequested == null
                    ? null
                    : await questionRequested(AgentQuestions.FromClaude(input), cancellationToken);
                await WriteJsonLineAsync(
                    process,
                    CreateQuestionResponse(
                        requestId!,
                        answers == null ? null : AgentQuestions.CreateClaudeInput(input, answers),
                        questionRequested == null
                            ? AgentQuestions.UnavailableMessage
                            : AgentQuestions.SkippedMessage),
                    cancellationToken);
                return true;
            }

            var exactInput = input.ToString(Formatting.None);
            var operationKey = CreatePermissionOperationKey(toolName!, input);
            var details = input.Value<string>("command")
                ?? input.Value<string>("file_path")
                ?? exactInput;
            var persistentScopeKey = operationKey;
            var persistentScopeDisplay = "this exact request";
            if (AgentPermissionScope.TryCreateProjectFileScope(
                    "Claude",
                    toolName!,
                    input.Value<string>("file_path")
                        ?? input.Value<string>("notebook_path")
                        ?? string.Empty,
                    workingDirectory,
                    out var fileScopeKey,
                    out var fileScopeDisplay))
            {
                persistentScopeKey = fileScopeKey;
                persistentScopeDisplay = fileScopeDisplay;
            }
            else if (AgentPermissionScope.TryCreateShellToolScope(
                "Claude", toolName!, out var shellScopeKey, out var shellScopeDisplay))
            {
                persistentScopeKey = shellScopeKey;
                persistentScopeDisplay = shellScopeDisplay;
            }
            else if (AgentPermissionScope.TryCreateNamedToolScope(
                "Claude", toolName!, out var toolScopeKey, out var toolScopeDisplay))
            {
                persistentScopeKey = toolScopeKey;
                persistentScopeDisplay = toolScopeDisplay;
            }
            var operationScopeKey = persistentScopeKey;
            AgentPermissionDecision decision;
            if (operationApprovals.Contains(operationScopeKey))
            {
                decision = AgentPermissionDecision.AllowOnce;
            }
            else if (permissionRequested == null)
            {
                decision = AgentPermissionDecision.Deny;
            }
            else
            {
                decision = await permissionRequested(
                    new AgentPermissionRequest(
                        "Claude",
                        "use " + toolName,
                        exactInput,
                        operationKey,
                        workingDirectory,
                        request.Value<string>("description")
                            ?? request.Value<string>("reason"),
                        details,
                        operationScopeKey,
                        persistentScopeKey,
                        persistentScopeDisplay),
                    cancellationToken);
            }

            if (decision == AgentPermissionDecision.AllowForOperation)
            {
                operationApprovals.Add(operationScopeKey);
            }

            var permissionResponse = CreatePermissionResponse(
                requestId!,
                input,
                decision);
            await WriteJsonLineAsync(process, permissionResponse, cancellationToken);
            return true;
        }

        internal static JObject CreatePermissionResponse(
            string requestId,
            JObject input,
            AgentPermissionDecision decision)
        {
            if (string.IsNullOrWhiteSpace(requestId) || input == null)
            {
                throw CreatePermissionProtocolException("invalid permission response data");
            }
            var allow = decision != AgentPermissionDecision.Deny;
            return new JObject
            {
                ["type"] = "control_response",
                ["response"] = new JObject
                {
                    ["subtype"] = "success",
                    ["request_id"] = requestId,
                    ["response"] = allow
                        ? new JObject
                        {
                            ["behavior"] = "allow",
                            ["updatedInput"] = input.DeepClone()
                        }
                        : new JObject
                        {
                            ["behavior"] = "deny",
                            ["message"] = "Permission denied by the user in CppPilot."
                        }
                }
            };
        }

        // The answers go back as the tool's input; without them, Claude is told to go on alone.
        internal static JObject CreateQuestionResponse(
            string requestId,
            JObject? answeredInput,
            string declinedMessage)
        {
            return new JObject
            {
                ["type"] = "control_response",
                ["response"] = new JObject
                {
                    ["subtype"] = "success",
                    ["request_id"] = requestId,
                    ["response"] = answeredInput != null
                        ? new JObject
                        {
                            ["behavior"] = "allow",
                            ["updatedInput"] = answeredInput
                        }
                        : new JObject
                        {
                            ["behavior"] = "deny",
                            ["message"] = declinedMessage
                        }
                }
            };
        }

        internal static string CreatePermissionOperationKey(string toolName, JObject input)
        {
            if (string.IsNullOrWhiteSpace(toolName) || input == null)
            {
                throw CreatePermissionProtocolException("invalid permission scope");
            }
            return "Claude:" + toolName.Trim() + ":" + input.ToString(Formatting.None);
        }

        private static InvalidOperationException CreatePermissionProtocolException(string detail)
        {
            return new InvalidOperationException(
                "Claude's permission protocol is not compatible with this CppPilot version ("
                    + detail
                    + "). Update Claude Code and CppPilot, then try again.");
        }

        private static bool IsResultEvent(string line)
        {
            try
            {
                return string.Equals(
                    JObject.Parse(line).Value<string>("type"),
                    "result",
                    StringComparison.Ordinal);
            }
            catch (JsonException)
            {
                return false;
            }
        }

        // Permission answers and messages sent during the turn share Claude's input.
        private static readonly ConditionalWeakTable<Process, SemaphoreSlim> InputGates =
            new ConditionalWeakTable<Process, SemaphoreSlim>();

        private static SemaphoreSlim GetInputGate(Process process) =>
            InputGates.GetValue(process, _ => new SemaphoreSlim(1, 1));

        private static async Task WriteJsonLineAsync(
            Process process,
            JObject value,
            CancellationToken cancellationToken)
        {
            var gate = GetInputGate(process);
            await gate.WaitAsync(cancellationToken);
            try
            {
                await WriteJsonLineCoreAsync(process, value, cancellationToken);
            }
            finally
            {
                gate.Release();
            }
        }

        private static async Task WriteJsonLineCoreAsync(
            Process process,
            JObject value,
            CancellationToken cancellationToken)
        {
            var bytes = new UTF8Encoding(false).GetBytes(
                value.ToString(Formatting.None) + "\n");
            await process.StandardInput.BaseStream.WriteAsync(
                bytes,
                0,
                bytes.Length,
                cancellationToken);
            await process.StandardInput.BaseStream.FlushAsync(cancellationToken);
        }

        internal static async Task<string> ReadBoundedAsync(
            StreamReader reader,
            int maximumCharacters)
        {
            var value = new StringBuilder(Math.Min(maximumCharacters, 4096));
            var buffer = new char[4096];
            int read;
            while ((read = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
            {
                var remaining = maximumCharacters - value.Length;
                if (remaining > 0)
                {
                    value.Append(buffer, 0, Math.Min(read, remaining));
                }
            }
            return value.ToString();
        }

        internal static string CreateActionableError(string error)
        {
            if (error.IndexOf("not logged in", StringComparison.OrdinalIgnoreCase) >= 0
                || error.IndexOf("authentication", StringComparison.OrdinalIgnoreCase) >= 0
                || error.IndexOf("unauthorized", StringComparison.OrdinalIgnoreCase) >= 0
                || error.IndexOf("api key", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Claude CLI is not authenticated. Run claude in a terminal, complete "
                    + "the sign-in flow, and try again.\n\n" + error;
            }
            return error;
        }

        internal static void ProcessEvent(
            string line,
            StringBuilder output,
            IProgress<string>? progress,
            ref string? sessionId)
        {
            JObject value;
            try
            {
                value = JObject.Parse(line);
            }
            catch (JsonException)
            {
                return;
            }

            sessionId = value.Value<string>("session_id") ?? sessionId;
            var type = value.Value<string>("type");
            if (string.Equals(type, "system", StringComparison.Ordinal)
                && string.Equals(value.Value<string>("subtype"), "init", StringComparison.Ordinal))
            {
                var model = value.Value<string>("model");
                if (!string.IsNullOrWhiteSpace(model))
                {
                    progress?.Report("Claude model: " + model + ".");
                }
                return;
            }

            if (string.Equals(type, "assistant", StringComparison.Ordinal))
            {
                foreach (var block in value["message"]?["content"] as JArray ?? new JArray())
                {
                    if (string.Equals(block.Value<string>("type"), "tool_use", StringComparison.Ordinal))
                    {
                        progress?.Report(DescribeToolUse(block));
                    }
                }
                return;
            }

            if (!string.Equals(type, "result", StringComparison.Ordinal))
            {
                return;
            }

            if (value.Value<bool?>("is_error") == true)
            {
                throw new InvalidOperationException(CreateActionableError(
                    value.Value<string>("result") ?? "Claude reported an error."));
            }

            // A message sent at the end of a turn gets a second answer after the first.
            var result = value.Value<string>("result") ?? string.Empty;
            if (output.Length > 0 && result.Length > 0)
            {
                output.Append("\n\n");
            }
            output.Append(result);
            if (output.Length > MaximumOutputCharacters)
            {
                output.Remove(0, output.Length - MaximumOutputCharacters);
            }
        }

        internal static string DescribeToolUse(JToken block)
        {
            var name = NormalizeActivityDetail(block.Value<string>("name"));
            if (name.Length == 0)
            {
                name = "a tool";
            }
            var input = block["input"] as JObject;
            string? detail = null;
            if (input != null)
            {
                if (string.Equals(name, "Bash", StringComparison.OrdinalIgnoreCase))
                {
                    detail = input.Value<string>("command");
                }
                else if (string.Equals(name, "Read", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "Write", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "Edit", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "MultiEdit", StringComparison.OrdinalIgnoreCase))
                {
                    detail = input.Value<string>("file_path");
                }
                else if (string.Equals(name, "Grep", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "Glob", StringComparison.OrdinalIgnoreCase))
                {
                    var pattern = input.Value<string>("pattern");
                    var path = input.Value<string>("path");
                    detail = string.IsNullOrWhiteSpace(pattern)
                        ? path
                        : string.IsNullOrWhiteSpace(path)
                            ? pattern
                            : pattern + " in " + path;
                }
                else if (string.Equals(name, "Skill", StringComparison.OrdinalIgnoreCase))
                {
                    detail = input.Value<string>("skill");
                }
                else
                {
                    detail = input.Value<string>("description")
                        ?? input.Value<string>("file_path");
                }
            }

            var summary = NormalizeActivityDetail(detail);
            return summary.Length == 0
                ? "Claude is using " + name + "..."
                : "Claude is using " + name + ": " + summary;
        }

        private static string NormalizeActivityDetail(string? detail)
        {
            if (string.IsNullOrWhiteSpace(detail))
            {
                return string.Empty;
            }

            const int maximumLength = 180;
            var normalized = new StringBuilder(Math.Min(detail!.Length, maximumLength));
            var previousWasSpace = false;
            foreach (var character in detail)
            {
                if (char.IsWhiteSpace(character) || char.IsControl(character))
                {
                    if (!previousWasSpace && normalized.Length > 0)
                    {
                        normalized.Append(' ');
                    }
                    previousWasSpace = true;
                }
                else
                {
                    normalized.Append(character);
                    previousWasSpace = false;
                }

                if (normalized.Length >= maximumLength)
                {
                    return normalized.ToString().TrimEnd() + "...";
                }
            }

            return normalized.ToString().TrimEnd();
        }

        private static bool IsExecutable(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return false;
            }

            var name = Path.GetFileName(path);
            return string.Equals(name, "claude.exe", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "claude.cmd", StringComparison.OrdinalIgnoreCase);
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static void TryKill(Process process) => AgentProcessTree.Kill(process);
    }
}
