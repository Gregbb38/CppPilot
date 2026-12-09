using System.Linq;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Automation.Text;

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

        // A screen reader asking for the text under a point, for the visible text or for the next
        // line must not make WPF look for the text at a point or on a line, which can end Visual
        // Studio 18: it gets the paragraph or link under the point, the whole result, and moves
        // by paragraph.
        private static void ScreenReadersNeverAskForTheTextAtAPoint()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                var window = new System.Windows.Window
                {
                    Content = control,
                    Width = 600,
                    Height = 500,
                    Left = -10000,
                    Top = -10000,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    WindowStyle = System.Windows.WindowStyle.None
                };
                window.Show();
                try
                {
                    control.ShowCrashAnalysis("Repeated line.\n\nRepeated line.\n\nSee [the guide](https://cpppilot.com/errors) for details.");
                    window.UpdateLayout();
                    var result = control.ResultDocument;
                    var peer = UIElementAutomationPeer.CreatePeerForElement(result);
                    var text = (ITextProvider)peer.GetPattern(PatternInterface.Text);
                    Assert(text is ResultTextProvider, "The result still answers screen readers with the WPF text search.");

                    var repeated = new System.Collections.Generic.List<System.Windows.Documents.Paragraph>();
                    CollectParagraphs(result.Document.Blocks, "Repeated line.", repeated);
                    Assert(repeated.Count == 2, "The test result does not show the repeated line twice.");
                    var range = text.RangeFromPoint(ScreenPointOf(result, repeated[1].ContentStart));
                    Assert(range.GetText(-1).Trim() == "Repeated line.", "The text under the point is not its paragraph: \"" + range.GetText(-1) + "\".");
                    var first = text.DocumentRange.FindText("Repeated line.", false, false);
                    Assert(range.CompareEndpoints(TextPatternRangeEndpoint.Start, first, TextPatternRangeEndpoint.Start) > 0,
                        "The point over the second repeated line returned the first one.");

                    var link = FindHyperlinks(result.Document.Blocks).Single(hyperlink =>
                        new System.Windows.Documents.TextRange(hyperlink.ContentStart, hyperlink.ContentEnd).Text == "the guide");
                    var linkRange = text.RangeFromPoint(ScreenPointOf(result, link.ContentStart));
                    Assert(linkRange.GetText(-1) == "the guide", "The text under the link is not the link: \"" + linkRange.GetText(-1) + "\".");

                    var visible = text.GetVisibleRanges();
                    Assert(visible.Length == 1 && visible[0].GetText(-1).Contains("for details."), "The visible text is not the whole result.");

                    var line = text.DocumentRange;
                    line.MoveEndpointByRange(TextPatternRangeEndpoint.End, line, TextPatternRangeEndpoint.Start);
                    line.ExpandToEnclosingUnit(TextUnit.Line);
                    Assert(line.GetText(-1).Trim().Length > 0, "The first line of the result is empty.");
                    var moves = 0;
                    while (!line.GetText(-1).Contains("the guide") && moves < 10 && line.Move(TextUnit.Line, 1) == 1)
                    {
                        moves++;
                        Assert(!line.GetText(-1).Contains("Repeated line.") || line.GetText(-1).Trim() == "Repeated line.",
                            "A line move did not stop at a whole paragraph: \"" + line.GetText(-1) + "\".");
                    }
                    Assert(line.GetText(-1).Contains("the guide"), "Moving line by line does not reach the paragraph with the link.");
                    Assert(text.DocumentRange.Compare(text.DocumentRange), "Ranges of the result can no longer be compared.");
                }
                finally
                {
                    window.Close();
                }
            });
        }

        private static System.Windows.Point ScreenPointOf(System.Windows.Controls.RichTextBox result, System.Windows.Documents.TextPointer position)
        {
            var rectangle = position.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward);
            return result.PointToScreen(new System.Windows.Point(rectangle.Left + 3, rectangle.Top + rectangle.Height / 2));
        }

        private static void CollectParagraphs(
            System.Windows.Documents.BlockCollection blocks,
            string text,
            System.Collections.Generic.List<System.Windows.Documents.Paragraph> found)
        {
            foreach (var block in blocks)
            {
                if (block is System.Windows.Documents.Section section)
                {
                    CollectParagraphs(section.Blocks, text, found);
                }
                else if (block is System.Windows.Documents.Paragraph paragraph
                    && new System.Windows.Documents.TextRange(paragraph.ContentStart, paragraph.ContentEnd).Text.Trim() == text)
                {
                    found.Add(paragraph);
                }
            }
        }

        private static void AssertAccessibleText(CppPilotToolWindowControl control, string expected)
        {
            var peer = UIElementAutomationPeer.CreatePeerForElement(control.ResultDocument);
            var text = ((ITextProvider)peer.GetPattern(PatternInterface.Text)).DocumentRange.GetText(-1);
            Assert(text.Contains(expected), "Screen readers cannot read the result \"" + expected + "\"; they read: \"" + text + "\".");
        }
    }
}
