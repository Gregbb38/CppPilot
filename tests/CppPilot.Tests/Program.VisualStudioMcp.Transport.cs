using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static string RawMcpHeaders(VisualStudioMcpServer server, string headers,
            string method = "POST", string path = "/mcp")
            => method + " " + path + " HTTP/1.1\r\nHost: " + server.Endpoint.Authority
                + "\r\nAuthorization: Bearer " + server.Token + "\r\n" + headers + "\r\n";

        private static async Task<string> SendRawMcpRequestAsync(VisualStudioMcpServer server,
            string headers, byte[] body, bool fragmented = false)
        {
            using (var client = new TcpClient { NoDelay = true })
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            using (timeout.Token.Register(client.Close))
            {
                await client.ConnectAsync(server.Endpoint.Host, server.Endpoint.Port).ConfigureAwait(false);
                using (var stream = client.GetStream())
                {
                    var header = Encoding.ASCII.GetBytes(headers);
                    await stream.WriteAsync(header, 0, header.Length, timeout.Token).ConfigureAwait(false);
                    for (var offset = 0; offset < body.Length;)
                    {
                        var count = Math.Min(fragmented ? 3 : body.Length, body.Length - offset);
                        await stream.WriteAsync(body, offset, count, timeout.Token).ConfigureAwait(false);
                        offset += count;
                    }
                    // Read HTTP framing, not EOF: rejecting an unread request body can reset
                    // the connection after the complete error response has already arrived.
                    var replyHeader = new StringBuilder();
                    var next = new byte[1];
                    while (!replyHeader.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
                    {
                        if (replyHeader.Length > 16384
                            || await stream.ReadAsync(next, 0, 1, timeout.Token).ConfigureAwait(false) != 1)
                            throw new IOException("The MCP server returned an incomplete HTTP header.");
                        replyHeader.Append((char)next[0]);
                    }
                    var contentLength = replyHeader.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None)
                        .Single(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                    var replyBody = new byte[int.Parse(contentLength.Substring(contentLength.IndexOf(':') + 1).Trim())];
                    var received = 0;
                    while (received < replyBody.Length)
                    {
                        var count = await stream.ReadAsync(replyBody, received, replyBody.Length - received, timeout.Token).ConfigureAwait(false);
                        if (count == 0) throw new IOException("The MCP server returned an incomplete HTTP body.");
                        received += count;
                    }
                    return replyHeader + Encoding.UTF8.GetString(replyBody);
                }
            }
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpHttpRejectsAmbiguousFramingAndInvalidEncoding()
        {
            var executed = 0;
            using (var server = new VisualStudioMcpServer((name, arguments, token) =>
            {
                Interlocked.Increment(ref executed);
                return McpReadStubAsync(name, arguments, token);
            }))
            {
                var body = Encoding.UTF8.GetBytes("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"solution_info\"}}");
                var json = "Content-Type: application/json\r\n";
                var length = "Content-Length: " + body.Length + "\r\n";
                // Header errors must be rejected without waiting for any request body.
                // Only body-validation cases send data after the headers.
                var cases = new[]
                {
                    (Headers: RawMcpHeaders(server, json + length + "Content-Length: 0\r\n"), Body: Array.Empty<byte>(), Status: 400),
                    (Headers: RawMcpHeaders(server, json + length + "Transfer-Encoding: chunked\r\n"), Body: Array.Empty<byte>(), Status: 400),
                    (Headers: RawMcpHeaders(server, json + "Content-Length: -1\r\n"), Body: Array.Empty<byte>(), Status: 400),
                    (Headers: RawMcpHeaders(server, json + "Content-Length: 65537\r\n"), Body: Array.Empty<byte>(), Status: 400),
                    (Headers: RawMcpHeaders(server, json), Body: Array.Empty<byte>(), Status: 400),
                    (Headers: RawMcpHeaders(server, json + "Transfer-Encoding: gzip\r\n"), Body: Array.Empty<byte>(), Status: 400),
                    (Headers: RawMcpHeaders(server, json + length + "authorization: Bearer different\r\n"), Body: Array.Empty<byte>(), Status: 400),
                    (Headers: RawMcpHeaders(server, "Content-Type: text/plain\r\n" + length), Body: Array.Empty<byte>(), Status: 415),
                    (Headers: RawMcpHeaders(server, json + length, path: "/other"), Body: Array.Empty<byte>(), Status: 404),
                    (Headers: RawMcpHeaders(server, json + length, method: "DELETE"), Body: Array.Empty<byte>(), Status: 405),
                    (Headers: RawMcpHeaders(server, json + "Content-Length: 2\r\n"), Body: new byte[] { 0xC3, 0x28 }, Status: 400),
                    (Headers: RawMcpHeaders(server, json + "Transfer-Encoding: chunked\r\n"), Body: Encoding.ASCII.GetBytes("Z\r\n"), Status: 400),
                    (Headers: RawMcpHeaders(server, json + "Transfer-Encoding: chunked\r\n"), Body: Encoding.ASCII.GetBytes("10001\r\n"), Status: 400),
                    (Headers: RawMcpHeaders(server, json + length + string.Concat(Enumerable.Range(0, 4)
                        .Select(index => "X-Padding-" + index + ": " + new string('a', 4500) + "\r\n"))), Body: Array.Empty<byte>(), Status: 431)
                };
                for (var index = 0; index < cases.Length; index++)
                {
                    var test = cases[index];
                    string response;
                    try { response = SendRawMcpRequestAsync(server, test.Headers, test.Body).GetAwaiter().GetResult(); }
                    catch (IOException exception) { throw new InvalidOperationException("Malformed HTTP case " + index + " lost its response.", exception); }
                    Assert(response.StartsWith("HTTP/1.1 " + test.Status + " ", StringComparison.Ordinal),
                        "Malformed HTTP case " + index + " returned an unexpected status: " + response.Split('\r')[0]);
                }
                Assert(executed == 0, "A malformed transport request executed an IDE tool.");
                using (var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) })
                using (var request = VisualStudioMcpRequest(server))
                using (var response = client.SendAsync(request).GetAwaiter().GetResult())
                    Assert((int)response.StatusCode == 200, "Malformed requests left the MCP listener unusable.");
            }
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpHttpPreservesFragmentedUnicodeToolArguments()
        {
            string? observed = null;
            using (var server = new VisualStudioMcpServer((name, arguments, token) =>
            {
                observed = arguments.Value<string>("projectUniqueName");
                return Task.FromResult<JToken>(arguments.DeepClone());
            }))
            {
                const string project = "src\\Bibliothèque-漢字.vcxproj";
                var request = new JObject
                {
                    ["jsonrpc"] = "2.0", ["id"] = "unicode-request", ["method"] = "tools/call",
                    ["params"] = new JObject { ["name"] = "build_project",
                        ["arguments"] = new JObject { ["projectUniqueName"] = project } }
                };
                var body = Encoding.UTF8.GetBytes(request.ToString(Formatting.None));
                var response = SendRawMcpRequestAsync(server, RawMcpHeaders(server,
                    "Content-Type: application/json; charset=utf-8\r\nContent-Length: " + body.Length + "\r\n"),
                    body, fragmented: true).GetAwaiter().GetResult();
                Assert(response.StartsWith("HTTP/1.1 200 ", StringComparison.Ordinal), "Fragmented UTF-8 was rejected.");
                var reply = JObject.Parse(response.Substring(response.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4));
                AssertEqual(project, observed!, "UTF-8 tool arguments were corrupted before dispatch.");
                AssertEqual("unicode-request", reply.Value<string>("id")!, "The string RPC ID was lost.");
                var content = JObject.Parse(reply["result"]!["content"]![0]!.Value<string>("text")!);
                AssertEqual(project, content.Value<string>("projectUniqueName")!, "UTF-8 was corrupted in the tool response.");
            }
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        [SuppressMessage("Usage", "VSTHRD003", Justification = "The release task is an intentional test barrier completed in the finally block; the test uses no UI synchronization context.")]
        private static void VisualStudioMcpConcurrentCallsKeepResponsesSeparate()
        {
            var entered = 0;
            var allEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var server = new VisualStudioMcpServer(async (name, arguments, token) =>
            {
                if (Interlocked.Increment(ref entered) == 4) allEntered.TrySetResult(true);
                await release.Task.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return new JObject { ["tool"] = name };
            }))
            using (var client = new HttpClient(new HttpClientHandler { UseProxy = false, MaxConnectionsPerServer = 8 })
            { Timeout = TimeSpan.FromSeconds(10) })
            {
                var names = new[] { "solution_info", "project_list", "debugger_status", "build_status" };
                var requests = names.Select((name, index) =>
                {
                    var request = VisualStudioMcpRequest(server, "tools/call");
                    request.Content = new StringContent(new JObject { ["jsonrpc"] = "2.0", ["id"] = index + 10,
                        ["method"] = "tools/call", ["params"] = new JObject { ["name"] = name } }.ToString(),
                        Encoding.UTF8, "application/json");
                    return request;
                }).ToArray();
                var replies = requests.Select(client.SendAsync).ToArray();
                try
                {
                    Assert(allEntered.Task.Wait(TimeSpan.FromSeconds(5)), "MCP serialized independent tool requests.");
                    using (var ping = VisualStudioMcpRequest(server))
                    using (var reply = client.SendAsync(ping).GetAwaiter().GetResult())
                        Assert((int)reply.StatusCode == 200, "A pending tool blocked MCP control requests.");
                    release.TrySetResult(true);
                    var responses = Task.WhenAll(replies).GetAwaiter().GetResult();
                    for (var index = 0; index < responses.Length; index++)
                    {
                        using (var response = responses[index])
                        {
                            var rpc = JObject.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                            Assert(rpc.Value<int>("id") == index + 10, "Concurrent MCP responses mixed request IDs.");
                            var content = JObject.Parse(rpc["result"]!["content"]![0]!.Value<string>("text")!);
                            AssertEqual(names[index], content.Value<string>("tool")!, "Concurrent calls mixed tool results.");
                        }
                    }
                }
                finally
                {
                    release.TrySetResult(true);
                    foreach (var request in requests) request.Dispose();
                }
            }
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpShutdownCancelsPendingToolExecution()
        {
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var server = new VisualStudioMcpServer(async (name, arguments, token) =>
            {
                entered.TrySetResult(true);
                try { await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false); }
                catch (OperationCanceledException) { cancelled.TrySetResult(true); throw; }
                return new JObject();
            }))
            using (var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) })
            using (var request = VisualStudioMcpRequest(server, "tools/call"))
            {
                request.Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"errors_list\"}}",
                    Encoding.UTF8, "application/json");
                var pending = client.SendAsync(request);
                Assert(entered.Task.Wait(TimeSpan.FromSeconds(3)), "The tool did not start before the shutdown test.");
                server.Dispose();
                Assert(cancelled.Task.Wait(TimeSpan.FromSeconds(3)), "Shutdown did not cancel the pending backend operation.");
                Assert(server.Completion.Wait(TimeSpan.FromSeconds(3)), "Shutdown did not stop the accept loop.");
                try { using (pending.GetAwaiter().GetResult()) { } }
                catch (HttpRequestException) { }
                catch (OperationCanceledException) { }
            }
        }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "Console test runner without UI synchronization context.")]
        private static void VisualStudioMcpConcurrentSnapshotsAndRestartRotateCredentials()
        {
            var directory = CreateTestDirectory();
            try
            {
                using (var host = new VisualStudioMcpHost(McpReadStubAsync, directory))
                {
                    var paths = Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
                        host.GetConfigurationPath(null, true)))).GetAwaiter().GetResult();
                    Assert(paths.Distinct().Count() == 1, "Concurrent operations issued different connection snapshots.");
                    var old = AgentMcpConfiguration.Load(paths[0])["mcpServers"]![VisualStudioMcpProtocol.ServerName]!;
                    var oldAuthorization = old["headers"]!.Value<string>("Authorization")!;
                    host.GetConfigurationPath(null, false);
                    Assert(!File.Exists(paths[0]), "Disabling MCP left an issued snapshot on disk.");
                    var newPath = host.GetConfigurationPath(null, true);
                    var current = AgentMcpConfiguration.Load(newPath)["mcpServers"]![VisualStudioMcpProtocol.ServerName]!;
                    Assert(current["headers"]!.Value<string>("Authorization") != oldAuthorization,
                        "Restarting MCP reused its authentication token.");
                    using (var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) })
                    using (var request = new HttpRequestMessage(HttpMethod.Post, current.Value<string>("url")))
                    {
                        request.Headers.TryAddWithoutValidation("Authorization", oldAuthorization);
                        request.Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", Encoding.UTF8, "application/json");
                        using (var response = client.SendAsync(request).GetAwaiter().GetResult())
                            Assert((int)response.StatusCode == 401, "The new server accepted an old instance token.");
                    }
                }
            }
            finally { DeleteTestDirectory(directory); }
        }
    }
}
