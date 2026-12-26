using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace LightTools
{
    internal static class Diagnostics
    {
        private const int MaxLines = 200;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private static readonly Regex Token = new Regex(@"(?i)\bsk-[a-z0-9_-]{8,}");

        internal static string DataDirectory { get { return Program.DataDir; } }
        internal static string LogPath { get { return Path.Combine(DataDirectory, "activity.log"); } }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        private static string Describe(Screen screen)
        {
            Rectangle bounds = screen.Bounds;
            IntPtr monitor = MonitorFromPoint(bounds.Location, 0);
            uint x, y;
            string scale = "unavailable";
            if (monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0, out x, out y) == 0)
                scale = Math.Round(x * 100.0 / 96) + "%";
            return "monitor=" + screen.DeviceName + " " + bounds.Width + "x" + bounds.Height + " scale=" + scale;
        }

        // Locate a line boundary in UTF-8 without scanning an entire long-lived log.
        private static long TailOffset(FileStream stream)
        {
            byte[] buffer = new byte[8192];
            long end = stream.Length;
            int remaining = MaxLines;
            int next = -1;
            while (end > 0)
            {
                int size = (int)Math.Min(end, buffer.Length);
                end -= size;
                stream.Position = end;
                int read = 0;
                while (read < size)
                {
                    int n = stream.Read(buffer, read, size - read);
                    if (n == 0) throw new EndOfStreamException();
                    read += n;
                }
                for (int i = size - 1; i >= 0; --i)
                {
                    int b = buffer[i];
                    bool separator = b == '\n' || (b == '\r' && next != '\n');
                    if (next != -1 && separator && --remaining == 0) return end + i + 1;
                    next = b;
                }
            }
            return 0;
        }

        private static void AddLog(List<string> lines, string key)
        {
            if (!File.Exists(LogPath)) return;
            try
            {
                using (FileStream stream = File.Open(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    stream.Position = TailOffset(stream);
                    using (StreamReader reader = new StreamReader(stream, Utf8, false))
                    {
                        for (int i = 0; i < MaxLines; i++)
                        {
                            string line = reader.ReadLine();
                            if (line == null) break;
                            if (!String.IsNullOrEmpty(key)) line = line.Replace(key, "[redacted]");
                            lines.Add(Token.Replace(line, "[redacted]"));
                        }
                    }
                }
            }
            catch (IOException) { lines.Add("activity-log=unreadable"); }
            catch (UnauthorizedAccessException) { lines.Add("activity-log=unreadable"); }
        }

        internal static string[] Collect(Toolkit toolkit)
        {
            List<string> lines = new List<string> {
                "version=" + ProductInfo.Version, "commit=" + ProductInfo.Commit, "os=" + Environment.OSVersion
            };
            foreach (Screen screen in Screen.AllScreens) lines.Add(Describe(screen));
            if (toolkit == null)
                lines.AddRange(new[] { "audio-loaded=unavailable", "convert-loaded=unavailable", "text-loaded=unavailable" });
            else
                lines.AddRange(toolkit.DiagnosticState());
            if (toolkit == null || toolkit.HostDiagnosticState == null)
                lines.AddRange(new[] { "Alt+A=unavailable", "Alt+V=unavailable" });
            else
                lines.AddRange(toolkit.HostDiagnosticState());

            string key;
            try { key = LightCapture.AiSettingsStore.CurrentUser().Load().ApiKey; }
            catch (InvalidOperationException)
            {
                // Do not export raw log text when the current secret cannot be redacted.
                lines.Add("ai-settings=unreadable");
                return lines.ToArray();
            }
            AddLog(lines, key);
            return lines.ToArray();
        }

        internal static void Export(string path, Toolkit toolkit)
        {
            File.WriteAllLines(path, Collect(toolkit), Utf8);
        }

        internal static void OpenDataDirectory()
        {
            Directory.CreateDirectory(DataDirectory);
            Process.Start(DataDirectory);
        }

        internal static void OpenLog()
        {
            Directory.CreateDirectory(DataDirectory);
            if (!File.Exists(LogPath))
                using (File.Open(LogPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite)) { }
            Process.Start(LogPath);
        }
    }
}
