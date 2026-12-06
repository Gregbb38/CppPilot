using System.Windows;

namespace CppPilot
{
    public enum CodexSetupChoice
    {
        Cancel,
        Install,
        Select,
        Cloud
    }

    public partial class CodexSetupDialog : Window
    {
        public CodexSetupDialog(string details)
            : this(details, AgentCliProvider.Codex, offerCloud: true)
        {
        }

        // The same choices for Claude Code: CppPilot Cloud, which runs Codex, replaces a missing
        // Claude CLI as well, except for the chat when the plan does not include it.
        public CodexSetupDialog(string details, string provider, bool offerCloud)
        {
            InitializeComponent();
            if (provider == AgentCliProvider.Claude)
            {
                Title = "CppPilot: Claude CLI Setup";
                SetupTitle.Text = "Claude CLI is required";
                SetupDescription.Text = "CppPilot could not find Claude CLI.";
                OwnAccountTitle.Text = "Or use your own Claude account";
                OwnAccountText.Text = "Install Claude Code with the official Anthropic installer, or select an existing claude.exe or claude.cmd. CppPilot never runs an installer itself.";
                GuideUrlText.Text = CppPilotLinks.ClaudeCodeInstallation;
                SelectButton.Content = "Select claude.exe";
            }
            if (!offerCloud)
            {
                CloudCard.Visibility = Visibility.Collapsed;
                SelectButton.IsDefault = true;
            }
            CppPilotLocalizer.Apply(this);
            if (!string.IsNullOrWhiteSpace(details))
            {
                SetupDescription.Text = details;
            }
        }

        public CodexSetupChoice Choice { get; private set; }

        private void CloudButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = CodexSetupChoice.Cloud;
            DialogResult = true;
        }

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
