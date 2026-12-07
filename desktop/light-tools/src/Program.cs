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
        { return args.Contains("--quit") ? 9 : args.Contains("--text") ? 8 : args.Contains("--convert") ? 7 : args.Contains("--diagnose") ? 6 : args.Contains("--capture") ? 1 : args.Contains("--history") ? 2 : args.Contains("--toggle") || args.Contains("--record") ? 3 : args.Contains("--audio") ? 4 : args.Contains("--settings") || args.Contains("--ai-settings") ? 5 : 0; }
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
            FlowLayoutPanel p=Shell.Column(); p.Controls.Add(Shell.Note("截图快捷键：Alt+A")); own=new CheckBox{AutoSize=true,Text="Alt+A 始终使用轻截图",Checked=App.ForceOwn}; p.Controls.Add(own);
            p.Controls.Add(Shell.Note("关闭时优先使用微信截图，未响应时自动补位。")); p.Controls.Add(Shell.Note("截图历史保留天数（收藏不自动清理）"));
            days=new NumericUpDown{Minimum=1,Maximum=3650,Value=App.RetentionDays,Width=150}; p.Controls.Add(days); p.Controls.Add(Shell.Note("文字提取、翻译及模型选择请前往“共享 API”。")); return p;
        }
        public void SaveSettings(){if(own!=null)App.ApplyPreferences(own.Checked,(int)days.Value);}
        public void Dispose(){App.Dispose();}
    }
    internal static class Shell
    {
        internal static FlowLayoutPanel Column(){return new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(24)};}
        internal static Label Note(string text){return new Label{Text=text,AutoSize=true,MaximumSize=new Size(650,0),Margin=new Padding(0,8,0,12)};}
        internal static Button Button(string text,Action run){Button b=new Button{Text=text,AutoSize=true,MinimumSize=new Size(130,38),Margin=new Padding(0,6,12,6)};b.Click+=delegate{run();};return b;}
        internal static void Style(Form f){f.Font=new Font("Microsoft YaHei UI",10);f.BackColor=Color.FromArgb(244,247,251);f.ForeColor=Color.FromArgb(30,45,62);f.StartPosition=FormStartPosition.CenterScreen;f.AutoScaleMode=AutoScaleMode.Font;}
    }
    internal sealed class Host : Form
    {
        private Toolkit toolkit;
        private CaptureTool capture;
        private NotifyIcon tray;
        private Icon icon;
        private ContextMenuStrip menu;
        private ToolStripMenuItem record;
        private Form home;
        private SettingsWindow settings;
        private bool exiting, disposed, audioHotkey;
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
                capture = (CaptureTool)toolkit.Capture;
                capture.App.SettingsRequested = OpenSettings;
                capture.App.BeforeCapture = delegate { if (home != null) home.Hide(); if (settings != null) settings.Hide(); };
                LightCapture.AiUi.SettingsRequested = delegate { OpenSettings("api"); };
                icon = CreateIcon(); menu = BuildMenu(toolkit.Modules, delegate { OpenSettings("general"); }, RequestExit);
                menu.Items.Insert(0, new ToolStripMenuItem("打开轻工具", null, delegate { OpenHome(); }));
                record = ((ToolStripMenuItem)menu.Items[2]).DropDownItems[0] as ToolStripMenuItem;
                tray = new NotifyIcon { Icon = icon, Text = "轻工具 · Alt+A 截图 / Alt+V 录音", ContextMenuStrip = menu, Visible = true };
                tray.DoubleClick += delegate { OpenHome(); };
                toolkit.Audio.Changed += UpdateAudioStatus;
                exitTimer = new System.Windows.Forms.Timer { Interval = 100 };
                exitTimer.Tick += delegate { if (toolkit.CanExit) { exitTimer.Stop(); Close(); } };
                Program.Log("started; capture=ready; audio=unloaded; convert=unloaded; Alt+V=" + audioHotkey);
            }
            catch { Dispose(); throw; }
        }
        internal static ContextMenuStrip BuildMenu(IEnumerable<ILightTool> tools, Action settings, Action quit)
        {
            ContextMenuStrip m = new ContextMenuStrip { Font = new Font("Microsoft YaHei UI", 10) };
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
            tray.Text = toolkit.Audio.Recording ? "轻工具 · 正在录音 · Alt+V 停止" : "轻工具 · Alt+A 截图 / Alt+V 录音";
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
            else if (code == 8) toolkit.Text.Open();
            else if (code == 6) File.WriteAllLines(Path.Combine(Program.DataDir, "runtime.txt"), toolkit.DiagnosticState().Concat(new[] { "tray=" + tray.Visible, "Alt+A=" + capture.App.HotkeyInstalled, "Alt+V=" + audioHotkey, "startup=" + Program.Startup.IsEnabled(Application.ExecutablePath), "shared-api=" + LightCapture.AiSettingsStore.CurrentUser().PathName }));
            else OpenHome();
        }
        private static Icon CreateIcon()
        {
            using (Bitmap b = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(b)) using (Pen p = new Pen(Color.FromArgb(80, 208, 180), 3))
                { g.Clear(Color.Transparent); g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.DrawRectangle(p, 3, 3, 11, 11); g.DrawRectangle(p, 19, 3, 10, 11); g.DrawRectangle(p, 3, 19, 11, 10); g.DrawLine(p, 20, 24, 20, 28); g.DrawLine(p, 24, 19, 24, 29); g.DrawLine(p, 28, 22, 28, 28); }
                IntPtr handle = b.GetHicon(); try { return (Icon)Icon.FromHandle(handle).Clone(); } finally { LightAudio.Native.DestroyIcon(handle); }
            }
        }
        private void OpenHome()
        {
            if (home == null || home.IsDisposed)
            {
                home = new Form { Text = "轻工具", ClientSize = new Size(650, 630), MinimumSize = new Size(600, 470) }; Shell.Style(home);
                FlowLayoutPanel p = Shell.Column(); home.Controls.Add(p);
                p.Controls.Add(new Label { Text = "轻工具", Font = new Font(home.Font.FontFamily, 24, FontStyle.Bold), AutoSize = true });
                p.Controls.Add(Shell.Note("体积小，用完即走。默认离线，按需打开。"));
                foreach (ILightTool item in toolkit.Modules) { ILightTool tool = item; p.Controls.Add(Shell.Button(tool.Name + "  ·  " + tool.Shortcut, tool.Actions[0].Run)); p.Controls.Add(Shell.Note(tool.Description)); }
                p.Controls.Add(Shell.Button("设置", delegate { OpenSettings("general"); }));
            }
            Reveal(home);
        }
        internal static void Reveal(Form form) { form.Show(); LightAudio.Native.ShowWindow(form.Handle, 5); form.Activate(); LightAudio.Native.SetForegroundWindow(form.Handle); }
        private void OpenSettings(string page) { if (settings == null || settings.IsDisposed) settings = new SettingsWindow(toolkit.Modules, Program.Startup); settings.SelectPage(page); Reveal(settings); }
        private void RequestExit() { if (exiting) return; exiting = true; tray.Text = "轻工具 · 正在退出"; if (toolkit.BeginExit()) Close(); else exitTimer.Start(); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Program.Command) Dispatch(m.WParam.ToInt32());
            else if (m.Msg == LightAudio.Native.WM_HOTKEY && m.WParam.ToInt32() == 2) Dispatch(3);
            base.WndProc(ref m);
        }
        protected override void OnFormClosing(FormClosingEventArgs e) { if (toolkit != null && toolkit.Audio.Busy) { e.Cancel = true; RequestExit(); } base.OnFormClosing(e); }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true; LightCapture.AiUi.SettingsRequested = null;
                if (audioHotkey && IsHandleCreated) LightAudio.Native.UnregisterHotKey(Handle, 2);
                if (exitTimer != null) exitTimer.Dispose(); if (tray != null) { tray.Visible = false; tray.Dispose(); }
                if (settings != null) settings.Dispose(); if (home != null) home.Dispose(); if (toolkit != null) toolkit.Dispose();
                if (menu != null) menu.Dispose(); if (icon != null) icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
    internal sealed class SettingsWindow : Form
    {
        private readonly TabControl tabs;private readonly CheckBox startup;private readonly LightAudio.StartupRegistration registration;private readonly LightCapture.AiSettingsForm api;private readonly IEnumerable<ILightTool> tools;private readonly Label status;
        internal SettingsWindow(IEnumerable<ILightTool> modules,LightAudio.StartupRegistration startupRegistration)
        {
            tools=modules;registration=startupRegistration;Text="轻工具 · 设置";ClientSize=new Size(810,680);MinimumSize=new Size(800,680);Shell.Style(this);
            tabs=new TabControl{Dock=DockStyle.Fill};TableLayoutPanel bottom=new TableLayoutPanel{Dock=DockStyle.Bottom,Height=76,Padding=new Padding(16),ColumnCount=2,RowCount=1};bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,145));bottom.RowStyles.Add(new RowStyle(SizeType.Percent,100));Controls.Add(tabs);Controls.Add(bottom);
            TabPage general=new TabPage("常规"){Name="general",BackColor=BackColor};FlowLayoutPanel p=Shell.Column();startup=new CheckBox{Text="登录 Windows 后仅启动轻截图",AutoSize=true,Checked=registration.IsEnabled(Application.ExecutablePath)};p.Controls.Add(startup);p.Controls.Add(Shell.Note("登录时只初始化轻截图，其他工具按需加载。\n一个托盘入口；Alt+A 截图，Alt+V 开始 / 停止录音。"));general.Controls.Add(p);tabs.TabPages.Add(general);
            foreach(ILightTool tool in tools){TabPage page=new TabPage(tool.Name){Name=tool.Id,BackColor=BackColor};page.Controls.Add(tool.CreateSettings());tabs.TabPages.Add(page);}
            TabPage shared=new TabPage("共享 API"){Name="api",BackColor=BackColor};api=new LightCapture.AiSettingsForm(LightCapture.AiSettingsStore.CurrentUser(),null,true){TopLevel=false,FormBorderStyle=FormBorderStyle.None,Dock=DockStyle.Fill,MinimumSize=Size.Empty};shared.Controls.Add(api);api.Show();tabs.TabPages.Add(shared);
            Button save=Shell.Button("保存设置",SaveAll);save.Name="SaveAllSettings";save.Dock=DockStyle.Fill;save.Margin=Padding.Empty;bottom.Controls.Add(save,1,0);status=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};bottom.Controls.Add(status,0,0);
        }
        internal void SelectPage(string page){if(tabs.TabPages.ContainsKey(page))tabs.SelectedTab=tabs.TabPages[page];}
        private void SaveAll(){try{if(!api.SaveForHost()){SelectPage("api");status.Text="请检查共享 API 设置。";return;}foreach(ILightTool tool in tools)tool.SaveSettings();if(startup.Checked)registration.Enable(Application.ExecutablePath);else registration.Disable();status.Text="设置已保存。";}catch(Exception e){status.Text="保存未完成："+e.Message;}}
    }
}
