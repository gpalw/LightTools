using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Threading.Tasks;
namespace LightTools
{
    internal sealed class TimerTool : ILightTool
    {
        Countdown timer;
        readonly Func<Rectangle,Bitmap> capture;
        public TimerTool() : this(Grab) {}
        internal TimerTool(Func<Rectangle,Bitmap> captureSource) { capture=captureSource; }
        internal bool ReadKey, PickKey;
        volatile bool busy;
        bool disposed;
        string RegionPath { get { return Path.Combine(Program.DataDir,"timer-region.txt"); } }
        public string Id { get { return "timer"; } }
        public string Name { get { return "轻计时"; } }
        public string Shortcut { get { return "置顶倒计时"; } }
        public string Description { get { return "置顶倒计时、循环队列、番茄钟和游戏区域读时。"; } }
        public ToolAction[] Actions { get { return new[] {
            new ToolAction("打开轻计时", Open),
            new ToolAction("读取游戏时间"+(ReadKey ? " · Alt+T" : ""),delegate {Sync(false);}),
            new ToolAction("重新框选时间"+(PickKey ? " · Alt+Shift+T" : ""),delegate {Sync(true);})
        }; } }
        internal void EnsureTimer(bool activate) {
            if(timer!=null) return;
            timer=new Countdown();
            timer.ReadScreen+=Sync;
            timer.View.Closed+=delegate { timer=null; };
            if(!ReadKey || !PickKey)
                ((System.Windows.Controls.TextBlock)timer.View.FindName("keyInfo")).Text="快捷键冲突，请左键读取或右键重选相机图标";
            System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(timer.View);
            timer.View.ShowActivated=activate;
            timer.View.Show();
        }
        internal void Open() {
            EnsureTimer(true);
            timer.View.WindowState=System.Windows.WindowState.Normal;
            timer.View.Activate();
        }
        static Bitmap Grab(Rectangle area) {
            var image=new Bitmap(area.Width,area.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try {
                using(var g=Graphics.FromImage(image)) g.CopyFromScreen(area.Location,Point.Empty,area.Size,CopyPixelOperation.SourceCopy);
                return image;
            } catch { image.Dispose(); throw; }
        }
        static bool Valid(Rectangle rect) {
            return rect.Width>=8 && rect.Width<=2048 && rect.Height>=6 && rect.Height<=512 &&
                Screen.FromRectangle(rect).Bounds.Contains(rect);
        }
        Rectangle LastRegion() {
            if(!File.Exists(RegionPath)) return Rectangle.Empty;
            var lines=File.ReadAllLines(RegionPath);
            int x,y,w,h;
            if(lines.Length!=4 || !int.TryParse(lines[0],out x) || !int.TryParse(lines[1],out y)
               || !int.TryParse(lines[2],out w) || !int.TryParse(lines[3],out h)) return Rectangle.Empty;
            var rect=new Rectangle(x,y,w,h);
            return Valid(rect) ? rect : Rectangle.Empty;
        }
        LiveTimerPicker picker;
        int generation;
        void Pick() {
            var active=timer;
            if(active!=null) active.View.Opacity=0;
            picker=new LiveTimerPicker();
            picker.FormClosed+=delegate {
                var area=picker.Result;
                picker=null;
                if(active!=null && timer==active) active.View.Opacity=1;
                if(disposed || area.IsEmpty) return;
                if(!Valid(area)) { EnsureTimer(false); timer.Report("请只框选时间数字和分隔符"); return; }
                try {
                    Directory.CreateDirectory(Program.DataDir);
                    File.WriteAllLines(RegionPath,new[]{area.X.ToString(),area.Y.ToString(),area.Width.ToString(),area.Height.ToString()});
                } catch(Exception) { EnsureTimer(false); timer.Report("无法保存区域"); return; }
                // Wait until the transparent picker is gone before sampling the live frame.
                var wait=new Timer { Interval=65 };
                int request=generation;
                wait.Tick+=delegate {
                    wait.Stop(); wait.Dispose();
                    if(!disposed && generation==request) Sync(false);
                };
                wait.Start();
            };
            picker.Show();
        }
        static bool Covers(Countdown instance,Rectangle region) {
            if(instance==null || !instance.View.IsVisible) return false;
            var w=instance.View;
            var tl=w.PointToScreen(new System.Windows.Point());
            var br=w.PointToScreen(new System.Windows.Point(w.ActualWidth,w.ActualHeight));
            return Rectangle.FromLTRB((int)tl.X,(int)tl.Y,(int)br.X,(int)br.Y).IntersectsWith(region);
        }
        // Two adjacent integer readings bracket the game's second boundary.
        async void TrackTick(Countdown instance, int request, Rectangle region, int initial, Stopwatch clock) {
            if(initial<=0 || Covers(instance,region)) return;
            int revision=instance.Revision;
            var dispatcher=instance.View.Dispatcher;
            string format=instance.Format;
            double last=0;
            try {
                while(clock.Elapsed.TotalSeconds<1.30) {
                    await Task.Delay(65);
                    Bitmap frame=null;
                    double stamp=0;
                    dispatcher.Invoke((Action)delegate {
                        if(disposed || request!=generation || instance!=timer || instance.Revision!=revision ||
                           clock.Elapsed.TotalSeconds>1.35 || Covers(instance,region)) return;
                        stamp=clock.Elapsed.TotalSeconds;
                        frame=capture(region);
                    });
                    if(frame==null) return;
                    int value;
                    using(frame) value=await Task.Run(delegate { return ClockReader.Read(frame,format); });
                    if(value==initial) { last=stamp; continue; }
                    if(value<0) continue;
                    if(value==initial-1 && stamp-last<=0.40) {
                        double boundary=(last+stamp)/2;
                        dispatcher.Invoke((Action)delegate {
                            if(!disposed && request==generation && timer==instance && instance.Revision==revision)
                                instance.AlignTick(value,clock.Elapsed.TotalSeconds-boundary);
                        });
                    }
                    return;
                }
            } catch(Exception) { /* Keep the original timestamp if follow-up capture fails. */ }
        }
        internal async void Sync(bool select) {
            if(disposed || busy || picker!=null) return;
            int request=++generation;
            if(timer!=null && timer.InSettings) {
                ((System.Windows.Controls.TextBlock)timer.View.FindName("notice")).Text="请先保存或关闭设置，再读取时间"; return;
            }
            var dispatcher=System.Windows.Threading.Dispatcher.CurrentDispatcher;
            busy=true;
            try {
                Rectangle region=select ? Rectangle.Empty : LastRegion();
                if(region.IsEmpty) { Pick(); return; }
                var active=Covers(timer,region) ? timer : null;
                Bitmap image;
                var latency=new Stopwatch();
                try {
                    if(active!=null) {
                        active.View.Opacity=0;
                        active.View.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Render,(Action)delegate {});
                    }
                    LightCapture.Native.DwmFlush();
                    latency.Start();
                    image=capture(region);
                } finally { if(active!=null && active==timer) active.View.Opacity=1; }
                using(image) {
                    EnsureTimer(false);
                    var instance=timer;
                    int revision=timer.Revision;
                    string format=timer.Format;
                    int result=await Task.Run(delegate { return ClockReader.Read(image,format); });
                    dispatcher.Invoke((Action)delegate {
                        if(disposed || timer!=instance || timer.Revision!=revision) return;
                        if(result<0) { timer.Report("未识别 · Alt+Shift+T 重选"); return; }
                        timer.SyncTime(result,latency.Elapsed.TotalSeconds);
                        TrackTick(instance,request,region,result,latency);
                    });
                }
            } catch(Exception ex) {
                dispatcher.Invoke((Action)delegate { if(!disposed) {
                    Program.Log("timer OCR: "+ex.GetType().Name);
                    EnsureTimer(false);
                    timer.Report("读时失败，请检查画面或区域");
                }});
            } finally { busy=false; }
        }
        public Control CreateSettings() {
            var p=Shell.Column();
            p.Controls.Add(Shell.Note("点击时间开始或暂停。窗口激活时，按 + 或 − 调整剩余时间。输入框留空默认 5 秒。"));
            p.Controls.Add(Shell.Note("按 Alt+T 首次框选，之后再次按下即可读取同一位置并开始倒计时。Alt+Shift+T 重新框选。"));
            p.Controls.Add(Shell.Note("点击轻计时齿轮设置识别格式。仅在触发时本地识别，不上传或保存截图。"));
            var launch=LightUi.Kit.Button("OpenTimer","打开轻计时",LightUi.ButtonKind.Secondary);
            launch.Click+=delegate { Open(); };
            p.Controls.Add(launch);
            return p;
        }
        public void SaveSettings() {}
        public void Dispose() { disposed=true; if(picker!=null) picker.Close(); if(timer!=null) timer.View.Close(); }
    }
}
