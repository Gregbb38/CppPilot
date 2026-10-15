using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace CppPilot.ManualScenarios
{
    // Finds the DTE object of a Visual Studio process and keeps COM calls working while it is busy.
    public static class VisualStudioAutomation
    {
        [DllImport("ole32.dll")]
        private static extern int GetRunningObjectTable(int reserved, out IRunningObjectTable table);

        [DllImport("ole32.dll")]
        private static extern int CreateBindCtx(int reserved, out IBindCtx context);

        // Clicking a button that opens a modal dialog blocks until the dialog closes; click on a
        // worker thread so the script can drive the dialog.
        public static void InvokeLater(System.Windows.Automation.AutomationElement element)
        {
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    ((System.Windows.Automation.InvokePattern)element.GetCurrentPattern(
                        System.Windows.Automation.InvokePattern.Pattern)).Invoke();
                }
                catch (Exception)
                {
                    // The dialog result is checked by the caller.
                }
            });
        }

        public static object FindDte(int processId)
        {
            IRunningObjectTable table;
            IBindCtx context;
            if (GetRunningObjectTable(0, out table) != 0 || CreateBindCtx(0, out context) != 0)
            {
                return null;
            }

            IEnumMoniker monikers;
            table.EnumRunning(out monikers);
            var current = new IMoniker[1];
            while (monikers.Next(1, current, IntPtr.Zero) == 0)
            {
                string name;
                current[0].GetDisplayName(context, null, out name);
                if (name.StartsWith("!VisualStudio.DTE.", StringComparison.Ordinal)
                    && name.EndsWith(":" + processId, StringComparison.Ordinal))
                {
                    object dte;
                    table.GetObject(current[0], out dte);
                    return dte;
                }
            }

            return null;
        }
    }

    [ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IOleMessageFilter
    {
        [PreserveSig] int HandleInComingCall(int callType, IntPtr caller, int tickCount, IntPtr interfaceInfo);
        [PreserveSig] int RetryRejectedCall(IntPtr callee, int tickCount, int rejectType);
        [PreserveSig] int MessagePending(IntPtr callee, int tickCount, int pendingType);
    }

    // Visual Studio rejects COM calls while it is busy; retry them instead of failing the scenario.
    public sealed class RetryMessageFilter : IOleMessageFilter
    {
        [DllImport("ole32.dll")]
        private static extern int CoRegisterMessageFilter(IOleMessageFilter filter, out IOleMessageFilter previous);

        public static void Register()
        {
            IOleMessageFilter previous;
            CoRegisterMessageFilter(new RetryMessageFilter(), out previous);
        }

        public static void Revoke()
        {
            IOleMessageFilter previous;
            CoRegisterMessageFilter(null, out previous);
        }

        int IOleMessageFilter.HandleInComingCall(int callType, IntPtr caller, int tickCount, IntPtr interfaceInfo)
        {
            return 0;
        }

        int IOleMessageFilter.RetryRejectedCall(IntPtr callee, int tickCount, int rejectType)
        {
            // SERVERCALL_RETRYLATER: retry after 200 ms for up to two minutes.
            return rejectType == 2 && tickCount < 120000 ? 200 : -1;
        }

        int IOleMessageFilter.MessagePending(IntPtr callee, int tickCount, int pendingType)
        {
            return 2;
        }
    }
}
