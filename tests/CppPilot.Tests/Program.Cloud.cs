using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static void CloudEndpointsRequireHttpsOutsideLoopback()
        {
            AssertEqual("https://api.cpppilot.com/v1",
                CppPilotCloudSettings.NormalizeEndpoint(" https://api.cpppilot.com/v1/ ") ?? "null",
                "A valid CppPilot Cloud address was rejected.");
            AssertEqual("http://127.0.0.1:5080/v1",
                CppPilotCloudSettings.NormalizeEndpoint("http://127.0.0.1:5080/v1") ?? "null",
                "A local CppPilot Cloud service could not be tested.");
            foreach (var invalid in new[]
            {
                "", "api.cpppilot.com", "http://api.cpppilot.com/v1", "ftp://127.0.0.1/v1",
                "https://user:secret@api.cpppilot.com/v1", "https://api.cpppilot.com/v1?key=1"
            })
            {
                Assert(CppPilotCloudSettings.NormalizeEndpoint(invalid) == null,
                    "An unsafe CppPilot Cloud address was accepted: " + invalid);
            }
            Assert(CppPilotCloudSettings.NormalizeToken("cpk_live_123") != null
                    && CppPilotCloudSettings.NormalizeToken("two words") == null
                    && CppPilotCloudSettings.NormalizeToken(new string('a', 513)) == null,
                "CppPilot Cloud tokens are not limited to one printable ASCII word.");
        }

        private static void CloudUsageShowsSmallPercentages()
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            string Format(decimal used, decimal limit) =>
                new CppPilotCloudAccount { UsedUsd = used, LimitUsd = limit }.FormatUsedPercent(culture);
            AssertEqual("0", Format(0, 15), "Unused CppPilot Cloud allowance was not shown as 0 %.");
            AssertEqual("< 0.1", Format(0.001m, 15), "A first small action was shown as 0 %.");
            AssertEqual("0.3", Format(0.045m, 15), "A small CppPilot Cloud usage lost its decimal.");
            AssertEqual("42", Format(6.3m, 15), "A large CppPilot Cloud usage was not rounded.");
            AssertEqual("100", Format(20, 15), "Usage over the allowance was not capped at 100 %.");

            var weekly = CppPilotCloudAccount.Parse(
                "{\"plan\":\"pro\",\"used_usd\":0.6,\"limit_usd\":4,\"weekly_used_usd\":0.7,\"weekly_limit_usd\":1.4}");
            AssertEqual("50", weekly?.FormatWeeklyUsedPercent(culture) ?? "null",
                "The weekly CppPilot Cloud usage was not read.");
            AssertEqual("15", weekly?.FormatUsedPercent(culture) ?? "null",
                "The monthly CppPilot Cloud usage changed with a weekly limit.");
            Assert(CppPilotCloudAccount.Parse("{\"plan\":\"free\",\"used_usd\":0,\"limit_usd\":0.1}")?.FormatWeeklyUsedPercent(culture) == null,
                "A plan without a weekly limit reported a weekly usage.");
        }

        private static void CloudAccountReadsEndAndOpensOnlySafePages()
        {
            var account = CppPilotCloudAccount.Parse(
                "{\"email\":\"dev@example.com\",\"plan\":\"pro\",\"used_usd\":1,\"limit_usd\":15,"
                + "\"ends_at\":\"2026-11-23T14:42:00+00:00\",\"account_url\":\"https://api.cpppilot.com/account\"}");
            AssertEqual("2026-11-23T14:42:00.0000000+00:00", account?.EndsAt?.ToUniversalTime().ToString("o") ?? "null",
                "The end of a cancelled CppPilot Cloud subscription was not read.");
            AssertEqual("https://api.cpppilot.com/account", account?.AccountUrl ?? "null",
                "The CppPilot Cloud account page was not read.");
            Assert(CppPilotCloudAccount.Parse("{\"plan\":\"free\"}")?.EndsAt == null,
                "A running CppPilot Cloud plan reported an end.");
            Assert(account?.Chat == true && CppPilotCloudAccount.Parse("{\"plan\":\"free\",\"chat\":false}")?.Chat == false,
                "Whether the CppPilot Cloud plan includes the chat was not read.");
            Assert(CppPilotCloudClient.IsBrowserUrl("https://api.cpppilot.com/account")
                    && CppPilotCloudClient.IsBrowserUrl("http://127.0.0.1:5080/account")
                    && !CppPilotCloudClient.IsBrowserUrl("http://api.cpppilot.com/account")
                    && !CppPilotCloudClient.IsBrowserUrl("file:///C:/Windows/System32/calc.exe")
                    && !CppPilotCloudClient.IsBrowserUrl("account"),
                "CppPilot would open a page from CppPilot Cloud that is neither HTTPS nor local.");
        }

        // A gzip-compressed tar like OpenAI's Codex package: a pax header, folders, and files.
        private static byte[] CreateTarGz(params (string Name, char Type, byte[] Data)[] entries)
        {
            using (var buffer = new MemoryStream())
            {
                using (var gzip = new System.IO.Compression.GZipStream(buffer, System.IO.Compression.CompressionMode.Compress, true))
                {
                    foreach (var (name, type, data) in entries)
                    {
                        var header = new byte[512];
                        System.Text.Encoding.ASCII.GetBytes(name).CopyTo(header, 0);
                        System.Text.Encoding.ASCII.GetBytes(Convert.ToString(data.Length, 8).PadLeft(11, '0') + "\0").CopyTo(header, 124);
                        header[156] = (byte)type;
                        System.Text.Encoding.ASCII.GetBytes("ustar\0").CopyTo(header, 257);
                        gzip.Write(header, 0, 512);
                        gzip.Write(data, 0, data.Length);
                        var padding = (512 - data.Length % 512) % 512;
                        gzip.Write(new byte[padding], 0, padding);
                    }
                    gzip.Write(new byte[1024], 0, 1024);
                }
                return buffer.ToArray();
            }
        }

        private static void CodexDownloadExtractsOnlyInsideItsFolder()
        {
            var directory = CreateTestDirectory();
            try
            {
                var codex = System.Text.Encoding.ASCII.GetBytes("MZ fake codex " + new string('x', 1500));
                var setup = System.Text.Encoding.ASCII.GetBytes("MZ fake setup");
                var package = Path.Combine(directory, "package");
                using (var archive = new MemoryStream(CreateTarGz(
                    ("PaxHeaders/bin", 'x', System.Text.Encoding.ASCII.GetBytes("30 mtime=1792735000.000000000\n")),
                    ("bin/", '5', Array.Empty<byte>()),
                    ("bin/codex.exe", '0', codex),
                    ("codex-resources/codex-windows-sandbox-setup.exe", '0', setup))))
                {
                    CodexDownload.ExtractPackage(archive, package);
                }
                Assert(File.ReadAllBytes(Path.Combine(package, "bin", "codex.exe")).SequenceEqual(codex)
                        && File.ReadAllBytes(Path.Combine(package, "codex-resources", "codex-windows-sandbox-setup.exe")).SequenceEqual(setup),
                    "The Codex package was not extracted with its folders.");

                foreach (var archiveBytes in new[]
                {
                    CreateTarGz(("../outside/codex.exe", '0', codex)),
                    CreateTarGz(("bin/../../outside/codex.exe", '0', codex)),
                    CreateTarGz(("C:/outside/codex.exe", '0', codex)),
                    CreateTarGz(("bin/link", '2', Array.Empty<byte>())),
                    CreateTarGz(("bin/codex.exe", '0', codex)).Take(60).ToArray()
                })
                {
                    var rejected = false;
                    try
                    {
                        using (var archive = new MemoryStream(archiveBytes))
                        {
                            CodexDownload.ExtractPackage(archive, Path.Combine(directory, "rejected"));
                        }
                    }
                    catch (Exception exception) when (exception is InvalidOperationException || exception is InvalidDataException
                        || exception is EndOfStreamException)
                    {
                        rejected = true;
                    }
                    Assert(rejected, "An unsafe or broken Codex archive was accepted.");
                }
                Assert(!Directory.Exists(Path.Combine(directory, "outside")),
                    "A name inside the Codex archive wrote outside its folder.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void DownloadedCodexIsFoundLast()
        {
            var directory = CreateTestDirectory();
            try
            {
                var localAppData = Path.Combine(directory, "LocalAppData");
                var downloaded = CodexDownload.GetExecutable(localAppData);
                var native = Path.Combine(localAppData, "Programs", "OpenAI", "Codex", "bin", "codex.exe");
                foreach (var file in new[]
                {
                    downloaded,
                    Path.Combine(Path.GetDirectoryName(downloaded)!, "..", "codex-resources", "codex-windows-sandbox-setup.exe"),
                    native,
                    Path.Combine(Path.GetDirectoryName(native)!, "codex-windows-sandbox-setup.exe")
                })
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllText(file, string.Empty);
                }
                var installations = CodexCli.FindKnownWindowsInstallations(directory, localAppData, Path.Combine(directory, "AppData"));
                var last = installations.Last();
                Assert(last.Source == "CppPilot download" && last.HasSandboxHelper,
                    "The Codex package downloaded by CppPilot is not detected as complete, or not last.");
                AssertEqual(native, CodexCli.SelectPreferredInstallation(installations, requiresSandboxHelper: true)?.Executable ?? "null",
                    "The Codex downloaded by CppPilot was preferred over the user's own installation.");
                Assert(CodexDownload.Package.Sha256.Length == 64
                        && CodexDownload.Package.Asset.StartsWith("codex-package-", StringComparison.Ordinal)
                        && CodexDownload.Package.Asset.EndsWith(".tar.gz", StringComparison.Ordinal),
                    "The Codex download does not pin OpenAI's complete Codex package.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        // A used-up ChatGPT or Claude plan offers CppPilot Cloud; a rate limit, which only asks
        // to slow down for a few seconds, does not.
        private static void OnlyAUsedUpPlanCountsAsAUsageLimit()
        {
            foreach (var message in new[]
            {
                "You've hit your usage limit. Upgrade to Pro or try again at 3:05 PM.",
                "{\"error\":{\"type\":\"usage_limit_reached\",\"resets_in_seconds\":3600}}",
                "Claude AI usage limit reached|1765000000",
                "5-hour limit reached ∙ resets 3pm",
                "You exceeded your current quota, please check your plan and billing details. insufficient_quota"
            })
            {
                Assert(AgentCli.IsUsageLimit(new InvalidOperationException(message)),
                    "A used-up plan was not recognized: " + message);
            }
            foreach (var message in new[]
            {
                "Rate limit reached for gpt-5 in organization org-x on tokens per min (TPM): Limit 30000, Used 29000.",
                "stream error: rate_limit_exceeded, retrying",
                "429 Too Many Requests: rate limit exceeded",
                "The model is overloaded."
            })
            {
                Assert(!AgentCli.IsUsageLimit(new InvalidOperationException(message)),
                    "A rate limit or another failure was taken for a used-up plan: " + message);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliOffersCloudWhenThePlanIsUsedUp()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                var none = CancellationToken.None;
                CppPilotCloudSettings? cloud = null;
                var offers = new List<string>();
                cli.ProviderProvider = () => AgentCliProvider.Codex;
                cli.CloudSettingsProvider = () => cloud;
                cli.UsageLimitReachedHandler = (provider, _) =>
                {
                    offers.Add(provider);
                    cloud = new CppPilotCloudSettings("http://127.0.0.1:5080/v1", "cpk_test_token");
                    return Task.FromResult(true);
                };
                using (new FakeCliMode(FakeAgentCli.UsageLimitMode))
                {
                    AssertEqual("codex response",
                        cli.ExplainAsync("DIAG-LIMIT", work, null, none).GetAwaiter().GetResult(),
                        "A request was not run again through CppPilot Cloud after the plan was used up.");
                }
                AssertEqual("Codex", string.Join(",", offers), "CppPilot Cloud was not offered exactly once.");
                var calls = readCalls();
                AssertEqual("2", calls.Count.ToString(), "The request was not sent again after the offer.");
                Assert(!calls[0].Arguments.Contains("provider=") && calls[1].Arguments.Contains("provider="),
                    "The second request did not use CppPilot Cloud.");

                // Declining keeps the original error; other failures never offer CppPilot Cloud.
                cloud = null;
                offers.Clear();
                cli.UsageLimitReachedHandler = (provider, _) =>
                {
                    offers.Add(provider);
                    return Task.FromResult(false);
                };
                foreach (var mode in new[] { FakeAgentCli.UsageLimitMode, FakeAgentCli.FailedTurnMode })
                {
                    string? error = null;
                    using (new FakeCliMode(mode))
                    {
                        try
                        {
                            cli.ExplainAsync("DIAG-DECLINED", work, null, none).GetAwaiter().GetResult();
                        }
                        catch (InvalidOperationException exception)
                        {
                            error = exception.Message;
                        }
                    }
                    Assert(error != null, "A failed request reported success in mode " + mode + ".");
                    readCalls();
                }
                AssertEqual("Codex", string.Join(",", offers),
                    "CppPilot Cloud was offered for a failure that is not a used-up plan.");
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliKeepsChatToPlansThatIncludeIt()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                var none = CancellationToken.None;
                var chatIncluded = false;
                cli.ProviderProvider = () => AgentCliProvider.Codex;
                cli.CloudSettingsProvider = () => new CppPilotCloudSettings("http://127.0.0.1:5080/v1", "cpk_test_token");
                cli.CloudChatAllowedProvider = (_, __) => Task.FromResult(chatIncluded);
                string? error = null;
                try
                {
                    cli.ChatAsync("CHAT-CLOUD", null, Array.Empty<string>(), work, null, none).GetAwaiter().GetResult();
                }
                catch (InvalidOperationException exception)
                {
                    error = exception.Message;
                }
                Assert(error != null && error.Contains("not included"),
                    "A chat turn ran on a CppPilot Cloud plan without the chat: " + error);
                AssertEqual("0", readCalls().Count.ToString(), "A chat turn was sent although the plan excludes the chat.");

                // Choosing CppPilot Cloud instead of signing in to ChatGPT happens during the turn,
                // after the chat was checked without Cloud.
                var cloudChosen = false;
                cli.CloudSettingsProvider = () => cloudChosen
                    ? new CppPilotCloudSettings("http://127.0.0.1:5080/v1", "cpk_test_token")
                    : null;
                cli.AuthenticationRequiredHandler = (_, __) =>
                {
                    cloudChosen = true;
                    return Task.FromResult(true);
                };
                error = null;
                using (new FakeCliMode(FakeAgentCli.SignedOutMode))
                {
                    try
                    {
                        cli.ChatAsync("CHAT-CLOUD", null, Array.Empty<string>(), work, null, none).GetAwaiter().GetResult();
                    }
                    catch (InvalidOperationException exception)
                    {
                        error = exception.Message;
                    }
                }
                Assert(error != null && error.Contains("not included"),
                    "A chat turn ran on a CppPilot Cloud plan chosen during the turn: " + error);
                Assert(!readCalls().Any(call => call.Arguments.Contains("app-server")),
                    "A chat turn was sent to CppPilot Cloud chosen during the turn although the plan excludes the chat.");

                cli.CloudSettingsProvider = () => new CppPilotCloudSettings("http://127.0.0.1:5080/v1", "cpk_test_token");
                chatIncluded = true;
                cli.ChatAsync("CHAT-CLOUD", null, Array.Empty<string>(), work, null, none).GetAwaiter().GetResult();
                Assert(readCalls().Single().Arguments.Contains("\\\"X-CppPilot-Action\\\" = \\\"chat\\\""),
                    "A chat turn did not tell CppPilot Cloud that it is a chat.");
            });
        }

        // A used-up allowance is reported in the interface language instead of Codex's raw 402,
        // and is found before Codex starts when the account says so.
        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliReportsAUsedUpCloudAllowance()
        {
            var now = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
            var monthly = CppPilotCloudQuota.Parse(
                "unexpected status 402 Payment Required: The monthly CppPilot Cloud allowance of the free plan is used up. "
                + "Upgrade from CppPilot Home > CppPilot Cloud in Visual Studio, or wait for the next month., url: https://api.cpppilot.com/v1/responses",
                now);
            Assert(monthly != null && !monthly.Weekly && monthly.CanUpgrade && monthly.Plan == "free",
                "The monthly refusal of the free plan was not recognized.");
            AssertEqual(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero).ToString("o"), monthly!.RenewsAt!.Value.ToString("o"),
                "The monthly allowance does not renew at the start of the next month.");
            var weekly = CppPilotCloudQuota.Parse(
                "unexpected status 402 Payment Required: The weekly CppPilot Cloud allowance of the pro plan is used up. "
                + "It frees up progressively over seven days, starting 2026-12-05 14:30 UTC.",
                now);
            Assert(weekly != null && weekly.Weekly && !weekly.CanUpgrade && weekly.Plan == "pro",
                "The weekly refusal of the Pro plan was not recognized.");
            AssertEqual(new DateTimeOffset(2026, 12, 5, 14, 30, 0, TimeSpan.Zero).ToString("o"), weekly!.RenewsAt!.Value.ToString("o"),
                "The weekly release time was not read.");
            Assert(CppPilotCloudQuota.Parse("You've hit your usage limit. Try again later.", now) == null
                && CppPilotCloudQuota.Parse("The model is overloaded.", now) == null,
                "A failure that is not a used-up Cloud allowance was taken for one.");

            var account = CppPilotCloudAccount.Parse(
                "{\"plan\":\"pro\",\"used_usd\":1.2,\"limit_usd\":4,\"weekly_used_usd\":1.4,\"weekly_limit_usd\":1.4,"
                + "\"weekly_releases_at\":\"2026-12-05T14:30:00Z\",\"resets_at\":\"2027-01-01T00:00:00Z\"}");
            var accountQuota = account?.ExhaustedQuota();
            Assert(accountQuota != null && accountQuota.Weekly && accountQuota.RenewsAt.HasValue,
                "The account did not report its used-up weekly allowance.");
            Assert(CppPilotCloudAccount.Parse("{\"plan\":\"free\",\"used_usd\":0.05,\"limit_usd\":0.1}")?.ExhaustedQuota() == null,
                "An account with allowance left was reported as used up.");

            var refused = AgentCli.DescribeUnavailableModel(new InvalidOperationException(
                "{\"type\":\"error\",\"status\":400,\"error\":{\"type\":\"invalid_request_error\",\"message\":\"The 'gpt-6.2-sol' model is not supported when using Codex with a ChatGPT account.\",\"code\":\"model_not_found\"}}"));
            Assert(refused != null && refused.StartsWith("Codex refused the model gpt-6.2-sol", StringComparison.Ordinal)
                && refused.Contains("AI CLI Settings"),
                "A model refused by Codex was not explained: " + refused);
            var refusedByClaude = AgentCli.DescribeUnavailableModel(new InvalidOperationException(
                "There's an issue with the selected model (claude-nonexistent-9). It may not exist or you may not have access to it."));
            Assert(refusedByClaude != null && refusedByClaude.StartsWith("Claude Code refused the model claude-nonexistent-9", StringComparison.Ordinal)
                && refusedByClaude.Contains("claude update"),
                "A model refused by Claude Code was not explained: " + refusedByClaude);
            Assert(AgentCli.DescribeUnavailableModel(new InvalidOperationException("The model is overloaded.")) == null,
                "A failure that is not a refused model was taken for one.");

            var culture = System.Globalization.CultureInfo.InvariantCulture;
            var nearlyFree = CppPilotCloudAccount.Parse(
                "{\"plan\":\"free\",\"used_usd\":0.085,\"limit_usd\":0.1,\"resets_at\":\"2027-01-01T00:00:00Z\"}")?.NearlyUsedAllowance(culture);
            Assert(nearlyFree != null && nearlyFree.Value.CanUpgrade && nearlyFree.Value.Message.StartsWith("85% of your free", StringComparison.Ordinal),
                "A free allowance used at 85 % was not announced with the upgrade: " + nearlyFree?.Message);
            var nearlyWeekly = CppPilotCloudAccount.Parse(
                "{\"plan\":\"pro\",\"used_usd\":1,\"limit_usd\":4,\"weekly_used_usd\":1.2,\"weekly_limit_usd\":1.4}")?.NearlyUsedAllowance(culture);
            Assert(nearlyWeekly != null && !nearlyWeekly.Value.CanUpgrade && nearlyWeekly.Value.Message.Contains("weekly")
                && nearlyWeekly.Value.Key.StartsWith("weekly|", StringComparison.Ordinal),
                "A weekly allowance used at 86 % was not announced.");
            Assert(CppPilotCloudAccount.Parse("{\"plan\":\"free\",\"used_usd\":0.05,\"limit_usd\":0.1}")?.NearlyUsedAllowance(culture) == null
                && CppPilotCloudAccount.Parse("{\"plan\":\"free\",\"used_usd\":0.1,\"limit_usd\":0.1}")?.NearlyUsedAllowance(culture) == null,
                "An allowance at 50 % or used up was announced as nearly used up.");

            var previousLanguage = CppPilotLocalizer.Language;
            try
            {
                CppPilotLocalizer.Configure(0x040C, "fr");
                Assert(monthly.Message.StartsWith("Votre quota CppPilot Cloud gratuit est épuisé", StringComparison.Ordinal)
                    && monthly.Message.Contains("2027"),
                    "The used-up free allowance is not explained in French with its renewal date: " + monthly.Message);
            }
            finally
            {
                CppPilotLocalizer.Configure(0x0409, previousLanguage);
            }

            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                var none = CancellationToken.None;
                var offered = new List<CppPilotCloudQuota>();
                CppPilotCloudQuota? accountState = null;
                cli.ProviderProvider = () => AgentCliProvider.Codex;
                cli.CloudSettingsProvider = () => new CppPilotCloudSettings("http://127.0.0.1:5080/v1", "cpk_test_token");
                cli.CloudQuotaProvider = (_, __) => Task.FromResult(accountState);
                cli.CloudQuotaExceededHandler = (quota, _) =>
                {
                    offered.Add(quota);
                    return Task.CompletedTask;
                };

                // Refused by the service during the request.
                string? error = null;
                using (new FakeCliMode(FakeAgentCli.CloudQuotaMode))
                {
                    try
                    {
                        cli.ExplainAsync("DIAG-QUOTA", work, null, none).GetAwaiter().GetResult();
                    }
                    catch (CppPilotCloudQuotaException exception)
                    {
                        error = exception.Message;
                    }
                }
                Assert(error != null && error.StartsWith("Your free CppPilot Cloud allowance is used up", StringComparison.Ordinal)
                    && !error.Contains("402"),
                    "A used-up allowance refused during the request was reported raw: " + error);
                AssertEqual("1", offered.Count.ToString(), "The upgrade was not offered exactly once.");
                AssertEqual("1", readCalls().Count.ToString(), "The refused request was sent more than once.");

                // Known before Codex starts: nothing is sent.
                offered.Clear();
                accountState = new CppPilotCloudQuota("free", weekly: false, now);
                error = null;
                try
                {
                    cli.ExplainAsync("DIAG-QUOTA", work, null, none).GetAwaiter().GetResult();
                }
                catch (CppPilotCloudQuotaException exception)
                {
                    error = exception.Message;
                }
                Assert(error != null && error.Contains("Upgrade to Pro"),
                    "A used-up allowance known before the request was not reported: " + error);
                AssertEqual("1", offered.Count.ToString(), "The upgrade was not offered for an allowance known to be used up.");
                Assert(!readCalls().Any(call => call.Arguments.Contains("app-server")),
                    "Codex was started although the allowance was known to be used up.");

                // Each action started with CppPilot Cloud is reported once, by name.
                var started = new List<string>();
                cli.CloudActionStarted = (_, action) => started.Add(action);
                accountState = null;
                cli.ExplainAsync("DIAG-ACTION", work, null, none).GetAwaiter().GetResult();
                cli.FixAsync("DIAG-ACTION", work, null, none).GetAwaiter().GetResult();
                readCalls();
                AssertEqual("explain-errors,fix-build", string.Join(",", started),
                    "The actions started with CppPilot Cloud were not reported once each by name.");
                started.Clear();
                cli.CloudSettingsProvider = () => null;
                cli.ExplainAsync("DIAG-ACTION", work, null, none).GetAwaiter().GetResult();
                readCalls();
                AssertEqual("0", started.Count.ToString(), "An action without CppPilot Cloud was reported.");
            });
        }

        private static void CloudTokenIsEncryptedInPreferences()
        {
            var directory = CreateTestDirectory();
            var preferencesPath = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(preferencesPath);
                Assert(store.GetCloudSettings() == null, "CppPilot Cloud is enabled by default.");
                AssertEqual(string.Empty, store.GetCloudAccount(), "An account is signed in by default.");
                var rejected = false;
                try
                {
                    store.SetCloudSettings(true, CppPilotCloudSettings.DefaultEndpoint);
                }
                catch (ArgumentException)
                {
                    rejected = true;
                }
                Assert(rejected, "CppPilot Cloud was enabled without signing in.");

                store.SetCloudSignIn("http://127.0.0.1:5080/v1", "cpk_secret_token", "dev@example.com");
                Assert(!File.ReadAllText(preferencesPath).Contains("cpk_secret_token"),
                    "The CppPilot Cloud token was saved in clear text.");
                var settings = store.GetCloudSettings();
                AssertEqual("cpk_secret_token", settings?.Token ?? "null",
                    "Signing in did not turn CppPilot Cloud on with the issued token.");
                AssertEqual("http://127.0.0.1:5080/v1", settings?.Endpoint ?? "null",
                    "The CppPilot Cloud address was not saved.");
                AssertEqual("dev@example.com", store.GetCloudAccount(),
                    "The signed-in CppPilot Cloud account is not shown.");

                store.SetCloudSettings(false, "http://127.0.0.1:5080/v1");
                Assert(store.GetCloudSettings() == null && store.GetCloudSignIn() != null,
                    "Turning CppPilot Cloud off signed out.");
                store.SetCloudSettings(true, "http://127.0.0.1:5080/v1");
                Assert(store.GetCloudSettings() != null, "CppPilot Cloud could not be turned on again.");

                // The token belongs to the service that issued it.
                store.SetCloudSettings(false, CppPilotCloudSettings.DefaultEndpoint);
                Assert(store.GetCloudSignIn() == null && store.GetCloudAccount().Length == 0,
                    "Changing the CppPilot Cloud address kept the token of the previous service.");

                // The chat is hidden only while CppPilot Cloud runs Codex on a plan without it.
                store.SetAgentProvider(AgentCliProvider.Codex);
                store.SetCloudSignIn(CppPilotCloudSettings.DefaultEndpoint, "cpk_other_token", "dev@example.com");
                Assert(store.IsChatAvailable(), "The chat was hidden before the plan was known.");
                store.SetCloudChatIncluded(false);
                Assert(!store.IsChatAvailable(), "The chat stayed visible on a plan without it.");
                store.SetCloudSettings(false, CppPilotCloudSettings.DefaultEndpoint);
                Assert(store.IsChatAvailable(), "The chat stayed hidden with the user's own Codex account.");
                store.SetCloudSettings(true, CppPilotCloudSettings.DefaultEndpoint);
                store.SetAgentProvider(AgentCliProvider.Claude);
                Assert(store.IsChatAvailable(), "The chat stayed hidden with Claude.");
                store.SetAgentProvider(AgentCliProvider.Codex);
                store.ClearCloudSignIn();
                Assert(store.IsChatAvailable() && store.GetCloudChatIncluded(),
                    "Signing out kept the chat hidden.");
                Assert(store.GetCloudSignIn() == null && store.GetCloudSettings() == null,
                    "Signing out of CppPilot Cloud kept the token.");
                AssertEqual(CppPilotCloudSettings.DefaultEndpoint, store.GetCloudEndpoint(),
                    "The default CppPilot Cloud address was not kept.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The console regression runner has no synchronization context.")]
        private static void AgentCliRoutesCodexThroughCloud()
        {
            UsingFakeAgentClis((cli, work, imagePath, readCalls) =>
            {
                var none = CancellationToken.None;
                var signInRequested = false;
                cli.ProviderProvider = () => AgentCliProvider.Codex;
                cli.ModelOverrideProvider = () => "codex-model";
                cli.AuthenticationRequiredHandler = (_, __) =>
                {
                    signInRequested = true;
                    return Task.FromResult(false);
                };
                cli.CloudSettingsProvider = () =>
                    new CppPilotCloudSettings("http://127.0.0.1:5080/v1", "cpk_test_token");
                using (new FakeCliMode(FakeAgentCli.SignedOutMode))
                {
                    AssertEqual("codex response",
                        cli.ExplainAsync("DIAG-CLOUD", work, null, none).GetAwaiter().GetResult(),
                        "A CppPilot Cloud request did not complete.");
                }

                var call = readCalls().Single();
                Assert(!signInRequested, "CppPilot Cloud asked for an OpenAI sign-in.");
                Assert(call.Arguments.Contains("model_provider=\\\"cpppilot-cloud\\\"")
                        && call.Arguments.Contains("base_url = \\\"http://127.0.0.1:5080/v1\\\"")
                        && call.Arguments.Contains("env_key = \\\"CPPPILOT_CLOUD_TOKEN\\\"")
                        && call.Arguments.Contains("wire_api = \\\"responses\\\"")
                        && call.Arguments.Contains("windows.sandbox=\\\"elevated\\\"")
                        && call.Arguments.Contains("\\\"X-CppPilot-Action\\\" = \\\"task\\\""),
                    "Codex did not receive the CppPilot Cloud provider: " + call.Arguments);
                Assert(call.Arguments.Contains(" token=cpk_test_token ")
                        && call.Arguments.Contains(" home=" + (Environment.GetEnvironmentVariable("CODEX_HOME") ?? string.Empty)
                            .Replace("\\", "\\\\") + "\""),
                    "Codex did not receive the CppPilot Cloud token, or its Codex home changed: " + call.Arguments);
                Assert(!call.Arguments.Contains("codex-model"),
                    "A local model choice overrode the CppPilot Cloud plan: " + call.Arguments);
                Assert(!Environment.CommandLine.Contains("cpk_test_token"),
                    "The CppPilot Cloud token leaked into a command line.");
            });
        }

        // The account has its own page in the tool window, offered on Home while no AI CLI is
        // installed; the service address is the same for everyone and is never shown.
        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The view completes synchronously before its task is read.")]
        private static void CloudPageShowsTheActionsOfTheAccount()
        {
            RunOnStaThread(() =>
            {
                System.Windows.Visibility Shown(System.Windows.Controls.UserControl view, string name) =>
                    ((System.Windows.UIElement)view.FindName(name)).Visibility;
                const System.Windows.Visibility Visible = System.Windows.Visibility.Visible;

                var signedOut = new CppPilotCloudView(string.Empty);
                Assert(Shown(signedOut, "UseButton") == Visible
                        && Shown(signedOut, "StopButton") != Visible
                        && Shown(signedOut, "AccountButton") != Visible
                        && Shown(signedOut, "SignOutButton") != Visible,
                    "The CppPilot Cloud page offers account actions without an account.");

                var inUse = new CppPilotCloudView("dev@example.com", "Pro plan", inUse: true);
                Assert(Shown(inUse, "UseButton") != Visible
                        && Shown(inUse, "StopButton") == Visible
                        && Shown(inUse, "AccountButton") == Visible
                        && Shown(inUse, "SignOutButton") == Visible,
                    "The CppPilot Cloud page does not match an account in use.");
                inUse.Cancel();
                AssertEqual(CppPilotCloudChoice.Close.ToString(), inUse.Completion.GetAwaiter().GetResult().ToString(),
                    "Cancelling the CppPilot Cloud page returned the wrong action.");

                var settings = new AgentCliSettingsView("Ready", string.Empty, Array.Empty<string>(),
                    cloudAccount: "dev@example.com");
                Assert(settings.FindName("CloudEndpointTextBox") == null && settings.FindName("CloudButton") != null,
                    "AI CLI settings still edits the CppPilot Cloud account instead of opening its page.");

                var control = new CppPilotToolWindowControl();
                var card = (System.Windows.UIElement)control.FindName("HomeCloudCard");
                var button = (System.Windows.UIElement)control.FindName("HomeCloudButton");
                control.UpdateHomeCloud(cliDetected: false);
                Assert(card.Visibility == Visible && button.Visibility != Visible,
                    "Home does not offer CppPilot Cloud while no AI CLI is installed.");
                control.UpdateHomeCloud(cliDetected: true);
                Assert(card.Visibility != Visible && button.Visibility == Visible,
                    "Home does not keep CppPilot Cloud within reach beside an installed AI CLI.");
            });
        }
    }
}
