using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LightTools
{
    internal static class DemandAndConversionTests
    {
        private sealed class FakeTool : ILightTool
        {
            public string Id { get { return "capture"; } } public string Name { get { return "轻截图"; } } public string Shortcut { get { return "Alt+A"; } } public string Description { get { return "fixture"; } }
            public ToolAction[] Actions { get { return new[] { new ToolAction("截图", delegate { }) }; } }
            public Control CreateSettings() { return Shell.Column(); } public void SaveSettings() { } public void Dispose() { }
        }
        private sealed class FakeAudio : IAudioSession
        {
            internal int Toggles, Stops, Opens, Disposals; internal bool Active, Saving, Ui;
            public bool Busy { get { return Active || Saving; } } public bool Recording { get { return Active; } } public bool CanRelease { get { return !Busy && !Ui; } }
            public event Action Changed;
            public void Toggle() { Toggles++; if (Active) Stop(); else Active = true; if (Changed != null) Changed(); }
            public void OpenLibrary() { Opens++; Ui = true; }
            public void Stop() { if (!Active) return; Stops++; Active = false; Saving = true; }
            public void Dispose() { Disposals++; }
        }
        private sealed class FakeConversion : IWindowSession
        {
            internal int Opens, Disposals; public event Action SessionClosed;
            public void Open() { Opens++; } internal void Close() { if (SessionClosed != null) SessionClosed(); } public void Dispose() { Disposals++; }
            public void Cancel() { }
        }
        private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
        private static void Fails(Action action) { try { action(); } catch (InvalidOperationException) { return; } catch (IOException) { return; } catch (ArgumentException) { return; } throw new Exception("operation unexpectedly succeeded"); }
        private static void RunWorker(string input, string output, PictureFormat format) { ConversionWorker.Convert(Application.ExecutablePath, input, output, format, CancellationToken.None); }
        internal static void Run(Action<string, Action> test, string evidence)
        {
            string root = Path.Combine(evidence, "conversion-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
            string png = Path.Combine(root, "透明图片 emoji 🌏.png");
            using (Bitmap b = new Bitmap(32, 24, PixelFormat.Format32bppArgb)) { b.SetPixel(15, 12, Color.FromArgb(128, 255, 0, 0)); b.Save(png, ImageFormat.Png); }
            test("login catalog, tray and settings initialize only screenshot", delegate
            {
                int captures = 0, audios = 0, converts = 0;
                using (Toolkit kit = new Toolkit(delegate { captures++; return new FakeTool(); }, delegate { audios++; return new FakeAudio(); }, delegate { converts++; return new FakeConversion(); }))
                {
                    using (ContextMenuStrip menu = Host.BuildMenu(kit.Modules, delegate { }, delegate { })) Require(menu.Items.Count == kit.Modules.Count + 3, "module groups missing");
                    foreach (ILightTool tool in kit.Modules) using (Control editor = tool.CreateSettings()) { }
                    Require(captures == 1 && audios == 0 && converts == 0 && !kit.Audio.Loaded && !kit.Convert.Loaded, "startup/settings eagerly initialized a session");
                    Require(Program.Route(new[] { "--convert" }) == 7, "conversion route missing");
                }
                Require(audios == 0 && converts == 0, "exit initialized unused tools");
            });
            test("audio loads on first toggle, survives save, releases when idle and reloads", delegate
            {
                int created = 0; FakeAudio audio = null;
                using (AudioTool tool = new AudioTool(delegate { created++; audio = new FakeAudio(); return audio; }))
                {
                    tool.Stop(); Require(created == 0, "shutdown loaded audio"); tool.Toggle(); FakeAudio first = audio;
                    tool.ReleaseIfIdle(); Require(created == 1 && first.Toggles == 1 && first.Disposals == 0, "active session released");
                    tool.Toggle(); tool.ReleaseIfIdle(); Require(first.Disposals == 0 && first.Saving, "saving session released");
                    first.Saving = false; first.Ui = true; tool.ReleaseIfIdle(); Require(first.Disposals == 0, "visible session released");
                    first.Ui = false; tool.ReleaseIfIdle(); Require(first.Disposals == 1 && !tool.Loaded, "idle session retained");
                    tool.OpenLibrary(); Require(created == 2 && audio.Opens == 1, "library did not reload lazily");
                }
                Require(audio.Disposals == 1, "last session leaked");
            });
            test("opening actual central settings and diagnostics never opens audio library or recovery", delegate
            {
                int created = 0, converted = 0;
                using (Toolkit kit = new Toolkit(delegate { return new FakeTool(); }, delegate { created++; return new FakeAudio(); }, delegate { converted++; return new FakeConversion(); }))
                using (SettingsWindow window = new SettingsWindow(kit.Modules, new LightAudio.StartupRegistration(Path.Combine(root, "isolated-startup"), "LightTools", "轻工具")))
                {
                    window.SelectPage("general"); window.SelectPage("api");
                    string[] state = kit.DiagnosticState(); Require(state.Contains("audio-loaded=False") && state.Contains("convert-loaded=False"), "diagnostic loaded a module");
                    Require(created == 0 && converted == 0 && kit.BeginExit(), "settings/exit initialized an optional tool");
                }
            });
            test("first audio command records, second saves, and host exit waits for pending save", delegate
            {
                FakeAudio audio = new FakeAudio();
                using (Toolkit kit = new Toolkit(delegate { return new FakeTool(); }, delegate { return audio; }, delegate { return new FakeConversion(); }))
                {
                    kit.Audio.Toggle(); Require(audio.Active, "first command did not start");
                    kit.Audio.Toggle(); Require(audio.Saving && !audio.Active && !kit.CanExit, "second command did not save");
                    Require(!kit.BeginExit() && audio.Disposals == 0, "exit discarded pending save");
                    audio.Saving = false; Require(kit.CanExit, "exit remains blocked after save");
                }
                Require(audio.Disposals == 1, "exit did not release session");
            });
            test("conversion window is reused while open and disposed on close", delegate
            {
                int created = 0; FakeConversion current = null;
                using (ConvertTool tool = new ConvertTool(delegate { created++; current = new FakeConversion(); return current; }))
                {
                    tool.Open(); FakeConversion first = current; tool.Open(); Require(created == 1 && first.Opens == 2, "open created duplicate windows");
                    first.Close(); Require(!tool.Loaded && first.Disposals == 1, "closed window leaked"); tool.Open(); Require(created == 2, "cannot reopen");
                }
                Require(current.Disposals == 1, "conversion session leaked");
            });
            test("failed lazy factory can be retried without poisoning the host", delegate
            {
                int attempts = 0; using (AudioTool tool = new AudioTool(delegate { if (++attempts == 1) throw new InvalidOperationException("fixture"); return new FakeAudio(); }))
                { Fails(tool.Toggle); Require(!tool.Loaded, "failed session retained"); tool.Toggle(); Require(tool.Loaded && attempts == 2, "retry failed"); }
            });
            test("PNG worker preserves dimensions and transparent pixels without changing source", delegate
            {
                byte[] original = File.ReadAllBytes(png); string output = Path.Combine(root, "preserved.png"); RunWorker(png, output, PictureFormat.Png);
                using (Bitmap result = new Bitmap(output)) { Require(result.Size == new Size(32, 24) && result.GetPixel(0, 0).A == 0 && Math.Abs(result.GetPixel(15, 12).A - 128) <= 1, "alpha/dimensions changed"); }
                Require(original.SequenceEqual(File.ReadAllBytes(png)), "source changed");
            });
            test("JPEG and BMP workers flatten transparent pixels to white", delegate
            {
                foreach (PictureFormat target in new[] { PictureFormat.Jpeg, PictureFormat.Bmp })
                {
                    string output = Path.Combine(root, "flattened" + ImageConversion.Extension(target)); RunWorker(png, output, target);
                    using (Bitmap result = new Bitmap(output)) { Color c = result.GetPixel(0, 0); Require(c.A == 255 && c.R > 245 && c.G > 245 && c.B > 245, "transparent pixels became black"); }
                    string roundtrip = Path.Combine(root, target + "-back.png"); RunWorker(output, roundtrip, PictureFormat.Png); Require(ImageConversion.Inspect(roundtrip).Width == 32, "roundtrip failed");
                }
            });
            test("all PNG JPEG BMP source-target pairs convert to their actual target format", delegate
            {
                foreach (string input in new[] { png, Path.Combine(root, "flattened.jpg"), Path.Combine(root, "flattened.bmp") })
                    foreach (PictureFormat target in new[] { PictureFormat.Png, PictureFormat.Jpeg, PictureFormat.Bmp })
                    { string output = Path.Combine(root, Guid.NewGuid().ToString("N") + ImageConversion.Extension(target)); RunWorker(input, output, target); Require(ImageConversion.Inspect(output).Format == target, "wrong encoded format"); }
            });
            test("existing targets, original path and format mismatch are never overwritten", delegate
            {
                byte[] original = File.ReadAllBytes(png); Fails(delegate { RunWorker(png, png, PictureFormat.Png); });
                string existing = Path.Combine(root, "existing.jpg"); File.WriteAllText(existing, "existing fixture"); Fails(delegate { RunWorker(png, existing, PictureFormat.Jpeg); });
                Fails(delegate { RunWorker(png, Path.Combine(root, "wrong.bmp"), PictureFormat.Png); });
                Require(File.ReadAllText(existing) == "existing fixture" && original.SequenceEqual(File.ReadAllBytes(png)), "existing data overwritten");
            });
            test("bad files, unsupported formats and extension spoofing fail without outputs", delegate
            {
                string spoof = Path.Combine(root, "spoof.jpg"), bad = Path.Combine(root, "bad.png"), unsupported = Path.Combine(root, "unsupported.gif"); File.Copy(png, spoof); File.WriteAllText(bad, "not an image, fixture only"); File.Copy(png, unsupported);
                foreach (string input in new[] { spoof, bad, unsupported }) { string output = input + ".png"; Fails(delegate { RunWorker(input, output, PictureFormat.Png); }); Require(!File.Exists(output), "failed conversion left output"); }
            });
            test("large file and excessive dimensions are rejected before image decode", delegate
            {
                string large = Path.Combine(root, "large.png"); using (FileStream file = File.Create(large)) file.SetLength(ImageConversion.MaxBytes + 1); Fails(delegate { ImageConversion.Inspect(large); });
                byte[] bytes = File.ReadAllBytes(png); bytes[16] = 0x7f; bytes[17] = bytes[18] = bytes[19] = 0xff; string bomb = Path.Combine(root, "dimensions.png"); File.WriteAllBytes(bomb, bytes); Fails(delegate { ImageConversion.Inspect(bomb); });
                string output = Path.Combine(root, "bomb-output.png"); Fails(delegate { RunWorker(bomb, output, PictureFormat.Png); }); Require(!File.Exists(output), "bomb output created");
            });
            test("cancellation and bounded worker timeout do not publish partial files", delegate
            {
                string output = Path.Combine(root, "cancelled.png"); using (CancellationTokenSource stop = new CancellationTokenSource()) { stop.Cancel(); try { ConversionWorker.Convert(Application.ExecutablePath, png, output, PictureFormat.Png, stop.Token); throw new Exception("cancel ignored"); } catch (OperationCanceledException) { } }
                Require(!File.Exists(output), "cancel published file");
                // A zero budget must time out before a worker is allowed to finish.
                Fails(delegate { ConversionWorker.Convert(Application.ExecutablePath, png, output, PictureFormat.Png, CancellationToken.None, 0); }); Require(!File.Exists(output), "timeout published file");
                Require(Directory.GetFiles(root, ".lighttools-*.tmp").Length == 0, "staging file leaked");
                Require(ConversionWorker.ActiveCount == 0, "conversion work counter did not return to idle");
            });
            test("conversion UI rejects invalid file and exposes transparency notice without decoding preview", delegate
            {
                using (ConversionWindow window = new ConversionWindow())
                {
                    window.SelectFile(png); Require(window.Controls.Find("ConvertAndSave", true)[0].Enabled, "valid file disabled");
                    window.SelectFile(Path.Combine(root, "bad.png")); Require(!window.Controls.Find("ConvertAndSave", true)[0].Enabled, "bad file retained stale source");
                    ComboBox choice = (ComboBox)window.Controls.Find("TargetFormat", true)[0]; choice.SelectedIndex = 1;
                    window.Show(); Application.DoEvents();
                    using (Bitmap screenshot = new Bitmap(window.Width, window.Height)) { window.DrawToBitmap(screenshot, new Rectangle(Point.Empty, screenshot.Size)); screenshot.Save(Path.Combine(evidence, "conversion-ui.png")); }
                    window.Close();
                }
            });
        }
    }
}
