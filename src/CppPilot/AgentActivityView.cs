using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.VisualStudio.Shell;

namespace CppPilot
{
    // Presentation only: CLI progress and diagnostic logs keep their original text.
    internal static class AgentActivityView
    {
        // Plain progress lines of the AI CLIs, shown in the CppPilot language.
        internal static string LocalizeLine(string line)
        {
            const string codexModel = "Codex model: ";
            const string claudeModel = "Claude model: ";
            if (line.StartsWith(codexModel, StringComparison.Ordinal))
            {
                return CppPilotLocalizer.Format("Codex model: {0}", line.Substring(codexModel.Length));
            }

            if (line.StartsWith(claudeModel, StringComparison.Ordinal))
            {
                return CppPilotLocalizer.Format("Claude model: {0}", line.Substring(claudeModel.Length));
            }

            switch (line)
            {
                case "Starting Codex...": return CppPilotLocalizer.Text("Starting Codex...");
                case "Starting Claude...": return CppPilotLocalizer.Text("Starting Claude...");
                default: return line;
            }
        }

        internal static Block? Create(string line)
        {
            var codex = line.StartsWith("Codex is ", StringComparison.Ordinal);
            var claude = line.StartsWith("Claude is using ", StringComparison.Ordinal);
            if (!codex && !claude)
            {
                return null;
            }

            var separator = line.IndexOf(": ", StringComparison.Ordinal);
            var description = separator < 0 ? line : line.Substring(0, separator);
            var detail = separator < 0 ? string.Empty : line.Substring(separator + 2);
            var title = codex ? DescribeCodex(description) : DescribeClaude(description);
            var provider = codex ? "Codex" : "Claude";

            var header = new DockPanel { LastChildFill = true };
            var providerText = new TextBlock
            {
                Text = provider,
                Opacity = 0.7,
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(providerText, Dock.Right);
            header.Children.Add(providerText);
            var summary = new StackPanel();
            summary.Children.Add(new TextBlock
            {
                Text = CppPilotLocalizer.Text(title),
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            // Context extraction must stay cheap even for an oversized progress event.
            var files = CodexCli.GetCommandFileNames(
                detail.Length > 512 ? detail.Substring(0, 512) : detail);
            var context = files.Count > 0
                ? string.Join(", ", files)
                : claude && title == "Use tool"
                    ? description.Substring("Claude is using ".Length).TrimEnd('.')
                    : string.Empty;
            if (context.Length > 0)
            {
                summary.Children.Add(new TextBlock
                {
                    Text = context,
                    FontSize = 11,
                    Opacity = 0.75,
                    Margin = new Thickness(0, 3, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            header.Children.Add(summary);

            var details = new TextBox
            {
                Text = detail.Length == 0 ? description : detail,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Padding = new Thickness(10),
                Margin = new Thickness(0, 10, 0, 0),
                MaxHeight = 180,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                BorderThickness = new Thickness(1)
            };
            details.SetResourceReference(Control.BackgroundProperty, VsBrushes.WindowKey);
            details.SetResourceReference(Control.ForegroundProperty, VsBrushes.WindowTextKey);
            details.SetResourceReference(Control.BorderBrushProperty, VsBrushes.ControlOutlineKey);
            details.SetResourceReference(TextBox.CaretBrushProperty, VsBrushes.WindowTextKey);
            AutomationProperties.SetName(details, CppPilotLocalizer.Text("Activity details"));

            var expander = new Expander
            {
                Header = header,
                Content = details,
                IsExpanded = false,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            expander.SetResourceReference(Control.ForegroundProperty, VsBrushes.WindowTextKey);
            expander.SetResourceReference(FrameworkElement.StyleProperty, "CppPilotActivityExpanderStyle");
            AutomationProperties.SetName(expander, provider + ": " + CppPilotLocalizer.Text(title));
            var card = new Border
            {
                Child = expander,
                Padding = new Thickness(10),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1)
            };
            card.SetResourceReference(Border.BackgroundProperty, VsBrushes.ButtonFaceKey);
            card.SetResourceReference(Border.BorderBrushProperty, VsBrushes.ControlOutlineKey);
            return new BlockUIContainer(card) { Margin = new Thickness(0, 4, 0, 4) };
        }

        private static string DescribeCodex(string description)
        {
            if (description.IndexOf("Git", StringComparison.Ordinal) >= 0)
                return "Review Git changes";
            if (description.IndexOf("validat", StringComparison.Ordinal) >= 0)
                return "Run validation";
            if (description.IndexOf("searching", StringComparison.Ordinal) >= 0
                || description.IndexOf("locating", StringComparison.Ordinal) >= 0)
                return "Search files";
            if (description.IndexOf("reading", StringComparison.Ordinal) >= 0
                || description.IndexOf("inspecting ", StringComparison.Ordinal) >= 0
                    && description.IndexOf("workspace", StringComparison.Ordinal) < 0)
                return "Read files";
            return "Inspect workspace";
        }

        private static string DescribeClaude(string description)
        {
            var tool = description.Substring("Claude is using ".Length).TrimEnd('.');
            switch (tool)
            {
                case "Bash": return "Run command";
                case "Read": return "Read files";
                case "Grep":
                case "Glob": return "Search files";
                case "Write":
                case "Edit":
                case "MultiEdit": return "Update files";
                default: return "Use tool";
            }
        }
    }
}
