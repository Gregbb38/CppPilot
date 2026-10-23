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

        private static void CloudTokenIsEncryptedInPreferences()
        {
            var directory = CreateTestDirectory();
            var preferencesPath = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(preferencesPath);
                Assert(store.GetCloudSettings() == null, "CppPilot Cloud is enabled by default.");
                var rejected = false;
                try
                {
                    store.SetCloudSettings(true, CppPilotCloudSettings.DefaultEndpoint, string.Empty);
                }
                catch (ArgumentException)
                {
                    rejected = true;
                }
                Assert(rejected, "CppPilot Cloud was enabled without a token.");

                store.SetCloudSettings(true, "http://127.0.0.1:5080/v1", "cpk_secret_token");
                Assert(!File.ReadAllText(preferencesPath).Contains("cpk_secret_token"),
                    "The CppPilot Cloud token was saved in clear text.");
                var settings = store.GetCloudSettings();
                AssertEqual("cpk_secret_token", settings?.Token ?? "null",
                    "The saved CppPilot Cloud token could not be read back.");
                AssertEqual("http://127.0.0.1:5080/v1", settings?.Endpoint ?? "null",
                    "The CppPilot Cloud address was not saved.");

                store.SetCloudSettings(false, CppPilotCloudSettings.DefaultEndpoint, string.Empty);
                Assert(store.GetCloudSettings() == null && store.HasCloudToken(),
                    "Disabling CppPilot Cloud did not keep the token for later.");
                AssertEqual(CppPilotCloudSettings.DefaultEndpoint, store.GetCloudEndpoint(),
                    "The default CppPilot Cloud address was not restored.");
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
                        && call.Arguments.Contains(" home=" + CppPilotCloudSettings.GetCodexHome()
                            .Replace("\\", "\\\\")),
                    "Codex did not receive the CppPilot Cloud token and home: " + call.Arguments);
                Assert(!call.Arguments.Contains("codex-model"),
                    "A local model choice overrode the CppPilot Cloud plan: " + call.Arguments);
                Assert(!Environment.CommandLine.Contains("cpk_test_token"),
                    "The CppPilot Cloud token leaked into a command line.");
            });
        }
    }
}
