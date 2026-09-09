using System.Windows;

namespace CppPilot
{
    public partial class FixAllErrorsConfirmationDialog : Window
    {
        public FixAllErrorsConfirmationDialog()
        {
            InitializeComponent();
            CppPilotLocalizer.Apply(this);
        }

        private void FixAllButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
