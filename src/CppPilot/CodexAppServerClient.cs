using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    // The text of the latest agent message in a turn. A message with another item ID replaces
    // the current one, which is returned so it can be reported as progress. Without item IDs,
    // as in older Codex versions, all text is kept in order.
    internal sealed class AgentMessageBuffer
    {
        private readonly StringBuilder text = new StringBuilder();
        private string? itemId;

        public string Text => text.ToString();

        // Returns the previous message when this delta starts a new one.
        internal string? Append(string? deltaItemId, string delta)
        {
            var previous = StartItem(deltaItemId);
            var remaining = CodexAppServerClient.MaximumResponseCharacters - text.Length;
            if (remaining > 0 && !string.IsNullOrEmpty(delta))
            {
                text.Append(delta, 0, Math.Min(delta.Length, remaining));
            }

            return previous;
        }

        // The completed text is authoritative for its message. Returns the previous message
        // when the completed one was never streamed.
        internal string? Complete(string? completedItemId, string? completedText)
        {
            var previous = StartItem(completedItemId);
            if (completedText != null)
            {
                text.Clear();
                text.Append(completedText, 0, Math.Min(
                    completedText.Length,
                    CodexAppServerClient.MaximumResponseCharacters));
            }

            return previous;
        }

        private string? StartItem(string? nextItemId)
        {
            if (string.IsNullOrEmpty(nextItemId)
                || string.Equals(nextItemId, itemId, StringComparison.Ordinal))
            {
                return null;
            }

            var previous = itemId == null ? null : text.ToString();
            itemId = nextItemId;
            text.Clear();
            return previous;
        }
    }

    internal sealed class CodexAppServerTurnResult
    {
        public CodexAppServerTurnResult(string response, string threadId)
        {
            Response = response;
            ThreadId = threadId;
        }

        public string Response { get; }

        public string ThreadId { get; }
    }

    internal static class CodexAppServerClient
    {
        private const int MaximumMessageCharacters = 2_000_000;
        internal const int MaximumResponseCharacters = 1_000_000;

        internal static async Task<CodexAppServerTurnResult> ExecuteAsync(
            string executable,
            string prompt,
            string sandbox,
            string workingDirectory,
            string? model,
            string? sessionId,
            IReadOnlyList<string> imagePaths,
            bool persistSession,
            Func<AgentPermissionRequest, CancellationToken, Task<AgentPermissionDecision>>
                permissionRequested,
            IProgress<string>? progress,
            CancellationToken cancellationToken,
            string? mcpConfigurationPath = null,
            CppPilotCloudSettings? cloud = null,
            Func<AgentQuestionRequest, CancellationToken, Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?>>? questionRequested = null,
            AgentChatSteering? steering = null)
        {
            var port = ReserveLoopbackPort();
            var endpoint = new Uri("ws://127.0.0.1:" + port + "/");
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = AgentMcpConfiguration.CreateCodexArguments(mcpConfigurationPath)
                    + (cloud?.CreateCodexArguments(chat: persistSession) ?? string.Empty)
                    // Outside Plan mode, Codex asks its questions only with this feature on.
                    + (questionRequested != null ? " -c features.default_mode_request_user_input=true" : string.Empty)
                    + " app-server --listen " + endpoint.AbsoluteUri.TrimEnd('/'),
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            var executableDirectory = Path.GetDirectoryName(executable);
            if (!string.IsNullOrWhiteSpace(executableDirectory))
            {
                startInfo.EnvironmentVariables["PATH"] = executableDirectory + Path.PathSeparator
                    + (startInfo.EnvironmentVariables["PATH"] ?? string.Empty);
            }
            cloud?.ApplyEnvironment(startInfo.EnvironmentVariables);

            using (var process = new Process { StartInfo = startInfo })
            using (cancellationToken.Register(() => TryKill(process)))
            {
                if (!process.Start())
                {
                    throw new InvalidOperationException("Codex app-server could not be started.");
                }

                var outputTask = DrainAsync(process.StandardOutput);
                var errorTask = DrainAsync(process.StandardError);
                ClientWebSocket? socket = null;
                // Connecting and starting the thread must not wait forever on a CLI blocked by an
                // update, a sign-in, or the network. The turn itself may legitimately run long.
                var startup = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                startup.CancelAfter(AgentProcessTree.StartupTimeout);
                try
                {
                    var approvedForOperation = new HashSet<string>(StringComparer.Ordinal);
                    var itemDetails = new Dictionary<string, string>(StringComparer.Ordinal);
                    long requestId = 1;
                    string threadId;
                    try
                    {
                        socket = await ConnectAsync(endpoint, process, startup.Token);

                        await SendAsync(
                            socket,
                            CreateInitializeRequest(requestId),
                            startup.Token);
                        await ReceiveResponseAsync(
                            socket,
                            requestId++,
                            permissionRequested,
                            approvedForOperation,
                            progress,
                            null,
                            workingDirectory,
                            itemDetails,
                            startup.Token,
                            questionRequested);
                        await SendAsync(socket, new JObject
                        {
                            ["method"] = "initialized"
                        }, startup.Token);

                        var threadMethod = string.IsNullOrWhiteSpace(sessionId)
                            ? "thread/start"
                            : "thread/resume";
                        var threadParameters = new JObject
                        {
                            ["cwd"] = workingDirectory,
                            ["approvalPolicy"] = "on-request",
                            ["approvalsReviewer"] = "user",
                            ["sandbox"] = sandbox,
                            ["model"] = string.IsNullOrWhiteSpace(model)
                                ? JValue.CreateNull()
                                : new JValue(model)
                        };
                        if (string.IsNullOrWhiteSpace(sessionId))
                        {
                            threadParameters["ephemeral"] = !persistSession;
                        }
                        else
                        {
                            threadParameters["threadId"] = sessionId;
                        }

                        await SendAsync(socket, new JObject
                        {
                            ["id"] = requestId,
                            ["method"] = threadMethod,
                            ["params"] = threadParameters
                        }, startup.Token);
                        var threadResponse = await ReceiveResponseAsync(
                            socket,
                            requestId++,
                            permissionRequested,
                            approvedForOperation,
                            progress,
                            null,
                            workingDirectory,
                            itemDetails,
                            startup.Token,
                            questionRequested);
                        threadId = threadResponse["result"]?["thread"]?.Value<string>("id")
                            ?? sessionId
                            ?? throw new InvalidOperationException(
                                "Codex app-server did not return a thread identifier.");
                    }
                    catch (Exception exception) when (startup.IsCancellationRequested
                        && !cancellationToken.IsCancellationRequested
                        && (exception is OperationCanceledException || exception is WebSocketException))
                    {
                        throw AgentProcessTree.CreateStartupTimeoutException("Codex CLI", "starting its app-server");
                    }

                    var input = new JArray
                    {
                        new JObject
                        {
                            ["type"] = "text",
                            ["text"] = prompt
                        }
                    };
                    foreach (var imagePath in imagePaths.Where(path => !string.IsNullOrWhiteSpace(path)))
                    {
                        input.Add(new JObject
                        {
                            ["type"] = "localImage",
                            ["path"] = imagePath
                        });
                    }

                    await SendAsync(socket, new JObject
                    {
                        ["id"] = requestId,
                        ["method"] = "turn/start",
                        ["params"] = new JObject
                        {
                            ["threadId"] = threadId,
                            ["input"] = input
                        }
                    }, cancellationToken);
                    var response = new AgentMessageBuffer();
                    var turnStarted = await ReceiveResponseAsync(
                        socket,
                        requestId,
                        permissionRequested,
                        approvedForOperation,
                        progress,
                        response,
                        workingDirectory,
                        itemDetails,
                        cancellationToken,
                        questionRequested);

                    // Messages sent during the turn join it through turn/steer; Codex answers each
                    // request on this socket, read by the loop below.
                    var turnId = turnStarted["result"]?["turn"]?.Value<string>("id");
                    var steerRequests = new ConcurrentDictionary<long, TaskCompletionSource<bool>>();
                    var nextSteerId = 1_000_000L;
                    Func<string, CancellationToken, Task<bool>>? sendDuringTurn = null;
                    // Questions Codex asks without waiting are answered by a message in the turn.
                    var questionsCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    var pendingQuestions = new List<Task>();
                    if (!string.IsNullOrWhiteSpace(turnId))
                    {
                        sendDuringTurn = async (text, token) =>
                        {
                            var id = Interlocked.Increment(ref nextSteerId);
                            var accepted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                            steerRequests[id] = accepted;
                            await SendAsync(socket, CreateSteerRequest(id, threadId, turnId!, text), token);
                            using (token.Register(() => accepted.TrySetCanceled()))
                            {
                                return await accepted.Task;
                            }
                        };
                        steering?.Attach(sendDuringTurn);
                    }

                    try
                    {
                        while (true)
                        {
                            var message = await ReceiveAsync(socket, cancellationToken);
                            if (message["method"] == null && message["id"]?.Type == JTokenType.Integer
                                && steerRequests.TryRemove(message["id"]!.Value<long>(), out var steer))
                            {
                                if (message["error"] != null)
                                {
                                    CppPilotLog.Info("Codex did not take the message sent during its turn: "
                                        + message["error"]!.ToString(Formatting.None));
                                }
                                steer.TrySetResult(message["error"] == null);
                                continue;
                            }
                            if (message["method"] != null && message["id"] != null)
                            {
                                await HandleServerRequestAsync(
                                    socket,
                                    message,
                                    permissionRequested,
                                    approvedForOperation,
                                    workingDirectory,
                                    itemDetails,
                                    cancellationToken,
                                    progress,
                                    questionRequested);
                                continue;
                            }

                            ProcessNotification(message, response, progress, itemDetails);
                            var asyncQuestions = questionRequested != null && sendDuringTurn != null
                                ? AgentQuestions.FromCodexAsync(message)
                                : null;
                            if (asyncQuestions != null)
                            {
                                pendingQuestions.Add(AnswerAsyncQuestionsAsync(
                                    asyncQuestions,
                                    questionRequested!,
                                    sendDuringTurn!,
                                    questionsCancellation.Token));
                            }
                            if (string.Equals(
                                    message.Value<string>("method"),
                                    "turn/completed",
                                    StringComparison.Ordinal))
                            {
                                var turn = message["params"]?["turn"];
                                var status = turn?.Value<string>("status");
                                if (string.Equals(status, "failed", StringComparison.Ordinal))
                                {
                                    throw new InvalidOperationException(
                                        turn?["error"]?.Value<string>("message")
                                            ?? "Codex app-server reported a failed turn.");
                                }
                                if (string.Equals(status, "interrupted", StringComparison.Ordinal))
                                {
                                    throw new OperationCanceledException(
                                        "The Codex operation was interrupted.",
                                        cancellationToken);
                                }
                                break;
                            }
                        }
                    }
                    finally
                    {
                        if (sendDuringTurn != null)
                        {
                            steering?.Detach(sendDuringTurn);
                        }
                        questionsCancellation.Cancel();
                        foreach (var steer in steerRequests.Values)
                        {
                            steer.TrySetResult(false);
                        }
                        await Task.WhenAll(pendingQuestions);
                        questionsCancellation.Dispose();
                    }

                    return new CodexAppServerTurnResult(response.Text.Trim(), threadId);
                }
                finally
                {
                    startup.Dispose();
                    if (socket != null)
                    {
                        socket.Dispose();
                    }
                    TryKill(process);
                    await AgentProcessTree.WhenDrainedAsync(outputTask, errorTask);
                }
            }
        }

        private static async Task DrainAsync(StreamReader reader)
        {
            var buffer = new char[4096];
            while (await reader.ReadAsync(buffer, 0, buffer.Length) > 0)
            {
                // app-server communicates over WebSocket. Its redirected console streams are
                // drained only to prevent the child process from blocking; retaining them would
                // allow a verbose long-running session to grow CppPilot's memory without bound.
            }
        }

        // Shows the questions in the chat and sends the answers, or the skip, back into the turn.
        // When the turn ends first, the questions are withdrawn.
        internal static async Task AnswerAsyncQuestionsAsync(
            AgentQuestionRequest request,
            Func<AgentQuestionRequest, CancellationToken, Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?>> questionRequested,
            Func<string, CancellationToken, Task<bool>> sendDuringTurn,
            CancellationToken cancellationToken)
        {
            try
            {
                var answers = await questionRequested(request, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!await sendDuringTurn(AgentQuestions.CreateCodexAsyncAnswer(request, answers), cancellationToken))
                {
                    CppPilotLog.Info("Codex did not take the answers to its questions.");
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not answer the questions of Codex.", exception);
            }
        }

        internal static JObject CreateSteerRequest(long requestId, string threadId, string turnId, string text)
        {
            return new JObject
            {
                ["id"] = requestId,
                ["method"] = "turn/steer",
                ["params"] = new JObject
                {
                    ["threadId"] = threadId,
                    ["expectedTurnId"] = turnId,
                    ["input"] = new JArray
                    {
                        new JObject
                        {
                            ["type"] = "text",
                            ["text"] = text
                        }
                    }
                }
            };
        }

        internal static JObject CreateInitializeRequest(long requestId)
        {
            return new JObject
            {
                ["id"] = requestId,
                ["method"] = "initialize",
                ["params"] = new JObject
                {
                    ["clientInfo"] = new JObject
                    {
                        ["name"] = "cpppilot",
                        ["title"] = "CppPilot",
                        ["version"] = typeof(CodexAppServerClient).Assembly
                            .GetName().Version?.ToString(3) ?? "unknown"
                    },
                    ["capabilities"] = new JObject
                    {
                        ["experimentalApi"] = true
                    }
                }
            };
        }

        // "Method not found" and "invalid params" mean this Codex version predates a request
        // CppPilot sends. Other errors, such as an unknown thread, are reported as returned.
        internal static InvalidOperationException CreateRequestException(JToken? error)
        {
            var details = (error as JObject)?.Value<string>("message")
                ?? "Codex app-server request failed.";
            var code = (error as JObject)?["code"]?.Type == JTokenType.Integer
                ? error!["code"]!.Value<long>()
                : 0;
            return code == -32601 || code == -32602
                ? new InvalidOperationException(
                    "This Codex CLI version does not support a request CppPilot uses. "
                        + "Update Codex CLI and try again. Details: " + details)
                : new InvalidOperationException(details);
        }

        private static async Task<JObject> ReceiveResponseAsync(
            ClientWebSocket socket,
            long expectedId,
            Func<AgentPermissionRequest, CancellationToken, Task<AgentPermissionDecision>>
                permissionRequested,
            ISet<string> approvedForOperation,
            IProgress<string>? progress,
            AgentMessageBuffer? response,
            string workingDirectory,
            IDictionary<string, string> itemDetails,
            CancellationToken cancellationToken,
            Func<AgentQuestionRequest, CancellationToken, Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?>>? questionRequested = null)
        {
            while (true)
            {
                var message = await ReceiveAsync(socket, cancellationToken);
                if (message["method"] != null && message["id"] != null)
                {
                    await HandleServerRequestAsync(
                        socket,
                        message,
                        permissionRequested,
                        approvedForOperation,
                        workingDirectory,
                        itemDetails,
                        cancellationToken,
                        progress,
                        questionRequested);
                    continue;
                }

                if (message["id"] != null
                    && string.Equals(
                        message["id"]!.ToString(Formatting.None),
                        expectedId.ToString(),
                        StringComparison.Ordinal))
                {
                    if (message["error"] != null)
                    {
                        throw CreateRequestException(message["error"]);
                    }
                    return message;
                }

                ProcessNotification(message, response, progress, itemDetails);
            }
        }

        internal static async Task HandleServerRequestAsync(
            ClientWebSocket socket,
            JObject request,
            Func<AgentPermissionRequest, CancellationToken, Task<AgentPermissionDecision>>
                permissionRequested,
            ISet<string> approvedForOperation,
            string workingDirectory,
            IDictionary<string, string> itemDetails,
            CancellationToken cancellationToken,
            IProgress<string>? progress = null,
            Func<AgentQuestionRequest, CancellationToken, Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?>>? questionRequested = null)
        {
            var response = await CreateServerResponseAsync(
                request,
                permissionRequested,
                approvedForOperation,
                workingDirectory,
                cancellationToken,
                itemDetails,
                progress,
                questionRequested);
            await SendAsync(socket, response, cancellationToken);
        }

        internal static async Task<JObject> CreateServerResponseAsync(
            JObject request,
            Func<AgentPermissionRequest, CancellationToken, Task<AgentPermissionDecision>>
                permissionRequested,
            ISet<string> approvedForOperation,
            string workingDirectory,
            CancellationToken cancellationToken,
            IDictionary<string, string>? itemDetails = null,
            IProgress<string>? progress = null,
            Func<AgentQuestionRequest, CancellationToken, Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?>>? questionRequested = null)
        {
            var method = request.Value<string>("method") ?? string.Empty;
            var parameters = request["params"] as JObject ?? new JObject();
            var response = new JObject { ["id"] = request["id"]?.DeepClone() };
            if (string.Equals(method, "item/commandExecution/requestApproval", StringComparison.Ordinal))
            {
                var command = parameters.Value<string>("command") ?? string.Empty;
                var key = CreateOperationKey("Codex:command:", parameters);
                var persistentScopeKey = key;
                var persistentScopeDisplay = "this exact request";
                if (AgentPermissionScope.TryCreateReadOnlyGitScope(
                    "Codex",
                    command,
                    out var gitScopeKey,
                    out var gitScopeDisplay))
                {
                    persistentScopeKey = gitScopeKey;
                    persistentScopeDisplay = gitScopeDisplay;
                }
                else if (AgentPermissionScope.TryCreateReadOnlyProjectFileScope(
                    "Codex", command, GetWorkingDirectory(parameters, workingDirectory),
                    out var inspectionScopeKey, out var inspectionScopeDisplay))
                {
                    persistentScopeKey = inspectionScopeKey;
                    persistentScopeDisplay = inspectionScopeDisplay;
                }
                else if (AgentPermissionScope.TryCreateExecutableScope(
                    "Codex",
                    command,
                    out var executableScopeKey,
                    out var executableDisplay))
                {
                    persistentScopeKey = executableScopeKey;
                    persistentScopeDisplay = executableDisplay;
                }
                var decision = await RequestDecisionAsync(
                    permissionRequested,
                    approvedForOperation,
                    new AgentPermissionRequest(
                        "Codex",
                        "run a command",
                        parameters.ToString(Formatting.None),
                        key,
                        GetWorkingDirectory(parameters, workingDirectory),
                        GetReason(parameters),
                        command,
                        persistentScopeKey,
                        persistentScopeKey,
                        persistentScopeDisplay),
                    cancellationToken);
                response["result"] = new JObject
                {
                    ["decision"] = ToCodexDecision(decision)
                };
            }
            else if (string.Equals(method, "item/fileChange/requestApproval", StringComparison.Ordinal))
            {
                var root = parameters.Value<string>("grantRoot") ?? string.Empty;
                var itemId = parameters.Value<string>("itemId") ?? string.Empty;
                var affectedFiles = itemDetails != null
                    && itemDetails.TryGetValue(itemId, out var capturedFiles)
                        ? capturedFiles
                        : string.Empty;
                var exactDetails = parameters.ToString(Formatting.None);
                if (!string.IsNullOrWhiteSpace(affectedFiles))
                {
                    exactDetails += Environment.NewLine + Environment.NewLine
                        + "Affected files:" + Environment.NewLine + affectedFiles;
                }
                var fileWorkingDirectory = GetWorkingDirectory(parameters, workingDirectory);
                var fileOperationKey = CreateOperationKey("Codex:file:", parameters);
                var fileScopeKey = fileOperationKey;
                var fileScopeDisplay = "this exact request";
                if (AgentPermissionScope.TryCreateProjectFileScope(
                    "Codex", "Write",
                    string.IsNullOrWhiteSpace(root) ? fileWorkingDirectory : root,
                    fileWorkingDirectory,
                    out var projectFileScopeKey, out var projectFileScopeDisplay))
                {
                    fileScopeKey = projectFileScopeKey;
                    fileScopeDisplay = projectFileScopeDisplay;
                }
                var decision = await RequestDecisionAsync(
                    permissionRequested,
                    approvedForOperation,
                    new AgentPermissionRequest(
                        "Codex",
                        "change files",
                        exactDetails,
                        fileOperationKey,
                        fileWorkingDirectory,
                        GetReason(parameters),
                        string.IsNullOrWhiteSpace(affectedFiles) ? root : affectedFiles,
                        fileScopeKey,
                        fileScopeKey,
                        fileScopeDisplay),
                    cancellationToken);
                response["result"] = new JObject
                {
                    ["decision"] = decision == AgentPermissionDecision.AllowForOperation
                        ? "acceptForSession"
                        : ToCodexDecision(decision)
                };
            }
            else if (string.Equals(method, "mcpServer/elicitation/request", StringComparison.Ordinal)
                && IsMcpToolApproval(parameters))
            {
                // Codex asks before an external MCP tool call through an elicitation without fields.
                var serverName = parameters.Value<string>("serverName") ?? string.Empty;
                var meta = (JObject)parameters["_meta"]!;
                var toolName = McpToolNamePattern.Match(parameters.Value<string>("message") ?? string.Empty);
                var details = (parameters.Value<string>("message") ?? string.Empty)
                    + Environment.NewLine + Environment.NewLine
                    + (meta["tool_params"]?.ToString(Formatting.Indented) ?? "{}");
                var key = CreateOperationKey("Codex:mcp:", parameters);
                var scopeKey = key;
                var scopeDisplay = "this exact request";
                if (toolName.Success && AgentPermissionScope.TryCreateNamedToolScope(
                    "Codex", "mcp__" + serverName + "__" + toolName.Groups[1].Value,
                    out var toolScopeKey, out var toolScopeDisplay))
                {
                    scopeKey = toolScopeKey;
                    scopeDisplay = toolScopeDisplay;
                }
                var decision = await RequestDecisionAsync(
                    permissionRequested,
                    approvedForOperation,
                    new AgentPermissionRequest(
                        "Codex",
                        "use an MCP tool",
                        details,
                        key,
                        workingDirectory,
                        meta.Value<string>("tool_description"),
                        toolName.Success ? serverName + " / " + toolName.Groups[1].Value : serverName,
                        scopeKey,
                        scopeKey,
                        scopeDisplay),
                    cancellationToken);
                // CppPilot keeps "always" grants itself; Codex's persist options would change its own config.
                response["result"] = decision == AgentPermissionDecision.Deny
                    ? new JObject { ["action"] = "decline", ["content"] = JValue.CreateNull() }
                    : new JObject { ["action"] = "accept", ["content"] = new JObject() };
            }
            else if (string.Equals(method, "mcpServer/elicitation/request", StringComparison.Ordinal))
            {
                // Structured forms and URL authentication are completed in the provider CLI.
                // Declining leaves the turn usable rather than treating this as a protocol error.
                progress?.Report(CppPilotLocalizer.Text(
                    "An MCP server requested additional input. Complete its setup in the CLI and retry."));
                response["result"] = new JObject
                {
                    ["action"] = "decline",
                    ["content"] = JValue.CreateNull()
                };
            }
            else if (string.Equals(method, AgentQuestions.CodexMethod, StringComparison.Ordinal))
            {
                // Without an answer, Codex goes on with its own judgment.
                response["result"] = AgentQuestions.CreateCodexResult(questionRequested == null
                    ? null
                    : await questionRequested(AgentQuestions.FromCodex(parameters), cancellationToken));
            }
            else if (string.Equals(method, "item/permissions/requestApproval", StringComparison.Ordinal))
            {
                var requested = parameters["permissions"] as JObject ?? new JObject();
                var key = CreateOperationKey("Codex:permissions:", parameters);
                var decision = await RequestDecisionAsync(
                    permissionRequested,
                    approvedForOperation,
                    new AgentPermissionRequest(
                        "Codex",
                        "use additional permissions",
                        requested.ToString(Formatting.None),
                        key,
                        GetWorkingDirectory(parameters, workingDirectory),
                        GetReason(parameters),
                        operationScopeKey: key),
                    cancellationToken);
                response["result"] = new JObject
                {
                    ["permissions"] = decision == AgentPermissionDecision.Deny
                        ? new JObject()
                        : requested.DeepClone(),
                    ["scope"] = "turn"
                };
            }
            else
            {
                throw CreatePermissionProtocolException(
                    "unsupported server request '" + (method.Length == 0 ? "<missing>" : method) + "'");
            }
            return response;
        }

        private static async Task<AgentPermissionDecision> RequestDecisionAsync(
            Func<AgentPermissionRequest, CancellationToken, Task<AgentPermissionDecision>> handler,
            ISet<string> approvedForOperation,
            AgentPermissionRequest request,
            CancellationToken cancellationToken)
        {
            if (approvedForOperation.Contains(request.OperationScopeKey))
            {
                return AgentPermissionDecision.AllowOnce;
            }
            var decision = await handler(request, cancellationToken);
            if (decision == AgentPermissionDecision.AllowForOperation)
            {
                approvedForOperation.Add(request.OperationScopeKey);
            }
            return decision;
        }

        internal static string ToCodexDecision(AgentPermissionDecision decision)
        {
            switch (decision)
            {
                case AgentPermissionDecision.AllowOnce:
                    return "accept";
                case AgentPermissionDecision.AllowForOperation:
                    return "accept";
                case AgentPermissionDecision.AlwaysAllowForProject:
                    return "accept";
                default:
                    return "decline";
            }
        }

        private static string? GetReason(JObject parameters)
        {
            var reason = parameters.Value<string>("reason");
            return string.IsNullOrWhiteSpace(reason) ? null : reason!.Trim();
        }

        private static string GetWorkingDirectory(JObject parameters, string fallback)
        {
            var requestedDirectory = parameters.Value<string>("cwd");
            return string.IsNullOrWhiteSpace(requestedDirectory)
                ? fallback
                : requestedDirectory!.Trim();
        }

        private static readonly Regex McpToolNamePattern = new Regex("tool \"([^\"]+)\"");

        // A tool-call approval carries Codex's approval kind and an empty form; anything else
        // is a real form or URL that CppPilot cannot display.
        internal static bool IsMcpToolApproval(JObject parameters)
        {
            var schema = parameters["requestedSchema"] as JObject;
            return string.Equals(parameters.Value<string>("mode"), "form", StringComparison.Ordinal)
                && parameters["_meta"] is JObject meta
                && string.Equals(meta.Value<string>("codex_approval_kind"), "mcp_tool_call", StringComparison.Ordinal)
                && (schema == null || !(schema["properties"] is JObject properties) || !properties.HasValues);
        }

        internal static string CreateOperationKey(string prefix, JObject parameters)
        {
            var stable = (JObject)parameters.DeepClone();
            foreach (var transportField in new[]
            {
                "approvalId", "itemId", "startedAtMs", "threadId", "turnId"
            })
            {
                stable.Remove(transportField);
            }
            return prefix + stable.ToString(Formatting.None);
        }

        private static InvalidOperationException CreatePermissionProtocolException(string detail)
        {
            return new InvalidOperationException(
                "Codex app-server's permission protocol is not compatible with this CppPilot "
                    + "version (" + detail + "). Update Codex CLI and CppPilot, then try again.");
        }

        internal static void ProcessNotification(
            JObject message,
            AgentMessageBuffer? response,
            IProgress<string>? progress,
            IDictionary<string, string>? itemDetails = null)
        {
            var method = message.Value<string>("method");
            if (string.Equals(method, "item/agentMessage/delta", StringComparison.Ordinal))
            {
                ReportCommentary(
                    progress,
                    response?.Append(
                        message["params"]?.Value<string>("itemId"),
                        message["params"]?.Value<string>("delta") ?? string.Empty));
                return;
            }
            if (string.Equals(method, "item/completed", StringComparison.Ordinal))
            {
                var item = message["params"]?["item"];
                if (string.Equals(item?.Value<string>("type"), "agentMessage", StringComparison.Ordinal))
                {
                    ReportCommentary(
                        progress,
                        response?.Complete(item?.Value<string>("id"), item?.Value<string>("text")));
                }
                return;
            }
            if (string.Equals(method, "item/started", StringComparison.Ordinal))
            {
                var item = message["params"]?["item"];
                if (string.Equals(item?.Value<string>("type"), "commandExecution", StringComparison.Ordinal))
                {
                    var commandToken = item?["command"];
                    var command = commandToken?.Type == JTokenType.String
                        ? commandToken.Value<string>()
                        : commandToken is JArray parts
                            ? string.Join(" ", parts
                                .Where(part => part.Type == JTokenType.String)
                                .Select(part => part.Value<string>()))
                            : string.Empty;
                    progress?.Report(CodexCli.GetCommandActivityStatus(command ?? string.Empty));
                }
                if (string.Equals(item?.Value<string>("type"), "fileChange", StringComparison.Ordinal))
                {
                    CaptureFileChangeDetails(item, itemDetails);
                }
                return;
            }
            if (string.Equals(method, "item/updated", StringComparison.Ordinal))
            {
                var item = message["params"]?["item"];
                if (string.Equals(item?.Value<string>("type"), "fileChange", StringComparison.Ordinal))
                {
                    CaptureFileChangeDetails(item, itemDetails);
                }
            }
        }

        // Codex sends short progress notes as agent messages before its final answer. They
        // belong in the activity log, not in front of the answer.
        private static void ReportCommentary(IProgress<string>? progress, string? commentary)
        {
            var line = string.Join(
                " ",
                (commentary ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (progress == null || line.Length == 0)
            {
                return;
            }

            const int maximumLength = 240;
            progress.Report(line.Length <= maximumLength
                ? line
                : line.Substring(0, maximumLength).TrimEnd() + "...");
        }

        private static void CaptureFileChangeDetails(
            JToken? item,
            IDictionary<string, string>? itemDetails)
        {
            var itemId = item?.Value<string>("id");
            if (itemDetails == null || string.IsNullOrWhiteSpace(itemId))
            {
                return;
            }
            var paths = (item?["changes"] as JArray ?? new JArray())
                .Select(change => change.Value<string>("path"))
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(100)
                .ToArray();
            if (paths.Length > 0)
            {
                itemDetails[itemId!] = string.Join(Environment.NewLine, paths);
            }
        }

        private static async Task<ClientWebSocket> ConnectAsync(
            Uri endpoint,
            Process process,
            CancellationToken cancellationToken)
        {
            Exception? lastError = null;
            for (var attempt = 0; attempt < 30; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (process.HasExited)
                {
                    throw new InvalidOperationException(
                        "Codex app-server exited before accepting a connection.");
                }
                var socket = new ClientWebSocket();
                try
                {
                    await socket.ConnectAsync(endpoint, cancellationToken);
                    return socket;
                }
                catch (Exception exception) when (
                    exception is WebSocketException || exception is IOException)
                {
                    lastError = exception;
                    socket.Dispose();
                    await Task.Delay(100, cancellationToken);
                }
            }
            throw new InvalidOperationException(
                "CppPilot could not connect to Codex app-server.",
                lastError);
        }

        // A WebSocket sends one message at a time: permission answers and messages sent during
        // the turn may overlap.
        private static readonly ConditionalWeakTable<ClientWebSocket, SemaphoreSlim> SendGates =
            new ConditionalWeakTable<ClientWebSocket, SemaphoreSlim>();

        private static async Task SendAsync(
            ClientWebSocket socket,
            JObject message,
            CancellationToken cancellationToken)
        {
            var bytes = new UTF8Encoding(false).GetBytes(message.ToString(Formatting.None));
            var gate = SendGates.GetValue(socket, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken);
            try
            {
                await socket.SendAsync(
                    new ArraySegment<byte>(bytes),
                    WebSocketMessageType.Text,
                    endOfMessage: true,
                    cancellationToken);
            }
            finally
            {
                gate.Release();
            }
        }

        private static async Task<JObject> ReceiveAsync(
            ClientWebSocket socket,
            CancellationToken cancellationToken)
        {
            var buffer = new byte[16 * 1024];
            using (var stream = new MemoryStream())
            {
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(
                        new ArraySegment<byte>(buffer),
                        cancellationToken);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        throw new EndOfStreamException("Codex app-server closed the connection.");
                    }
                    await stream.WriteAsync(
                        buffer,
                        0,
                        result.Count,
                        cancellationToken);
                    if (stream.Length > MaximumMessageCharacters * 4L)
                    {
                        throw new InvalidOperationException(
                            "Codex app-server returned an unexpectedly large message.");
                    }
                }
                while (!result.EndOfMessage);

                var json = Encoding.UTF8.GetString(stream.ToArray());
                try
                {
                    return JObject.Parse(json);
                }
                catch (JsonException exception)
                {
                    throw new InvalidOperationException(
                        "Codex app-server's permission protocol returned invalid JSON. "
                            + "Update Codex CLI and CppPilot, then try again.",
                        exception);
                }
            }
        }

        private static int ReserveLoopbackPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                return ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                listener.Stop();
            }
        }

        private static void TryKill(Process process) => AgentProcessTree.Kill(process);
    }
}
