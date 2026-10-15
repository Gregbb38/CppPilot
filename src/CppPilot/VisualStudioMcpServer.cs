using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    // HTTP/1.1 with JSON responses, no SSE stream or session IDs. TCP avoids URL ACL/admin setup.
    internal sealed class VisualStudioMcpServer : IDisposable
    {
        private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly VisualStudioMcpProtocol protocol;
        private readonly SemaphoreSlim connections = new SemaphoreSlim(8);
        private readonly string token;
        internal Uri Endpoint { get; }
        internal string Token => token;
        internal Task Completion { get; }

        internal VisualStudioMcpServer(Func<string, JObject, CancellationToken, Task<JToken>> execute)
        {
            protocol = new VisualStudioMcpProtocol(execute);
            var bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            token = Convert.ToBase64String(bytes);
            PreventInheritance(listener.Server);
            listener.Start(8);
            Endpoint = new Uri("http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/mcp");
            Completion = Task.Run(AcceptAsync);
        }

        internal JObject Configuration() => new JObject
        {
            ["type"] = "http", ["url"] = Endpoint.AbsoluteUri,
            ["headers"] = new JObject { ["Authorization"] = "Bearer " + token }
        };

        private async Task AcceptAsync()
        {
            try
            {
                while (!lifetime.IsCancellationRequested)
                {
                    await connections.WaitAsync(lifetime.Token).ConfigureAwait(false);
                    TcpClient client;
                    try { client = await listener.AcceptTcpClientAsync().ConfigureAwait(false); }
                    catch (SocketException) when (!lifetime.IsCancellationRequested)
                    {
                        // A client reset during accept must not stop the server for the rest of the session.
                        connections.Release();
                        await Task.Delay(100, lifetime.Token).ConfigureAwait(false);
                        continue;
                    }
                    catch { connections.Release(); throw; }
                    _ = ServeAsync(client);
                }
            }
            catch (Exception exception) when (lifetime.IsCancellationRequested
                && (exception is ObjectDisposedException || exception is SocketException || exception is OperationCanceledException)) { }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetHandleInformation(IntPtr handle, int mask, int flags);

        // .NET Framework sockets are inheritable, and the AI CLIs start with redirected streams, so
        // Windows copies them into Codex and Claude. A CLI that outlives the server would keep the
        // disabled port open, or hold a connection the server already closed.
        private static void PreventInheritance(Socket socket)
        {
            const int handleFlagInherit = 1;
            if (!SetHandleInformation(socket.Handle, handleFlagInherit, 0))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        private async Task ServeAsync(TcpClient client)
        {
            using (client)
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token))
            using (timeout.Token.Register(client.Close))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                try
                {
                    PreventInheritance(client.Client);
                    var stream = client.GetStream();
                    var reader = new RequestReader(stream, timeout.Token);
                    var start = (await reader.LineAsync().ConfigureAwait(false)).Split(' ');
                    if (start.Length != 3 || start[2] != "HTTP/1.1") { await ReplyAsync(stream, 400, null); return; }
                    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    var headerBytes = 0;
                    while (true)
                    {
                        var line = await reader.LineAsync().ConfigureAwait(false);
                        headerBytes += line.Length + 2;
                        if (headerBytes > 16384) { await ReplyAsync(stream, 431, null); return; }
                        if (line.Length == 0) break;
                        var colon = line.IndexOf(':');
                        if (colon <= 0 || headers.ContainsKey(line.Substring(0, colon))) { await ReplyAsync(stream, 400, null); return; }
                        headers.Add(line.Substring(0, colon), line.Substring(colon + 1).Trim());
                    }
                    headers.TryGetValue("Host", out var host);
                    if (host != Endpoint.Authority && host != "localhost:" + Endpoint.Port) { await ReplyAsync(stream, 403, null); return; }
                    if (headers.TryGetValue("Origin", out var origin)
                        && origin != "http://" + Endpoint.Authority && origin != "http://localhost:" + Endpoint.Port)
                    { await ReplyAsync(stream, 403, null); return; }
                    if (start[1] != "/mcp") { await ReplyAsync(stream, 404, null); return; }
                    headers.TryGetValue("Authorization", out var authorization);
                    if (!SecureEquals(authorization ?? "", "Bearer " + token)) { await ReplyAsync(stream, 401, null); return; }
                    if (start[0] != "POST") { await ReplyAsync(stream, 405, null); return; }
                    if (headers.TryGetValue("MCP-Protocol-Version", out var version) && !VisualStudioMcpProtocol.SupportsVersion(version))
                    { await ReplyAsync(stream, 400, null); return; }
                    if (!headers.TryGetValue("Content-Type", out var contentType)
                        || !contentType.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase))
                    { await ReplyAsync(stream, 415, null); return; }
                    if (headers.TryGetValue("Expect", out var expect) && expect.Equals("100-continue", StringComparison.OrdinalIgnoreCase))
                    {
                        var interim = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                        await stream.WriteAsync(interim, 0, interim.Length, timeout.Token).ConfigureAwait(false);
                    }
                    var body = await reader.BodyAsync(headers).ConfigureAwait(false);
                    JObject request;
                    try
                    {
                        using (var jsonReader = new JsonTextReader(new StringReader(new UTF8Encoding(false, true).GetString(body))))
                        {
                            jsonReader.DateParseHandling = DateParseHandling.None;
                            request = JObject.Load(jsonReader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                            if (jsonReader.Read()) throw new JsonReaderException();
                        }
                    }
                    catch (Exception exception) when (exception is JsonException || exception is DecoderFallbackException)
                    { await ReplyAsync(stream, 400, VisualStudioMcpProtocol.Error(null, -32700, "Invalid JSON.")); return; }
                    timeout.CancelAfter(TimeSpan.FromMinutes(5));
                    var response = await protocol.HandleAsync(request, timeout.Token).ConfigureAwait(false);
                    await ReplyAsync(stream, response == null ? 202 : 200, response).ConfigureAwait(false);
                }
                catch (InvalidDataException)
                {
                    try { await ReplyAsync(client.GetStream(), 400, null).ConfigureAwait(false); } catch (Exception) { }
                }
                catch (Exception)
                {
                    // Disconnects and shutdown must not escape a fire-and-forget connection task.
                }
                finally { connections.Release(); }
            }
        }

        private static bool SecureEquals(string left, string right)
        {
            var difference = left.Length ^ right.Length;
            for (var index = 0; index < right.Length; index++)
                difference |= right[index] ^ (index < left.Length ? left[index] : 0);
            return difference == 0;
        }

        private static async Task ReplyAsync(Stream stream, int status, JObject? value)
        {
            var body = value == null ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(value.ToString(Formatting.None));
            var header = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + " Response\r\nConnection: close\r\n"
                + "Content-Type: application/json\r\nContent-Length: " + body.Length + "\r\n"
                + (status == 405 ? "Allow: POST\r\n" : "") + "\r\n");
            await stream.WriteAsync(header, 0, header.Length).ConfigureAwait(false);
            await stream.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
        }

        public void Dispose()
        {
            lifetime.Cancel();
            listener.Stop();
        }

        private sealed class RequestReader
        {
            private readonly Stream stream;
            private readonly CancellationToken token;
            private readonly byte[] buffer = new byte[8192];
            private int offset, length;
            internal RequestReader(Stream stream, CancellationToken token) { this.stream = stream; this.token = token; }
            private async Task<byte> ByteAsync()
            {
                if (offset == length)
                {
                    length = await stream.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false);
                    offset = 0;
                    if (length == 0) throw new EndOfStreamException();
                }
                return buffer[offset++];
            }
            internal async Task<string> LineAsync()
            {
                var line = new StringBuilder();
                while (line.Length <= 8192)
                {
                    var next = await ByteAsync().ConfigureAwait(false);
                    if (next == 13)
                    {
                        if (await ByteAsync().ConfigureAwait(false) != 10) throw new InvalidDataException();
                        return line.ToString();
                    }
                    if (next < 32 && next != 9 || next > 126) throw new InvalidDataException();
                    line.Append((char)next);
                }
                throw new InvalidDataException();
            }
            internal async Task<byte[]> BodyAsync(Dictionary<string, string> headers)
            {
                headers.TryGetValue("Transfer-Encoding", out var encoding);
                headers.TryGetValue("Content-Length", out var contentLength);
                if (encoding != null && contentLength != null) throw new InvalidDataException();
                using (var body = new MemoryStream())
                {
                    if (encoding != null)
                    {
                        if (!encoding.Equals("chunked", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
                        while (true)
                        {
                            var line = await LineAsync().ConfigureAwait(false);
                            if (!int.TryParse(line.Split(';')[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var size)
                                || size < 0 || body.Length + size > 65536) throw new InvalidDataException();
                            if (size == 0)
                            {
                                if ((await LineAsync().ConfigureAwait(false)).Length != 0) throw new InvalidDataException();
                                break;
                            }
                            for (var index = 0; index < size; index++) body.WriteByte(await ByteAsync().ConfigureAwait(false));
                            if ((await LineAsync().ConfigureAwait(false)).Length != 0) throw new InvalidDataException();
                        }
                    }
                    else
                    {
                        if (!int.TryParse(contentLength, NumberStyles.None, CultureInfo.InvariantCulture, out var size)
                            || size <= 0 || size > 65536) throw new InvalidDataException();
                        for (var index = 0; index < size; index++) body.WriteByte(await ByteAsync().ConfigureAwait(false));
                    }
                    return body.ToArray();
                }
            }
        }
    }
}
