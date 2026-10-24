using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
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
        public string HomeVersionSeen { get; set; } = string.Empty;
        public string CodexModel { get; set; } = string.Empty;
        public string ClaudeModel { get; set; } = string.Empty;
        public string AgentProvider { get; set; } = AgentCliProvider.Codex;
        public bool AgentProviderSelected { get; set; }
        public string UiLanguage { get; set; } = string.Empty;
        public bool CrashNotificationsEnabled { get; set; } = true;
        public List<string> CrashDumpSymbolFolders { get; set; } = new List<string>();
        public CrashDumpSymbolBackup? CrashDumpSymbolBackup { get; set; }
        public string McpConfigurationPath { get; set; } = string.Empty;
        public bool VisualStudioMcpEnabled { get; set; } = true;
        public bool CloudEnabled { get; set; }
        public string CloudEndpoint { get; set; } = string.Empty;
        // Encrypted with DPAPI for the current Windows user.
        public string CloudToken { get; set; } = string.Empty;
        public string CloudEmail { get; set; } = string.Empty;

        // Whether the signed-in plan includes the AI chat, as last reported by the service.
        public bool CloudChatIncluded { get; set; } = true;
        public List<AgentPermissionGrant> PersistentPermissions { get; set; } =
            new List<AgentPermissionGrant>();

        // Defaults returned because the file could not be read; saving them would erase it.
        [JsonIgnore]
        internal bool NotLoaded { get; set; }
    }

    internal sealed class CppPilotPreferencesStore
    {
        private const int MaximumFileAttempts = 5;
        private const int FileRetryDelayMilliseconds = 20;
        private static readonly Regex CodexModelId = new Regex(
            @"^[A-Za-z0-9][A-Za-z0-9._:/-]{0,127}$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private readonly string path;
        private readonly string mutexName;

        public CppPilotPreferencesStore(string? path = null)
        {
            this.path = path ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CppPilot",
                "preferences.json");
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(this.path).ToUpperInvariant()));
                mutexName = @"Local\CppPilot.Preferences." + BitConverter.ToString(hash, 0, 12).Replace("-", string.Empty);
            }
        }

        public bool GetVisualStudioMcpEnabled() => Load().VisualStudioMcpEnabled;
        public void SetVisualStudioMcpEnabled(bool enabled)
        {
            var preferences = Load();
            preferences.VisualStudioMcpEnabled = enabled;
            Save(preferences);
        }

        // The CppPilot Cloud settings Codex uses, or null when Codex uses the user's own account.
        public CppPilotCloudSettings? GetCloudSettings()
        {
            var preferences = Load();
            return preferences.CloudEnabled ? GetCloudSignIn(preferences) : null;
        }

        // The signed-in account, even while Codex uses the user's own account.
        public CppPilotCloudSettings? GetCloudSignIn() => GetCloudSignIn(Load());

        public bool GetCloudEnabled() => Load().CloudEnabled;

        public string GetCloudEndpoint() => GetCloudEndpoint(Load());

        // The email of the signed-in account, or an empty string.
        public string GetCloudAccount()
        {
            var preferences = Load();
            return GetCloudSignIn(preferences) == null
                ? string.Empty
                : (preferences.CloudEmail.Length > 0 ? preferences.CloudEmail : "CppPilot Cloud");
        }

        private static CppPilotCloudSettings? GetCloudSignIn(CppPilotPreferences preferences)
        {
            var token = CppPilotCloudSettings.UnprotectToken(preferences.CloudToken);
            var endpoint = CppPilotCloudSettings.NormalizeEndpoint(GetCloudEndpoint(preferences));
            return token != null && endpoint != null ? new CppPilotCloudSettings(endpoint, token) : null;
        }

        // A token is only valid for the service that issued it: changing the address signs out,
        // so that the token is never sent to another server.
        public void SetCloudSettings(bool enabled, string? endpoint)
        {
            var normalizedEndpoint = CppPilotCloudSettings.NormalizeEndpoint(endpoint)
                ?? throw new ArgumentException("Enter an HTTPS CppPilot Cloud address.", nameof(endpoint));
            var preferences = Load();
            if (!string.Equals(normalizedEndpoint, GetCloudEndpoint(preferences), StringComparison.Ordinal))
            {
                preferences.CloudToken = string.Empty;
                preferences.CloudEmail = string.Empty;
            }
            if (enabled && CppPilotCloudSettings.UnprotectToken(preferences.CloudToken) == null)
            {
                throw new ArgumentException("Sign in to CppPilot Cloud first.", nameof(enabled));
            }
            preferences.CloudEnabled = enabled;
            preferences.CloudEndpoint = StoredEndpoint(normalizedEndpoint);
            Save(preferences);
        }

        // Signing in also turns CppPilot Cloud on.
        public void SetCloudSignIn(string endpoint, string token, string email)
        {
            var normalizedEndpoint = CppPilotCloudSettings.NormalizeEndpoint(endpoint)
                ?? throw new ArgumentException("Enter an HTTPS CppPilot Cloud address.", nameof(endpoint));
            var normalizedToken = CppPilotCloudSettings.NormalizeToken(token)
                ?? throw new ArgumentException("CppPilot Cloud is temporarily unavailable.", nameof(token));
            var preferences = Load();
            preferences.CloudEndpoint = StoredEndpoint(normalizedEndpoint);
            preferences.CloudToken = CppPilotCloudSettings.ProtectToken(normalizedToken);
            preferences.CloudEmail = email.Trim();
            preferences.CloudEnabled = true;
            Save(preferences);
        }

        public void ClearCloudSignIn()
        {
            var preferences = Load();
            preferences.CloudToken = string.Empty;
            preferences.CloudEmail = string.Empty;
            preferences.CloudEnabled = false;
            preferences.CloudChatIncluded = true;
            Save(preferences);
        }

        public bool GetCloudChatIncluded() => Load().CloudChatIncluded;

        public void SetCloudChatIncluded(bool included)
        {
            var preferences = Load();
            if (preferences.CloudChatIncluded != included)
            {
                preferences.CloudChatIncluded = included;
                Save(preferences);
            }
        }

        // The AI chat is hidden while CppPilot Cloud runs Codex on a plan without the chat.
        public bool IsChatAvailable()
        {
            var preferences = Load();
            return preferences.CloudChatIncluded
                || !preferences.CloudEnabled
                || GetCloudSignIn(preferences) == null
                || GetAgentProvider() == AgentCliProvider.Claude;
        }

        private static string StoredEndpoint(string endpoint) =>
            endpoint == CppPilotCloudSettings.DefaultEndpoint ? string.Empty : endpoint;

        private static string GetCloudEndpoint(CppPilotPreferences preferences)
        {
            return string.IsNullOrWhiteSpace(preferences.CloudEndpoint)
                ? CppPilotCloudSettings.DefaultEndpoint
                : preferences.CloudEndpoint.Trim();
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

        // The symbol folders of the last crash dump analysis, offered again next time.
        public IReadOnlyList<string> GetCrashDumpSymbolFolders()
        {
            return (Load().CrashDumpSymbolFolders ?? new List<string>())
                .Where(folder => !string.IsNullOrWhiteSpace(folder))
                .Take(20)
                .ToArray();
        }

        public void SetCrashDumpSymbolFolders(IEnumerable<string> folders)
        {
            var preferences = Load();
            preferences.CrashDumpSymbolFolders = folders.Take(20).ToList();
            Save(preferences);
        }

        public CrashDumpSymbolBackup? GetCrashDumpSymbolBackup() => Load().CrashDumpSymbolBackup;

        public void SetCrashDumpSymbolBackup(CrashDumpSymbolBackup backup)
        {
            var preferences = Load();
            preferences.CrashDumpSymbolBackup = backup;
            Save(preferences);
        }

        public void ClearCrashDumpSymbolBackup()
        {
            var preferences = Load();
            if (preferences.CrashDumpSymbolBackup == null)
            {
                return;
            }
            preferences.CrashDumpSymbolBackup = null;
            Save(preferences);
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

        // Every Visual Studio instance of the user shares this file, and several threads of one
        // instance read it while another saves. A read that still fails after a few attempts
        // returns defaults that must never be saved over the real file.
        internal CppPilotPreferences Load()
        {
            return WithFileLock(LoadUnlocked);
        }

        // Serializes access across threads and Visual Studio instances: a reader must not see
        // the file while it is being replaced.
        private T WithFileLock<T>(Func<T> action)
        {
            using (var mutex = new Mutex(false, mutexName))
            {
                var owned = false;
                try
                {
                    try
                    {
                        owned = mutex.WaitOne(TimeSpan.FromSeconds(2));
                    }
                    catch (AbandonedMutexException)
                    {
                        owned = true;
                    }

                    // After a timeout, the retries below still protect the user's settings.
                    return action();
                }
                finally
                {
                    if (owned)
                    {
                        mutex.ReleaseMutex();
                    }
                }
            }
        }

        private CppPilotPreferences LoadUnlocked()
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    if (!File.Exists(path))
                    {
                        return new CppPilotPreferences();
                    }

                    string json;
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(stream))
                    {
                        json = reader.ReadToEnd();
                    }
                    return JsonConvert.DeserializeObject<CppPilotPreferences>(json)
                        ?? new CppPilotPreferences();
                }
                catch (Exception exception) when (
                    exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is JsonException)
                {
                    if (attempt < MaximumFileAttempts)
                    {
                        Thread.Sleep(FileRetryDelayMilliseconds * attempt);
                        continue;
                    }

                    // A file that stays unreadable is kept; invalid JSON may be replaced.
                    CppPilotLog.Info("CppPilot ignored invalid local preferences.");
                    return new CppPilotPreferences { NotLoaded = !(exception is JsonException) };
                }
            }
        }

        public void Clear()
        {
            WithFileLock(() =>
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
                return true;
            });
        }

        private void Save(CppPilotPreferences preferences)
        {
            WithFileLock(() => SaveUnlocked(preferences));
        }

        private bool SaveUnlocked(CppPilotPreferences preferences)
        {
            if (preferences.NotLoaded)
            {
                CppPilotLog.Info("CppPilot did not save local preferences because they could not be read.");
                return false;
            }

            var json = JsonConvert.SerializeObject(preferences, Formatting.Indented);
            var directory = Path.GetDirectoryName(path);
            var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    // Readers see the old or the new file, never a partially written one.
                    File.WriteAllText(temporaryPath, json);
                    if (File.Exists(path))
                    {
                        File.Replace(temporaryPath, path, null);
                    }
                    else
                    {
                        File.Move(temporaryPath, path);
                    }
                    return true;
                }
                catch (Exception exception) when (
                    exception is IOException || exception is UnauthorizedAccessException)
                {
                    if (attempt < MaximumFileAttempts)
                    {
                        Thread.Sleep(FileRetryDelayMilliseconds * attempt);
                        continue;
                    }

                    CppPilotLog.Info("CppPilot could not save local preferences.");
                    return false;
                }
                finally
                {
                    try
                    {
                        if (File.Exists(temporaryPath))
                        {
                            File.Delete(temporaryPath);
                        }
                    }
                    catch (Exception exception) when (
                        exception is IOException || exception is UnauthorizedAccessException)
                    {
                    }
                }
            }
        }
    }
}
