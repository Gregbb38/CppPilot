using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using DiagnosticsProcess = System.Diagnostics.Process;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal sealed partial class CppPilotCommands
    {
        private async Task<string?> EnsureCodexCliAsync(
            bool requiresSandboxHelper,
            string missingReason,
            CancellationToken cancellationToken)
        {
            while (true)
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                var setupDialog = new CodexSetupDialog(missingReason);
                if (setupDialog.ShowDialog() != true)
                {
                    activeOperationCancellation?.Cancel();
                    return null;
                }

                string? executable;
                if (setupDialog.Choice == CodexSetupChoice.Install)
                {
                    toolWindowControl?.AppendActivity(
                        "Opening the official Codex CLI installation guide...");
                    try
                    {
                        OpenCodexInstallationGuide();
                    }
                    catch (Exception exception)
                    {
                        ShowSetupMessage(
                            "CppPilot could not open the installation guide.\n\n"
                                + exception.Message,
                            OLEMSGICON.OLEMSGICON_CRITICAL);
                    }

                    continue;
                }

                executable = SelectCodexExecutable();

                if (executable == null)
                {
                    continue;
                }

                var validationError = CodexCli.GetExecutableValidationError(
                    executable,
                    requiresSandboxHelper);
                if (validationError != null)
                {
                    ShowSetupMessage(validationError, OLEMSGICON.OLEMSGICON_WARNING);
                    continue;
                }

                try
                {
                    var version = await ReadCodexVersionAsync(executable, cancellationToken);
                    var compatibility = await CodexCli.CheckCompatibilityAsync(
                        executable,
                        cancellationToken);
                    if (!compatibility.IsSupported)
                    {
                        throw new InvalidOperationException(
                            compatibility.GetErrorMessage());
                    }
                    Environment.SetEnvironmentVariable(
                        "CPPPILOT_CODEX_PATH",
                        executable,
                        EnvironmentVariableTarget.Process);
                    Environment.SetEnvironmentVariable(
                        "CPPPILOT_CODEX_PATH",
                        executable,
                        EnvironmentVariableTarget.User);
                    CodexCli.ClearInstallationCache();

                    toolWindowControl?.AppendActivity(
                        "Codex CLI verified" + (version.Length > 0 ? ": " + version : "."));
                    return executable;
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    ShowSetupMessage(
                        "CppPilot could not run the selected Codex CLI.\n\n" + exception.Message,
                        OLEMSGICON.OLEMSGICON_WARNING);
                }
            }
        }

        private async Task<string?> EnsureClaudeCliAsync(
            string missingReason,
            CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                missingReason
                    + "\n\nYes: open the official Claude Code installation guide."
                    + "\nNo: select an existing claude.exe or claude.cmd."
                    + "\nCancel: stop this operation.",
                "CppPilot: Claude CLI",
                OLEMSGICON.OLEMSGICON_INFO,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNOCANCEL,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
            if (confirmation == (int)VSConstants.MessageBoxResult.IDYES)
            {
                OpenClaudeInstallationGuide();
                activeOperationCancellation?.Cancel();
                return null;
            }
            if (confirmation != (int)VSConstants.MessageBoxResult.IDNO)
            {
                activeOperationCancellation?.Cancel();
                return null;
            }

            var executable = SelectClaudeExecutable();
            if (executable == null)
            {
                activeOperationCancellation?.Cancel();
                return null;
            }
            var validationError = ClaudeCli.GetExecutableValidationError(executable);
            if (validationError != null)
            {
                ShowSetupMessage(validationError, OLEMSGICON.OLEMSGICON_WARNING);
                return null;
            }
            await ClaudeCli.ReadVersionAsync(executable, cancellationToken);
            var compatibility = await ClaudeCli.CheckCompatibilityAsync(
                executable,
                cancellationToken);
            if (!compatibility.IsSupported)
            {
                ShowSetupMessage(
                    compatibility.GetErrorMessage(),
                    OLEMSGICON.OLEMSGICON_WARNING);
                return null;
            }
            Environment.SetEnvironmentVariable(
                ClaudeCli.ExecutableEnvironmentVariable,
                executable,
                EnvironmentVariableTarget.User);
            ClaudeCli.ClearCache();
            return executable;
        }

        private async Task ConfigureAgentCliAsync()
        {
            var forceRefresh = false;
            while (true)
            {
                var selectedProvider = await Task.Run(
                    preferencesStore.GetAgentProvider,
                    CurrentOperationToken).ConfigureAwait(false);
                var statusTask = ReadAgentCliStatusAsync(
                    forceRefresh,
                    CurrentOperationToken,
                    selectedProvider);
                var modelsTask = ReadAgentModelsAsync(
                    forceRefresh,
                    CurrentOperationToken);
                var codexInstalledTask = Task.Run(
                    () => CodexCli.FindInstalledExecutable(
                        requiresSandboxHelper: false) != null,
                    CurrentOperationToken);
                var claudeInstalledTask = Task.Run(
                    () => ClaudeCli.FindInstalledExecutable() != null,
                    CurrentOperationToken);
                var settingsTask = Task.Run(
                    () => new
                    {
                        SelectedModel = preferencesStore.GetAgentModel(selectedProvider),
                        CodexModel = preferencesStore.GetAgentModel(AgentCliProvider.Codex),
                        ClaudeModel = preferencesStore.GetAgentModel(AgentCliProvider.Claude),
                        UiLanguage = preferencesStore.GetUiLanguage(),
                        CrashNotifications = preferencesStore.GetCrashNotificationsEnabled(),
                        McpConfigurationPath = preferencesStore.GetMcpConfigurationPath(),
                        Permissions = preferencesStore.GetPersistentPermissions()
                    },
                    CurrentOperationToken);
                await Task.WhenAll(
                    statusTask,
                    modelsTask,
                    codexInstalledTask,
                    claudeInstalledTask,
                    settingsTask).ConfigureAwait(false);
                var status = await statusTask;
                var models = await modelsTask;
                var settings = await settingsTask;
                forceRefresh = false;

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(
                    CurrentOperationToken);
                var dialog = new AgentCliSettingsDialog(
                    status,
                    settings.SelectedModel,
                    models,
                    settings.UiLanguage,
                    settings.CrashNotifications,
                    selectedProvider,
                    await codexInstalledTask,
                    await claudeInstalledTask,
                    settings.Permissions,
                    settings.CodexModel,
                    settings.ClaudeModel,
                    models,
                    settings.McpConfigurationPath);
                var choice = await dialog.ShowModelessAsync(
                    System.Windows.Application.Current?.MainWindow);
                if (choice == AgentCliSettingsChoice.Close)
                {
                    return;
                }

                if (choice == AgentCliSettingsChoice.RevokePermission)
                {
                    preferencesStore.RevokeAgentPermission(dialog.SelectedPersistentPermission!);
                    continue;
                }

                if (choice == AgentCliSettingsChoice.ClearPermissions)
                {
                    preferencesStore.ClearAgentPermissions();
                    continue;
                }

                if (choice == AgentCliSettingsChoice.Rescan)
                {
                    preferencesStore.SetAgentProvider(dialog.SelectedProvider);
                    CodexCli.ClearInstallationCache();
                    ClaudeCli.ClearCache();
                    forceRefresh = true;
                    continue;
                }

                if (choice == AgentCliSettingsChoice.Test)
                {
                    preferencesStore.SetAgentProvider(dialog.SelectedProvider);
                    forceRefresh = true;
                    continue;
                }

                if (choice == AgentCliSettingsChoice.SaveSettings)
                {
                    try
                    {
                        preferencesStore.SetMcpConfigurationPath(dialog.McpConfigurationPath);
                        preferencesStore.SetAgentProvider(dialog.SelectedProvider);
                        preferencesStore.SetAgentModel(
                            dialog.SelectedProvider,
                            dialog.SelectedModel);
                        preferencesStore.SetUiLanguage(dialog.SelectedUiLanguage);
                        preferencesStore.SetCrashNotificationsEnabled(
                            dialog.CrashNotificationsEnabled);
                        if (!dialog.CrashNotificationsEnabled)
                        {
                            crashInfoBar?.Close();
                            crashInfoBar = null;
                        }
                        toolWindowControl?.AppendActivity(
                            CppPilotLocalizer.Text(
                                "Settings saved. Restart Visual Studio to apply an interface language change."));
                        return;
                    }
                    catch (ArgumentException exception)
                    {
                        ShowSetupMessage(exception.Message, OLEMSGICON.OLEMSGICON_WARNING);
                        continue;
                    }
                }

                if (choice == AgentCliSettingsChoice.Install)
                {
                    preferencesStore.SetAgentProvider(dialog.SelectedProvider);
                    try
                    {
                        if (dialog.SelectedProvider == AgentCliProvider.Claude)
                        {
                            OpenClaudeInstallationGuide();
                        }
                        else
                        {
                            OpenCodexInstallationGuide();
                        }
                    }
                    catch (Exception exception)
                    {
                        ShowSetupMessage(
                            "CppPilot could not open the installation guide.\n\n"
                                + exception.Message,
                            OLEMSGICON.OLEMSGICON_CRITICAL);
                    }
                    forceRefresh = true;
                    continue;
                }

                var provider = dialog.SelectedProvider;
                preferencesStore.SetAgentProvider(provider);
                var executable = provider == AgentCliProvider.Claude
                    ? SelectClaudeExecutable()
                    : SelectCodexExecutable();
                if (executable == null)
                {
                    continue;
                }

                var validationError = provider == AgentCliProvider.Claude
                    ? ClaudeCli.GetExecutableValidationError(executable)
                    : CodexCli.GetExecutableValidationError(
                        executable,
                        requiresSandboxHelper: true);
                if (validationError != null)
                {
                    ShowSetupMessage(validationError, OLEMSGICON.OLEMSGICON_WARNING);
                    continue;
                }

                try
                {
                    if (provider == AgentCliProvider.Claude)
                    {
                        await ClaudeCli.ReadVersionAsync(executable, CurrentOperationToken);
                        var compatibility = await ClaudeCli.CheckCompatibilityAsync(
                            executable,
                            CurrentOperationToken);
                        if (!compatibility.IsSupported)
                        {
                            throw new InvalidOperationException(compatibility.GetErrorMessage());
                        }
                        Environment.SetEnvironmentVariable(
                            ClaudeCli.ExecutableEnvironmentVariable,
                            executable,
                            EnvironmentVariableTarget.Process);
                        Environment.SetEnvironmentVariable(
                            ClaudeCli.ExecutableEnvironmentVariable,
                            executable,
                            EnvironmentVariableTarget.User);
                        ClaudeCli.ClearCache();
                    }
                    else
                    {
                        await ReadCodexVersionAsync(executable, CurrentOperationToken);
                        var compatibility = await CodexCli.CheckCompatibilityAsync(
                            executable,
                            CurrentOperationToken);
                        if (!compatibility.IsSupported)
                        {
                            throw new InvalidOperationException(compatibility.GetErrorMessage());
                        }
                        Environment.SetEnvironmentVariable(
                            "CPPPILOT_CODEX_PATH",
                            executable,
                            EnvironmentVariableTarget.Process);
                        Environment.SetEnvironmentVariable(
                            "CPPPILOT_CODEX_PATH",
                            executable,
                            EnvironmentVariableTarget.User);
                    }
                    CodexCli.ClearInstallationCache();
                    forceRefresh = true;
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    ShowSetupMessage(
                        "CppPilot could not run the selected CLI.\n\n"
                            + exception.Message,
                        OLEMSGICON.OLEMSGICON_WARNING);
                }
            }
        }

        private async Task<IReadOnlyList<string>> ReadAgentModelsAsync(
            bool forceRefresh,
            CancellationToken cancellationToken)
        {
            var installation = await CodexCli.FindInstallationAsync(
                requiresSandboxHelper: false,
                forceRefresh,
                cancellationToken);
            return installation == null
                ? Array.Empty<string>()
                : await CodexModelReader.ReadAsync(
                    installation.Executable,
                    forceRefresh,
                    cancellationToken);
        }

        private async Task<string> ReadAgentCliStatusAsync(
            bool forceRefresh,
            CancellationToken cancellationToken,
            string? providerOverride = null)
        {
            var provider = providerOverride ?? await Task.Run(
                preferencesStore.GetAgentProvider,
                cancellationToken).ConfigureAwait(false);
            if (provider == AgentCliProvider.Claude)
            {
                var executable = ClaudeCli.FindInstalledExecutable();
                if (executable == null)
                {
                    return "Provider: Claude\nStatus: Not found\n\n"
                        + "Install Claude Code, add claude to PATH, or use Change to select claude.exe/claude.cmd.";
                }

                try
                {
                    var version = await ClaudeCli.ReadVersionAsync(executable, cancellationToken);
                    var compatibility = await ClaudeCli.CheckCompatibilityAsync(
                        executable,
                        cancellationToken);
                    return "Provider: Claude\nPath: " + executable
                        + "\nVersion: " + (version.Length == 0 ? "Unknown" : version)
                        + "\nCppPilot compatibility: "
                        + (compatibility.IsSupported
                            ? "Supported"
                            : compatibility.GetErrorMessage())
                        + "\nStatus: Authentication is verified by Claude when a request starts";
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    return "Provider: Claude\nPath: " + executable
                        + "\nTest: Failed\nReason: " + exception.Message;
                }
            }

            var installation = await CodexCli.FindInstallationAsync(
                requiresSandboxHelper: false,
                forceRefresh,
                cancellationToken);
            if (installation == null)
            {
                return "Status: Not found\n\n"
                    + "CppPilot could not find codex.exe in the saved setting, Windows PATH, "
                    + "or an official OpenAI extension for VS Code, VS Code Insiders, or Cursor.";
            }

            var status = new StringBuilder();
            status.AppendLine("Path: " + installation.Executable);
            status.AppendLine("Source: " + installation.Source);
            status.AppendLine(
                "Windows sandbox helper: "
                    + (installation.HasSandboxHelper ? "Available" : "Missing"));

            var configuredPath = Environment.GetEnvironmentVariable("CPPPILOT_CODEX_PATH");
            if (!string.IsNullOrWhiteSpace(configuredPath)
                && !string.Equals(
                    configuredPath,
                    installation.Executable,
                    StringComparison.OrdinalIgnoreCase))
            {
                status.AppendLine("Saved path: Ignored (invalid or incomplete)");
            }

            try
            {
                var version = await ReadCodexVersionAsync(
                    installation.Executable,
                    cancellationToken);
                status.AppendLine("Version: " + (version.Length == 0 ? "Unknown" : version));
                var compatibility = await CodexCli.CheckCompatibilityAsync(
                    installation.Executable,
                    cancellationToken);
                status.AppendLine(
                    "CppPilot compatibility: "
                        + (compatibility.IsSupported
                            ? "Supported"
                            : compatibility.GetErrorMessage()));
                var authenticated = await CodexCli.CheckAuthenticationAsync(
                    installation.Executable,
                    cancellationToken);
                status.Append("Authentication: ")
                    .Append(authenticated ? "Signed in" : "Sign-in required");
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                status.AppendLine("Test: Failed");
                status.Append("Reason: ").Append(exception.Message);
            }

            return status.ToString();
        }

        private async Task<bool> AuthenticateCodexCliAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                "Codex CLI is installed but is not authenticated.\n\n"
                    + "Sign in now? Codex will open the ChatGPT authentication flow "
                    + "in your browser.",
                "CppPilot: Codex Sign In",
                OLEMSGICON.OLEMSGICON_INFO,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
            if (confirmation != (int)VSConstants.MessageBoxResult.IDYES)
            {
                activeOperationCancellation?.Cancel();
                return false;
            }

            toolWindowControl?.AppendActivity(
                "Opening the Codex sign-in flow in your browser...");
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = "login",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            var executableDirectory = Path.GetDirectoryName(executable);
            if (!string.IsNullOrWhiteSpace(executableDirectory))
            {
                startInfo.EnvironmentVariables["PATH"] = executableDirectory
                    + Path.PathSeparator
                    + (startInfo.EnvironmentVariables["PATH"] ?? string.Empty);
            }

            using (var process = DiagnosticsProcess.Start(startInfo)
                ?? throw new InvalidOperationException("codex login could not be started."))
            using (cancellationToken.Register(() =>
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                    }
                }
                catch (InvalidOperationException)
                {
                }
            }))
            {
                await Task.Run(() => process.WaitForExit(), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        "Codex sign-in exited with code " + process.ExitCode + ".");
                }
            }

            toolWindowControl?.AppendActivity("Codex sign-in completed.");
            return true;
        }

        private static void OpenCodexInstallationGuide()
        {
            _ = DiagnosticsProcess.Start(new ProcessStartInfo
            {
                FileName = "https://developers.openai.com/codex/cli/#getting-started",
                UseShellExecute = true
            }) ?? throw new InvalidOperationException(
                "The Codex CLI installation guide could not be opened.");
        }

        private static void OpenClaudeInstallationGuide()
        {
            CppPilotLinks.Open(CppPilotLinks.ClaudeCodeInstallation);
        }

        private static async Task<string> ReadCodexVersionAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = "--version",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var process = DiagnosticsProcess.Start(startInfo)
                ?? throw new InvalidOperationException("codex.exe could not be started."))
            {
                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();
                using (cancellationToken.Register(() =>
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                        }
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }))
                {
                    await Task.Run(() => process.WaitForExit(), cancellationToken);
                    await Task.WhenAll(outputTask, errorTask);
                }

                cancellationToken.ThrowIfCancellationRequested();
                var output = await outputTask;
                var error = await errorTask;
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        string.IsNullOrWhiteSpace(error)
                            ? "codex --version failed with exit code " + process.ExitCode + "."
                            : error.Trim());
                }

                return output.Trim();
            }
        }

        private static string? SelectCodexExecutable()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Select Codex CLI",
                Filter = "Codex CLI|codex.exe|Executable files|*.exe",
                FileName = "codex.exe",
                CheckFileExists = true,
                Multiselect = false
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        private static string? SelectClaudeExecutable()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Select Claude CLI",
                Filter = "Claude CLI|claude.exe;claude.cmd|Executable files|*.exe;*.cmd",
                FileName = "claude.exe",
                CheckFileExists = true,
                Multiselect = false
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        private void ShowSetupMessage(string message, OLEMSGICON icon)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            VsShellUtilities.ShowMessageBox(
                package,
                message,
                "CppPilot Setup",
                icon,
                OLEMSGBUTTON.OLEMSGBUTTON_OK,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
        }
    }
}
