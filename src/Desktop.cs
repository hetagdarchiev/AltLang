using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AltLang
{
    internal sealed class Desktop : IDesktop
    {
        private const uint QueryLimitedInformation = 0x1000;
        private const uint GetThreadLocalInputSettings = 0x104E;
        private const uint InputLanguageChangeRequest = 0x0050;
        private const int AccessDenied = 5;
        private const int Cloaked = 14;
        private static readonly int InfoSize = Marshal.SizeOf(typeof(GuiThreadInfo));
        private IntPtr cachedRoot;
        private uint cachedPid;
        private string cachedPath;

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            public int Size, Flags;
            public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public int Left, Top, Right, Bottom;
        }

        private delegate bool EnumCallback(IntPtr hwnd, IntPtr param);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumCallback callback, IntPtr param);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int length);
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
        [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")] private static extern int GetKeyboardLayoutList(int size, [Out] IntPtr[] layouts);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);
        [DllImport("kernel32.dll")]
        private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int length);

        private static string ProcessPath(uint pid)
        {
            using (var process = OpenProcess(QueryLimitedInformation, false, pid))
            {
                if (process.IsInvalid) return null;
                var name = new StringBuilder(32768);
                int size = name.Capacity;
                return QueryFullProcessImageName(process, 0, name, ref size) ? name.ToString() : null;
            }
        }

        // Titles are only used in the picker. They are never persisted.
        internal static Dictionary<string, string> Windows()
        {
            var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            uint self;
            using (var current = Process.GetCurrentProcess()) self = (uint)current.Id;
            var shell = GetShellWindow();
            var title = new StringBuilder(512);
            EnumWindows((hwnd, param) =>
            {
                if (!IsWindowVisible(hwnd) || hwnd == shell) return true;
                uint pid;
                if (GetWindowThreadProcessId(hwnd, out pid) == 0 || pid == self) return true;
                int hidden;
                if (DwmGetWindowAttribute(hwnd, Cloaked, out hidden, 4) == 0 && hidden != 0) return true;
                if (GetWindowText(hwnd, title, title.Capacity) == 0) return true;
                var path = ProcessPath(pid);
                if (path != null && !found.ContainsKey(path) && !string.IsNullOrWhiteSpace(title.ToString()))
                    found.Add(path, title.ToString().Trim());
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public bool SharedLayout
        {
            get
            {
                int local;
                return SystemParametersInfo(GetThreadLocalInputSettings, 0, out local, 0) && local == 0;
            }
        }

        public bool Installed(IntPtr layout)
        {
            var layouts = new IntPtr[GetKeyboardLayoutList(0, null)];
            int count = GetKeyboardLayoutList(layouts.Length, layouts);
            for (int i = 0; i < count && i < layouts.Length; ++i)
                if (layouts[i] == layout) return true;
            return false;
        }

        public Foreground Read()
        {
            return Inspect(GetForegroundWindow());
        }

        internal Foreground Inspect(IntPtr root)
        {
            if (root == IntPtr.Zero) return default(Foreground);
            uint pid;
            uint thread = GetWindowThreadProcessId(root, out pid);
            if (thread == 0) return default(Foreground);
            if (root != cachedRoot || pid != cachedPid || cachedPath == null)
            {
                cachedRoot = root;
                cachedPid = pid;
                cachedPath = ProcessPath(pid);
            }

            var focus = root;
            var info = new GuiThreadInfo { Size = InfoSize };
            if (GetGUIThreadInfo(thread, ref info) && info.Active == root && info.Focus != IntPtr.Zero)
            {
                uint owner;
                var focusedThread = GetWindowThreadProcessId(info.Focus, out owner);
                if (owner == pid && focusedThread != 0)
                {
                    thread = focusedThread;
                    focus = info.Focus;
                }
            }
            return new Foreground
            {
                Root = root, Focus = focus, ThreadId = thread, ProcessId = pid,
                Path = cachedPath, Layout = GetKeyboardLayout(thread)
            };
        }

        public RequestResult Request(Foreground window, IntPtr layout, bool useRoot)
        {
            uint owner;
            if (window.Root == IntPtr.Zero || window.Root != GetForegroundWindow())
                return RequestResult.Moved;

            var recipient = window.Focus;
            if (useRoot && GetWindowThreadProcessId(window.Root, out owner) == window.ThreadId)
                recipient = window.Root;
            if (recipient == IntPtr.Zero || GetWindowThreadProcessId(recipient, out owner) != window.ThreadId ||
                owner != window.ProcessId || GetKeyboardLayout(window.ThreadId) != window.Layout)
                return RequestResult.Moved;

            if (PostMessage(recipient, InputLanguageChangeRequest, IntPtr.Zero, layout))
                return RequestResult.Posted;
            return Marshal.GetLastWin32Error() == AccessDenied ? RequestResult.Denied : RequestResult.Failed;
        }
    }
}
