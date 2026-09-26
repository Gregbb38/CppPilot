using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CppPilot
{
    internal sealed class AgentPermissionDetailsWindow : Window
    {
        private readonly TextBox detailsBox;

        public AgentPermissionDetailsWindow()
        {
            Title = CppPilotLocalizer.Text("CppPilot permission details");
            Width = 820;
            Height = 560;
            MinWidth = 520;
            MinHeight = 320;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            detailsBox = new TextBox
            {
                IsReadOnly = true,
                AcceptsReturn = true,
                AcceptsTab = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas"),
                Margin = new Thickness(12),
                Padding = new Thickness(10)
            };
            Content = detailsBox;
        }

        public void UpdateContent(
            AgentPermissionRequest? current,
            IReadOnlyList<AgentPermissionHistoryEntry> history)
        {
            detailsBox.Text = FormatContent(current, history);
            detailsBox.ScrollToHome();
        }

        internal static string FormatContent(
            AgentPermissionRequest? current,
            IReadOnlyList<AgentPermissionHistoryEntry>? history)
        {
            var text = new StringBuilder();
            if (current != null)
            {
                AppendRequest(text, CppPilotLocalizer.Text("Current request"), current);
            }

            text.AppendLine(CppPilotLocalizer.Text("Permission history (memory only)"));
            text.AppendLine(new string('-', 48));
            var entries = history ?? Array.Empty<AgentPermissionHistoryEntry>();
            if (entries.Count == 0)
            {
                text.AppendLine(CppPilotLocalizer.Text("No permission decision yet."));
            }
            else
            {
                foreach (var entry in entries.Reverse())
                {
                    text.Append('[').Append(entry.FormatTimestamp()).Append("] ")
                        .AppendLine(DecisionLabel(entry.Decision));
                    AppendRequest(text, null, entry.Request);
                }
            }
            return text.ToString().TrimEnd();
        }

        private static void AppendRequest(
            StringBuilder text,
            string? heading,
            AgentPermissionRequest request)
        {
            if (!string.IsNullOrWhiteSpace(heading))
            {
                text.AppendLine(heading);
                text.AppendLine(new string('-', 48));
            }
            text.Append(CppPilotLocalizer.Text("Provider")).Append(": ")
                .AppendLine(request.Provider);
            text.Append(CppPilotLocalizer.Text("Action")).Append(": ")
                .AppendLine(CppPilotLocalizer.Text(request.Action));
            if (!string.IsNullOrWhiteSpace(request.WorkingDirectory))
            {
                text.Append(CppPilotLocalizer.Text("Working directory")).Append(": ")
                    .AppendLine(request.WorkingDirectory);
            }
            if (!string.IsNullOrWhiteSpace(request.Reason))
            {
                text.Append(CppPilotLocalizer.Text("Reason")).Append(": ")
                    .AppendLine(request.Reason);
            }
            text.Append(CppPilotLocalizer.Text("Exact request")).AppendLine(":");
            text.AppendLine(request.Details);
            text.AppendLine();
        }

        private static string DecisionLabel(AgentPermissionDecision decision)
        {
            switch (decision)
            {
                case AgentPermissionDecision.AllowOnce:
                    return CppPilotLocalizer.Text("Allowed once");
                case AgentPermissionDecision.AllowForOperation:
                    return CppPilotLocalizer.Text("Allowed until the request ended");
                case AgentPermissionDecision.AlwaysAllowForProject:
                    return CppPilotLocalizer.Text("Always allowed for this project");
                default:
                    return CppPilotLocalizer.Text("Denied");
            }
        }
    }
}
