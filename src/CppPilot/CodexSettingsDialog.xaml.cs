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
        SaveModel
    }

    public partial class CodexSettingsDialog : Window
    {
        private const string DefaultModelLabel = "Codex default";

        public CodexSettingsDialog(
            string status,
            string selectedModel,
            IEnumerable<string> availableModels)
        {
            InitializeComponent();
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
        }

        internal CodexSettingsChoice Choice { get; private set; }
        internal string SelectedModel { get; private set; } = string.Empty;

        private void SaveModelButton_Click(object sender, RoutedEventArgs e)
        {
            var model = ModelComboBox.Text.Trim();
            SelectedModel = string.Equals(
                model,
                DefaultModelLabel,
                System.StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : model;
            CloseWithChoice(CodexSettingsChoice.SaveModel);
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
