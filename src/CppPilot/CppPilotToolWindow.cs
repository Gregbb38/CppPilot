using System;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Shell;

namespace CppPilot
{
    [Guid("4ddd15f7-79de-46a3-861d-cd45e18a5dd6")]
    public sealed class CppPilotToolWindow : ToolWindowPane
    {
        public CppPilotToolWindow()
            : base(null)
        {
            Caption = "CppPilot";
            Control = new CppPilotToolWindowControl();
            Content = Control;
        }

        public CppPilotToolWindowControl Control { get; }
    }
}
