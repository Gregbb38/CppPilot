using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CppPilot.Tests
{
    internal static partial class Program
    {
        private static void PageScrollingUsesOneVerticalViewport()
        {
            var root = FindRepositoryRoot();
            var document = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            var home = document.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name"
                    && attribute.Value == "HomePanel"));
            AssertEqual("Border", home.Name.LocalName,
                "Home still owns a nested ScrollViewer that intercepts the mouse wheel.");

            var result = document.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name"
                    && attribute.Value == "ResultDocument"));
            AssertEqual("Disabled",
                result.Attribute("VerticalScrollBarVisibility")?.Value ?? string.Empty,
                "The chat document still competes with the page scrollbar.");
            AssertEqual("ResultDocument_PreviewMouseWheel",
                result.Attribute("PreviewMouseWheel")?.Value ?? string.Empty,
                "Chat mouse-wheel input is not redirected to the page viewport.");

            var source = File.ReadAllText(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml.cs"));
            Assert(source.Contains("PageScrollViewer.ScrollToEnd()")
                    && !source.Contains("ResultDocument.ScrollToEnd()"),
                "Chat updates scroll a viewport other than the visible page.");
        }

        private static void HomeIsShownOncePerVersion()
        {
            var directory = CreateTestDirectory();
            var path = Path.Combine(directory, "preferences.json");
            try
            {
                var store = new CppPilotPreferencesStore(path);
                Assert(store.ShouldShowHome("1.0.1"),
                    "The Home page was not offered for a new version.");
                store.MarkHomeSeen("1.0.1");
                Assert(!store.ShouldShowHome("1.0.1"),
                    "The Home page was offered repeatedly for the same version.");
                Assert(store.ShouldShowHome("1.1.0"),
                    "The Home page was not offered after an extension update.");
                store.Clear();
                Assert(store.ShouldShowHome("1.0.1"),
                    "Clearing local data did not reset the Home page state.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void RestoredToolWindowStartsOnHome()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                Assert(control.HomePanel.Visibility == System.Windows.Visibility.Visible,
                    "A restored CppPilot window did not start on Home.");
                Assert(control.ResultDocument.Visibility == System.Windows.Visibility.Collapsed,
                    "A restored CppPilot window exposed the obsolete build-ready placeholder.");
                AssertEqual(
                    "No solution open",
                    control.HomeSolutionText.Text,
                    "The initial Home state did not use a safe solution placeholder.");
            });
        }

        private static void RestoredToolWindowIsHydratedOnStartup()
        {
            var source = ReadCommandSource(FindRepositoryRoot());
            Assert(!source.Contains("FindExistingToolWindow()?.Control.IsVisible"),
                "Startup hydration still depends on unreliable WPF visibility state.");
            Assert(source.Contains("ConfigureToolWindow(restoredWindow)")
                    && source.Contains("PopulateHomeAsync(view, markHomeSeen: true)"),
                "A restored tool window is not configured and populated directly.");

            Assert(
                CppPilotCommands.ShouldOpenHomeOnStartup(
                    commandInvoked: false,
                    operationActive: false,
                    offerForVersion: false,
                    restoredToolWindowExists: true,
                    hasOpenSolution: true,
                    isDesignMode: true),
                "A visible restored tool window was not scheduled for Home hydration.");
            Assert(
                !CppPilotCommands.ShouldOpenHomeOnStartup(
                    commandInvoked: false,
                    operationActive: false,
                    offerForVersion: false,
                    restoredToolWindowExists: false,
                    hasOpenSolution: true,
                    isDesignMode: true),
                "CppPilot would reopen a closed Home window on every startup.");
            Assert(
                CppPilotCommands.ShouldOpenHomeOnStartup(
                    commandInvoked: false,
                    operationActive: false,
                    offerForVersion: false,
                    restoredToolWindowExists: true,
                    hasOpenSolution: false,
                    isDesignMode: true),
                "A restored Home window was left with placeholder data while the solution was still loading.");
            Assert(
                CppPilotCommands.ShouldOpenHomeOnStartup(
                    commandInvoked: false,
                    operationActive: false,
                    offerForVersion: false,
                    restoredToolWindowExists: true,
                    hasOpenSolution: false,
                    isDesignMode: false),
                "A restored Home window was not hydrated while a dump was open in the debugger.");
            Assert(
                !CppPilotCommands.ShouldOpenHomeOnStartup(
                    commandInvoked: false,
                    operationActive: false,
                    offerForVersion: true,
                    restoredToolWindowExists: false,
                    hasOpenSolution: true,
                    isDesignMode: false),
                "CppPilot would open a new Home window automatically while debugging.");
            Assert(
                !CppPilotCommands.ShouldOpenHomeOnStartup(
                    commandInvoked: false,
                    operationActive: false,
                    offerForVersion: true,
                    restoredToolWindowExists: false,
                    hasOpenSolution: false,
                    isDesignMode: true),
                "CppPilot would open a new Home window before a solution was available.");
            Assert(
                !CppPilotCommands.ShouldOpenHomeOnStartup(
                    commandInvoked: true,
                    operationActive: false,
                    offerForVersion: true,
                    restoredToolWindowExists: true,
                    hasOpenSolution: true,
                    isDesignMode: true),
                "Startup Home could overwrite a view explicitly requested by the user.");
        }

        private static void HomeCodexSettingsActionRemainsVisible()
        {
            var root = FindRepositoryRoot();
            var document = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            var button = document.Descendants()
                .Single(element => element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name"
                    && attribute.Value == "HomeAgentCliSettingsButton"));

            Assert(
                (button.Attribute("Style")?.Value ?? string.Empty)
                    .Contains("CppPilotButtonStyle")
                && button.Attribute("Visibility")?.Value != "Collapsed"
                && button.Attribute("Visibility")?.Value != "Hidden",
                "The Home CLI settings action must remain visible with the shared button style.");
            AssertEqual(
                "AI CLI Settings",
                button.Attribute("Content")?.Value ?? string.Empty,
                "The Home Codex settings action is not clearly labelled.");
            Assert(document.Descendants().Any(element =>
                    element.Attributes().Any(attribute =>
                        attribute.Name.LocalName == "Name"
                        && attribute.Value == "HomeProviderUsageRefreshButton")),
                "The Home page no longer exposes a Codex usage refresh action.");
        }

        private static void SharedVisualStylesRemainPackaged()
        {
            var root = FindRepositoryRoot();
            var styles = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotStyles.xaml"));
            var keys = styles.Descendants()
                .Attributes()
                .Where(attribute => attribute.Name.LocalName == "Key")
                .Select(attribute => attribute.Value)
                .ToArray();
            Assert(keys.Contains("CppPilotSharedButtonStyle")
                    && keys.Contains("CppPilotSharedPrimaryButtonStyle")
                    && keys.Contains("CppPilotCardStyle"),
                "The shared visual style contract is incomplete.");
            var secondaryStyle = styles.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Key"
                    && attribute.Value == "CppPilotSharedButtonStyle"));
            var secondaryBackground = secondaryStyle.Elements().Single(element =>
                element.Name.LocalName == "Setter"
                && (element.Attribute("Property")?.Value ?? string.Empty) == "Background");
            Assert(
                (secondaryBackground.Attribute("Value")?.Value ?? string.Empty)
                    .Contains("CommandBarGradientKey"),
                "Enabled secondary buttons no longer have a distinct themed surface.");

            var toolWindow = File.ReadAllText(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            Assert(toolWindow.Contains(
                    "BasedOn=\"{StaticResource CppPilotSharedButtonStyle}\""),
                "The tool-window buttons no longer inherit the shared secondary style.");

            foreach (var dialog in new[]
            {
                "AgentCliSettingsView.xaml",
                "CppPilotCloudView.xaml",
                "CodexSetupDialog.xaml"
            })
            {
                var xaml = File.ReadAllText(Path.Combine(root, "src", "CppPilot", dialog));
                Assert(xaml.Contains("CppPilotStyles.xaml"),
                    dialog + " no longer imports the shared visual styles.");
            }

            var vs2019Project = File.ReadAllText(Path.Combine(
                root,
                "src",
                "CppPilot.VS2019",
                "CppPilot.VS2019.csproj"));
            Assert(vs2019Project.Contains("CppPilotStyles.xaml"),
                "The VS2019 package does not compile the shared visual styles.");
            Assert(!vs2019Project.Contains("FixAllErrorsConfirmationDialog.xaml"),
                "The VS2019 package still compiles the removed Fix all confirmation dialog.");

            var toolWindowDocument = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            var resultDocument = toolWindowDocument.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name"
                    && attribute.Value == "ResultDocument"));
            AssertEqual("0", resultDocument.Attribute("BorderThickness")?.Value
                    ?? string.Empty,
                "The read-only result surface still exposes an interactive hover border.");
            // Review findings are framed as cards, so the surface around them has no frame.
            Assert(resultDocument.Parent?.Name.LocalName == "Border"
                    && resultDocument.Parent.Attribute("BorderThickness")?.Value == "0",
                "The result surface draws a frame around the finding cards.");
        }

        private static void SecondaryButtonStatesRemainVisuallyDistinct()
        {
            var root = FindRepositoryRoot();
            var styles = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotStyles.xaml"));
            var secondaryStyle = styles.Descendants().Single(element =>
                element.Name.LocalName == "Style"
                && element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Key"
                    && attribute.Value == "CppPilotSharedButtonStyle"));
            var disabledTrigger = secondaryStyle.Descendants().Single(element =>
                element.Name.LocalName == "Trigger"
                && (element.Attribute("Property")?.Value ?? string.Empty) == "IsEnabled"
                && (element.Attribute("Value")?.Value ?? string.Empty) == "False");
            var disabledOpacity = disabledTrigger.Elements().Single(element =>
                element.Name.LocalName == "Setter"
                && (element.Attribute("Property")?.Value ?? string.Empty) == "Opacity");
            var disabledForeground = disabledTrigger.Elements().Single(element =>
                element.Name.LocalName == "Setter"
                && (element.Attribute("Property")?.Value ?? string.Empty) == "Foreground");
            var primaryStyle = styles.Descendants().Single(element =>
                element.Name.LocalName == "Style"
                && element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Key"
                    && attribute.Value == "CppPilotSharedPrimaryButtonStyle"));

            var opacity = double.Parse(disabledOpacity.Attribute("Value")?.Value ?? "1",
                System.Globalization.CultureInfo.InvariantCulture);
            Assert(opacity >= 0.25 && opacity <= 0.6,
                "Disabled buttons must remain legible while looking clearly unavailable.");
            Assert((disabledForeground.Attribute("Value")?.Value ?? string.Empty)
                    .Contains("GrayTextKey"),
                "Disabled buttons no longer use the Visual Studio disabled-text color.");
            Assert((primaryStyle.Attribute("BasedOn")?.Value ?? string.Empty)
                    .Contains("CppPilotSharedButtonStyle"),
                "Primary and secondary buttons no longer share interaction behavior.");
            // Gray text on the faded accent color was unreadable in Visual Studio 2019 Dark.
            var disabledPrimary = primaryStyle.Descendants().SingleOrDefault(element =>
                element.Name.LocalName == "Trigger"
                && (element.Attribute("Property")?.Value ?? string.Empty) == "IsEnabled"
                && (element.Attribute("Value")?.Value ?? string.Empty) == "False");
            Assert(disabledPrimary != null && disabledPrimary.Elements().Any(element =>
                    (element.Attribute("Property")?.Value ?? string.Empty) == "Background"
                    && (element.Attribute("Value")?.Value ?? string.Empty).Contains("CommandBarGradientKey")),
                "A disabled primary button keeps the accent color behind its gray text.");
        }

        private static void PersistentHomeNavigationRemainsAvailable()
        {
            var root = FindRepositoryRoot();
            var xaml = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            var namedElements = xaml.Descendants()
                .SelectMany(element => element.Attributes())
                .Where(attribute => attribute.Name.LocalName == "Name")
                .Select(attribute => attribute.Value)
                .ToArray();
            Assert(namedElements.Contains("OperationHomeButton"),
                "Operation views no longer expose persistent Home navigation.");
            Assert(namedElements.Contains("HomeVersionText"),
                "CppPilot Home no longer displays the installed version.");

            var orchestration = ReadCommandSource(root);
            Assert(orchestration.Contains("HomeRequested = OpenHomeAsync"),
                "The persistent Home action is not connected to the package orchestration.");
        }

        private static void ResponsiveActionLayoutRemainsCompact()
        {
            var root = FindRepositoryRoot();
            var xaml = XDocument.Load(Path.Combine(
                root,
                "src",
                "CppPilot",
                "CppPilotToolWindowControl.xaml"));
            XElement Find(string name) => xaml.Descendants().Single(element =>
                element.Attributes().Any(attribute =>
                    attribute.Name.LocalName == "Name" && attribute.Value == name));

            foreach (var action in new[]
            {
                "CopyButton",
                "ReviewAgentChangesButton",
                "UndoAgentChangesButton"
            })
            {
                Assert(Find(action).Ancestors().Any(element => element.Name.LocalName == "Popup"),
                    action + " should remain in the secondary action menu.");
            }

            Assert(!Find("FixBuildErrorsButton").Ancestors()
                    .Any(element => element.Name.LocalName == "Popup"),
                "The primary build-fix action was moved out of the main action bar.");
            var pageScrollViewer = Find("PageScrollViewer");
            AssertEqual(
                "Auto",
                pageScrollViewer.Attribute("VerticalScrollBarVisibility")?.Value
                    ?? string.Empty,
                "The operation page no longer owns the vertical scrollbar.");
            var errorList = Find("ErrorSelectionList");
            var nearestScrollViewer = errorList.Ancestors().First(element =>
                element.Name.LocalName == "ScrollViewer");
            Assert(ReferenceEquals(nearestScrollViewer, pageScrollViewer),
                "The error list still uses a nested scrollbar instead of the whole page.");
            var pageContent = pageScrollViewer.Elements().Single(element =>
                element.Name.LocalName == "Grid");
            AssertEqual("0,0,14,0", pageContent.Attribute("Margin")?.Value
                    ?? string.Empty,
                "The page borders can be covered by Visual Studio's overlay scrollbar.");
            AssertEqual("0,8,8,8", Find("ActionBar").Attribute("Margin")?.Value
                    ?? string.Empty,
                "The lower action bar can touch or overflow the tool-window edge.");
            Assert(Find("NewChatButton").Ancestors().Any(element =>
                    element.Attributes().Any(attribute =>
                        attribute.Name.LocalName == "Name"
                        && attribute.Value == "ChatHistoryPanel")),
                "New Chat should remain outside the narrow composer action row.");
            foreach (var action in new[]
            {
                "HomeCheckBuildButton",
                "HomeReviewButton",
                "HomeChatButton"
            })
            {
                AssertEqual(
                    "Right",
                    Find(action).Attribute("HorizontalAlignment")?.Value ?? string.Empty,
                    action + " is no longer stacked for narrow Home layouts.");
            }
        }

        private static void HomeChatDoesNotRequireGit()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                control.ShowHome(
                    "NonGitSolution",
                    "Not a Git workspace",
                    hasSolution: true,
                    hasGitWorkspace: false,
                    hasSelectedProject: false);

                Assert(control.HomeChatButton.IsEnabled,
                    "Codex Chat was disabled for a solution outside Git.");
                Assert(!control.HomeReviewButton.IsEnabled,
                    "Git review was enabled outside a Git workspace.");
            });
        }

        private static void HomeActionsFollowContextAndOperationState()
        {
            RunOnStaThread(() =>
            {
                var control = new CppPilotToolWindowControl();
                control.ShowHome(
                    "CppPilot",
                    "main",
                    hasSolution: true,
                    hasGitWorkspace: true,
                    hasSelectedProject: true);
                control.UpdateHomeProviderUsage("Usage available");

                Assert(control.HomeCheckBuildButton.IsEnabled
                        && control.HomeReviewButton.IsEnabled
                        && control.HomeBuildProjectButton.IsEnabled
                        && control.HomeAgentCliSettingsButton.IsEnabled
                        && control.HomeProviderUsageRefreshButton.IsEnabled,
                    "CppPilot Home did not enable actions supported by the current context.");

                control.SetOperationActive(true);
                Assert(!control.HomeCheckBuildButton.IsEnabled
                        && !control.HomeReviewButton.IsEnabled
                        && !control.HomeBuildProjectButton.IsEnabled
                        && !control.HomeAgentCliSettingsButton.IsEnabled
                        && !control.HomeProviderUsageRefreshButton.IsEnabled,
                    "CppPilot Home left an action enabled during a running operation.");

                control.SetOperationActive(false);
                Assert(control.HomeCheckBuildButton.IsEnabled
                        && control.HomeReviewButton.IsEnabled
                        && control.HomeBuildProjectButton.IsEnabled
                        && control.HomeAgentCliSettingsButton.IsEnabled
                        && control.HomeProviderUsageRefreshButton.IsEnabled,
                    "CppPilot Home did not restore context-aware actions after completion.");
            });
        }
    }
}
