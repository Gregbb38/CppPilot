using System.Windows;
using System.Collections.Generic;
using System.Linq;

namespace CppPilot
{
    internal enum CodexSettingsChoice
    {
        Close,
        Test,
        Rescan,
        Change,
        SaveSettings
    }

    public partial class CodexSettingsDialog : Window
    {
        private static string DefaultModelLabel => CppPilotLocalizer.Text("Codex default");

        public CodexSettingsDialog(
            string status,
            string selectedModel,
            IEnumerable<string> availableModels,
            string selectedUiLanguage = "",
            bool crashNotificationsEnabled = true)
        {
            InitializeComponent();
            CppPilotLocalizer.Apply(this);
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
        }

        internal CodexSettingsChoice Choice { get; private set; }
        internal string SelectedModel { get; private set; } = string.Empty;
        internal string SelectedUiLanguage { get; private set; } = string.Empty;
        internal bool CrashNotificationsEnabled { get; private set; } = true;

        private void SaveSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            var model = ModelComboBox.Text.Trim();
            SelectedModel = string.Equals(
                model,
                DefaultModelLabel,
                System.StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : model;
            SelectedUiLanguage = LanguageComboBox.SelectedValue as string ?? string.Empty;
            CrashNotificationsEnabled = CrashNotificationsCheckBox.IsChecked == true;
            CloseWithChoice(CodexSettingsChoice.SaveSettings);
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
            CloseWithChoice(CodexSettingsChoice.Test);
        }

        private void RescanButton_Click(object sender, RoutedEventArgs e)
        {
            CloseWithChoice(CodexSettingsChoice.Rescan);
        }

        private void ChangeButton_Click(object sender, RoutedEventArgs e)
        {
            CloseWithChoice(CodexSettingsChoice.Change);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = CodexSettingsChoice.Close;
            DialogResult = false;
        }

        private void CloseWithChoice(CodexSettingsChoice choice)
        {
            Choice = choice;
            DialogResult = true;
        }
    }
}
