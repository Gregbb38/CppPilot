using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace CppPilot.ExplainerVideos
{
    // Moves the real mouse pointer and types with real input, so the recording shows what a
    // person would do. Coordinates are physical screen pixels (the script is DPI aware).
    public static class Pointer
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Point { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int Dx;
            public int Dy;
            public uint MouseData;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            public ushort VirtualKey;
            public ushort ScanCode;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyboardInput Keyboard;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public uint Type;
            public InputUnion Data;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out Point point);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, Input[] inputs, int size);

        private const uint InputMouse = 0;
        private const uint InputKeyboard = 1;
        private const uint LeftDown = 0x0002;
        private const uint LeftUp = 0x0004;
        private const uint RightDown = 0x0008;
        private const uint RightUp = 0x0010;
        private const uint Wheel = 0x0800;
        private const uint KeyUp = 0x0002;
        private const uint Unicode = 0x0004;

        // Glides from the current position with an ease-in-out curve, about 60 steps a second.
        public static void MoveTo(int x, int y, int milliseconds)
        {
            Point start;
            GetCursorPos(out start);
            var distance = Math.Sqrt(Math.Pow(x - start.X, 2) + Math.Pow(y - start.Y, 2));
            if (milliseconds <= 0 || distance < 2)
            {
                SetCursorPos(x, y);
                return;
            }
            var steps = Math.Max(2, milliseconds / 16);
            for (var i = 1; i <= steps; i++)
            {
                var t = (double)i / steps;
                var eased = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
                SetCursorPos((int)Math.Round(start.X + (x - start.X) * eased), (int)Math.Round(start.Y + (y - start.Y) * eased));
                Thread.Sleep(16);
            }
        }

        // Duration that looks natural for the distance: 350 ms to 900 ms.
        public static int TravelTime(int x, int y)
        {
            Point start;
            GetCursorPos(out start);
            var distance = Math.Sqrt(Math.Pow(x - start.X, 2) + Math.Pow(y - start.Y, 2));
            return (int)Math.Max(350, Math.Min(900, 250 + distance * 0.6));
        }

        public static int[] Position()
        {
            Point point;
            GetCursorPos(out point);
            return new[] { point.X, point.Y };
        }

        public static void Click() { MouseButton(LeftDown, LeftUp); }

        public static void RightClick() { MouseButton(RightDown, RightUp); }

        public static void DoubleClick()
        {
            MouseButton(LeftDown, LeftUp);
            Thread.Sleep(60);
            MouseButton(LeftDown, LeftUp);
        }

        public static void Scroll(int notches)
        {
            var input = new Input { Type = InputMouse };
            input.Data.Mouse.Flags = Wheel;
            input.Data.Mouse.MouseData = unchecked((uint)(notches * 120));
            Send(input);
        }

        private static void MouseButton(uint down, uint up)
        {
            var press = new Input { Type = InputMouse };
            press.Data.Mouse.Flags = down;
            Send(press);
            Thread.Sleep(70);
            var release = new Input { Type = InputMouse };
            release.Data.Mouse.Flags = up;
            Send(release);
        }

        // Types text character by character, like a person, independent of the keyboard layout.
        public static void Type(string text, int millisecondsPerCharacter)
        {
            foreach (var character in text)
            {
                var down = new Input { Type = InputKeyboard };
                down.Data.Keyboard.ScanCode = character;
                down.Data.Keyboard.Flags = Unicode;
                var up = down;
                up.Data.Keyboard.Flags = Unicode | KeyUp;
                Send(down);
                Send(up);
                Thread.Sleep(millisecondsPerCharacter);
            }
        }

        // Presses a key with optional modifiers, given as virtual-key codes (0x11 Ctrl, 0x10 Shift, 0x12 Alt).
        public static void Key(ushort virtualKey, params ushort[] modifiers)
        {
            foreach (var modifier in modifiers) KeyEvent(modifier, false);
            KeyEvent(virtualKey, false);
            Thread.Sleep(40);
            KeyEvent(virtualKey, true);
            for (var i = modifiers.Length - 1; i >= 0; i--) KeyEvent(modifiers[i], true);
        }

        private static void KeyEvent(ushort virtualKey, bool release)
        {
            var input = new Input { Type = InputKeyboard };
            input.Data.Keyboard.VirtualKey = virtualKey;
            input.Data.Keyboard.Flags = release ? KeyUp : 0;
            Send(input);
        }

        private static void Send(Input input)
        {
            if (SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Input))) != 1)
            {
                throw new InvalidOperationException("SendInput failed: " + Marshal.GetLastWin32Error());
            }
        }
    }

    // Reads a Win32 tree view of another process, such as the page tree of the C++ Property
    // Pages, which UI Automation does not expose. Both processes must be 64-bit.
    public static class Win32Tree
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr window, ref Point point);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, IntPtr size, uint type, uint protect);

        [DllImport("kernel32.dll")]
        private static extern bool VirtualFreeEx(IntPtr process, IntPtr address, IntPtr size, uint type);

        [DllImport("kernel32.dll")]
        private static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] buffer, IntPtr size, out IntPtr written);

        [DllImport("kernel32.dll")]
        private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, IntPtr size, out IntPtr read);

        [StructLayout(LayoutKind.Sequential)]
        private struct Point { public int X; public int Y; }

        private const uint TvFirst = 0x1100;
        private const uint GetNextItem = TvFirst + 10;
        private const uint GetItemRect = TvFirst + 4;
        private const uint GetItemW = TvFirst + 62;
        private const int FirstVisible = 5;
        private const int NextVisible = 6;

        // Screen rectangle {left, top, width, height} of the label of the visible item with this
        // text, or null when no visible item has it.
        public static int[] FindVisibleItem(IntPtr tree, string text)
        {
            return FindVisibleItem(tree, text, int.MinValue);
        }

        // Same, for the first such item below the screen row minTop (a child of the item above).
        public static int[] FindVisibleItem(IntPtr tree, string text, int minTop)
        {
            int processId;
            GetWindowThreadProcessId(tree, out processId);
            // PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE | PROCESS_QUERY_INFORMATION
            var process = OpenProcess(0x0008 | 0x0010 | 0x0020 | 0x0400, false, processId);
            if (process == IntPtr.Zero)
            {
                throw new InvalidOperationException("OpenProcess failed: " + Marshal.GetLastWin32Error());
            }
            var remote = VirtualAllocEx(process, IntPtr.Zero, (IntPtr)4096, 0x1000, 0x04);
            try
            {
                var item = SendMessage(tree, GetNextItem, (IntPtr)FirstVisible, IntPtr.Zero);
                while (item != IntPtr.Zero)
                {
                    if (string.Equals(ReadText(process, tree, remote, item), text, StringComparison.Ordinal))
                    {
                        var rect = ReadRect(process, tree, remote, item);
                        if (rect != null && rect[1] > minTop)
                        {
                            return rect;
                        }
                    }
                    item = SendMessage(tree, GetNextItem, (IntPtr)NextVisible, item);
                }
                return null;
            }
            finally
            {
                VirtualFreeEx(process, remote, IntPtr.Zero, 0x8000);
                CloseHandle(process);
            }
        }

        // TVITEMW on 64-bit: mask, hItem at 8, pszText at 24, cchTextMax at 32; 56 bytes.
        private static string ReadText(IntPtr process, IntPtr tree, IntPtr remote, IntPtr item)
        {
            var textAddress = new IntPtr(remote.ToInt64() + 512);
            var structure = new byte[56];
            BitConverter.GetBytes(1u).CopyTo(structure, 0); // TVIF_TEXT
            BitConverter.GetBytes(item.ToInt64()).CopyTo(structure, 8);
            BitConverter.GetBytes(textAddress.ToInt64()).CopyTo(structure, 24);
            BitConverter.GetBytes(255).CopyTo(structure, 32);
            IntPtr count;
            WriteProcessMemory(process, remote, structure, (IntPtr)structure.Length, out count);
            WriteProcessMemory(process, textAddress, new byte[512], (IntPtr)512, out count);
            SendMessage(tree, GetItemW, IntPtr.Zero, remote);
            var buffer = new byte[512];
            ReadProcessMemory(process, textAddress, buffer, (IntPtr)buffer.Length, out count);
            var value = System.Text.Encoding.Unicode.GetString(buffer);
            var end = value.IndexOf('\0');
            return end >= 0 ? value.Substring(0, end) : value;
        }

        private static int[] ReadRect(IntPtr process, IntPtr tree, IntPtr remote, IntPtr item)
        {
            var rectAddress = new IntPtr(remote.ToInt64() + 2048);
            var input = new byte[16];
            BitConverter.GetBytes(item.ToInt64()).CopyTo(input, 0);
            IntPtr count;
            WriteProcessMemory(process, rectAddress, input, (IntPtr)16, out count);
            if (SendMessage(tree, GetItemRect, (IntPtr)1, rectAddress) == IntPtr.Zero)
            {
                return null;
            }
            var output = new byte[16];
            ReadProcessMemory(process, rectAddress, output, (IntPtr)16, out count);
            var topLeft = new Point { X = BitConverter.ToInt32(output, 0), Y = BitConverter.ToInt32(output, 4) };
            var right = BitConverter.ToInt32(output, 8);
            var bottom = BitConverter.ToInt32(output, 12);
            var width = right - topLeft.X;
            var height = bottom - topLeft.Y;
            ClientToScreen(tree, ref topLeft);
            return new[] { topLeft.X, topLeft.Y, width, height };
        }
    }
}
