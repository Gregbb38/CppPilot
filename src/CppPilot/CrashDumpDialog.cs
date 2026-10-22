using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.VisualStudio.Shell;

namespace CppPilot
{
    // Chooses a crash dump and the folders that hold its symbols.
    internal sealed class CrashDumpDialog : Window
    {
        private readonly TextBox dumpPathBox;
        private readonly TextBox symbolFoldersBox;
        private readonly TextBlock errorText;
        private readonly Func<string?> browseFolder;

        internal CrashDumpDialog(string? dumpPath, IEnumerable<string> symbolFolders, Func<string?> browseFolder)
        {
            this.browseFolder = browseFolder;
            Title = CppPilotLocalizer.Text("Analyze Crash Dump");
            Width = 640;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            // The same Visual Studio theme colors and CppPilot styles as the XAML dialogs.
            var assembly = typeof(CrashDumpDialog).Assembly.GetName().Name;
            Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("/" + assembly + ";component/CppPilotStyles.xaml", UriKind.Relative)
            });
            SetResourceReference(BackgroundProperty, VsBrushes.WindowKey);
            SetResourceReference(ForegroundProperty, VsBrushes.WindowTextKey);

            dumpPathBox = new TextBox { Text = dumpPath ?? string.Empty, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(4) };
            ApplyTheme(dumpPathBox);
            AutomationProperties.SetAutomationId(dumpPathBox, "DumpPathTextBox");
            AutomationProperties.SetName(dumpPathBox, CppPilotLocalizer.Text("Crash dump file"));
            var browseDump = CreateButton("Browse...", "BrowseDumpButton", BrowseDump);

            symbolFoldersBox = new TextBox
            {
                Text = string.Join(Environment.NewLine, symbolFolders),
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Height = 96,
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(4)
            };
            ApplyTheme(symbolFoldersBox);
            AutomationProperties.SetAutomationId(symbolFoldersBox, "SymbolFoldersTextBox");
            AutomationProperties.SetName(symbolFoldersBox, CppPilotLocalizer.Text("Symbol folders"));
            var addFolder = CreateButton("Add folder...", "AddSymbolFolderButton", AddFolder);

            errorText = new TextBlock
            {
                // Readable on the light and the dark themes.
                Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0x4F, 0x4F)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0),
                Visibility = Visibility.Collapsed
            };
            AutomationProperties.SetAutomationId(errorText, "DumpErrorText");

            var analyze = CreateButton("Analyze", "AnalyzeDumpButton", Analyze);
            analyze.IsDefault = true;
            analyze.SetResourceReference(StyleProperty, "CppPilotSharedPrimaryButtonStyle");
            var cancel = CreateButton("Cancel", "CancelDumpButton", () => DialogResult = false);
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(8, 0, 0, 0);

            var layout = new StackPanel { Margin = new Thickness(16) };
            layout.Children.Add(Label("Crash dump file"));
            layout.Children.Add(Row(dumpPathBox, browseDump));
            layout.Children.Add(Label("Symbol folders (one per line)", top: 14));
            layout.Children.Add(Row(symbolFoldersBox, addFolder));
            layout.Children.Add(new TextBlock
            {
                Text = CppPilotLocalizer.Text(
                    "Use the folders that contain the .pdb files of the program and its DLLs. CppPilot adds them to the debugger symbol path until debugging stops."),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            });
            ((TextBlock)layout.Children[layout.Children.Count - 1]).SetResourceReference(StyleProperty, "CppPilotMutedTextStyle");
            layout.Children.Add(errorText);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            buttons.Children.Add(analyze);
            buttons.Children.Add(cancel);
            layout.Children.Add(buttons);
            Content = layout;
        }

        internal CrashDumpRequest? Request { get; private set; }

        private static TextBlock Label(string text, double top = 0)
        {
            return new TextBlock { Text = CppPilotLocalizer.Text(text), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, top, 0, 6) };
        }

        private static Button CreateButton(string text, string automationId, Action click)
        {
            var button = new Button { Content = CppPilotLocalizer.Text(text), MinWidth = 104, Padding = new Thickness(10, 4, 10, 4), VerticalAlignment = VerticalAlignment.Top };
            button.SetResourceReference(StyleProperty, "CppPilotSharedButtonStyle");
            AutomationProperties.SetAutomationId(button, automationId);
            button.Click += (_, __) => click();
            return button;
        }

        private static void ApplyTheme(TextBox box)
        {
            box.SetResourceReference(BackgroundProperty, VsBrushes.WindowKey);
            box.SetResourceReference(ForegroundProperty, VsBrushes.WindowTextKey);
            box.SetResourceReference(BorderBrushProperty, VsBrushes.ControlOutlineKey);
            box.SetResourceReference(TextBox.CaretBrushProperty, VsBrushes.WindowTextKey);
        }

        private static Grid Row(UIElement input, UIElement button)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(input, 0);
            Grid.SetColumn(button, 1);
            row.Children.Add(input);
            row.Children.Add(button);
            return row;
        }

        private void BrowseDump()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = CppPilotLocalizer.Text("Choose a crash dump"),
                Filter = CppPilotLocalizer.Text("Crash dumps") + " (*.dmp;*.mdmp;*.hdmp)|*.dmp;*.mdmp;*.hdmp|"
                    + CppPilotLocalizer.Text("All files") + " (*.*)|*.*",
                CheckFileExists = true
            };
            if (File.Exists(dumpPathBox.Text))
            {
                dialog.InitialDirectory = Path.GetDirectoryName(dumpPathBox.Text);
            }
            if (dialog.ShowDialog(this) == true)
            {
                dumpPathBox.Text = dialog.FileName;
                // The program's symbols often sit next to the dump.
                if (symbolFoldersBox.Text.Trim().Length == 0)
                {
                    symbolFoldersBox.Text = Path.GetDirectoryName(dialog.FileName);
                }
            }
        }

        private void AddFolder()
        {
            var folder = browseFolder();
            if (string.IsNullOrWhiteSpace(folder))
            {
                return;
            }
            var folders = CrashDumpRequest.SplitFolders(symbolFoldersBox.Text).Concat(new[] { folder! });
            symbolFoldersBox.Text = string.Join(Environment.NewLine, CrashDumpRequest.SplitFolders(string.Join(";", folders)));
        }

        private void Analyze()
        {
            var request = new CrashDumpRequest(
                dumpPathBox.Text.Trim().Trim('"'),
                CrashDumpRequest.SplitFolders(symbolFoldersBox.Text));
            var error = request.Validate(File.Exists, Directory.Exists);
            if (error != null)
            {
                errorText.Text = CrashDumpRequest.Localize(error);
                errorText.Visibility = Visibility.Visible;
                return;
            }
            Request = request;
            DialogResult = true;
        }
    }
}
