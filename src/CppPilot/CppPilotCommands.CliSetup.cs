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
                if (setupDialog.Choice == CodexSetupChoice.Cloud)
                {
                    if (await EnsureCloudReadyAsync(null, cancellationToken))
                    {
                        preferencesStore.SetAgentProvider(AgentCliProvider.Codex);
                        var installation = await CodexCli.FindInstallationAsync(
                            requiresSandboxHelper,
                            forceRefresh: true,
                            cancellationToken);
                        if (installation != null)
                        {
                            return installation.Executable;
                        }
                    }
                    continue;
                }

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

        // Offers the same choices as for a missing Codex: CppPilot Cloud first, when it can
        // replace Claude for this action, then the installation guide or an existing claude.exe.
        private async Task<string?> EnsureClaudeCliAsync(
            string missingReason,
            bool offerCloud,
            CancellationToken cancellationToken)
        {
            string? executable = null;
            while (executable == null)
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                var setupDialog = new CodexSetupDialog(
                    CppPilotLocalizer.Text(missingReason),
                    AgentCliProvider.Claude,
                    offerCloud);
                if (setupDialog.ShowDialog() != true)
                {
                    activeOperationCancellation?.Cancel();
                    return null;
                }

                if (setupDialog.Choice == CodexSetupChoice.Cloud)
                {
                    if (await EnsureCloudReadyAsync(null, cancellationToken))
                    {
                        preferencesStore.SetAgentProvider(AgentCliProvider.Codex);
                        toolWindowControl?.AppendActivity(CppPilotLocalizer.Text(
                            "CppPilot Cloud replaces Claude CLI from now on."));
                        return AgentCli.UseCloudInstead;
                    }
                    continue;
                }

                if (setupDialog.Choice == CodexSetupChoice.Install)
                {
                    try
                    {
                        OpenClaudeInstallationGuide();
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

                executable = SelectClaudeExecutable();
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
            var view = await ShowToolWindowAsync("CppPilot: AI CLI Settings");
            try
            {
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
                            CloudAccount = preferencesStore.GetCloudAccount(),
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
                    var dialog = new AgentCliSettingsView(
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
                        settings.CloudAccount);
                    view.ShowSettings(dialog);
                    AgentCliSettingsChoice choice;
                    using (CurrentOperationToken.Register(dialog.Cancel))
                    {
                        choice = await dialog.Completion;
                    }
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

                    if (choice == AgentCliSettingsChoice.Cloud)
                    {
                        await ShowCloudPageAsync(view);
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

                    if (await UseSelectedAgentExecutableAsync(provider, executable, CurrentOperationToken))
                    {
                        forceRefresh = true;
                    }
                }
            }
            finally
            {
                view.HideSettings();
            }
        }

        // Checks a codex.exe or claude.exe chosen by the user and makes CppPilot use it, for this
        // session and the next ones. False after telling the user why it cannot be used.
        private async Task<bool> UseSelectedAgentExecutableAsync(
            string provider,
            string executable,
            CancellationToken cancellationToken)
        {
            var validationError = provider == AgentCliProvider.Claude
                ? ClaudeCli.GetExecutableValidationError(executable)
                : CodexCli.GetExecutableValidationError(
                    executable,
                    requiresSandboxHelper: true);
            if (validationError != null)
            {
                ShowSetupMessage(validationError, OLEMSGICON.OLEMSGICON_WARNING);
                return false;
            }

            try
            {
                if (provider == AgentCliProvider.Claude)
                {
                    await ClaudeCli.ReadVersionAsync(executable, cancellationToken);
                    var compatibility = await ClaudeCli.CheckCompatibilityAsync(
                        executable,
                        cancellationToken);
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
                    await ReadCodexVersionAsync(executable, cancellationToken);
                    var compatibility = await CodexCli.CheckCompatibilityAsync(
                        executable,
                        cancellationToken);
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
                return true;
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                ShowSetupMessage(
                    CppPilotLocalizer.Format("CppPilot could not run the selected CLI.\n\n{0}",
                        CppPilotLocalizer.Text(exception.Message)),
                    OLEMSGICON.OLEMSGICON_WARNING);
                return false;
            }
        }

        // From the Home card shown while no AI CLI is found: one file picker for codex.exe and
        // claude.exe, whose name says which provider CppPilot uses from now on.
        private async Task SelectInstalledAgentCliAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
            var executable = SelectAgentExecutable();
            if (executable == null)
            {
                return;
            }
            var provider = AgentProviderOfExecutable(executable);
            if (await UseSelectedAgentExecutableAsync(provider, executable, CurrentOperationToken))
            {
                preferencesStore.SetAgentProvider(provider);
                toolWindowControl?.AppendActivity(CppPilotLocalizer.Format(
                    "CppPilot uses {0} CLI from now on: {1}", provider, executable));
            }
        }

        internal static string AgentProviderOfExecutable(string executable) =>
            Path.GetFileNameWithoutExtension(executable)
                .StartsWith("claude", StringComparison.OrdinalIgnoreCase)
                ? AgentCliProvider.Claude
                : AgentCliProvider.Codex;

        private static string? SelectAgentExecutable()
        {
            var dialog = new OpenFileDialog
            {
                Title = CppPilotLocalizer.Text("Select an installed AI CLI"),
                Filter = "Codex CLI, Claude CLI|codex.exe;claude.exe;claude.cmd|"
                    + CppPilotLocalizer.Text("Executable files") + "|*.exe;*.cmd",
                CheckFileExists = true,
                Multiselect = false
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        private async Task ConfigureCloudAsync()
        {
            var view = await ShowToolWindowAsync("CppPilot Cloud");
            try
            {
                await ShowCloudPageAsync(view);
            }
            finally
            {
                view.HideSettings();
            }
        }

        // The CppPilot Cloud page, until it is closed; the caller then takes the tool window back.
        private async Task ShowCloudPageAsync(CppPilotToolWindowControl view)
        {
            while (true)
            {
                var state = await Task.Run(
                    () => new
                    {
                        Account = preferencesStore.GetCloudAccount(),
                        SignIn = preferencesStore.GetCloudSignIn(),
                        InUse = preferencesStore.GetCloudSettings() != null
                            && preferencesStore.GetAgentProvider() == AgentCliProvider.Codex
                    },
                    CurrentOperationToken).ConfigureAwait(false);
                var status = state.SignIn == null
                    ? string.Empty
                    : await ReadCloudAccountStatusAsync(state.SignIn, CurrentOperationToken, includeAccount: false);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(CurrentOperationToken);
                var page = new CppPilotCloudView(state.Account, status, state.InUse);
                view.ShowSettings(page);
                CppPilotCloudChoice choice;
                using (CurrentOperationToken.Register(page.Cancel))
                {
                    choice = await page.Completion;
                }
                switch (choice)
                {
                    case CppPilotCloudChoice.Use:
                        if (await EnsureCloudReadyAsync(null, CurrentOperationToken))
                        {
                            preferencesStore.SetAgentProvider(AgentCliProvider.Codex);
                            toolWindowControl?.AppendActivity(
                                CppPilotLocalizer.Text("CppPilot runs Codex with CppPilot Cloud."));
                        }
                        break;
                    case CppPilotCloudChoice.Stop:
                        preferencesStore.SetCloudSettings(false, preferencesStore.GetCloudEndpoint());
                        toolWindowControl?.AppendActivity(
                            CppPilotLocalizer.Text("CppPilot uses your own Codex or Claude CLI."));
                        break;
                    case CppPilotCloudChoice.Account:
                        await OpenCloudAccountAsync(CurrentOperationToken);
                        break;
                    case CppPilotCloudChoice.SignOut:
                        await SignOutOfCloudAsync(CurrentOperationToken);
                        break;
                    default:
                        return;
                }
                await UpdateChatAvailabilityAsync();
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

        // The plan and its usage, after the account unless the page already shows it.
        private async Task<string> ReadCloudAccountStatusAsync(
            CppPilotCloudSettings cloud,
            CancellationToken cancellationToken,
            bool includeAccount = true)
        {
            try
            {
                var account = await CppPilotCloudClient.ReadAccountAsync(cloud, cancellationToken);
                if (account != null)
                {
                    RememberCloudChat(account.Chat);
                }
                if (account == null)
                {
                    return CppPilotLocalizer.Text("CppPilot Cloud is temporarily unavailable.");
                }
                var culture = System.Globalization.CultureInfo.CurrentCulture;
                var monthly = account.FormatUsedPercent(culture);
                var weekly = account.FormatWeeklyUsedPercent(culture);
                var endsOn = account.EndsAt?.ToLocalTime().ToString("d", culture);
                var usage = weekly != null
                    ? (endsOn != null
                        ? CppPilotLocalizer.Format(
                            "{0} plan until {3}, {1}% of the weekly and {2}% of the monthly allowance used",
                            account.Plan, weekly, monthly, endsOn)
                        : CppPilotLocalizer.Format(
                            "{0} plan, {1}% of the weekly and {2}% of the monthly allowance used",
                            account.Plan, weekly, monthly))
                    : (endsOn != null
                        ? CppPilotLocalizer.Format(
                            "{0} plan until {2}, {1}% of the monthly allowance used",
                            account.Plan, monthly, endsOn)
                        : CppPilotLocalizer.Format(
                            "{0} plan, {1}% of the monthly allowance used",
                            account.Plan, monthly));
                return includeAccount
                    ? CppPilotLocalizer.Format("CppPilot Cloud ({0}), {1}", account.Email, usage)
                    : char.ToUpper(usage[0], culture) + usage.Substring(1);
            }
            catch (Exception exception) when (IsCloudFailure(exception, cancellationToken))
            {
                return CppPilotLocalizer.Text(CloudFailureMessage(exception));
            }
        }

        private async Task<bool> AuthenticateCodexCliAsync(
            string executable,
            CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            var confirmation = VsShellUtilities.ShowMessageBox(
                package,
                CppPilotLocalizer.Text("Codex CLI is installed but is not signed in to ChatGPT.\n\n"
                    + "Yes: sign in with your ChatGPT account in the browser.\n"
                    + "No: use CppPilot Cloud instead, with no OpenAI account (free plan available).\n"
                    + "Cancel: stop this operation."),
                CppPilotLocalizer.Text("CppPilot: Codex Sign In"),
                OLEMSGICON.OLEMSGICON_INFO,
                OLEMSGBUTTON.OLEMSGBUTTON_YESNOCANCEL,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
            if (confirmation == (int)VSConstants.MessageBoxResult.IDNO)
            {
                if (await EnsureCloudReadyAsync(null, cancellationToken))
                {
                    return true;
                }
                activeOperationCancellation?.Cancel();
                return false;
            }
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
            CppPilotLinks.Open(CppPilotLinks.CodexInstallation);
        }

        private static void OpenClaudeInstallationGuide()
        {
            CppPilotLinks.Open(CppPilotLinks.ClaudeCodeInstallation);
        }

        // True when the Codex CppPilot uses is older than the one it can download, and was not
        // chosen in AI CLI Settings: CppPilot then picks the download, as the newest.
        private static async Task<bool> IsCodexUpdateAvailableAsync(CancellationToken cancellationToken)
        {
            var installation = await CodexCli.FindInstallationAsync(
                requiresSandboxHelper: false,
                forceRefresh: true,
                cancellationToken);
            if (installation == null)
            {
                return false;
            }
            var version = await Task.Run(
                () => CodexCli.ReadInstalledVersion(installation.Executable),
                cancellationToken);
            return CodexDownload.IsNewerThan(installation, version);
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

        // Signs in like a device authorization: the browser page shows the same code as this
        // message, and CppPilot polls until the emailed link is confirmed, expires, or the
        // operation is cancelled.
        private async Task<bool> SignInToCloudAsync(string endpoint, CancellationToken cancellationToken)
        {
            try
            {
                var signIn = await CppPilotCloudClient.StartSignInAsync(endpoint, cancellationToken);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                ShowSetupMessage(
                    CppPilotLocalizer.Format(
                        "Your CppPilot Cloud sign-in code is {0}.\n\nCppPilot opens the sign-in page in your browser. Continue only if the page shows the same code.",
                        signIn.UserCode),
                    OLEMSGICON.OLEMSGICON_INFO);
                CppPilotLinks.Open(signIn.Url);
                toolWindowControl?.AppendActivity(CppPilotLocalizer.Format(
                    "Waiting for the CppPilot Cloud sign-in in the browser (code {0})...",
                    signIn.UserCode));
                var deadline = DateTime.UtcNow + signIn.ExpiresIn;
                while (true)
                {
                    await Task.Delay(signIn.Interval, cancellationToken);
                    var result = await CppPilotCloudClient.PollSignInAsync(endpoint, signIn.Session, cancellationToken);
                    if (result != null)
                    {
                        preferencesStore.SetCloudSignIn(endpoint, result.Value.Token, result.Value.Email);
                        toolWindowControl?.AppendActivity(CppPilotLocalizer.Format(
                            "Signed in to CppPilot Cloud as {0}.", result.Value.Email));
                        return true;
                    }
                    if (DateTime.UtcNow > deadline)
                    {
                        throw new InvalidOperationException("The CppPilot Cloud sign-in expired. Start it again.");
                    }
                }
            }
            catch (Exception exception) when (IsCloudFailure(exception, cancellationToken))
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                ShowSetupMessage(
                    CppPilotLocalizer.Format("CppPilot could not sign in to CppPilot Cloud.\n\n{0}",
                        CppPilotLocalizer.Text(CloudFailureMessage(exception))),
                    OLEMSGICON.OLEMSGICON_WARNING);
                return false;
            }
        }

        // Keeps whether the plan includes the chat, and shows or hides the chat actions.
        // Runs on its own: Home and the settings read the account and must not wait for the
        // main thread to update the chat actions.
        private void RememberCloudChat(bool included)
        {
            _ = package.JoinableTaskFactory.RunAsync(async () =>
            {
                try
                {
                    await Task.Run(() => preferencesStore.SetCloudChatIncluded(included));
                    await UpdateChatAvailabilityAsync();
                }
                catch (Exception exception) when (!(exception is OperationCanceledException))
                {
                    CppPilotLog.Error("CppPilot could not update the chat actions for the CppPilot Cloud plan.", exception);
                }
            });
        }

        private async Task UpdateChatAvailabilityAsync()
        {
            var available = await Task.Run(preferencesStore.IsChatAvailable);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            chatAvailable = available;
            toolWindowControl?.SetChatAvailable(available);
        }

        // The user's own Codex or Claude plan is used up: CppPilot Cloud can run the request.
        private Task<bool> OfferCloudForUsageLimitAsync(string provider, CancellationToken cancellationToken)
        {
            return EnsureCloudReadyAsync(
                CppPilotLocalizer.Format(
                    "Your {0} plan has reached its usage limit.\n\nContinue with CppPilot Cloud? It includes its own AI allowance, with a free plan to start. CppPilot Cloud then stays on for Codex until you turn it off in AI CLI Settings.",
                    provider),
                cancellationToken);
        }

        // An unreachable service does not block the request: Codex then reports what happens.
        // An allowance nearly used up is announced once per period; the free plan offers the upgrade.
        private async Task<CppPilotCloudQuota?> ReadExhaustedCloudQuotaAsync(
            CppPilotCloudSettings settings, CancellationToken cancellationToken)
        {
            try
            {
                var account = await CppPilotCloudClient.ReadAccountAsync(settings, cancellationToken);
                if (account?.NearlyUsedAllowance(CppPilotLocalizer.Culture) is { } nearlyUsed
                    && !string.Equals(nearlyUsed.Key, cloudAllowanceWarningKey, StringComparison.Ordinal))
                {
                    cloudAllowanceWarningKey = nearlyUsed.Key;
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                    if (VsShellUtilities.ShowMessageBox(
                            package,
                            nearlyUsed.CanUpgrade
                                ? nearlyUsed.Message + "\n\n" + CppPilotLocalizer.Text("Open your CppPilot Cloud account to upgrade to Pro?")
                                : nearlyUsed.Message,
                            CppPilotLocalizer.Text("CppPilot Cloud"),
                            OLEMSGICON.OLEMSGICON_INFO,
                            nearlyUsed.CanUpgrade ? OLEMSGBUTTON.OLEMSGBUTTON_YESNO : OLEMSGBUTTON.OLEMSGBUTTON_OK,
                            OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_SECOND) == (int)VSConstants.MessageBoxResult.IDYES)
                    {
                        await OpenCloudAccountAsync(cancellationToken);
                    }
                }
                return account?.ExhaustedQuota();
            }
            catch (Exception exception) when (IsCloudFailure(exception, cancellationToken))
            {
                CppPilotLog.Info("CppPilot could not read the CppPilot Cloud allowance before the request.");
                return null;
            }
        }

        // AI CLI Settings choose the model CppPilot gives Codex. They open once the failed
        // operation has ended, since only one operation runs at a time.
        private async Task OfferModelChangeAsync(string message, CancellationToken cancellationToken)
        {
            // A newer Codex may support the model, for example one the VS Code extension's
            // Codex wrote in config.toml: CppPilot offers the version it pins first.
            if (preferencesStore.GetAgentProvider() == AgentCliProvider.Codex
                && await IsCodexUpdateAvailableAsync(cancellationToken))
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                if (VsShellUtilities.ShowMessageBox(
                        package,
                        message + "\n\n" + CppPilotLocalizer.Format(
                            "Download Codex {0} from OpenAI's GitHub releases (about {1} MB)? CppPilot verifies every file against its expected checksum and runs no installer.",
                            CodexDownload.Version,
                            CodexDownload.DownloadBytes / 1_000_000),
                        "CppPilot",
                        OLEMSGICON.OLEMSGICON_WARNING,
                        OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                        OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST) == (int)VSConstants.MessageBoxResult.IDYES
                    && await DownloadCodexAsync(null, cancellationToken))
                {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                    ShowSetupMessage(
                        CppPilotLocalizer.Format(
                            "Codex {0} downloaded and verified. CppPilot uses it from now on: run the action again.",
                            CodexDownload.Version),
                        OLEMSGICON.OLEMSGICON_INFO);
                }
                return;
            }

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (VsShellUtilities.ShowMessageBox(
                    package,
                    message + "\n\n" + CppPilotLocalizer.Text("Open AI CLI Settings to choose another model?"),
                    "CppPilot",
                    OLEMSGICON.OLEMSGICON_WARNING,
                    OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                    OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST) != (int)VSConstants.MessageBoxResult.IDYES)
            {
                return;
            }
            _ = package.JoinableTaskFactory.RunAsync(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
                for (var attempt = 0; attempt < 150 && activeOperationCancellation != null; attempt++)
                {
                    await Task.Delay(200, package.DisposalToken);
                }
                await RunOperationAsync(ConfigureAgentCliAsync);
                await UpdateChatAvailabilityAsync();
            });
        }

        // The free plan's monthly allowance is lifted by upgrading; the account page offers it.
        private async Task OfferCloudUpgradeAsync(CppPilotCloudQuota quota, CancellationToken cancellationToken)
        {
            if (!quota.CanUpgrade)
            {
                return;
            }
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (VsShellUtilities.ShowMessageBox(
                    package,
                    quota.Message + "\n\n" + CppPilotLocalizer.Text("Open your CppPilot Cloud account to upgrade to Pro?"),
                    CppPilotLocalizer.Text("CppPilot Cloud"),
                    OLEMSGICON.OLEMSGICON_INFO,
                    OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                    OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST) == (int)VSConstants.MessageBoxResult.IDYES)
            {
                await OpenCloudAccountAsync(cancellationToken);
            }
        }

        // Prepares CppPilot Cloud for the current request: sign-in when needed, then the official
        // Codex CLI when no complete one is installed. An offer, when given, is asked first.
        private async Task<bool> EnsureCloudReadyAsync(string? offer, CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (offer != null && VsShellUtilities.ShowMessageBox(
                    package,
                    offer,
                    CppPilotLocalizer.Text("CppPilot Cloud"),
                    OLEMSGICON.OLEMSGICON_QUERY,
                    OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                    OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST) != (int)VSConstants.MessageBoxResult.IDYES)
            {
                return false;
            }
            var endpoint = preferencesStore.GetCloudEndpoint();
            if (preferencesStore.GetCloudSignIn() == null
                && !await SignInToCloudAsync(endpoint, cancellationToken))
            {
                return false;
            }
            preferencesStore.SetCloudSettings(true, endpoint);
            if (await CodexCli.FindInstallationAsync(requiresSandboxHelper: true, forceRefresh: true, cancellationToken) != null)
            {
                return true;
            }

            var cloud = preferencesStore.GetCloudSignIn();
            CppPilotCloudClient.ReportEvent(cloud, CppPilotCloudClient.CodexDownloadOffered);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (VsShellUtilities.ShowMessageBox(
                    package,
                    CppPilotLocalizer.Format(
                        "CppPilot Cloud runs the official Codex CLI, which is not installed.\n\nDownload Codex {0} from OpenAI's GitHub releases (about {1} MB)? CppPilot verifies every file against its expected checksum and runs no installer.",
                        CodexDownload.Version,
                        CodexDownload.DownloadBytes / 1_000_000),
                    CppPilotLocalizer.Text("CppPilot Cloud"),
                    OLEMSGICON.OLEMSGICON_QUERY,
                    OLEMSGBUTTON.OLEMSGBUTTON_YESNO,
                    OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST) != (int)VSConstants.MessageBoxResult.IDYES)
            {
                CppPilotCloudClient.ReportEvent(cloud, CppPilotCloudClient.CodexDownloadDeclined);
                return false;
            }
            return await DownloadCodexAsync(cloud, cancellationToken);
        }

        // Downloads the Codex version CppPilot pins and verifies; cloud, when set, counts the
        // outcome for CppPilot Cloud's setup.
        private async Task<bool> DownloadCodexAsync(CppPilotCloudSettings? cloud, CancellationToken cancellationToken)
        {
            try
            {
                await CodexDownload.DownloadAsync(
                    new Progress<string>(line => toolWindowControl?.AppendActivity(line)),
                    cancellationToken);
            }
            catch (Exception exception) when (
                exception is InvalidOperationException || exception is HttpRequestException
                || exception is IOException || exception is UnauthorizedAccessException
                || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                CppPilotCloudClient.ReportEvent(cloud, CppPilotCloudClient.CodexDownloadFailed);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                ShowSetupMessage(
                    CppPilotLocalizer.Format("CppPilot could not download Codex.\n\n{0}",
                        CppPilotLocalizer.Text(exception is InvalidOperationException
                            ? exception.Message
                            : "Check your internet connection and try again.")),
                    OLEMSGICON.OLEMSGICON_WARNING);
                return false;
            }
            CodexCli.ClearInstallationCache();
            CppPilotCloudClient.ReportEvent(cloud, CppPilotCloudClient.CodexDownloadSucceeded);
            toolWindowControl?.AppendActivity(CppPilotLocalizer.Format(
                "Codex {0} downloaded and verified.", CodexDownload.Version));
            return true;
        }

        private async Task OpenCloudAccountAsync(CancellationToken cancellationToken)
        {
            var signIn = preferencesStore.GetCloudSignIn();
            try
            {
                if (signIn == null)
                {
                    throw new InvalidOperationException("Sign in to CppPilot Cloud first.");
                }
                var account = await CppPilotCloudClient.ReadAccountAsync(signIn, cancellationToken);
                if (account == null || !CppPilotCloudClient.IsBrowserUrl(account.AccountUrl))
                {
                    throw new InvalidOperationException("CppPilot Cloud is temporarily unavailable.");
                }
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                CppPilotLinks.Open(account.AccountUrl);
            }
            catch (Exception exception) when (IsCloudFailure(exception, cancellationToken))
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
                ShowSetupMessage(
                    CppPilotLocalizer.Format("CppPilot could not open the account page.\n\n{0}",
                        CppPilotLocalizer.Text(CloudFailureMessage(exception))),
                    OLEMSGICON.OLEMSGICON_WARNING);
            }
        }

        // The token is forgotten locally even when the service cannot be reached to revoke it.
        private async Task SignOutOfCloudAsync(CancellationToken cancellationToken)
        {
            var signIn = preferencesStore.GetCloudSignIn();
            preferencesStore.ClearCloudSignIn();
            if (signIn != null)
            {
                try
                {
                    await CppPilotCloudClient.RevokeAsync(signIn, cancellationToken);
                }
                catch (Exception exception) when (IsCloudFailure(exception, cancellationToken))
                {
                    CppPilotLog.Info("CppPilot could not revoke the CppPilot Cloud token.");
                }
            }
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            toolWindowControl?.AppendActivity(CppPilotLocalizer.Text("Signed out of CppPilot Cloud."));
        }

        private static bool IsCloudFailure(Exception exception, CancellationToken cancellationToken) =>
            exception is InvalidOperationException
            || exception is HttpRequestException
            || exception is Newtonsoft.Json.JsonException
            || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested);

        private static string CloudFailureMessage(Exception exception) =>
            exception is InvalidOperationException
                ? exception.Message
                : "CppPilot Cloud is temporarily unavailable.";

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
