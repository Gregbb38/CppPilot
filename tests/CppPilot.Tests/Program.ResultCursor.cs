using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        // The mouse must never be turned into a position in the result text: in Visual Studio 18
        // that hit test can end devenv with Environment.FailFast. The cursor, a click, the context
        // menu and the keyboard leave the text alone; links keep the hand cursor, and the control
        // keeps the RichTextBox look.
        private static void ResultMouseDoesNotHitTestTheText()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                var window = new Window
                {
                    Content = control,
                    Width = 600,
                    Height = 500,
                    Left = -10000,
                    Top = -10000,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    WindowStyle = WindowStyle.None
                };
                window.Show();
                try
                {
                    control.ShowReviewResult(
                        "Branch review",
                        "- [P1] Leak — [[a.cpp|3|1]]: the buffer is never freed; see [the guide](https://cpppilot.com/errors).",
                        canFix: true);
                    window.UpdateLayout();
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

                    var result = control.ResultDocument;
                    Assert(result is ResultRichTextBox, "The result view is a plain RichTextBox, whose cursor hit-tests the text.");
                    Assert(result.Template != null && result.ActualHeight > 0, "The result view lost the RichTextBox template.");

                    var link = FindHyperlinks(result.Document.Blocks)
                        .FirstOrDefault(hyperlink => new TextRange(hyperlink.ContentStart, hyperlink.ContentEnd).Text == "the guide");
                    Assert(link != null, "The test review has no web link.");
                    Assert(RaiseQueryCursor(link!) == Cursors.Hand, "A link no longer shows the hand cursor.");
                    Assert(RaiseQueryCursor(result) == Cursors.Arrow, "The result text shows a text cursor although it cannot be selected.");

                    result.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
                    result.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
                    Assert(!result.IsKeyboardFocusWithin && result.Selection.IsEmpty, "A click placed a caret or a selection in the result.");
                    Assert(!result.Focusable && !result.IsTabStop, "The keyboard can still move a caret in the result.");

                    // Keys typed while a link of the result has the focus.
                    Assert(RaisePreviewKey(link!, result, Key.Down), "The arrow keys still reach the result text from a focused link.");
                    Assert(ResultRichTextBox.MovesOrSelectsText(Key.End, ModifierKeys.Shift)
                        && ResultRichTextBox.MovesOrSelectsText(Key.A, ModifierKeys.Control),
                        "Shift+End or Ctrl+A still selects text in the result.");
                    Assert(!RaisePreviewKey(link!, result, Key.Enter), "Enter no longer reaches the focused link.");

                    var menu = (ContextMenuEventArgs)typeof(ContextMenuEventArgs)
                        .GetConstructor(
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                            null,
                            new[] { typeof(object), typeof(bool) },
                            null)!
                        .Invoke(new object[] { result, true });
                    menu.RoutedEvent = FrameworkElement.ContextMenuOpeningEvent;
                    result.RaiseEvent(menu);
                    Assert(menu.Handled, "The result still opens the text context menu.");
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // Whether the result stopped the key on its way to the element.
        private static bool RaisePreviewKey(IInputElement element, Visual source, Key key)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(source), 0, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            };
            element.RaiseEvent(args);
            return args.Handled;
        }

        private static Cursor? RaiseQueryCursor(IInputElement element)
        {
            var args = new QueryCursorEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.QueryCursorEvent };
            element.RaiseEvent(args);
            return args.Cursor;
        }

        private static System.Collections.Generic.IEnumerable<Hyperlink> FindHyperlinks(BlockCollection blocks)
        {
            foreach (var block in blocks)
            {
                if (block is Section section)
                {
                    foreach (var link in FindHyperlinks(section.Blocks))
                    {
                        yield return link;
                    }
                }
                else if (block is Paragraph paragraph)
                {
                    foreach (var link in FindHyperlinks(paragraph.Inlines))
                    {
                        yield return link;
                    }
                }
            }
        }

        private static System.Collections.Generic.IEnumerable<Hyperlink> FindHyperlinks(InlineCollection inlines)
        {
            foreach (var inline in inlines)
            {
                if (inline is Hyperlink hyperlink)
                {
                    yield return hyperlink;
                }
                else if (inline is Span span)
                {
                    foreach (var link in FindHyperlinks(span.Inlines))
                    {
                        yield return link;
                    }
                }
            }
        }
    }
}
