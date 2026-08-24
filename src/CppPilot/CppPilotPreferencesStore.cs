using System;
using System.IO;
using Newtonsoft.Json;

namespace CppPilot
{
    internal sealed class CppPilotPreferences
    {
        public int SuccessfulOperations { get; set; }
        public bool FeedbackInvitationShown { get; set; }
    }

    internal sealed class CppPilotPreferencesStore
    {
        internal const int FeedbackInvitationThreshold = 5;
        private readonly string path;

        public CppPilotPreferencesStore(string? path = null)
        {
            this.path = path ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CppPilot",
                "preferences.json");
        }

        public bool RecordSuccessfulOperation()
        {
            var preferences = Load();
            if (preferences.FeedbackInvitationShown)
            {
                return false;
            }

            preferences.SuccessfulOperations++;
            var shouldInvite = preferences.SuccessfulOperations
                >= FeedbackInvitationThreshold;
            if (shouldInvite)
            {
                preferences.FeedbackInvitationShown = true;
            }

            Save(preferences);
            return shouldInvite;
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
    }
}
