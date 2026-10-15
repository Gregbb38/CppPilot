using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace CppPilot
{
    public sealed class AgentPermissionGrant
    {
        public string Provider { get; set; } = string.Empty;
        public string OperationKeyHash { get; set; } = string.Empty;
        public string ProjectPath { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public DateTime GrantedAtUtc { get; set; }

        [JsonIgnore]
        public string DisplayName
        {
            get
            {
                var fingerprint = OperationKeyHash?.Length >= 8
                    ? OperationKeyHash.Substring(0, 8)
                    : OperationKeyHash ?? string.Empty;
                return Provider + " — " + Action + " — " + fingerprint
                    + " — " + ProjectPath;
            }
        }
    }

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
        public string McpConfigurationPath { get; set; } = string.Empty;
        public bool VisualStudioMcpEnabled { get; set; } = true;
        public List<AgentPermissionGrant> PersistentPermissions { get; set; } =
            new List<AgentPermissionGrant>();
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

        public bool GetVisualStudioMcpEnabled() => Load().VisualStudioMcpEnabled;
        public void SetVisualStudioMcpEnabled(bool enabled)
        {
            var preferences = Load();
            preferences.VisualStudioMcpEnabled = enabled;
            Save(preferences);
        }

        public string GetMcpConfigurationPath()
        {
            return Load().McpConfigurationPath?.Trim() ?? string.Empty;
        }

        public void SetMcpConfigurationPath(string? value)
        {
            var configurationPath = value?.Trim() ?? string.Empty;
            if (configurationPath.Length > 0)
            {
                AgentMcpConfiguration.CreateClaudeArguments(configurationPath);
                AgentMcpConfiguration.CreateCodexArguments(configurationPath);
            }
            var preferences = Load();
            preferences.McpConfigurationPath = configurationPath;
            Save(preferences);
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

        internal string GetConfiguredAgentProvider()
        {
            return AgentCliProvider.Normalize(Load().AgentProvider);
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
            return GetAgentModel(GetAgentProvider());
        }

        public string GetAgentModel(string? provider)
        {
            if (AgentCliProvider.Normalize(provider) != AgentCliProvider.Claude)
            {
                return GetCodexModel();
            }

            var model = Load().ClaudeModel?.Trim() ?? string.Empty;
            return IsValidCodexModel(model) ? model : string.Empty;
        }

        public void SetAgentModel(string? model)
        {
            SetAgentModel(Load().AgentProvider, model);
        }

        public void SetAgentModel(string? provider, string? model)
        {
            if (AgentCliProvider.Normalize(provider) != AgentCliProvider.Claude)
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

        public IReadOnlyList<AgentPermissionGrant> GetPersistentPermissions()
        {
            return NormalizeGrants(Load().PersistentPermissions).ToArray();
        }

        public bool IsAgentPermissionGranted(AgentPermissionRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }
            var projectPath = ResolvePermissionProjectPath(request.WorkingDirectory);
            var operationKeyHash = ComputePermissionKeyHash(request.PersistentScopeKey);
            return projectPath.Length > 0 && GetPersistentPermissions().Any(grant =>
                string.Equals(grant.Provider, request.Provider, StringComparison.Ordinal)
                && string.Equals(grant.OperationKeyHash, operationKeyHash, StringComparison.Ordinal)
                && string.Equals(grant.ProjectPath, projectPath, StringComparison.OrdinalIgnoreCase));
        }

        public void RememberAgentPermission(AgentPermissionRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }
            var projectPath = ResolvePermissionProjectPath(request.WorkingDirectory);
            var operationKeyHash = ComputePermissionKeyHash(request.PersistentScopeKey);
            if (projectPath.Length == 0 || string.IsNullOrWhiteSpace(request.PersistentScopeKey))
            {
                return;
            }

            var preferences = Load();
            var grants = NormalizeGrants(preferences.PersistentPermissions).ToList();
            grants.RemoveAll(grant =>
                string.Equals(grant.Provider, request.Provider, StringComparison.Ordinal)
                && string.Equals(grant.OperationKeyHash, operationKeyHash, StringComparison.Ordinal)
                && string.Equals(grant.ProjectPath, projectPath, StringComparison.OrdinalIgnoreCase));
            grants.Add(new AgentPermissionGrant
            {
                Provider = request.Provider,
                OperationKeyHash = operationKeyHash,
                ProjectPath = projectPath,
                Action = request.PersistentScopeDisplay,
                GrantedAtUtc = DateTime.UtcNow
            });
            preferences.PersistentPermissions = grants
                .OrderByDescending(grant => grant.GrantedAtUtc)
                .Take(200)
                .ToList();
            Save(preferences);
        }

        public void RevokeAgentPermission(AgentPermissionGrant grant)
        {
            if (grant == null)
            {
                return;
            }
            var preferences = Load();
            preferences.PersistentPermissions = NormalizeGrants(preferences.PersistentPermissions)
                .Where(candidate => !(
                    string.Equals(candidate.Provider, grant.Provider, StringComparison.Ordinal)
                    && string.Equals(candidate.OperationKeyHash, grant.OperationKeyHash, StringComparison.Ordinal)
                    && string.Equals(candidate.ProjectPath, grant.ProjectPath, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            Save(preferences);
        }

        public void ClearAgentPermissions()
        {
            var preferences = Load();
            preferences.PersistentPermissions = new List<AgentPermissionGrant>();
            Save(preferences);
        }

        internal static string ResolvePermissionProjectPath(string? workingDirectory)
        {
            if (string.IsNullOrWhiteSpace(workingDirectory))
            {
                return string.Empty;
            }
            try
            {
                var current = new DirectoryInfo(Path.GetFullPath(workingDirectory));
                var fallback = current.FullName;
                while (current != null)
                {
                    if (Directory.Exists(Path.Combine(current.FullName, ".git"))
                        || File.Exists(Path.Combine(current.FullName, ".git")))
                    {
                        return current.FullName;
                    }
                    current = current.Parent;
                }
                return fallback;
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is IOException
                || exception is NotSupportedException
                || exception is UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }

        internal static bool IsPermissionScopeGitRepository(string? workingDirectory)
        {
            var scope = ResolvePermissionProjectPath(workingDirectory);
            return scope.Length > 0
                && (Directory.Exists(Path.Combine(scope, ".git"))
                    || File.Exists(Path.Combine(scope, ".git")));
        }

        private static IEnumerable<AgentPermissionGrant> NormalizeGrants(
            IEnumerable<AgentPermissionGrant>? grants)
        {
            return (grants ?? Enumerable.Empty<AgentPermissionGrant>())
                .Where(grant => grant != null
                    && !string.IsNullOrWhiteSpace(grant.Provider)
                    && !string.IsNullOrWhiteSpace(grant.OperationKeyHash)
                    && !string.IsNullOrWhiteSpace(grant.ProjectPath));
        }

        private static string ComputePermissionKeyHash(string? operationKey)
        {
            using (var algorithm = SHA256.Create())
            {
                return Convert.ToBase64String(algorithm.ComputeHash(
                    Encoding.UTF8.GetBytes(operationKey ?? string.Empty)));
            }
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
