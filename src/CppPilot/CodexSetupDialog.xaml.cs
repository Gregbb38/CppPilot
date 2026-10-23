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
        {
            InitializeComponent();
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
