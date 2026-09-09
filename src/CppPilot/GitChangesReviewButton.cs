using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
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
                InstallInVisualTree(mainWindow);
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

        private static void InstallInVisualTree(DependencyObject root)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (root is UserControl view
                && IsPendingChangesViewType(view.GetType().FullName))
            {
                TryInstall(view);
            }

            var childCount = VisualTreeHelper.GetChildrenCount(root);
            for (var index = 0; index < childCount; index++)
            {
                InstallInVisualTree(VisualTreeHelper.GetChild(root, index));
            }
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
            var button = new Button
            {
                Name = ReviewButtonName,
                Content = label,
                ToolTip = CppPilotLocalizer.Text(
                    "Review staged, unstaged, and untracked Git changes with repository context."),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 6, 0, 0),
                MinHeight = 28,
                Padding = new Thickness(10, 4, 10, 4),
                IsEnabled = IsReviewAvailable()
            };
            AutomationProperties.SetName(button, label);
            button.SetResourceReference(
                Control.BackgroundProperty,
                VsBrushes.CommandBarGradientKey);
            button.SetResourceReference(
                Control.ForegroundProperty,
                VsBrushes.CommandBarTextActiveKey);
            button.SetResourceReference(
                Control.BorderBrushProperty,
                VsBrushes.CommandBarBorderKey);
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
