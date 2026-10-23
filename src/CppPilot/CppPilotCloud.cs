using System;
using System.Collections.Specialized;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CppPilot
{
    // CppPilot Cloud runs the same Codex CLI against the CppPilot service instead of the
    // user's OpenAI account. Codex receives a custom model provider whose base URL is the
    // service and whose key is the user's CppPilot token; the service holds the OpenAI key,
    // chooses the model of the user's plan, and meters usage.
    internal sealed class CppPilotCloudSettings
    {
        internal const string DefaultEndpoint = "https://api.cpppilot.com/v1";
        internal const string ProviderId = "cpppilot-cloud";
        internal const string TokenEnvironmentVariable = "CPPPILOT_CLOUD_TOKEN";

        public CppPilotCloudSettings(string endpoint, string token)
        {
            Endpoint = NormalizeEndpoint(endpoint)
                ?? throw new ArgumentException(
                    "Enter an HTTPS CppPilot Cloud address.",
                    nameof(endpoint));
            Token = NormalizeToken(token)
                ?? throw new ArgumentException("Enter your CppPilot Cloud token.", nameof(token));
        }

        public string Endpoint { get; }
        public string Token { get; }

        // HTTPS is required, except on the loopback interface where a local service is tested.
        internal static string? NormalizeEndpoint(string? value)
        {
            var text = value?.Trim().TrimEnd('/') ?? string.Empty;
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
                || !string.IsNullOrEmpty(uri.UserInfo)
                || !string.IsNullOrEmpty(uri.Query)
                || !string.IsNullOrEmpty(uri.Fragment))
            {
                return null;
            }

            var secure = uri.Scheme == Uri.UriSchemeHttps;
            var loopback = uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
            return secure || loopback ? text : null;
        }

        internal static string? NormalizeToken(string? value)
        {
            var token = value?.Trim() ?? string.Empty;
            if (token.Length == 0 || token.Length > 512)
            {
                return null;
            }
            foreach (var character in token)
            {
                if (character <= ' ' || character > '~')
                {
                    return null;
                }
            }
            return token;
        }

        // Codex otherwise reads the provider from the user's config.toml and would sign in
        // with ChatGPT. The token travels in the environment, never on the command line.
        // The separate Codex home has no Windows sandbox setting: without one Codex falls back
        // to blocking every command, and the unelevated sandbox cannot protect .git inside a
        // writable workspace. The elevated sandbox asks once for administrator approval.
        internal string CreateCodexArguments()
        {
            var provider = "{name = " + TomlString("CppPilot Cloud")
                + ", base_url = " + TomlString(Endpoint)
                + ", env_key = " + TomlString(TokenEnvironmentVariable)
                + ", wire_api = " + TomlString("responses") + "}";
            return " -c " + AgentMcpConfiguration.QuoteWindowsArgument(
                    "model_provider=" + TomlString(ProviderId))
                + " -c " + AgentMcpConfiguration.QuoteWindowsArgument(
                    "model_providers." + ProviderId + "=" + provider)
                + " -c " + AgentMcpConfiguration.QuoteWindowsArgument(
                    "windows.sandbox=" + TomlString("elevated"));
        }

        // A separate Codex home keeps the user's own Codex configuration, sign-in, and
        // sessions apart from CppPilot Cloud sessions.
        internal void ApplyEnvironment(StringDictionary environment)
        {
            var home = GetCodexHome();
            Directory.CreateDirectory(home);
            environment["CODEX_HOME"] = home;
            environment[TokenEnvironmentVariable] = Token;
        }

        internal static string GetCodexHome()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CppPilot",
                "cloud-codex-home");
        }

        internal static string ProtectToken(string token)
        {
            return Convert.ToBase64String(ProtectedData.Protect(
                Encoding.UTF8.GetBytes(token),
                null,
                DataProtectionScope.CurrentUser));
        }

        internal static string? UnprotectToken(string? protectedToken)
        {
            if (string.IsNullOrWhiteSpace(protectedToken))
            {
                return null;
            }
            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(protectedToken),
                    null,
                    DataProtectionScope.CurrentUser));
            }
            catch (Exception exception) when (
                exception is CryptographicException || exception is FormatException)
            {
                return null;
            }
        }

        private static string TomlString(string value)
        {
            return JsonConvert.ToString(value);
        }
    }

    internal sealed class CppPilotCloudAccount
    {
        public string Plan { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public decimal UsedUsd { get; set; }
        public decimal LimitUsd { get; set; }
        public DateTimeOffset? ResetsAt { get; set; }

        internal static CppPilotCloudAccount? Parse(string json)
        {
            try
            {
                var value = JObject.Parse(json);
                return new CppPilotCloudAccount
                {
                    Plan = (string?)value["plan"] ?? string.Empty,
                    Model = (string?)value["model"] ?? string.Empty,
                    UsedUsd = (decimal?)value["used_usd"] ?? 0,
                    LimitUsd = (decimal?)value["limit_usd"] ?? 0,
                    ResetsAt = (DateTimeOffset?)value["resets_at"]
                };
            }
            catch (Exception exception) when (
                exception is JsonException || exception is FormatException
                || exception is InvalidCastException || exception is ArgumentException)
            {
                return null;
            }
        }

        // One decimal below 10 %, so that the first actions of a month do not read as 0 %.
        internal string FormatUsedPercent(IFormatProvider culture)
        {
            var percent = LimitUsd <= 0 ? 100 : Math.Min(100, UsedUsd * 100 / LimitUsd);
            if (percent > 0 && percent < 0.1m)
            {
                return "< " + 0.1m.ToString("0.0", culture);
            }
            return percent < 10
                ? Math.Round(percent, 1).ToString("0.#", culture)
                : Math.Round(percent).ToString("0", culture);
        }
    }

    internal static class CppPilotCloudClient
    {
        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        internal static async Task<CppPilotCloudAccount?> ReadAccountAsync(
            CppPilotCloudSettings settings,
            CancellationToken cancellationToken)
        {
            using (var request = new HttpRequestMessage(
                HttpMethod.Get,
                settings.Endpoint + "/cpppilot/account"))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
                using (var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException(
                            response.StatusCode == System.Net.HttpStatusCode.Unauthorized
                                ? "CppPilot Cloud rejected the token."
                                : "CppPilot Cloud is temporarily unavailable.");
                    }
                    return CppPilotCloudAccount.Parse(
                        await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                }
            }
        }
    }
}
