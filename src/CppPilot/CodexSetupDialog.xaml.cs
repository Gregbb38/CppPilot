using System.Windows;

namespace CppPilot
{
    public enum CodexSetupChoice
    {
        Cancel,
        Install,
        Select
    }

    public partial class CodexSetupDialog : Window
    {
        public CodexSetupDialog(string details)
        {
            InitializeComponent();
            CppPilotLocalizer.Apply(this);
            if (!string.IsNullOrWhiteSpace(details))
            {
                SetupDescription.Text = details
                    + "\n\n"
                    + CppPilotLocalizer.Text(
                        "Install Codex with the official OpenAI installer, or select an existing codex.exe.");
            }
        }

        public CodexSetupChoice Choice { get; private set; }

        private void InstallButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = CodexSetupChoice.Install;
            DialogResult = true;
        }

        private void SelectButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = CodexSetupChoice.Select;
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = CodexSetupChoice.Cancel;
            DialogResult = false;
        }
    }
}
