using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CppPilot
{
    public partial class CppPilotToolWindowControl : UserControl
    {
        private const int MaxActivityCharacters = 50_000;
        private const int MaximumRenderedChatMessages = 40;
        private const int MaximumRenderedChatCharacters = 120_000;
        private const int MaximumRenderedMessageCharacters = 60_000;
        private const double AutoScrollBottomTolerance = 48;
        private const int MaximumChatMessagesInMemory = 200;
        private const int MaximumChatCharactersInMemory = 2_000_000;
        private const long MaximumAttachedImageBytes = 20 * 1024 * 1024;
        private const long MaximumClipboardImagePixels = 40_000_000;
        private const double MaximumResultWidth = 1200;
        private readonly List<BuildDiagnostic> diagnostics = new List<BuildDiagnostic>();
        private IDataObject? draggedData;
        private bool draggedDataHasAttachments;
        private readonly List<ChatHistoryMessage> chatMessages =
            new List<ChatHistoryMessage>();
        private readonly List<string> pendingChatImages = new List<string>();
        private readonly List<string> pendingChatFiles = new List<string>();
        // Messages written during a turn that no turn took: they start the next request.
        private readonly List<string> queuedChatPrompts = new List<string>();
        private readonly Queue<RenderedChatMessage> renderedChatMessages =
            new Queue<RenderedChatMessage>();
        private readonly Queue<RenderedActivity> renderedActivities =
            new Queue<RenderedActivity>();
        private static readonly HashSet<string> SupportedImageExtensions =
            new HashSet<string>(
                new[] { ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp" },
                StringComparer.OrdinalIgnoreCase);
        private int activityCharacters;
        private bool chatMode;
        private bool chatBusy;
        private TaskCompletionSource<IReadOnlyDictionary<string, IReadOnlyList<string>>?>? pendingQuestions;
        private readonly List<KeyValuePair<AgentQuestion, Func<IReadOnlyList<string>>>> questionAnswers =
            new List<KeyValuePair<AgentQuestion, Func<IReadOnlyList<string>>>>();
        private bool updatingChatHistory;
        private string? activeChatConversationId;
        // The fix list shows build errors or build warnings; the buttons route accordingly.
        private bool fixListShowsWarnings;
        private readonly DispatcherTimer operationTimer;
        private DateTime? operationStartedUtc;
        private readonly DispatcherTimer chatWorkingTimer;
        private DateTime chatWorkingStartedUtc;
        private TimeSpan operationElapsed;
        private string operationState = "Ready";
        private string operationContext = string.Empty;
        private string operationModel = "Codex default";
        private string currentAgentName = "AI";
        private bool homeHasSolution;
        private bool homeHasGitWorkspace;
        private bool homeHasSelectedProject;
        private bool operationActive;
        private FlowDocument? chatDocument;
        // The content last passed to DisplayDocument; the RichTextBox itself keeps one document.
        private FlowDocument? displayedDocument;
        private Section? chatMessagesSection;
        private Paragraph? omittedChatMessagesParagraph;
        private int renderedChatCharacters;
        private int omittedChatMessages;
        private DispatcherOperation? pendingChatScroll;
        private long chatScrollGeneration;
        // The reader was at the end of the chat at their last scroll.
        private bool chatFollowsEnd = true;

        public CppPilotToolWindowControl()
        {
            InitializeComponent();
            CppPilotLocalizer.Apply(this);
            // The button only shows an arrow: screen readers read this name.
            System.Windows.Automation.AutomationProperties.SetName(
                ScrollToBottomButton,
                CppPilotLocalizer.Text("Scroll to the latest message"));
            var version = typeof(CppPilotToolWindowControl).Assembly.GetName().Version;
            HomeVersionText.Text = version == null
                ? CppPilotLocalizer.Text("Version unknown")
                : CppPilotLocalizer.Format(
                    "Version {0}",
                    version.Major + "." + version.Minor + "." + version.Build);
            operationTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            operationTimer.Tick += (_, __) => UpdateOperationMetadata();
            chatWorkingTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            chatWorkingTimer.Tick += (_, __) => UpdateChatWorkingText();
            ShowHome(
                CppPilotLocalizer.Text("No solution open"),
                CppPilotLocalizer.Text("Not a Git workspace"),
                hasSolution: false,
                hasGitWorkspace: false,
                hasSelectedProject: false);
        }

        public Func<Task>? FixRequested { get; set; }
        public Func<Task>? FixReviewRequested { get; set; }
        public Func<Task>? ReviewAgentChangesRequested { get; set; }
        public Func<Task>? UndoAgentChangesRequested { get; set; }
        public Func<Task>? FixCrashRequested { get; set; }

        // Opens AI Chat on the displayed result: operation title, then result text.
        internal Func<string, string, Task>? ContinueInChatRequested { get; set; }

        private bool chatAvailable = true;
        public Func<
            string,
            IReadOnlyList<string>,
            IReadOnlyList<string>,
            Task<string>>? ChatPromptRequested { get; set; }
        // Sends a message to the running chat turn; false when no turn takes it.
        public Func<string, Task<bool>>? ChatMessageDuringTurnRequested { get; set; }
        public Func<Task>? NewChatRequested { get; set; }
        public Func<IReadOnlyList<ChatHistoryMessage>, Task>? ChatTranscriptChanged { get; set; }
        public Func<string, Task>? ChatHistorySelectionRequested { get; set; }
        public Func<string, Task>? DeleteChatHistoryRequested { get; set; }
        internal Func<VisualStudioDiagnosticChoice, Task>? FixWarningChoiceRequested { get; set; }
        public Func<Task>? FixAllWarningsRequested { get; set; }
        internal Func<VisualStudioDiagnosticChoice, Task>? FixDiagnosticRequested { get; set; }
        public Func<BuildDiagnostic, Task>? OpenDiagnosticRequested { get; set; }
        internal Func<Task>? RebuildRequested { get; set; }
        public Func<Task>? CancelRequested { get; set; }
        public Func<Task>? ClearLocalDataRequested { get; set; }
        public Func<Task>? HomeCheckBuildRequested { get; set; }
        public Func<Task>? HomeReviewRequested { get; set; }
        public Func<Task>? HomeChatRequested { get; set; }
        public Func<Task>? HomeBuildProjectRequested { get; set; }
        public Func<Task>? HomeReviewBranchRequested { get; set; }
        public Func<Task>? HomeAgentCliSettingsRequested { get; set; }
        public Func<Task>? HomeCloudRequested { get; set; }

        public Func<Task>? ReportProblemRequested { get; set; }
        public Func<Task>? HomeSelectCliRequested { get; set; }
        public Func<Task>? HomeProviderUsageRefreshRequested { get; set; }
        public Func<Task>? HomeRequested { get; set; }
        public Func<Exception, Task>? UiExceptionRaised { get; set; }

        public void ShowHome(
            string solution,
            string branch,
            bool hasSolution,
            bool hasGitWorkspace,
            bool hasSelectedProject)
        {
            homeHasSolution = hasSolution;
            homeHasGitWorkspace = hasGitWorkspace;
            homeHasSelectedProject = hasSelectedProject;
            // Home opens at its top; a refresh of Home keeps the reader's position.
            var homeWasShown = HomePanel.Visibility == Visibility.Visible;
            chatMode = false;
            OperationStatusPanel.Visibility = Visibility.Collapsed;
            ChatHistoryPanel.Visibility = Visibility.Collapsed;
            ResultDocument.Visibility = Visibility.Collapsed;
            ErrorSelectionPanel.Visibility = Visibility.Collapsed;
            ChatComposerPanel.Visibility = Visibility.Collapsed;
            CancelOperationButton.Visibility = Visibility.Collapsed;
            CopyButton.Visibility = Visibility.Collapsed;
            ContinueInChatButton.Visibility = Visibility.Collapsed;
            FixReviewFindingsButton.Visibility = Visibility.Collapsed;
            ReviewAgentChangesButton.Visibility = Visibility.Collapsed;
            UndoAgentChangesButton.Visibility = Visibility.Collapsed;
            FixCrashButton.Visibility = Visibility.Collapsed;
            FixBuildErrorsButton.Visibility = Visibility.Collapsed;
            FixAllErrorsButton.Visibility = Visibility.Collapsed;
            RebuildAgainButton.Visibility = Visibility.Collapsed;
            ActionBar.Visibility = Visibility.Visible;
            HomePanel.Visibility = Visibility.Visible;
            HomeSolutionText.Text = solution;
            HomeBranchText.Text = branch;
            HomeAgentCliStatusText.Text = CppPilotLocalizer.Text(
                "Checking installation and authentication...");
            HomeProviderUsageText.Text = CppPilotLocalizer.Text("Checking available usage...");
            HomeProviderUsageRefreshButton.IsEnabled = false;
            ActivityIndicator.Visibility = Visibility.Visible;
            UpdateHomeActionAvailability(operationActive);
            if (!homeWasShown)
            {
                PageScrollViewer.ScrollToTop();
            }

            UpdateScrollToBottomButton();
        }

        // Offers CppPilot Cloud prominently while no AI CLI is installed, and as a plain button
        // beside the AI CLI settings otherwise.
        internal void UpdateHomeCloud(bool cliDetected)
        {
            HomeCloudCard.Visibility = cliDetected ? Visibility.Collapsed : Visibility.Visible;
            HomeCloudButton.Visibility = cliDetected ? Visibility.Visible : Visibility.Collapsed;
        }

        public void UpdateHomeAgentCliStatus(string status)
        {
            HomeAgentCliStatusText.Text = CppPilotLocalizer.Text(status);
        }

        public void UpdateHomeProviderUsage(string usage)
        {
            HomeProviderUsageText.Text = usage;
            HomeProviderUsageRefreshButton.IsEnabled = !operationActive;
            ActivityIndicator.Visibility = Visibility.Collapsed;
        }

        // The AI CLI settings and the CppPilot Cloud page cover the tool window until they are closed.
        internal void ShowSettings(System.Windows.Controls.UserControl view)
        {
            SettingsHost.Content = view;
            SettingsPanel.Visibility = Visibility.Visible;
            // The page keeps the position of the screen below, such as Home scrolled to the
            // button that opened the settings: they start at their top.
            PageScrollViewer.ScrollToTop();
        }

        internal void HideSettings()
        {
            SettingsHost.Content = null;
            SettingsPanel.Visibility = Visibility.Collapsed;
        }

        public void HideHome()
        {
            if (HomePanel.Visibility != Visibility.Visible)
            {
                return;
            }

            HomePanel.Visibility = Visibility.Collapsed;
            ResultDocument.Visibility = Visibility.Visible;
            ActionBar.Visibility = Visibility.Visible;
        }

        public void SetOperationActive(bool active)
        {
            operationActive = active;
            if (active && operationStartedUtc == null)
            {
                operationStartedUtc = DateTime.UtcNow;
                operationElapsed = TimeSpan.Zero;
                operationState = "Running";
                operationContext = string.Empty;
                operationModel = GetDefaultModelName(currentAgentName);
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

            CancelOperationButton.Content = CppPilotLocalizer.Text("Cancel");
            CancelOperationButton.IsEnabled = active;
            CancelOperationButton.Visibility = active
                ? Visibility.Visible
                : Visibility.Collapsed;
            ClearLocalDataMenuItem.IsEnabled = !active;
            ReportProblemMenuItem.IsEnabled = !active;
            OperationHomeButton.IsEnabled = !active;
            ChatHomeButton.IsEnabled = !active;
            ErrorSelectionPanel.IsEnabled = !active;
            FixAllErrorsButton.IsEnabled = !active
                && FixAllErrorsButton.Visibility == Visibility.Visible;
            RebuildAgainButton.IsEnabled = !active;
            if (ReviewAgentChangesButton.Visibility == Visibility.Visible)
            {
                ReviewAgentChangesButton.IsEnabled = !active;
            }

            if (UndoAgentChangesButton.Visibility == Visibility.Visible)
            {
                UndoAgentChangesButton.IsEnabled = !active;
            }
            UpdateHomeActionAvailability(active);
            UpdateOperationMetadata();
        }

        public void SetAgentProvider(string? provider)
        {
            currentAgentName = AgentCliProvider.Normalize(provider);
            operationModel = GetDefaultModelName(currentAgentName);
            UpdateOperationMetadata();
        }

        private static string GetDefaultModelName(string provider)
        {
            return string.Equals(
                    provider,
                    AgentCliProvider.Claude,
                    StringComparison.Ordinal)
                ? "Claude default"
                : "Codex default";
        }

        // Hides the chat actions while the CppPilot Cloud plan does not include the chat.
        internal void SetChatAvailable(bool available)
        {
            chatAvailable = available;
            HomeChatCard.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            if (!available)
            {
                ContinueInChatButton.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateHomeActionAvailability(bool active)
        {
            HomeCheckBuildButton.IsEnabled = !active && homeHasSolution;
            HomeReviewButton.IsEnabled = !active && homeHasGitWorkspace;
            HomeChatButton.IsEnabled = !active && homeHasSolution;
            HomeBuildProjectButton.IsEnabled = !active && homeHasSelectedProject;
            HomeReviewBranchButton.IsEnabled = !active && homeHasGitWorkspace;
            HomeAgentCliSettingsButton.IsEnabled = !active;
            HomeCloudButton.IsEnabled = !active;
            HomeCloudOfferButton.IsEnabled = !active;
            HomeProviderUsageRefreshButton.IsEnabled = !active
                && HomeProviderUsageText.Text != CppPilotLocalizer.Text(
                    "Checking available usage...");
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
                CppPilotLocalizer.Format("Building {0}...", projectName),
                "CppPilot is building only the selected project.",
                isBusy: true,
                canFix: false);
        }

        public void ShowReadingErrors()
        {
            operationContext = "Error List";
            ClearDiagnostics();
            ShowState(
                "Reading Visual Studio errors...",
                "CppPilot is collecting the Error List and the Build output.",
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
            FixBuildErrorsButton.Content = CppPilotLocalizer.Text("Fix build errors");
            ShowState(
                "Analyzing build errors with the selected AI CLI...",
                "The build failed. CppPilot is identifying the root errors.",
                isBusy: true,
                canFix: false);
        }

        public void ShowAnalyzingWarnings()
        {
            ShowState(
                "Analyzing build warnings with the selected AI CLI...",
                "CppPilot is grouping warnings by root cause and risk.",
                isBusy: true,
                canFix: false);
        }

        public void ShowOpeningCrashDump(string fileName)
        {
            operationContext = "Debugger";
            ClearDiagnostics();
            ShowState(
                "Opening the crash dump in the debugger...",
                CppPilotLocalizer.Format("Loading {0} and its symbols. Visual Studio stops on the recorded exception.", fileName),
                isBusy: true,
                canFix: false);
        }

        public void ShowAnalyzingCrash()
        {
            operationContext = "Debugger";
            ClearDiagnostics();
            ShowState(
                "Analyzing debugger break with the selected AI CLI...",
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
                "Fixing the crash with the selected AI CLI...",
                "The selected AI CLI can modify source files inside the current solution workspace.",
                isBusy: true,
                canFix: false);
        }

        public void ShowCrashFixApplied(string details)
        {
            ShowState(
                "Crash fix applied",
                details + Environment.NewLine + Environment.NewLine
                    + CppPilotLocalizer.Text("Rebuild and restart the affected target to verify the fix."),
                isBusy: false,
                canFix: false);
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
            ShowReviewState(
                status,
                "The selected AI CLI is reviewing the code.",
                isBusy: true);
        }

        public void ShowChat(
            ChatConversation activeConversation,
            IReadOnlyList<ChatConversation> conversations)
        {
            var sameConversation = chatMode
                && string.Equals(
                    activeChatConversationId,
                    activeConversation.Id,
                    StringComparison.Ordinal)
                && IsChatTranscriptDisplayed;
            var wasNearBottom = sameConversation && IsPageNearBottom();
            var preservedOffset = sameConversation && !wasNearBottom
                ? (double?)PageScrollViewer.VerticalOffset
                : null;
            HideHome();
            operationContext = "Workspace: " + activeConversation.WorkingDirectory;
            SetAgentProvider(activeConversation.Provider);
            OperationTitleText.Text = CppPilotLocalizer.Text("AI chat")
                + " · " + currentAgentName;
            OperationStatusPanel.Visibility = Visibility.Visible;
            ClearDiagnostics();
            chatMode = true;
            OperationHomeButton.Visibility = Visibility.Collapsed;
            chatBusy = false;
            chatWorkingTimer.Stop();
            UpdateChatWorkingPanel();
            activeChatConversationId = activeConversation.Id;
            chatMessages.Clear();
            chatMessages.AddRange(activeConversation.Messages.Select(CloneChatMessage));
            TrimChatMessagesInMemory();
            pendingChatImages.Clear();
            pendingChatFiles.Clear();
            ChatInput.Clear();
            UpdateChatHistoryList(activeConversation.Id, conversations);

            ActivityIndicator.Visibility = Visibility.Collapsed;
            ContinueInChatButton.Visibility = Visibility.Collapsed;
            FixBuildErrorsButton.Visibility = Visibility.Collapsed;
            FixReviewFindingsButton.Visibility = Visibility.Collapsed;
            FixCrashButton.Visibility = Visibility.Collapsed;
            HideAgentChangesReview();
            ChatHistoryPanel.Visibility = Visibility.Visible;
            ChatComposerPanel.Visibility = Visibility.Visible;
            ChatInput.IsEnabled = true;
            NewChatButton.IsEnabled = true;
            ChatHistoryCombo.IsEnabled = true;
            AttachFilesButton.IsEnabled = true;
            UpdatePendingAttachments();
            UpdateSendChatButton();
            RenderChatTranscript(
                ShouldScrollChatToEnd(sameConversation, wasNearBottom),
                preservedOffset);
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
            ShowReviewState(title, review, isBusy: false);
            FixReviewFindingsButton.Visibility = canFix
                ? Visibility.Visible
                : Visibility.Collapsed;
            FixReviewFindingsButton.IsEnabled = canFix;
        }

        // Every review phase uses one header and the same document presentation. Fixing the
        // findings keeps the reviewed scope (branch, file) shown by the review.
        private void ShowReviewState(
            string title,
            string content,
            bool isBusy,
            bool keepContext = false)
        {
            ClearDiagnostics();
            var contextSeparator = title.IndexOf('|');
            if (contextSeparator >= 0)
            {
                operationContext = title.Substring(contextSeparator + 1).Trim().Replace(" | ", " · ");
                title = title.Substring(0, contextSeparator).Trim();
            }
            else if (!keepContext)
            {
                operationContext = string.Empty;
            }

            ShowState(title, content, isBusy, canFix: false, showStatusInDocument: false);
        }

        public void ShowUndoingAgentChanges()
        {
            ShowState(
                "Undoing AI changes...",
                "CppPilot is verifying that the affected files have not changed again.",
                isBusy: true,
                canFix: false);
        }

        public void ShowAgentChangesUndone(string details)
        {
            ShowState("AI changes undone", details, isBusy: false, canFix: false);
        }

        public void OfferAgentChangesReview(int isolatedFileCount, int mixedFileCount)
        {
            ReviewAgentChangesButton.Visibility = Visibility.Visible;
            ReviewAgentChangesButton.IsEnabled = !operationActive
                && (isolatedFileCount > 0 || mixedFileCount > 0);
            ReviewAgentChangesButton.Content = isolatedFileCount == 0
                ? CppPilotLocalizer.Text("Inspect mixed changes")
                : isolatedFileCount == 1
                    ? CppPilotLocalizer.Text("Review 1 AI-changed file")
                    : CppPilotLocalizer.Format("Review {0} AI-changed files", isolatedFileCount);
            ReviewAgentChangesButton.ToolTip = mixedFileCount == 0
                ? CppPilotLocalizer.Text("Review files changed by the latest AI action")
                : CppPilotLocalizer.Format("{0} additional file(s) had pre-existing changes and are excluded", mixedFileCount);
            UndoAgentChangesButton.Visibility = isolatedFileCount > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            UndoAgentChangesButton.IsEnabled = !operationActive && isolatedFileCount > 0;
            UndoAgentChangesButton.ToolTip = CppPilotLocalizer.Text(mixedFileCount == 0
                ? "Restore files that were clean before the latest AI action"
                : "Restore only isolated files; mixed files are never overwritten");
        }

        public void HideAgentChangesReview()
        {
            ReviewAgentChangesButton.Visibility = Visibility.Collapsed;
            ReviewAgentChangesButton.IsEnabled = false;
            UndoAgentChangesButton.Visibility = Visibility.Collapsed;
            UndoAgentChangesButton.IsEnabled = false;
        }

        public void ShowFixingReview()
        {
            ShowReviewState(
                "Fixing review findings with the selected AI CLI...",
                "The selected AI CLI can modify files inside the current solution workspace.",
                isBusy: true,
                keepContext: true);
        }

        public void ShowReviewFixApplied(string details)
        {
            ShowReviewState(
                "Review fixes applied",
                details + Environment.NewLine + Environment.NewLine
                    + CppPilotLocalizer.Text("Run the same CppPilot review again to verify the changes."),
                isBusy: false,
                keepContext: true);
        }

        public void ShowDiagnostics(IReadOnlyList<BuildDiagnostic> buildDiagnostics)
        {
            diagnostics.Clear();
            diagnostics.AddRange(buildDiagnostics);
        }

        internal void ShowErrorFixChoices(
            IReadOnlyList<VisualStudioDiagnosticChoice> choices,
            string? analysis = null,
            string? context = "Visual Studio Error List",
            string? rebuildScope = null,
            bool canRebuildAgain = false)
        {
            ShowFixChoices(false, choices, analysis, context, rebuildScope, canRebuildAgain);
        }

        internal void ShowWarningFixChoices(
            IReadOnlyList<VisualStudioDiagnosticChoice> choices,
            string? analysis,
            string? rebuildScope)
        {
            ShowFixChoices(true, choices, analysis, "Last Build output", rebuildScope, canRebuildAgain: false);
        }

        private void ShowFixChoices(
            bool warnings,
            IReadOnlyList<VisualStudioDiagnosticChoice> choices,
            string? analysis,
            string? context,
            string? rebuildScope,
            bool canRebuildAgain)
        {
            var available = choices ?? Array.Empty<VisualStudioDiagnosticChoice>();
            var actionableCount = available.Count(choice => choice.CanFix);
            var onlyResolved = available.Count > 0
                && available.All(choice => choice.FixState == DiagnosticFixState.Resolved);
            if (!string.IsNullOrWhiteSpace(context))
            {
                operationContext = context!;
            }
            diagnostics.Clear();
            FixBuildErrorsButton.Content = CppPilotLocalizer.Text("Fix all errors");
            ShowState(
                warnings
                    ? (onlyResolved
                        ? "Build warnings resolved"
                        : actionableCount == 0 ? "No build warnings to fix" : "Build warnings found")
                    : onlyResolved
                        ? "Build succeeded"
                        : actionableCount == 0
                            ? "No build errors found"
                            : "Build errors found",
                available.Count == 0
                    ? CppPilotLocalizer.Text(warnings
                        ? "CppPilot did not find a warning in the last Build output."
                        : "CppPilot did not find an error in Visual Studio's Error List.")
                    : string.IsNullOrWhiteSpace(analysis)
                        ? CppPilotLocalizer.Format(
                            warnings
                                ? actionableCount == 1
                                    ? "{0} warning is available. Choose Fix for one warning or Fix all warnings."
                                    : "{0} warnings are available. Choose Fix for one warning or Fix all warnings."
                                : actionableCount == 1
                                    ? "{0} error is available. Choose Fix for one error or Fix all errors."
                                    : "{0} errors are available. Choose Fix for one error or Fix all errors.",
                            actionableCount)
                        : analysis!,
                isBusy: false,
                canFix: actionableCount > 0);
            fixListShowsWarnings = warnings;
            FixListTitleText.Text = CppPilotLocalizer.Text(warnings ? "Build warnings to fix" : "Build errors to fix");
            FixListHintText.Text = CppPilotLocalizer.Text(warnings
                ? "Choose one warning. CppPilot applies a behavior-preserving fix without disabling the warning, and rebuilds only its project when possible."
                : "Choose one error. CppPilot uses the protected Build Fix workflow and rebuilds only its project when possible.");
            FixAllErrorsButton.Content = CppPilotLocalizer.Text(warnings ? "Fix all warnings" : "Fix all errors");
            Grid.SetRow(ErrorSelectionPanel, 3);
            Grid.SetRow(ResultDocumentPanel, 4);
            FixBuildErrorsButton.Visibility = Visibility.Collapsed;
            FixAllErrorsButton.Visibility = actionableCount > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            FixAllErrorsButton.IsEnabled = actionableCount > 0 && !operationActive;
            ShowDiagnostics(available.Select(choice => choice.Diagnostic).ToArray());
            BuildFixScopeText.Text = CppPilotLocalizer.Format(
                "Verification: {0}",
                string.IsNullOrWhiteSpace(rebuildScope)
                    ? CppPilotLocalizer.Text("manual rebuild required")
                    : LocalizeContext(rebuildScope!));
            ErrorSelectionList.ItemsSource = available;
            ErrorSelectionPanel.Visibility = available.Count > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            ErrorSelectionPanel.IsEnabled = !operationActive;
            RebuildAgainButton.Visibility = canRebuildAgain
                ? Visibility.Visible
                : Visibility.Collapsed;
            RebuildAgainButton.IsEnabled = canRebuildAgain && !operationActive;
        }

        // Shows how long the verification build has run and its latest output, so a long or
        // stuck build can be told apart from CppPilot itself waiting.
        internal void ShowBuildProgress(TimeSpan elapsed, string latestOutputLine)
        {
            var text = CppPilotLocalizer.Format("Build running for {0}", elapsed.TotalHours >= 1
                ? elapsed.ToString(@"h\:mm\:ss") : elapsed.ToString(@"m\:ss"));
            if (latestOutputLine.Length > 0) text += "  ·  " + latestOutputLine;
            BuildProgressText.Text = text;
            BuildProgressText.ToolTip = latestOutputLine.Length > 0 ? latestOutputLine : null;
            BuildProgressText.Visibility = Visibility.Visible;
        }

        internal void HideBuildProgress()
        {
            BuildProgressText.Visibility = Visibility.Collapsed;
            BuildProgressText.Text = string.Empty;
            BuildProgressText.ToolTip = null;
        }

        internal void ShowErrorFixProgress(
            IReadOnlyList<VisualStudioDiagnosticChoice> choices,
            string title,
            string details,
            string? rebuildScope)
        {
            ShowFixProgress(false, choices, CppPilotLocalizer.Text(title), details, rebuildScope);
        }

        // Callers pass an already localized title.
        internal void ShowWarningFixProgress(
            IReadOnlyList<VisualStudioDiagnosticChoice> choices,
            string title,
            string details,
            string? rebuildScope)
        {
            ShowFixProgress(true, choices, title, details, rebuildScope);
        }

        private void ShowFixProgress(
            bool warnings,
            IReadOnlyList<VisualStudioDiagnosticChoice> choices,
            string localizedTitle,
            string details,
            string? rebuildScope)
        {
            ShowFixChoices(warnings, choices, details, context: null, rebuildScope, canRebuildAgain: false);
            OperationTitleText.Text = localizedTitle;
            operationState = "Running";
            UpdateOperationMetadata();
            ActivityIndicator.Visibility = Visibility.Visible;
            ErrorSelectionPanel.IsEnabled = false;
            FixBuildErrorsButton.Visibility = Visibility.Collapsed;
            FixBuildErrorsButton.IsEnabled = false;
            FixAllErrorsButton.Visibility = Visibility.Collapsed;
            FixAllErrorsButton.IsEnabled = false;
            RebuildAgainButton.Visibility = Visibility.Collapsed;
            RebuildAgainButton.IsEnabled = false;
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

                var keepAtBottom = IsPageNearBottom();

                const string codexModelPrefix = "Codex model: ";
                const string claudeModelPrefix = "Claude model: ";
                var modelPrefix = line.StartsWith(
                    claudeModelPrefix,
                    StringComparison.OrdinalIgnoreCase)
                        ? claudeModelPrefix
                        : codexModelPrefix;
                if (line.StartsWith(modelPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    operationModel = line.Substring(modelPrefix.Length).Trim().TrimEnd('.');
                    UpdateOperationMetadata();
                }

                var activityBlock = AgentActivityView.Create(line) ?? new Paragraph(new Run(AgentActivityView.LocalizeLine(line)))
                {
                    Margin = new Thickness(0, 2, 0, 2)
                };
                var blocks = chatMode
                    && chatMessagesSection != null
                    && IsChatTranscriptDisplayed
                        ? chatMessagesSection.Blocks
                        : ResultDocument.Document.Blocks;
                blocks.Add(activityBlock);
                renderedActivities.Enqueue(new RenderedActivity(
                    blocks,
                    activityBlock,
                    line.Length));
                activityCharacters += line.Length;
                TrimActivity();
                QueueChatScroll(keepAtBottom);
            }
            catch (Exception exception)
            {
                CppPilotLog.Error(
                    "CppPilot could not render an activity update.",
                    exception);
            }
        }

        private void ShowState(
            string status,
            string result,
            bool isBusy,
            bool canFix,
            bool showStatusInDocument = true)
        {
            var localizedStatus = CppPilotLocalizer.Text(status);
            var localizedResult = CppPilotLocalizer.Text(result);
            HideHome();
            Grid.SetRow(ResultDocumentPanel, 3);
            Grid.SetRow(ErrorSelectionPanel, 4);
            OperationStatusPanel.Visibility = Visibility.Visible;
            OperationHomeButton.Visibility = Visibility.Visible;
            OperationTitleText.Text = localizedStatus.TrimEnd('.', ' ');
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
            UpdateScrollToBottomButton();
            chatBusy = false;
            chatWorkingTimer.Stop();
            UpdateChatWorkingPanel();
            ChatHistoryPanel.Visibility = Visibility.Collapsed;
            ChatComposerPanel.Visibility = Visibility.Collapsed;
            DisableErrorSelection();
            RenderDocument(
                showStatusInDocument ? localizedStatus : string.Empty,
                localizedResult,
                includeLocations: !isBusy);
            ActivityIndicator.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
            FixReviewFindingsButton.Visibility = Visibility.Collapsed;
            ReviewAgentChangesButton.Visibility = Visibility.Collapsed;
            UndoAgentChangesButton.Visibility = Visibility.Collapsed;
            FixReviewFindingsButton.IsEnabled = false;
            FixCrashButton.Visibility = Visibility.Collapsed;
            FixCrashButton.IsEnabled = false;
            FixBuildErrorsButton.Visibility = canFix ? Visibility.Visible : Visibility.Collapsed;
            FixBuildErrorsButton.IsEnabled = canFix;
            FixAllErrorsButton.Visibility = Visibility.Collapsed;
            FixAllErrorsButton.IsEnabled = false;
            RebuildAgainButton.Visibility = Visibility.Collapsed;
            RebuildAgainButton.IsEnabled = false;
            CopyButton.Visibility = string.IsNullOrWhiteSpace(result)
                ? Visibility.Collapsed
                : Visibility.Visible;
            // Every finished result can be discussed further, except a cancelled operation.
            ContinueInChatButton.Visibility = isBusy
                || !chatAvailable
                || string.IsNullOrWhiteSpace(result)
                || operationState == "Cancelled"
                ? Visibility.Collapsed
                : Visibility.Visible;
            ContinueInChatButton.IsEnabled = true;
        }

        private void UpdateOperationMetadata()
        {
            var elapsed = operationStartedUtc.HasValue
                ? DateTime.UtcNow - operationStartedUtc.Value
                : operationElapsed;
            var parts = new List<string>
            {
                CppPilotLocalizer.Text(operationState),
                CppPilotLocalizer.Text("Duration") + ": " + (elapsed.TotalHours >= 1
                    ? elapsed.ToString(@"h\:mm\:ss")
                    : elapsed.ToString(@"m\:ss"))
            };
            if (!string.IsNullOrWhiteSpace(operationContext))
            {
                parts.Add(LocalizeContext(operationContext));
            }

            parts.Add(CppPilotLocalizer.Text("Model") + ": "
                + CppPilotLocalizer.Text(operationModel));
            OperationMetadataText.Text = string.Join("  ·  ", parts);
        }

        internal static string LocalizeContext(string context)
        {
            if (context.StartsWith("Project: ", StringComparison.Ordinal))
            {
                return CppPilotLocalizer.Format("Project: {0}", context.Substring(9));
            }

            if (context.StartsWith("Projects: ", StringComparison.Ordinal))
            {
                return CppPilotLocalizer.Format("Projects: {0}", context.Substring(10));
            }

            if (context.StartsWith("Workspace: ", StringComparison.Ordinal))
            {
                return CppPilotLocalizer.Format("Workspace: {0}", context.Substring(11));
            }

            return CppPilotLocalizer.Text(context);
        }

        private void RenderChatTranscript(
            bool scrollToEnd = true,
            double? preservedOffset = null)
        {
            var stopwatch = Stopwatch.StartNew();
            var document = new FlowDocument
            {
                PagePadding = new Thickness(0),
                FontFamily = this.FontFamily,
                FontSize = this.FontSize
            };
            chatDocument = document;
            document.Blocks.Add(new Paragraph(new Bold(new Run(CppPilotLocalizer.Text("AI Chat"))))
            {
                FontSize = 15,
                Margin = new Thickness(0, 0, 0, 10)
            });

            if (chatMessages.Count == 0)
            {
                document.Blocks.Add(new Paragraph(new Run(
                    CppPilotLocalizer.Text(
                        "Ask the selected AI CLI to explore the repository, explain code, or implement a feature. Press Enter to send, or Shift+Enter for a new line. You can drop images, code, text, or log files anywhere in the chat.")))
                {
                    Margin = new Thickness(0, 2, 0, 4)
                });
            }

            var renderedMessages = GetRenderedChatMessages(out var omittedMessages);
            omittedChatMessages = omittedMessages;
            omittedChatMessagesParagraph = null;
            chatMessagesSection = new Section { Margin = new Thickness(0) };
            document.Blocks.Add(chatMessagesSection);
            UpdateOmittedChatMessageNotice(document);
            renderedChatMessages.Clear();
            renderedActivities.Clear();
            activityCharacters = 0;
            renderedChatCharacters = 0;

            foreach (var message in renderedMessages)
            {
                var block = AppendChatMessage(chatMessagesSection.Blocks, message);
                var characters = GetRenderedMessageCharacters(message);
                renderedChatMessages.Enqueue(new RenderedChatMessage(block, characters));
                renderedChatCharacters += characters;
            }

            DisplayDocument(document);
            QueueChatScroll(scrollToEnd, preservedOffset);
            CopyButton.Visibility = chatMessages.Count == 0
                ? Visibility.Collapsed
                : Visibility.Visible;
            LogSlowUiPhase("Render chat transcript", stopwatch);
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD001:Avoid legacy thread switching APIs",
            Justification = "Dispatcher.BeginInvoke coalesces scrolling after WPF layout without blocking the Visual Studio UI thread.")]
        private void QueueChatScroll(
            bool scrollToEnd,
            double? preservedOffset = null)
        {
            if (!scrollToEnd && !preservedOffset.HasValue)
            {
                return;
            }

            if (scrollToEnd
                && !preservedOffset.HasValue
                && pendingChatScroll != null
                && pendingChatScroll.Status == DispatcherOperationStatus.Pending)
            {
                return;
            }

            CancelPendingChatScroll();

            var generation = chatScrollGeneration;
            var expectedDocument = chatDocument;

            try
            {
                pendingChatScroll = Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        if (generation != chatScrollGeneration
                            || !chatMode
                            || expectedDocument == null
                            || !ReferenceEquals(displayedDocument, expectedDocument))
                        {
                            return;
                        }

                        pendingChatScroll = null;
                        try
                        {
                            if (scrollToEnd)
                            {
                                PageScrollViewer.ScrollToEnd();
                            }
                            else if (preservedOffset.HasValue)
                            {
                                PageScrollViewer.ScrollToVerticalOffset(Math.Max(
                                    0,
                                    Math.Min(
                                        PageScrollViewer.ScrollableHeight,
                                        preservedOffset.Value)));
                            }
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

        private void AppendChatMessageIncrementally(ChatHistoryMessage message)
        {
            var stopwatch = Stopwatch.StartNew();
            var keepAtBottom = IsPageNearBottom();
            var section = chatMessagesSection;
            if (section == null || !IsChatTranscriptDisplayed)
            {
                RenderChatTranscript(
                    scrollToEnd: keepAtBottom,
                    preservedOffset: keepAtBottom
                        ? null
                        : (double?)PageScrollViewer.VerticalOffset);
                return;
            }

            var messageCharacters = GetRenderedMessageCharacters(message);
            while (renderedChatMessages.Count > 0
                && (renderedChatMessages.Count >= MaximumRenderedChatMessages
                    || (renderedChatMessages.Count > 0
                        && renderedChatCharacters + messageCharacters
                            > MaximumRenderedChatCharacters)))
            {
                var removed = renderedChatMessages.Dequeue();
                section.Blocks.Remove(removed.Block);
                renderedChatCharacters -= removed.Characters;
                omittedChatMessages++;
            }

            var block = AppendChatMessage(section.Blocks, message);
            renderedChatMessages.Enqueue(new RenderedChatMessage(
                block,
                messageCharacters));
            renderedChatCharacters += messageCharacters;
            UpdateOmittedChatMessageNotice(ResultDocument.Document);
            CopyButton.Visibility = Visibility.Visible;
            QueueChatScroll(keepAtBottom);
            LogSlowUiPhase("Append chat message", stopwatch);
        }

        private bool IsPageNearBottom()
        {
            return IsNearBottom(
                PageScrollViewer.VerticalOffset,
                PageScrollViewer.ScrollableHeight);
        }

        internal static bool IsNearBottom(double verticalOffset, double scrollableHeight)
        {
            if (double.IsNaN(verticalOffset)
                || double.IsInfinity(verticalOffset)
                || double.IsNaN(scrollableHeight)
                || double.IsInfinity(scrollableHeight))
            {
                return false;
            }

            return scrollableHeight <= 0
                || scrollableHeight - Math.Max(0, verticalOffset)
                    <= AutoScrollBottomTolerance;
        }

        internal static bool ShouldScrollChatToEnd(
            bool sameConversation,
            bool wasNearBottom)
        {
            return !sameConversation || wasNearBottom;
        }

        private void PageScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (e.ViewportHeightChange != 0 || e.ViewportWidthChange != 0)
            {
                // A resized window reflows the transcript: a reader at the end stays there.
                if (chatMode && chatFollowsEnd && !IsPageNearBottom())
                {
                    QueueChatScroll(scrollToEnd: true);
                }
            }
            else if (e.ExtentHeightChange == 0)
            {
                // Only a scroll says where the reader wants to be; growing content does not.
                chatFollowsEnd = IsPageNearBottom();
            }

            UpdateScrollToBottomButton();
        }

        private void UpdateScrollToBottomButton()
        {
            ScrollToBottomButton.Visibility = chatMode
                && PageScrollViewer.ScrollableHeight > 0
                && !IsPageNearBottom()
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void ScrollToBottomButton_Click(object sender, RoutedEventArgs e)
        {
            PageScrollViewer.ScrollToEnd();
            ScrollToBottomButton.Visibility = Visibility.Collapsed;
            ChatInput.Focus();
        }

        private void PageScrollViewer_PreviewMouseDown(
            object sender,
            MouseButtonEventArgs e)
        {
            if (chatMode)
            {
                CancelPendingChatScroll();
            }
        }

        private void PageScrollViewer_PreviewMouseWheel(
            object sender,
            MouseWheelEventArgs e)
        {
            if (chatMode)
            {
                CancelPendingChatScroll();
            }
        }

        private void ChatInput_RequestBringIntoView(
            object sender,
            RequestBringIntoViewEventArgs e)
        {
            if (chatMode)
            {
                e.Handled = true;
            }
        }

        private void ResultDocument_RequestBringIntoView(
            object sender,
            RequestBringIntoViewEventArgs e)
        {
            if (chatMode)
            {
                // Focusing the tall transcript (including a hyperlink) otherwise asks
                // the outer viewport to reveal its top, moving the link during a click.
                e.Handled = true;
            }
        }

        private void ResultDocument_PreviewMouseWheel(
            object sender,
            MouseWheelEventArgs e)
        {
            if (e.Handled || e.Delta == 0)
            {
                return;
            }

            CancelPendingChatScroll();
            var lines = SystemParameters.WheelScrollLines;
            var distance = lines < 0
                ? Math.Max(48, PageScrollViewer.ViewportHeight)
                : Math.Max(1, lines) * 16.0;
            var target = PageScrollViewer.VerticalOffset
                - Math.Sign(e.Delta) * distance;
            PageScrollViewer.ScrollToVerticalOffset(Math.Max(
                0,
                Math.Min(PageScrollViewer.ScrollableHeight, target)));
            e.Handled = true;
        }

        private void CancelPendingChatScroll()
        {
            unchecked
            {
                chatScrollGeneration++;
            }

            if (pendingChatScroll != null
                && pendingChatScroll.Status == DispatcherOperationStatus.Pending)
            {
                pendingChatScroll.Abort();
            }

            pendingChatScroll = null;
        }

        private void UpdateOmittedChatMessageNotice(FlowDocument document)
        {
            if (omittedChatMessages <= 0)
            {
                if (omittedChatMessagesParagraph != null)
                {
                    document.Blocks.Remove(omittedChatMessagesParagraph);
                    omittedChatMessagesParagraph = null;
                }

                return;
            }

            if (omittedChatMessagesParagraph == null)
            {
                omittedChatMessagesParagraph = new Paragraph
                {
                    Margin = new Thickness(0, 2, 0, 8)
                };
                if (chatMessagesSection == null)
                {
                    document.Blocks.Add(omittedChatMessagesParagraph);
                }
                else
                {
                    document.Blocks.InsertBefore(
                        chatMessagesSection,
                        omittedChatMessagesParagraph);
                }
            }

            omittedChatMessagesParagraph.Inlines.Clear();
            omittedChatMessagesParagraph.Inlines.Add(new Italic(new Run(
                omittedChatMessages
                    + " earlier message(s) are hidden to keep Visual Studio responsive.")));
        }

        private static int GetRenderedMessageCharacters(ChatHistoryMessage message)
        {
            return Math.Min(
                message.Text?.Length ?? 0,
                MaximumRenderedMessageCharacters);
        }

        private static void LogSlowUiPhase(string phase, Stopwatch stopwatch)
        {
            stopwatch.Stop();
            if (stopwatch.ElapsedMilliseconds >= 250)
            {
                CppPilotLog.Info(
                    phase + " took " + stopwatch.ElapsedMilliseconds + " ms on the UI thread.");
            }
        }

        private Paragraph AppendChatMessage(
            BlockCollection blocks,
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
            paragraph.Inlines.Add(new Bold(new Run(
                isUser
                    ? CppPilotLocalizer.Text("You")
                    : string.IsNullOrWhiteSpace(message.Author) ? currentAgentName : message.Author))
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

                var tableLength = inCodeBlock ? 0 : MarkdownTables.Measure(lines, index);
                if (tableLength > 0)
                {
                    AppendTable(paragraph.Inlines, lines.Skip(index).Take(tableLength).ToArray());
                    index += tableLength - 1;
                    continue;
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
                paragraph.Inlines.Add(new Italic(new Run(CppPilotLocalizer.Format(
                    "Attached images: {0}",
                    string.Join(", ", message.ImagePaths.Select(Path.GetFileName))))));
            }

            if (message.FilePaths.Count > 0)
            {
                paragraph.Inlines.Add(new LineBreak());
                paragraph.Inlines.Add(new Italic(new Run(CppPilotLocalizer.Format(
                    "Attached files: {0}",
                    string.Join(", ", message.FilePaths.Select(Path.GetFileName))))));
            }

            if (messageWasTruncated)
            {
                paragraph.Inlines.Add(new LineBreak());
                paragraph.Inlines.Add(new Italic(new Run(CppPilotLocalizer.Text(
                    "Earlier content in this message is hidden to keep Visual Studio responsive."))));
            }

            blocks.Add(paragraph);
            return paragraph;
        }

        private IReadOnlyList<ChatHistoryMessage> GetRenderedChatMessages(
            out int omittedMessages)
        {
            return ChatTranscriptWindow.SelectRecent(
                chatMessages,
                MaximumRenderedChatMessages,
                MaximumRenderedChatCharacters,
                MaximumRenderedMessageCharacters,
                out omittedMessages);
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

        private bool IsChatTranscriptDisplayed => chatDocument != null && ReferenceEquals(displayedDocument, chatDocument);

        // The RichTextBox automation peer keeps reading the document it was created with, so
        // replacing Document would leave screen readers on the first page. Move the new content
        // into the displayed document instead.
        private void DisplayDocument(FlowDocument content)
        {
            var target = ResultDocument.Document;
            target.PagePadding = content.PagePadding;
            target.FontFamily = content.FontFamily;
            target.FontSize = content.FontSize;
            target.MaxPageWidth = content.MaxPageWidth;
            target.Blocks.Clear();
            while (content.Blocks.FirstBlock is Block block)
            {
                content.Blocks.Remove(block);
                target.Blocks.Add(block);
            }

            displayedDocument = content;
        }

        private void RenderDocument(string status, string markdown, bool includeLocations)
        {
            activityCharacters = 0;
            renderedActivities.Clear();
            var document = new FlowDocument
            {
                PagePadding = new Thickness(0),
                FontFamily = this.FontFamily,
                FontSize = this.FontSize,
                // Long lines across a wide tool window are hard to read.
                MaxPageWidth = MaximumResultWidth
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

            DisplayDocument(document);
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

            for (var index = 0; index < lines.Length; index++)
            {
                var originalLine = lines[index];
                if (originalLine.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    inCodeBlock = !inCodeBlock;
                    continue;
                }

                var tableLength = inCodeBlock ? 0 : MarkdownTables.Measure(lines, index);
                if (tableLength > 0)
                {
                    var table = new Paragraph
                    {
                        FontFamily = new FontFamily("Consolas"),
                        Margin = new Thickness(0, 4, 0, 8)
                    };
                    AppendTable(table.Inlines, lines.Skip(index).Take(tableLength).ToArray());
                    document.Blocks.Add(table);
                    index += tableLength - 1;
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

                if (ReviewFindings.TryParse(line, out var finding))
                {
                    document.Blocks.Add(CreateFindingCard(finding!));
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

        // A Markdown table as aligned monospace lines, its header in bold.
        private static void AppendTable(InlineCollection inlines, IReadOnlyList<string> tableLines)
        {
            var formatted = MarkdownTables.Format(tableLines);
            for (var line = 0; line < formatted.Count; line++)
            {
                if (line > 0)
                {
                    inlines.Add(new LineBreak());
                }
                var run = new Run(formatted[line]) { FontFamily = new FontFamily("Consolas") };
                inlines.Add(line == 0 ? (Inline)new Bold(run) : run);
            }
        }

        // A review finding: priority badge and title, its location, then the explanation.
        private Section CreateFindingCard(ReviewFinding finding)
        {
            var card = new Section
            {
                BorderBrush = new SolidColorBrush(Color.FromArgb(96, 128, 128, 128)),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(18, 128, 128, 128)),
                Padding = new Thickness(18, 14, 18, 16),
                Margin = new Thickness(0, 4, 0, 14)
            };
            var priority = new Paragraph
            {
                Margin = new Thickness(0, 0, 0, 8),
                FontSize = this.FontSize
            };
            priority.Inlines.Add(new Run(
                " " + finding.Priority + " · "
                    + CppPilotLocalizer.Text(ReviewFindings.DescribePriority(finding.Priority)) + " ")
            {
                Background = GetPriorityBrush(finding.Priority),
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
                ToolTip = CppPilotLocalizer.Text(
                    "Priority assigned by the AI review: P0 critical, P1 high, P2 medium, P3 low.")
            });
            card.Blocks.Add(priority);

            var header = new Paragraph
            {
                Margin = new Thickness(0),
                FontWeight = FontWeights.SemiBold,
                FontSize = this.FontSize + 4,
                LineHeight = Math.Round((this.FontSize + 4) * 1.4)
            };
            AppendInlineMarkdown(header, finding.Title);
            card.Blocks.Add(header);

            if (finding.Location.Length > 0)
            {
                var location = new Paragraph
                {
                    Margin = new Thickness(0, 6, 0, 0),
                    FontSize = this.FontSize
                };
                AppendInlineMarkdown(location, finding.Location);
                card.Blocks.Add(location);
            }

            var firstExplanation = true;
            foreach (var text in ReviewFindings.SplitExplanation(finding.Explanation))
            {
                var explanation = new Paragraph
                {
                    Margin = new Thickness(0, firstExplanation ? 14 : 10, 0, 0),
                    FontSize = this.FontSize + 1,
                    LineHeight = Math.Round((this.FontSize + 1) * 1.65)
                };
                AppendInlineMarkdown(explanation, text);
                card.Blocks.Add(explanation);
                firstExplanation = false;
            }

            return card;
        }

        private static Brush GetPriorityBrush(string priority)
        {
            switch (priority)
            {
                case "P0":
                    return new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C));
                case "P1":
                    return new SolidColorBrush(Color.FromRgb(0xCA, 0x50, 0x10));
                case "P2":
                    return new SolidColorBrush(Color.FromRgb(0x9D, 0x5D, 0x00));
                default:
                    return new SolidColorBrush(Color.FromRgb(0x5C, 0x6B, 0x7A));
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

        // A Markdown link the AI writes: [App.vcxproj](/D:/repo/App/App.vcxproj) or [guide](https://...).
        private static readonly Regex MarkdownLink = new Regex(
            @"\[(?<text>[^\[\]\r\n]+)\]\((?<target>[^()\s]+)\)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex LineAnchor = new Regex(
            @"#L(?<line>\d+)(?:C(?<column>\d+))?$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex FilePath = new Regex(
            @"^(?:[A-Za-z]:[\\/])?[^<>""|?*:]+\.[A-Za-z0-9_+-]{1,12}$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private void AppendInlineMarkdown(Paragraph paragraph, string content)
        {
            var position = 0;
            while (position < content.Length)
            {
                var linkMatch = MarkdownLink.Match(content, position);
                var linkStart = linkMatch.Success ? linkMatch.Index : -1;
                var boldStart = content.IndexOf("**", position, StringComparison.Ordinal);
                var codeStart = content.IndexOf('`', position);
                var locationMatch = ReviewFindings.LocationMarker.Match(content, position);
                var locationStart = locationMatch.Success ? locationMatch.Index : -1;
                var fileLineMatch = ReviewFindings.FileLine.Match(content, position);
                var fileLineStart = fileLineMatch.Success ? fileLineMatch.Index : -1;
                var markerStart = MinPositive(
                    MinPositive(MinPositive(boldStart, codeStart), linkStart),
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

                if (markerStart == linkStart)
                {
                    AppendMarkdownLink(paragraph, linkMatch);
                    position = linkMatch.Index + linkMatch.Length;
                }
                else if (markerStart == locationStart)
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

        // A link to a file opens it in Visual Studio, a link to a web page in the browser; any
        // other link shows its text only.
        private void AppendMarkdownLink(Paragraph paragraph, Match link)
        {
            var text = link.Groups["text"].Value.Trim('`', ' ');
            var target = link.Groups["target"].Value;
            if (TryReadLinkedFile(target, out var file, out var line, out var column))
            {
                AddDiagnosticLink(
                    paragraph,
                    new BuildDiagnostic(file, line, column, string.Empty, string.Empty, text),
                    text);
                return;
            }

            if (Uri.TryCreate(target, UriKind.Absolute, out var page)
                && (page.Scheme == Uri.UriSchemeHttps || page.Scheme == Uri.UriSchemeHttp))
            {
                var hyperlink = new Hyperlink(new Run(text)) { ToolTip = page.AbsoluteUri };
                hyperlink.SetResourceReference(
                    TextElement.ForegroundProperty,
                    Microsoft.VisualStudio.Shell.VsBrushes.ControlLinkTextKey);
                hyperlink.Click += (sender, e) =>
                {
                    e.Handled = true;
                    try
                    {
                        CppPilotLinks.Open(page.AbsoluteUri);
                    }
                    catch (Exception exception)
                    {
                        CppPilotLog.Error("CppPilot could not open a link of an AI answer.", exception);
                    }
                };
                paragraph.Inlines.Add(hyperlink);
                return;
            }

            paragraph.Inlines.Add(new Run(text));
        }

        // The file a Markdown link points to: /D:/repo/file.cpp, D:/repo/file.cpp:12,
        // file:///D:/repo/file.cpp#L12, or src/file.cpp; the first line when it names none.
        internal static bool TryReadLinkedFile(string target, out string file, out int line, out int column)
        {
            file = string.Empty;
            line = 1;
            column = 1;
            var path = Uri.UnescapeDataString(target);
            if (path.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                path = path.Substring("file://".Length);
            }

            if (path.Length >= 3 && path[0] == '/' && char.IsLetter(path[1]) && path[2] == ':')
            {
                path = path.Substring(1);
            }

            var anchor = LineAnchor.Match(path);
            if (anchor.Success)
            {
                _ = int.TryParse(anchor.Groups["line"].Value, out line);
                if (!int.TryParse(anchor.Groups["column"].Value, out column))
                {
                    column = 1;
                }

                path = path.Substring(0, anchor.Index);
            }

            var located = ReviewFindings.FileLine.Match(path);
            if (located.Success && located.Index == 0 && located.Length == path.Length)
            {
                file = located.Groups["file"].Value;
                _ = int.TryParse(located.Groups["line"].Value, out line);
                if (!int.TryParse(located.Groups["column"].Value, out column))
                {
                    column = 1;
                }

                return true;
            }

            if (!FilePath.IsMatch(path))
            {
                return false;
            }

            file = path;
            return true;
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
            // The default WPF link blue is unreadable on dark themes.
            hyperlink.SetResourceReference(
                TextElement.ForegroundProperty,
                Microsoft.VisualStudio.Shell.VsBrushes.ControlLinkTextKey);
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

            e.Handled = true;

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
        private async void FixDiagnosticButton_Click(object sender, RoutedEventArgs e)
        {
            var choice = (sender as Button)?.Tag as VisualStudioDiagnosticChoice;
            var handler = fixListShowsWarnings ? FixWarningChoiceRequested : FixDiagnosticRequested;
            if (choice == null || handler == null || operationActive)
            {
                return;
            }

            await RunUiActionAsync(
                "Fix selected diagnostic",
                () => handler(choice));
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void OpenDiagnosticChoiceButton_Click(object sender, RoutedEventArgs e)
        {
            var choice = (sender as Button)?.Tag as VisualStudioDiagnosticChoice;
            var handler = OpenDiagnosticRequested;
            if (choice == null || handler == null)
            {
                return;
            }

            await RunUiActionAsync(
                "Open diagnostic",
                () => handler(choice.Diagnostic));
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void RebuildAgainButton_Click(object sender, RoutedEventArgs e)
        {
            var handler = RebuildRequested;
            if (handler != null && !operationActive)
            {
                await RunUiActionAsync("Rebuild again", handler);
            }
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
        private async void FixAllErrorsButton_Click(object sender, RoutedEventArgs e)
        {
            var warnings = FixAllWarningsRequested;
            if (fixListShowsWarnings && warnings != null)
            {
                await RunUiActionAsync("Fix all warnings", async () =>
                {
                    FixAllErrorsButton.IsEnabled = false;
                    await warnings();
                });
                return;
            }

            await RunUiActionAsync("Fix all errors", InvokeFixAsync);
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
        private async void ReviewAgentChangesButton_Click(object sender, RoutedEventArgs e)
        {
            MoreActionsPopup.IsOpen = false;
            var handler = ReviewAgentChangesRequested;
            if (handler == null || !ReviewAgentChangesButton.IsEnabled)
            {
                return;
            }

            await RunUiActionAsync("Review AI changes", handler);
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void UndoAgentChangesButton_Click(object sender, RoutedEventArgs e)
        {
            MoreActionsPopup.IsOpen = false;
            var handler = UndoAgentChangesRequested;
            if (handler == null || !UndoAgentChangesButton.IsEnabled)
            {
                return;
            }

            await RunUiActionAsync("Undo AI changes", handler);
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
            FixAllErrorsButton.IsEnabled = false;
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

                if (FixAllErrorsButton.Visibility == Visibility.Visible)
                {
                    FixAllErrorsButton.IsEnabled = true;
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
            CancelOperationButton.Content = CppPilotLocalizer.Text("Cancelling...");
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

        // Sends a CppPilot-composed message as if the user had typed it. The transcript shows
        // displayText; the AI CLI receives prompt, which may carry instructions not worth showing.
        internal Task SendChatTextAsync(string displayText, string prompt)
        {
            if (chatBusy)
            {
                return Task.CompletedTask;
            }
            ChatInput.Text = displayText;
            return SendChatPromptAsync(prompt);
        }

        private Task SendChatPromptAsync()
        {
            return SendChatPromptAsync(null);
        }

        // A message sent while the AI works joins its turn; when no turn takes it, it waits in
        // the conversation and starts the next request when this one ends.
        private async Task SendChatMessageDuringTurnAsync()
        {
            var text = ChatInput.Text.Trim();
            if (text.Length == 0 || pendingQuestions != null)
            {
                return;
            }

            ChatInput.Clear();
            var message = new ChatHistoryMessage { Author = "You", Text = text };
            chatMessages.Add(message);
            TrimChatMessagesInMemory();
            AppendChatMessageIncrementally(message);
            var send = ChatMessageDuringTurnRequested;
            // Attachments go with a new request, and queued messages keep their order.
            var taken = send != null
                && pendingChatImages.Count == 0
                && pendingChatFiles.Count == 0
                && queuedChatPrompts.Count == 0
                && chatBusy
                && await send(text);
            if (!taken)
            {
                queuedChatPrompts.Add(text);
            }
        }

        private async Task SendChatPromptAsync(string? promptForCli, string? shownPrompt = null)
        {
            if (chatBusy && shownPrompt == null)
            {
                await SendChatMessageDuringTurnAsync();
                return;
            }

            var handler = ChatPromptRequested;
            var prompt = shownPrompt ?? ChatInput.Text.Trim();
            if (handler == null
                || (prompt.Length == 0
                    && pendingChatImages.Count == 0
                    && pendingChatFiles.Count == 0)
                || chatBusy
                || pendingQuestions != null)
            {
                return;
            }

            var images = pendingChatImages.ToArray();
            var files = pendingChatFiles.ToArray();
            if (prompt.Length == 0)
            {
                prompt = "Please inspect the attached file or files.";
            }

            var userMessage = new ChatHistoryMessage
            {
                Author = "You",
                Text = prompt,
                ImagePaths = images.ToList(),
                FilePaths = files.ToList()
            };
            if (shownPrompt == null)
            {
                chatMessages.Add(userMessage);
                TrimChatMessagesInMemory();
                ChatInput.Clear();
            }
            pendingChatImages.Clear();
            pendingChatFiles.Clear();
            UpdatePendingAttachments();
            SetChatBusy(true);
            if (shownPrompt == null)
            {
                AppendChatMessageIncrementally(userMessage);
            }
            var transcriptChanged = ChatTranscriptChanged;
            if (transcriptChanged != null)
            {
                await transcriptChanged(chatMessages.Select(CloneChatMessage).ToArray());
            }

            ActivityIndicator.Visibility = Visibility.Visible;
            var completed = false;
            try
            {
                var response = await handler(promptForCli ?? prompt, images, files);
                var responseMessage = new ChatHistoryMessage
                {
                    Author = currentAgentName,
                    Text = response
                };
                chatMessages.Add(responseMessage);
                TrimChatMessagesInMemory();
                AppendChatMessageIncrementally(responseMessage);
                if (transcriptChanged != null)
                {
                    await transcriptChanged(chatMessages.Select(CloneChatMessage).ToArray());
                }
                completed = true;
            }
            finally
            {
                ActivityIndicator.Visibility = Visibility.Collapsed;
                SetChatBusy(false);
                if (!completed && queuedChatPrompts.Count > 0)
                {
                    // The request failed: the waiting messages go back to the input.
                    ChatInput.Text = string.Join(Environment.NewLine + Environment.NewLine,
                        queuedChatPrompts.Concat(new[] { ChatInput.Text }).Where(text => text.Trim().Length > 0));
                    queuedChatPrompts.Clear();
                }
                if (IsKeyboardFocusWithin)
                {
                    ChatInput.Focus();
                }
            }

            if (queuedChatPrompts.Count > 0)
            {
                var next = string.Join(Environment.NewLine + Environment.NewLine, queuedChatPrompts);
                queuedChatPrompts.Clear();
                await SendChatPromptAsync(null, next);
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

        private void HomeCheckBuildButton_Click(object sender, RoutedEventArgs e)
        {
            RunHomeAction("Check last build", HomeCheckBuildRequested);
        }

        private void OperationHomeButton_Click(object sender, RoutedEventArgs e)
        {
            RunHomeAction("Open CppPilot Home", HomeRequested);
        }

        private void HomeReviewButton_Click(object sender, RoutedEventArgs e)
        {
            RunHomeAction("Review current changes", HomeReviewRequested);
        }

        private void HomeChatButton_Click(object sender, RoutedEventArgs e)
        {
            RunHomeAction("Open AI Chat", HomeChatRequested);
        }

        private void HomeBuildProjectButton_Click(object sender, RoutedEventArgs e)
        {
            RunHomeAction("Build selected project", HomeBuildProjectRequested);
        }

        private void HomeReviewBranchButton_Click(object sender, RoutedEventArgs e)
        {
            RunHomeAction("Review branch", HomeReviewBranchRequested);
        }

        private void HomeAgentCliSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            RunHomeAction("Open AI CLI settings", HomeAgentCliSettingsRequested);
        }

        private void HomeCloudButton_Click(object sender, RoutedEventArgs e)
        {
            RunHomeAction("Open CppPilot Cloud", HomeCloudRequested);
        }

        private void HomeSelectCliButton_Click(object sender, RoutedEventArgs e)
        {
            RunHomeAction("Select an installed AI CLI", HomeSelectCliRequested);
        }

        private void HomeProviderUsageRefreshButton_Click(object sender, RoutedEventArgs e)
        {
            if (HomeProviderUsageRefreshRequested == null || operationActive)
            {
                return;
            }

            HomeProviderUsageText.Text = CppPilotLocalizer.Text("Checking available usage...");
            HomeProviderUsageRefreshButton.IsEnabled = false;
            ActivityIndicator.Visibility = Visibility.Visible;
            _ = RunUiActionAsync(
                "Refresh Codex usage",
                HomeProviderUsageRefreshRequested);
        }

        private void RunHomeAction(string action, Func<Task>? callback)
        {
            if (callback == null || operationActive)
            {
                return;
            }

            _ = RunUiActionAsync(action, callback);
        }

        // Shows the questions above the chat input until the user answers or skips them. The
        // answers are keyed by question id; null means skipped or cancelled.
        internal Task<IReadOnlyDictionary<string, IReadOnlyList<string>>?> AskQuestionsAsync(
            AgentQuestionRequest request,
            System.Threading.CancellationToken cancellationToken)
        {
            CompleteQuestions(null);
            var completion = new TaskCompletionSource<IReadOnlyDictionary<string, IReadOnlyList<string>>?>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            pendingQuestions = completion;
            UpdateSendChatButton();
            UpdateChatWorkingPanel();
            ChatQuestionTitle.Text = CppPilotLocalizer.Format("{0} needs your answer", request.Provider);
            ChatQuestionItems.Children.Clear();
            foreach (var question in request.Questions)
            {
                ChatQuestionItems.Children.Add(CreateQuestionView(question));
            }
            UpdateSendAnswersButton();
            ChatQuestionPanel.Visibility = Visibility.Visible;
            ChatQuestionPanel.BringIntoView();
            cancellationToken.Register(() => _ = Microsoft.VisualStudio.Shell.ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await Microsoft.VisualStudio.Shell.ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (ReferenceEquals(pendingQuestions, completion))
                {
                    CompleteQuestions(null);
                }
            }));
            return completion.Task;
        }

        private UIElement CreateQuestionView(AgentQuestion question)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            if (question.Header.Length > 0 && !string.Equals(question.Header, question.Text, StringComparison.Ordinal))
            {
                panel.Children.Add(new TextBlock
                {
                    Text = question.Header,
                    FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            panel.Children.Add(new TextBlock
            {
                Text = question.Text,
                Margin = new Thickness(0, 2, 0, 6),
                TextWrapping = TextWrapping.Wrap
            });

            var group = "question-" + Guid.NewGuid().ToString("N");
            var choices = new List<System.Windows.Controls.Primitives.ToggleButton>();
            TextBox? other = null;
            foreach (var option in question.Options)
            {
                var content = new StackPanel();
                content.Children.Add(new TextBlock { Text = option.Label, TextWrapping = TextWrapping.Wrap });
                if (option.Description.Length > 0)
                {
                    content.Children.Add(new TextBlock
                    {
                        Text = option.Description,
                        Opacity = 0.75,
                        FontSize = 11,
                        TextWrapping = TextWrapping.Wrap
                    });
                }
                System.Windows.Controls.Primitives.ToggleButton choice = question.MultiSelect
                    ? new CheckBox()
                    : new RadioButton { GroupName = group };
                choice.Content = content;
                choice.Tag = option.Label;
                choice.Margin = new Thickness(0, 0, 0, 4);
                choice.Foreground = ChatInput.Foreground;
                AutomationProperties.SetName(choice, option.Label);
                choice.Checked += (sender, e) =>
                {
                    // One choice, or a free answer: picking an option clears the typed one.
                    if (!question.MultiSelect && other != null)
                    {
                        other.Clear();
                    }
                    UpdateSendAnswersButton();
                };
                choice.Unchecked += (sender, e) => UpdateSendAnswersButton();
                choices.Add(choice);
                panel.Children.Add(choice);
            }

            if (question.AllowOther)
            {
                if (question.Options.Count > 0)
                {
                    panel.Children.Add(new TextBlock
                    {
                        Text = CppPilotLocalizer.Text("Other answer:"),
                        Margin = new Thickness(0, 4, 0, 2)
                    });
                }
                other = new TextBox
                {
                    MinHeight = 24,
                    Padding = new Thickness(4, 2, 4, 2),
                    AcceptsReturn = false,
                    TextWrapping = TextWrapping.Wrap
                };
                AutomationProperties.SetName(other, question.Text);
                other.TextChanged += (sender, e) =>
                {
                    if (!question.MultiSelect && other.Text.Trim().Length > 0)
                    {
                        foreach (var choice in choices)
                        {
                            choice.IsChecked = false;
                        }
                    }
                    UpdateSendAnswersButton();
                };
                panel.Children.Add(other);
            }

            questionAnswers.Add(new KeyValuePair<AgentQuestion, Func<IReadOnlyList<string>>>(
                question,
                () => choices
                    .Where(choice => choice.IsChecked == true)
                    .Select(choice => (string)choice.Tag)
                    .Concat(other != null && other.Text.Trim().Length > 0
                        ? new[] { other.Text.Trim() }
                        : Array.Empty<string>())
                    .ToArray()));
            return panel;
        }

        private void UpdateSendAnswersButton()
        {
            SendAnswersButton.IsEnabled = questionAnswers.Count > 0
                && questionAnswers.All(answer => answer.Value().Count > 0);
        }

        private void SendAnswersButton_Click(object sender, RoutedEventArgs e)
        {
            var answers = questionAnswers.ToDictionary(
                answer => answer.Key.Id,
                answer => answer.Value(),
                StringComparer.Ordinal);
            if (answers.Values.Any(values => values.Count == 0))
            {
                return;
            }

            // The answers stay in the conversation, between the request and the AI's response.
            var message = new ChatHistoryMessage
            {
                Author = "You",
                Text = string.Join(
                    Environment.NewLine,
                    questionAnswers.Select(answer => "**"
                        + (answer.Key.Header.Length > 0 ? answer.Key.Header : answer.Key.Text)
                        + "**: " + string.Join(", ", answers[answer.Key.Id])))
            };
            chatMessages.Add(message);
            TrimChatMessagesInMemory();
            AppendChatMessageIncrementally(message);
            CompleteQuestions(answers);
        }

        private void SkipQuestionsButton_Click(object sender, RoutedEventArgs e)
        {
            CompleteQuestions(null);
        }

        private void CompleteQuestions(IReadOnlyDictionary<string, IReadOnlyList<string>>? answers)
        {
            var completion = pendingQuestions;
            pendingQuestions = null;
            questionAnswers.Clear();
            ChatQuestionItems.Children.Clear();
            ChatQuestionPanel.Visibility = Visibility.Collapsed;
            UpdateSendChatButton();
            UpdateChatWorkingPanel();
            completion?.TrySetResult(answers);
        }

        private void SetChatBusy(bool busy)
        {
            chatBusy = busy;
            if (busy)
            {
                chatWorkingStartedUtc = DateTime.UtcNow;
                UpdateChatWorkingText();
                chatWorkingTimer.Start();
            }
            else
            {
                chatWorkingTimer.Stop();
            }
            UpdateChatWorkingPanel();
            // The input stays open: a message written while the AI works joins its turn.
            ChatInput.IsEnabled = true;
            NewChatButton.IsEnabled = !busy;
            ChatHistoryCombo.IsEnabled = !busy;
            DeleteChatButton.IsEnabled = !busy && ChatHistoryCombo.Items.Count > 0;
            AttachFilesButton.IsEnabled = !busy;
            ClearAttachmentsButton.IsEnabled = !busy;
            UpdateSendChatButton();
        }

        // While a question waits for the user, it is the user, not the AI, who is expected to act.
        private void UpdateChatWorkingPanel()
        {
            ChatWorkingPanel.Visibility = chatBusy && pendingQuestions == null
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void UpdateChatWorkingText()
        {
            var elapsed = DateTime.UtcNow - chatWorkingStartedUtc;
            ChatWorkingText.Text = CppPilotLocalizer.Format(
                "{0} is working… {1}",
                currentAgentName,
                ((int)elapsed.TotalMinutes) + ":" + elapsed.Seconds.ToString("00", System.Globalization.CultureInfo.InvariantCulture));
        }

        private void UpdateSendChatButton()
        {
            SendChatButton.IsEnabled = chatMode
                && pendingQuestions == null
                && (ChatInput.Text.Trim().Length > 0
                    || (!chatBusy && (pendingChatImages.Count > 0 || pendingChatFiles.Count > 0)));
        }

        private void AttachFilesButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Attach files to AI Chat",
                Filter = "Images, text, code, and logs|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp;*.txt;*.log;*.md;*.c;*.cc;*.cpp;*.cxx;*.h;*.hpp;*.hxx;*.inl;*.ixx;*.cppm;*.json;*.xml;*.yaml;*.yml;*.toml;*.ini;*.cfg;*.config;*.props;*.targets;*.vcxproj;*.sln;*.cs;*.xaml;*.py;*.js;*.ts;*.html;*.css;*.sql;*.csv;*.cmake;*.bat;*.cmd;*.ps1;*.sh|Image files|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp|All files|*.*",
                Multiselect = true,
                CheckFileExists = true
            };
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            AddPendingAttachments(dialog.FileNames);
        }

        private void ChatInput_PreviewCanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            if (e.Command != ApplicationCommands.Paste || !chatMode || chatBusy)
            {
                return;
            }

            try
            {
                var data = Clipboard.GetDataObject();
                if (data != null && (ChatDroppedFiles.HasFileData(data) || IsImageOnlyClipboard(data)))
                {
                    e.CanExecute = true;
                    e.Handled = true;
                }
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // Let the text editor handle a temporarily unavailable clipboard.
            }
        }

        private void ChatInput_PreviewExecuted(object sender, ExecutedRoutedEventArgs e)
        {
            if (e.Command != ApplicationCommands.Paste || !chatMode || chatBusy)
            {
                return;
            }

            try
            {
                e.Handled = TryPasteChatAttachments(Clipboard.GetDataObject(), Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CppPilot", "chat-images"));
            }
            catch (System.Runtime.InteropServices.COMException exception)
            {
                CppPilotLog.Error("CppPilot could not read the clipboard.", exception);
            }
        }

        // Office and spreadsheet copies carry text and a picture of it; the text is what the
        // user means to paste. Screenshots carry only the picture.
        private static bool IsImageOnlyClipboard(IDataObject data)
        {
            return data.GetDataPresent(DataFormats.Bitmap)
                && !data.GetDataPresent(DataFormats.UnicodeText)
                && !data.GetDataPresent(DataFormats.Text);
        }

        internal bool TryPasteChatAttachments(IDataObject? clipboardData, string imageDirectory)
        {
            if (!chatMode || chatBusy || clipboardData == null)
            {
                return false;
            }

            try
            {
                var copiedFiles = GetDroppedAttachmentPaths(clipboardData).ToArray();
                if (copiedFiles.Length > 0)
                {
                    AddPendingAttachments(copiedFiles);
                    return true;
                }

                if (!IsImageOnlyClipboard(clipboardData))
                {
                    return false;
                }

                var image = clipboardData.GetData(DataFormats.Bitmap) as BitmapSource;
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

                AddPendingAttachments(new[] { imagePath });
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
                PendingAttachmentsText.Text = CppPilotLocalizer.Text(
                    "CppPilot could not paste the clipboard image.");
                return true;
            }
        }

        private void ChatSurface_PreviewDragOver(object sender, DragEventArgs e)
        {
            if (!ChatDroppedFiles.HasFileData(e.Data))
            {
                return;
            }

            if (!ReferenceEquals(e.Data, draggedData))
            {
                // DragOver fires continuously; resolving project items and checking files
                // once per drag keeps the pointer responsive.
                draggedData = e.Data;
                draggedDataHasAttachments = GetDroppedAttachmentPaths(e.Data).Any();
            }

            e.Effects = chatMode && !chatBusy && draggedDataHasAttachments
                ? DragDropEffects.Copy
                : DragDropEffects.None;
            e.Handled = true;
        }

        private void ChatSurface_PreviewDrop(object sender, DragEventArgs e)
        {
            draggedData = null;
            if (!ChatDroppedFiles.HasFileData(e.Data))
            {
                return;
            }

            if (!chatMode || chatBusy)
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
                return;
            }

            AddDroppedAttachments(e.Data);
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }

        internal void AddDroppedAttachments(IDataObject data)
        {
            AddPendingAttachments(GetDroppedAttachmentPaths(data));
        }

        private void AddPendingAttachments(IEnumerable<string> paths)
        {
            string? rejection = null;
            foreach (var fileName in paths)
            {
                try
                {
                    if (!File.Exists(fileName))
                    {
                        continue;
                    }

                    var fullPath = Path.GetFullPath(fileName);
                    if (SupportedImageExtensions.Contains(Path.GetExtension(fullPath)))
                    {
                        if (new FileInfo(fullPath).Length > MaximumAttachedImageBytes)
                        {
                            rejection = "Images must be 20 MB or smaller.";
                            continue;
                        }

                        if (!pendingChatImages.Contains(
                                fullPath,
                                StringComparer.OrdinalIgnoreCase))
                        {
                            pendingChatImages.Add(fullPath);
                        }

                        continue;
                    }

                    if (pendingChatFiles.Contains(
                            fullPath,
                            StringComparer.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (pendingChatFiles.Count >= ChatFileAttachments.MaximumFiles)
                    {
                        rejection = "You can attach at most 10 text or code files.";
                        continue;
                    }

                    if (!ChatFileAttachments.CanAttach(fullPath, out var reason))
                    {
                        rejection = reason;
                        continue;
                    }

                    var totalBytes = pendingChatFiles.Sum(
                        path => new FileInfo(path).Length);
                    if (totalBytes + new FileInfo(fullPath).Length
                        > ChatFileAttachments.MaximumTotalBytes)
                    {
                        rejection = "Text and code files must be 1 MB or smaller in total.";
                        continue;
                    }

                    pendingChatFiles.Add(fullPath);
                }
                catch (Exception exception) when (
                    exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is NotSupportedException)
                {
                    // Ignore a file that changes while it is being attached.
                }
            }

            UpdatePendingAttachments();
            if (rejection != null)
            {
                PendingAttachmentsText.Text = CppPilotLocalizer.Text(rejection);
            }
            UpdateSendChatButton();
        }

        internal static IEnumerable<string> GetDroppedAttachmentPaths(IDataObject data)
        {
            return ChatDroppedFiles.GetPaths(data, ResolveDroppedProjectItem);
        }

        private static string? ResolveDroppedProjectItem(string reference)
        {
            Microsoft.VisualStudio.Shell.ThreadHelper.ThrowIfNotOnUIThread();
            var solution = Microsoft.VisualStudio.Shell.ServiceProvider.GlobalProvider.GetService(
                typeof(Microsoft.VisualStudio.Shell.Interop.SVsSolution))
                as Microsoft.VisualStudio.Shell.Interop.IVsSolution;
            if (solution == null
                || solution.GetItemOfProjref(reference, out var hierarchy, out var itemId,
                    out _, new Microsoft.VisualStudio.Shell.Interop.VSUPDATEPROJREFREASON[1]) < 0
                || hierarchy == null
                || hierarchy.GetCanonicalName(itemId, out var path) < 0)
            {
                return null;
            }

            return path;
        }

        private void ClearAttachmentsButton_Click(object sender, RoutedEventArgs e)
        {
            var preservedOffset = PageScrollViewer.VerticalOffset;
            pendingChatImages.Clear();
            pendingChatFiles.Clear();
            UpdatePendingAttachments();
            UpdateSendChatButton();
            ChatInput.Focus();
            QueueChatScroll(
                scrollToEnd: false,
                preservedOffset: preservedOffset);
        }

        private void UpdatePendingAttachments()
        {
            var paths = pendingChatImages.Concat(pendingChatFiles).ToArray();
            PendingAttachmentsText.Text = paths.Length == 0
                ? CppPilotLocalizer.Text("Drop files anywhere in the chat")
                : CppPilotLocalizer.Format(
                    paths.Length == 1 ? "{0} attachment: {1}" : "{0} attachments: {1}",
                    paths.Length,
                    string.Join(", ", paths.Select(Path.GetFileName)));
            ClearAttachmentsButton.Visibility = paths.Length == 0
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            MoreActionsPopup.IsOpen = false;
            var text = new TextRange(
                ResultDocument.Document.ContentStart,
                ResultDocument.Document.ContentEnd).Text;
            if (!string.IsNullOrWhiteSpace(text))
            {
                try
                {
                    Clipboard.SetText(text);
                }
                catch (System.Runtime.InteropServices.COMException exception)
                {
                    CppPilotLog.Error("CppPilot could not copy the result.", exception);
                    CopyButton.Content = CppPilotLocalizer.Text("Copy failed");
                }
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD100:Avoid async void methods",
            Justification = "WPF Click event handlers must return void; the awaited operation handles its errors.")]
        private async void ContinueInChatButton_Click(object sender, RoutedEventArgs e)
        {
            var handler = ContinueInChatRequested;
            var result = new TextRange(
                ResultDocument.Document.ContentStart,
                ResultDocument.Document.ContentEnd).Text.Trim();
            if (handler == null || result.Length == 0)
            {
                return;
            }

            ContinueInChatButton.IsEnabled = false;
            var title = OperationTitleText.Text;
            await RunUiActionAsync("Continue in chat", () => handler(title, result));
        }

        // Starts the conversation with the result it continues; the user writes the next message.
        internal async Task ShowChatFollowUpAsync(string title, string result)
        {
            var message = new ChatHistoryMessage
            {
                Author = AgentPrompts.FollowUpAuthor,
                Text = AgentPrompts.CreateFollowUpMessage(title, result)
            };
            chatMessages.Add(message);
            TrimChatMessagesInMemory();
            AppendChatMessageIncrementally(message);
            var transcriptChanged = ChatTranscriptChanged;
            if (transcriptChanged != null)
            {
                await transcriptChanged(chatMessages.Select(CloneChatMessage).ToArray());
            }

            ChatInput.Focus();
        }

        private void CopyDiagnosticsButton_Click(object sender, RoutedEventArgs e)
        {
            MoreActionsPopup.IsOpen = false;
            try
            {
                Clipboard.SetText(CppPilotLog.CreateDiagnosticReport());
                CopyDiagnosticsMenuItem.Content = CppPilotLocalizer.Text("Diagnostics copied");
            }
            catch (Exception exception)
            {
                CppPilotLog.Error("CppPilot could not copy diagnostic information.", exception);
                CopyDiagnosticsMenuItem.Content = CppPilotLocalizer.Text("Copy failed");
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
                SendFeedbackMenuItem.Content = CppPilotLocalizer.Text("Feedback unavailable");
                SendFeedbackMenuItem.ToolTip = CppPilotLinks.FeedbackForm;
            }
        }

        // From the More actions menu and from Home. The page waits for the current operation, so
        // the menu entry is disabled meanwhile; Copy diagnostics stays available.
        private void ReportProblemButton_Click(object sender, RoutedEventArgs e)
        {
            MoreActionsPopup.IsOpen = false;
            RunHomeAction("Report a problem", ReportProblemRequested);
        }

        private void ClearDiagnostics()
        {
            diagnostics.Clear();
            DisableErrorSelection();
        }

        private void DisableErrorSelection()
        {
            ErrorSelectionList.ItemsSource = null;
            ErrorSelectionPanel.Visibility = Visibility.Collapsed;
            ErrorSelectionPanel.IsEnabled = false;
            FixAllErrorsButton.Visibility = Visibility.Collapsed;
            FixAllErrorsButton.IsEnabled = false;
        }

        private void TrimActivity()
        {
            while (activityCharacters > MaxActivityCharacters
                && renderedActivities.Count > 0)
            {
                var activity = renderedActivities.Dequeue();
                activityCharacters -= activity.Characters;
                activity.Blocks.Remove(activity.Block);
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
                ImagePaths = message.ImagePaths.ToList(),
                FilePaths = message.FilePaths.ToList()
            };
        }

        private sealed class RenderedChatMessage
        {
            public RenderedChatMessage(Block block, int characters)
            {
                Block = block;
                Characters = characters;
            }

            public Block Block { get; }
            public int Characters { get; }
        }

        private sealed class RenderedActivity
        {
            public RenderedActivity(
                BlockCollection blocks,
                Block block,
                int characters)
            {
                Blocks = blocks;
                Block = block;
                Characters = characters;
            }

            public BlockCollection Blocks { get; }
            public Block Block { get; }
            public int Characters { get; }
        }
    }
}
