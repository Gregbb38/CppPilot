using System.Threading.Tasks;
using System.Windows;

namespace CppPilot
{
    internal enum CppPilotCloudChoice
    {
        Close,
        Use,
        Stop,
        Account,
        SignOut
    }

    // The CppPilot Cloud account, shown inside the CppPilot tool window like the AI CLI
    // settings. The service address is the same for everyone and is not shown.
    public partial class CppPilotCloudView : System.Windows.Controls.UserControl
    {
        private readonly TaskCompletionSource<CppPilotCloudChoice> completion =
            new TaskCompletionSource<CppPilotCloudChoice>();

        // account: the signed-in email, or empty; status: the plan and usage of that account.
        public CppPilotCloudView(string account, string status = "", bool inUse = false)
        {
            InitializeComponent();
            CppPilotLocalizer.Apply(this);
            var signedIn = account.Length > 0;
            AccountText.Text = signedIn
                ? CppPilotLocalizer.Format("Signed in: {0}", account)
                : CppPilotLocalizer.Text("Not signed in.");
            StatusText.Text = !signedIn
                ? CppPilotLocalizer.Text("Sign in to start with the free plan.")
                : (status.Length > 0 ? status + "\n" : string.Empty)
                    + CppPilotLocalizer.Text(inUse
                        ? "CppPilot runs Codex with CppPilot Cloud."
                        : "CppPilot uses your own Codex or Claude CLI.");
            UseButton.Visibility = inUse ? Visibility.Collapsed : Visibility.Visible;
            StopButton.Visibility = inUse ? Visibility.Visible : Visibility.Collapsed;
            var accountActions = signedIn ? Visibility.Visible : Visibility.Collapsed;
            AccountButton.Visibility = accountActions;
            SignOutButton.Visibility = accountActions;
        }

        internal CppPilotCloudChoice Choice { get; private set; }

        // Completes with the action the user chose; the view is disabled from then on, and
        // CppPilot shows a new one with the updated state when the page stays open.
        internal Task<CppPilotCloudChoice> Completion => completion.Task;

        internal void Cancel()
        {
            CloseWithChoice(CppPilotCloudChoice.Close);
        }

        private void UseButton_Click(object sender, RoutedEventArgs e) =>
            CloseWithChoice(CppPilotCloudChoice.Use);

        private void StopButton_Click(object sender, RoutedEventArgs e) =>
            CloseWithChoice(CppPilotCloudChoice.Stop);

        private void AccountButton_Click(object sender, RoutedEventArgs e) =>
            CloseWithChoice(CppPilotCloudChoice.Account);

        private void SignOutButton_Click(object sender, RoutedEventArgs e) =>
            CloseWithChoice(CppPilotCloudChoice.SignOut);

        private void PricingButton_Click(object sender, RoutedEventArgs e) =>
            CppPilotLinks.Open(CppPilotLinks.CloudPricing);

        private void CloseButton_Click(object sender, RoutedEventArgs e) =>
            CloseWithChoice(CppPilotCloudChoice.Close);

        private void CloseWithChoice(CppPilotCloudChoice choice)
        {
            Choice = choice;
            IsEnabled = false;
            completion.TrySetResult(choice);
        }
    }
}
