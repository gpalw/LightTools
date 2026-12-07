using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace LightCapture
{
    internal static class Native
    {
        internal const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        internal const int WM_TRIGGER = 0x8001;
        internal delegate IntPtr HookProc(int code, IntPtr wp, IntPtr lp);
        internal delegate bool EnumProc(IntPtr hwnd, IntPtr lp);
        [StructLayout(LayoutKind.Sequential)] internal struct Keyboard { public int Key, Scan, Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll", SetLastError = true)] internal static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wp, IntPtr lp);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] internal static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc proc, IntPtr lp);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] internal static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();
        [DllImport("dwmapi.dll")] internal static extern int DwmFlush();

        internal static void EnableDpi()
        {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch (EntryPointNotFoundException) { SetProcessDPIAware(); }
        }
        internal static HashSet<int> WeChatProcesses()
        {
            HashSet<int> ids = new HashSet<int>();
            foreach (string name in new[] { "Weixin", "WeChat" })
                foreach (Process p in Process.GetProcessesByName(name))
                    using (p) { try { ids.Add(p.Id); } catch (InvalidOperationException) { } }
            return ids;
        }
        internal static List<WindowInfo> Windows(HashSet<int> ids)
        {
            List<WindowInfo> result = new List<WindowInfo>();
            EnumWindows(delegate(IntPtr hwnd, IntPtr unused)
            {
                uint pid; GetWindowThreadProcessId(hwnd, out pid);
                if (ids != null && !ids.Contains((int)pid)) return true;
                Rect r; GetWindowRect(hwnd, out r);
                StringBuilder cls = new StringBuilder(256), title = new StringBuilder(512);
                GetClassName(hwnd, cls, cls.Capacity); GetWindowText(hwnd, title, title.Capacity);
                result.Add(new WindowInfo { Handle = hwnd, Pid = (int)pid, ClassName = cls.ToString(), Title = title.ToString(),
                    Bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom),
                    Visible = IsWindowVisible(hwnd) && !IsIconic(hwnd), Topmost = (GetWindowLong(hwnd, -20) & 8) != 0 });
                return true;
            }, IntPtr.Zero);
            return result;
        }
    }

    internal sealed class WindowInfo
    {
        internal IntPtr Handle;
        internal int Pid;
        internal string ClassName = "", Title = "";
        internal Rectangle Bounds;
        internal bool Visible, Topmost;
    }

    internal static class Routing
    {
        // A process or a main chat window alone never counts as a working screenshot.
        internal static bool IsCaptureWindow(WindowInfo w, HashSet<IntPtr> before, Rectangle[] monitors)
        {
            if (!w.Visible || w.Bounds.Width < 100 || w.Bounds.Height < 80) return false;
            string label = (w.ClassName + " " + w.Title).ToLowerInvariant();
            if (label.Contains("screenshot") || label.Contains("screen_shot") || label.Contains("screencapture") || label.Contains("截图")) return true;
            if (!w.Topmost || before.Contains(w.Handle)) return false;
            foreach (Rectangle monitor in monitors)
            {
                Rectangle area = Rectangle.Intersect(w.Bounds, monitor);
                if ((long)area.Width * area.Height >= (long)monitor.Width * monitor.Height * 85 / 100) return true;
            }
            return false;
        }
    }
}
