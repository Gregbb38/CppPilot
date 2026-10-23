using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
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
                            CppPilotLocalizer.Format("CppPilot could not open the installation guide.\n\n{0}",
                                CppPilotLocalizer.Text(exception.Message)),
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
                        CppPilotLocalizer.Format("CppPilot could not run the selected Codex CLI.\n\n{0}",
                            CppPilotLocalizer.Text(exception.Message)),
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
                CppPilotLocalizer.Format(
                    "{0}\n\nYes: open the official Claude Code installation guide."
                        + "\nNo: select an existing claude.exe or claude.cmd."
                        + "\nCancel: stop this operation.",
                    CppPilotLocalizer.Text(missingReason)),
                CppPilotLocalizer.Text("CppPilot: Claude CLI"),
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
                        VisualStudioMcpEnabled = preferencesStore.GetVisualStudioMcpEnabled(),
                        CloudEnabled = preferencesStore.GetCloudEnabled(),
                        CloudEndpoint = preferencesStore.GetCloudEndpoint(),
                        CloudTokenSaved = preferencesStore.HasCloudToken(),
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
                    settings.McpConfigurationPath,
                    settings.VisualStudioMcpEnabled,
                    settings.CloudEnabled,
                    settings.CloudEndpoint,
                    settings.CloudTokenSaved);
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
                        preferencesStore.SetVisualStudioMcpEnabled(dialog.VisualStudioMcpEnabled);
                        if (!dialog.VisualStudioMcpEnabled)
                            visualStudioMcp.GetConfigurationPath(null, enabled: false);
                        preferencesStore.SetCloudSettings(
                            dialog.CloudEnabled,
                            dialog.CloudEndpoint,
                            dialog.CloudToken);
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
                            CppPilotLocalizer.Format("CppPilot could not open the installation guide.\n\n{0}",
                                CppPilotLocalizer.Text(exception.Message)),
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
                        CppPilotLocalizer.Format("CppPilot could not run the selected CLI.\n\n{0}",
                            CppPilotLocalizer.Text(exception.Message)),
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
                    return CppPilotLocalizer.Format("Provider: {0}", "Claude") + "\n"
                        + CppPilotLocalizer.Format("Status: {0}", CppPilotLocalizer.Text("Not found")) + "\n\n"
                        + CppPilotLocalizer.Text("Install Claude Code, add claude to PATH, or use Change to select claude.exe/claude.cmd.");
                }

                try
                {
                    var version = await ClaudeCli.ReadVersionAsync(executable, cancellationToken);
                    var compatibility = await ClaudeCli.CheckCompatibilityAsync(
                        executable,
                        cancellationToken);
                    return CppPilotLocalizer.Format("Provider: {0}", "Claude")
                        + "\n" + CppPilotLocalizer.Format("Path: {0}", executable)
                        + "\n" + CppPilotLocalizer.Format("Version: {0}",
                            version.Length == 0 ? CppPilotLocalizer.Text("Unknown") : version)
                        + "\n" + CppPilotLocalizer.Format("CppPilot compatibility: {0}", compatibility.IsSupported
                            ? CppPilotLocalizer.Text("Supported")
                            : compatibility.GetErrorMessage())
                        + "\n" + CppPilotLocalizer.Format("Status: {0}",
                            CppPilotLocalizer.Text("Authentication is verified by Claude when a request starts"));
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    return CppPilotLocalizer.Format("Provider: {0}", "Claude")
                        + "\n" + CppPilotLocalizer.Format("Path: {0}", executable)
                        + "\n" + CppPilotLocalizer.Text("Test: Failed")
                        + "\n" + CppPilotLocalizer.Format("Reason: {0}", CppPilotLocalizer.Text(exception.Message));
                }
            }

            var installation = await CodexCli.FindInstallationAsync(
                requiresSandboxHelper: false,
                forceRefresh,
                cancellationToken);
            if (installation == null)
            {
                return CppPilotLocalizer.Format("Status: {0}", CppPilotLocalizer.Text("Not found")) + "\n\n"
                    + CppPilotLocalizer.Text("CppPilot could not find codex.exe in the saved setting, Windows PATH, "
                        + "or an official OpenAI extension for VS Code, VS Code Insiders, or Cursor.");
            }

            var status = new StringBuilder();
            status.AppendLine(CppPilotLocalizer.Format("Path: {0}", installation.Executable));
            status.AppendLine(CppPilotLocalizer.Format("Source: {0}", installation.Source));
            status.AppendLine(CppPilotLocalizer.Format("Windows sandbox helper: {0}",
                CppPilotLocalizer.Text(installation.HasSandboxHelper ? "Available" : "Missing")));

            var configuredPath = Environment.GetEnvironmentVariable("CPPPILOT_CODEX_PATH");
            if (!string.IsNullOrWhiteSpace(configuredPath)
                && !string.Equals(
                    configuredPath,
                    installation.Executable,
                    StringComparison.OrdinalIgnoreCase))
            {
                status.AppendLine(CppPilotLocalizer.Text("Saved path: Ignored (invalid or incomplete)"));
            }

            try
            {
                var version = await ReadCodexVersionAsync(
                    installation.Executable,
                    cancellationToken);
                status.AppendLine(CppPilotLocalizer.Format("Version: {0}",
                    version.Length == 0 ? CppPilotLocalizer.Text("Unknown") : version));
                var compatibility = await CodexCli.CheckCompatibilityAsync(
                    installation.Executable,
                    cancellationToken);
                status.AppendLine(CppPilotLocalizer.Format("CppPilot compatibility: {0}",
                    compatibility.IsSupported
                        ? CppPilotLocalizer.Text("Supported")
                        : compatibility.GetErrorMessage()));
                var cloud = preferencesStore.GetCloudSettings();
                if (cloud != null)
                {
                    status.Append(CppPilotLocalizer.Format("Authentication: {0}",
                        await ReadCloudAccountStatusAsync(cloud, cancellationToken)));
                }
                else
                {
                    var authenticated = await CodexCli.CheckAuthenticationAsync(
                        installation.Executable,
                        cancellationToken);
                    status.Append(CppPilotLocalizer.Format("Authentication: {0}",
                        CppPilotLocalizer.Text(authenticated ? "Signed in" : "Sign-in required")));
                }
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                status.AppendLine(CppPilotLocalizer.Text("Test: Failed"));
                status.Append(CppPilotLocalizer.Format("Reason: {0}", CppPilotLocalizer.Text(exception.Message)));
            }

            return status.ToString();
        }

        private static async Task<string> ReadCloudAccountStatusAsync(
            CppPilotCloudSettings cloud,
            CancellationToken cancellationToken)
        {
            try
            {
                var account = await CppPilotCloudClient.ReadAccountAsync(cloud, cancellationToken);
                return account == null
                    ? CppPilotLocalizer.Text("CppPilot Cloud is temporarily unavailable.")
                    : CppPilotLocalizer.Format(
                        "CppPilot Cloud, {0} plan, {1}% of the monthly allowance used",
                        account.Plan,
                        account.FormatUsedPercent(System.Globalization.CultureInfo.CurrentCulture));
            }
            catch (Exception exception) when (
                exception is InvalidOperationException || exception is HttpRequestException
                || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                return CppPilotLocalizer.Text(exception is InvalidOperationException
                    ? exception.Message
                    : "CppPilot Cloud is temporarily unavailable.");
            }
        }

        private async Task<bool> AuthenticateCodexCliAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                CppPilotLocalizer.Text("Codex CLI is installed but is not authenticated.\n\n"
                    + "Sign in now? Codex will open the ChatGPT authentication flow "
                    + "in your browser."),
                CppPilotLocalizer.Text("CppPilot: Codex Sign In"),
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
                Title = CppPilotLocalizer.Text("Select Codex CLI"),
                Filter = "Codex CLI|codex.exe|" + CppPilotLocalizer.Text("Executable files") + "|*.exe",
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
                Title = CppPilotLocalizer.Text("Select Claude CLI"),
                Filter = "Claude CLI|claude.exe;claude.cmd|" + CppPilotLocalizer.Text("Executable files") + "|*.exe;*.cmd",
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
                CppPilotLocalizer.Text("CppPilot Setup"),
                icon,
                OLEMSGBUTTON.OLEMSGBUTTON_OK,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
        }
    }
}
