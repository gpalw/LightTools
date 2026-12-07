using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LightCapture
{
    internal static class Program
    {
        internal static string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LightCapture");
        internal static readonly int CaptureMessage = Native.RegisterWindowMessage("LightCapture.Capture.1");
        internal static readonly int QuitMessage = Native.RegisterWindowMessage("LightCapture.Quit.1");
        internal static readonly int HistoryMessage = Native.RegisterWindowMessage("LightCapture.History.1");
        internal static readonly int AiSettingsMessage = Native.RegisterWindowMessage("LightCapture.AiSettings.1");
        [STAThread] private static void Main(string[] args)
        {
            try{Run(args);}
            catch(Exception e)
            {
                Log("startup failed: "+e);Environment.ExitCode=1;
                if(!args.Contains("--startup"))MessageBox.Show("轻截图启动失败：\n"+e.Message,"轻截图");
            }
        }
        private static void Run(string[] args)
        {
            Directory.CreateDirectory(DataDir);
            if(args.Contains("--startup"))Log("login startup requested; executable="+Application.ExecutablePath);
            Native.EnableDpi();
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            if (args.Contains("--self-test")) { Environment.ExitCode = SelfTests.Run(args); return; }
            if (args.Contains("--diagnose")) { Diagnose(); return; }
            if (args.Contains("--check-history")) { Environment.ExitCode=CheckHistory();return; }
            if(args.Contains("--enable-startup") || args.Contains("--disable-startup"))
            {
                StartupRegistration registration=StartupRegistration.CurrentUser();
                if(args.Contains("--enable-startup"))registration.Enable(Application.ExecutablePath);else registration.Disable();
                StartupRegistration.RemoveLegacyRunEntry();Log("login startup "+(args.Contains("--enable-startup")?"enabled: "+registration.ShortcutPath:"disabled"));return;
            }
            bool created;
            using (Mutex mutex = new Mutex(true, "Local\\LightCapture.Singleton.1", out created))
            {
                if (!created || args.Contains("--quit"))
                {
                    if(!ShouldSendToRunning(args)){Log("login startup skipped; already running");return;}
                    SendToRunning(args.Contains("--quit") ? QuitMessage : args.Contains("--ai-settings") ? AiSettingsMessage : args.Contains("--history") ? HistoryMessage : CaptureMessage);
                    return;
                }
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { Log(e.Exception.ToString()); MessageBox.Show("操作未完成，请重试。\n" + e.Exception.Message, "轻截图"); };
                using (TrayApp app = new TrayApp(args.Contains("--capture"), args.Contains("--demo"), args.Contains("--history"), args.Contains("--ai-settings"))) Application.Run(app);
                mutex.ReleaseMutex();
            }
        }
        internal static bool ShouldSendToRunning(string[] args){return !args.Contains("--startup") || args.Contains("--quit");}
        private static int CheckHistory()
        {
            string output=Path.Combine(DataDir,"history-check.txt");
            try
            {
                HistoryStore store=new HistoryStore(Path.Combine(DataDir,"History"),Path.Combine(DataDir,"retention-days.txt"));
                using(HistoryForm form=new HistoryForm(store,delegate{}))
                {
                    form.PrepareToShow();for(int i=0;i<3;i++)form.Reload(null);
                    File.WriteAllText(output,"PASS: history window loaded and refreshed; displayed="+form.DisplayedCount+"; files="+store.Files().Length+"; no captures modified.");
                }
                return 0;
            }
            catch(Exception e){File.WriteAllText(output,"FAIL: "+e);return 1;}
        }
        private static void SendToRunning(int message)
        {
            HashSet<int> ids = new HashSet<int>();
            using (Process current = Process.GetCurrentProcess())
                foreach (Process process in Process.GetProcessesByName("LightCapture")) using(process) if (process.Id != current.Id) ids.Add(process.Id);
            int count = 0;
            foreach (WindowInfo w in Native.Windows(ids))
                if (w.Title == "轻截图 · 托盘") { Native.PostMessage(w.Handle, message, IntPtr.Zero, IntPtr.Zero); count++; }
            if (count == 0) Native.PostMessage(new IntPtr(0xffff), message, IntPtr.Zero, IntPtr.Zero);
            Log("command sent; msg=" + message + "; targets=" + count);
        }
        internal static void Log(string message)
        {
            try
            {
                string file = Path.Combine(DataDir, "activity.log");
                if (File.Exists(file) && new FileInfo(file).Length > 512000) File.Move(file, file + "." + DateTime.UtcNow.Ticks + ".old");
                File.AppendAllText(file, DateTimeOffset.Now.ToString("o") + " " + message + Environment.NewLine);
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        private static void Diagnose()
        {
            List<string> lines = new List<string>();
            lines.Add("LightCapture diagnostic " + DateTimeOffset.Now.ToString("o"));
            foreach (Screen s in Screen.AllScreens) lines.Add("Monitor " + s.DeviceName + " " + s.Bounds);
            foreach (WindowInfo w in Native.Windows(Native.WeChatProcesses()))
                lines.Add(String.Format("WeChat hwnd={0} pid={1} class={2} visible={3} topmost={4} bounds={5}", w.Handle, w.Pid, w.ClassName, w.Visible, w.Topmost, w.Bounds));
            HashSet<int> ours=new HashSet<int>();foreach(Process p in Process.GetProcessesByName("LightCapture"))using(p)ours.Add(p.Id);
            foreach(WindowInfo w in Native.Windows(ours))lines.Add(String.Format("Own hwnd={0} pid={1} class={2} visible={3} title={4} bounds={5}",w.Handle,w.Pid,w.ClassName,w.Visible,w.Title,w.Bounds));
            string output = Path.Combine(DataDir, "diagnostics.txt"); File.WriteAllLines(output, lines.ToArray());
        }
    }

    internal sealed class TrayApp : Form
    {
        private NotifyIcon tray;
        private Icon icon;
        private Native.HookProc callback;
        private IntPtr hook;
        private System.Windows.Forms.Timer scan, pending;
        private volatile bool wechatRunning;
        private bool keyDown, suppressKey, busy, forceOwn;
        private HashSet<IntPtr> baseline = new HashSet<IntPtr>();
        private DateTime requestedAt;
        private bool waitForWeChat;
        private CaptureForm capture;
        private ToolStripMenuItem status, startup, ownOnly;
        private readonly string settingsPath = Path.Combine(Program.DataDir, "own-only.txt");
        private readonly HistoryStore history;
        private HistoryForm historyForm;
        private PreviewCard preview;
        private System.Windows.Forms.Timer clipboardRetry, maintenance;
        private uint clipboardSequence;
        private int clipboardAttempts;
        private DateTime cleanedOn;
        private readonly List<IntPtr> wechatCaptureHandles=new List<IntPtr>();
        private readonly List<AiResultForm> aiWindows = new List<AiResultForm>();
        private AiSettingsForm aiSettingsForm;
        private bool resourcesDisposed;
        private readonly bool embedded;
        internal Action<string> SettingsRequested;
        internal Action BeforeCapture;
        internal bool HotkeyInstalled { get { return hook != IntPtr.Zero; } }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }
        internal TrayApp(bool immediate, bool demo, bool showHistory, bool showAiSettings = false, bool hosted = false)
        {
            embedded = hosted;
            Text = "轻截图 · 托盘"; ShowInTaskbar = false; FormBorderStyle = FormBorderStyle.FixedToolWindow;
            IntPtr handle = Handle;
            history = new HistoryStore(Path.Combine(Program.DataDir, "History"), Path.Combine(Program.DataDir, "retention-days.txt"));
            history.Cleanup(DateTime.Today); cleanedOn=DateTime.Today;
            history.Added += delegate(string path)
            {
                BeginInvoke((Action)delegate
                {
                    try
                    {
                        if(preview==null || preview.IsDisposed)preview=new PreviewCard(OpenHistory);
                        preview.Display(path);
                        if(historyForm!=null && !historyForm.IsDisposed)historyForm.Reload(path);
                    }
                    catch(Exception e){Program.Log("history preview failed: "+e.Message);}
                });
            };
            forceOwn = File.Exists(settingsPath);
            icon = MakeIcon();
            ContextMenuStrip menu = new ContextMenuStrip();
            status = new ToolStripMenuItem("Alt+A · 微信优先，自动补位") { Enabled = false }; menu.Items.Add(status);
            menu.Items.Add("截图（始终使用轻截图）", null, delegate { Request(true); });
            menu.Items.Add("截图历史…", null, delegate { OpenHistory(null); });
            menu.Items.Add("显示最近截图预览",null,delegate{ShowLatestPreview();});
            menu.Items.Add("历史保留天数…", null, delegate { ConfigureRetention(); });
            menu.Items.Add("AI 设置（文字提取 / 翻译）…", null, delegate { ConfigureAi(); });
            ownOnly = new ToolStripMenuItem("Alt+A 始终使用轻截图") { Checked = forceOwn, CheckOnClick = true };
            ownOnly.Click += delegate { forceOwn = ownOnly.Checked; if (forceOwn) File.WriteAllText(settingsPath, "1"); else if (File.Exists(settingsPath)) File.Delete(settingsPath); RefreshWeChat(); };
            menu.Items.Add(ownOnly);
            startup = new ToolStripMenuItem("开机启动") { CheckOnClick = false };
            startup.Click += delegate { ToggleStartup(); }; menu.Items.Add(startup); UpdateStartup();
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("使用说明", null, delegate { MessageBox.Show("Alt+A：微信有截图响应时用微信，否则自动使用轻截图。\n\n拖动框选；拖动边角可调整大小；拖动选区内部可移动。\n两个常用工具位：短按使用，长按约 0.6 秒更换并记住。\n更多：选择矩形、椭圆、箭头、画笔、文字、马赛克。\n三个颜色位：短按使用，长按约 0.6 秒改色并记住。\n马赛克只调颗粒，不使用颜色。\n字号：短按切换；长按输入数字或拖动滑块，实时预览。\n尚未输入时显示临时示例，示例不会进入最终截图。\n字号面板内 Enter 确认，Esc 还原。\n文字输入时背景透出截图；Enter 确认，Shift+Enter 换行。\n完成前：点“选区/编辑”选中标注，拖动移动、角点缩放。\n双击文字修改；选中后可改颜色、粗细、字号；Delete 删除。\nCtrl+Z 可撤销标注修改；完成后的 PNG 不保留可编辑图层。\n空白处双击 / Enter / Ctrl+C：复制到剪贴板\nCtrl+S：保存 PNG    Ctrl+Z：撤销\nEsc / 右键：取消\n\n双击托盘图标打开历史；默认只保留今天，可调整天数。\n历史里“收藏 / 保留”的截图不会自动清理，可只看收藏。\n微信运行时补位最多等待约 1 秒。\n可在托盘菜单启用开机启动。", "轻截图", MessageBoxButtons.OK, MessageBoxIcon.Information); });
            menu.Items.Add("退出轻截图", null, delegate { Close(); });
            LightUi.Kit.Menu(menu);
            tray = new NotifyIcon { Icon = icon, Visible = !embedded, ContextMenuStrip = menu, Text = "轻截图 · Alt+A" };
            tray.DoubleClick += delegate { OpenHistory(null); };
            callback = OnKeyboard;
            using (Process p = Process.GetCurrentProcess()) using (ProcessModule module = p.MainModule)
                hook = Native.SetWindowsHookEx(13, callback, Native.GetModuleHandle(module.ModuleName), 0);
            if (hook == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "无法监听 Alt+A");
            RefreshWeChat();
            scan = new System.Windows.Forms.Timer { Interval = 500 }; scan.Tick += delegate
            {
                RefreshWeChat();
                if(capture==null && !busy && wechatCaptureHandles.Count>0 && !wechatCaptureHandles.Any(Native.IsWindowVisible))
                {wechatCaptureHandles.Clear();if(preview!=null)preview.RestoreAfterCapture();}
            }; scan.Start();
            pending = new System.Windows.Forms.Timer { Interval = 60 }; pending.Tick += PendingTick;
            clipboardRetry=new System.Windows.Forms.Timer{Interval=120};clipboardRetry.Tick+=ReadWeChatClipboard;
            if(!Native.AddClipboardFormatListener(Handle))Program.Log("clipboard listener unavailable: "+Marshal.GetLastWin32Error());
            maintenance=new System.Windows.Forms.Timer{Interval=60000};maintenance.Tick+=delegate
            {if(cleanedOn!=DateTime.Today){history.Cleanup(DateTime.Today);cleanedOn=DateTime.Today;if(preview!=null)preview.RefreshAvailability();if(historyForm!=null && !historyForm.IsDisposed)historyForm.Reload(null);}};maintenance.Start();
            Program.Log("started; mode=" + (forceOwn ? "own" : "wechat-first"));
            if (immediate || demo) BeginInvoke((Action)delegate { OpenCapture(demo); });
            else if (showAiSettings) BeginInvoke((Action)delegate { ConfigureAi(); });
            else if(showHistory)BeginInvoke((Action)delegate{OpenHistory(null);});
            else if (!embedded) BeginInvoke((Action)delegate{ShowLatestPreview();});
        }
        private void RefreshWeChat()
        {
            wechatRunning = Native.WeChatProcesses().Count > 0;
            if (!busy) baseline = new HashSet<IntPtr>(Native.Windows(Native.WeChatProcesses()).Where(w => w.Visible).Select(w => w.Handle));
            status.Text = forceOwn ? "Alt+A · 始终使用轻截图" : wechatRunning ? "Alt+A · 微信优先，未响应则补位" : "Alt+A · 轻截图已就绪";
            tray.Text = forceOwn ? "轻截图 · Alt+A（独立模式）" : wechatRunning ? "轻截图 · 微信优先 / 自动补位" : "轻截图 · Alt+A 已就绪";
        }
        private IntPtr OnKeyboard(int code, IntPtr wp, IntPtr lp)
        {
            if (code >= 0)
            {
                Native.Keyboard k = (Native.Keyboard)Marshal.PtrToStructure(lp, typeof(Native.Keyboard));
                int msg = wp.ToInt32();
                if (k.Key == 0x41)
                {
                    bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                    bool up = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;
                    bool alt = (k.Flags & 0x20) != 0;
                    bool plainAlt = alt && (Native.GetAsyncKeyState(0x11) & 0x8000) == 0 && (Native.GetAsyncKeyState(0x10) & 0x8000) == 0 && (Native.GetAsyncKeyState(0x5b) & 0x8000) == 0 && (Native.GetAsyncKeyState(0x5c) & 0x8000) == 0;
                    if (down && (plainAlt || keyDown))
                    {
                        if (!keyDown)
                        {
                            keyDown = true; suppressKey = forceOwn || !wechatRunning;
                            // All process/window work happens later on the UI thread, never inside this hook.
                            Native.PostMessage(Handle, Native.WM_TRIGGER, suppressKey ? new IntPtr(1) : IntPtr.Zero, IntPtr.Zero);
                        }
                        if (suppressKey) return new IntPtr(1);
                    }
                    if (up && keyDown) { keyDown = false; if (suppressKey) { suppressKey = false; return new IntPtr(1); } }
                }
            }
            return Native.CallNextHookEx(hook, code, wp, lp);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_TRIGGER) Request(m.WParam != IntPtr.Zero);
            else if (m.Msg == Program.CaptureMessage) Request(true);
            else if (m.Msg == Program.QuitMessage) Close();
            else if (m.Msg == Program.HistoryMessage) OpenHistory(null);
            else if (m.Msg == Program.AiSettingsMessage) ConfigureAi();
            else if (m.Msg == 0x031d && clipboardRetry != null)
            {
                uint pid;Native.GetWindowThreadProcessId(Native.GetClipboardOwner(),out pid);
                if(Native.WeChatProcesses().Contains((int)pid))
                {clipboardSequence=Native.GetClipboardSequenceNumber();clipboardAttempts=0;clipboardRetry.Start();}
            }
            base.WndProc(ref m);
        }
        internal void Request(bool own)
        {
            if (busy || capture != null) return;
            if (BeforeCapture != null) BeforeCapture();
            if(preview!=null)preview.HideForCapture();
            if(historyForm!=null && !historyForm.IsDisposed)historyForm.Hide();
            busy = true; waitForWeChat = !own; requestedAt = DateTime.UtcNow; pending.Start();
        }
        private void PendingTick(object sender, EventArgs e)
        {
            if (waitForWeChat)
            {
                Rectangle[] monitors = Screen.AllScreens.Select(s => s.Bounds).ToArray();
                List<WindowInfo> overlays=Native.Windows(Native.WeChatProcesses()).Where(w=>Routing.IsCaptureWindow(w,baseline,monitors)).ToList();
                if (overlays.Count>0)
                {
                    wechatCaptureHandles.Clear();wechatCaptureHandles.AddRange(overlays.Select(w=>w.Handle));
                    pending.Stop(); busy = false; Program.Log("Alt+A routed to WeChat (capture window observed)"); return;
                }
                if ((DateTime.UtcNow - requestedAt).TotalMilliseconds < 1000) return;
            }
            // Do not open the editor while Alt is physically held down.
            if ((Native.GetAsyncKeyState(0x12) & 0x8000) != 0) return;
            pending.Stop(); OpenCapture(false);
        }
        private void OpenCapture(bool demo)
        {
            if (capture != null) return;
            busy = true;
            try
            {
                if(preview!=null)preview.HideForCapture();
                if(historyForm!=null && !historyForm.IsDisposed)historyForm.Hide();
                Native.DwmFlush();
                Rectangle bounds = SystemInformation.VirtualScreen;
                Bitmap shot = demo ? SelfTests.DemoBitmap(bounds.Size) : new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                if (!demo) { try { using (Graphics g = Graphics.FromImage(shot)) g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy); } catch { shot.Dispose(); throw; } }
                capture = new CaptureForm(shot, bounds, delegate(string message) { tray.ShowBalloonTip(1800, "轻截图", message, ToolTipIcon.Info); }, delegate(Bitmap image) { history.Add(image,"own"); }, null, OpenAi);
                capture.FormClosed += delegate
                {
                    capture.Dispose();capture=null;busy=false;RefreshWeChat();
                    if(!IsDisposed && !Disposing)BeginInvoke((Action)delegate{if(capture==null && !busy && aiWindows.Count==0 && preview!=null)preview.RestoreAfterCapture();});
                };
                capture.Show(); Native.ShowWindow(capture.Handle, 5); capture.Activate(); Native.SetForegroundWindow(capture.Handle);
                Program.Log("own capture opened");
            }
            catch (Exception ex) { busy = false;if(preview!=null)preview.RestoreAfterCapture(); Program.Log("capture failed: " + ex); tray.ShowBalloonTip(3000, "截图未完成", ex.Message, ToolTipIcon.Error); }
        }
        private void ReadWeChatClipboard(object sender,EventArgs e)
        {
            if(Native.GetClipboardSequenceNumber()!=clipboardSequence){clipboardRetry.Stop();return;}
            try
            {
                if(Clipboard.ContainsImage())using(Image image=Clipboard.GetImage())if(image!=null)using(Bitmap bitmap=new Bitmap(image))history.Add(bitmap,"wechat");
                clipboardRetry.Stop();
            }
            catch(System.Runtime.InteropServices.ExternalException){if(++clipboardAttempts>=8)clipboardRetry.Stop();}
            catch(Exception error){clipboardRetry.Stop();Program.Log("clipboard archive failed: "+error.Message);}
        }
        internal void OpenHistory(string selectFile)
        {
            if(capture!=null)return;
            try
            {
                if(historyForm==null || historyForm.IsDisposed)historyForm=new HistoryForm(history,ConfigureRetention,OpenAi);
                historyForm.Reload(selectFile);historyForm.PrepareToShow();historyForm.Show();Native.ShowWindow(historyForm.Handle,5);historyForm.Activate();Native.SetForegroundWindow(historyForm.Handle);
                Program.Log("history opened; displayed="+historyForm.DisplayedCount);
            }
            catch(Exception e)
            {
                Program.Log("history open failed: "+e);
                if(historyForm!=null){historyForm.Dispose();historyForm=null;}
                tray.ShowBalloonTip(3000,"暂时无法打开截图列表","截图文件仍保留，请稍后重试。",ToolTipIcon.Error);
            }
        }
        internal void ShowLatestPreview()
        {
            if(capture!=null || busy)return;
            foreach(string file in history.Files())
                try
                {
                    if(preview==null || preview.IsDisposed)preview=new PreviewCard(OpenHistory);
                    preview.Display(file);return;
                }
                catch(Exception e)
                {if(!(e is IOException || e is ArgumentException || e is OutOfMemoryException || e is UnauthorizedAccessException || e is System.Runtime.InteropServices.ExternalException))throw;Program.Log("latest preview skipped unreadable image: "+e.GetType().Name);}
        }
        private void ConfigureAi()
        {
            if (capture != null) return;
            if (SettingsRequested != null) { SettingsRequested("api"); return; }
            if (aiSettingsForm == null || aiSettingsForm.IsDisposed)
            {
                aiSettingsForm = new AiSettingsForm(AiSettingsStore.CurrentUser());
                aiSettingsForm.FormClosed += delegate { aiSettingsForm = null; };
            }
            aiSettingsForm.Show(); Native.ShowWindow(aiSettingsForm.Handle, 5); aiSettingsForm.Activate(); Native.SetForegroundWindow(aiSettingsForm.Handle);
        }
        // Ownership of image transfers to the queued AI window after this call succeeds.
        private void OpenAi(Bitmap image, bool translate)
        {
            BeginInvoke((Action)delegate
            {
                if (IsDisposed || Disposing) { image.Dispose(); return; }
                AiResultForm form = null;
                try
                {
                    if (preview != null) preview.HideForCapture();
                    form = new AiResultForm(image, translate, AiSettingsStore.CurrentUser()); aiWindows.Add(form);
                    form.FormClosed += delegate { aiWindows.Remove(form); form.Dispose(); };
                    form.Show(); Native.ShowWindow(form.Handle, 5); form.Activate(); Native.SetForegroundWindow(form.Handle);
                }
                catch (Exception e)
                {
                    if (form == null) image.Dispose(); else { aiWindows.Remove(form); form.Dispose(); }
                    Program.Log("AI window failed: " + e.GetType().Name);
                    MessageBox.Show("AI 窗口未能打开，请从截图历史中重试。", "轻截图");
                }
            });
        }
        private void ConfigureRetention()
        {
            if (SettingsRequested != null) { SettingsRequested("capture"); return; }
            using(Form dialog=new Form{Text="截图历史 · 自动清理",FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false})
            {
                LightUi.Kit.Window(dialog,new Size(420,196));
                Label label=new Label{Text="保留最近多少个自然日的截图？",Location=new Point(LightUi.Theme.S(22),LightUi.Theme.S(20)),AutoSize=true,Font=LightUi.Theme.Strong};
                NumericUpDown days=new NumericUpDown{Minimum=1,Maximum=3650,Value=history.KeepDays,Location=new Point(LightUi.Theme.S(24),LightUi.Theme.S(54)),Width=LightUi.Theme.S(100)};LightUi.Kit.Input(days);
                Label help=new Label{Text="1 = 只保留今天；跨天自动清理更早的截图。\n缩短保留天数后，下次启动或跨天时生效。",Location=new Point(LightUi.Theme.S(22),LightUi.Theme.S(92)),Size=LightUi.Theme.S(380,44),ForeColor=LightUi.Theme.TextMuted};
                Button ok=new LightUi.UiButton(LightUi.ButtonKind.Primary){Text="保存",DialogResult=DialogResult.OK,Location=new Point(LightUi.Theme.S(300),LightUi.Theme.S(146)),Size=LightUi.Theme.S(98,34)};
                dialog.Controls.AddRange(new Control[]{label,days,help,ok});dialog.AcceptButton=ok;
                if(dialog.ShowDialog()==DialogResult.OK){history.SetRetention((int)days.Value);Program.Log("retention days="+history.KeepDays);}
            }
        }
        private void UpdateStartup()
        {
            startup.Checked=StartupRegistration.CurrentUser().IsEnabled(Application.ExecutablePath);
        }
        internal bool ForceOwn { get { return forceOwn; } }
        internal int RetentionDays { get { return history.KeepDays; } }
        internal void ApplyPreferences(bool own, int days)
        {
            history.SetRetention(days); forceOwn = own;
            if (own) File.WriteAllText(settingsPath, "1"); else if (File.Exists(settingsPath)) File.Delete(settingsPath);
            ownOnly.Checked = own; RefreshWeChat();
        }
        private void ToggleStartup()
        {
            try
            {
                StartupRegistration registration=StartupRegistration.CurrentUser();
                if(registration.IsEnabled(Application.ExecutablePath))registration.Disable();else registration.Enable(Application.ExecutablePath);
                StartupRegistration.RemoveLegacyRunEntry();
                UpdateStartup();
            }
            catch (Exception e) { MessageBox.Show("开机启动设置失败：" + e.Message, "轻截图"); }
        }
        private static Icon MakeIcon()
        {
            using (Bitmap b = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.Clear(Color.FromArgb(28, 37, 44));
                    using (Pen p = new Pen(Color.FromArgb(51, 218, 163), 3))
                    { g.DrawRectangle(p, 7, 8, 18, 16); g.DrawLine(p, 3, 13, 11, 13); g.DrawLine(p, 12, 3, 12, 12); }
                }
                IntPtr h = b.GetHicon(); try { return (Icon)Icon.FromHandle(h).Clone(); } finally { Native.DestroyIcon(h); }
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !resourcesDisposed)
            {
                resourcesDisposed = true;
                if (hook != IntPtr.Zero) { Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
                if (scan != null) scan.Dispose(); if (pending != null) pending.Dispose();
                if (IsHandleCreated) Native.RemoveClipboardFormatListener(Handle);
                if(clipboardRetry!=null)clipboardRetry.Dispose();if(maintenance!=null)maintenance.Dispose();
                if(historyForm!=null)historyForm.Dispose();if(preview!=null)preview.Dispose();
                foreach (AiResultForm form in aiWindows.ToArray()) form.Dispose(); aiWindows.Clear();
                if (aiSettingsForm != null) aiSettingsForm.Dispose();
                if (capture != null) capture.Dispose();
                if (tray != null) { tray.Visible = false; tray.ContextMenuStrip.Dispose(); tray.Dispose(); }
                if (icon != null) icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
