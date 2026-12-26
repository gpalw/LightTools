using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace LightTools
{
    // Descriptors are cheap. Only explicit actions call these factories.
    internal sealed class DemandSession<T> : IDisposable where T : class, IDisposable
    {
        private readonly Func<T> create;
        internal T Current { get; private set; }
        internal DemandSession(Func<T> factory) { create = factory; }
        internal T Get() { if (Current == null) Current = create(); return Current; }
        internal void Release() { T old = Current; Current = null; if (old != null) old.Dispose(); }
        public void Dispose() { Release(); }
    }

    internal interface IAudioSession : IDisposable
    {
        bool Busy { get; } bool Recording { get; } bool CanRelease { get; }
        event Action Changed;
        void Toggle(); void OpenLibrary(); void Stop();
    }

    internal sealed class AudioSession : IAudioSession
    {
        private readonly LightAudio.AudioApp app;
        internal AudioSession(bool hostHotkeyRegistered) { app = new LightAudio.AudioApp(false, true, hostHotkeyRegistered); }
        public bool Busy { get { return app.Busy; } }
        public bool Recording { get { return app.Recording; } }
        public bool CanRelease { get { return app.CanRelease; } }
        public event Action Changed { add { app.StatusChanged += value; } remove { app.StatusChanged -= value; } }
        public void Toggle() { app.Toggle(); }
        public void OpenLibrary() { app.OpenLibrary(null); }
        public void Stop() { app.StopForHost(); }
        public void Dispose() { app.Dispose(); }
    }

    internal sealed class AudioTool : ILightTool
    {
        private readonly DemandSession<IAudioSession> session;
        private Timer lifetime;
        internal event Action Changed;
        internal bool Loaded { get { return session.Current != null; } }
        internal bool Busy { get { return Loaded && session.Current.Busy; } }
        internal bool Recording { get { return Loaded && session.Current.Recording; } }
        internal AudioTool(Func<IAudioSession> create) { session = new DemandSession<IAudioSession>(create); }
        private IAudioSession Get()
        {
            if (!Loaded)
            {
                IAudioSession value = session.Get(); value.Changed += Notify;
                lifetime = new Timer { Interval = 1000 }; lifetime.Tick += delegate { ReleaseIfIdle(); }; lifetime.Start();
            }
            return session.Current;
        }
        private void Notify() { if (Changed != null) Changed(); }
        internal void Toggle() { Get().Toggle(); }
        internal void OpenLibrary() { Get().OpenLibrary(); }
        internal void Stop() { if (Loaded) session.Current.Stop(); }
        internal void ReleaseIfIdle()
        {
            if (!Loaded || Busy || !session.Current.CanRelease) return;
            session.Current.Changed -= Notify; session.Release();
            lifetime.Stop(); lifetime.Dispose(); lifetime = null; Notify();
        }
        public string Id { get { return "audio"; } }
        public string Name { get { return "轻录音"; } }
        public string Shortcut { get { return "Alt+V"; } }
        public string Description { get { return "按需截取系统声音，结束后释放录音资源"; } }
        public ToolAction[] Actions { get { return new[] { new ToolAction("开始 / 停止录音 · Alt+V", Toggle), new ToolAction("声音片段…", OpenLibrary), new ToolAction("打开录音文件夹", delegate { string folder = Path.Combine(LightAudio.Program.DataDir, "Recordings"); Directory.CreateDirectory(folder); Process.Start(folder); }) }; } }
        public Control CreateSettings()
        {
            FlowLayoutPanel p = Shell.Column();
            p.Controls.Add(Shell.Section("快捷键")); p.Controls.Add(Shell.Key("Alt+V", "开始录音，再按一次停止并保存"));
            p.Controls.Add(Shell.Note("首次使用时才加载录音组件。只录制电脑播放的声音，不会打开麦克风。"));
            p.Controls.Add(Shell.Section("资源与隐私"));
            p.Controls.Add(Shell.Note("保存完成后释放采集引擎；提示结束、列表关闭且试听停止后释放整个会话。"));
            p.Controls.Add(Shell.Note("声音片段只保存在本机，不会自动删除，也不会上传。"));
            p.Controls.Add(Shell.Section("保存位置")); p.Controls.Add(Shell.PathText(Path.Combine(LightAudio.Program.DataDir, "Recordings"))); return p;
        }
        public void SaveSettings() { }
        public void Dispose() { if (lifetime != null) { lifetime.Stop(); lifetime.Dispose(); lifetime = null; } if (Loaded) session.Current.Changed -= Notify; session.Dispose(); }
    }

    internal interface IWindowSession : IDisposable
    {
        event Action SessionClosed;
        void Open();
        void Cancel();
    }
    internal sealed class ConvertTool : ILightTool
    {
        private readonly DemandSession<IWindowSession> session;
        internal bool Loaded { get { return session.Current != null; } }
        internal ConvertTool(Func<IWindowSession> create) { session = new DemandSession<IWindowSession>(create); }
        internal void Open() { if (!Loaded) session.Get().SessionClosed += OnClosed; session.Current.Open(); }
        private void OnClosed() { if (Loaded) session.Current.SessionClosed -= OnClosed; session.Release(); }
        internal void CancelWork() { if (Loaded) session.Current.Cancel(); }
        public string Id { get { return "convert"; } }
        public string Name { get { return "轻转换"; } }
        public string Shortcut { get { return "本地图片"; } }
        public string Description { get { return "PNG / JPEG / BMP 互转，另存新文件"; } }
        public ToolAction[] Actions { get { return new[] { new ToolAction("转换图片…", Open) }; } }
        public Control CreateSettings()
        {
            FlowLayoutPanel p = Shell.Column();
            p.Controls.Add(Shell.Section("支持的格式"));
            p.Controls.Add(Shell.Note("PNG / JPEG / BMP 互转，一次一张，另存为新文件，原图和已有文件都不会被覆盖。"));
            p.Controls.Add(Shell.Note("JPEG、BMP 不保留透明度，透明区域使用白色背景。"));
            p.Controls.Add(Shell.Section("限制"));
            p.Controls.Add(Shell.Note("最大输入 32 MiB、800 万像素、单边 8192 像素。单次转换有内存和时间上限，关闭窗口会取消尚未完成的转换。"));
            p.Controls.Add(Shell.Callout("按需加载，不自启动，不上传。")); return p;
        }
        public void SaveSettings() { }
        public void Dispose() { if (Loaded) session.Current.SessionClosed -= OnClosed; session.Dispose(); }
    }

    internal sealed class Toolkit : IDisposable
    {
        internal readonly ILightTool Capture;
        internal readonly AudioTool Audio;
        internal readonly ConvertTool Convert;
        internal readonly TextTool Text;
        internal readonly TimerTool Timer = new TimerTool();
        internal Func<string[]> HostDiagnosticState;
        internal readonly List<ILightTool> Modules;
        internal Toolkit(Func<ILightTool> createCapture, Func<IAudioSession> createAudio, Func<IWindowSession> createConversion, Func<IWindowSession> createText = null)
        {
            Capture = createCapture(); Audio = new AudioTool(createAudio); Convert = new ConvertTool(createConversion);
            Text = new TextTool(createText ?? delegate { return new TextWindow(); });
            Modules = new List<ILightTool> { Capture, Audio, Convert, Text, Timer };
        }
        internal bool CanExit { get { return !Audio.Busy && ConversionWorker.ActiveCount == 0; } }
        internal bool BeginExit() { Audio.Stop(); Convert.CancelWork(); Text.CancelWork(); return CanExit; }
        internal string[] DiagnosticState() { return new[] { "modules=" + Modules.Count, "audio-loaded=" + Audio.Loaded, "convert-loaded=" + Convert.Loaded, "text-loaded=" + Text.Loaded, "recording=" + Audio.Recording, "busy=" + Audio.Busy }; }
        public void Dispose() { foreach (ILightTool tool in Modules) tool.Dispose(); }
    }
}
