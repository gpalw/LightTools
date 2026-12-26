using System;
using System.IO;
using System.Linq;
using System.Text;

namespace LightTools
{
    // O-004 发布前稳定性的验收测试（PO 依据验收标准编写，实现方不得修改）。
    // 快捷键被占用、托盘提示、多显示器、录音中退出或注销需要真实桌面环境，由 Gemini 的 U-004 覆盖。
    // 损坏的截图历史图片已由 LightCapture.SelfTests “unreadable history image is skipped …” 覆盖。
    internal static class StabilityTests
    {
        private static void Require(bool value, string message) { if (!value) throw new Exception(message); }

        // 三个模块的数据目录与共享 API 路径都指向本测试的目录，结束后恢复。
        private static void WithDataDirs(string tools, string capture, string audio, Action body)
        {
            string oldTools = Program.DataDir, oldCapture = LightCapture.Program.DataDir, oldAudio = LightAudio.Program.DataDir, oldShared = LightCapture.AiSettingsStore.SharedPath;
            try
            {
                Program.DataDir = tools; LightCapture.Program.DataDir = capture; LightAudio.Program.DataDir = audio;
                LightCapture.AiSettingsStore.SharedPath = Path.Combine(tools, "ai-settings.json");
                body();
            }
            finally { Program.DataDir = oldTools; LightCapture.Program.DataDir = oldCapture; LightAudio.Program.DataDir = oldAudio; LightCapture.AiSettingsStore.SharedPath = oldShared; }
        }
        private static string Fresh(string evidence, string name)
        { string dir = Path.Combine(evidence, "stability-" + name + "-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); return dir; }

        // 运行时拼出形似真实密钥的假值，避免源码里出现会被密钥扫描拦下的字面量。
        private static string FakeKey() { return "sk" + "-" + "fixture-o004-" + Guid.NewGuid().ToString("N"); }

        private static byte[] Wave(int seconds)
        {
            const int rate = 48000, channels = 2; int data = rate * channels * 2 * seconds;
            using (MemoryStream memory = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(memory))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(data); w.Write(new byte[data]); w.Flush();
                return memory.ToArray();
            }
        }

        internal static void Run(Action<string, Action> test, string evidence)
        {
            test("O-004 first run without any data directory starts cleanly", delegate
            {
                string root = Path.Combine(Fresh(evidence, "first-run"), "not-created-yet");
                string tools = Path.Combine(root, "LightTools"), capture = Path.Combine(root, "LightCapture"), audio = Path.Combine(root, "LightAudio");
                WithDataDirs(tools, capture, audio, delegate
                {
                    Program.Log("o004-first-run");
                    Require(File.Exists(Path.Combine(tools, "activity.log")) && File.ReadAllText(Path.Combine(tools, "activity.log")).Contains("o004-first-run"), "first log line not written");
                    LightCapture.AiSettings settings = LightCapture.AiSettingsStore.CurrentUser().Load();
                    Require(!settings.Enabled && String.IsNullOrEmpty(settings.ApiKey), "missing AI settings must load as disabled defaults");
                    LightCapture.HistoryStore history = new LightCapture.HistoryStore(Path.Combine(capture, "History"), Path.Combine(capture, "retention-days.txt"));
                    Require(history.Files().Length == 0 && history.KeepDays == 1, "fresh history must be empty and keep one day");
                    Require(new LightAudio.ClipStore(Path.Combine(audio, "Recordings")).List().Length == 0, "fresh recordings must be empty");
                    LightCapture.ToolbarPreferences toolbar = new LightCapture.ToolbarPreferences(Path.Combine(capture, "toolbar.settings"));
                    Require(toolbar.FontSize == LightCapture.TextSize.Default && toolbar.SelectedColor == 0, "fresh toolbar must use defaults");
                });
            });
            test("O-004 logging never throws when the data directory cannot be created", delegate
            {
                string blocker = Path.Combine(Fresh(evidence, "unwritable"), "blocker");
                File.WriteAllText(blocker, "a file where the data directory should be");
                WithDataDirs(Path.Combine(blocker, "LightTools"), Path.Combine(blocker, "LightCapture"), Path.Combine(blocker, "LightAudio"), delegate
                {
                    Program.Log("o004-unwritable");
                    LightCapture.Program.Log("o004-unwritable");
                    LightAudio.Program.Log("o004-unwritable");
                    LightCapture.AiSettings settings = LightCapture.AiSettingsStore.CurrentUser().Load();
                    Require(!settings.Enabled, "unreachable settings must load as defaults");
                });
                Require(File.ReadAllText(blocker).StartsWith("a file where", StringComparison.Ordinal), "the blocking file was overwritten");
            });
            test("O-004 damaged line-based settings fall back to defaults without throwing", delegate
            {
                string dir = Fresh(evidence, "line-settings");
                byte[] garbage = Enumerable.Range(0, 512).Select(i => (byte)((i * 37 + 11) % 256)).ToArray();
                string toolbarFile = Path.Combine(dir, "toolbar.settings");
                File.WriteAllBytes(toolbarFile, garbage);
                LightCapture.ToolbarPreferences toolbar = new LightCapture.ToolbarPreferences(toolbarFile);
                Require(toolbar.FontSize == LightCapture.TextSize.Default && toolbar.SelectedColor == 0, "garbage toolbar settings must give defaults");
                Require(toolbar.Pinned[0] != toolbar.Pinned[1], "pinned tools must stay distinct");
                foreach (string bad in new[] { "", "abc", "-5", "0", "99999", "7days" })
                {
                    string retention = Path.Combine(dir, "retention-days.txt");
                    File.WriteAllText(retention, bad);
                    Require(new LightCapture.HistoryStore(Path.Combine(dir, "History"), retention).KeepDays == 1, "invalid retention '" + bad + "' must fall back to 1 day");
                }
                string binary = Path.Combine(dir, "retention-binary.txt"); File.WriteAllBytes(binary, garbage);
                Require(new LightCapture.HistoryStore(Path.Combine(dir, "History"), binary).KeepDays == 1, "binary retention file must fall back to 1 day");
                Require(File.ReadAllBytes(toolbarFile).SequenceEqual(garbage), "reading must not rewrite the damaged file");
            });
            test("O-004 unreadable AI settings still fail closed with an actionable message", delegate
            {
                string dir = Fresh(evidence, "ai-closed");
                string path = Path.Combine(dir, "ai-settings.json"); File.WriteAllText(path, "{broken");
                bool failedClosed = false;
                try { new LightCapture.AiSettingsStore(path).Load(); }
                catch (InvalidOperationException e) { failedClosed = e.Message.Contains("设置"); }
                Require(failedClosed, "unreadable AI settings must raise an actionable InvalidOperationException");
                Require(File.ReadAllText(path) == "{broken", "loading must not modify the unreadable file");
            });
            test("O-004 saving over unreadable AI settings keeps the old file as .corrupt and logs it", delegate
            {
                string tools = Fresh(evidence, "ai-preserve"), capture = Path.Combine(tools, "capture"), audio = Path.Combine(tools, "audio");
                Directory.CreateDirectory(capture); Directory.CreateDirectory(audio);
                WithDataDirs(tools, capture, audio, delegate
                {
                    string path = LightCapture.AiSettingsStore.SharedPath;
                    File.WriteAllText(path, "{broken");
                    string key = FakeKey();
                    LightCapture.AiSettingsStore store = LightCapture.AiSettingsStore.CurrentUser();
                    store.Save(new LightCapture.AiSettings { Enabled = true, ApiKey = key });
                    Require(store.Load().ApiKey == key, "new settings not saved");
                    string[] kept = Directory.GetFiles(tools, "ai-settings.json.corrupt-*");
                    Require(kept.Length == 1, "exactly one .corrupt copy expected, found " + kept.Length);
                    Require(File.ReadAllText(kept[0]) == "{broken", "the .corrupt copy must keep the original bytes");
                    string log = Path.Combine(capture, "activity.log");
                    Require(File.Exists(log) && File.ReadAllLines(log).Any(line => line.Contains("ai-settings") && line.Contains("corrupt")), "recovery must be logged in the capture activity log");
                    Require(!File.ReadAllText(log).Contains(key), "the API key must never be logged");
                });
            });
            test("O-004 saving over readable AI settings does not create a .corrupt copy", delegate
            {
                string dir = Fresh(evidence, "ai-normal");
                LightCapture.AiSettingsStore store = new LightCapture.AiSettingsStore(Path.Combine(dir, "ai-settings.json"));
                store.Save(new LightCapture.AiSettings { Enabled = true, ApiKey = FakeKey() });
                store.Save(new LightCapture.AiSettings { Enabled = false, ApiKey = FakeKey() });
                Require(Directory.GetFiles(dir, "*.corrupt-*").Length == 0, "a valid settings file must be replaced, not kept as corrupt");
            });
            test("O-004 damaged recordings are skipped, kept on disk, and valid ones still listed", delegate
            {
                string dir = Fresh(evidence, "clips");
                LightAudio.ClipStore store = new LightAudio.ClipStore(dir);
                string valid = Path.Combine(dir, "audio_20261209_100000_000_a1b2c3.wav"); File.WriteAllBytes(valid, Wave(1));
                string[] damaged =
                {
                    Path.Combine(dir, "audio_20261209_100001_000_000000.wav"),
                    Path.Combine(dir, "audio_20261209_100002_000_111111.wav"),
                    Path.Combine(dir, "audio_20261209_100003_000_222222.wav"),
                    Path.Combine(dir, "audio_20261209_100004_000_333333.wav")
                };
                File.WriteAllBytes(damaged[0], new byte[0]);
                File.WriteAllBytes(damaged[1], Enumerable.Range(0, 100).Select(i => (byte)(i * 7)).ToArray());
                File.WriteAllBytes(damaged[2], Wave(1).Take(20).ToArray());
                byte[] rifx = Wave(1); rifx[3] = (byte)'X'; File.WriteAllBytes(damaged[3], rifx);
                LightAudio.Clip[] clips = store.List();
                Require(clips.Length == 1 && String.Equals(clips[0].Path, valid, StringComparison.OrdinalIgnoreCase), "only the valid recording should be listed");
                Require(damaged.All(File.Exists), "damaged recordings must not be deleted");
            });
        }
    }
}
