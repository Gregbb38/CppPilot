using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CppPilot
{
    public partial class CppPilotToolWindowControl : UserControl
    {
        private const int MaxActivityCharacters = 50_000;
        private const int MaximumRenderedChatMessages = 80;
        private const int MaximumRenderedChatCharacters = 300_000;
        private const int MaximumRenderedMessageCharacters = 60_000;
        private const int MaximumChatMessagesInMemory = 200;
        private const int MaximumChatCharactersInMemory = 2_000_000;
        private const long MaximumAttachedImageBytes = 20 * 1024 * 1024;
        private const long MaximumClipboardImagePixels = 40_000_000;
        private static readonly Regex ReviewLocationMarker = new Regex(
            @"\[\[(?<file>[^|\]]+)\|(?<line>\d+)\|(?<column>\d+)\]\]",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex ReviewFileLine = new Regex(
            @"`?(?<file>(?:[A-Za-z]:[\\/])?[^`""'<>\[\]\(\)\{\}\s:]+?\.[A-Za-z0-9_+-]{1,12}):(?<line>\d+)(?::(?<column>\d+))?(?:-(?<endLine>\d+))?`?",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private readonly List<BuildDiagnostic> diagnostics = new List<BuildDiagnostic>();
        private readonly List<ChatHistoryMessage> chatMessages =
            new List<ChatHistoryMessage>();
        private readonly List<string> pendingChatImages = new List<string>();
        private static readonly HashSet<string> SupportedImageExtensions =
            new HashSet<string>(
                new[] { ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp" },
                StringComparer.OrdinalIgnoreCase);
        private int activityCharacters;
        private bool chatMode;
        private bool chatBusy;
        private bool updatingChatHistory;
        private string? activeChatConversationId;
        private bool warningSelectionEnabled;
        private BuildDiagnostic? selectedWarning;
        private readonly DispatcherTimer operationTimer;
        private DateTime? operationStartedUtc;
        private TimeSpan operationElapsed;
        private string operationState = "Ready";
        private string operationContext = string.Empty;
        private string operationModel = "Codex default";

        public CppPilotToolWindowControl()
        {
            InitializeComponent();
            operationTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            operationTimer.Tick += (_, __) => UpdateOperationMetadata();
            RenderDocument("Ready to check the build.", string.Empty, includeLocations: false);
        }

        public Func<Task>? FixRequested { get; set; }
        public Func<Task>? FixReviewRequested { get; set; }
        public Func<Task>? FixCrashRequested { get; set; }
        public Func<string, IReadOnlyList<string>, Task<string>>? ChatPromptRequested { get; set; }
        public Func<Task>? NewChatRequested { get; set; }
        public Func<IReadOnlyList<ChatHistoryMessage>, Task>? ChatTranscriptChanged { get; set; }
        public Func<string, Task>? ChatHistorySelectionRequested { get; set; }
        public Func<string, Task>? DeleteChatHistoryRequested { get; set; }
        public Func<BuildDiagnostic, Task>? FixWarningRequested { get; set; }
        public Func<BuildDiagnostic, Task>? OpenDiagnosticRequested { get; set; }
        public Func<Task>? CancelRequested { get; set; }
        public Func<Task>? ClearLocalDataRequested { get; set; }
        public Func<Task>? TelemetrySettingsRequested { get; set; }
        public Func<Exception, Task>? UiExceptionRaised { get; set; }

        public void SetOperationActive(bool active)
        {
            if (active && operationStartedUtc == null)
            {
                operationStartedUtc = DateTime.UtcNow;
                operationElapsed = TimeSpan.Zero;
                operationState = "Running";
                operationContext = string.Empty;
                operationModel = "Codex default";
                operationTimer.Start();
            }
            else if (!active && operationStartedUtc != null)
            {
                operationElapsed = DateTime.UtcNow - operationStartedUtc.Value;
                operationStartedUtc = null;
                operationTimer.Stop();
                if (operationState == "Running")
                {
                    operationState = "Completed";
                }
            }

            CancelOperationButton.Content = "Cancel";
            CancelOperationButton.IsEnabled = active;
            CancelOperationButton.Visibility = active
                ? Visibility.Visible
                : Visibility.Collapsed;
            ClearLocalDataMenuItem.IsEnabled = !active;
            TelemetrySettingsMenuItem.IsEnabled = !active;
            UpdateOperationMetadata();
        }

        public void ShowCancelled()
        {
            operationState = "Cancelled";
            ShowState(
                "Operation cancelled",
                "CppPilot stopped the active operation.",
                isBusy: false,
                canFix: false);
        }

        public void ShowBuilding()
        {
            operationContext = "Solution";
            ClearDiagnostics();
            ShowState("Building the solution...", string.Empty, isBusy: true, canFix: false);
        }

        public void ShowBuildingProject(string projectName)
        {
            operationContext = "Project: " + projectName;
            ClearDiagnostics();
            ShowState(
                "Building " + projectName + "...",
                "CppPilot is building only the selected project.",
                isBusy: true,
                canFix: false);
        }

        public void ShowReadingLastBuild()
        {
            operationContext = "Last Build output";
            ClearDiagnostics();
            ShowState(
                "Reading the last Build output...",
                "CppPilot will not start a new build.",
                isBusy: true,
                canFix: false);
        }

        public void ShowWaitingForBuild()
        {
            operationContext = "Active build";
            ClearDiagnostics();
            ShowState(
                "Waiting for the active build to finish...",
                "CppPilot will analyze the Build output as soon as Visual Studio reports completion.",
                isBusy: true,
                canFix: false);
        }

        public void ShowAnalyzing()
        {
            ShowState(
                "Analyzing build errors with Codex...",
                "The build failed. CppPilot is identifying the root errors.",
                isBusy: true,
                canFix: false);
        }

        public void ShowExplanation(string explanation)
        {
            ShowState("Build errors found", explanation, isBusy: false, canFix: true);
        }

        public void ShowAnalyzingWarnings()
        {
            ShowState(
                "Analyzing build warnings with Codex...",
                "CppPilot is grouping warnings by root cause and risk.",
                isBusy: true,
                canFix: false);
        }

        public void ShowAnalyzingCrash()
        {
            operationContext = "Debugger";
            ClearDiagnostics();
            ShowState(
                "Analyzing debugger break with Codex...",
                "CppPilot captured the current call stack and a bounded set of local variables.",
                isBusy: true,
                canFix: false);
        }

        public void ShowCrashAnalysis(string analysis)
        {
            ShowState(
                "Crash analysis",
                analysis,
                isBusy: false,
                canFix: false);
            FixCrashButton.Visibility = Visibility.Visible;
            FixCrashButton.IsEnabled = true;
        }

        public void ShowFixingCrash()
        {
            ShowState(
                "Fixing the crash with Codex...",
                "Codex can modify source files inside the current solution workspace.",
                isBusy: true,
                canFix: false);
        }

        public void ShowCrashFixApplied(string details)
        {
            ShowState(
                "Crash fix applied",
                details + Environment.NewLine + Environment.NewLine
                    + "Rebuild and restart the affected target to verify the fix.",
                isBusy: false,
                canFix: false);
        }

        public void ShowWarningExplanation(string explanation)
        {
            ShowState("Build warnings found", explanation, isBusy: false, canFix: false);
            warningSelectionEnabled = true;
            var warningChoices = diagnostics
                .GroupBy(GetDiagnosticKey, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
            WarningSelectionCombo.ItemsSource = warningChoices;
            WarningSelectionPanel.Visibility = warningChoices.Count > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            WarningSelectionCombo.SelectedIndex = warningChoices.Count > 0 ? 0 : -1;
            OpenSelectedWarningButton.IsEnabled = warningChoices.Count > 0;
            FixSelectedWarningButton.Visibility = Visibility.Visible;
            SelectWarning(warningChoices.FirstOrDefault());
        }

        public void ShowFixing()
        {
            ShowState(
                "Fixing build errors with Codex...",
                "Codex can modify files inside the current solution workspace.",
                isBusy: true,
                canFix: false);
        }

        public void ShowFixingWarning(BuildDiagnostic warning)
        {
            ShowState(
                "Fixing " + warning.Code + " with Codex...",
                warning.Location + Environment.NewLine + warning.Message,
                isBusy: true,
                canFix: false);
        }

        public void ShowRebuilding(string fixSummary)
        {
            ShowState(
                "Building to verify the fix...",
                fixSummary,
                isBusy: true,
                canFix: false);
        }

        public void ShowSuccess(string details)
        {
            ClearDiagnostics();
            ShowState(
                "Build succeeded",
                details + Environment.NewLine + Environment.NewLine
                    + "No MSVC build errors remain.",
                isBusy: false,
                canFix: false);
        }

        public void ShowFixApplied(string details)
        {
            ClearDiagnostics();
            ShowState(
                "Fix applied",
                details + Environment.NewLine + Environment.NewLine
                    + "Rebuild the same project or library manually, then run "
                    + "CppPilot: Check Last Build Errors again.",
                isBusy: false,
                canFix: false);
        }

        public void ShowWarningFixApplied(string details)
        {
            ClearDiagnostics();
            ShowState(
                "Warning fix applied",
                details + Environment.NewLine + Environment.NewLine
                    + "Rebuild the same target, then run CppPilot: Check Last Build Warnings again.",
                isBusy: false,
                canFix: false);
        }

        public void ShowRemainingErrors(
            string details,
            IReadOnlyList<BuildDiagnostic> remainingDiagnostics)
        {
            ShowDiagnostics(remainingDiagnostics);
            ShowState(
                "The build still has errors",
                details + Environment.NewLine + Environment.NewLine
                    + "CppPilot found MSVC errors in the rebuild. You can try another fix.",
                isBusy: false,
                canFix: true);
        }

        public void ShowNoErrors()
        {
            ClearDiagnostics();
            ShowState(
                "Build succeeded",
                "CppPilot found no MSVC errors or supported warnings in the Build output.",
                isBusy: false,
                canFix: false);
        }

        public void ShowNoWarnings()
        {
            ClearDiagnostics();
            ShowState(
                "No build warnings found",
                "CppPilot found no supported MSVC warnings in the last Build output.",
                isBusy: false,
                canFix: false);
        }

        public void ShowError(string message, bool canFix)
        {
            operationState = "Failed";
            ShowState(
                "CppPilot could not complete the operation",
                message,
                isBusy: false,
                canFix: canFix);
        }

        public void ShowReviewing(string status)
        {
            var contextSeparator = status.IndexOf('|');
            if (contextSeparator >= 0 && contextSeparator + 1 < status.Length)
            {
                operationContext = status.Substring(contextSeparator + 1)
                    .Trim()
                    .TrimEnd('.')
                    .Replace(" | ", " · ");
            }

            ClearDiagnostics();
            ShowState(status, "Codex is reviewing the Git diff.", isBusy: true, canFix: false);
        }

        public void ShowChat(
            ChatConversation activeConversation,
            IReadOnlyList<ChatConversation> conversations)
        {
            operationContext = "Workspace: " + activeConversation.WorkingDirectory;
            OperationTitleText.Text = "Codex chat";
            OperationStatusPanel.Visibility = Visibility.Visible;
            UpdateOperationMetadata();
            ClearDiagnostics();
            chatMode = true;
            chatBusy = false;
            activeChatConversationId = activeConversation.Id;
            chatMessages.Clear();
            chatMessages.AddRange(activeConversation.Messages.Select(CloneChatMessage));
            TrimChatMessagesInMemory();
            pendingChatImages.Clear();
            ChatInput.Clear();
            UpdateChatHistoryList(activeConversation.Id, conversations);

            ActivityIndicator.Visibility = Visibility.Collapsed;
            FixBuildErrorsButton.Visibility = Visibility.Collapsed;
            FixReviewFindingsButton.Visibility = Visibility.Collapsed;
            FixCrashButton.Visibility = Visibility.Collapsed;
            FixSelectedWarningButton.Visibility = Visibility.Collapsed;
            ChatHistoryPanel.Visibility = Visibility.Visible;
            ChatComposerPanel.Visibility = Visibility.Visible;
            ChatInput.IsEnabled = true;
            NewChatButton.IsEnabled = true;
            ChatHistoryCombo.IsEnabled = true;
            AttachImagesButton.IsEnabled = true;
            UpdatePendingImages();
            UpdateSendChatButton();
            RenderChatTranscript();
            ChatInput.Focus();
        }

        public void UpdateChatHistoryList(
            string activeConversationId,
            IReadOnlyList<ChatConversation> conversations)
        {
            this.activeChatConversationId = activeConversationId;
            updatingChatHistory = true;
            ChatHistoryCombo.ItemsSource = conversations;
            ChatHistoryCombo.SelectedItem = conversations.FirstOrDefault(
                conversation => conversation.Id == activeConversationId);
            updatingChatHistory = false;
            DeleteChatButton.IsEnabled = !chatBusy && conversations.Count > 0;
        }

        public void ShowReviewResult(string title, string review, bool canFix)
        {
            ClearDiagnostics();
            ShowState(title, review, isBusy: false, canFix: false);
            FixReviewFindingsButton.Visibility = canFix
                ? Visibility.Visible
                : Visibility.Collapsed;
            FixReviewFindingsButton.IsEnabled = canFix;
        }

        public void ShowFixingReview()
        {
            ShowState(
                "Fixing review findings with Codex...",
                "Codex can modify files inside the current solution workspace.",
                isBusy: true,
                canFix: false);
        }

        public void ShowReviewFixApplied(string details)
        {
            ClearDiagnostics();
            ShowState(
                "Review fixes applied",
                details + Environment.NewLine + Environment.NewLine
                    + "Run the same CppPilot review again to verify the changes.",
                isBusy: false,
                canFix: false);
        }

        public void ShowDiagnostics(IReadOnlyList<BuildDiagnostic> buildDiagnostics)
        {
            diagnostics.Clear();
            diagnostics.AddRange(buildDiagnostics);
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD001:Avoid legacy thread switching APIs",
            Justification = "Dispatcher.BeginInvoke safely queues this synchronous WPF-only rendering callback.")]
        public void AppendActivity(string line)
        {
            try
            {
                if (!Dispatcher.CheckAccess())
                {
                    _ = Dispatcher.BeginInvoke(
                        new Action(() => AppendActivity(line)),
                        DispatcherPriority.Background);
                    return;
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    return;
                }

                const string modelPrefix = "Codex model: ";
                if (line.StartsWith(modelPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    operationModel = line.Substring(modelPrefix.Length).Trim().TrimEnd('.');
                    UpdateOperationMetadata();
                }

                var paragraph = new Paragraph(new Run(line))
                {
                    Margin = new Thickness(0, 2, 0, 2)
                };
                ResultDocument.Document.Blocks.Add(paragraph);
                activityCharacters += line.Length;
                TrimActivity();
                ResultDocument.ScrollToEnd();
            }
            catch (Exception exception)
            {
                CppPilotLog.Error(
                    "CppPilot could not render an activity update.",
                    exception);
            }
        }

        private void ShowState(string status, string result, bool isBusy, bool canFix)
        {
            OperationStatusPanel.Visibility = Visibility.Visible;
            OperationTitleText.Text = status.TrimEnd('.', ' ');
            if (isBusy)
            {
                operationState = "Running";
            }
            else if (operationState != "Failed"
                && operationState != "Cancelled")
            {
                operationState = "Completed";
            }

            UpdateOperationMetadata();
            chatMode = false;
            chatBusy = false;
            ChatHistoryPanel.Visibility = Visibility.Collapsed;
            ChatComposerPanel.Visibility = Visibility.Collapsed;
            DisableWarningSelection();
            RenderDocument(status, result, includeLocations: !isBusy);
            ActivityIndicator.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
            FixReviewFindingsButton.Visibility = Visibility.Collapsed;
            FixReviewFindingsButton.IsEnabled = false;
            FixCrashButton.Visibility = Visibility.Collapsed;
            FixCrashButton.IsEnabled = false;
            FixBuildErrorsButton.Visibility = canFix ? Visibility.Visible : Visibility.Collapsed;
            FixBuildErrorsButton.IsEnabled = canFix;
            CopyButton.Visibility = string.IsNullOrWhiteSpace(result)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void UpdateOperationMetadata()
        {
            var elapsed = operationStartedUtc.HasValue
                ? DateTime.UtcNow - operationStartedUtc.Value
                : operationElapsed;
            var parts = new List<string>
            {
                operationState,
                "Duration: " + (elapsed.TotalHours >= 1
                    ? elapsed.ToString(@"h\:mm\:ss")
                    : elapsed.ToString(@"m\:ss"))
            };
            if (!string.IsNullOrWhiteSpace(operationContext))
            {
                parts.Add(operationContext);
            }

            parts.Add("Model: " + operationModel);
            OperationMetadataText.Text = string.Join("  ·  ", parts);
        }

        private void RenderChatTranscript()
        {
            var document = new FlowDocument
            {
                PagePadding = new Thickness(0),
                FontFamily = this.FontFamily,
                FontSize = this.FontSize
            };
            document.Blocks.Add(new Paragraph(new Bold(new Run("Codex Chat")))
            {
                FontSize = 15,
                Margin = new Thickness(0, 0, 0, 10)
            });

            if (chatMessages.Count == 0)
            {
                document.Blocks.Add(new Paragraph(new Run(
                    "Ask Codex to explore the repository, explain code, or implement a feature. "
                    + "Press Enter to send, or Shift+Enter for a new line. "
                    + "You can also drop images onto the composer."))
                {
                    Margin = new Thickness(0, 2, 0, 4)
                });
            }

            var renderedMessages = GetRenderedChatMessages(out var omittedMessages);
            if (omittedMessages > 0)
            {
                document.Blocks.Add(new Paragraph(new Italic(new Run(
                    omittedMessages
                        + " earlier message(s) are hidden to keep Visual Studio responsive.")))
                {
                    Margin = new Thickness(0, 2, 0, 8)
                });
            }

            foreach (var message in renderedMessages)
            {
                AppendChatMessage(document, message);
            }

            ResultDocument.Document = document;
            ScrollChatToEnd();
            CopyButton.Visibility = chatMessages.Count == 0
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD001:Avoid legacy thread switching APIs",
            Justification = "Dispatcher.BeginInvoke queues scrolling after WPF layout without blocking the Visual Studio UI thread.")]
        private void ScrollChatToEnd()
        {
            ResultDocument.ScrollToEnd();
            try
            {
                _ = Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        try
                        {
                            ResultDocument.ScrollToEnd();
                        }
                        catch (InvalidOperationException)
                        {
                            // The tool window may close while the scroll is queued.
                        }
                    }),
                    DispatcherPriority.ContextIdle);
            }
            catch (InvalidOperationException)
            {
                // Visual Studio is shutting down.
            }
        }

        private void AppendChatMessage(
            FlowDocument document,
            ChatHistoryMessage message)
        {
            var isUser = string.Equals(
                message.Author,
                "You",
                StringComparison.OrdinalIgnoreCase);
            var accent = isUser
                ? Color.FromRgb(55, 148, 255)
                : Color.FromRgb(142, 142, 147);
            var paragraph = new Paragraph
            {
                Margin = new Thickness(isUser ? 42 : 0, 7, isUser ? 0 : 42, 7),
                Padding = new Thickness(10, 8, 10, 9),
                Background = new SolidColorBrush(Color.FromArgb(
                    isUser ? (byte)34 : (byte)24,
                    accent.R,
                    accent.G,
                    accent.B)),
                BorderBrush = new SolidColorBrush(accent),
                BorderThickness = new Thickness(3, 0, 0, 0)
            };
            paragraph.Inlines.Add(new Bold(new Run(isUser ? "You" : "Codex"))
            {
                Foreground = new SolidColorBrush(accent)
            });
            paragraph.Inlines.Add(new LineBreak());

            var displayedText = message.Text ?? string.Empty;
            var messageWasTruncated = displayedText.Length > MaximumRenderedMessageCharacters;
            if (messageWasTruncated)
            {
                displayedText = displayedText.Substring(
                    displayedText.Length - MaximumRenderedMessageCharacters);
            }

            var lines = displayedText
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n');
            var inCodeBlock = false;
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index];
                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    inCodeBlock = !inCodeBlock;
                    continue;
                }

                if (index > 0)
                {
                    paragraph.Inlines.Add(new LineBreak());
                }

                if (inCodeBlock)
                {
                    paragraph.Inlines.Add(new Run(line)
                    {
                        FontFamily = new FontFamily("Consolas")
                    });
                }
                else
                {
                    var content = line.TrimStart();
                    if (content.StartsWith("- ", StringComparison.Ordinal)
                        || content.StartsWith("* ", StringComparison.Ordinal))
                    {
                        content = "• " + content.Substring(2);
                    }

                    AppendInlineMarkdown(paragraph, content);
                }
            }

            if (message.ImagePaths.Count > 0)
            {
                paragraph.Inlines.Add(new LineBreak());
                paragraph.Inlines.Add(new Italic(new Run(
                    "Attached: "
                    + string.Join(
                        ", ",
                        message.ImagePaths.Select(Path.GetFileName)))));
            }

            if (messageWasTruncated)
            {
                paragraph.Inlines.Add(new LineBreak());
                paragraph.Inlines.Add(new Italic(new Run(
                    "Earlier content in this message is hidden to keep Visual Studio responsive.")));
            }

            document.Blocks.Add(paragraph);
        }

        private IReadOnlyList<ChatHistoryMessage> GetRenderedChatMessages(
            out int omittedMessages)
        {
            var selected = new List<ChatHistoryMessage>();
            var characters = 0;
            for (var index = chatMessages.Count - 1; index >= 0; index--)
            {
                var message = chatMessages[index];
                var messageCharacters = Math.Min(
                    message.Text?.Length ?? 0,
                    MaximumRenderedMessageCharacters);
                if (selected.Count >= MaximumRenderedChatMessages
                    || (selected.Count > 0
                        && characters + messageCharacters > MaximumRenderedChatCharacters))
                {
                    break;
                }

                selected.Add(message);
                characters += messageCharacters;
            }

            selected.Reverse();
            omittedMessages = chatMessages.Count - selected.Count;
            return selected;
        }

        private void TrimChatMessagesInMemory()
        {
            var characters = chatMessages.Sum(message => message.Text?.Length ?? 0);
            while (chatMessages.Count > MaximumChatMessagesInMemory
                || (chatMessages.Count > 1
                    && characters > MaximumChatCharactersInMemory))
            {
                characters -= chatMessages[0].Text?.Length ?? 0;
                chatMessages.RemoveAt(0);
            }
        }

        private void RenderDocument(string status, string markdown, bool includeLocations)
        {
            activityCharacters = status.Length + markdown.Length;
            var document = new FlowDocument
            {
                PagePadding = new Thickness(0),
                FontFamily = this.FontFamily,
                FontSize = this.FontSize
            };

            if (!string.IsNullOrWhiteSpace(status))
            {
                document.Blocks.Add(new Paragraph(new Bold(new Run(status)))
                {
                    FontSize = 15,
                    Margin = new Thickness(0, 0, 0, 10)
                });
            }

            var linkedDiagnostics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AppendMarkdown(document, markdown, includeLocations, linkedDiagnostics);
            if (includeLocations)
            {
                AppendUnmatchedLocations(document, linkedDiagnostics);
            }

            ResultDocument.Document = document;
            ResultDocument.ScrollToHome();
        }

        private void AppendMarkdown(
            FlowDocument document,
            string markdown,
            bool includeLocations,
            HashSet<string> linkedDiagnostics)
        {
            var inCodeBlock = false;
            var lines = (markdown ?? string.Empty)
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n');

            foreach (var originalLine in lines)
            {
                if (originalLine.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    inCodeBlock = !inCodeBlock;
                    continue;
                }

                if (inCodeBlock)
                {
                    document.Blocks.Add(new Paragraph(new Run(originalLine))
                    {
                        FontFamily = new FontFamily("Consolas"),
                        Background = new SolidColorBrush(Color.FromArgb(32, 128, 128, 128)),
                        Margin = new Thickness(12, 0, 0, 0),
                        Padding = new Thickness(4, 1, 4, 1)
                    });
                    continue;
                }

                var line = originalLine.TrimEnd();
                if (line.Length == 0)
                {
                    document.Blocks.Add(new Paragraph
                    {
                        Margin = new Thickness(0, 3, 0, 3)
                    });
                    continue;
                }

                var paragraph = CreateParagraph(line, out var content);
                AppendInlineMarkdown(paragraph, content);
                if (includeLocations)
                {
                    AppendMatchingLocations(paragraph, line, linkedDiagnostics);
                }

                document.Blocks.Add(paragraph);
            }
        }

        private static Paragraph CreateParagraph(string line, out string content)
        {
            var trimmed = line.TrimStart();
            var paragraph = new Paragraph
            {
                Margin = new Thickness(0, 2, 0, 4)
            };

            if (trimmed.StartsWith("#", StringComparison.Ordinal))
            {
                content = trimmed.TrimStart('#', ' ');
                paragraph.FontWeight = FontWeights.SemiBold;
                paragraph.FontSize = 14;
                paragraph.Margin = new Thickness(0, 8, 0, 4);
                return paragraph;
            }

            if (trimmed.StartsWith("- ", StringComparison.Ordinal)
                || trimmed.StartsWith("* ", StringComparison.Ordinal))
            {
                paragraph.Inlines.Add(new Run("• "));
                paragraph.Margin = new Thickness(14, 1, 0, 3);
                content = trimmed.Substring(2);
                return paragraph;
            }

            content = trimmed;
            return paragraph;
        }

        private void AppendInlineMarkdown(Paragraph paragraph, string content)
        {
            var position = 0;
            while (position < content.Length)
            {
                var boldStart = content.IndexOf("**", position, StringComparison.Ordinal);
                var codeStart = content.IndexOf('`', position);
                var locationMatch = ReviewLocationMarker.Match(content, position);
                var locationStart = locationMatch.Success ? locationMatch.Index : -1;
                var fileLineMatch = ReviewFileLine.Match(content, position);
                var fileLineStart = fileLineMatch.Success ? fileLineMatch.Index : -1;
                var markerStart = MinPositive(
                    MinPositive(boldStart, codeStart),
                    MinPositive(locationStart, fileLineStart));
                if (markerStart < 0)
                {
                    paragraph.Inlines.Add(new Run(content.Substring(position)));
                    return;
                }

                if (markerStart > position)
                {
                    paragraph.Inlines.Add(new Run(content.Substring(position, markerStart - position)));
                }

                if (markerStart == locationStart)
                {
                    _ = int.TryParse(locationMatch.Groups["line"].Value, out var line);
                    _ = int.TryParse(locationMatch.Groups["column"].Value, out var column);
                    AddDiagnosticLink(
                        paragraph,
                        new BuildDiagnostic(
                            locationMatch.Groups["file"].Value.Trim(),
                            line,
                            column,
                            string.Empty,
                            string.Empty,
                            locationMatch.Value));
                    position = locationMatch.Index + locationMatch.Length;
                }
                else if (markerStart == fileLineStart)
                {
                    _ = int.TryParse(fileLineMatch.Groups["line"].Value, out var line);
                    _ = int.TryParse(fileLineMatch.Groups["column"].Value, out var column);
                    if (column <= 0)
                    {
                        column = 1;
                    }

                    AddDiagnosticLink(
                        paragraph,
                        new BuildDiagnostic(
                            fileLineMatch.Groups["file"].Value,
                            line,
                            column,
                            string.Empty,
                            string.Empty,
                            fileLineMatch.Value),
                        fileLineMatch.Value.Trim('`'));
                    position = fileLineMatch.Index + fileLineMatch.Length;
                }
                else if (markerStart == boldStart)
                {
                    var boldEnd = content.IndexOf("**", boldStart + 2, StringComparison.Ordinal);
                    if (boldEnd < 0)
                    {
                        paragraph.Inlines.Add(new Run(content.Substring(markerStart)));
                        return;
                    }

                    paragraph.Inlines.Add(new Bold(new Run(
                        content.Substring(boldStart + 2, boldEnd - boldStart - 2))));
                    position = boldEnd + 2;
                }
                else
                {
                    var codeEnd = content.IndexOf('`', codeStart + 1);
                    if (codeEnd < 0)
                    {
                        paragraph.Inlines.Add(new Run(content.Substring(markerStart)));
                        return;
                    }

                    paragraph.Inlines.Add(new Run(
                        content.Substring(codeStart + 1, codeEnd - codeStart - 1))
                    {
                        FontFamily = new FontFamily("Consolas"),
                        Background = new SolidColorBrush(Color.FromArgb(32, 128, 128, 128))
                    });
                    position = codeEnd + 1;
                }
            }
        }

        private void AppendMatchingLocations(
            Paragraph paragraph,
            string summaryLine,
            ISet<string> linkedDiagnostics)
        {
            var matches = diagnostics
                .Where(diagnostic => summaryLine.IndexOf(
                    diagnostic.Code,
                    StringComparison.OrdinalIgnoreCase) >= 0)
                .GroupBy(GetDiagnosticKey, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
            if (matches.Count == 0)
            {
                return;
            }

            paragraph.Inlines.Add(new Run("  "));
            foreach (var diagnostic in matches)
            {
                AddDiagnosticLink(paragraph, diagnostic);
                linkedDiagnostics.Add(GetDiagnosticKey(diagnostic));
                paragraph.Inlines.Add(new Run(" "));
            }
        }

        private void AppendUnmatchedLocations(
            FlowDocument document,
            ISet<string> linkedDiagnostics)
        {
            var unmatched = diagnostics
                .GroupBy(GetDiagnosticKey, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .Where(diagnostic => !linkedDiagnostics.Contains(GetDiagnosticKey(diagnostic)))
                .ToList();
            if (unmatched.Count == 0)
            {
                return;
            }

            foreach (var diagnostic in unmatched)
            {
                var paragraph = new Paragraph
                {
                    Margin = new Thickness(14, 1, 0, 3)
                };
                paragraph.Inlines.Add(new Run("• " + diagnostic.Code + " — "));
                AddDiagnosticLink(paragraph, diagnostic);
                document.Blocks.Add(paragraph);
            }
        }

        private void AddDiagnosticLink(
            Paragraph paragraph,
            BuildDiagnostic diagnostic,
            string? displayText = null)
        {
            var hyperlink = new Hyperlink(new Run(displayText ?? diagnostic.Location))
            {
                Tag = diagnostic,
                ToolTip = diagnostic.FilePath
            };
            hyperlink.Click += DiagnosticLink_Click;
            paragraph.Inlines.Add(hyperlink);
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF hyperlink event handlers must return void; the awaited operation handles its errors.")]
        private async void DiagnosticLink_Click(object sender, RoutedEventArgs e)
        {
            var diagnostic = (sender as Hyperlink)?.Tag as BuildDiagnostic;
            var handler = OpenDiagnosticRequested;
            if (diagnostic == null)
            {
                return;
            }

            if (warningSelectionEnabled)
            {
                var matchingWarning = diagnostics.FirstOrDefault(candidate =>
                    string.Equals(
                        GetDiagnosticKey(candidate),
                        GetDiagnosticKey(diagnostic),
                        StringComparison.OrdinalIgnoreCase));
                SelectWarning(matchingWarning ?? diagnostic);
                if (matchingWarning != null)
                {
                    WarningSelectionCombo.SelectedItem = matchingWarning;
                }
            }

            if (handler != null)
            {
                await RunUiActionAsync(
                    "Open diagnostic",
                    () => handler(diagnostic));
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void FixSelectedWarningButton_Click(object sender, RoutedEventArgs e)
        {
            var warning = selectedWarning;
            var handler = FixWarningRequested;
            if (warning == null || handler == null)
            {
                return;
            }

            await RunUiActionAsync(
                "Fix selected warning",
                async () =>
                {
                    FixSelectedWarningButton.IsEnabled = false;
                    try
                    {
                        await handler(warning);
                    }
                    finally
                    {
                        if (warningSelectionEnabled && selectedWarning != null)
                        {
                            FixSelectedWarningButton.IsEnabled = true;
                        }
                    }
                });
        }

        private void WarningSelectionCombo_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            if (!warningSelectionEnabled)
            {
                return;
            }

            SelectWarning(WarningSelectionCombo.SelectedItem as BuildDiagnostic);
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF click event handlers must return void; the awaited operation handles its errors.")]
        private async void OpenSelectedWarningButton_Click(object sender, RoutedEventArgs e)
        {
            var warning = selectedWarning;
            var handler = OpenDiagnosticRequested;
            if (warning == null || handler == null)
            {
                return;
            }

            await RunUiActionAsync(
                "Open selected warning",
                () => handler(warning));
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void FixBuildErrorsButton_Click(object sender, RoutedEventArgs e)
        {
            await RunUiActionAsync("Fix build errors", InvokeFixAsync);
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void FixReviewFindingsButton_Click(object sender, RoutedEventArgs e)
        {
            var handler = FixReviewRequested;
            if (handler == null)
            {
                return;
            }

            await RunUiActionAsync(
                "Fix review findings",
                async () =>
                {
                    FixReviewFindingsButton.IsEnabled = false;
                    try
                    {
                        await handler();
                    }
                    finally
                    {
                        if (FixReviewFindingsButton.Visibility == Visibility.Visible)
                        {
                            FixReviewFindingsButton.IsEnabled = true;
                        }
                    }
                });
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void FixCrashButton_Click(object sender, RoutedEventArgs e)
        {
            var handler = FixCrashRequested;
            if (handler == null)
            {
                return;
            }

            await RunUiActionAsync(
                "Fix crash",
                async () =>
                {
                    FixCrashButton.IsEnabled = false;
                    try
                    {
                        await handler();
                    }
                    finally
                    {
                        if (FixCrashButton.Visibility == Visibility.Visible)
                        {
                            FixCrashButton.IsEnabled = true;
                        }
                    }
                });
        }

        private async Task InvokeFixAsync()
        {
            var handler = FixRequested;
            if (handler == null)
            {
                return;
            }

            FixBuildErrorsButton.IsEnabled = false;
            try
            {
                await handler();
            }
            finally
            {
                if (FixBuildErrorsButton.Visibility == Visibility.Visible)
                {
                    FixBuildErrorsButton.IsEnabled = true;
                }
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void CancelOperationButton_Click(object sender, RoutedEventArgs e)
        {
            var handler = CancelRequested;
            if (handler == null || !CancelOperationButton.IsEnabled)
            {
                return;
            }

            CancelOperationButton.IsEnabled = false;
            CancelOperationButton.Content = "Cancelling...";
            await RunUiActionAsync("Cancel operation", handler);
        }

        private void ChatInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateSendChatButton();
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF key event handlers must return void; the awaited operation handles its errors.")]
        private async void ChatInput_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.V
                && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control
                && TryPasteChatImages())
            {
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Enter
                && (Keyboard.Modifiers & ModifierKeys.Shift) != ModifierKeys.Shift)
            {
                e.Handled = true;
                await RunUiActionAsync("Send chat message", SendChatPromptAsync);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void SendChatButton_Click(object sender, RoutedEventArgs e)
        {
            await RunUiActionAsync("Send chat message", SendChatPromptAsync);
        }

        private async Task SendChatPromptAsync()
        {
            var handler = ChatPromptRequested;
            var prompt = ChatInput.Text.Trim();
            if (handler == null
                || (prompt.Length == 0 && pendingChatImages.Count == 0)
                || chatBusy)
            {
                return;
            }

            var images = pendingChatImages.ToArray();
            if (prompt.Length == 0)
            {
                prompt = "Please inspect the attached image or images.";
            }

            chatMessages.Add(new ChatHistoryMessage
            {
                Author = "You",
                Text = prompt,
                ImagePaths = images.ToList()
            });
            TrimChatMessagesInMemory();
            ChatInput.Clear();
            pendingChatImages.Clear();
            UpdatePendingImages();
            SetChatBusy(true);
            RenderChatTranscript();
            var transcriptChanged = ChatTranscriptChanged;
            if (transcriptChanged != null)
            {
                await transcriptChanged(chatMessages.Select(CloneChatMessage).ToArray());
            }

            ActivityIndicator.Visibility = Visibility.Visible;
            try
            {
                var response = await handler(prompt, images);
                chatMessages.Add(new ChatHistoryMessage
                {
                    Author = "Codex",
                    Text = response
                });
                TrimChatMessagesInMemory();
                if (transcriptChanged != null)
                {
                    await transcriptChanged(chatMessages.Select(CloneChatMessage).ToArray());
                }
            }
            finally
            {
                ActivityIndicator.Visibility = Visibility.Collapsed;
                SetChatBusy(false);
                RenderChatTranscript();
                ChatInput.Focus();
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void NewChatButton_Click(object sender, RoutedEventArgs e)
        {
            if (chatBusy)
            {
                return;
            }

            var handler = NewChatRequested;
            if (handler != null)
            {
                await RunUiActionAsync("Create conversation", handler);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF selection event handlers must return void; the awaited operation handles its errors.")]
        private async void ChatHistoryCombo_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            if (updatingChatHistory
                || chatBusy
                || !(ChatHistoryCombo.SelectedItem is ChatConversation conversation)
                || conversation.Id == activeChatConversationId)
            {
                return;
            }

            var handler = ChatHistorySelectionRequested;
            if (handler != null)
            {
                await RunUiActionAsync(
                    "Select conversation",
                    () => handler(conversation.Id));
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void DeleteChatButton_Click(object sender, RoutedEventArgs e)
        {
            var handler = DeleteChatHistoryRequested;
            var conversationId = activeChatConversationId;
            if (handler == null || conversationId == null || chatBusy)
            {
                return;
            }

            await RunUiActionAsync(
                "Delete conversation",
                () => handler(conversationId));
        }

        private async Task RunUiActionAsync(string action, Func<Task> callback)
        {
            try
            {
                await callback();
            }
            catch (OperationCanceledException)
            {
                CppPilotLog.Info(action + " was cancelled.");
            }
            catch (Exception exception)
            {
                CppPilotLog.Error(action + " failed.", exception);
                var errorHandler = UiExceptionRaised;
                if (errorHandler == null)
                {
                    AppendActivity(action + " failed: " + exception.Message);
                    return;
                }

                try
                {
                    await errorHandler(exception);
                }
                catch (Exception handlerException)
                {
                    CppPilotLog.Error(
                        "The CppPilot UI error handler failed.",
                        handlerException);
                }
            }
        }

        private void SetChatBusy(bool busy)
        {
            chatBusy = busy;
            ChatInput.IsEnabled = !busy;
            NewChatButton.IsEnabled = !busy;
            ChatHistoryCombo.IsEnabled = !busy;
            DeleteChatButton.IsEnabled = !busy && ChatHistoryCombo.Items.Count > 0;
            AttachImagesButton.IsEnabled = !busy;
            ClearImagesButton.IsEnabled = !busy;
            UpdateSendChatButton();
        }

        private void UpdateSendChatButton()
        {
            SendChatButton.IsEnabled = chatMode
                && !chatBusy
                && (ChatInput.Text.Trim().Length > 0 || pendingChatImages.Count > 0);
        }

        private void AttachImagesButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Attach images to Codex Chat",
                Filter = "Image files|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp|All files|*.*",
                Multiselect = true,
                CheckFileExists = true
            };
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            AddPendingImages(dialog.FileNames);
        }

        private bool TryPasteChatImages()
        {
            try
            {
                var clipboardData = Clipboard.GetDataObject();
                if (clipboardData != null)
                {
                    var copiedFiles = GetDroppedImagePaths(clipboardData).ToArray();
                    if (copiedFiles.Length > 0)
                    {
                        AddPendingImages(copiedFiles);
                        return true;
                    }
                }

                if (!Clipboard.ContainsImage())
                {
                    return false;
                }

                var image = Clipboard.GetImage();
                if (image == null)
                {
                    return false;
                }

                var pixelCount = checked((long)image.PixelWidth * image.PixelHeight);
                if (image.PixelWidth <= 0
                    || image.PixelHeight <= 0
                    || pixelCount > MaximumClipboardImagePixels)
                {
                    throw new InvalidOperationException(
                        "The clipboard image is too large for CppPilot.");
                }

                var imageDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CppPilot",
                    "chat-images");
                Directory.CreateDirectory(imageDirectory);
                var imagePath = Path.Combine(
                    imageDirectory,
                    "clipboard-"
                        + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")
                        + "-"
                        + Guid.NewGuid().ToString("N")
                        + ".png");
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var stream = File.Create(imagePath))
                {
                    encoder.Save(stream);
                }

                AddPendingImages(new[] { imagePath });
                return true;
            }
            catch (Exception exception) when (
                exception is IOException
                || exception is UnauthorizedAccessException
                || exception is System.Runtime.InteropServices.COMException
                || exception is InvalidOperationException
                || exception is OverflowException
                || exception is NotSupportedException
                || exception is OutOfMemoryException)
            {
                PendingImagesText.Text = "CppPilot could not paste the clipboard image.";
                return true;
            }
        }

        private void ChatComposerPanel_PreviewDragOver(object sender, DragEventArgs e)
        {
            e.Effects = GetDroppedImagePaths(e.Data).Any()
                ? DragDropEffects.Copy
                : DragDropEffects.None;
            e.Handled = true;
        }

        private void ChatComposerPanel_Drop(object sender, DragEventArgs e)
        {
            AddPendingImages(GetDroppedImagePaths(e.Data));
            e.Handled = true;
        }

        private void AddPendingImages(IEnumerable<string> imagePaths)
        {
            var rejectedLargeImage = false;
            foreach (var fileName in imagePaths)
            {
                try
                {
                    if (!File.Exists(fileName)
                        || !SupportedImageExtensions.Contains(Path.GetExtension(fileName)))
                    {
                        continue;
                    }

                    if (new FileInfo(fileName).Length > MaximumAttachedImageBytes)
                    {
                        rejectedLargeImage = true;
                        continue;
                    }

                    if (!pendingChatImages.Contains(
                            fileName,
                            StringComparer.OrdinalIgnoreCase))
                    {
                        pendingChatImages.Add(fileName);
                    }
                }
                catch (Exception exception) when (
                    exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is NotSupportedException)
                {
                    // Ignore a file that changes while it is being attached.
                }
            }

            UpdatePendingImages();
            if (rejectedLargeImage)
            {
                PendingImagesText.Text = "Images must be 20 MB or smaller.";
            }
            UpdateSendChatButton();
        }

        private static IEnumerable<string> GetDroppedImagePaths(IDataObject data)
        {
            return data.GetDataPresent(DataFormats.FileDrop)
                && data.GetData(DataFormats.FileDrop) is string[] paths
                ? paths.Where(path =>
                    SupportedImageExtensions.Contains(Path.GetExtension(path)))
                : Enumerable.Empty<string>();
        }

        private void ClearImagesButton_Click(object sender, RoutedEventArgs e)
        {
            pendingChatImages.Clear();
            UpdatePendingImages();
            UpdateSendChatButton();
        }

        private void UpdatePendingImages()
        {
            PendingImagesText.Text = pendingChatImages.Count == 0
                ? string.Empty
                : pendingChatImages.Count
                    + (pendingChatImages.Count == 1 ? " image: " : " images: ")
                    + string.Join(
                        ", ",
                        pendingChatImages.Select(Path.GetFileName));
            ClearImagesButton.Visibility = pendingChatImages.Count == 0
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            var text = new TextRange(
                ResultDocument.Document.ContentStart,
                ResultDocument.Document.ContentEnd).Text;
            if (!string.IsNullOrWhiteSpace(text))
            {
                Clipboard.SetText(text);
            }
        }

        private void CopyDiagnosticsButton_Click(object sender, RoutedEventArgs e)
        {
            MoreActionsPopup.IsOpen = false;
            try
            {
                Clipboard.SetText(CppPilotLog.CreateDiagnosticReport());
                CopyDiagnosticsMenuItem.Content = "Diagnostics copied";
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not copy diagnostic information.", exception);
                CopyDiagnosticsMenuItem.Content = "Copy failed";
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void ClearLocalDataButton_Click(object sender, RoutedEventArgs e)
        {
            MoreActionsPopup.IsOpen = false;
            var handler = ClearLocalDataRequested;
            if (handler != null)
            {
                await RunUiActionAsync("Clear local data", handler);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void TelemetrySettingsButton_Click(object sender, RoutedEventArgs e)
        {
            MoreActionsPopup.IsOpen = false;
            var handler = TelemetrySettingsRequested;
            if (handler != null)
            {
                await RunUiActionAsync("Anonymous telemetry", handler);
            }
        }

        private void MoreActionsButton_Click(object sender, RoutedEventArgs e)
        {
            MoreActionsPopup.IsOpen = !MoreActionsPopup.IsOpen;
        }

        private void SendFeedbackButton_Click(object sender, RoutedEventArgs e)
        {
            MoreActionsPopup.IsOpen = false;
            try
            {
                CppPilotLinks.Open(CppPilotLinks.FeedbackForm);
                CppPilotLog.Info("The CppPilot feedback form was opened.");
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not open the feedback form.", exception);
                SendFeedbackMenuItem.Content = "Feedback unavailable";
                SendFeedbackMenuItem.ToolTip = CppPilotLinks.FeedbackForm;
            }
        }

        private void ReportIssueButton_Click(object sender, RoutedEventArgs e)
        {
            MoreActionsPopup.IsOpen = false;
            try
            {
                CppPilotLinks.Open(CppPilotLinks.ReportIssue);
                CppPilotLog.Info("The CppPilot issue form was opened.");
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not open the issue form.", exception);
                ReportIssueMenuItem.Content = "Issue form unavailable";
                ReportIssueMenuItem.ToolTip = CppPilotLinks.ReportIssue;
            }
        }

        private void ClearDiagnostics()
        {
            diagnostics.Clear();
            DisableWarningSelection();
        }

        private void DisableWarningSelection()
        {
            warningSelectionEnabled = false;
            selectedWarning = null;
            WarningSelectionCombo.ItemsSource = null;
            WarningSelectionPanel.Visibility = Visibility.Collapsed;
            OpenSelectedWarningButton.IsEnabled = false;
            FixSelectedWarningButton.Visibility = Visibility.Collapsed;
            FixSelectedWarningButton.IsEnabled = false;
        }

        private void SelectWarning(BuildDiagnostic? warning)
        {
            selectedWarning = warning;
            FixSelectedWarningButton.Content = warning == null
                ? "Select a warning to fix"
                : "Fix " + warning.Code;
            FixSelectedWarningButton.IsEnabled = warning != null;
            OpenSelectedWarningButton.IsEnabled = warning != null;
        }

        private void TrimActivity()
        {
            while (activityCharacters > MaxActivityCharacters
                && ResultDocument.Document.Blocks.FirstBlock != null)
            {
                var firstBlock = ResultDocument.Document.Blocks.FirstBlock;
                var text = new TextRange(firstBlock.ContentStart, firstBlock.ContentEnd).Text;
                activityCharacters -= text.Length;
                ResultDocument.Document.Blocks.Remove(firstBlock);
            }
        }

        private static string GetDiagnosticKey(BuildDiagnostic diagnostic)
        {
            return diagnostic.Code
                + "|"
                + diagnostic.FilePath
                + "|"
                + diagnostic.Line
                + "|"
                + diagnostic.Column;
        }

        private static int MinPositive(int first, int second)
        {
            if (first < 0)
            {
                return second;
            }

            return second < 0 ? first : Math.Min(first, second);
        }

        private static ChatHistoryMessage CloneChatMessage(ChatHistoryMessage message)
        {
            return new ChatHistoryMessage
            {
                Author = message.Author,
                Text = message.Text,
                ImagePaths = message.ImagePaths.ToList()
            };
        }
    }
}
