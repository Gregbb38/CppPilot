using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace CppPilot
{
    public partial class BranchParentSelectionDialog : Window
    {
        internal BranchParentSelectionDialog(
            string currentBranch,
            string reason,
            IEnumerable<string> candidates,
            string? previousSelection = null)
        {
            InitializeComponent();
            CppPilotLocalizer.Apply(this);
            CurrentBranchText.Text = CppPilotLocalizer.Format(
                "Current branch: {0}", currentBranch);
            ReasonText.Text = reason;
            ParentCombo.ItemsSource = (candidates ?? Array.Empty<string>())
                .Where(candidate => !string.IsNullOrWhiteSpace(candidate))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (!string.IsNullOrWhiteSpace(previousSelection))
            {
                ParentCombo.Text = previousSelection;
            }
            else if (ParentCombo.Items.Count > 0)
            {
                ParentCombo.SelectedIndex = 0;
            }
        }

        internal string SelectedParent { get; private set; } = string.Empty;

        private void ReviewButton_Click(object sender, RoutedEventArgs e)
        {
            SelectedParent = ParentCombo.Text.Trim();
            if (SelectedParent.Length == 0)
            {
                ParentCombo.Focus();
                return;
            }

            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
