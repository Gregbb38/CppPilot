using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CppPilot.Tests
{
    // Stand-in for codex.exe and claude.exe, started through codex.cmd and claude.cmd by the
    // AI CLI contract tests. It speaks the same protocols CppPilot uses in Visual Studio (Codex
    // app-server over WebSocket, Claude stream-json with a control handshake), records each
    // request in the file named by CPPPILOT_FAKE_CLI_LOG, and answers with fixed output.
    internal static class FakeAgentCli
    {
        internal const string LogVariable = "CPPPILOT_FAKE_CLI_LOG";
        internal const string ModeVariable = "CPPPILOT_FAKE_CLI_MODE";
        internal const string SignedOutMode = "signed-out";
        internal const string IncompatibleMode = "incompatible";
        internal const string OutdatedProtocolMode = "outdated-protocol";
        internal const string ApprovalMode = "approval";
        internal const string FailedTurnMode = "failed-turn";
        // Fails like a used-up ChatGPT plan, unless CppPilot Cloud provides the model.
        internal const string UsageLimitMode = "usage-limit";
        // Fails like CppPilot Cloud refusing a free plan whose monthly allowance is used up.
        internal const string CloudQuotaMode = "cloud-quota";
        internal const string InterruptedTurnMode = "interrupted-turn";
        internal const string UnresponsiveMode = "unresponsive";
        internal const string EmptyResponseMode = "empty-response";
        private const string WebSocketGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

        internal static int Run(string cli)
        {
            var marker = "--fake-cli " + cli;
            var commandLine = Environment.CommandLine;
            var start = commandLine.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
            var arguments = commandLine.Substring(start).Trim();
            try
            {
                return cli == "codex" ? RunCodex(arguments) : RunClaude(arguments);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("Fake " + cli + " failed: " + exception);
                return 3;
            }
        }

        private static int RunCodex(string arguments)
        {
            var mode = Environment.GetEnvironmentVariable(ModeVariable) ?? string.Empty;
            switch (arguments)
            {
                case "login status":
                    // Signed out until the test's sign-in handler creates the marker file.
                    return mode == SignedOutMode
                        && !File.Exists(Environment.GetEnvironmentVariable(LogVariable) + ".signed-in")
                        ? 1
                        : 0;
                case "app-server --help":
                    // This stand-in has no codex exec at all: CppPilot must not depend on it.
                    Console.WriteLine(mode == IncompatibleMode ? "serve over stdio" : "--listen");
                    return 0;
            }

            const string listen = "app-server --listen ws://127.0.0.1:";
            var argv = Environment.GetCommandLineArgs().Skip(3).ToArray();
            var serverIndex = Array.IndexOf(argv, "app-server");
            var mcpOverrides = new List<string>();
            var providerOverrides = new List<string>();
            for (var index = 0; index < serverIndex; index += 2)
            {
                if (argv[index] != "-c" || index + 1 >= serverIndex)
                {
                    throw new ArgumentException("Unexpected fake Codex configuration override.");
                }
                if (argv[index + 1].StartsWith("mcp_servers.", StringComparison.Ordinal))
                {
                    mcpOverrides.Add(argv[index + 1]);
                }
                else if (argv[index + 1].StartsWith("model_provider", StringComparison.Ordinal)
                    || argv[index + 1].StartsWith("windows.sandbox=", StringComparison.Ordinal))
                {
                    providerOverrides.Add(argv[index + 1]);
                }
                else
                {
                    throw new ArgumentException("Unexpected fake Codex configuration override.");
                }
            }
            // CppPilot Cloud passes its provider on the command line and its token in the environment.
            if (providerOverrides.Count > 0)
            {
                mcpOverrides.Add("provider=" + string.Join(";", providerOverrides)
                    + " token=" + Environment.GetEnvironmentVariable("CPPPILOT_CLOUD_TOKEN")
                    + " home=" + Environment.GetEnvironmentVariable("CODEX_HOME"));
            }
            var listenIndex = arguments.IndexOf(listen, StringComparison.Ordinal);
            if (serverIndex < 0 || listenIndex < 0)
            {
                Record("codex", arguments, string.Empty);
                Console.Error.WriteLine("Unexpected Codex invocation: " + arguments);
                return 2;
            }

            var port = int.Parse(arguments.Substring(listenIndex + listen.Length).TrimEnd('/'));
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            try
            {
                using (var client = AcceptWithTimeout(listener))
                using (var stream = client.GetStream())
                {
                    AcceptWebSocket(stream);
                    ServeAppServer(stream, mcpOverrides);
                }
            }
            finally
            {
                listener.Stop();
            }

            return 0;
        }

        private static TcpClient AcceptWithTimeout(TcpListener listener)
        {
            var accept = listener.AcceptTcpClientAsync();
            if (!accept.Wait(TimeSpan.FromSeconds(30)))
            {
                throw new TimeoutException("CppPilot did not connect to the fake app-server.");
            }

            var client = accept.Result;
            client.ReceiveTimeout = 30_000;
            return client;
        }

        private static void ServeAppServer(Stream stream, IReadOnlyList<string> mcpOverrides)
        {
            var mode = Environment.GetEnvironmentVariable(ModeVariable) ?? string.Empty;
            string? thread = null;
            var cwd = string.Empty;
            while (true)
            {
                var text = ReadMessage(stream);
                if (text == null)
                {
                    return;
                }

                var message = JObject.Parse(text);
                var id = message["id"];
                var method = message.Value<string>("method");
                var parameters = message["params"] as JObject ?? new JObject();
                switch (method)
                {
                    case "initialize":
                        Send(stream, new JObject { ["id"] = id, ["result"] = new JObject() });
                        break;
                    case "thread/start" when mode == OutdatedProtocolMode:
                        Send(stream, new JObject
                        {
                            ["id"] = id,
                            ["error"] = new JObject
                            {
                                ["code"] = -32602,
                                ["message"] = "unknown field `approvalsReviewer`"
                            }
                        });
                        break;
                    case "thread/start":
                    case "thread/resume":
                        cwd = parameters.Value<string>("cwd") ?? string.Empty;
                        thread = method
                            + " sandbox=" + parameters.Value<string>("sandbox")
                            + " approvalPolicy=" + parameters.Value<string>("approvalPolicy")
                            + " approvalsReviewer=" + parameters.Value<string>("approvalsReviewer")
                            + " ephemeral=" + Describe(parameters["ephemeral"])
                            + " threadId=" + Describe(parameters["threadId"])
                            + " model=" + Describe(parameters["model"])
                            + " cwd=" + parameters.Value<string>("cwd");
                        Send(stream, new JObject
                        {
                            ["id"] = id,
                            ["result"] = new JObject
                            {
                                ["thread"] = new JObject
                                {
                                    ["id"] = parameters.Value<string>("threadId") ?? "codex-thread"
                                }
                            }
                        });
                        break;
                    case "turn/start":
                        var input = parameters["input"] as JArray ?? new JArray();
                        var prompt = string.Join("\n", input
                            .Where(item => item.Value<string>("type") == "text")
                            .Select(item => item.Value<string>("text")));
                        var images = input
                            .Where(item => item.Value<string>("type") == "localImage")
                            .Select(item => item.Value<string>("path"))
                            .ToArray();
                        Record(
                            "codex",
                            "app-server " + thread
                                + (mcpOverrides.Count == 0 ? string.Empty
                                    : " mcp=" + new JArray(mcpOverrides).ToString(Formatting.None))
                                + (images.Length == 0 ? string.Empty : " images=" + string.Join(";", images)),
                            prompt);
                        Send(stream, new JObject
                        {
                            ["id"] = id,
                            ["result"] = new JObject
                            {
                                ["turn"] = new JObject { ["id"] = "turn-1", ["status"] = "inProgress" }
                            }
                        });
                        if (mode == UnresponsiveMode)
                        {
                            // Never finish the turn; CppPilot must cancel and close the socket.
                            continue;
                        }

                        var reply = "codex response";
                        if (mode == ApprovalMode)
                        {
                            reply += " (decision: " + RequestApproval(stream, cwd) + ")";
                        }

                        if (mode != EmptyResponseMode)
                        {
                            // Like Codex: a progress note, then the answer streamed in parts.
                            SendAgentMessage(stream, "msg-note", "I'll inspect the code first.", "I'll inspect the code first.");
                            SendAgentMessage(stream, "msg-answer", reply.Substring(0, 5), null);
                            SendAgentMessage(stream, "msg-answer", reply.Substring(5), reply);
                        }
                        var limited = mode == UsageLimitMode
                            && !mcpOverrides.Any(item => item.StartsWith("provider=", StringComparison.Ordinal));
                        var quota = mode == CloudQuotaMode;
                        var turn = new JObject
                        {
                            ["id"] = "turn-1",
                            ["status"] = mode == FailedTurnMode || limited || quota
                                ? "failed"
                                : mode == InterruptedTurnMode ? "interrupted" : "completed"
                        };
                        if (mode == FailedTurnMode || limited || quota)
                        {
                            turn["error"] = new JObject
                            {
                                ["message"] = quota
                                    ? "unexpected status 402 Payment Required: The monthly CppPilot Cloud allowance of the free plan is used up. "
                                        + "Upgrade from CppPilot Home > CppPilot Cloud in Visual Studio, or wait for the next month., "
                                        + "url: http://127.0.0.1:5080/v1/responses"
                                    : limited
                                    ? "You've hit your usage limit. Try again later."
                                    : "The model is overloaded."
                            };
                        }

                        Send(stream, new JObject
                        {
                            ["method"] = "turn/completed",
                            ["params"] = new JObject { ["turn"] = turn }
                        });
                        break;
                }
            }
        }

        // Streams one part of an agent message, then completes it when completedText is given.
        private static void SendAgentMessage(Stream stream, string itemId, string delta, string? completedText)
        {
            Send(stream, new JObject
            {
                ["method"] = "item/agentMessage/delta",
                ["params"] = new JObject { ["itemId"] = itemId, ["delta"] = delta }
            });
            if (completedText != null)
            {
                Send(stream, new JObject
                {
                    ["method"] = "item/completed",
                    ["params"] = new JObject
                    {
                        ["item"] = new JObject { ["type"] = "agentMessage", ["id"] = itemId, ["text"] = completedText }
                    }
                });
            }
        }

        // Asks CppPilot to approve a command, as Codex does mid-turn, and returns its decision.
        private static string RequestApproval(Stream stream, string cwd)
        {
            Send(stream, new JObject
            {
                ["id"] = 100,
                ["method"] = "item/commandExecution/requestApproval",
                ["params"] = new JObject
                {
                    ["command"] = "dotnet test",
                    ["cwd"] = cwd,
                    ["reason"] = "verify the fix",
                    ["itemId"] = "item-1",
                    ["turnId"] = "turn-1",
                    ["startedAtMs"] = 1
                }
            });
            while (true)
            {
                var text = ReadMessage(stream) ?? throw new EndOfStreamException("No approval answer.");
                var message = JObject.Parse(text);
                if (message.Value<int?>("id") == 100 && message["result"] != null)
                {
                    return message["result"]!.Value<string>("decision") ?? "(none)";
                }
            }
        }

        private static int RunClaude(string arguments)
        {
            if (arguments == "--help")
            {
                Console.WriteLine("--print --input-format text --output-format text json stream-json "
                    + "--resume --model --permission-mode dontAsk acceptEdits manual "
                    + "--permission-prompts none --permission-prompt-tool stdio --add-dir "
                    + "--no-session-persistence --allowedTools --disallowedTools");
                return 0;
            }

            var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false))
            {
                AutoFlush = true,
                NewLine = "\n"
            };
            string prompt;
            if (arguments.Contains("--input-format stream-json"))
            {
                var initialize = JObject.Parse(input.ReadLine() ?? "{}");
                output.WriteLine(new JObject
                {
                    ["type"] = "control_response",
                    ["response"] = new JObject
                    {
                        ["subtype"] = "success",
                        ["request_id"] = initialize.Value<string>("request_id")
                    }
                }.ToString(Formatting.None));
                var user = JObject.Parse(input.ReadLine() ?? "{}");
                prompt = user["message"]?.Value<string>("content") ?? string.Empty;
            }
            else
            {
                prompt = input.ReadToEnd();
            }

            Record("claude", arguments, prompt);
            output.WriteLine("{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"claude-session\",\"model\":\"sonnet\"}");
            var result = Environment.GetEnvironmentVariable(ModeVariable) == EmptyResponseMode
                ? string.Empty
                : "claude response";
            output.WriteLine(new JObject
            {
                ["type"] = "result",
                ["subtype"] = "success",
                ["is_error"] = false,
                ["result"] = result,
                ["session_id"] = "claude-session"
            }.ToString(Formatting.None));
            return 0;
        }

        private static string Describe(JToken? token)
        {
            return token == null || token.Type == JTokenType.Null
                ? "-"
                : token.Type == JTokenType.Boolean
                    ? (token.Value<bool>() ? "true" : "false")
                    : token.ToString();
        }

        private static void Record(string cli, string arguments, string prompt)
        {
            var log = Environment.GetEnvironmentVariable(LogVariable);
            if (string.IsNullOrEmpty(log))
            {
                return;
            }

            File.AppendAllText(
                log,
                "===CALL " + cli + " " + arguments + "\n" + prompt.Replace("\r\n", "\n") + "\n===END\n",
                new UTF8Encoding(false));
        }

        private static void AcceptWebSocket(Stream stream)
        {
            var request = new StringBuilder();
            while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                var next = stream.ReadByte();
                if (next < 0)
                {
                    throw new EndOfStreamException("The WebSocket handshake ended early.");
                }

                request.Append((char)next);
            }

            var key = request.ToString()
                .Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split(new[] { ':' }, 2))
                .First(parts => parts.Length == 2
                    && parts[0].Trim().Equals("Sec-WebSocket-Key", StringComparison.OrdinalIgnoreCase))[1]
                .Trim();
            string accept;
            using (var sha1 = SHA1.Create())
            {
                accept = Convert.ToBase64String(sha1.ComputeHash(Encoding.ASCII.GetBytes(key + WebSocketGuid)));
            }

            var response = Encoding.ASCII.GetBytes(
                "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
                    + "Sec-WebSocket-Accept: " + accept + "\r\n\r\n");
            stream.Write(response, 0, response.Length);
        }

        private static string? ReadMessage(Stream stream)
        {
            var payload = new List<byte>();
            while (true)
            {
                var header = ReadExactly(stream, 2);
                if (header == null)
                {
                    return null;
                }

                var final = (header[0] & 0x80) != 0;
                var opcode = header[0] & 0x0F;
                long length = header[1] & 0x7F;
                if (length == 126)
                {
                    var extended = ReadExactly(stream, 2)!;
                    length = (extended[0] << 8) | extended[1];
                }
                else if (length == 127)
                {
                    var extended = ReadExactly(stream, 8)!;
                    length = 0;
                    foreach (var value in extended)
                    {
                        length = (length << 8) | value;
                    }
                }

                var mask = (header[1] & 0x80) != 0 ? ReadExactly(stream, 4)! : null;
                var data = ReadExactly(stream, (int)length) ?? Array.Empty<byte>();
                if (mask != null)
                {
                    for (var index = 0; index < data.Length; index++)
                    {
                        data[index] ^= mask[index % 4];
                    }
                }

                if (opcode == 8)
                {
                    return null;
                }

                if (opcode == 9 || opcode == 10)
                {
                    continue;
                }

                payload.AddRange(data);
                if (final)
                {
                    return Encoding.UTF8.GetString(payload.ToArray());
                }
            }
        }

        private static byte[]? ReadExactly(Stream stream, int count)
        {
            var buffer = new byte[count];
            var read = 0;
            while (read < count)
            {
                int chunk;
                try
                {
                    chunk = stream.Read(buffer, read, count - read);
                }
                catch (IOException)
                {
                    return null;
                }

                if (chunk == 0)
                {
                    return null;
                }

                read += chunk;
            }

            return buffer;
        }

        private static void Send(Stream stream, JObject message)
        {
            var data = Encoding.UTF8.GetBytes(message.ToString(Formatting.None));
            var header = new List<byte> { 0x81 };
            if (data.Length < 126)
            {
                header.Add((byte)data.Length);
            }
            else if (data.Length <= ushort.MaxValue)
            {
                header.Add(126);
                header.Add((byte)(data.Length >> 8));
                header.Add((byte)data.Length);
            }
            else
            {
                header.Add(127);
                for (var shift = 56; shift >= 0; shift -= 8)
                {
                    header.Add((byte)((long)data.Length >> shift));
                }
            }

            stream.Write(header.ToArray(), 0, header.Count);
            stream.Write(data, 0, data.Length);
            stream.Flush();
        }
    }
}
