using System.Windows;

namespace CppPilot
{
    internal enum CodexSettingsChoice
    {
        Close,
        Test,
        Rescan,
        Change
    }

    public partial class CodexSettingsDialog : Window
    {
        public CodexSettingsDialog(string status)
        {
            InitializeComponent();
            StatusText.Text = status;
        }

        internal CodexSettingsChoice Choice { get; private set; }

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
