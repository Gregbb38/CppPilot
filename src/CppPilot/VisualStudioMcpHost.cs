using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    internal sealed class VisualStudioMcpHost : IDisposable
    {
        private readonly object sync = new object();
        private readonly Func<string, JObject, CancellationToken, Task<JToken>> execute;
        private readonly string directory;
        private readonly List<string> files = new List<string>();
        private VisualStudioMcpServer? server;
        private bool disposed;

        internal VisualStudioMcpHost(Func<string, JObject, CancellationToken, Task<JToken>> execute,
            string? temporaryRoot = null)
        {
            this.execute = execute;
            var root = temporaryRoot ?? Path.GetTempPath();
            using (var current = Process.GetCurrentProcess())
                directory = Path.Combine(root, DirectoryPrefix + current.Id.ToString(CultureInfo.InvariantCulture)
                    + "-" + Guid.NewGuid().ToString("N"));
            DeleteAbandonedDirectories(root);
        }

        private const string DirectoryPrefix = "CppPilot-MCP-";

        // Snapshots hold the bearer token and copies of user MCP secrets. A crashed Visual Studio
        // never disposes its host, so remove folders whose owning process is gone.
        internal static void DeleteAbandonedDirectories(string root)
        {
            string[] candidates;
            try { candidates = Directory.GetDirectories(root, DirectoryPrefix + "*"); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { return; }
            foreach (var candidate in candidates)
            {
                var parts = Path.GetFileName(candidate).Substring(DirectoryPrefix.Length).Split('-');
                if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var processId)
                    && IsOwnerRunning(processId, Directory.GetCreationTimeUtc(candidate)))
                    continue;
                try { Directory.Delete(candidate, recursive: true); }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { }
            }
        }

        private static bool IsOwnerRunning(int processId, DateTime createdUtc)
        {
            try
            {
                using (var process = Process.GetProcessById(processId))
                    return !process.HasExited && process.StartTime.ToUniversalTime() <= createdUtc;
            }
            catch (ArgumentException) { return false; }
            // Another user's process or a protected one: keep its folder.
            catch (Exception exception) when (exception is InvalidOperationException
                || exception is System.ComponentModel.Win32Exception || exception is NotSupportedException) { return true; }
        }

        internal string GetConfigurationPath(string? userPath, bool enabled)
        {
            lock (sync)
            {
                if (disposed) throw new ObjectDisposedException(nameof(VisualStudioMcpHost));
                if (!enabled)
                {
                    server?.Dispose();
                    server = null;
                    ClearFiles();
                    return userPath ?? string.Empty;
                }
                var configuration = string.IsNullOrWhiteSpace(userPath)
                    ? new JObject { ["mcpServers"] = new JObject() } : AgentMcpConfiguration.Load(userPath!);
                var servers = (JObject)configuration["mcpServers"]!;
                if (servers[VisualStudioMcpProtocol.ServerName] != null)
                    throw new ArgumentException("The MCP server name cpppilot_visualstudio is reserved for the integrated Visual Studio server.");
                server ??= new VisualStudioMcpServer(execute);
                servers[VisualStudioMcpProtocol.ServerName] = server.Configuration();
                var text = configuration.ToString(Formatting.Indented);
                byte[] hash;
                using (var sha = SHA256.Create()) hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var file = Path.Combine(directory, BitConverter.ToString(hash).Replace("-", "") + ".json");
                // Each snapshot is immutable, so a running CLI never sees a partial rewrite.
                if (!files.Contains(file))
                {
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(file, text, new UTF8Encoding(false));
                    files.Add(file);
                }
                return file;
            }
        }

        private void ClearFiles()
        {
            foreach (var file in files)
            {
                try { File.Delete(file); }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { }
            }
            files.Clear();
            try { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: false); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { }
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (disposed) return;
                disposed = true;
                server?.Dispose();
                server = null;
                ClearFiles();
            }
        }
    }
}
