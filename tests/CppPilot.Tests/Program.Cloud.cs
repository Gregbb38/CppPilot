using System;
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
            Assert(CppPilotCloudClient.IsBrowserUrl("https://api.cpppilot.com/account")
                    && CppPilotCloudClient.IsBrowserUrl("http://127.0.0.1:5080/account")
                    && !CppPilotCloudClient.IsBrowserUrl("http://api.cpppilot.com/account")
                    && !CppPilotCloudClient.IsBrowserUrl("file:///C:/Windows/System32/calc.exe")
                    && !CppPilotCloudClient.IsBrowserUrl("account"),
                "CppPilot would open a page from CppPilot Cloud that is neither HTTPS nor local.");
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

                store.SetCloudSignIn(CppPilotCloudSettings.DefaultEndpoint, "cpk_other_token", "dev@example.com");
                store.ClearCloudSignIn();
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
                        && call.Arguments.Contains("windows.sandbox=\\\"elevated\\\""),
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
    }
}
