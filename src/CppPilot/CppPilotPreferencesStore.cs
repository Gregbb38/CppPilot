using System;
using System.IO;
using Newtonsoft.Json;

namespace CppPilot
{
    internal sealed class CppPilotPreferences
    {
        public string TelemetryConsent { get; set; } = "Unknown";
        public bool TelemetryInvitationShown { get; set; }
        public string HomeVersionSeen { get; set; } = string.Empty;
    }

    internal sealed class CppPilotPreferencesStore
    {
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
