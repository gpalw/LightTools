using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace LightTools
{
    // O-003 诊断信息导出的验收测试（PO 依据验收标准编写，实现方不得修改）。
    // 不测 OpenDataDirectory / OpenLog：它们会在 CI 上启动资源管理器或记事本，由 Gemini 的集成测试覆盖。
    internal static class DiagnosticsTests
    {
        private sealed class QuietTool : ILightTool
        {
            public string Id { get { return "capture"; } } public string Name { get { return "轻截图"; } } public string Shortcut { get { return "Alt+A"; } } public string Description { get { return "fixture"; } }
            public ToolAction[] Actions { get { return new[] { new ToolAction("截图", delegate { }) }; } }
            public Control CreateSettings() { return Shell.Column(); } public void SaveSettings() { } public void Dispose() { }
        }
        private sealed class QuietAudio : IAudioSession
        {
            public bool Busy { get { return false; } } public bool Recording { get { return false; } } public bool CanRelease { get { return true; } }
            public event Action Changed { add { } remove { } }
            public void Toggle() { } public void OpenLibrary() { } public void Stop() { } public void Dispose() { }
        }
        private sealed class QuietWindow : IWindowSession
        {
            public event Action SessionClosed { add { } remove { } }
            public void Open() { } public void Cancel() { } public void Dispose() { }
        }

        private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
        private static bool Has(string[] lines, string prefix) { return lines.Any(line => line.StartsWith(prefix, StringComparison.Ordinal)); }
        private static string Value(string[] lines, string prefix)
        {
            string line = lines.FirstOrDefault(l => l.StartsWith(prefix, StringComparison.Ordinal));
            return line == null ? null : line.Substring(prefix.Length);
        }

        // 每个测试用独立的数据目录，结束后恢复全局路径。
        private static void InDataDir(string evidence, Action<string> body)
        {
            string oldData = Program.DataDir, oldShared = LightCapture.AiSettingsStore.SharedPath;
            string dir = Path.Combine(evidence, "diagnostics-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try { Program.DataDir = dir; LightCapture.AiSettingsStore.SharedPath = Path.Combine(dir, "ai-settings.json"); body(dir); }
            finally { Program.DataDir = oldData; LightCapture.AiSettingsStore.SharedPath = oldShared; }
        }
        private static void WriteLog(string dir, int count, string extra)
        {
            List<string> lines = new List<string>();
            for (int i = 1; i <= count; i++) lines.Add("2026-12-09T10:00:00+13:00 fixture-line-" + i.ToString("D4"));
            if (extra != null) lines.Add(extra);
            File.WriteAllLines(Path.Combine(dir, "activity.log"), lines.ToArray());
        }

        internal static void Run(Action<string, Action> test, string evidence)
        {
            test("O-003 diagnostics report every required field when no toolkit is available", delegate
            {
                InDataDir(evidence, delegate(string dir)
                {
                    WriteLog(dir, 3, null);
                    string[] lines = Diagnostics.Collect(null);
                    Require(lines != null && lines.Length > 0, "Collect returned nothing");
                    Require(Value(lines, "version=") == ProductInfo.Version, "version line must equal VERSION");
                    Require(Value(lines, "commit=") == ProductInfo.Commit, "commit line must equal the build commit");
                    Require(!String.IsNullOrWhiteSpace(Value(lines, "os=")), "missing os line");
                    Require(lines.Count(l => l.StartsWith("monitor=", StringComparison.Ordinal)) == Screen.AllScreens.Length, "need one monitor line per display");
                    foreach (string tool in new[] { "audio-loaded=", "convert-loaded=", "text-loaded=" })
                        Require(Value(lines, tool) == "unavailable", tool + " must be unavailable without a toolkit");
                    Require(Has(lines, "Alt+A=") && Has(lines, "Alt+V="), "missing hotkey registration lines");
                });
            });
            test("O-003 diagnostics include only the last 200 activity log lines", delegate
            {
                InDataDir(evidence, delegate(string dir)
                {
                    WriteLog(dir, 300, null);
                    string text = String.Join("\n", Diagnostics.Collect(null));
                    Require(text.Contains("fixture-line-0300") && text.Contains("fixture-line-0101"), "last 200 log lines missing");
                    Require(!text.Contains("fixture-line-0100") && !text.Contains("fixture-line-0001"), "older log lines must not be exported");
                });
            });
            test("O-003 diagnostics include the whole activity log when it is shorter than 200 lines", delegate
            {
                InDataDir(evidence, delegate(string dir)
                {
                    WriteLog(dir, 50, null);
                    string text = String.Join("\n", Diagnostics.Collect(null));
                    Require(text.Contains("fixture-line-0001") && text.Contains("fixture-line-0050"), "short log not fully exported");
                });
            });
            test("O-003 diagnostics work when the activity log does not exist", delegate
            {
                InDataDir(evidence, delegate(string dir)
                {
                    string[] lines = Diagnostics.Collect(null);
                    Require(Has(lines, "version="), "missing log must not break collection");
                });
            });
            test("O-003 diagnostics never expose the API key, the settings file or other file contents", delegate
            {
                InDataDir(evidence, delegate(string dir)
                {
                    // 运行时拼出形似真实密钥的假值，避免源码里出现会被密钥扫描拦下的字面量。
                    string key = "sk" + "-" + "fixture-diagnostics-" + Guid.NewGuid().ToString("N");
                    LightCapture.AiSettingsStore.CurrentUser().Save(new LightCapture.AiSettings { ApiKey = key, Enabled = true });
                    string settingsText = File.ReadAllText(LightCapture.AiSettingsStore.SharedPath);
                    string marker = "FIXTURE-PRIVATE-CONTENT-" + Guid.NewGuid().ToString("N");
                    File.WriteAllText(Path.Combine(dir, "notes.txt"), marker);
                    // 即使日志里意外出现了密钥，导出也不能带出去。
                    WriteLog(dir, 5, "2026-12-09T10:00:01+13:00 unexpected " + key);
                    string text = String.Join("\n", Diagnostics.Collect(null));
                    Require(!text.Contains(key), "API key exported");
                    Require(!text.Contains(key.Substring(0, 16)) && !text.Contains(key.Substring(key.Length - 12)), "part of the API key exported");
                    string cipher = settingsText.Trim();
                    Require(cipher.Length < 24 || !text.Contains(cipher.Substring(cipher.Length / 2 - 12, 24)), "settings file content exported");
                    Require(!text.Contains(marker), "file content exported");
                    Require(text.Contains("fixture-line-0005"), "ordinary log lines must still be exported");
                });
            });
            test("O-003 diagnostics export writes UTF-8 without BOM and replaces an existing file", delegate
            {
                InDataDir(evidence, delegate(string dir)
                {
                    WriteLog(dir, 10, null);
                    string target = Path.Combine(dir, "export", "diagnostics.txt");
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.WriteAllText(target, "OLD-CONTENT-SHOULD-DISAPPEAR");
                    Diagnostics.Export(target, null);
                    byte[] bytes = File.ReadAllBytes(target);
                    Require(!(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF), "export must not start with a BOM");
                    string written = new UTF8Encoding(false).GetString(bytes);
                    Require(!written.Contains("OLD-CONTENT-SHOULD-DISAPPEAR"), "existing file not replaced");
                    string[] expected = Diagnostics.Collect(null);
                    string[] actual = written.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
                    Require(expected.SequenceEqual(actual), "export must contain exactly the collected lines");
                });
            });
            test("O-003 diagnostics paths follow Program.DataDir", delegate
            {
                InDataDir(evidence, delegate(string dir)
                {
                    Require(String.Equals(Diagnostics.DataDirectory, Program.DataDir, StringComparison.OrdinalIgnoreCase), "DataDirectory must equal Program.DataDir");
                    Require(String.Equals(Diagnostics.LogPath, Path.Combine(Program.DataDir, "activity.log"), StringComparison.OrdinalIgnoreCase), "LogPath must be activity.log in the data directory");
                });
            });
            test("O-003 collecting and exporting diagnostics never loads an optional tool", delegate
            {
                InDataDir(evidence, delegate(string dir)
                {
                    int audio = 0, convert = 0, text = 0;
                    using (Toolkit kit = new Toolkit(delegate { return new QuietTool(); }, delegate { audio++; return new QuietAudio(); }, delegate { convert++; return new QuietWindow(); }, delegate { text++; return new QuietWindow(); }))
                    {
                        string[] lines = Diagnostics.Collect(kit);
                        Diagnostics.Export(Path.Combine(dir, "with-toolkit.txt"), kit);
                        Require(audio == 0 && convert == 0 && text == 0, "diagnostics created a tool session");
                        Require(!kit.Audio.Loaded && !kit.Convert.Loaded && !kit.Text.Loaded, "diagnostics loaded a tool");
                        foreach (string tool in new[] { "audio-loaded=", "convert-loaded=", "text-loaded=" })
                            Require(Value(lines, tool) == "False", tool + " must report the toolkit state");
                    }
                });
            });
        }
    }
}
