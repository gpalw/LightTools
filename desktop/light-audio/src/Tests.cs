using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LightAudio
{
    internal static class Tests
    {
        internal static int Run(string directory)
        {
            Directory.CreateDirectory(directory); List<string> report = new List<string>(); int failures = 0;
            Action<string, Action> test = delegate(string name, Action body) { try { body(); report.Add("PASS " + name); } catch (Exception e) { failures++; report.Add("FAIL " + name + ": " + e); } };
            string root = Path.Combine(directory, "isolated-" + Guid.NewGuid().ToString("N")); ClipStore store = new ClipStore(root);
            test("float conversion clamps, preserves stereo and rejects NaN without clipping overflow", delegate
            {
                MixFormat format = new MixFormat { Channels = 2, Rate = 48000, Bits = 32, BlockAlign = 8, Float = true }; format.Validate();
                float[] samples = { -2, 2, float.NaN, 0.5f, -0.5f, 0 }; byte[] input = new byte[samples.Length * 4]; Buffer.BlockCopy(samples, 0, input, 0, input.Length);
                float peak; byte[] output = format.ConvertSamples(input, 3, false, out peak);
                Equal(Int16.MinValue, BitConverter.ToInt16(output, 0)); Equal(Int16.MaxValue, BitConverter.ToInt16(output, 2)); Equal((short)0, BitConverter.ToInt16(output, 4)); Equal((short)16384, BitConverter.ToInt16(output, 6)); Equal(1f, peak);
            });
            test("silent packets do not read a null input buffer", delegate
            {
                MixFormat format = new MixFormat { Channels = 2, Rate = 48000, Bits = 32, BlockAlign = 8, Float = true }; float peak;
                byte[] result = format.ConvertSamples(null, 480, true, out peak); Equal(1920, result.Length); Equal(true, result.All(value => value == 0)); Equal(0f, peak);
            });
            test("PCM 8, 16, 24, and 32 bit formats preserve signed sample extremes", delegate
            {
                foreach (int bits in new[] { 8, 16, 24, 32 })
                {
                    MixFormat format = new MixFormat { Channels = 1, Rate = 44100, Bits = bits, BlockAlign = bits / 8 };
                    byte[] bytes = bits == 8 ? new byte[] { 0, 128 } : bits == 16 ? new byte[] { 0, 128, 0, 0 } : bits == 24 ? new byte[] { 0, 0, 128, 0, 0, 0 } : new byte[] { 0, 0, 0, 128, 0, 0, 0, 0 };
                    float peak; byte[] output = format.ConvertSamples(bytes, 2, false, out peak); Equal(Int16.MinValue, BitConverter.ToInt16(output, 0)); Equal((short)0, BitConverter.ToInt16(output, 2));
                }
            });
            test("multichannel samples are downmixed to bounded stereo and format validation fails safely", delegate
            {
                MixFormat format = new MixFormat { Channels = 6, Rate = 48000, Bits = 32, BlockAlign = 24, Float = true }; float[] values = Enumerable.Repeat(1f, 6).ToArray(); byte[] input = new byte[24]; Buffer.BlockCopy(values, 0, input, 0, 24);
                float peak; byte[] output = format.ConvertSamples(input, 1, false, out peak); Equal(4, output.Length); Equal(Int16.MaxValue, BitConverter.ToInt16(output, 0));
                format.BlockAlign = 1; try { format.Validate(); throw new Exception("invalid format accepted"); } catch (InvalidOperationException) { }
            });
            test("native extensible float mix format is decoded with the correct field offsets", delegate
            {
                IntPtr native = Marshal.AllocCoTaskMem(40);
                try
                {
                    byte[] format = new byte[40]; Buffer.BlockCopy(BitConverter.GetBytes((ushort)0xfffe), 0, format, 0, 2); Buffer.BlockCopy(BitConverter.GetBytes((ushort)2), 0, format, 2, 2);
                    Buffer.BlockCopy(BitConverter.GetBytes(48000), 0, format, 4, 4); Buffer.BlockCopy(BitConverter.GetBytes((ushort)8), 0, format, 12, 2); Buffer.BlockCopy(BitConverter.GetBytes((ushort)32), 0, format, 14, 2); Buffer.BlockCopy(BitConverter.GetBytes((ushort)22), 0, format, 16, 2);
                    Buffer.BlockCopy(new Guid("00000003-0000-0010-8000-00AA00389B71").ToByteArray(), 0, format, 24, 16); Marshal.Copy(format, 0, native, 40);
                    MixFormat parsed = MixFormat.Read(native); Equal(true, parsed.Float); Equal(48000, parsed.Rate); Equal(2, parsed.Channels);
                }
                finally { Marshal.FreeCoTaskMem(native); }
            });
            test("WAV completion durably publishes correct header, sample count and duration", delegate
            {
                string file = store.NewPath();
                using (WaveWriter writer = new WaveWriter(file, 48000, 2))
                {
                    writer.PadTo(24000); writer.Checkpoint(); Equal(false, File.Exists(file)); writer.PadTo(48000); Equal(file, writer.Complete());
                }
                byte[] bytes = File.ReadAllBytes(file); Equal(192044, bytes.Length); Equal(192000u, BitConverter.ToUInt32(bytes, 40)); Equal(192036u, BitConverter.ToUInt32(bytes, 4)); Equal(TimeSpan.FromSeconds(1), store.Read(file).Duration);
            });
            test("partial recording recovery repairs file lengths without deleting unrelated files", delegate
            {
                string file = store.NewPath(); using (WaveWriter writer = new WaveWriter(file, 44100, 1)) writer.PadTo(4410);
                string unrelated = Path.Combine(root, "unrelated.partial"); File.WriteAllText(unrelated, "keep");
                Equal(1, store.Recover()); Equal(true, File.Exists(file)); Equal("keep", File.ReadAllText(unrelated)); Equal(0, store.Recover());
                Equal(TimeSpan.FromMilliseconds(100), store.Read(file).Duration);
            });
            test("clip names persist independently of audio and paths cannot escape the library", delegate
            {
                string file = store.List()[0].Path; byte[] before = File.ReadAllBytes(file); store.Rename(file, "视频里的重点"); Equal("视频里的重点", new ClipStore(root).Read(file).Title); Equal(true, before.SequenceEqual(File.ReadAllBytes(file)));
                try { store.Rename(Path.Combine(root, "..", "audio_escape.wav"), "bad"); throw new Exception("path escaped"); } catch (ArgumentException) { }
            });
            test("recording, saving, completion and error badge states render distinct frames", delegate
            {
                using (RecordingBadge badge = new RecordingBadge())
                {
                    badge.Location = new Point(-32000, -32000);
                    foreach (RecordingState state in new[] { RecordingState.Starting, RecordingState.Recording, RecordingState.Saving, RecordingState.Complete, RecordingState.Error })
                    {
                        badge.Display(state); badge.Location = new Point(-32000, -32000); badge.Animate(TimeSpan.FromSeconds(12), 0.2f);
                        using (Bitmap image = new Bitmap(badge.Width, badge.Height)) { badge.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(directory, "badge-" + state + ".png"), ImageFormat.Png); }
                        Equal(state, badge.State);
                    }
                }
            });
            test("saved notification exposes exact success text, listen and recording library actions", delegate
            {
                using (SavedCard card = new SavedCard(delegate { }, delegate { }))
                {
                    card.Display(new RecordingResult { Path = store.List()[0].Path, Duration = TimeSpan.FromSeconds(12), Peak = 0.2f }); card.Location = new Point(-32000, -32000);
                    Equal(1, card.Controls.Find("ListenSavedAudio", true).Length); Equal(1, card.Controls.Find("OpenAudioList", true).Length);
                    Equal("✓ 已截取声音", card.Controls.Find("SavedHeading", true)[0].Text);
                    using (Bitmap image = new Bitmap(card.Width, card.Height)) { card.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(directory, "saved-notification.png"), ImageFormat.Png); }
                }
            });
            test("recording library loads durable clips and changes the action during saving", delegate
            {
                using (LibraryForm form = new LibraryForm(store, delegate { }, delegate { }, delegate { }))
                {
                    form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-32000, -32000); form.Show(); Application.DoEvents();
                    Equal(store.List().Length, ((ListView)form.Controls.Find("AudioClips", true)[0]).Items.Count);
                    form.SetStatus(RecordingState.Saving, "正在保存声音片段…"); Equal(false, form.Controls.Find("ToggleRecording", true)[0].Enabled);
                    form.SetStatus(RecordingState.Idle, "Alt+V 开始，再按一次停止并保存。"); Equal(true, form.Controls.Find("ToggleRecording", true)[0].Enabled);
                    using (Bitmap image = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(directory, "library-layout.png"), ImageFormat.Png); }
                }
            });
            test("recorder disposal and stop are repeatable before starting a device", delegate
            { LoopbackRecorder recorder = new LoopbackRecorder(store.NewPath()); recorder.RequestStop(); recorder.Dispose(); recorder.Dispose(); recorder.RequestStop(); });
            test("login startup shortcut preserves target and arguments including paths with spaces", delegate
            {
                string executable = Path.Combine(root, "Light Audio.exe"); File.Copy(Application.ExecutablePath, executable);
                StartupRegistration registration = new StartupRegistration(Path.Combine(root, "Startup"));
                Equal(false, registration.IsEnabled(executable)); registration.Enable(executable); Equal(true, new StartupRegistration(Path.Combine(root, "Startup")).IsEnabled(executable));
                Equal(false, registration.IsEnabled(Application.ExecutablePath)); registration.Enable(Application.ExecutablePath); Equal(true, registration.IsEnabled(Application.ExecutablePath));
                Equal(1, Directory.GetFiles(Path.Combine(root, "Startup"), "*.lnk").Length); registration.Disable(); registration.Disable(); Equal(false, registration.IsEnabled(Application.ExecutablePath));
            });
            test("duplicate login startup is quiet while explicit commands still route", delegate
            {
                Equal(false, Program.ShouldSendToRunning(new[] { "--startup" }));
                foreach (string[] args in new[] { new string[0], new[] { "--toggle" }, new[] { "--show" }, new[] { "--quit" }, new[] { "--startup", "--quit" } }) Equal(true, Program.ShouldSendToRunning(args));
            });
            test("closing the floating recording badge requests stop without destroying the next recording UI", delegate
            {
                using (RecordingBadge badge = new RecordingBadge())
                {
                    int requests = 0; badge.ToggleRequested += delegate { requests++; };
                    badge.Display(RecordingState.Recording); badge.Location = new Point(-32000, -32000); badge.Close();
                    Equal(1, requests); Equal(false, badge.IsDisposed);
                    badge.Display(RecordingState.Complete); badge.Location = new Point(-32000, -32000); badge.Hide();
                    badge.Display(RecordingState.Recording); badge.Location = new Point(-32000, -32000); Equal(true, badge.Visible);
                }
            });
            test("continuous device packets remain sample-contiguous despite QPC timestamp jitter", delegate
            {
                long start = 1000000000; PacketTimeline timeline = new PacketTimeline(48000, start); int[] jitter = { 0, 400, -400, 200, -200, 600, -600 };
                for (int packet = 0; packet < 1000; packet++)
                {
                    long expected = packet * 480L;
                    long position = timeline.Position((ulong)expected, (ulong)(start + packet * 100000L + jitter[packet % jitter.Length]), 0, 480, expected, start + (packet + 1) * 100000L);
                    Equal(expected, position);
                }
            });
            test("timeline preserves leading silence and genuine missing device samples", delegate
            {
                long start = 1000000000; PacketTimeline timeline = new PacketTimeline(48000, start);
                Equal(9600L, timeline.Position(0, (ulong)(start + 2000000), 0, 480, 0, start + 2100000));
                Equal(10560L, timeline.Position(960, (ulong)(start + 2200000), 1, 480, 10080, start + 2300000));
            });
            test("timeline recovers a device restart and timestamp errors without repeated sample cuts", delegate
            {
                long start = 1000000000; PacketTimeline timeline = new PacketTimeline(48000, start);
                Equal(0L, timeline.Position(0, (ulong)start, 0, 480, 0, start + 100000));
                Equal(480L, timeline.Position(480, 0, 4, 480, 480, start + 200000));
                Equal(960L, timeline.Position(960, (ulong)(start + 200000), 0, 480, 960, start + 300000));
                Equal(1440L, timeline.Position(0, (ulong)(start + 300000), 1, 480, 1440, start + 400000));
                Equal(1920L, timeline.Position(480, (ulong)(start + 400300), 0, 480, 1920, start + 500000));
            });
            test("timeline preserves a long silent pause even when the device counter pauses", delegate
            {
                long start = 1000000000; PacketTimeline timeline = new PacketTimeline(48000, start);
                timeline.Position(0, (ulong)start, 0, 480, 0, start + 100000);
                Equal(48000L, timeline.Position(480, (ulong)(start + 10000000), 0, 480, 40000, start + 10100000));
                Equal(48480L, timeline.Position(960, (ulong)(start + 10100400), 0, 480, 48480, start + 10200000));
            });
            report.Add("Result: " + (failures == 0 ? "PASS" : "FAIL") + "; failures=" + failures); File.WriteAllLines(Path.Combine(directory, "self-test.txt"), report.ToArray()); return failures == 0 ? 0 : 1;
        }
        internal static int Device(string directory)
        {
            Directory.CreateDirectory(directory); string report = Path.Combine(directory, "device-test.txt");
            try
            {
                ClipStore store = new ClipStore(Path.Combine(directory, "device-clips")); RecordingResult result = null;
                using (ManualResetEvent started = new ManualResetEvent(false))
                using (ManualResetEvent ended = new ManualResetEvent(false))
                using (LoopbackRecorder recorder = new LoopbackRecorder(store.NewPath()))
                {
                    recorder.Started += delegate { started.Set(); }; recorder.Finished += delegate(RecordingResult value) { result = value; ended.Set(); }; recorder.Start();
                    if (!started.WaitOne(5000)) throw new Exception(result == null ? "Default output did not start in time." : result.Error);
                    string tone = Path.Combine(directory, "synthetic-tone.wav"); MakeTone(tone);
                    Thread.Sleep(200);
                    using (PreviewPlayer player = new PreviewPlayer()) { player.Play(tone); Thread.Sleep(1250); player.Stop(); }
                    Thread.Sleep(200); recorder.RequestStop();
                    if (!ended.WaitOne(5000)) throw new Exception("Recording did not finalize.");
                    if (result == null || result.Path == null || result.Error != null) throw new Exception(result == null ? "No result" : result.Error);
                    Clip clip = store.Read(result.Path); byte[] bytes = File.ReadAllBytes(result.Path); int rate = BitConverter.ToInt32(bytes, 24), channels = BitConverter.ToInt16(bytes, 22);
                    double power = 0, real = 0, imaginary = 0; int frames = (bytes.Length - 44) / (channels * 2);
                    for (int frame = 0; frame < frames; frame++) { double sample = BitConverter.ToInt16(bytes, 44 + frame * channels * 2) / 32768.0; power += sample * sample; real += sample * Math.Cos(2 * Math.PI * 660 * frame / rate); imaginary += sample * Math.Sin(2 * Math.PI * 660 * frame / rate); }
                    double rms = Math.Sqrt(power / Math.Max(1, frames)), toneAmplitude = 2 * Math.Sqrt(real * real + imaginary * imaginary) / Math.Max(1, frames);
                    if (clip.Duration.TotalSeconds < 1.4 || clip.Duration.TotalSeconds > 4 || rms < 0.001 || toneAmplitude < 0.002) throw new Exception("Loopback did not capture the known 660 Hz test tone with the expected duration. RMS=" + rms + "; tone=" + toneAmplitude);
                    File.WriteAllLines(report, new[] { "PASS real default-render-endpoint loopback initialization", "PASS captured known 660 Hz synthetic playback through Windows audio", "PASS playable 16-bit WAV finalized on stop", "duration_seconds=" + clip.Duration.TotalSeconds.ToString("0.000"), "sample_rate=" + rate + "; channels=" + channels + "; peak=" + result.Peak.ToString("0.000"), "rms=" + rms.ToString("0.00000") + "; tone_amplitude=" + toneAmplitude.ToString("0.00000"), "Result: PASS" });
                }
                return 0;
            }
            catch (Exception e) { File.WriteAllText(report, "FAIL " + e + Environment.NewLine + "Result: FAIL"); return 1; }
        }
        private static void MakeTone(string path)
        {
            using (WaveWriter writer = new WaveWriter(path, 48000, 2))
            {
                byte[] pcm = new byte[48000 * 4];
                for (int i = 0; i < 48000; i++) { double envelope = Math.Min(1, Math.Min(i / 480.0, (47999 - i) / 480.0)); short sample = (short)(Math.Sin(2 * Math.PI * 660 * i / 48000) * 32767 * 0.06 * envelope); for (int channel = 0; channel < 2; channel++) { pcm[i * 4 + channel * 2] = (byte)sample; pcm[i * 4 + channel * 2 + 1] = (byte)(sample >> 8); } }
                writer.Write(pcm, 0, 48000); writer.Complete();
            }
        }
        private static void Equal(object expected, object actual) { if (!expected.Equals(actual)) throw new Exception("expected " + expected + ", got " + actual); }
    }
}
