using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    internal sealed class CodexUsageWindow
    {
        public string Name { get; set; } = string.Empty;
        public double UsedPercent { get; set; }
        public int WindowDurationMinutes { get; set; }
        public DateTimeOffset? ResetsAt { get; set; }
    }

    internal sealed class CodexUsageSnapshot
    {
        public IReadOnlyList<CodexUsageWindow> Windows { get; set; } =
            Array.Empty<CodexUsageWindow>();

        internal static CodexUsageSnapshot? ParseResponse(string json)
        {
            JObject response;
            try
            {
                response = JObject.Parse(json);
            }
            catch (JsonException)
            {
                return null;
            }

            if (response["error"] != null)
            {
                return null;
            }

            var result = response["result"] as JObject;
            if (result == null)
            {
                return null;
            }

            var windows = new List<CodexUsageWindow>();
            var limitsById = result["rateLimitsByLimitId"] as JObject;
            if (limitsById != null)
            {
                foreach (var property in limitsById.Properties())
                {
                    AddLimitWindows(windows, property.Value as JObject, property.Name);
                }
            }
            else
            {
                AddLimitWindows(windows, result["rateLimits"] as JObject, "codex");
            }

            var uniqueWindows = windows
                .GroupBy(window => new
                {
                    window.WindowDurationMinutes,
                    window.ResetsAt,
                    Used = Math.Round(window.UsedPercent, 1)
                })
                .Select(group => group.First())
                .OrderBy(window => window.WindowDurationMinutes)
                .ToArray();
            return uniqueWindows.Length == 0
                ? null
                : new CodexUsageSnapshot { Windows = uniqueWindows };
        }

        internal string Format(DateTimeOffset now)
        {
            return string.Join("  ·  ", Windows.Select(window =>
            {
                var available = Math.Max(0, Math.Min(100, 100 - window.UsedPercent));
                var percentage = available.ToString("0.#", CultureInfo.InvariantCulture);
                var reset = window.ResetsAt.HasValue
                    ? " · resets " + FormatReset(window.ResetsAt.Value.ToLocalTime(), now.ToLocalTime())
                    : string.Empty;
                return percentage + "% available (" + window.Name + ")" + reset;
            }));
        }

        private static void AddLimitWindows(
            ICollection<CodexUsageWindow> windows,
            JObject? limit,
            string fallbackName)
        {
            if (limit == null)
            {
                return;
            }

            AddWindow(windows, limit["primary"] as JObject, limit, fallbackName);
            AddWindow(windows, limit["secondary"] as JObject, limit, fallbackName);
        }

        private static void AddWindow(
            ICollection<CodexUsageWindow> windows,
            JObject? value,
            JObject limit,
            string fallbackName)
        {
            if (value == null
                || value["usedPercent"]?.Type == JTokenType.Null
                || value["windowDurationMins"]?.Type == JTokenType.Null)
            {
                return;
            }

            var duration = value.Value<int?>("windowDurationMins") ?? 0;
            if (duration <= 0)
            {
                return;
            }

            DateTimeOffset? resetsAt = null;
            var resetSeconds = value.Value<long?>("resetsAt");
            if (resetSeconds.HasValue)
            {
                try
                {
                    resetsAt = DateTimeOffset.FromUnixTimeSeconds(resetSeconds.Value);
                }
                catch (ArgumentOutOfRangeException)
                {
                    resetsAt = null;
                }
            }

            var suppliedName = limit.Value<string>("limitName");
            windows.Add(new CodexUsageWindow
            {
                Name = GetWindowName(duration, suppliedName, fallbackName),
                UsedPercent = value.Value<double?>("usedPercent") ?? 0,
                WindowDurationMinutes = duration,
                ResetsAt = resetsAt
            });
        }

        private static string GetWindowName(
            int durationMinutes,
            string? suppliedName,
            string fallbackName)
        {
            if (durationMinutes == 5 * 60)
            {
                return "5-hour limit";
            }

            if (durationMinutes == 7 * 24 * 60)
            {
                return "weekly limit";
            }

            if (durationMinutes % (24 * 60) == 0)
            {
                return (durationMinutes / (24 * 60)).ToString(CultureInfo.InvariantCulture)
                    + "-day limit";
            }

            if (durationMinutes % 60 == 0)
            {
                return (durationMinutes / 60).ToString(CultureInfo.InvariantCulture)
                    + "-hour limit";
            }

            if (!string.IsNullOrWhiteSpace(suppliedName))
            {
                return suppliedName!;
            }

            return string.Equals(fallbackName, "codex", StringComparison.OrdinalIgnoreCase)
                ? durationMinutes.ToString(CultureInfo.InvariantCulture) + "-minute limit"
                : fallbackName;
        }

        private static string FormatReset(DateTimeOffset reset, DateTimeOffset now)
        {
            return reset.Date == now.Date
                ? reset.ToString("HH:mm", CultureInfo.CurrentCulture)
                : reset.ToString("MMM d, HH:mm", CultureInfo.CurrentCulture);
        }
    }

    internal static class CodexUsageReader
    {
        private static readonly object CacheLock = new object();
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(3);
        private static string? cachedExecutable;
        private static DateTime cachedAtUtc;
        private static CodexUsageSnapshot? cachedSnapshot;

        internal static Task<CodexUsageSnapshot?> ReadAsync(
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
                    return Task.FromResult(cachedSnapshot);
                }
            }

            return Task.Run(() => ReadCore(executable, cancellationToken), cancellationToken);
        }

        private static CodexUsageSnapshot? ReadCore(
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
                                    ["version"] = typeof(CodexUsageReader).Assembly
                                        .GetName().Version?.ToString(3) ?? "unknown"
                                }
                            }
                        });
                        var initialized = ReadResponse(process, 1, token);
                        if (initialized == null || initialized["error"] != null)
                        {
                            return Cache(executable, null);
                        }

                        WriteMessage(process, new JObject
                        {
                            ["method"] = "initialized",
                            ["params"] = new JObject()
                        });
                        WriteMessage(process, new JObject
                        {
                            ["method"] = "account/rateLimits/read",
                            ["id"] = 2
                        });
                        var response = ReadResponse(process, 2, token);
                        var snapshot = response == null
                            ? null
                            : CodexUsageSnapshot.ParseResponse(
                                response.ToString(Formatting.None));
                        return Cache(executable, snapshot);
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        return Cache(executable, null);
                    }
                    catch (Exception exception) when (!(exception is OperationCanceledException))
                    {
                        CppPilotLog.Info("CppPilot could not read Codex usage: " + exception.Message);
                        return Cache(executable, null);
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

        private static CodexUsageSnapshot? Cache(
            string executable,
            CodexUsageSnapshot? snapshot)
        {
            lock (CacheLock)
            {
                cachedExecutable = executable;
                cachedSnapshot = snapshot;
                cachedAtUtc = DateTime.UtcNow;
            }

            return snapshot;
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
                // Best effort: never let a usage refresh affect Visual Studio stability.
            }
        }
    }
}
