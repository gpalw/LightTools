using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LightAudio
{
    internal static class Program
    {
        internal static string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LightAudio");
        [STAThread] private static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) { Log("fatal unhandled; terminating=" + e.IsTerminating + "; " + e.ExceptionObject); };
            AppDomain.CurrentDomain.ProcessExit += delegate { Log("process exit; exit_code=" + Environment.ExitCode); };
            try
            {
                try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) { }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                if (args.Contains("--self-test")) { Environment.ExitCode = Tests.Run(Argument(args, "--self-test")); return; }
                if (args.Contains("--device-test")) { Environment.ExitCode = Tests.Device(Argument(args, "--device-test")); return; }
                if (args.Contains("--enable-startup") || args.Contains("--disable-startup"))
                {
                    StartupRegistration startup = StartupRegistration.CurrentUser();
                    if (args.Contains("--enable-startup")) startup.Enable(Application.ExecutablePath); else startup.Disable();
                    Log("login startup " + (args.Contains("--enable-startup") ? "enabled; shortcut=" + startup.ShortcutPath : "disabled")); return;
                }
                if (args.Contains("--startup")) Log("login startup requested; executable=" + Application.ExecutablePath);
                bool first;
                using (Mutex mutex = new Mutex(true, "Local\\LightAudio.Singleton.1", out first))
                {
                    if (!first || args.Contains("--quit"))
                    {
                        if (ShouldSendToRunning(args)) Native.SendToRunning(args.Contains("--quit") ? Native.QuitMessage : args.Contains("--toggle") ? Native.ToggleMessage : Native.ShowMessage);
                        else Log("login startup skipped; already running");
                        return;
                    }
                    Directory.CreateDirectory(DataDir);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { Log("UI error: " + e.Exception); MessageBox.Show("操作未完成，请重试。", "轻录音"); };
                    using (AudioApp app = new AudioApp(!args.Contains("--startup") && !args.Contains("--toggle")))
                    { if (args.Contains("--toggle")) app.Toggle(); Application.Run(app); }
                    mutex.ReleaseMutex();
                }
            }
            catch (Exception e) { Environment.ExitCode = 1; Log("startup failed: " + e); if (!args.Contains("--startup")) MessageBox.Show("轻录音启动失败：\n" + e.Message, "轻录音"); }
        }
        private static string Argument(string[] args, string option)
        { string value = args.SkipWhile(arg => arg != option).Skip(1).FirstOrDefault(); if (String.IsNullOrWhiteSpace(value)) throw new ArgumentException("请指定测试报告目录。"); return Path.GetFullPath(value); }
        internal static bool ShouldSendToRunning(string[] args) { return !args.Contains("--startup") || args.Contains("--quit"); }
        internal static void Log(string text)
        {
            try { Directory.CreateDirectory(DataDir); string path = Path.Combine(DataDir, "activity.log"); if (File.Exists(path) && new FileInfo(path).Length > 512000) File.Move(path, path + "." + DateTime.UtcNow.Ticks + ".old"); File.AppendAllText(path, DateTimeOffset.Now.ToString("o") + " " + text + Environment.NewLine); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
    internal sealed class CommandWindow : Form
    {
        internal event Action Toggle, Open, Quit;
        protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }
        internal CommandWindow() { Text = "轻录音 · 命令"; ShowInTaskbar = false; FormBorderStyle = FormBorderStyle.FixedToolWindow; IntPtr handle = Handle; }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == Native.WM_HOTKEY || message.Msg == Native.ToggleMessage) { if (Toggle != null) Toggle(); }
            else if (message.Msg == Native.ShowMessage) { if (Open != null) Open(); }
            else if (message.Msg == Native.QuitMessage) { if (Quit != null) Quit(); }
            base.WndProc(ref message);
        }
    }
    internal sealed class AudioApp : ApplicationContext
    {
        private readonly CommandWindow command;
        private readonly NotifyIcon tray;
        private readonly Icon idleIcon, recordingIcon;
        private readonly ContextMenuStrip menu;
        private readonly ToolStripMenuItem toggleItem, statusItem, startupItem;
        private readonly ClipStore store;
        private readonly RecordingBadge badge;
        private readonly SavedCard saved;
        private readonly LibraryForm library;
        private readonly PreviewPlayer player = new PreviewPlayer();
        private readonly System.Windows.Forms.Timer animation;
        private readonly Stopwatch recordingTime = new Stopwatch(), transition = new Stopwatch();
        private LoopbackRecorder recorder;
        private RecordingResult pendingResult;
        private RecordingState state;
        private bool exitRequested, disposed, hotkeyRegistered, ownsHotkey;
        internal event Action StatusChanged;
        internal bool Busy { get { return recorder != null || state == RecordingState.Saving; } }
        internal bool Recording { get { return recorder != null && state != RecordingState.Saving; } }
        internal bool HotkeyRegistered { get { return hotkeyRegistered; } }
        internal bool CanRelease { get { return !Busy && state == RecordingState.Idle && !badge.Visible && !saved.Visible && !library.Visible && !player.IsPlaying; } }
        internal string RecordingsFolder { get { return store.Root; } }
        internal void StopForHost() { if (recorder != null) Stop(); }
        internal AudioApp(bool show, bool hosted = false, bool hostHotkeyRegistered = false)
        {
            command = new CommandWindow(); store = new ClipStore(Path.Combine(Program.DataDir, "Recordings")); int recovered = store.Recover();
            idleIcon = MakeIcon(Ui.Accent); recordingIcon = MakeIcon(Color.FromArgb(255, 89, 103));
            menu = new ContextMenuStrip { Font = new Font("Microsoft YaHei UI", 10) };
            statusItem = new ToolStripMenuItem("Alt+V · 轻录音已就绪") { Enabled = false }; menu.Items.Add(statusItem);
            toggleItem = new ToolStripMenuItem("开始录音 · Alt+V", null, delegate { Toggle(); }); menu.Items.Add(toggleItem);
            menu.Items.Add("录音列表…", null, delegate { OpenLibrary(null); });
            menu.Items.Add("停止试听", null, delegate { player.Stop(); });
            menu.Items.Add("打开录音文件夹", null, delegate { Process.Start(store.Root); });
            startupItem = new ToolStripMenuItem("开机启动") { Checked = StartupRegistration.CurrentUser().IsEnabled(Application.ExecutablePath) };
            startupItem.Click += delegate
            {
                try
                {
                    StartupRegistration registration = StartupRegistration.CurrentUser();
                    if (registration.IsEnabled(Application.ExecutablePath)) registration.Disable(); else registration.Enable(Application.ExecutablePath);
                    startupItem.Checked = registration.IsEnabled(Application.ExecutablePath); Program.Log("login startup toggled; enabled=" + startupItem.Checked);
                }
                catch (Exception e) { MessageBox.Show("开机启动设置未完成：\n" + e.Message, "轻录音"); }
            };
            if (!hosted) menu.Items.Add(startupItem);
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("退出轻录音", null, delegate { RequestExit("tray menu"); });
            LightUi.Kit.Menu(menu);
            tray = new NotifyIcon { Icon = idleIcon, Text = "轻录音 · Alt+V", Visible = !hosted, ContextMenuStrip = menu }; tray.DoubleClick += delegate { OpenLibrary(null); };
            badge = new RecordingBadge(); badge.ToggleRequested += Toggle;
            saved = new SavedCard(Listen, OpenLibrary);
            library = new LibraryForm(store, Toggle, Listen, player.Stop);
            command.Toggle += Toggle; command.Open += delegate { OpenLibrary(null); }; command.Quit += delegate { RequestExit("quit command"); };
            Application.ApplicationExit += OnApplicationExit;
            // The unified host owns Alt+V even before this session exists.
            ownsHotkey = !hosted && Native.RegisterHotKey(command.Handle, 1, 0x4001, 0x56);
            hotkeyRegistered = hosted ? hostHotkeyRegistered : ownsHotkey;
            if (!hotkeyRegistered) { statusItem.Text = "Alt+V 被占用 · 可从列表点击录制"; library.SetStatus(RecordingState.Idle, "Alt+V 未能注册，可能已被其他程序占用。\n可以点击上方按钮录音；退出占用快捷键的程序后重启轻录音。 "); }
            animation = new System.Windows.Forms.Timer { Interval = 33 }; animation.Tick += delegate { Tick(); };
            if (recovered > 0) Program.Log("recovered clips=" + recovered);
            if (show) OpenLibrary(null);
            Program.Log("started; Alt+V=" + hotkeyRegistered);
        }
        internal void Toggle()
        {
            if (disposed || exitRequested || state == RecordingState.Saving) return;
            if (recorder != null) { Stop(); return; }
            player.Stop(); saved.Hide(); pendingResult = null; recordingTime.Reset(); transition.Reset(); animation.Start();
            try
            {
                Program.Log("recording requested");
                recorder = new LoopbackRecorder(store.NewPath());
                recorder.Started += delegate { Post(delegate { if (state == RecordingState.Starting) { state = RecordingState.Recording; recordingTime.Start(); badge.Display(state); UpdateStatus("正在录制系统播放声音，再按 Alt+V 停止并保存。\n本工具不采集麦克风；若启用了麦克风监听，播放出来的人声仍会进入系统声音。"); } }); };
                recorder.Finished += delegate(RecordingResult result) { Post(delegate { Finish(result); }); };
                state = RecordingState.Starting; badge.Display(state); UpdateStatus("正在连接默认播放设备…"); recorder.Start();
            }
            catch (Exception e)
            {
                if (recorder != null) { recorder.Dispose(); recorder = null; }
                state = RecordingState.Error; badge.Display(state); transition.Restart(); UpdateStatus(LoopbackRecorder.FriendlyError(e));
            }
        }
        private void Post(Action action)
        { if (!disposed && !command.IsDisposed) try { command.BeginInvoke((Action)delegate { if (!disposed) action(); }); } catch (InvalidOperationException) { } }
        private void Stop()
        {
            if (recorder == null || state == RecordingState.Saving) return;
            Program.Log("stop requested; state=" + state); recordingTime.Stop(); recorder.RequestStop(); state = RecordingState.Saving; transition.Restart(); badge.Display(state); UpdateStatus("正在保存声音片段…");
        }
        private void Finish(RecordingResult result)
        {
            if (recorder != null) { recorder.Dispose(); recorder = null; }
            recordingTime.Stop(); pendingResult = result;
            if (state != RecordingState.Saving) { state = RecordingState.Saving; transition.Restart(); badge.Display(state); }
            Program.Log("recording finished; duration=" + result.Duration.TotalSeconds.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + "; peak=" + result.Peak.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + "; gaps=" + result.Discontinuities + "; saved=" + (result.Path != null) + "; error=" + (result.Error ?? "none"));
        }
        private void Tick()
        {
            badge.Animate(recordingTime.Elapsed, recorder == null ? 0 : recorder.Level);
            if (state == RecordingState.Saving && pendingResult != null && transition.ElapsedMilliseconds >= 450)
            {
                RecordingResult result = pendingResult; pendingResult = null;
                bool success = result.Path != null && File.Exists(result.Path);
                state = success && String.IsNullOrEmpty(result.Error) ? RecordingState.Complete : RecordingState.Error;
                badge.Display(state); transition.Restart();
                if (success)
                {
                    library.Reload(result.Path); saved.Display(result);
                    UpdateStatus(String.IsNullOrEmpty(result.Error) ? "已截取声音 · " + Ui.Duration(result.Duration) + "\n可在录音列表试听、重命名或另存。" : result.Error + "\n已保留能够读取的声音片段。");
                }
                else { string message = result.Error ?? "这次操作太快，录音还未开始。请重新按 Alt+V。"; UpdateStatus(message); tray.ShowBalloonTip(4000, "录音未完成", message, ToolTipIcon.Warning); }
                if (exitRequested) { ExitThread(); return; }
            }
            if ((state == RecordingState.Complete || state == RecordingState.Error) && transition.ElapsedMilliseconds >= (state == RecordingState.Error ? 2400 : 700)) { badge.Hide(); state = RecordingState.Idle; animation.Stop(); }
        }
        private void UpdateStatus(string message)
        {
            bool active = state == RecordingState.Starting || state == RecordingState.Recording;
            tray.Icon = active || state == RecordingState.Saving ? recordingIcon : idleIcon;
            tray.Text = active ? "轻录音 · 正在录音 · Alt+V 停止" : state == RecordingState.Saving ? "轻录音 · 正在保存" : "轻录音 · Alt+V";
            toggleItem.Enabled = state != RecordingState.Saving; toggleItem.Text = active ? "停止并保存 · Alt+V" : state == RecordingState.Saving ? "正在保存…" : "开始录音 · Alt+V";
            statusItem.Text = active ? "● 正在录制系统声音" : state == RecordingState.Saving ? "正在保存声音片段" : hotkeyRegistered ? "Alt+V · 轻录音已就绪" : "Alt+V 被占用 · 使用列表按钮";
            library.SetStatus(state, message);
            if (StatusChanged != null) StatusChanged();
        }
        private void Listen(string path)
        {
            if (recorder != null || state == RecordingState.Saving) { UpdateStatus("请先停止录音，再试听片段。"); return; }
            try { player.Play(path); } catch (Exception e) { MessageBox.Show(e.Message, "试听未完成"); }
        }
        internal void OpenLibrary(string select)
        { library.Reload(select); library.Show(); Native.ShowWindow(library.Handle, 5); library.Activate(); Native.SetForegroundWindow(library.Handle); }
        private void RequestExit(string reason)
        {
            Program.Log("exit requested; reason=" + reason + "; state=" + state);
            exitRequested = true;
            if (recorder != null) { Stop(); return; }
            if (state == RecordingState.Saving) return;
            ExitThread();
        }
        private void OnApplicationExit(object sender, EventArgs e) { Program.Log("application exit; state=" + state + "; requested=" + exitRequested); }
        private static Icon MakeIcon(Color color)
        {
            using (Bitmap bitmap = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bitmap)) using (Pen pen = new Pen(color, 3))
                { g.Clear(Ui.Dark); pen.StartCap = pen.EndCap = System.Drawing.Drawing2D.LineCap.Round; for (int i = 0; i < 5; i++) { int height = i == 2 ? 22 : i == 0 || i == 4 ? 8 : 15; g.DrawLine(pen, 6 + i * 5, 16 - height / 2, 6 + i * 5, 16 + height / 2); } }
                IntPtr handle = bitmap.GetHicon(); try { return (Icon)Icon.FromHandle(handle).Clone(); } finally { Native.DestroyIcon(handle); }
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true; animation.Stop(); animation.Dispose();
                Application.ApplicationExit -= OnApplicationExit;
                if (ownsHotkey && command.IsHandleCreated) Native.UnregisterHotKey(command.Handle, 1);
                if (recorder != null) recorder.Dispose(); player.Dispose(); badge.Dispose(); saved.Dispose(); library.CloseForExit(); library.Dispose();
                tray.Visible = false; tray.Dispose(); menu.Dispose(); idleIcon.Dispose(); recordingIcon.Dispose(); command.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
