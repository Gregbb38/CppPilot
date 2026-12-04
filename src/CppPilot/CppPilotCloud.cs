using System;
using System.Collections.Specialized;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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
        // A Codex home without a Windows sandbox setting blocks every command, and the
        // unelevated sandbox cannot protect .git inside a writable workspace. The elevated
        // sandbox asks once for administrator approval.
        // The action header lets the service apply the plan to chat turns: Codex sends it with
        // every request of this app-server.
        internal string CreateCodexArguments(bool chat = false)
        {
            var provider = "{name = " + TomlString("CppPilot Cloud")
                + ", base_url = " + TomlString(Endpoint)
                + ", env_key = " + TomlString(TokenEnvironmentVariable)
                + ", wire_api = " + TomlString("responses")
                + ", http_headers = {" + TomlString("X-CppPilot-Action") + " = "
                + TomlString(chat ? "chat" : "task") + "}}";
            return " -c " + AgentMcpConfiguration.QuoteWindowsArgument(
                    "model_provider=" + TomlString(ProviderId))
                + " -c " + AgentMcpConfiguration.QuoteWindowsArgument(
                    "model_providers." + ProviderId + "=" + provider)
                + " -c " + AgentMcpConfiguration.QuoteWindowsArgument(
                    "windows.sandbox=" + TomlString("elevated"));
        }

        // Codex keeps its usual home. The elevated sandbox stores the passwords of its
        // machine-wide Windows accounts in the Codex home that set it up, so a second home
        // would reset them for the other one and ask for administrator approval again each
        // time CppPilot and the user's own Codex alternate.
        internal void ApplyEnvironment(StringDictionary environment)
        {
            environment[TokenEnvironmentVariable] = Token;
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
        public string Email { get; set; } = string.Empty;
        public string Plan { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;

        // Whether the plan includes the AI chat.
        public bool Chat { get; set; } = true;
        public decimal UsedUsd { get; set; }
        public decimal LimitUsd { get; set; }

        // The last seven days, for plans with a weekly limit; null otherwise.
        public decimal? WeeklyUsedUsd { get; set; }
        public decimal? WeeklyLimitUsd { get; set; }

        // When the oldest spending of the last seven days stops counting, for weekly plans.
        public DateTimeOffset? WeeklyReleasesAt { get; set; }
        public DateTimeOffset? ResetsAt { get; set; }

        // When a cancelled subscription ends, or null.
        public DateTimeOffset? EndsAt { get; set; }
        public string AccountUrl { get; set; } = string.Empty;

        internal static CppPilotCloudAccount? Parse(string json)
        {
            try
            {
                var value = JObject.Parse(json);
                return new CppPilotCloudAccount
                {
                    Email = (string?)value["email"] ?? string.Empty,
                    Plan = (string?)value["plan"] ?? string.Empty,
                    Model = (string?)value["model"] ?? string.Empty,
                    Chat = (bool?)value["chat"] ?? true,
                    UsedUsd = (decimal?)value["used_usd"] ?? 0,
                    LimitUsd = (decimal?)value["limit_usd"] ?? 0,
                    WeeklyUsedUsd = (decimal?)value["weekly_used_usd"],
                    WeeklyLimitUsd = (decimal?)value["weekly_limit_usd"],
                    WeeklyReleasesAt = (DateTimeOffset?)value["weekly_releases_at"],
                    ResetsAt = (DateTimeOffset?)value["resets_at"],
                    EndsAt = (DateTimeOffset?)value["ends_at"],
                    AccountUrl = (string?)value["account_url"] ?? string.Empty
                };
            }
            catch (Exception exception) when (
                exception is JsonException || exception is FormatException
                || exception is InvalidCastException || exception is ArgumentException)
            {
                return null;
            }
        }

        // The allowance that refuses the next request, or null while the plan has some left.
        // The service checks the weekly allowance first, like this.
        internal CppPilotCloudQuota? ExhaustedQuota()
        {
            if (WeeklyLimitUsd is decimal weeklyLimit && (WeeklyUsedUsd ?? 0) >= weeklyLimit)
            {
                return new CppPilotCloudQuota(Plan, weekly: true, WeeklyReleasesAt);
            }
            return LimitUsd > 0 && UsedUsd >= LimitUsd
                ? new CppPilotCloudQuota(Plan, weekly: false, ResetsAt)
                : null;
        }

        // The share of an allowance from which CppPilot warns that it will soon be used up.
        internal const decimal NearlyUsedShare = 0.8m;

        // The message for an allowance used at 80 % or more but not used up, or null. The weekly
        // allowance comes first, as in ExhaustedQuota. The key changes with the period, so the
        // message is shown once per period.
        internal (string Key, string Message, bool CanUpgrade)? NearlyUsedAllowance(IFormatProvider culture)
        {
            if (WeeklyLimitUsd is decimal weeklyLimit && weeklyLimit > 0
                && (WeeklyUsedUsd ?? 0) >= weeklyLimit * NearlyUsedShare && (WeeklyUsedUsd ?? 0) < weeklyLimit)
            {
                return ("weekly|" + Plan + "|" + WeeklyReleasesAt?.ToString("o", CultureInfo.InvariantCulture),
                    CppPilotLocalizer.Format(
                        "{0}% of the weekly allowance of your CppPilot Cloud plan is used. It frees up progressively over seven days.",
                        FormatWeeklyUsedPercent(culture)!), false);
            }
            if (LimitUsd > 0 && UsedUsd >= LimitUsd * NearlyUsedShare && UsedUsd < LimitUsd)
            {
                var key = "monthly|" + Plan + "|" + ResetsAt?.ToString("o", CultureInfo.InvariantCulture);
                return string.Equals(Plan, "free", StringComparison.OrdinalIgnoreCase)
                    ? (key, CppPilotLocalizer.Format(
                        "{0}% of your free CppPilot Cloud allowance for this month is used.",
                        FormatUsedPercent(culture)), true)
                    : (key, CppPilotLocalizer.Format(
                        "{0}% of the monthly allowance of your CppPilot Cloud plan is used.",
                        FormatUsedPercent(culture)), false);
            }
            return null;
        }

        internal string FormatUsedPercent(IFormatProvider culture) => FormatPercent(UsedUsd, LimitUsd, culture);

        // Null for plans without a weekly limit.
        internal string? FormatWeeklyUsedPercent(IFormatProvider culture) =>
            WeeklyLimitUsd is decimal limit ? FormatPercent(WeeklyUsedUsd ?? 0, limit, culture) : null;

        // One decimal below 10 %, so that the first actions of a period do not read as 0 %.
        private static string FormatPercent(decimal used, decimal limit, IFormatProvider culture)
        {
            var percent = limit <= 0 ? 100 : Math.Min(100, used * 100 / limit);
            if (percent > 0 && percent < 0.1m)
            {
                return "< " + 0.1m.ToString("0.0", culture);
            }
            return percent < 10
                ? Math.Round(percent, 1).ToString("0.#", culture)
                : Math.Round(percent).ToString("0", culture);
        }
    }

    // A used-up allowance of the user's CppPilot Cloud plan. Codex reports the service's
    // refusal as "unexpected status 402 Payment Required: <message>"; the message names the
    // plan and, for the weekly allowance, when it starts to free up.
    internal sealed class CppPilotCloudQuota
    {
        private static readonly Regex PlanPattern = new Regex(
            @"CppPilot Cloud allowance of the (?<plan>[A-Za-z0-9_-]+) plan is used up", RegexOptions.CultureInvariant);
        private static readonly Regex ReleasePattern = new Regex(
            @"starting (?<date>\d{4}-\d{2}-\d{2} \d{2}:\d{2}) UTC", RegexOptions.CultureInvariant);

        internal CppPilotCloudQuota(string plan, bool weekly, DateTimeOffset? renewsAt)
        {
            Plan = plan ?? string.Empty;
            Weekly = weekly;
            RenewsAt = renewsAt;
        }

        public string Plan { get; }
        public bool Weekly { get; }

        // When the monthly allowance renews, or when the weekly one starts to free up.
        public DateTimeOffset? RenewsAt { get; }

        // Only the monthly allowance of the free plan is lifted by upgrading.
        public bool CanUpgrade => !Weekly && string.Equals(Plan, "free", StringComparison.OrdinalIgnoreCase);

        internal static CppPilotCloudQuota? Parse(string? text, DateTimeOffset now)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }
            var weekly = text!.IndexOf("cpppilot_weekly_quota_exceeded", StringComparison.Ordinal) >= 0
                || text.IndexOf("weekly CppPilot Cloud allowance", StringComparison.Ordinal) >= 0;
            var monthly = text.IndexOf("cpppilot_quota_exceeded", StringComparison.Ordinal) >= 0
                || text.IndexOf("monthly CppPilot Cloud allowance", StringComparison.Ordinal) >= 0;
            if (!weekly && !monthly)
            {
                return null;
            }
            var plan = PlanPattern.Match(text);
            if (weekly)
            {
                var release = ReleasePattern.Match(text);
                DateTimeOffset? releasesAt = release.Success && DateTimeOffset.TryParseExact(
                    release.Groups["date"].Value + " +00:00", "yyyy-MM-dd HH:mm zzz",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                    ? parsed
                    : (DateTimeOffset?)null;
                return new CppPilotCloudQuota(plan.Success ? plan.Groups["plan"].Value : string.Empty, true, releasesAt);
            }
            var utc = now.UtcDateTime;
            var nextMonth = new DateTimeOffset(utc.Year, utc.Month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(1);
            return new CppPilotCloudQuota(plan.Success ? plan.Groups["plan"].Value : string.Empty, false, nextMonth);
        }

        internal string Message
        {
            get
            {
                var culture = CppPilotLocalizer.Culture;
                if (Weekly)
                {
                    return RenewsAt is DateTimeOffset release
                        ? CppPilotLocalizer.Format(
                            "The weekly allowance of your CppPilot Cloud plan is used up. It frees up progressively over seven days, starting {0}.",
                            release.ToLocalTime().ToString("g", culture))
                        : CppPilotLocalizer.Text(
                            "The weekly allowance of your CppPilot Cloud plan is used up. It frees up progressively over seven days.");
                }
                var renewal = RenewsAt?.ToLocalTime().ToString("D", culture);
                if (CanUpgrade)
                {
                    return renewal == null
                        ? CppPilotLocalizer.Text("Your free CppPilot Cloud allowance is used up for this month. Upgrade to Pro to continue, or wait for next month.")
                        : CppPilotLocalizer.Format("Your free CppPilot Cloud allowance is used up for this month. Upgrade to Pro to continue, or wait until {0}.", renewal);
                }
                return renewal == null
                    ? CppPilotLocalizer.Text("The monthly allowance of your CppPilot Cloud plan is used up. It renews next month.")
                    : CppPilotLocalizer.Format("The monthly allowance of your CppPilot Cloud plan is used up. It renews on {0}.", renewal);
            }
        }
    }

    internal sealed class CppPilotCloudQuotaException : InvalidOperationException
    {
        internal CppPilotCloudQuotaException(CppPilotCloudQuota quota, Exception? inner = null)
            : base(quota.Message, inner)
        {
            Quota = quota;
        }

        public CppPilotCloudQuota Quota { get; }
    }

    internal sealed class CppPilotCloudSignIn
    {
        public string Session { get; set; } = string.Empty;
        public string UserCode { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public TimeSpan ExpiresIn { get; set; }
        public TimeSpan Interval { get; set; }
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
            var json = await SendAsync(HttpMethod.Get, settings.Endpoint, "/cpppilot/account",
                settings.Token, null, cancellationToken).ConfigureAwait(false);
            return CppPilotCloudAccount.Parse(json);
        }

        // Signing in works like a device authorization: the browser page approves the session,
        // and CppPilot polls it with a secret that never leaves Visual Studio.
        internal static async Task<CppPilotCloudSignIn> StartSignInAsync(
            string endpoint,
            CancellationToken cancellationToken)
        {
            // The computer name lets the account page tell the signed-in installations apart.
            var value = JObject.Parse(await SendAsync(HttpMethod.Post, endpoint, "/cpppilot/auth/start",
                null, new JObject { ["device"] = Environment.MachineName }, cancellationToken).ConfigureAwait(false));
            var url = (string?)value["url"] ?? string.Empty;
            if (!IsBrowserUrl(url))
            {
                throw new InvalidOperationException("CppPilot Cloud is temporarily unavailable.");
            }
            return new CppPilotCloudSignIn
            {
                Session = (string?)value["session"] ?? string.Empty,
                UserCode = (string?)value["user_code"] ?? string.Empty,
                Url = url,
                ExpiresIn = TimeSpan.FromSeconds((int?)value["expires_in"] ?? 900),
                Interval = TimeSpan.FromSeconds(Math.Max(1, (int?)value["interval"] ?? 3))
            };
        }

        // Returns the token once the browser approved the sign-in, or null while it is pending.
        internal static async Task<(string Token, string Email)?> PollSignInAsync(
            string endpoint,
            string session,
            CancellationToken cancellationToken)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Post, endpoint + "/cpppilot/auth/poll")
            {
                Content = new StringContent(
                    new JObject { ["session"] = session }.ToString(Formatting.None),
                    Encoding.UTF8,
                    "application/json")
            })
            using (var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false))
            {
                if (response.StatusCode == System.Net.HttpStatusCode.Accepted)
                {
                    return null;
                }
                if (response.StatusCode == System.Net.HttpStatusCode.Gone)
                {
                    throw new InvalidOperationException("The CppPilot Cloud sign-in expired. Start it again.");
                }
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException("CppPilot Cloud is temporarily unavailable.");
                }
                var value = JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                var token = CppPilotCloudSettings.NormalizeToken((string?)value["token"])
                    ?? throw new InvalidOperationException("CppPilot Cloud is temporarily unavailable.");
                return (token, (string?)value["email"] ?? string.Empty);
            }
        }

        // Pages opened in the browser come from the service: only HTTPS, or HTTP on this computer.
        internal static bool IsBrowserUrl(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var page)
                && (page.Scheme == Uri.UriSchemeHttps || (page.Scheme == Uri.UriSchemeHttp && page.IsLoopback));
        }

        internal static async Task RevokeAsync(
            CppPilotCloudSettings settings,
            CancellationToken cancellationToken)
        {
            await SendAsync(HttpMethod.Post, settings.Endpoint, "/cpppilot/auth/revoke",
                settings.Token, new JObject(), cancellationToken).ConfigureAwait(false);
        }

        // Steps of the Codex download that CppPilot Cloud counts as anonymous daily totals: the
        // service checks the token but records neither the account nor any detail.
        internal const string CodexDownloadOffered = "codex-download-offered";
        internal const string CodexDownloadDeclined = "codex-download-declined";
        internal const string CodexDownloadSucceeded = "codex-download-succeeded";
        internal const string CodexDownloadFailed = "codex-download-failed";

        // Never waited for and never fails: a count must not slow down or break the setup.
        internal static void ReportEvent(CppPilotCloudSettings? settings, string name)
        {
            if (settings == null)
            {
                return;
            }
            _ = Task.Run(async () =>
            {
                try
                {
                    using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                    {
                        await SendAsync(HttpMethod.Post, settings.Endpoint, "/cpppilot/events",
                            settings.Token, new JObject { ["name"] = name }, timeout.Token).ConfigureAwait(false);
                    }
                }
                catch (Exception exception) when (
                    exception is HttpRequestException || exception is InvalidOperationException
                    || exception is OperationCanceledException)
                {
                }
            });
        }

        private static async Task<string> SendAsync(
            HttpMethod method,
            string endpoint,
            string path,
            string? token,
            JObject? body,
            CancellationToken cancellationToken)
        {
            using (var request = new HttpRequestMessage(method, endpoint + path))
            {
                if (token != null)
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                }
                if (body != null)
                {
                    request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                }
                using (var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException(
                            response.StatusCode == System.Net.HttpStatusCode.Unauthorized
                                ? "CppPilot Cloud rejected the token. Sign in again."
                                : "CppPilot Cloud is temporarily unavailable.");
                    }
                    return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
            }
        }
    }
}
