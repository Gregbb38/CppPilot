using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        // In a long conversation read from the top, the arrow button brings back the latest
        // message; it is hidden at the bottom and outside the chat.
        private static void ChatOffersToScrollToTheLatestMessage()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                var window = new Window
                {
                    Content = control,
                    Width = 700,
                    Height = 420,
                    Left = -10000,
                    Top = -10000,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    WindowStyle = WindowStyle.None
                };
                window.Show();
                try
                {
                    void Settle()
                    {
                        for (var pass = 0; pass < 5; pass++)
                        {
                            window.UpdateLayout();
                            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                        }
                    }

                    var conversation = new ChatConversation { WorkingDirectory = @"C:\work" };
                    conversation.Messages.AddRange(Enumerable.Range(1, 30).Select(index => new ChatHistoryMessage
                    {
                        Author = index % 2 == 0 ? "Codex" : "You",
                        Text = "Message " + index + ": " + string.Join(" ", Enumerable.Repeat("long text", 40))
                    }));
                    control.ShowChat(conversation, new[] { conversation });
                    Settle();
                    Assert(control.PageScrollViewer.ScrollableHeight > 0, "The test conversation does not scroll.");
                    Assert(control.ScrollToBottomButton.Visibility != Visibility.Visible, "The button is shown at the bottom of the chat.");

                    control.PageScrollViewer.ScrollToTop();
                    Settle();
                    Assert(control.ScrollToBottomButton.Visibility == Visibility.Visible, "The button is missing above the latest messages.");

                    control.ScrollToBottomButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Settle();
                    Assert(CppPilotToolWindowControl.IsNearBottom(control.PageScrollViewer.VerticalOffset, control.PageScrollViewer.ScrollableHeight),
                        "The button did not scroll to the latest message.");
                    Assert(control.ScrollToBottomButton.Visibility != Visibility.Visible, "The button stays after scrolling to the bottom.");

                    control.PageScrollViewer.ScrollToTop();
                    Settle();
                    control.ShowReviewResult("File review", string.Join("\n", Enumerable.Repeat("A long review line.", 200)), canFix: false);
                    control.PageScrollViewer.ScrollToTop();
                    Settle();
                    Assert(control.ScrollToBottomButton.Visibility != Visibility.Visible, "The button is shown outside the chat.");
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
