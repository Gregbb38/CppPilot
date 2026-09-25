using System;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace CppPilot
{
    internal sealed class CppPilotPreferences
    {
        public string TelemetryConsent { get; set; } = "Unknown";
        public bool TelemetryInvitationShown { get; set; }
        public string HomeVersionSeen { get; set; } = string.Empty;
        public string CodexModel { get; set; } = string.Empty;
        public string ClaudeModel { get; set; } = string.Empty;
        public string AgentProvider { get; set; } = AgentCliProvider.Codex;
        public bool AgentProviderSelected { get; set; }
        public string UiLanguage { get; set; } = string.Empty;
        public bool CrashNotificationsEnabled { get; set; } = true;
    }

    internal sealed class CppPilotPreferencesStore
    {
        private static readonly Regex CodexModelId = new Regex(
            @"^[A-Za-z0-9][A-Za-z0-9._:/-]{0,127}$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private readonly string path;

        public CppPilotPreferencesStore(string? path = null)
        {
            this.path = path ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CppPilot",
                "preferences.json");
        }

        public string GetTelemetryConsent()
        {
            return GetNormalizedTelemetryConsent(Load());
        }

        public bool ShouldInviteForTelemetry()
        {
            var preferences = Load();
            if (preferences.TelemetryInvitationShown
                || GetNormalizedTelemetryConsent(preferences) != "Unknown")
            {
                return false;
            }

            preferences.TelemetryInvitationShown = true;
            Save(preferences);
            return true;
        }

        public string GetCodexModel()
        {
            var model = Load().CodexModel?.Trim() ?? string.Empty;
            return IsValidCodexModel(model) ? model : string.Empty;
        }

        public string GetAgentProvider()
        {
            var preferences = Load();
            var preferred = AgentCliProvider.Normalize(preferences.AgentProvider);
            if (preferences.AgentProviderSelected)
            {
                return preferred;
            }

            return AgentCliProvider.ResolveAvailable(
                preferred,
                CodexCli.FindInstalledExecutable(requiresSandboxHelper: false) != null,
                ClaudeCli.FindInstalledExecutable() != null);
        }

        public void SetAgentProvider(string? provider)
        {
            var preferences = Load();
            preferences.AgentProvider = AgentCliProvider.Normalize(provider);
            preferences.AgentProviderSelected = true;
            Save(preferences);
        }

        public void SetCodexModel(string? model)
        {
            var normalized = model?.Trim() ?? string.Empty;
            if (!IsValidCodexModel(normalized))
            {
                throw new ArgumentException(
                    "Enter a valid Codex model ID using letters, numbers, '.', '-', '_', '/', or ':'.",
                    nameof(model));
            }

            var preferences = Load();
            preferences.CodexModel = normalized;
            Save(preferences);
        }

        public string GetAgentModel()
        {
            if (GetAgentProvider() != AgentCliProvider.Claude)
            {
                return GetCodexModel();
            }

            var model = Load().ClaudeModel?.Trim() ?? string.Empty;
            return IsValidCodexModel(model) ? model : string.Empty;
        }

        public void SetAgentModel(string? model)
        {
            if (AgentCliProvider.Normalize(Load().AgentProvider) != AgentCliProvider.Claude)
            {
                SetCodexModel(model);
                return;
            }

            var normalized = model?.Trim() ?? string.Empty;
            if (!IsValidCodexModel(normalized))
            {
                throw new ArgumentException("Enter a valid model ID.", nameof(model));
            }

            var preferences = Load();
            preferences.ClaudeModel = normalized;
            Save(preferences);
        }

        public string GetUiLanguage()
        {
            return NormalizeUiLanguage(Load().UiLanguage);
        }

        public void SetUiLanguage(string? language)
        {
            var normalized = NormalizeUiLanguage(language);
            if (!string.IsNullOrWhiteSpace(language)
                && normalized.Length == 0)
            {
                throw new ArgumentException("Unsupported CppPilot interface language.", nameof(language));
            }

            var preferences = Load();
            preferences.UiLanguage = normalized;
            Save(preferences);
        }

        public bool GetCrashNotificationsEnabled()
        {
            return Load().CrashNotificationsEnabled;
        }

        public void SetCrashNotificationsEnabled(bool enabled)
        {
            var preferences = Load();
            preferences.CrashNotificationsEnabled = enabled;
            Save(preferences);
        }

        internal static string NormalizeUiLanguage(string? language)
        {
            var normalized = language?.Trim().ToLowerInvariant() ?? string.Empty;
            return normalized == "en"
                || normalized == "fr"
                || normalized == "de"
                || normalized == "it"
                || normalized == "es"
                    ? normalized
                    : string.Empty;
        }

        internal static bool IsValidCodexModel(string? model)
        {
            return string.IsNullOrEmpty(model) || CodexModelId.IsMatch(model);
        }

        public void SetTelemetryConsent(bool enabled)
        {
            var preferences = Load();
            preferences.TelemetryConsent = enabled ? "Enabled" : "Disabled";
            preferences.TelemetryInvitationShown = true;
            Save(preferences);
        }

        public bool ShouldShowHome(string version)
        {
            if (string.IsNullOrWhiteSpace(version))
            {
                return false;
            }

            return !string.Equals(
                Load().HomeVersionSeen,
                version,
                StringComparison.Ordinal);
        }

        public void MarkHomeSeen(string version)
        {
            if (string.IsNullOrWhiteSpace(version))
            {
                return;
            }

            var preferences = Load();
            preferences.HomeVersionSeen = version;
            Save(preferences);
        }

        internal CppPilotPreferences Load()
        {
            try
            {
                if (!File.Exists(path))
                {
                    return new CppPilotPreferences();
                }

                return JsonConvert.DeserializeObject<CppPilotPreferences>(
                        File.ReadAllText(path))
                    ?? new CppPilotPreferences();
            }
            catch (Exception exception) when (
                exception is IOException
                || exception is UnauthorizedAccessException
                || exception is JsonException)
            {
                CppPilotLog.Info("CppPilot ignored invalid local preferences.");
                return new CppPilotPreferences();
            }
        }

        public void Clear()
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception exception) when (
                exception is IOException || exception is UnauthorizedAccessException)
            {
                CppPilotLog.Info("CppPilot could not clear local preferences.");
            }
        }

        private void Save(CppPilotPreferences preferences)
        {
            try
            {
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(
                    path,
                    JsonConvert.SerializeObject(preferences, Formatting.Indented));
            }
            catch (Exception exception) when (
                exception is IOException || exception is UnauthorizedAccessException)
            {
                CppPilotLog.Info("CppPilot could not save local preferences.");
            }
        }

        private static string GetNormalizedTelemetryConsent(CppPilotPreferences preferences)
        {
            return preferences.TelemetryConsent == "Enabled"
                || preferences.TelemetryConsent == "Disabled"
                ? preferences.TelemetryConsent
                : "Unknown";
        }
    }
}
