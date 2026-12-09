using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CppPilot
{
    // The read-only document that shows CppPilot results and the chat.
    //
    // To find the text under the mouse, WPF reformats the line at the width of its own content
    // and asserts that it holds as many characters as when it was laid out
    // (TextParaClient.GetTextPositionFromDistance: "Line length is out of sync"). A rounding
    // difference can break that line one character earlier; the assertion then ends the whole
    // devenv process with Environment.FailFast, which nothing can catch. It depends on the exact
    // text, font, DPI and width.
    //
    // RichTextBox asks for that position to choose the cursor, to place the caret or extend the
    // selection on a click or drag, to open its context menu, to show a drop caret, and to move
    // the caret up or down with the keyboard. This control never asks: it has no caret, no
    // selection and no keyboard focus. Links keep working, because they handle their own cursor
    // and clicks before the event reaches this control, and the Copy button copies the result.
    internal sealed class ResultRichTextBox : RichTextBox
    {
        static ResultRichTextBox()
        {
            // Keep the RichTextBox template and theme styles.
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(ResultRichTextBox),
                new FrameworkPropertyMetadata(typeof(RichTextBox)));
            // Without focus there is no caret for the arrow keys to move line by line.
            FocusableProperty.OverrideMetadata(
                typeof(ResultRichTextBox),
                new FrameworkPropertyMetadata(false));
            IsTabStopProperty.OverrideMetadata(
                typeof(ResultRichTextBox),
                new FrameworkPropertyMetadata(false));
        }

        protected override void OnQueryCursor(QueryCursorEventArgs e)
        {
            if (!e.Handled)
            {
                e.Cursor = Cursors.Arrow;
                e.Handled = true;
            }
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
        }

        protected override void OnContextMenuOpening(ContextMenuEventArgs e)
        {
            // The text menu only offers to copy a selection, which no longer exists.
            e.Handled = true;
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            RefuseDrop(e);
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            RefuseDrop(e);
        }

        protected override void OnDrop(DragEventArgs e)
        {
            RefuseDrop(e);
        }

        // The chat accepts files in its own preview handlers before the event gets here.
        private static void RefuseDrop(DragEventArgs e)
        {
            if (!e.Handled)
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
            }
        }
    }
}
