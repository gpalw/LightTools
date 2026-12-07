using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace LightAudio
{
    internal sealed class RecordingResult
    {
        internal string Path, Error;
        internal TimeSpan Duration;
        internal float Peak;
        internal int Discontinuities;
        internal bool ReachedLimit;
    }
    internal sealed class LoopbackRecorder : IDisposable
    {
        private readonly string destination;
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private Thread worker;
        private long stopClock;
        private volatile float level;
        private volatile bool running;
        private int disposed;
        internal float Level { get { return level; } }
        internal bool Running { get { return running; } }
        internal event Action Started;
        internal event Action<RecordingResult> Finished;
        internal LoopbackRecorder(string path) { destination = path; }
        internal static long Clock() { return (long)(Stopwatch.GetTimestamp() * (10000000.0 / Stopwatch.Frequency)); }
        internal void Start()
        {
            if (worker != null) throw new InvalidOperationException("录音已经开始。");
            worker = new Thread(Capture) { IsBackground = true, Name = "LightAudio loopback" }; worker.SetApartmentState(ApartmentState.MTA); worker.Start();
        }
        internal void RequestStop()
        { if (Thread.VolatileRead(ref disposed) != 0) return; Interlocked.CompareExchange(ref stopClock, Clock(), 0); stop.Set(); }
        private void Capture()
        {
            IDeviceEnumerator enumerator = null; IDevice endpoint = null; IAudioClient client = null; ICaptureClient capture = null;
            IntPtr nativeFormat = IntPtr.Zero; WaveWriter writer = null; bool audioStarted = false; long startClock = 0;
            RecordingResult result = new RecordingResult();
            try
            {
                enumerator = (IDeviceEnumerator)new DeviceEnumerator(); AudioCom.Check(enumerator.GetDefaultAudioEndpoint(AudioCom.RenderEndpoint, AudioCom.MultimediaRole, out endpoint));
                Guid clientId = typeof(IAudioClient).GUID; object instance; AudioCom.Check(endpoint.Activate(ref clientId, 23, IntPtr.Zero, out instance)); client = (IAudioClient)instance;
                AudioCom.Check(client.GetMixFormat(out nativeFormat)); MixFormat format = MixFormat.Read(nativeFormat);
                // Shared-mode loopback taps the render endpoint's mix, without opening a microphone.
                AudioCom.Check(client.Initialize(AudioCom.SharedMode, AudioCom.LoopbackFlag, 1000000, 0, nativeFormat, IntPtr.Zero));
                Guid captureId = typeof(ICaptureClient).GUID; object service; AudioCom.Check(client.GetService(ref captureId, out service)); capture = (ICaptureClient)service;
                if (stop.WaitOne(0)) return;
                writer = new WaveWriter(destination, format.Rate, format.OutputChannels);
                startClock = Clock(); AudioCom.Check(client.Start()); audioStarted = running = true;
                PacketTimeline timeline = new PacketTimeline(format.Rate, startClock);
                if (Started != null) Started(); long lastCheckpoint = startClock;
                while (!stop.WaitOne(10))
                {
                    Drain(capture, writer, format, startClock, timeline, result);
                    long now = Clock();
                    // Advance silent gaps while retaining a short buffer for late audio packets.
                    writer.PadTo(Math.Max(0, (now - startClock - 1500000) * format.Rate / 10000000));
                    level *= 0.86f;
                    if (now - lastCheckpoint >= 10000000) { writer.Checkpoint(); lastCheckpoint = now; }
                    if (now - startClock >= 36000000000L) { result.ReachedLimit = true; RequestStop(); }
                }
                AudioCom.Check(client.Stop()); audioStarted = false;
                Drain(capture, writer, format, startClock, timeline, result);
                long end = Interlocked.Read(ref stopClock); writer.PadTo(Math.Max(0, (end - startClock) * format.Rate / 10000000));
                result.Duration = TimeSpan.FromSeconds(writer.Frames / (double)format.Rate); result.Path = writer.Complete();
            }
            catch (Exception e)
            {
                result.Error = FriendlyError(e);
                if (writer != null)
                    try
                    {
                        // Keep already captured samples playable when a device disappears.
                        if (writer.Frames > 0) { result.Path = writer.Complete(); result.Duration = TimeSpan.FromSeconds(new ClipStore(System.IO.Path.GetDirectoryName(destination)).Read(result.Path).Duration.TotalSeconds); }
                    }
                    catch { result.Error += " 未完成的片段会保留，下次启动时尝试恢复。"; }
            }
            finally
            {
                running = false; level = 0;
                if (audioStarted && client != null) try { client.Stop(); } catch { }
                if (writer != null) try { writer.Dispose(); } catch { }
                if (nativeFormat != IntPtr.Zero) Marshal.FreeCoTaskMem(nativeFormat);
                AudioCom.Release(capture); AudioCom.Release(client); AudioCom.Release(endpoint); AudioCom.Release(enumerator);
                if (Finished != null) Finished(result);
            }
        }
        private void Drain(ICaptureClient capture, WaveWriter writer, MixFormat format, long startClock, PacketTimeline timeline, RecordingResult result)
        {
            uint packet; AudioCom.Check(capture.GetNextPacketSize(out packet));
            while (packet != 0)
            {
                IntPtr data; uint frames, flags; ulong position, qpc;
                AudioCom.Check(capture.GetBuffer(out data, out frames, out flags, out position, out qpc));
                try
                {
                    if (frames == 0) break;
                    if (frames > format.Rate * 4) throw new InvalidOperationException("音频设备返回的数据块过大。");
                    bool silent = (flags & 2) != 0; byte[] input = null;
                    if (!silent) { if (data == IntPtr.Zero) throw new IOException("音频设备未返回数据。"); input = new byte[checked((int)frames * format.BlockAlign)]; Marshal.Copy(data, input, 0, input.Length); }
                    float peak; byte[] pcm = format.ConvertSamples(input, (int)frames, silent, out peak); level = Math.Max(level, peak); result.Peak = Math.Max(result.Peak, peak);
                    if ((flags & 1) != 0) result.Discontinuities++;
                    long desired = timeline.Position(position, qpc, flags, (int)frames, writer.Frames, Clock());
                    long stopAt = Interlocked.Read(ref stopClock);
                    long limit = stopAt == 0 ? Int64.MaxValue : Math.Max(0, (stopAt - startClock) * format.Rate / 10000000);
                    long end = Math.Min(limit, desired + frames), begin = Math.Max(writer.Frames, Math.Max(0, desired));
                    if (end > begin)
                    {
                        writer.PadTo(begin); int skip = checked((int)(begin - desired));
                        writer.Write(pcm, skip * format.OutputChannels * 2, checked((int)(end - begin)));
                    }
                }
                finally { if (frames > 0) AudioCom.Check(capture.ReleaseBuffer(frames)); }
                AudioCom.Check(capture.GetNextPacketSize(out packet));
            }
        }
        internal static string FriendlyError(Exception e)
        {
            int code = Marshal.GetHRForException(e);
            if (code == unchecked((int)0x80070490)) return "找不到默认播放设备，请先连接耳机或扬声器。";
            if (code == unchecked((int)0x88890004) || code == unchecked((int)0x88890026)) return "录音设备已断开或配置改变，请重新开始录音。";
            if (e is IOException || e is UnauthorizedAccessException) return "录音文件无法写入，请检查剩余空间和录音目录权限。";
            if (e is InvalidOperationException) return e.Message;
            return "无法录制当前播放设备，请检查 Windows 音频服务和输出设备后重试。";
        }
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Interlocked.CompareExchange(ref stopClock, Clock(), 0); stop.Set();
            if (worker != null && worker != Thread.CurrentThread) worker.Join(5000);
            if (worker == null || !worker.IsAlive) stop.Dispose();
        }
    }
}
