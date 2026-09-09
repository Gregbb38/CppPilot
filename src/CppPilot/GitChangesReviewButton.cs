using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CppPilot
{
    internal static class GitChangesReviewButton
    {
        internal const string PendingChangesViewTypeName =
            "Microsoft.TeamFoundation.Git.Provider.PendingChanges.GitPendingChangesPageView";
        internal const string CommitAreaName = "commentAreaBorder";
        internal const string ReviewButtonName = "CppPilotReviewCurrentChangesButton";
        internal const int VisualTreeNodesPerIdlePass = 64;

        private static Func<Task>? reviewRequested;
        private static Func<bool>? reviewAvailable;
        private static bool initialized;
        private static readonly DependencyProperty ReviewButtonInstalledProperty =
            DependencyProperty.RegisterAttached(
                "ReviewButtonInstalled",
                typeof(bool),
                typeof(GitChangesReviewButton),
                new PropertyMetadata(false));

        internal static void Initialize(
            Func<Task> onReviewRequested,
            Func<bool> isReviewAvailable)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            reviewRequested = onReviewRequested
                ?? throw new ArgumentNullException(nameof(onReviewRequested));
            reviewAvailable = isReviewAvailable
                ?? throw new ArgumentNullException(nameof(isReviewAvailable));

            if (!initialized)
            {
                EventManager.RegisterClassHandler(
                    typeof(UserControl),
                    FrameworkElement.LoadedEvent,
                    new RoutedEventHandler(OnUserControlLoaded),
                    handledEventsToo: true);
                initialized = true;
            }

            // The Git Changes page can already be open when CppPilot is loaded.
            var mainWindow = Application.Current?.MainWindow;
            if (mainWindow != null)
            {
                ScheduleInstallInVisualTree(mainWindow);
            }
        }

        internal static bool IsPendingChangesViewType(string? fullName)
        {
            return string.Equals(
                fullName,
                PendingChangesViewTypeName,
                StringComparison.Ordinal);
        }

        private static void OnUserControlLoaded(object sender, RoutedEventArgs eventArgs)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (sender is UserControl view
                && IsPendingChangesViewType(view.GetType().FullName))
            {
                TryInstall(view);
            }
        }

        [SuppressMessage(
            "Usage",
            "VSTHRD001:Avoid legacy thread switching APIs",
            Justification = "Dispatcher.BeginInvoke deliberately time-slices WPF traversal at ApplicationIdle priority.")]
        private static void ScheduleInstallInVisualTree(DependencyObject root)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var pendingNodes = new Queue<DependencyObject>();
            pendingNodes.Enqueue(root);

            void ProcessNextPass()
            {
                if (ProcessVisualTreeBatch(
                        pendingNodes,
                        VisualTreeNodesPerIdlePass,
                        out var installed)
                    && !installed)
                {
                    _ = root.Dispatcher.BeginInvoke(
                        new Action(ProcessNextPass),
                        DispatcherPriority.ApplicationIdle);
                }
            }

            _ = root.Dispatcher.BeginInvoke(
                new Action(ProcessNextPass),
                DispatcherPriority.ApplicationIdle);
        }

        internal static bool ProcessVisualTreeBatch(
            Queue<DependencyObject> pendingNodes,
            int maximumNodes,
            out bool installed)
        {
            installed = false;
            if (pendingNodes == null)
            {
                throw new ArgumentNullException(nameof(pendingNodes));
            }

            if (pendingNodes.Count == 0)
            {
                return false;
            }

            pendingNodes.Peek().Dispatcher.VerifyAccess();
            var processed = 0;
            while (pendingNodes.Count > 0 && processed < Math.Max(1, maximumNodes))
            {
                var current = pendingNodes.Dequeue();
                processed++;
                if (current is UserControl view
                    && IsPendingChangesViewType(view.GetType().FullName)
                    && (IsInstalled(view) || TryInstall(view)))
                {
                    installed = true;
                    return false;
                }

                try
                {
                    var childCount = VisualTreeHelper.GetChildrenCount(current);
                    for (var index = 0; index < childCount; index++)
                    {
                        pendingNodes.Enqueue(VisualTreeHelper.GetChild(current, index));
                    }
                }
                catch (InvalidOperationException)
                {
                    // Visual Studio can replace tool-window content while an idle pass runs.
                }
                catch (ArgumentException)
                {
                    // A detached WPF node is no longer relevant to discovery.
                }
            }

            return pendingNodes.Count > 0;
        }

        private static bool IsInstalled(UserControl view)
        {
            return view.FindName(CommitAreaName) is Border commitArea
                && (bool)commitArea.GetValue(ReviewButtonInstalledProperty);
        }

        internal static bool TryInstall(UserControl view)
        {
            view.Dispatcher.VerifyAccess();
            if (!(view.FindName(CommitAreaName) is Border commitArea)
                || (bool)commitArea.GetValue(ReviewButtonInstalledProperty)
                || commitArea.Child == null)
            {
                return false;
            }

            var existingContent = commitArea.Child;
            commitArea.Child = null;

            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition
            {
                Height = new GridLength(1, GridUnitType.Star)
            });
            layout.RowDefinitions.Add(new RowDefinition
            {
                Height = GridLength.Auto
            });
            Grid.SetRow(existingContent, 0);
            layout.Children.Add(existingContent);

            var button = CreateButton();
            Grid.SetRow(button, 1);
            layout.Children.Add(button);
            commitArea.Child = layout;
            commitArea.SetValue(ReviewButtonInstalledProperty, true);
            return true;
        }

        private static Button CreateButton()
        {
            var label = CppPilotLocalizer.Text("Review with CppPilot");
            var labelText = new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center
            };
            var accent = new Border
            {
                Width = 3,
                Height = 14,
                Margin = new Thickness(0, 0, 8, 0),
                CornerRadius = new CornerRadius(1.5)
            };
            accent.SetResourceReference(
                Border.BackgroundProperty,
                VsBrushes.HighlightKey);
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(accent);
            content.Children.Add(labelText);
            var chrome = new Border
            {
                Child = content,
                CornerRadius = new CornerRadius(3),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4, 10, 4)
            };
            var button = new Button
            {
                Name = ReviewButtonName,
                Content = chrome,
                ToolTip = CppPilotLocalizer.Text(
                    "Review staged, unstaged, and untracked Git changes with repository context."),
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 7, 0, 2),
                MinHeight = 28,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                IsEnabled = IsReviewAvailable()
            };
            AutomationProperties.SetName(button, label);
            ApplyButtonVisualState(button, chrome, isPressed: false);
            button.MouseEnter += (_, __) =>
                ApplyButtonVisualState(button, chrome, isPressed: false);
            button.MouseLeave += (_, __) =>
                ApplyButtonVisualState(button, chrome, isPressed: false);
            button.PreviewMouseLeftButtonDown += (_, __) =>
                ApplyButtonVisualState(button, chrome, isPressed: true);
            button.PreviewMouseLeftButtonUp += (_, __) =>
                ApplyButtonVisualState(button, chrome, isPressed: false);
            button.IsEnabledChanged += (_, __) =>
                ApplyButtonVisualState(button, chrome, isPressed: false);
            button.Click += OnReviewButtonClick;
            button.IsVisibleChanged += (_, __) =>
            {
                if (button.IsVisible)
                {
                    button.IsEnabled = IsReviewAvailable();
                }
            };
            return button;
        }

        private static void ApplyButtonVisualState(
            Button button,
            Border chrome,
            bool isPressed)
        {
            if (!button.IsEnabled)
            {
                button.Opacity = 0.45;
                button.Cursor = System.Windows.Input.Cursors.Arrow;
                button.SetResourceReference(
                    Control.ForegroundProperty,
                    VsBrushes.GrayTextKey);
                chrome.SetResourceReference(
                    Border.BackgroundProperty,
                    VsBrushes.CommandBarGradientKey);
                chrome.SetResourceReference(
                    Border.BorderBrushProperty,
                    VsBrushes.CommandBarBorderKey);
                return;
            }

            button.Opacity = 1;
            button.Cursor = System.Windows.Input.Cursors.Hand;
            button.SetResourceReference(
                Control.ForegroundProperty,
                button.IsMouseOver
                    ? VsBrushes.CommandBarTextHoverKey
                    : VsBrushes.CommandBarTextActiveKey);
            chrome.SetResourceReference(
                Border.BackgroundProperty,
                isPressed
                    ? VsBrushes.CommandBarMouseDownBackgroundGradientKey
                    : button.IsMouseOver
                        ? VsBrushes.CommandBarMouseOverBackgroundGradientKey
                        : VsBrushes.CommandBarGradientKey);
            chrome.SetResourceReference(
                Border.BorderBrushProperty,
                button.IsKeyboardFocused
                    ? VsBrushes.HighlightKey
                    : VsBrushes.CommandBarBorderKey);
        }

        // WPF requires a void event handler. All exceptions are contained below.
#pragma warning disable VSTHRD100
        private static async void OnReviewButtonClick(object sender, RoutedEventArgs eventArgs)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (!(sender is Button button)
                || reviewRequested == null
                || !IsReviewAvailable())
            {
                return;
            }

            button.IsEnabled = false;
            try
            {
                if (reviewRequested != null)
                {
                    await reviewRequested();
                }
            }
            catch (Exception exception)
            {
                CppPilotLog.Error(
                    "The Git Changes review action failed before the review workflow started.",
                    exception);
            }
            finally
            {
                button.IsEnabled = IsReviewAvailable();
            }
        }
#pragma warning restore VSTHRD100

        private static bool IsReviewAvailable()
        {
            try
            {
                return reviewAvailable?.Invoke() == true;
            }
            catch (Exception exception)
            {
                CppPilotLog.Error(
                    "CppPilot could not determine Git review availability.",
                    exception);
                return false;
            }
        }
    }
}
