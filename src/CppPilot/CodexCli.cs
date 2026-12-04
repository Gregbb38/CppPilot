using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CppPilot
{
    // Codex-specific installation discovery, compatibility and sign-in checks, command-line
    // arguments, and JSON event parsing.
    internal static class CodexCli
    {
        internal const string ExecutableEnvironmentVariable = "CPPPILOT_CODEX_PATH";

        private static readonly object InstallationCacheLock = new object();

        private static readonly TimeSpan InstallationCacheDuration = TimeSpan.FromMinutes(2);

        private static CodexInstallationInfo? cachedInstallation;

        private static DateTime cachedInstallationUtc;

        private static readonly object CompatibilityCacheLock = new object();

        private static string? compatibleExecutable;

        private static DateTime compatibleExecutableTimestampUtc;

        private static readonly Regex CommandFilePath = new Regex(
            @"(?:""(?<double>[^""]+\.(?:c|cc|cpp|cxx|h|hh|hpp|hxx|ini|json|xml|yml|yaml|toml|md|txt|cmake|vcxproj|sln|props|targets))"""
                + @"|'(?<single>[^']+\.(?:c|cc|cpp|cxx|h|hh|hpp|hxx|ini|json|xml|yml|yaml|toml|md|txt|cmake|vcxproj|sln|props|targets))'"
                + @"|(?<plain>(?:[A-Za-z]:)?[A-Za-z0-9_./\\-]+\.(?:c|cc|cpp|cxx|h|hh|hpp|hxx|ini|json|xml|yml|yaml|toml|md|txt|cmake|vcxproj|sln|props|targets))(?![A-Za-z0-9_]))",
            RegexOptions.Compiled
                | RegexOptions.CultureInvariant
                | RegexOptions.IgnoreCase);

        private static readonly Regex ConfiguredModel = new Regex(
            @"(?m)^\s*model\s*=\s*[""'](?<model>[^""']+)[""']",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static string? FindInstalledExecutable(bool requiresSandboxHelper)
        {
            try
            {
                return ResolveInstallation(requiresSandboxHelper, forceRefresh: false).Executable;
            }
            catch (FileNotFoundException)
            {
                return null;
            }
        }

        public static Task<CodexInstallationInfo?> FindInstallationAsync(
            bool requiresSandboxHelper,
            bool forceRefresh,
            CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return ResolveInstallation(requiresSandboxHelper, forceRefresh);
                }
                catch (FileNotFoundException)
                {
                    return null;
                }
            }, cancellationToken);
        }

        public static void ClearInstallationCache()
        {
            lock (InstallationCacheLock)
            {
                cachedInstallation = null;
                cachedInstallationUtc = DateTime.MinValue;
            }

            lock (CompatibilityCacheLock)
            {
                compatibleExecutable = null;
                compatibleExecutableTimestampUtc = DateTime.MinValue;
            }
        }

        public static async Task<CodexCompatibilityResult> CheckCompatibilityAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            var timestamp = File.GetLastWriteTimeUtc(executable);
            lock (CompatibilityCacheLock)
            {
                if (string.Equals(
                        compatibleExecutable,
                        executable,
                        StringComparison.OrdinalIgnoreCase)
                    && compatibleExecutableTimestampUtc == timestamp)
                {
                    return new CodexCompatibilityResult(Array.Empty<string>());
                }
            }

            var result = CodexCompatibility.Evaluate(await ReadHelpAsync(
                executable,
                "app-server --help",
                cancellationToken));
            if (result.IsSupported)
            {
                lock (CompatibilityCacheLock)
                {
                    compatibleExecutable = executable;
                    compatibleExecutableTimestampUtc = timestamp;
                }
            }

            return result;
        }

        public static string? GetExecutableValidationError(
            string executable,
            bool requiresSandboxHelper)
        {
            if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
            {
                return "The selected codex.exe does not exist.";
            }

            if (requiresSandboxHelper && !HasWindowsSandboxHelper(executable))
            {
                return "This Codex installation is incomplete. "
                    + "codex-windows-sandbox-setup.exe must be located next to codex.exe.";
            }

            return null;
        }

        internal static async Task<bool> CheckAuthenticationAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = "login status",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            AddCodexDirectoryToPath(startInfo, executable);

            using (var process = new Process { StartInfo = startInfo })
            {
                try
                {
                    process.Start();
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException(
                        "CppPilot could not check Codex CLI authentication.",
                        exception);
                }

                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                using (timeout.Token.Register(() => TryKill(process)))
                {
                    timeout.CancelAfter(AgentProcessTree.StartupTimeout);
                    await Task.Run(() => process.WaitForExit());
                    await AgentProcessTree.WhenDrainedAsync(outputTask, errorTask);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (timeout.IsCancellationRequested)
                    {
                        throw AgentProcessTree.CreateStartupTimeoutException("Codex CLI", "checking its sign-in");
                    }
                }

                return process.ExitCode == 0;
            }
        }

        internal static string GetCommandActivityStatus(string command)
        {
            var commandSummary = SummarizeCommand(command);
            var fileNames = GetCommandFileNames(command);
            var fileLabel = FormatFileNames(fileNames);
            string status;
            if (ContainsAny(
                command,
                "git diff",
                "git status",
                "git log",
                "git show",
                "git merge-base",
                "git rev-list"))
            {
                status = fileLabel == null
                    ? "Codex is examining Git history and branch changes..."
                    : "Codex is checking Git changes for " + fileLabel + "...";
            }
            else if (ContainsAny(
                command,
                "msbuild",
                "dotnet build",
                "dotnet test",
                "cmake --build",
                "ctest",
                "ninja",
                "pytest",
                "npm test"))
            {
                status = fileLabel == null
                    ? "Codex is running a targeted validation..."
                    : "Codex is validating " + fileLabel + "...";
            }
            else if (ContainsAny(
                command,
                "get-content",
                "select-string",
                "findstr",
                "readfile"))
            {
                status = fileLabel == null
                    ? "Codex is reading relevant code..."
                    : "Codex is inspecting " + fileLabel + "...";
            }
            else if (ContainsAny(command, "rg --files", "get-childitem", "dir "))
            {
                status = fileLabel == null
                    ? "Codex is locating relevant files..."
                    : "Codex is locating " + fileLabel + "...";
            }
            else if (ContainsAny(command, "rg ", "findstr", "select-string"))
            {
                status = fileLabel == null
                    ? "Codex is searching for relevant symbols and references..."
                    : "Codex is searching references in " + fileLabel + "...";
            }
            else
            {
                status = fileLabel == null
                    ? "Codex is inspecting workspace context..."
                    : "Codex is working with " + fileLabel + "...";
            }

            return commandSummary.Length == 0
                ? status
                : status.TrimEnd('.') + ": " + commandSummary;
        }

        private static string SummarizeCommand(string? command)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                return string.Empty;
            }

            const int maximumLength = 180;
            var summary = new StringBuilder(Math.Min(command!.Length, maximumLength));
            var previousWasSpace = false;
            foreach (var character in command)
            {
                if (char.IsWhiteSpace(character) || char.IsControl(character))
                {
                    if (!previousWasSpace && summary.Length > 0)
                    {
                        summary.Append(' ');
                    }
                    previousWasSpace = true;
                }
                else
                {
                    summary.Append(character);
                    previousWasSpace = false;
                }

                if (summary.Length >= maximumLength)
                {
                    return summary.ToString().TrimEnd() + "...";
                }
            }

            return summary.ToString().TrimEnd();
        }

        internal static IReadOnlyList<string> GetCommandFileNames(string command)
        {
            var result = new List<string>();
            foreach (Match match in CommandFilePath.Matches(command ?? string.Empty))
            {
                var path = match.Groups["double"].Success
                    ? match.Groups["double"].Value
                    : match.Groups["single"].Success
                        ? match.Groups["single"].Value
                        : match.Groups["plain"].Value;
                var fileName = GetFileNameFromUntrustedText(path);
                if (fileName.Length > 0
                    && !result.Contains(fileName, StringComparer.OrdinalIgnoreCase))
                {
                    result.Add(fileName);
                }
            }

            return result;
        }

        private static string GetFileNameFromUntrustedText(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            // Codex reports command text, not necessarily a valid Windows path.
            // Extracting the last segment manually avoids Path.GetFileName throwing
            // for quotes, wildcards, shell operators, or other invalid path characters.
            var trimmed = path.Trim().Trim('"', '\'');
            var separatorIndex = Math.Max(
                trimmed.LastIndexOf('/'),
                trimmed.LastIndexOf('\\'));
            return separatorIndex >= 0 && separatorIndex + 1 < trimmed.Length
                ? trimmed.Substring(separatorIndex + 1)
                : separatorIndex < 0
                    ? trimmed
                    : string.Empty;
        }

        internal static string GetConfiguredModel(string workingDirectory)
        {
            var model = ReadConfiguredModel(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".codex",
                "config.toml"));
            if (!string.IsNullOrWhiteSpace(workingDirectory))
            {
                var projectModel = ReadConfiguredModel(Path.Combine(
                    workingDirectory,
                    ".codex",
                    "config.toml"));
                if (!string.IsNullOrWhiteSpace(projectModel))
                {
                    model = projectModel;
                }
            }

            return string.IsNullOrWhiteSpace(model) ? "account default" : model!;
        }

        private static string? ReadConfiguredModel(string configPath)
        {
            try
            {
                if (!File.Exists(configPath))
                {
                    return null;
                }

                var match = ConfiguredModel.Match(File.ReadAllText(configPath));
                return match.Success ? match.Groups["model"].Value.Trim() : null;
            }
            catch (Exception exception)
            {
                CppPilotLog.Error(
                    "CppPilot could not read the Codex model configuration.",
                    exception);
                return null;
            }
        }

        private static string? FormatFileNames(IReadOnlyList<string> fileNames)
        {
            if (fileNames.Count == 0)
            {
                return null;
            }

            const int displayedFileCount = 3;
            var displayed = fileNames.Take(displayedFileCount).ToArray();
            var label = displayed.Length == 1
                ? displayed[0]
                : displayed.Length == 2
                    ? displayed[0] + " and " + displayed[1]
                    : displayed[0] + ", " + displayed[1] + ", and " + displayed[2];
            var remaining = fileNames.Count - displayed.Length;
            return remaining > 0
                ? label + " and " + remaining + " more"
                : label;
        }

        private static bool ContainsAny(string value, params string[] candidates)
        {
            return candidates.Any(candidate => value.IndexOf(
                candidate,
                StringComparison.OrdinalIgnoreCase) >= 0);
        }

        internal static void ReportProgress(IProgress<string>? progress, string line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                progress?.Report(line);
            }
        }

        private static CodexInstallationInfo ResolveInstallation(
            bool requiresSandboxHelper,
            bool forceRefresh)
        {
            if (!forceRefresh)
            {
                lock (InstallationCacheLock)
                {
                    if (cachedInstallation != null
                        && DateTime.UtcNow - cachedInstallationUtc < InstallationCacheDuration
                        && File.Exists(cachedInstallation.Executable)
                        && (!requiresSandboxHelper || cachedInstallation.HasSandboxHelper))
                    {
                        return cachedInstallation;
                    }
                }
            }

            var candidates = new List<CodexInstallationInfo>();
            var configuredPath = Environment.GetEnvironmentVariable(ExecutableEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
            {
                candidates.Add(new CodexInstallationInfo(
                    configuredPath,
                    "CPPPILOT_CODEX_PATH",
                    HasWindowsSandboxHelper(configuredPath)));
            }

            candidates.AddRange(FindAllOnPath("codex.exe")
                .Select(path => new CodexInstallationInfo(
                    path,
                    "Windows PATH",
                    HasWindowsSandboxHelper(path))));

            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            candidates.AddRange(FindKnownWindowsInstallations(
                userProfile,
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)));

            var extensionDirectories = new[]
            {
                Path.Combine(userProfile, ".vscode", "extensions"),
                Path.Combine(userProfile, ".vscode-insiders", "extensions"),
                Path.Combine(userProfile, ".cursor", "extensions")
            };

            candidates.AddRange(extensionDirectories
                .Where(Directory.Exists)
                .SelectMany(directory => EnumerateCodexExecutables(directory))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .Select(path => new CodexInstallationInfo(
                    path,
                    GetEditorSource(path),
                    HasWindowsSandboxHelper(path))));

            var distinctCandidates = candidates
                .GroupBy(candidate => candidate.Executable, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToArray();
            var match = SelectPreferredInstallation(
                distinctCandidates,
                requiresSandboxHelper,
                ReadInstalledVersion);

            if (match != null)
            {
                lock (InstallationCacheLock)
                {
                    cachedInstallation = match;
                    cachedInstallationUtc = DateTime.UtcNow;
                }

                return match;
            }

            throw new FileNotFoundException(
                requiresSandboxHelper
                    ? "CppPilot could not find a complete Codex installation containing "
                        + "codex-windows-sandbox-setup.exe."
                    : "CppPilot could not find the Codex CLI.");
        }

        internal static IReadOnlyList<CodexInstallationInfo> FindKnownWindowsInstallations(
            string userProfile,
            string localApplicationData,
            string applicationData)
        {
            var candidates = new List<CodexInstallationInfo>();
            void Add(string path, string source)
            {
                if (File.Exists(path))
                {
                    candidates.Add(new CodexInstallationInfo(
                        path,
                        source,
                        HasWindowsSandboxHelper(path)));
                }
            }

            if (!string.IsNullOrWhiteSpace(localApplicationData))
            {
                Add(Path.Combine(localApplicationData,
                        "Programs", "OpenAI", "Codex", "bin", "codex.exe"),
                    "Codex Windows installer");
                Add(Path.Combine(localApplicationData,
                        "Microsoft", "WinGet", "Links", "codex.exe"),
                    "WinGet");
            }
            if (!string.IsNullOrWhiteSpace(userProfile))
            {
                Add(Path.Combine(userProfile, ".local", "bin", "codex.exe"),
                    "Codex user installation");
            }
            if (!string.IsNullOrWhiteSpace(applicationData))
            {
                var npmDirectory = Path.Combine(applicationData, "npm");
                Add(Path.Combine(npmDirectory, "codex.exe"), "npm");
                var npmPackageDirectory = Path.Combine(
                    npmDirectory,
                    "node_modules",
                    "@openai",
                    "codex");
                candidates.AddRange(EnumerateExecutables(npmPackageDirectory, "codex.exe")
                    .Select(path => new CodexInstallationInfo(
                        path,
                        "npm package",
                        HasWindowsSandboxHelper(path))));
            }
            // Last: an installation the user made stays preferred over the Codex CppPilot
            // downloaded, unless the download is newer.
            if (!string.IsNullOrWhiteSpace(localApplicationData))
            {
                Add(CodexDownload.GetExecutable(localApplicationData), "CppPilot download");
            }

            return candidates;
        }

        // A complete installation is preferred, and among them the newest Codex: a newer Codex
        // supports the models a newer one wrote in config.toml, for example the VS Code
        // extension's. CPPPILOT_CODEX_PATH stays first; equal or unknown versions keep the order.
        internal static CodexInstallationInfo? SelectPreferredInstallation(
            IEnumerable<CodexInstallationInfo> candidates,
            bool requiresSandboxHelper,
            Func<string, Version?>? versionOf = null)
        {
            var available = candidates.ToArray();
            var complete = available.Where(candidate => candidate.HasSandboxHelper).ToArray();
            if (complete.Length == 0)
            {
                return requiresSandboxHelper ? null : available.FirstOrDefault();
            }
            if (versionOf == null
                || string.Equals(complete[0].Source, ExecutableEnvironmentVariable, StringComparison.Ordinal))
            {
                return complete[0];
            }

            var best = complete[0];
            var bestVersion = versionOf(best.Executable);
            foreach (var candidate in complete.Skip(1))
            {
                var version = versionOf(candidate.Executable);
                if (version != null && (bestVersion == null || version > bestVersion))
                {
                    best = candidate;
                    bestVersion = version;
                }
            }
            return best;
        }

        private static readonly Regex VersionNumber = new Regex(
            @"(?<!\d)(\d+)\.(\d+)\.(\d+)", RegexOptions.CultureInvariant);

        private static readonly object VersionCacheLock = new object();

        private static readonly Dictionary<string, (DateTime Timestamp, Version? Version)> VersionCache =
            new Dictionary<string, (DateTime, Version?)>(StringComparer.OrdinalIgnoreCase);

        // "codex-cli 0.173.0-alpha.4.1" is 0.173.0.
        internal static Version? ParseVersion(string? text)
        {
            var match = VersionNumber.Match(text ?? string.Empty);
            return match.Success
                && int.TryParse(match.Groups[1].Value, out var major)
                && int.TryParse(match.Groups[2].Value, out var minor)
                && int.TryParse(match.Groups[3].Value, out var build)
                    ? new Version(major, minor, build)
                    : null;
        }

        // The version codex --version prints, remembered until the executable changes; null when
        // it cannot be read.
        internal static Version? ReadInstalledVersion(string executable)
        {
            DateTime timestamp;
            try
            {
                timestamp = File.GetLastWriteTimeUtc(executable);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException
                || exception is ArgumentException || exception is NotSupportedException)
            {
                return null;
            }
            lock (VersionCacheLock)
            {
                if (VersionCache.TryGetValue(executable, out var cached) && cached.Timestamp == timestamp)
                {
                    return cached.Version;
                }
            }

            Version? version = null;
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = "--version",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    RedirectStandardInput = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                var output = new StringBuilder();
                using (var process = new Process { StartInfo = startInfo })
                {
                    process.OutputDataReceived += (_, line) =>
                    {
                        lock (output)
                        {
                            output.AppendLine(line.Data);
                        }
                    };
                    process.ErrorDataReceived += (_, __) => { };
                    process.Start();
                    process.StandardInput.Close();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (process.WaitForExit(10_000) && process.ExitCode == 0)
                    {
                        // The last lines may still be on their way after the exit.
                        for (var attempt = 0; version == null && attempt < 40; attempt++)
                        {
                            lock (output)
                            {
                                version = ParseVersion(output.ToString());
                            }
                            if (version == null)
                            {
                                Thread.Sleep(50);
                            }
                        }
                    }
                    else
                    {
                        TryKill(process);
                    }
                }
            }
            catch (Exception exception) when (exception is System.ComponentModel.Win32Exception
                || exception is InvalidOperationException || exception is IOException)
            {
                version = null;
            }

            lock (VersionCacheLock)
            {
                VersionCache[executable] = (timestamp, version);
            }
            return version;
        }

        private static string GetEditorSource(string path)
        {
            if (path.IndexOf("\\.vscode-insiders\\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "VS Code Insiders extension";
            }

            if (path.IndexOf("\\.vscode\\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "VS Code extension";
            }

            return "Cursor extension";
        }

        private static bool HasWindowsSandboxHelper(string executable)
        {
            if (!Path.IsPathRooted(executable))
            {
                return false;
            }

            var executableDirectory = Path.GetDirectoryName(executable);
            if (string.IsNullOrWhiteSpace(executableDirectory))
            {
                return false;
            }

            // Editor bundles keep the helper next to codex.exe; OpenAI's Codex package keeps
            // it in codex-resources next to the bin folder.
            return File.Exists(Path.Combine(
                    executableDirectory,
                    "codex-windows-sandbox-setup.exe"))
                || File.Exists(Path.Combine(
                    executableDirectory,
                    "..",
                    "codex-resources",
                    "codex-windows-sandbox-setup.exe"));
        }

        private static System.Collections.Generic.IEnumerable<string> EnumerateCodexExecutables(
            string extensionsDirectory)
        {
            try
            {
                // Searching every installed editor extension recursively can stall Visual
                // Studio on machines with large extension caches. Codex is only shipped in
                // OpenAI's ChatGPT extension, so narrow the recursive walk to those bundles.
                return Directory
                    .EnumerateDirectories(
                        extensionsDirectory,
                        "openai.chatgpt-*",
                        SearchOption.TopDirectoryOnly)
                    .SelectMany(directory => EnumerateExecutables(directory, "codex.exe"))
                    .ToArray();
            }
            catch (UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
            catch (IOException)
            {
                return Array.Empty<string>();
            }
        }

        private static System.Collections.Generic.IEnumerable<string> EnumerateExecutables(
            string directory,
            string fileName)
        {
            try
            {
                return Directory
                    .EnumerateFiles(directory, fileName, SearchOption.AllDirectories)
                    .ToArray();
            }
            catch (UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
            catch (IOException)
            {
                return Array.Empty<string>();
            }
        }

        internal static void AddCodexDirectoryToPath(
            ProcessStartInfo startInfo,
            string executable)
        {
            if (!Path.IsPathRooted(executable))
            {
                return;
            }

            var executableDirectory = Path.GetDirectoryName(executable);
            if (string.IsNullOrWhiteSpace(executableDirectory))
            {
                return;
            }

            var inheritedPath = startInfo.EnvironmentVariables["PATH"] ?? string.Empty;
            startInfo.EnvironmentVariables["PATH"] = executableDirectory
                + Path.PathSeparator
                + inheritedPath;
        }

        private static IEnumerable<string> FindAllOnPath(string fileName)
        {
            var paths = new[]
            {
                Environment.GetEnvironmentVariable(
                    "PATH",
                    EnvironmentVariableTarget.Process),
                Environment.GetEnvironmentVariable(
                    "PATH",
                    EnvironmentVariableTarget.User),
                Environment.GetEnvironmentVariable(
                    "PATH",
                    EnvironmentVariableTarget.Machine)
            };

            var matches = new List<string>();
            foreach (var rawDirectory in paths
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .SelectMany(path => path!.Split(Path.PathSeparator)))
            {
                var directory = rawDirectory.Trim().Trim('"');
                if (directory.Length == 0)
                {
                    continue;
                }

                try
                {
                    var candidate = Path.Combine(directory, fileName);
                    if (File.Exists(candidate))
                    {
                        matches.Add(candidate);
                    }
                }
                catch (ArgumentException)
                {
                    // Ignore malformed PATH entries and continue searching.
                }
            }

            return matches;
        }

        internal static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static void TryKill(Process process) => AgentProcessTree.Kill(process);

        private static async Task<string> ReadHelpAsync(
            string executable,
            string arguments,
            CancellationToken cancellationToken)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            AddCodexDirectoryToPath(startInfo, executable);

            using (var process = new Process
            {
                StartInfo = startInfo,
                EnableRaisingEvents = true
            })
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            using (timeout.Token.Register(() => TryKill(process)))
            {
                timeout.CancelAfter(AgentProcessTree.StartupTimeout);
                try
                {
                    process.Start();
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException(
                        "CppPilot could not inspect the selected Codex CLI.",
                        exception);
                }

                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();
                var exitTask = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                process.Exited += (_, __) => exitTask.TrySetResult(true);
                if (process.HasExited)
                {
                    exitTask.TrySetResult(true);
                }

                await exitTask.Task;
                await AgentProcessTree.WhenDrainedAsync(outputTask, errorTask);
                cancellationToken.ThrowIfCancellationRequested();
                if (timeout.IsCancellationRequested)
                {
                    throw AgentProcessTree.CreateStartupTimeoutException("Codex CLI", "checking its version");
                }
                // A grandchild may still hold a stream of the exited process.
                var output = outputTask.IsCompleted ? await outputTask : string.Empty;
                var error = errorTask.IsCompleted ? await errorTask : string.Empty;
                return output + Environment.NewLine + error;
            }
        }
    }
}
