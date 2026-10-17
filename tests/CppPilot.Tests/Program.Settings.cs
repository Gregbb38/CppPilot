using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static void PreferenceUpdatesPreserveOtherReleaseSettings()
        {
            var directory = CreateTestDirectory();
            var preferencesPath = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(preferencesPath);
                store.SetCodexModel("team/review-model");
                store.SetUiLanguage("fr");
                store.SetTelemetryConsent(true);
                store.SetCrashNotificationsEnabled(false);

                var reloaded = new CppPilotPreferencesStore(preferencesPath);
                AssertEqual("team/review-model", reloaded.GetCodexModel(),
                    "Saving crash preferences erased the 1.3 model setting.");
                AssertEqual("fr", reloaded.GetUiLanguage(),
                    "Saving crash preferences erased the 1.5 language setting.");
                AssertEqual("Enabled", reloaded.GetTelemetryConsent(),
                    "Saving crash preferences erased telemetry consent.");
                Assert(!reloaded.GetCrashNotificationsEnabled(),
                    "The 1.6 crash preference was not retained with other settings.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        // Several Visual Studio instances and threads share preferences.json. A read that fails
        // must not lead to defaults being saved over the user's settings.
        private static void PreferencesSurviveConcurrentAndLockedAccess()
        {
            var directory = CreateTestDirectory();
            var path = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(path);
                store.SetTelemetryConsent(true);
                store.SetUiLanguage("de");

                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    store.SetCrashNotificationsEnabled(false);
                }
                var afterLock = new CppPilotPreferencesStore(path);
                AssertEqual("Enabled", afterLock.GetTelemetryConsent(),
                    "Saving while the file was locked replaced the preferences with defaults.");
                AssertEqual("de", afterLock.GetUiLanguage(),
                    "Saving while the file was locked erased the language.");

                // A second instance reads continuously while this one saves.
                var failures = 0;
                var stop = false;
                var reader = new System.Threading.Thread(() =>
                {
                    var other = new CppPilotPreferencesStore(path);
                    while (!System.Threading.Volatile.Read(ref stop))
                    {
                        if (other.GetUiLanguage() != "de")
                        {
                            System.Threading.Interlocked.Increment(ref failures);
                        }
                    }
                });
                reader.Start();
                for (var index = 0; index < 200; index++)
                {
                    store.SetCrashNotificationsEnabled(index % 2 == 0);
                }
                System.Threading.Volatile.Write(ref stop, true);
                reader.Join();
                Assert(failures == 0, "A concurrent reader saw missing or partial preferences " + failures + " time(s).");
                AssertEqual("Enabled", new CppPilotPreferencesStore(path).GetTelemetryConsent(),
                    "Concurrent saves lost the telemetry consent.");
                Assert(!Directory.GetFiles(directory, "*.tmp").Any(), "Saving left temporary preference files behind.");

                File.WriteAllText(path, "{");
                store.SetUiLanguage("it");
                AssertEqual("it", new CppPilotPreferencesStore(path).GetUiLanguage(),
                    "Invalid preferences could not be replaced by a new save.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void CodexModelPreferenceIsValidatedAndPersisted()
        {
            var directory = CreateTestDirectory();
            var path = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(path);
                AssertEqual(string.Empty, store.GetCodexModel(),
                    "Codex did not use its default model initially.");
                store.SetCodexModel("openai/gpt-5.3-codex");
                AssertEqual("openai/gpt-5.3-codex", store.GetCodexModel(),
                    "The selected Codex model was not persisted.");
                store.SetCodexModel(string.Empty);
                AssertEqual(string.Empty, store.GetCodexModel(),
                    "The Codex default could not be restored.");

                var rejected = false;
                try
                {
                    store.SetCodexModel("model\" --dangerous");
                }
                catch (ArgumentException)
                {
                    rejected = true;
                }

                Assert(rejected, "An unsafe Codex model ID was accepted.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void AgentProviderPreferencesRemainIndependent()
        {
            var directory = CreateTestDirectory();
            var path = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(path);
                AssertEqual(AgentCliProvider.Codex,
                    AgentCliProvider.Normalize(store.Load().AgentProvider),
                    "Codex was not the backward-compatible default provider.");
                store.SetCodexModel("gpt-codex");
                store.SetAgentProvider(AgentCliProvider.Claude);
                AssertEqual(AgentCliProvider.Claude, store.GetAgentProvider(),
                    "An explicit Claude selection was replaced by automatic detection.");
                store.SetAgentModel("sonnet");
                AssertEqual("sonnet", store.Load().ClaudeModel,
                    "The Claude model was not persisted.");
                AssertEqual("sonnet", store.GetAgentModel(AgentCliProvider.Claude),
                    "The provider-specific Claude model could not be read independently.");
                store.SetAgentProvider(AgentCliProvider.Codex);
                AssertEqual("gpt-codex", store.GetAgentModel(),
                    "Selecting Claude overwrote the Codex model.");
                AssertEqual("sonnet", store.GetAgentModel(AgentCliProvider.Claude),
                    "Switching back to Codex hid the saved Claude model.");
                Assert(AgentCli.UsesClaudeProvider(
                        AgentCliProvider.Claude,
                        AgentCliProvider.Codex),
                    "An active Claude chat did not override the newly configured provider.");
                Assert(!AgentCli.UsesClaudeProvider(
                        AgentCliProvider.Codex,
                        AgentCliProvider.Claude),
                    "An active Codex chat was rerouted through Claude.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void AgentProviderFallsBackToTheOnlyAvailableCli()
        {
            AssertEqual(
                AgentCliProvider.Claude,
                AgentCliProvider.ResolveAvailable(
                    AgentCliProvider.Codex,
                    codexAvailable: false,
                    claudeAvailable: true),
                "CppPilot did not fall back to the only installed Claude CLI.");
            AssertEqual(
                AgentCliProvider.Codex,
                AgentCliProvider.ResolveAvailable(
                    AgentCliProvider.Claude,
                    codexAvailable: true,
                    claudeAvailable: false),
                "CppPilot did not fall back to the only installed Codex CLI.");
            AssertEqual(
                AgentCliProvider.Claude,
                AgentCliProvider.ResolveAvailable(
                    AgentCliProvider.Claude,
                    codexAvailable: true,
                    claudeAvailable: true),
                "CppPilot ignored the selected provider when both CLIs were installed.");
        }

        private static void ExplicitAgentProviderSelectionIsSticky()
        {
            var directory = CreateTestDirectory();
            var path = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(path);
                store.SetAgentProvider(AgentCliProvider.Claude);
                Assert(store.Load().AgentProviderSelected,
                    "Selecting Claude did not mark the provider as an explicit choice.");
                AssertEqual(AgentCliProvider.Claude, store.GetAgentProvider(),
                    "CppPilot did not preserve an explicit Claude selection.");

                store.SetAgentProvider(AgentCliProvider.Codex);
                AssertEqual(AgentCliProvider.Codex, store.GetAgentProvider(),
                    "CppPilot did not preserve an explicit Codex selection.");
            }
            finally
            {
                DeleteTestDirectory(directory);
            }
        }

        private static void OperationMetadataUsesSelectedAgentDefaultModel()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                control.SetAgentProvider(AgentCliProvider.Claude);
                control.SetOperationActive(true);
                try
                {
                    Assert(control.OperationMetadataText.Text.Contains("Model: Claude default")
                            && !control.OperationMetadataText.Text.Contains("Codex default"),
                        "A Claude operation initially displayed the Codex default model.");

                    control.AppendActivity("Claude model: claude-opus-5-5.");
                    Assert(control.OperationMetadataText.Text.Contains(
                            "Model: claude-opus-5-5"),
                        "Claude's reported model did not replace its default label.");
                }
                finally
                {
                    control.SetOperationActive(false);
                }
            });
        }

        private static void CodexSettingsExposeModelSelection()
        {
            var root = FindRepositoryRoot();
            var document = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "AgentCliSettingsDialog.xaml"));
            var selector = document.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name"
                    && attribute.Value == "ModelComboBox"));
            Assert(
                (selector.Attribute("Style")?.Value ?? string.Empty)
                    .Contains("ComboBoxStyleKey"),
                "The Codex model selector no longer follows the Visual Studio theme.");
            Assert(document.Descendants().Any(element =>
                    (element.Attribute("Content")?.Value ?? string.Empty) == "Save settings"),
                "Codex Settings no longer exposes its save action.");
            foreach (var actionRow in new[]
            {
                "SettingsToolActionsPanel",
                "SettingsConfirmationActionsPanel"
            })
            {
                Assert(document.Descendants().Any(element => element.Attributes().Any(attribute =>
                        attribute.Name.LocalName == "Name" && attribute.Value == actionRow)),
                    "AI CLI settings no longer separates its crowded actions into two rows.");
            }
            var languageSelector = document.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name"
                    && attribute.Value == "LanguageComboBox"));
            Assert((languageSelector.Attribute("Style")?.Value ?? string.Empty)
                    .Contains("ComboBoxStyleKey"),
                "The interface language selector does not follow the Visual Studio theme.");
        }

        private static void CodexSettingsKeepsCustomModelAvailable()
        {
            RunOnStaThread(() =>
            {
                var dialog = new AgentCliSettingsDialog(
                    "Signed in",
                    "team/custom-codex",
                    new[] { "gpt-5.3-codex", "GPT-5.3-CODEX" });
                var models = dialog.ModelComboBox.Items
                    .Cast<string>()
                    .ToArray();

                AssertEqual("team/custom-codex", dialog.ModelComboBox.Text,
                    "A saved custom model was not selected when reopening Codex Settings.");
                Assert(models.Contains("Codex default")
                        && models.Contains("team/custom-codex"),
                    "Codex Settings dropped either the default or the saved custom model.");
                AssertEqual("3", models.Length.ToString(),
                    "Codex Settings did not deduplicate model names case-insensitively.");
            });
        }

        private static void SettingsExposeCodexAndClaudeProviders()
        {
            RunOnStaThread(() =>
            {
                var dialog = new AgentCliSettingsDialog(
                    "Ready",
                    "sonnet-custom",
                    new[] { "gpt-current" },
                    selectedProvider: AgentCliProvider.Claude,
                    claudeInstalled: false,
                    codexModel: "gpt-saved",
                    claudeModel: "sonnet-custom",
                    codexModels: new[] { "gpt-current" });
                var providers = dialog.ProviderComboBox.Items.Cast<string>().ToArray();
                Assert(providers.SequenceEqual(new[]
                    {
                        AgentCliProvider.Codex,
                        AgentCliProvider.Claude
                    }),
                    "The settings dialog does not offer both supported CLIs.");
                AssertEqual(AgentCliProvider.Claude, dialog.SelectedProvider,
                    "The selected Claude provider was not restored.");
                AssertEqual("sonnet-custom", dialog.ModelComboBox.Text,
                    "Claude's saved model was not presented correctly.");
                Assert(dialog.InstallButton.Visibility == System.Windows.Visibility.Visible,
                    "A missing Claude CLI did not expose the official install guide action.");
                AssertEqual(
                    "https://code.claude.com/docs/en/getting-started#install-claude-code",
                    CppPilotLinks.ClaudeCodeInstallation,
                    "The Claude install action no longer targets the official guide.");
                dialog.ProviderComboBox.SelectedItem = AgentCliProvider.Codex;
                Assert(dialog.InstallButton.Visibility == System.Windows.Visibility.Collapsed,
                    "The install guide remained visible for an installed provider.");
                AssertEqual("gpt-saved", dialog.ModelComboBox.Text,
                    "Switching to Codex did not restore its independent saved model.");
                Assert(dialog.ModelComboBox.Items.Cast<string>().Contains("gpt-current"),
                    "Switching to Codex did not restore its advertised model catalog.");
                dialog.ProviderComboBox.SelectedItem = AgentCliProvider.Claude;
                AssertEqual("sonnet-custom", dialog.ModelComboBox.Text,
                    "Switching back to Claude lost its saved model.");
                Assert(!dialog.ModelComboBox.Items.Cast<string>().Contains("gpt-current"),
                    "Claude's model list still contains a Codex-only model.");
            });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD002:Avoid problematic synchronous waits",
            Justification = "The dialog is closed synchronously before reading its completed task.")]
        private static void SettingsDialogRemainsModeless()
        {
            RunOnStaThread(() =>
            {
                var owner = new System.Windows.Window();
                var dialog = new AgentCliSettingsDialog(
                    "Ready",
                    string.Empty,
                    Array.Empty<string>());
                try
                {
                    owner.Show();
                    var completion = dialog.ShowModelessAsync(owner);
                    Assert(owner.IsEnabled,
                        "Opening AI CLI settings disabled its owner window.");
                    Assert(dialog.IsVisible && ReferenceEquals(dialog.Owner, owner),
                        "AI CLI settings was not shown as an owned modeless window.");
                    dialog.Close();
                    AssertEqual(
                        AgentCliSettingsChoice.Close.ToString(),
                        completion.GetAwaiter().GetResult().ToString(),
                        "Closing modeless AI CLI settings returned the wrong action.");
                }
                finally
                {
                    if (dialog.IsVisible)
                    {
                        dialog.Close();
                    }
                    owner.Close();
                }
            });
        }

        private static void LegacyPreferencesSurviveUpgrade()
        {
            var directory = CreateTestDirectory();
            var preferencesPath = Path.Combine(directory, "preferences.json");
            try
            {
                File.WriteAllText(
                    preferencesPath,
                    "{\"SuccessfulOperations\":4,\"RemovedLegacySetting\":true}");
                var store = new CppPilotPreferencesStore(preferencesPath);
                AssertEqual("Unknown", store.GetTelemetryConsent(),
                    "Legacy preferences unexpectedly enabled telemetry.");
                AssertEqual(string.Empty, store.GetCodexModel(),
                    "Legacy preferences unexpectedly selected a Codex model.");
                AssertEqual(string.Empty, store.GetUiLanguage(),
                    "Legacy preferences unexpectedly selected an interface language.");
                Assert(store.GetCrashNotificationsEnabled(),
                    "Legacy preferences unexpectedly disabled crash notifications.");
                store.SetTelemetryConsent(true);
                AssertEqual("Enabled", store.GetTelemetryConsent(),
                    "New preferences could not replace the legacy preference format.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void CorruptPreferencesRecoverSafely()
        {
            var directory = CreateTestDirectory();
            var preferencesPath = Path.Combine(directory, "preferences.json");
            try
            {
                File.WriteAllText(preferencesPath, "{not valid json");
                var preferences = new CppPilotPreferencesStore(preferencesPath).Load();
                AssertEqual("Unknown", preferences.TelemetryConsent,
                    "Corrupt preferences did not recover to telemetry disabled by default.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
