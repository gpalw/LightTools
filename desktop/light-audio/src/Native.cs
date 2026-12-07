using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace LightAudio
{
    internal static class Native
    {
        internal const int WM_HOTKEY = 0x0312;
        internal static readonly int ToggleMessage = RegisterWindowMessage("LightAudio.Toggle.1"), ShowMessage = RegisterWindowMessage("LightAudio.Show.1"), QuitMessage = RegisterWindowMessage("LightAudio.Quit.1");
        internal delegate bool EnumProc(IntPtr window, IntPtr unused);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int RegisterWindowMessage(string text);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc callback, IntPtr unused);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowText(IntPtr window, StringBuilder text, int count);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] internal static extern bool PostMessage(IntPtr window, int message, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
        [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr awareness);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] internal static extern int mciSendString(string command, StringBuilder result, int count, IntPtr callback);
        internal static void SendToRunning(int message)
        {
            EnumWindows(delegate(IntPtr window, IntPtr unused)
            {
                StringBuilder title = new StringBuilder(100); GetWindowText(window, title, title.Capacity);
                if (title.ToString() == "轻录音 · 命令") PostMessage(window, message, IntPtr.Zero, IntPtr.Zero); return true;
            }, IntPtr.Zero);
        }
    }
    internal sealed class PreviewPlayer : IDisposable
    {
        private bool opened;
        internal bool IsPlaying
        {
            get
            {
                if (!opened) return false;
                StringBuilder mode = new StringBuilder(32);
                if (Native.mciSendString("status LightAudioPreview mode", mode, mode.Capacity, IntPtr.Zero) == 0 && mode.ToString() == "playing") return true;
                Stop(); return false;
            }
        }
        internal void Play(string path)
        {
            Stop();
            if (path.IndexOf('"') >= 0) throw new ArgumentException("无效录音路径");
            if (Native.mciSendString("open \"" + path + "\" type waveaudio alias LightAudioPreview", null, 0, IntPtr.Zero) != 0) throw new InvalidOperationException("这段录音暂时无法播放，可用默认播放器打开。");
            opened = true;
            if (Native.mciSendString("play LightAudioPreview from 0", null, 0, IntPtr.Zero) != 0) { Stop(); throw new InvalidOperationException("播放未能开始，请重试。"); }
        }
        internal void Stop() { if (opened) { Native.mciSendString("stop LightAudioPreview", null, 0, IntPtr.Zero); Native.mciSendString("close LightAudioPreview", null, 0, IntPtr.Zero); opened = false; } }
        public void Dispose() { Stop(); }
    }
}
