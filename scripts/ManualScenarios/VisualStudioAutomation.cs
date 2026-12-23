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
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extraInfo);

        // Left click at a screen point, then leaves the pointer at another point. Windows can
        // refuse SetForegroundWindow to a script; a click always activates the window.
        public static void ClickAt(int x, int y, int restX, int restY)
        {
            const uint leftDown = 0x0002;
            const uint leftUp = 0x0004;
            SetCursorPos(x, y);
            System.Threading.Thread.Sleep(100);
            mouse_event(leftDown, 0, 0, 0, UIntPtr.Zero);
            mouse_event(leftUp, 0, 0, 0, UIntPtr.Zero);
            System.Threading.Thread.Sleep(100);
            SetCursorPos(restX, restY);
        }

        // Moves the real pointer: the window under it gets WM_MOUSEMOVE and asks for its cursor.
        public static void MoveTo(int x, int y)
        {
            SetCursorPos(x, y);
        }

        // Presses or releases the left or right button where the pointer is.
        public static void MouseButton(bool right, bool down)
        {
            uint flag = right ? (down ? 0x0008u : 0x0010u) : (down ? 0x0002u : 0x0004u);
            mouse_event(flag, 0, 0, 0, UIntPtr.Zero);
        }

        public static void DoubleClickAt(int x, int y)
        {
            SetCursorPos(x, y);
            System.Threading.Thread.Sleep(50);
            for (var click = 0; click < 2; click++)
            {
                mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
                mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CursorInfo
        {
            public int Size;
            public int Flags;
            public IntPtr Cursor;
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorInfo(ref CursorInfo info);

        [DllImport("user32.dll")]
        private static extern IntPtr LoadCursor(IntPtr instance, IntPtr name);

        // The shape of the system pointer: arrow, hand, ibeam or other. WPF shows its standard
        // cursors with the shared system cursors, so their handles compare equal.
        public static string GetCursorKind()
        {
            var info = new CursorInfo { Size = Marshal.SizeOf(typeof(CursorInfo)) };
            if (!GetCursorInfo(ref info))
            {
                return "unknown";
            }

            if (info.Cursor == LoadCursor(IntPtr.Zero, (IntPtr)32512)) return "arrow";
            if (info.Cursor == LoadCursor(IntPtr.Zero, (IntPtr)32649)) return "hand";
            if (info.Cursor == LoadCursor(IntPtr.Zero, (IntPtr)32513)) return "ibeam";
            return "other";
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
            CaptureWindowWithoutBands(window, path, new[] { bandTop, bandBottom });
        }

        // Same with several bands, given as screen rows top1, bottom1, top2, bottom2...
        public static void CaptureWindowWithoutBands(IntPtr window, string path, int[] bands)
        {
            const int extendedFrameBounds = 9; // DWMWA_EXTENDED_FRAME_BOUNDS
            NativeRect rect;
            if (DwmGetWindowAttribute(window, extendedFrameBounds, out rect, Marshal.SizeOf(typeof(NativeRect))) != 0)
            {
                GetWindowRect(window, out rect);
            }
            var width = rect.Right - rect.Left;
            var height = rect.Bottom - rect.Top;
            // Rows kept, as [start, end) pairs in window coordinates.
            var removed = new bool[Math.Max(0, height)];
            for (var index = 0; index + 1 < bands.Length; index += 2)
            {
                var top = Math.Max(0, Math.Min(height, bands[index] - rect.Top));
                var bottom = Math.Max(top, Math.Min(height, bands[index + 1] - rect.Top));
                for (var row = top; row < bottom; row++)
                {
                    removed[row] = true;
                }
            }
            var keptHeight = 0;
            foreach (var isRemoved in removed)
            {
                if (!isRemoved)
                {
                    keptHeight++;
                }
            }
            using (var bitmap = new System.Drawing.Bitmap(width, height))
            {
                using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, new System.Drawing.Size(width, height));
                }
                if (keptHeight == height)
                {
                    bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    return;
                }
                using (var joined = new System.Drawing.Bitmap(width, Math.Max(1, keptHeight)))
                {
                    using (var graphics = System.Drawing.Graphics.FromImage(joined))
                    {
                        var target = 0;
                        var row = 0;
                        while (row < height)
                        {
                            if (removed[row])
                            {
                                row++;
                                continue;
                            }
                            var start = row;
                            while (row < height && !removed[row])
                            {
                                row++;
                            }
                            graphics.DrawImage(bitmap, new System.Drawing.Rectangle(0, target, width, row - start),
                                new System.Drawing.Rectangle(0, start, width, row - start), System.Drawing.GraphicsUnit.Pixel);
                            target += row - start;
                        }
                    }
                    joined.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }

        // Visual Studio 2026 draws the top resize border of a floating window as a light band
        // in a dark theme while it edits code (not while it debugs). In a saved image, the
        // light rows at the top of [left, right) from row top are replaced by the row above
        // them. Returns the number of rows replaced.
        public static int RemoveLightTopBand(string path, int left, int right, int top)
        {
            System.Drawing.Bitmap bitmap;
            using (var file = System.Drawing.Image.FromFile(path))
            {
                bitmap = new System.Drawing.Bitmap(file);
            }
            using (bitmap)
            {
                left = Math.Max(0, left);
                right = Math.Min(bitmap.Width, right);
                if (top < 1 || top >= bitmap.Height || right - left < 100)
                {
                    return 0;
                }
                Func<int, bool> isLightRow = row =>
                {
                    var light = 0;
                    var samples = 0;
                    for (var x = left + 20; x < right - 20; x += 25)
                    {
                        var color = bitmap.GetPixel(x, row);
                        samples++;
                        if (color.GetBrightness() > 0.85f)
                        {
                            light++;
                        }
                    }
                    return samples > 0 && light * 10 >= samples * 9;
                };
                // The window position is known within a few pixels: find where the band starts.
                var start = -1;
                for (var row = Math.Max(1, top - 10); row <= Math.Min(bitmap.Height - 1, top + 10); row++)
                {
                    if (isLightRow(row) && !isLightRow(row - 1))
                    {
                        start = row;
                        break;
                    }
                }
                if (start < 0)
                {
                    return 0;
                }
                top = start;
                var rows = 0;
                while (rows < 12 && top + rows < bitmap.Height && isLightRow(top + rows))
                {
                    rows++;
                }
                if (rows == 12)
                {
                    // Not a thin band: a light part of the window, left as it is.
                    return 0;
                }
                for (var row = top; row < top + rows; row++)
                {
                    for (var x = left; x < right; x++)
                    {
                        bitmap.SetPixel(x, row, bitmap.GetPixel(x, top - 1));
                    }
                }
                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                return rows;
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

        // Closes a visible top-level window of the process that has this exact title, as its
        // close box would.
        public static bool CloseWindow(int processId, string title)
        {
            var closed = false;
            EnumWindows((window, _) =>
            {
                int owner;
                GetWindowThreadProcessId(window, out owner);
                var text = new System.Text.StringBuilder(256);
                if (owner != processId || !IsWindowVisible(window)
                    || GetWindowText(window, text, text.Capacity) == 0
                    || !string.Equals(text.ToString(), title, StringComparison.Ordinal))
                {
                    return true;
                }
                const uint close = 0x0010; // WM_CLOSE
                closed = PostMessage(window, close, IntPtr.Zero, IntPtr.Zero);
                return !closed;
            }, IntPtr.Zero);
            return closed;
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
