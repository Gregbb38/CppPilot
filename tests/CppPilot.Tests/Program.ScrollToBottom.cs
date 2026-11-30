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

                    // A narrower window makes the transcript taller: the reader at the end stays there.
                    window.Width = 380;
                    Settle();
                    Assert(CppPilotToolWindowControl.IsNearBottom(control.PageScrollViewer.VerticalOffset, control.PageScrollViewer.ScrollableHeight),
                        "Resizing the window left the reader above the latest message.");
                    Assert(control.ScrollToBottomButton.Visibility != Visibility.Visible, "The button is shown at the bottom after resizing.");

                    // A reader higher up is not pulled to the end by a resize.
                    control.PageScrollViewer.ScrollToTop();
                    Settle();
                    window.Width = 700;
                    Settle();
                    Assert(control.PageScrollViewer.VerticalOffset == 0, "Resizing pulled a reader away from the top of the chat.");

                    // Home, opened from the end of a chat, starts at its top and stays there.
                    control.PageScrollViewer.ScrollToEnd();
                    Settle();
                    control.ShowHome("CppPilot", "main", hasSolution: true, hasGitWorkspace: true, hasSelectedProject: false);
                    window.Height = 260;
                    Settle();
                    window.Width = 380;
                    Settle();
                    Assert(control.PageScrollViewer.ScrollableHeight > 0, "Home does not scroll in the small window.");
                    Assert(control.PageScrollViewer.VerticalOffset == 0, "Home did not open at its top after a chat.");
                    Assert(control.ScrollToBottomButton.Visibility != Visibility.Visible, "The chat button is shown on Home.");

                    // Settings opened from the bottom of Home start at their top.
                    control.PageScrollViewer.ScrollToEnd();
                    Settle();
                    control.ShowSettings(new System.Windows.Controls.UserControl { Height = 1200 });
                    Settle();
                    Assert(control.PageScrollViewer.VerticalOffset == 0, "The settings opened scrolled down like Home.");
                    control.HideSettings();
                    Settle();
                    window.Height = 420;
                    window.Width = 700;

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
