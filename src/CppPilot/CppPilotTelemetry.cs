using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace CppPilot
{
    internal sealed class CppPilotTelemetryConfiguration
    {
        public string InstrumentationKey { get; }
        public Uri Endpoint { get; }

        private CppPilotTelemetryConfiguration(string instrumentationKey, Uri endpoint)
        {
            InstrumentationKey = instrumentationKey;
            Endpoint = endpoint;
        }

        public static CppPilotTelemetryConfiguration? TryParse(string? connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) return null;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in connectionString!.Split(
                new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = part.Split(new[] { '=' }, 2);
                if (pair.Length == 2) values[pair[0].Trim()] = pair[1].Trim();
            }
            if (!values.TryGetValue("InstrumentationKey", out var key)
                || string.IsNullOrWhiteSpace(key)) return null;

            var ingestionEndpoint = values.TryGetValue("IngestionEndpoint", out var endpoint)
                ? endpoint : "https://dc.services.visualstudio.com";
            if (!Uri.TryCreate(ingestionEndpoint.TrimEnd('/') + "/v2/track",
                    UriKind.Absolute, out var trackingEndpoint)
                || trackingEndpoint.Scheme != Uri.UriSchemeHttps) return null;

            return new CppPilotTelemetryConfiguration(key, trackingEndpoint);
        }
    }

    internal sealed class AgentCliTelemetryStatus
    {
        public string Provider { get; set; } = "codex";
        public string Installation { get; set; } = "missing";
        public string Authentication { get; set; } = "unknown";
        public string Compatibility { get; set; } = "unknown";
        public string SandboxHelper { get; set; } = "unknown";
    }

    internal static class CppPilotTelemetry
    {
        private static readonly HttpClient Client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(5)
        };
        private static readonly object StatusLock = new object();
        private static string? lastAgentCliStatus;
        private static string visualStudioFamily = "unknown";
        private static readonly CppPilotTelemetryConfiguration? Configuration =
            CppPilotTelemetryConfiguration.TryParse(ReadConnectionString());

        public static bool IsConfigured => Configuration != null;

        public static bool IsEnabled(CppPilotPreferencesStore preferences)
        {
            return Configuration != null
                && preferences.GetTelemetryConsent() == "Enabled";
        }

        public static string ClassifyOperation(string operationName)
        {
            if (operationName.IndexOf("Crash", StringComparison.OrdinalIgnoreCase) >= 0) return "crash";
            if (operationName.IndexOf("Review", StringComparison.OrdinalIgnoreCase) >= 0) return "review";
            if (operationName.IndexOf("Chat", StringComparison.OrdinalIgnoreCase) >= 0) return "chat";
            if (operationName.IndexOf("Build", StringComparison.OrdinalIgnoreCase) >= 0
                || operationName.IndexOf("Warning", StringComparison.OrdinalIgnoreCase) >= 0
                || operationName.IndexOf("Diagnostic", StringComparison.OrdinalIgnoreCase) >= 0
                || operationName.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0
                || operationName.IndexOf("SelectedProject", StringComparison.OrdinalIgnoreCase) >= 0
                || operationName.IndexOf("Solution", StringComparison.OrdinalIgnoreCase) >= 0) return "build";
            return "settings";
        }

        public static string BucketDuration(TimeSpan duration)
        {
            if (duration < TimeSpan.FromSeconds(1)) return "under_1s";
            if (duration < TimeSpan.FromSeconds(5)) return "1_to_5s";
            if (duration < TimeSpan.FromSeconds(30)) return "5_to_30s";
            if (duration < TimeSpan.FromMinutes(2)) return "30_to_120s";
            return "over_120s";
        }

        public static string ClassifyException(Exception exception)
        {
            if (exception is System.Runtime.InteropServices.COMException) return "visual_studio";
            if (exception is System.IO.IOException) return "io";
            if (exception is UnauthorizedAccessException) return "access";
            if (exception is HttpRequestException) return "network";
            if (exception is InvalidOperationException) return "invalid_operation";
            return "unknown";
        }

        public static void SetVisualStudioVersion(string? version)
        {
            visualStudioFamily = ClassifyVisualStudioVersion(version);
        }

        public static string ClassifyVisualStudioVersion(string? version)
        {
            if (string.IsNullOrWhiteSpace(version)) return "unknown";
            var majorText = version!.Split('.')[0];
            if (!int.TryParse(majorText, out var major)) return "unknown";
            if (major == 16) return "vs2019";
            if (major == 17) return "vs2022";
            if (major == 18) return "vs2026";
            return "unknown";
        }

        public static void TrackOperation(CppPilotPreferencesStore preferences,
            string operationName, string outcome, TimeSpan duration)
        {
            Track(preferences, "CppPilot.Operation", new Dictionary<string, string>
            {
                ["category"] = ClassifyOperation(operationName),
                ["outcome"] = Normalize(outcome, "completed", "failed", "cancelled"),
                ["duration"] = BucketDuration(duration)
            });
        }

        public static void TrackFailure(CppPilotPreferencesStore preferences, Exception exception)
        {
            Track(preferences, "CppPilot.Failure", new Dictionary<string, string>
            {
                ["category"] = ClassifyException(exception),
                ["hresult"] = "0x" + exception.HResult.ToString("X8")
            });
        }

        public static void TrackAgentCliStatus(CppPilotPreferencesStore preferences,
            AgentCliTelemetryStatus status)
        {
            if (!IsEnabled(preferences)) return;
            var key = status.Provider + "|" + status.Installation + "|" + status.Authentication + "|"
                + status.Compatibility + "|" + status.SandboxHelper;
            lock (StatusLock)
            {
                if (key == lastAgentCliStatus) return;
                lastAgentCliStatus = key;
            }

            Track(preferences, "CppPilot.AgentCliStatus", new Dictionary<string, string>
            {
                ["provider"] = Normalize(status.Provider, "codex", "claude", "unknown"),
                ["installation"] = Normalize(status.Installation, "found", "missing", "incomplete"),
                ["authentication"] = Normalize(status.Authentication, "signed_in", "sign_in_required", "check_failed", "unknown"),
                ["compatibility"] = Normalize(status.Compatibility, "supported", "unsupported", "unknown"),
                ["sandbox_helper"] = Normalize(status.SandboxHelper, "available", "missing", "not_required", "unknown")
            });
        }

        internal static string CreatePayload(string instrumentationKey, string eventName,
            IReadOnlyDictionary<string, string> properties)
        {
            return JsonConvert.SerializeObject(new
            {
                name = "Microsoft.ApplicationInsights.Event",
                time = DateTime.UtcNow.ToString("o"),
                iKey = instrumentationKey,
                data = new
                {
                    baseType = "EventData",
                    baseData = new { ver = 2, name = eventName, properties }
                }
            });
        }

        private static void Track(CppPilotPreferencesStore preferences, string eventName,
            IReadOnlyDictionary<string, string> properties)
        {
            var configuration = Configuration;
            if (configuration == null || !IsEnabled(preferences)) return;

            var safeProperties = properties.ToDictionary(
                pair => pair.Key,
                pair => pair.Value,
                StringComparer.Ordinal);
            safeProperties["extension_version"] = Assembly.GetExecutingAssembly()
                .GetName().Version?.ToString(3) ?? "unknown";
            safeProperties["visual_studio"] = visualStudioFamily;
            var payload = CreatePayload(configuration.InstrumentationKey, eventName, safeProperties);
            _ = Task.Run(() => SendAsync(configuration.Endpoint, payload));
        }

        private static async Task SendAsync(Uri endpoint, string payload)
        {
            try
            {
                using (var content = new StringContent(payload, Encoding.UTF8, "application/json"))
                using (var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                using (var response = await Client.PostAsync(endpoint, content, cancellation.Token)
                    .ConfigureAwait(false)) { }
            }
            catch (Exception)
            {
                CppPilotLog.Info("CppPilot telemetry delivery was unavailable.");
            }
        }

        private static string ReadConnectionString()
        {
            var value = Environment.GetEnvironmentVariable("CPPPILOT_TELEMETRY_CONNECTION_STRING");
            if (!string.IsNullOrWhiteSpace(value)) return value!;
            return Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(attribute => attribute.Key == "CppPilotTelemetryConnectionString")
                ?.Value ?? string.Empty;
        }

        private static string Normalize(string value, params string[] allowed)
        {
            return allowed.Contains(value, StringComparer.Ordinal) ? value : "unknown";
        }
    }
}
