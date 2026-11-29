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

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int length);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDlgItem(IntPtr dialog, int controlId);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr parameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int length);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        // UI Automation then reports physical pixels, the coordinates of a screen capture.
        public static void EnableDpiAwareness()
        {
            SetProcessDPIAware();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out NativeRect value, int size);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);

        // Restores the window at the top left of the screen with the given size, in front.
        public static void PrepareWindow(IntPtr window, int width, int height)
        {
            const int restore = 9; // SW_RESTORE
            const uint showWindow = 0x0040; // SWP_SHOWWINDOW
            ShowWindow(window, restore);
            SetWindowPos(window, IntPtr.Zero, 0, 0, width, height, showWindow);
            SetForegroundWindow(window);
        }

        // Moves a window, for example a floating tool window, without changing its z-order.
        public static void PlaceWindow(IntPtr window, int x, int y, int width, int height)
        {
            const uint noZOrder = 0x0004; // SWP_NOZORDER
            const uint showWindow = 0x0040; // SWP_SHOWWINDOW
            SetWindowPos(window, IntPtr.Zero, x, y, width, height, noZOrder | showWindow);
        }

        public static void BringToFront(IntPtr window)
        {
            SetForegroundWindow(window);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        // The process that owns the window receiving keyboard input.
        public static int GetForegroundProcessId()
        {
            uint processId;
            GetWindowThreadProcessId(GetForegroundWindow(), out processId);
            return (int)processId;
        }

        // Saves the visible part of a window as PNG. The extended frame bounds leave out the
        // invisible resize borders that GetWindowRect includes on Windows 10 and later.
        public static void CaptureWindow(IntPtr window, string path)
        {
            CaptureWindowWithoutBand(window, path, 0, 0);
        }

        // Same, leaving out the horizontal band between two screen rows, for example a block
        // that shows a local path: the parts above and below it are joined.
        public static void CaptureWindowWithoutBand(IntPtr window, string path, int bandTop, int bandBottom)
        {
            const int extendedFrameBounds = 9; // DWMWA_EXTENDED_FRAME_BOUNDS
            NativeRect rect;
            if (DwmGetWindowAttribute(window, extendedFrameBounds, out rect, Marshal.SizeOf(typeof(NativeRect))) != 0)
            {
                GetWindowRect(window, out rect);
            }
            var width = rect.Right - rect.Left;
            var height = rect.Bottom - rect.Top;
            using (var bitmap = new System.Drawing.Bitmap(width, height))
            {
                using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, new System.Drawing.Size(width, height));
                }
                var top = Math.Max(0, Math.Min(height, bandTop - rect.Top));
                var bottom = Math.Max(top, Math.Min(height, bandBottom - rect.Top));
                if (bottom <= top)
                {
                    bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    return;
                }
                using (var joined = new System.Drawing.Bitmap(width, height - (bottom - top)))
                {
                    using (var graphics = System.Drawing.Graphics.FromImage(joined))
                    {
                        graphics.DrawImage(bitmap, new System.Drawing.Rectangle(0, 0, width, top),
                            new System.Drawing.Rectangle(0, 0, width, top), System.Drawing.GraphicsUnit.Pixel);
                        graphics.DrawImage(bitmap, new System.Drawing.Rectangle(0, top, width, height - bottom),
                            new System.Drawing.Rectangle(0, bottom, width, height - bottom), System.Drawing.GraphicsUnit.Pixel);
                    }
                    joined.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }

        // Luminance (0 dark to 1 light) of a grid of screen points over a rectangle.
        public static double[] SampleLuminance(int left, int top, int width, int height, int columns, int rows)
        {
            var values = new System.Collections.Generic.List<double>();
            if (width <= 0 || height <= 0)
            {
                return values.ToArray();
            }
            using (var bitmap = new System.Drawing.Bitmap(width, height))
            {
                using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(left, top, 0, 0, new System.Drawing.Size(width, height));
                }
                for (var row = 0; row < rows; row++)
                {
                    for (var column = 0; column < columns; column++)
                    {
                        var x = (int)((column + 0.5) * width / columns);
                        var y = (int)((row + 0.5) * height / rows);
                        var color = bitmap.GetPixel(x, y);
                        values.Add((0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0);
                    }
                }
            }
            return values.ToArray();
        }

        // Clicks a Win32 button of any visible window of the process by its text, ignoring the
        // '&' of an access key, for dialogs whose buttons UI Automation does not expose.
        public static bool ClickButtonByText(int processId, string[] texts)
        {
            var clicked = false;
            EnumWindows((window, _) =>
            {
                int owner;
                GetWindowThreadProcessId(window, out owner);
                if (owner != processId || !IsWindowVisible(window))
                {
                    return true;
                }
                EnumChildWindows(window, (child, __) =>
                {
                    var text = new System.Text.StringBuilder(128);
                    GetWindowText(child, text, text.Capacity);
                    var label = text.ToString().Replace("&", string.Empty);
                    foreach (var expected in texts)
                    {
                        if (IsWindowVisible(child) && string.Equals(label, expected, StringComparison.OrdinalIgnoreCase))
                        {
                            const uint buttonClick = 0x00F5; // BM_CLICK
                            clicked = PostMessage(child, buttonClick, IntPtr.Zero, IntPtr.Zero);
                            return false;
                        }
                    }
                    return true;
                }, IntPtr.Zero);
                return !clicked;
            }, IntPtr.Zero);
            return clicked;
        }

        // Clicks a button of a visible message box of the process. Owned dialogs are top-level
        // windows for Win32, while UI Automation may nest them deep under Visual Studio's main
        // window, where searching takes minutes in Visual Studio 2019.
        public static bool ClickDialogButton(int processId, int controlId)
        {
            var clicked = false;
            EnumWindows((window, _) =>
            {
                int owner; // Windows PowerShell compiles C# 5: no out var.
                GetWindowThreadProcessId(window, out owner);
                var name = new System.Text.StringBuilder(64);
                if (owner != processId || !IsWindowVisible(window)
                    || GetClassName(window, name, name.Capacity) == 0 || name.ToString() != "#32770")
                {
                    return true;
                }
                var button = GetDlgItem(window, controlId);
                if (button == IntPtr.Zero)
                {
                    return true;
                }
                const uint buttonClick = 0x00F5; // BM_CLICK
                clicked = PostMessage(button, buttonClick, IntPtr.Zero, IntPtr.Zero);
                return !clicked;
            }, IntPtr.Zero);
            return clicked;
        }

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
