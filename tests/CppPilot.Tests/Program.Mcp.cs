using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static ArgumentException ExpectMcpArgumentError(Action action)
        {
            try { action(); }
            catch (ArgumentException exception) { return exception; }
            throw new InvalidOperationException("Invalid MCP input was accepted.");
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "The synchronous console regression runner has no UI synchronization context.")]
        private static void McpConfigurationReachesBothCliProcesses()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                var path = Path.Combine(work, "mcp settings.json");
                File.WriteAllText(path, "{\"mcpServers\":{\"docs\":{\"type\":\"http\",\"url\":\"https://example.com/mcp\"}}}");
                cli.McpConfigurationPathProvider = () => path;
                foreach (var provider in new[] { AgentCliProvider.Codex, AgentCliProvider.Claude })
                {
                    cli.ProviderProvider = () => provider;
                    using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                    {
                        cli.ExplainAsync("MCP-EXPLAIN", work, null, timeout.Token).GetAwaiter().GetResult();
                        var first = readCalls().Single();
                        var chat = cli.ChatAsync("MCP-CHAT", null, Array.Empty<string>(), work,
                            null, timeout.Token).GetAwaiter().GetResult();
                        var second = readCalls().Single();
                        cli.ChatAsync("MCP-RESUME", chat.SessionId, Array.Empty<string>(), work,
                            null, timeout.Token).GetAwaiter().GetResult();
                        var third = readCalls().Single();
                        foreach (var call in new[] { first, second, third })
                        {
                            if (provider == AgentCliProvider.Codex)
                            {
                                var marker = call.Arguments.IndexOf(" mcp=", StringComparison.Ordinal);
                                Assert(marker >= 0, "Codex lost MCP configuration before starting its process.");
                                var overrides = JArray.Parse(call.Arguments.Substring(marker + 5));
                                Assert(overrides.Count == 1, "Codex duplicated MCP overrides.");
                                AssertEqual("mcp_servers.docs={\"url\" = \"https://example.com/mcp\"}",
                                    overrides[0].Value<string>()!, "Codex's process received a corrupted MCP override.");
                            }
                            else
                            {
                                var args = ParseMcpCommandLine(call.Arguments);
                                var marker = Array.IndexOf(args, "--mcp-config");
                                Assert(marker >= 0 && marker + 1 < args.Length, "Claude lost its MCP configuration flag.");
                                AssertEqual("<WORK>\\mcp settings.json", args[marker + 1],
                                    "Claude's process received a corrupted MCP path.");
                                Assert(!args.Contains("--strict-mcp-config"),
                                    "CppPilot disabled Claude's existing MCP configuration.");
                            }
                        }
                        Assert(third.Arguments.Contains(provider == AgentCliProvider.Codex
                                ? "thread/resume" : "--resume"), "The MCP test did not resume its chat.");
                    }
                }
            });
        }

        private static void McpConfigurationReloadsChangesAndRejectsDeletedFiles()
        {
            var directory = CreateTestDirectory();
            try
            {
                var path = Path.Combine(directory, "mcp.json");
                File.WriteAllText(path, "{\"mcpServers\":{\"docs\":{\"type\":\"http\",\"url\":\"https://example.com/first\"}}}");
                Assert(AgentMcpConfiguration.CreateCodexArguments(path).Contains("example.com/first"),
                    "The initial MCP configuration was not loaded.");
                File.WriteAllText(path, "{\"mcpServers\":{\"docs\":{\"type\":\"http\",\"url\":\"https://example.com/second\"}}}");
                var updated = AgentMcpConfiguration.CreateCodexArguments(path);
                Assert(updated.Contains("example.com/second") && !updated.Contains("example.com/first"),
                    "Codex used a cached MCP configuration after the file changed.");
                File.WriteAllText(path, "{\"mcpServers\":{\"docs\":{\"type\":\"http\",\"url\":false}}}");
                ExpectMcpArgumentError(() => AgentMcpConfiguration.CreateCodexArguments(path));
                ExpectMcpArgumentError(() => AgentMcpConfiguration.CreateClaudeArguments(path));
                File.Delete(path);
                ExpectMcpArgumentError(() => AgentMcpConfiguration.CreateCodexArguments(path));
                ExpectMcpArgumentError(() => AgentMcpConfiguration.CreateClaudeArguments(path));
            }
            finally { DeleteTestDirectory(directory); }
        }

        private static void McpOversizedCommandLineDoesNotOverwriteSavedSettings()
        {
            var directory = CreateTestDirectory();
            try
            {
                var valid = Path.Combine(directory, "valid.json");
                File.WriteAllText(valid, "{\"mcpServers\":{}}");
                var large = Path.Combine(directory, "large.json");
                File.WriteAllText(large, new JObject
                {
                    ["mcpServers"] = new JObject
                    {
                        ["local"] = new JObject { ["command"] = "server", ["args"] = new JArray(new string('x', 29000)) }
                    }
                }.ToString());
                Assert(new FileInfo(large).Length < 65536, "The fixture exceeds the file size limit.");
                AgentMcpConfiguration.Load(large);
                var error = ExpectMcpArgumentError(() => AgentMcpConfiguration.CreateCodexArguments(large));
                Assert(error.Message.Contains("command line"), "Oversized arguments were rejected for the wrong reason.");
                var preferences = Path.Combine(directory, "preferences.json");
                var store = new CppPilotPreferencesStore(preferences);
                store.SetUiLanguage("fr");
                store.SetMcpConfigurationPath(valid);
                var before = File.ReadAllText(preferences);
                ExpectMcpArgumentError(() => store.SetMcpConfigurationPath(large));
                AssertEqual(before, File.ReadAllText(preferences), "An invalid MCP update changed saved preferences.");
                AssertEqual(valid, store.GetMcpConfigurationPath(), "An invalid MCP update erased the previous file path.");
            }
            finally { DeleteTestDirectory(directory); }
        }

        private static void McpClaudeRejectsShellExpansionInFilePaths()
        {
            var directory = CreateTestDirectory();
            try
            {
                foreach (var name in new[] { "mcp%TOKEN%.json", "mcp!TOKEN!.json" })
                {
                    var path = Path.Combine(directory, name);
                    File.WriteAllText(path, "{\"mcpServers\":{}}");
                    AgentMcpConfiguration.Load(path);
                    var error = ExpectMcpArgumentError(() => AgentMcpConfiguration.CreateClaudeArguments(path));
                    Assert(error.Message.Contains("file path"), "A shell expansion path failed for the wrong reason.");
                }
            }
            finally { DeleteTestDirectory(directory); }
        }

        private static void McpHttpUrlValidationRequiresHttpOrHttps()
        {
            var directory = CreateTestDirectory();
            try
            {
                var path = Path.Combine(directory, "mcp.json");
                foreach (var url in new[] { "file:///private", "ftp://example.com", "/relative", " " })
                {
                    File.WriteAllText(path, new JObject
                    {
                        ["mcpServers"] = new JObject { ["docs"] = new JObject { ["type"] = "http", ["url"] = url } }
                    }.ToString());
                    ExpectMcpArgumentError(() => AgentMcpConfiguration.Load(path));
                }
                foreach (var url in new[] { "http://127.0.0.1:8123/mcp", "https://example.com/mcp" })
                {
                    File.WriteAllText(path, new JObject
                    {
                        ["mcpServers"] = new JObject { ["docs"] = new JObject { ["type"] = "http", ["url"] = url } }
                    }.ToString());
                    AssertEqual(url, AgentMcpConfiguration.Load(path)["mcpServers"]!["docs"]!.Value<string>("url")!,
                        "A supported MCP URL was rejected or modified.");
                }
            }
            finally { DeleteTestDirectory(directory); }
        }

        [DllImport("shell32.dll", SetLastError = true)]
        private static extern IntPtr CommandLineToArgvW(
            [MarshalAs(UnmanagedType.LPWStr)] string commandLine, out int argumentCount);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        private static string[] ParseMcpCommandLine(string arguments)
        {
            var pointer = CommandLineToArgvW("cli.exe " + arguments, out var count);
            if (pointer == IntPtr.Zero)
            {
                throw new InvalidOperationException("Windows could not parse the test command line.");
            }
            try
            {
                var parsed = new string[count - 1];
                for (var index = 1; index < count; index++)
                {
                    parsed[index - 1] = Marshal.PtrToStringUni(
                        Marshal.ReadIntPtr(pointer, index * IntPtr.Size))!;
                }
                return parsed;
            }
            finally
            {
                LocalFree(pointer);
            }
        }

        private static void McpConfigurationMapsBothTransports()
        {
            var directory = CreateTestDirectory();
            try
            {
                var path = Path.Combine(directory, "mcp config.json");
                File.WriteAllText(path, @"{
                    ""mcpServers"": {
                        ""local-tools"": { ""command"": ""C:\\Program Files\\MCP\\server.exe"",
                            ""args"": [""--label"", ""a \""quoted\"" value"", ""C:\\data\\""],
                            ""env"": { ""TOKEN"": ""test-value"" } },
                        ""docs"": { ""type"": ""http"", ""url"": ""https://example.com/mcp"",
                            ""headers"": { ""X-Test"": ""value"" } }
                    }
                }");
                var arguments = ParseMcpCommandLine(AgentMcpConfiguration.CreateCodexArguments(path));
                Assert(arguments.Length == 4 && arguments[0] == "-c" && arguments[2] == "-c",
                    "MCP overrides were split by Windows command-line parsing.");
                AssertEqual(@"mcp_servers.local-tools={""command"" = ""C:\\Program Files\\MCP\\server.exe"", ""args"" = [""--label"", ""a \""quoted\"" value"", ""C:\\data\\""], ""env"" = {""TOKEN"" = ""test-value""}}",
                    arguments[1], "STDIO TOML lost paths, quotes, arguments, or environment variables.");
                AssertEqual("mcp_servers.docs={\"url\" = \"https://example.com/mcp\", \"http_headers\" = {\"X-Test\" = \"value\"}}",
                    arguments[3], "HTTP headers were not mapped to Codex's field name.");
                var claude = ParseMcpCommandLine(AgentMcpConfiguration.CreateClaudeArguments(path));
                AssertEqual("--mcp-config", claude[0], "Claude did not receive its MCP flag.");
                AssertEqual(path, claude[1], "Claude lost the path containing spaces.");
                var fullClaude = ClaudeCli.CreateArguments(false, null, null,
                    requestPermissions: true, mcpConfigurationPath: path);
                Assert(fullClaude.Contains("--mcp-config") && fullClaude.Contains("--permission-mode manual")
                        && !fullClaude.Contains("mcp__") && !fullClaude.Contains("test-value"),
                    "MCP configuration changed approvals or put credentials on Claude's command line.");
                Assert(!AgentMcpConfiguration.CreateCodexArguments(path).Contains("default_tools_approval_mode"),
                    "External MCP servers lost Codex's own approval prompts.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        // Codex and Claude must not hold back the integrated tools with their own approval, which
        // CppPilot cannot show: build_project is approved by Visual Studio itself.
        private static void IntegratedMcpToolsAreNotBlockedByProviderApprovals()
        {
            var directory = CreateTestDirectory();
            try
            {
                var external = Path.Combine(directory, "external.json");
                File.WriteAllText(external, "{\"mcpServers\":{\"docs\":{\"type\":\"http\",\"url\":\"https://example.com/mcp\"}}}");
                using (var host = new VisualStudioMcpHost(McpReadStubAsync, directory))
                {
                    var path = host.GetConfigurationPath(external, true);
                    var codex = ParseMcpCommandLine(AgentMcpConfiguration.CreateCodexArguments(path));
                    var integrated = codex.Single(argument => argument.StartsWith("mcp_servers." + VisualStudioMcpProtocol.ServerName + "=", StringComparison.Ordinal));
                    var docs = codex.Single(argument => argument.StartsWith("mcp_servers.docs=", StringComparison.Ordinal));
                    Assert(integrated.Contains("\"default_tools_approval_mode\" = \"approve\"")
                            && !docs.Contains("default_tools_approval_mode"),
                        "Codex approval was changed for the wrong MCP servers.");
                    foreach (var requestPermissions in new[] { true, false })
                    {
                        var claude = ClaudeCli.CreateArguments(false, null, null,
                            requestPermissions: requestPermissions, mcpConfigurationPath: path);
                        Assert(claude.Contains(" mcp__" + VisualStudioMcpProtocol.ServerName + " ")
                                && !claude.Contains("mcp__docs"),
                            "Claude does not allow exactly the integrated Visual Studio tools.");
                    }
                }
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        private static void McpConfigurationRejectsInvalidInputWithoutExposingSecrets()
        {
            var directory = CreateTestDirectory();
            try
            {
                var path = Path.Combine(directory, "invalid.json");
                var invalid = new[]
                {
                    "{\"mcpServers\":{\"a\":{\"command\":\"secret-token\",}}} trailing",
                    "{\"mcpServers\":{\"a\":{\"command\":\"secret-token\",\"command\":\"duplicate\"}}}",
                    "{\"mcpServers\":{\"bad.name\":{\"command\":\"secret-token\"}}}",
                    "{\"mcpServers\":{\"a\":{\"type\":\"sse\",\"url\":\"https://example.com\"}}}",
                    "{\"mcpServers\":{\"a\":{\"url\":\"https://example.com\"}}}",
                    "{\"mcpServers\":{\"a\":{\"url\":\"file:///secret-token\"}}}",
                    "{\"mcpServers\":{\"a\":{\"command\":\"secret-token\",\"args\":[1]}}}",
                    "{\"mcpServers\":{\"a\":{\"command\":\"secret-token\",\"env\":{\"TOKEN\":false}}}}",
                    "{\"mcpServers\":{\"a\":{\"command\":\"secret-token\",\"url\":\"https://example.com\"}}}",
                    "{\"mcpServers\":null}",
                    "{\"mcpServers\":{\"a\":{\"type\":{},\"command\":\"secret-token\"}}}"
                };
                foreach (var json in invalid)
                {
                    File.WriteAllText(path, json);
                    var rejected = false;
                    try { AgentMcpConfiguration.Load(path); }
                    catch (ArgumentException exception)
                    {
                        rejected = true;
                        Assert(!exception.Message.Contains("secret-token"), "An MCP error exposed credentials.");
                    }
                    Assert(rejected, "An unsupported or malformed MCP configuration was accepted.");
                }
                File.WriteAllText(path, new string(' ', 65537));
                var oversizedRejected = false;
                try { AgentMcpConfiguration.Load(path); }
                catch (ArgumentException) { oversizedRejected = true; }
                Assert(oversizedRejected, "An oversized MCP file was accepted.");
            }
            finally { DeleteTestDirectory(directory); }
        }

        private static void McpPreferencesStoreOnlyThePathAndCanBeCleared()
        {
            var directory = CreateTestDirectory();
            try
            {
                var path = Path.Combine(directory, "mcp.json");
                File.WriteAllText(path, "{\"mcpServers\":{\"local\":{\"command\":\"server\",\"env\":{\"TOKEN\":\"secret-token\"}}}}");
                var preferences = Path.Combine(directory, "preferences.json");
                var store = new CppPilotPreferencesStore(preferences);
                store.SetUiLanguage("fr");
                store.SetMcpConfigurationPath(path);
                var restored = new CppPilotPreferencesStore(preferences);
                AssertEqual(path, restored.GetMcpConfigurationPath(), "MCP settings were not persisted.");
                Assert(!File.ReadAllText(preferences).Contains("secret-token"), "Preferences copied MCP secrets.");
                AssertEqual("fr", restored.GetUiLanguage(), "MCP settings erased the UI language.");
                restored.SetMcpConfigurationPath(string.Empty);
                AssertEqual(string.Empty, restored.GetMcpConfigurationPath(), "MCP settings could not be cleared.");
                restored.Clear();
                Assert(File.Exists(path), "Clearing local data deleted the user's MCP configuration.");
                AssertEqual(string.Empty, AgentMcpConfiguration.CreateCodexArguments(null), "Default Codex arguments changed.");
                AssertEqual(string.Empty, AgentMcpConfiguration.CreateClaudeArguments(null), "Default Claude arguments changed.");
            }
            finally { DeleteTestDirectory(directory); }
        }

        private static void McpWindowsQuotingPreservesEveryCharacter()
        {
            foreach (var value in new[] { "", "path with spaces", "C:\\path\\", "a\\\"b", "& | $(text) % !", "é漢字" })
            {
                var parsed = ParseMcpCommandLine(AgentMcpConfiguration.QuoteWindowsArgument(value));
                Assert(parsed.Length == 1, "MCP quoting introduced an extra argument.");
                AssertEqual(value, parsed[0], "MCP quoting lost a character.");
            }
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "The synchronous console regression runner has no UI synchronization context.")]
        private static void McpElicitationIsDeclinedWithoutFailingTheTurn()
        {
            var response = CodexAppServerClient.CreateServerResponseAsync(
                JObject.Parse("{\"id\":10,\"method\":\"mcpServer/elicitation/request\",\"params\":{\"mode\":\"form\",\"serverName\":\"docs\"}}"),
                (_, __) => Task.FromResult(AgentPermissionDecision.Deny),
                new HashSet<string>(), "C:\\workspace", CancellationToken.None).GetAwaiter().GetResult();
            AssertEqual("decline", response["result"]!.Value<string>("action")!, "An unsupported MCP form was accepted.");
            Assert(response["result"]!["content"]!.Type == JTokenType.Null, "Declined elicitation included content.");
            Assert(response.Value<int>("id") == 10, "MCP elicitation lost its request ID.");
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "The synchronous console regression runner has no UI synchronization context.")]
        private static void CodexMcpToolApprovalsUseCppPilotPermissions()
        {
            // Shape captured from codex-cli 0.161 before an external MCP tool call.
            JObject ToolApproval(int id, string arguments) => JObject.Parse("{\"id\":" + id + ",\"method\":\"mcpServer/elicitation/request\",\"params\":"
                + "{\"threadId\":\"t\",\"turnId\":\"u\",\"serverName\":\"docs\",\"mode\":\"form\",\"_meta\":{\"codex_approval_kind\":\"mcp_tool_call\","
                + "\"persist\":[\"session\",\"always\"],\"tool_description\":\"Searches the docs.\",\"tool_params\":" + arguments + "},"
                + "\"message\":\"Allow the docs MCP server to run tool \\\"search\\\"?\",\"requestedSchema\":{\"type\":\"object\",\"properties\":{}}}}");
            var requests = new List<AgentPermissionRequest>();
            var approved = new HashSet<string>();
            var decision = AgentPermissionDecision.Deny;
            JObject Respond(JObject request) => CodexAppServerClient.CreateServerResponseAsync(
                request,
                (permission, __) => { requests.Add(permission); return Task.FromResult(decision); },
                approved, "C:\\workspace", CancellationToken.None).GetAwaiter().GetResult();

            var denied = Respond(ToolApproval(11, "{\"query\":\"a\"}"));
            AssertEqual("decline", denied["result"]!.Value<string>("action")!, "A denied MCP tool call was accepted.");
            AssertEqual("use an MCP tool", requests[0].Action, "The MCP tool approval used the wrong action.");
            AssertEqual("docs / search", requests[0].Summary, "The MCP tool approval does not name the server and tool.");
            Assert(requests[0].Details.Contains("\"query\": \"a\""), "The MCP tool approval does not show the tool arguments.");

            decision = AgentPermissionDecision.AllowForOperation;
            var accepted = Respond(ToolApproval(12, "{\"query\":\"b\"}"));
            AssertEqual("accept", accepted["result"]!.Value<string>("action")!, "An approved MCP tool call was declined.");
            Assert(accepted["result"]!["content"] is JObject content && !content.HasValues, "An approved MCP tool call did not answer the empty form.");
            Assert(accepted["result"]!["_meta"] == null, "CppPilot asked Codex to persist the approval in its own configuration.");
            decision = AgentPermissionDecision.Deny;
            var reused = Respond(ToolApproval(13, "{\"query\":\"c\"}"));
            AssertEqual("accept", reused["result"]!.Value<string>("action")!, "Allow until this request ends did not cover the next call of the same tool.");
            Assert(requests.Count == 2, "A tool already allowed for the request asked again.");

            var form = ToolApproval(14, "{}");
            form["params"]!["requestedSchema"]!["properties"] = JObject.Parse("{\"token\":{\"type\":\"string\"}}");
            var declined = Respond(form);
            AssertEqual("decline", declined["result"]!.Value<string>("action")!, "A form with fields was treated as a tool approval.");
            Assert(requests.Count == 2, "A real MCP form reached the permission prompt.");
        }
    }
}
