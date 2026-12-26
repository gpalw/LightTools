using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LightTools
{
    internal static class Program
    {
        internal static string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LightTools");
        internal static readonly int Command = RegisterWindowMessage("LightTools.Command.1");
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern IntPtr FindWindow(string type, string title);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);
        internal static LightAudio.StartupRegistration Startup { get { return new LightAudio.StartupRegistration(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "LightTools", "轻工具"); } }
        internal static void Log(string message) { try { Directory.CreateDirectory(DataDir); File.AppendAllText(Path.Combine(DataDir,"activity.log"), DateTimeOffset.Now.ToString("o")+" "+message+Environment.NewLine); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        internal static void MigrateApi(string legacy, string shared)
        {
            if (File.Exists(shared) || !File.Exists(legacy)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(shared));
            File.Copy(legacy, shared, false); // DPAPI ciphertext is preserved; existing shared settings always win.
        }
        internal static int Route(string[] args)
        { return args.Contains("--quit") ? 9 : args.Contains("--timer-quiet") ? 11 : args.Contains("--timer") ? 10 : args.Contains("--text") ? 8 : args.Contains("--convert") ? 7 : args.Contains("--diagnose") ? 6 : args.Contains("--capture") ? 1 : args.Contains("--history") ? 2 : args.Contains("--toggle") || args.Contains("--record") ? 3 : args.Contains("--audio") ? 4 : args.Contains("--settings") || args.Contains("--ai-settings") ? 5 : 0; }
        [STAThread] private static void Main(string[] args)
        {
            try
            {
                if (args.Length > 0 && args[0] == "--convert-worker") { Environment.ExitCode = ConversionWorker.Run(args); return; }
                LightCapture.Native.EnableDpi(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                if (args.Contains("--self-test") || args.Contains("--text-self-test"))
                {
                    bool textOnly = args.Contains("--text-self-test"); string option = textOnly ? "--text-self-test" : "--self-test";
                    string root = Path.GetFullPath(args.SkipWhile(x => x != option).Skip(1).First());
                    // All fake keys, failure logs and history fixtures stay away from installed user data.
                    DataDir = Path.Combine(root, "data", "LightTools");
                    LightCapture.Program.DataDir = Path.Combine(root, "data", "LightCapture");
                    LightAudio.Program.DataDir = Path.Combine(root, "data", "LightAudio");
                    Directory.CreateDirectory(DataDir); Directory.CreateDirectory(LightCapture.Program.DataDir); Directory.CreateDirectory(LightAudio.Program.DataDir);
                    Environment.ExitCode = HostTests.Run(root, textOnly); return;
                }
                Directory.CreateDirectory(DataDir);
                if (args.Contains("--enable-startup") || args.Contains("--disable-startup")) { if(args.Contains("--enable-startup")) Startup.Enable(Application.ExecutablePath); else Startup.Disable(); return; }
                bool first;
                using (Mutex mutex = new Mutex(true,"Local\\LightTools.Singleton.1",out first))
                {
                    if (!first || args.Contains("--quit")) { if(!args.Contains("--startup")) PostMessage(FindWindow(null,"轻工具 · 命令"),Command,new IntPtr(Route(args)),IntPtr.Zero); return; }
                    bool captureFirst,audioFirst;
                    using(Mutex captureGate=new Mutex(true,"Local\\LightCapture.Singleton.1",out captureFirst))
                    using(Mutex audioGate=new Mutex(true,"Local\\LightAudio.Singleton.1",out audioFirst))
                    {
                    if(!captureFirst||!audioFirst) throw new InvalidOperationException("请先退出独立版轻截图、轻录音，再启动轻工具。");
                    string shared=Path.Combine(DataDir,"ai-settings.json"); MigrateApi(Path.Combine(LightCapture.Program.DataDir,"ai-settings.json"),shared); LightCapture.AiSettingsStore.SharedPath=shared;
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Log("UI error: "+e.Exception); MessageBox.Show("操作未完成：\n"+e.Exception.Message,"轻工具"); };
                    AppDomain.CurrentDomain.UnhandledException += delegate(object s,UnhandledExceptionEventArgs e) { Log("fatal: "+e.ExceptionObject); };
                    using (Host host=new Host()) { if(!args.Contains("--startup")) host.BeginInvoke((Action)delegate { host.Dispatch(Route(args)); }); Application.Run(host); }
                    captureGate.ReleaseMutex();audioGate.ReleaseMutex();
                    }
                    mutex.ReleaseMutex(); Log("stopped");
                }
            }
            catch(Exception e) { Environment.ExitCode=1; Log("startup failed: "+e); if(!args.Contains("--startup")) MessageBox.Show("轻工具启动失败：\n"+e.Message,"轻工具"); }
        }
    }
    internal sealed class ToolAction
    {
        internal readonly string Label; internal readonly Action Run;
        internal ToolAction(string label, Action run) { Label=label; Run=run; }
    }
    internal interface ILightTool : IDisposable
    {
        string Id { get; } string Name { get; } string Description { get; } string Shortcut { get; }
        ToolAction[] Actions { get; }
        Control CreateSettings(); void SaveSettings();
    }
    internal sealed class CaptureTool : ILightTool
    {
        internal readonly LightCapture.TrayApp App=new LightCapture.TrayApp(false,false,false,false,true);
        private CheckBox own; private NumericUpDown days;
        public string Id {get{return "capture";}} public string Name {get{return "轻截图";}} public string Shortcut {get{return "Alt+A";}}
        public string Description {get{return "框选屏幕、标注、提取文字与翻译图片";}}
        public ToolAction[] Actions {get{return new[]{new ToolAction("开始截图 · Alt+A",delegate{App.Request(true);}),new ToolAction("截图历史…",delegate{App.OpenHistory(null);}),new ToolAction("最近截图预览",App.ShowLatestPreview)};}}
        public Control CreateSettings()
        {
            FlowLayoutPanel p=Shell.Column();
            p.Controls.Add(Shell.Section("快捷键")); p.Controls.Add(Shell.Key("Alt+A","框选截图，Enter 完成，Esc 取消"));
            own=Shell.Check("Alt+A 始终使用轻截图",App.ForceOwn); p.Controls.Add(own);
            p.Controls.Add(Shell.Note("关闭时优先使用微信截图，微信未响应时自动补位。"));
            p.Controls.Add(Shell.Section("截图历史"));
            days=new NumericUpDown{Minimum=1,Maximum=3650,Value=App.RetentionDays,Width=LightUi.Theme.S(90)}; p.Controls.Add(Shell.Row("保留最近",days,"天"));
            p.Controls.Add(Shell.Note("1 表示只保留今天。收藏的截图不会自动清理。"));
            p.Controls.Add(Shell.Callout("文字提取、翻译和模型选择在「共享 API」页设置。")); return p;
        }
        public void SaveSettings(){if(own!=null)App.ApplyPreferences(own.Checked,(int)days.Value);}
        public void Dispose(){App.Dispose();}
    }
    internal sealed class Host : Form
    {
        private Toolkit toolkit;
        private CaptureTool capture;
        private NotifyIcon tray;
        private Icon icon, recordingIcon;
        private ContextMenuStrip menu;
        private ToolStripMenuItem record;
        private Form home;
        private SettingsWindow settings;
        private bool exiting, disposed, audioHotkey, readHotkey, pickHotkey;
        private readonly System.Windows.Forms.Timer exitTimer;
        protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }
        internal Host()
        {
            Text = "轻工具 · 命令"; ShowInTaskbar = false; IntPtr handle = Handle;
            try
            {
                // This lightweight host registration does not create an audio session.
                audioHotkey = LightAudio.Native.RegisterHotKey(Handle, 2, 0x4001, 0x56);
                toolkit = new Toolkit(delegate { return new CaptureTool(); }, delegate { return new AudioSession(audioHotkey); }, delegate { return new ConversionWindow(); });
                readHotkey=LightAudio.Native.RegisterHotKey(Handle,3,0x4001,0x54);
                pickHotkey=LightAudio.Native.RegisterHotKey(Handle,4,0x4005,0x54);
                toolkit.Timer.ReadKey=readHotkey; toolkit.Timer.PickKey=pickHotkey;
                capture = (CaptureTool)toolkit.Capture;
                capture.App.SettingsRequested = OpenSettings;
                capture.App.BeforeCapture = delegate { if (home != null) home.Hide(); if (settings != null) settings.Hide(); };
                LightCapture.AiUi.SettingsRequested = delegate { OpenSettings("api"); };
                icon = LightUi.AppIcons.Load(false, SystemInformation.SmallIconSize);
                recordingIcon = LightUi.AppIcons.Load(true, SystemInformation.SmallIconSize);
                if (icon == null || recordingIcon == null) throw new InvalidOperationException("轻工具图标资源缺失。");
                menu = BuildMenu(toolkit.Modules, delegate { OpenSettings("general"); }, RequestExit);
                menu.Items.Insert(0, new ToolStripMenuItem("打开轻工具", null, delegate { OpenHome(); }) { Font = LightUi.Theme.Strong });
                LightUi.Kit.Menu(menu);
                record = ((ToolStripMenuItem)menu.Items[2]).DropDownItems[0] as ToolStripMenuItem;
                tray = new NotifyIcon { Icon = icon, Text = "轻工具 · Alt+A 截图 / Alt+V 录音", ContextMenuStrip = menu, Visible = true };
                tray.DoubleClick += delegate { OpenHome(); };
                toolkit.HostDiagnosticState = HostDiagnosticState;
                toolkit.Audio.Changed += UpdateAudioStatus;
                exitTimer = new System.Windows.Forms.Timer { Interval = 100 };
                exitTimer.Tick += delegate { if (toolkit.CanExit) { exitTimer.Stop(); Close(); } };
                Program.Log("started; capture=ready; audio=unloaded; convert=unloaded; Alt+V=" + audioHotkey);
            }
            catch { Dispose(); throw; }
        }
        internal static ContextMenuStrip BuildMenu(IEnumerable<ILightTool> tools, Action settings, Action quit)
        {
            ContextMenuStrip m = new ContextMenuStrip { Font = LightUi.Theme.Body };
            foreach (ILightTool tool in tools)
            {
                ToolStripMenuItem group = new ToolStripMenuItem(tool.Name);
                foreach (ToolAction action in tool.Actions) { ToolAction a = action; group.DropDownItems.Add(a.Label, null, delegate { a.Run(); }); }
                m.Items.Add(group);
            }
            m.Items.Add(new ToolStripSeparator()); m.Items.Add("设置…", null, delegate { settings(); }); m.Items.Add("退出轻工具", null, delegate { quit(); }); return m;
        }
        private void UpdateAudioStatus()
        {
            record.Text = toolkit.Audio.Recording ? "停止并保存 · Alt+V" : toolkit.Audio.Busy ? "正在保存…" : "开始录音 · Alt+V";
            record.Enabled = toolkit.Audio.Recording || !toolkit.Audio.Busy;
            tray.Icon = toolkit.Audio.Recording ? recordingIcon : icon;
            tray.Text = toolkit.Audio.Recording ? "轻工具 · 正在录音 · Alt+V 停止" : "轻工具 · Alt+A 截图 / Alt+V 录音";
        }
        private string[] HostDiagnosticState()
        {
            return new[] {
                "tray=" + tray.Visible, "Alt+A=" + capture.App.HotkeyInstalled, "Alt+V=" + audioHotkey,
                "Alt+T=" + readHotkey, "Alt+Shift+T=" + pickHotkey,
                "startup=" + Program.Startup.IsEnabled(Application.ExecutablePath),
                "shared-api=" + LightCapture.AiSettingsStore.CurrentUser().PathName
            };
        }
        internal void Dispatch(int code)
        {
            if (exiting) return;
            if (code == 9) RequestExit();
            else if (code == 1) capture.App.Request(true);
            else if (code == 2) capture.App.OpenHistory(null);
            else if (code == 3) toolkit.Audio.Toggle();
            else if (code == 4) toolkit.Audio.OpenLibrary();
            else if (code == 5) OpenSettings("api");
            else if (code == 7) toolkit.Convert.Open();
            else if (code == 11) toolkit.Timer.EnsureTimer(false);
            else if (code == 10) toolkit.Timer.Open();
            else if (code == 8) toolkit.Text.Open();
            else if (code == 6) Diagnostics.Export(Path.Combine(Program.DataDir, "runtime.txt"), toolkit);
            else OpenHome();
        }
        private void OpenHome()
        {
            if (home == null || home.IsDisposed) home = new HomeWindow(toolkit.Modules, delegate { OpenSettings("general"); });
            Reveal(home);
        }
        internal static void Reveal(Form form) { form.Show(); LightAudio.Native.ShowWindow(form.Handle, 5); form.Activate(); LightAudio.Native.SetForegroundWindow(form.Handle); }
        private void OpenSettings(string page) { if (settings == null || settings.IsDisposed) settings = new SettingsWindow(toolkit.Modules, Program.Startup); settings.SelectPage(page); Reveal(settings); }
        private void RequestExit() { if (exiting) return; exiting = true; tray.Text = "轻工具 · 正在退出"; if (toolkit.BeginExit()) Close(); else exitTimer.Start(); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Program.Command) Dispatch(m.WParam.ToInt32());
            else if (m.Msg == LightAudio.Native.WM_HOTKEY && !exiting && (m.WParam.ToInt32()==3 || m.WParam.ToInt32()==4))
                toolkit.Timer.Sync(m.WParam.ToInt32()==4);
            else if (m.Msg == LightAudio.Native.WM_HOTKEY && m.WParam.ToInt32() == 2) Dispatch(3);
            base.WndProc(ref m);
        }
        protected override void OnFormClosing(FormClosingEventArgs e) { if (toolkit != null && toolkit.Audio.Busy) { e.Cancel = true; RequestExit(); } base.OnFormClosing(e); }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true; LightCapture.AiUi.SettingsRequested = null;
                if(readHotkey && IsHandleCreated) LightAudio.Native.UnregisterHotKey(Handle,3);
                if(pickHotkey && IsHandleCreated) LightAudio.Native.UnregisterHotKey(Handle,4);
                if (audioHotkey && IsHandleCreated) LightAudio.Native.UnregisterHotKey(Handle, 2);
                if (exitTimer != null) exitTimer.Dispose(); if (tray != null) { tray.Visible = false; tray.Dispose(); }
                if (settings != null) settings.Dispose(); if (home != null) home.Dispose(); if (toolkit != null) toolkit.Dispose();
                if (menu != null) menu.Dispose(); if (icon != null) icon.Dispose(); if (recordingIcon != null) recordingIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
