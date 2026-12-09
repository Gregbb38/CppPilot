using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Automation.Text;
using System.Windows.Documents;
using System.Windows.Media;

namespace CppPilot
{
    // Screen readers read the result through the UI Automation text pattern of the RichTextBox.
    // Three of its requests make WPF look for the text at a point or on the next line, which can
    // end devenv (see ResultRichTextBox): the text under a point (RangeFromPoint), the visible
    // text (GetVisibleRanges looks for the text at the corners of the view), and moving a range
    // by line or by page. This peer answers them without that search; everything else, such as
    // reading the text, words, characters and links, is WPF's own answer.
    internal sealed class ResultDocumentAutomationPeer : RichTextBoxAutomationPeer
    {
        private readonly ResultRichTextBox owner;
        private ResultTextProvider? textProvider;

        public ResultDocumentAutomationPeer(ResultRichTextBox owner)
            : base(owner)
        {
            this.owner = owner;
        }

        public override object GetPattern(PatternInterface patternInterface)
        {
            var pattern = base.GetPattern(patternInterface);
            if (patternInterface != PatternInterface.Text || !(pattern is ITextProvider text))
            {
                return pattern;
            }

            if (textProvider == null || !ReferenceEquals(textProvider.Inner, text))
            {
                textProvider = new ResultTextProvider(this, text);
            }

            return textProvider;
        }

        internal ResultRichTextBox Owner => owner;

        internal IRawElementProviderSimple? ProviderFor(DependencyObject element)
        {
            AutomationPeer? peer = element is UIElement uiElement
                ? UIElementAutomationPeer.CreatePeerForElement(uiElement)
                : element is ContentElement contentElement
                    ? ContentElementAutomationPeer.CreatePeerForElement(contentElement)
                    : null;
            return peer == null ? null : ProviderFromPeer(peer);
        }
    }

    internal sealed class ResultTextProvider : ITextProvider
    {
        private readonly ResultDocumentAutomationPeer peer;

        internal ResultTextProvider(ResultDocumentAutomationPeer peer, ITextProvider inner)
        {
            this.peer = peer;
            Inner = inner;
        }

        internal ITextProvider Inner { get; }

        public ITextRangeProvider DocumentRange => ResultTextRange.Wrap(Inner.DocumentRange);

        public SupportedTextSelection SupportedTextSelection => Inner.SupportedTextSelection;

        public ITextRangeProvider[] GetSelection() => ResultTextRange.Wrap(Inner.GetSelection());

        // The result has no scrolling of its own: the page scrolls it as a whole.
        public ITextRangeProvider[] GetVisibleRanges() => new[] { DocumentRange };

        public ITextRangeProvider RangeFromChild(IRawElementProviderSimple childElement) =>
            ResultTextRange.Wrap(Inner.RangeFromChild(childElement));

        // The link, card or paragraph under the point, found as the mouse finds the element it is
        // over, never the character under it. Without one, the start of the document.
        public ITextRangeProvider RangeFromPoint(Point screenLocation)
        {
            var document = Inner.DocumentRange;
            try
            {
                var range = FindRangeAt(screenLocation, document);
                if (range != null)
                {
                    return ResultTextRange.Wrap(range);
                }
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                CppPilotLog.Info("The result could not tell screen readers what is under a point: " + exception.Message);
            }

            var start = document.Clone();
            start.MoveEndpointByRange(TextPatternRangeEndpoint.End, start, TextPatternRangeEndpoint.Start);
            return ResultTextRange.Wrap(start);
        }

        private ITextRangeProvider? FindRangeAt(Point screenLocation, ITextRangeProvider document)
        {
            var box = peer.Owner;
            if (PresentationSource.FromVisual(box) == null)
            {
                return null;
            }

            var host = FindContentHost(box);
            if (host == null)
            {
                return null;
            }

            var hit = host.InputHitTest(((Visual)host).PointFromScreen(screenLocation)) as DependencyObject;
            for (var element = hit; element != null && !ReferenceEquals(element, box); element = GetParent(element))
            {
                // A card or another control placed in the document: its own range.
                if (element is UIElement && LogicalTreeHelper.GetParent(element) is BlockUIContainer)
                {
                    var card = RangeFromChild(element);
                    if (card != null && card.GetText(-1).Length > 0)
                    {
                        return card;
                    }
                }

                if (element is Hyperlink || element is Paragraph)
                {
                    return FindElementText((TextElement)element, document);
                }
            }

            return null;
        }

        private ITextRangeProvider? RangeFromChild(DependencyObject element)
        {
            var provider = peer.ProviderFor(element);
            return provider == null ? null : Inner.RangeFromChild(provider);
        }

        // A link or paragraph is found by its text, which needs no layout: each earlier
        // occurrence of the same text is skipped first.
        private static ITextRangeProvider? FindElementText(TextElement element, ITextRangeProvider document)
        {
            var text = new TextRange(element.ContentStart, element.ContentEnd).Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var before = new TextRange(element.ContentStart.DocumentStart, element.ContentStart).Text;
            var repeats = 0;
            for (var index = before.IndexOf(text, StringComparison.Ordinal);
                index >= 0;
                index = before.IndexOf(text, index + text.Length, StringComparison.Ordinal))
            {
                repeats++;
            }

            var search = document;
            ITextRangeProvider? found = null;
            for (var occurrence = 0; occurrence <= repeats; occurrence++)
            {
                found = search.FindText(text, false, false);
                if (found == null)
                {
                    return null;
                }

                search = document.Clone();
                search.MoveEndpointByRange(TextPatternRangeEndpoint.Start, found, TextPatternRangeEndpoint.End);
            }

            return found;
        }

        private static IContentHost? FindContentHost(DependencyObject root)
        {
            var pending = new Queue<DependencyObject>();
            pending.Enqueue(root);
            while (pending.Count > 0)
            {
                var current = pending.Dequeue();
                if (!ReferenceEquals(current, root) && current is IContentHost host && current is Visual)
                {
                    return host;
                }

                for (var child = 0; child < VisualTreeHelper.GetChildrenCount(current); child++)
                {
                    pending.Enqueue(VisualTreeHelper.GetChild(current, child));
                }
            }

            return null;
        }

        private static DependencyObject? GetParent(DependencyObject element) =>
            element is Visual
                ? VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
    }

    // A text range of the result. A move by line or by page would make WPF look for the text on
    // the next line or page: it moves by paragraph or over the whole document instead.
    internal sealed class ResultTextRange : ITextRangeProvider
    {
        private ResultTextRange(ITextRangeProvider inner)
        {
            Inner = inner;
        }

        internal ITextRangeProvider Inner { get; }

        internal static ITextRangeProvider Wrap(ITextRangeProvider range) =>
            range == null || range is ResultTextRange ? range! : new ResultTextRange(range);

        internal static ITextRangeProvider[] Wrap(ITextRangeProvider[] ranges)
        {
            if (ranges == null)
            {
                return ranges!;
            }

            var wrapped = new ITextRangeProvider[ranges.Length];
            for (var index = 0; index < ranges.Length; index++)
            {
                wrapped[index] = Wrap(ranges[index]);
            }

            return wrapped;
        }

        private static ITextRangeProvider Unwrap(ITextRangeProvider range) =>
            range is ResultTextRange result ? result.Inner : range;

        internal static TextUnit WithoutLayout(TextUnit unit) =>
            unit == TextUnit.Line ? TextUnit.Paragraph
                : unit == TextUnit.Page ? TextUnit.Document
                : unit;

        public ITextRangeProvider Clone() => Wrap(Inner.Clone());

        public bool Compare(ITextRangeProvider range) => Inner.Compare(Unwrap(range));

        public int CompareEndpoints(
            TextPatternRangeEndpoint endpoint,
            ITextRangeProvider targetRange,
            TextPatternRangeEndpoint targetEndpoint) =>
            Inner.CompareEndpoints(endpoint, Unwrap(targetRange), targetEndpoint);

        public void ExpandToEnclosingUnit(TextUnit unit) => Inner.ExpandToEnclosingUnit(WithoutLayout(unit));

        public ITextRangeProvider FindAttribute(int attribute, object value, bool backward) =>
            Wrap(Inner.FindAttribute(attribute, value, backward));

        public ITextRangeProvider FindText(string text, bool backward, bool ignoreCase) =>
            Wrap(Inner.FindText(text, backward, ignoreCase));

        public object GetAttributeValue(int attribute) => Inner.GetAttributeValue(attribute);

        public double[] GetBoundingRectangles() => Inner.GetBoundingRectangles();

        public IRawElementProviderSimple GetEnclosingElement() => Inner.GetEnclosingElement();

        public string GetText(int maxLength) => Inner.GetText(maxLength);

        public int Move(TextUnit unit, int count) => Inner.Move(WithoutLayout(unit), count);

        public int MoveEndpointByUnit(TextPatternRangeEndpoint endpoint, TextUnit unit, int count) =>
            Inner.MoveEndpointByUnit(endpoint, WithoutLayout(unit), count);

        public void MoveEndpointByRange(
            TextPatternRangeEndpoint endpoint,
            ITextRangeProvider targetRange,
            TextPatternRangeEndpoint targetEndpoint) =>
            Inner.MoveEndpointByRange(endpoint, Unwrap(targetRange), targetEndpoint);

        public void Select() => Inner.Select();

        public void AddToSelection() => Inner.AddToSelection();

        public void RemoveFromSelection() => Inner.RemoveFromSelection();

        public void ScrollIntoView(bool alignToTop) => Inner.ScrollIntoView(alignToTop);

        public IRawElementProviderSimple[] GetChildren() => Inner.GetChildren();
    }
}
