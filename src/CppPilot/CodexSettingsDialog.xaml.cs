using System.Windows;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CppPilot
{
    internal enum CodexSettingsChoice
    {
        Close,
        Test,
        Rescan,
        Change,
        SaveSettings,
        Install,
        RevokePermission,
        ClearPermissions
    }

    public partial class CodexSettingsDialog : Window
    {
        private readonly bool codexInstalled;
        private readonly bool claudeInstalled;

        private string DefaultModelLabel => SelectedProvider == AgentCliProvider.Claude
            ? "Claude default"
            : CppPilotLocalizer.Text("Codex default");

        public CodexSettingsDialog(
            string status,
            string selectedModel,
            IEnumerable<string> availableModels,
            string selectedUiLanguage = "",
            bool crashNotificationsEnabled = true,
            string selectedProvider = AgentCliProvider.Codex,
            bool codexInstalled = true,
            bool claudeInstalled = true,
            IEnumerable<AgentPermissionGrant>? persistentPermissions = null)
        {
            this.codexInstalled = codexInstalled;
            this.claudeInstalled = claudeInstalled;
            InitializeComponent();
            CppPilotLocalizer.Apply(this);
            SelectedProvider = AgentCliProvider.Normalize(selectedProvider);
            ProviderComboBox.ItemsSource = new[]
            {
                AgentCliProvider.Codex,
                AgentCliProvider.Claude
            };
            ProviderComboBox.SelectedItem = SelectedProvider;
            StatusText.Text = status;
            var models = new[] { DefaultModelLabel }
                .Concat(availableModels ?? Enumerable.Empty<string>())
                .Concat(string.IsNullOrWhiteSpace(selectedModel)
                    ? Enumerable.Empty<string>()
                    : new[] { selectedModel })
                .Distinct(System.StringComparer.OrdinalIgnoreCase)
                .ToArray();
            ModelComboBox.ItemsSource = models;
            ModelComboBox.Text = string.IsNullOrWhiteSpace(selectedModel)
                ? DefaultModelLabel
                : selectedModel;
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
            PersistentPermissionsListBox.ItemsSource =
                (persistentPermissions ?? Enumerable.Empty<AgentPermissionGrant>()).ToArray();
            PersistentPermissionsListBox.SelectedIndex =
                PersistentPermissionsListBox.Items.Count > 0 ? 0 : -1;
            RevokePermissionButton.IsEnabled = PersistentPermissionsListBox.Items.Count > 0;
            ClearPermissionsButton.IsEnabled = PersistentPermissionsListBox.Items.Count > 0;
            UpdateInstallAction();
        }

        internal CodexSettingsChoice Choice { get; private set; }
        internal string SelectedModel { get; private set; } = string.Empty;
        internal string SelectedUiLanguage { get; private set; } = string.Empty;
        internal bool CrashNotificationsEnabled { get; private set; } = true;
        internal string SelectedProvider { get; private set; } = AgentCliProvider.Codex;
        internal AgentPermissionGrant? SelectedPersistentPermission { get; private set; }

        internal Task<CodexSettingsChoice> ShowModelessAsync(Window? owner)
        {
            var completion = new TaskCompletionSource<CodexSettingsChoice>();
            if (owner != null)
            {
                Owner = owner;
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }

            Closed += (_, __) => completion.TrySetResult(Choice);
            Show();
            Activate();
            return completion.Task;
        }

        private void SaveSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(CodexSettingsChoice.SaveSettings);
        }

        private void CaptureSettings()
        {
            SelectedProvider = AgentCliProvider.Normalize(
                ProviderComboBox.SelectedItem as string);
            var model = ModelComboBox.Text.Trim();
            SelectedModel = string.Equals(model, DefaultModelLabel, System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(model, "Codex default", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(model, "Claude default", System.StringComparison.OrdinalIgnoreCase)
                    ? string.Empty
                    : model;
            SelectedUiLanguage = LanguageComboBox.SelectedValue as string ?? string.Empty;
            CrashNotificationsEnabled = CrashNotificationsCheckBox.IsChecked == true;
        }

        private void ProviderComboBox_SelectionChanged(
            object sender,
            System.Windows.Controls.SelectionChangedEventArgs e)
        {
            SelectedProvider = AgentCliProvider.Normalize(
                ProviderComboBox.SelectedItem as string);
            if (ModelComboBox != null)
            {
                ModelComboBox.Text = DefaultModelLabel;
            }
            UpdateInstallAction();
        }

        private void UpdateInstallAction()
        {
            if (InstallButton == null)
            {
                return;
            }

            var installed = SelectedProvider == AgentCliProvider.Claude
                ? claudeInstalled
                : codexInstalled;
            InstallButton.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        }

        private void InstallButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(CodexSettingsChoice.Install);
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
            CloseWithChoice(CodexSettingsChoice.Test);
        }

        private void RescanButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(CodexSettingsChoice.Rescan);
        }

        private void ChangeButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(CodexSettingsChoice.Change);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = CodexSettingsChoice.Close;
            Close();
        }

        private void RevokePermissionButton_Click(object sender, RoutedEventArgs e)
        {
            SelectedPersistentPermission =
                PersistentPermissionsListBox.SelectedItem as AgentPermissionGrant;
            if (SelectedPersistentPermission != null)
            {
                CaptureSettings();
                CloseWithChoice(CodexSettingsChoice.RevokePermission);
            }
        }

        private void ClearPermissionsButton_Click(object sender, RoutedEventArgs e)
        {
            CaptureSettings();
            CloseWithChoice(CodexSettingsChoice.ClearPermissions);
        }

        private void CloseWithChoice(CodexSettingsChoice choice)
        {
            Choice = choice;
            Close();
        }
    }
}
