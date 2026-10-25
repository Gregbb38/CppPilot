using System.Windows;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CppPilot
{
    internal enum AgentCliSettingsChoice
    {
        Close,
        Test,
        Rescan,
        Change,
        SaveSettings,
        Install,
        RevokePermission,
        ClearPermissions,
        CloudSignIn,
        CloudBilling,
        CloudAccount,
        CloudSignOut
    }

    // The AI CLI settings, shown inside the CppPilot tool window. A separate window would be
    // modeless, and Visual Studio keeps keys such as Delete and the arrows from reaching the
    // text fields of modeless windows.
    public partial class AgentCliSettingsView : System.Windows.Controls.UserControl
    {
        private readonly bool codexInstalled;
        private readonly bool claudeInstalled;
        private readonly string[] codexModels;
        private string codexModel;
        private string claudeModel;
        private bool settingsInitialized;
        private readonly TaskCompletionSource<AgentCliSettingsChoice> completion =
            new TaskCompletionSource<AgentCliSettingsChoice>();
        private readonly bool cloudSignedIn;

        private string DefaultModelLabel => SelectedProvider == AgentCliProvider.Claude
            ? CppPilotLocalizer.Text("Claude default")
            : CppPilotLocalizer.Text("Codex default");

        public AgentCliSettingsView(
            string status,
            string selectedModel,
            IEnumerable<string> availableModels,
            string selectedUiLanguage = "",
            bool crashNotificationsEnabled = true,
            string selectedProvider = AgentCliProvider.Codex,
            bool codexInstalled = true,
            bool claudeInstalled = true,
            IEnumerable<AgentPermissionGrant>? persistentPermissions = null,
            string? codexModel = null,
            string? claudeModel = null,
            IEnumerable<string>? codexModels = null,
            string mcpConfigurationPath = "",
            bool visualStudioMcpEnabled = true,
            bool cloudEnabled = false,
            string cloudEndpoint = CppPilotCloudSettings.DefaultEndpoint,
            string cloudAccount = "")
        {
            this.codexInstalled = codexInstalled;
            this.claudeInstalled = claudeInstalled;
            this.codexModels = (codexModels ?? availableModels ?? Enumerable.Empty<string>())
                .Distinct(System.StringComparer.OrdinalIgnoreCase)
                .ToArray();
            InitializeComponent();
            CppPilotLocalizer.Apply(this);
            SelectedProvider = AgentCliProvider.Normalize(selectedProvider);
            this.codexModel = codexModel
                ?? (SelectedProvider == AgentCliProvider.Codex ? selectedModel : string.Empty);
            this.claudeModel = claudeModel
                ?? (SelectedProvider == AgentCliProvider.Claude ? selectedModel : string.Empty);
            ProviderComboBox.ItemsSource = new[]
            {
                AgentCliProvider.Codex,
                AgentCliProvider.Claude
            };
            ProviderComboBox.SelectedItem = SelectedProvider;
            StatusText.Text = status;
            UpdateModelChoices();
            LanguageComboBox.ItemsSource = new[]
            {
                new UiLanguageOption(string.Empty, CppPilotLocalizer.Text("Automatic (Visual Studio)")),
                new UiLanguageOption("en", "English"),
                new UiLanguageOption("fr", "Français"),
                new UiLanguageOption("de", "Deutsch"),
                new UiLanguageOption("it", "Italiano"),
                new UiLanguageOption("es", "Español")
            };
            LanguageComboBox.SelectedValue =
                CppPilotPreferencesStore.NormalizeUiLanguage(selectedUiLanguage);
            CrashNotificationsCheckBox.IsChecked = crashNotificationsEnabled;
            McpConfigurationPathTextBox.Text = mcpConfigurationPath;
            VisualStudioMcpCheckBox.IsChecked = visualStudioMcpEnabled;
            CloudCheckBox.IsChecked = cloudEnabled;
            CloudEndpointTextBox.Text = cloudEndpoint;
            cloudSignedIn = cloudAccount.Length > 0;
            CloudAccountText.Text = cloudSignedIn
                ? CppPilotLocalizer.Format("Signed in: {0}", cloudAccount)
                : CppPilotLocalizer.Text("Not signed in.");
            CloudBillingButton.IsEnabled = cloudSignedIn;
            CloudAccountButton.IsEnabled = cloudSignedIn;
            CloudSignOutButton.IsEnabled = cloudSignedIn;
            PersistentPermissionsListBox.ItemsSource =
                (persistentPermissions ?? Enumerable.Empty<AgentPermissionGrant>()).ToArray();
            PersistentPermissionsListBox.SelectedIndex =
                PersistentPermissionsListBox.Items.Count > 0 ? 0 : -1;
            RevokePermissionButton.IsEnabled = PersistentPermissionsListBox.Items.Count > 0;
            ClearPermissionsButton.IsEnabled = PersistentPermissionsListBox.Items.Count > 0;
            UpdateInstallAction();
            settingsInitialized = true;
        }

        internal AgentCliSettingsChoice Choice { get; private set; }
        internal string SelectedModel { get; private set; } = string.Empty;
        internal string SelectedUiLanguage { get; private set; } = string.Empty;
        internal bool CrashNotificationsEnabled { get; private set; } = true;
        internal string McpConfigurationPath { get; private set; } = string.Empty;
        internal bool VisualStudioMcpEnabled { get; private set; } = true;
        internal string SelectedProvider { get; private set; } = AgentCliProvider.Codex;
        internal bool CloudEnabled { get; private set; }
        internal string CloudEndpoint { get; private set; } = string.Empty;
        internal AgentPermissionGrant? SelectedPersistentPermission { get; private set; }

        // Completes with the action the user chose; the view is disabled from then on, and
        // CppPilot shows a new one with the updated state when the settings stay open.
        internal Task<AgentCliSettingsChoice> Completion => completion.Task;

        internal void Cancel()
        {
            CloseWithChoice(AgentCliSettingsChoice.Close);
        }

        private void SaveSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            try
            {
                if (McpConfigurationPath.Length > 0)
                {
                    AgentMcpConfiguration.CreateClaudeArguments(McpConfigurationPath);
                    AgentMcpConfiguration.CreateCodexArguments(McpConfigurationPath);
                }
            }
            catch (System.ArgumentException exception)
            {
                StatusText.Text = CppPilotLocalizer.Text(exception.Message);
                return;
            }
            if (CppPilotCloudSettings.NormalizeEndpoint(CloudEndpoint) == null)
            {
                StatusText.Text = CppPilotLocalizer.Text("Enter an HTTPS CppPilot Cloud address.");
                return;
            }
            if (CloudEnabled && !cloudSignedIn)
            {
                StatusText.Text = CppPilotLocalizer.Text("Sign in to CppPilot Cloud first.");
                return;
            }
            CloseWithChoice(AgentCliSettingsChoice.SaveSettings);
        }

        private void BrowseMcpButton_Click(object sender, RoutedEventArgs e)
        {
            var picker = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "JSON (*.json)|*.json",
                CheckFileExists = true,
                Multiselect = false
            };
            if (picker.ShowDialog(Window.GetWindow(this)) == true)
            {
                McpConfigurationPathTextBox.Text = picker.FileName;
            }
        }

        private void CaptureSettings()
        {
            SelectedProvider = AgentCliProvider.Normalize(
                ProviderComboBox.SelectedItem as string);
            SelectedModel = NormalizeModel(ModelComboBox.Text);
            SelectedUiLanguage = LanguageComboBox.SelectedValue as string ?? string.Empty;
            CrashNotificationsEnabled = CrashNotificationsCheckBox.IsChecked == true;
            McpConfigurationPath = McpConfigurationPathTextBox.Text.Trim();
            VisualStudioMcpEnabled = VisualStudioMcpCheckBox.IsChecked == true;
            CloudEnabled = CloudCheckBox.IsChecked == true;
            CloudEndpoint = CloudEndpointTextBox.Text.Trim();
        }

        private void ProviderComboBox_SelectionChanged(
            object sender,
            System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (settingsInitialized)
            {
                RememberVisibleModel();
            }
            SelectedProvider = AgentCliProvider.Normalize(
                ProviderComboBox.SelectedItem as string);
            if (settingsInitialized)
            {
                UpdateModelChoices();
            }
            UpdateInstallAction();
        }

        private void RememberVisibleModel()
        {
            if (ModelComboBox == null)
            {
                return;
            }
            var model = NormalizeModel(ModelComboBox.Text);
            if (SelectedProvider == AgentCliProvider.Claude)
            {
                claudeModel = model;
            }
            else
            {
                codexModel = model;
            }
        }

        private void UpdateModelChoices()
        {
            if (ModelComboBox == null)
            {
                return;
            }
            var selectedModel = SelectedProvider == AgentCliProvider.Claude
                ? claudeModel
                : codexModel;
            ModelComboBox.ItemsSource = new[] { DefaultModelLabel }
                .Concat(SelectedProvider == AgentCliProvider.Codex
                    ? codexModels
                    : Enumerable.Empty<string>())
                .Concat(string.IsNullOrWhiteSpace(selectedModel)
                    ? Enumerable.Empty<string>()
                    : new[] { selectedModel })
                .Distinct(System.StringComparer.OrdinalIgnoreCase)
                .ToArray();
            ModelComboBox.Text = string.IsNullOrWhiteSpace(selectedModel)
                ? DefaultModelLabel
                : selectedModel;
        }

        private string NormalizeModel(string? value)
        {
            var model = value?.Trim() ?? string.Empty;
            return string.Equals(model, DefaultModelLabel, System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(model, "Codex default", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(model, "Claude default", System.StringComparison.OrdinalIgnoreCase)
                    ? string.Empty
                    : model;
        }

        private void UpdateInstallAction()
        {
            if (InstallButton == null)
            {
                return;
            }

            CloudPanel.Visibility = SelectedProvider == AgentCliProvider.Codex
                ? Visibility.Visible
                : Visibility.Collapsed;
            var installed = SelectedProvider == AgentCliProvider.Claude
                ? claudeInstalled
                : codexInstalled;
            InstallButton.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        }

        private void InstallButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(AgentCliSettingsChoice.Install);
        }

        public sealed class UiLanguageOption
        {
            internal UiLanguageOption(string code, string displayName)
            {
                Code = code;
                DisplayName = displayName;
            }

            public string Code { get; }
            public string DisplayName { get; }
        }

        private void TestButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(AgentCliSettingsChoice.Test);
        }

        private void RescanButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(AgentCliSettingsChoice.Rescan);
        }

        private void ChangeButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(AgentCliSettingsChoice.Change);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            CloseWithChoice(AgentCliSettingsChoice.Close);
        }

        private void RevokePermissionButton_Click(object sender, RoutedEventArgs e)
        {
            SelectedPersistentPermission =
                PersistentPermissionsListBox.SelectedItem as AgentPermissionGrant;
            if (SelectedPersistentPermission != null)
            {
                CaptureSettings();
                CloseWithChoice(AgentCliSettingsChoice.RevokePermission);
            }
        }

        private void ClearPermissionsButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(AgentCliSettingsChoice.ClearPermissions);
        }

        private void CloudSignInButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            if (CppPilotCloudSettings.NormalizeEndpoint(CloudEndpoint) == null)
            {
                StatusText.Text = CppPilotLocalizer.Text("Enter an HTTPS CppPilot Cloud address.");
                return;
            }
            CloseWithChoice(AgentCliSettingsChoice.CloudSignIn);
        }

        private void CloudBillingButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(AgentCliSettingsChoice.CloudBilling);
        }

        private void CloudAccountButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(AgentCliSettingsChoice.CloudAccount);
        }

        private void CloudSignOutButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(AgentCliSettingsChoice.CloudSignOut);
        }

        private void CloseWithChoice(AgentCliSettingsChoice choice)
        {
            Choice = choice;
            IsEnabled = false;
            completion.TrySetResult(choice);
        }
    }
}
