using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        // Screen readers read CppPilot results through the RichTextBox text pattern; it must follow
        // every page, not only the first document the control showed.
        private static void ResultTextIsReadableByScreenReaders()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                control.ShowError("First accessible page", canFix: false);
                AssertAccessibleText(control, "First accessible page");
                control.ShowError("Second accessible page", canFix: false);
                AssertAccessibleText(control, "Second accessible page");
            });
        }

        private static void AssertAccessibleText(CppPilotToolWindowControl control, string expected)
        {
            var peer = UIElementAutomationPeer.CreatePeerForElement(control.ResultDocument);
            var text = ((ITextProvider)peer.GetPattern(PatternInterface.Text)).DocumentRange.GetText(-1);
            Assert(text.Contains(expected), "Screen readers cannot read the result \"" + expected + "\"; they read: \"" + text + "\".");
        }
    }
}
