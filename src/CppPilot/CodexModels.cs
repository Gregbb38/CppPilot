using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    internal static class CodexModelReader
    {
        private static readonly object CacheLock = new object();
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
        private static string? cachedExecutable;
        private static DateTime cachedAtUtc;
        private static IReadOnlyList<string> cachedModels = Array.Empty<string>();

        internal static Task<IReadOnlyList<string>> ReadAsync(
            string executable,
            bool forceRefresh,
            CancellationToken cancellationToken)
        {
            lock (CacheLock)
            {
                if (!forceRefresh
                    && string.Equals(cachedExecutable, executable, StringComparison.OrdinalIgnoreCase)
                    && DateTime.UtcNow - cachedAtUtc < CacheDuration)
                {
                    return Task.FromResult(cachedModels);
                }
            }

            return Task.Run(() => ReadCore(executable, cancellationToken), cancellationToken);
        }

        internal static IReadOnlyList<string> ParseResponse(string json)
        {
            try
            {
                var response = JObject.Parse(json);
                if (response["error"] != null)
                {
                    return Array.Empty<string>();
                }

                return (response["result"]?["data"] as JArray ?? new JArray())
                    .OfType<JObject>()
                    .Where(model => model.Value<bool?>("hidden") != true)
                    .Select(model => model.Value<string>("model")?.Trim())
                    .Where(model => !string.IsNullOrWhiteSpace(model)
                        && CppPilotPreferencesStore.IsValidCodexModel(model))
                    .Select(model => model!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
            catch (JsonException)
            {
                return Array.Empty<string>();
            }
        }

        private static IReadOnlyList<string> ReadCore(
            string executable,
            CancellationToken cancellationToken)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                var token = timeout.Token;
                var startInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = "app-server",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                CodexCli.AddCodexDirectoryToPath(startInfo, executable);

                using (var process = new Process { StartInfo = startInfo })
                using (token.Register(() => TryKill(process)))
                {
                    try
                    {
                        process.Start();
                        process.ErrorDataReceived += (_, __) => { };
                        process.BeginErrorReadLine();
                        WriteMessage(process, new JObject
                        {
                            ["method"] = "initialize",
                            ["id"] = 1,
                            ["params"] = new JObject
                            {
                                ["clientInfo"] = new JObject
                                {
                                    ["name"] = "cpppilot",
                                    ["title"] = "CppPilot",
                                    ["version"] = typeof(CodexModelReader).Assembly
                                        .GetName().Version?.ToString(3) ?? "unknown"
                                }
                            }
                        });
                        var initialized = ReadResponse(process, 1, token);
                        if (initialized == null || initialized["error"] != null)
                        {
                            return Cache(executable, Array.Empty<string>());
                        }

                        WriteMessage(process, new JObject
                        {
                            ["method"] = "initialized",
                            ["params"] = new JObject()
                        });
                        WriteMessage(process, new JObject
                        {
                            ["method"] = "model/list",
                            ["id"] = 2,
                            ["params"] = new JObject { ["includeHidden"] = false }
                        });
                        var response = ReadResponse(process, 2, token);
                        return Cache(
                            executable,
                            response == null
                                ? Array.Empty<string>()
                                : ParseResponse(response.ToString(Formatting.None)));
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        return Cache(executable, Array.Empty<string>());
                    }
                    catch (Exception exception) when (!(exception is OperationCanceledException))
                    {
                        CppPilotLog.Info("CppPilot could not read Codex models: " + exception.Message);
                        return Cache(executable, Array.Empty<string>());
                    }
                    finally
                    {
                        TryKill(process);
                    }
                }
            }
        }

        private static void WriteMessage(Process process, JObject message)
        {
            process.StandardInput.WriteLine(message.ToString(Formatting.None));
            process.StandardInput.Flush();
        }

        private static JObject? ReadResponse(
            Process process,
            int expectedId,
            CancellationToken cancellationToken)
        {
            while (!process.HasExited)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var line = process.StandardOutput.ReadLine();
                if (line == null)
                {
                    return null;
                }

                try
                {
                    var response = JObject.Parse(line);
                    if (response.Value<int?>("id") == expectedId)
                    {
                        return response;
                    }
                }
                catch (JsonException)
                {
                    // Ignore non-protocol output from older CLI versions.
                }
            }

            return null;
        }

        private static IReadOnlyList<string> Cache(
            string executable,
            IReadOnlyList<string> models)
        {
            lock (CacheLock)
            {
                cachedExecutable = executable;
                cachedModels = models;
                cachedAtUtc = DateTime.UtcNow;
            }

            return models;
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
            catch
            {
                // Best effort: model discovery must never affect Visual Studio stability.
            }
        }
    }
}
