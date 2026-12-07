using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Reflection;

namespace LightCapture
{
    internal static class SelfTests
    {
        internal static Bitmap DemoBitmap(Size size)
        {
            Bitmap b = new Bitmap(size.Width, size.Height);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(237, 242, 247));
                using (Brush panel = new SolidBrush(Color.FromArgb(25, 37, 55))) g.FillRectangle(panel, 0, 0, size.Width, 90);
                using (Font title = new Font("Microsoft YaHei UI", 24)) g.DrawString("轻截图 · 交互测试画布", title, Brushes.White, 45, 22);
                using (Font body = new Font("Microsoft YaHei UI", 16))
                {
                    g.DrawString("框选 · 标注 · 复制", body, Brushes.DarkSlateGray, 70, 145);
                    g.DrawString("这是测试画布，不包含桌面内容。", body, Brushes.DarkSlateGray, 70, 200);
                }
                using (Brush green = new SolidBrush(Color.FromArgb(49, 214, 157))) g.FillRectangle(green, 70, 280, 240, 130);
                using (Brush blue = new SolidBrush(Color.FromArgb(78, 163, 255))) g.FillEllipse(blue, 370, 280, 180, 130);
            }
            return b;
        }
        internal static int Run(string[] args)
        {
            string output = args.SkipWhile(a => a != "--self-test").Skip(1).FirstOrDefault();
            if (String.IsNullOrEmpty(output)) output = Path.Combine(Program.DataDir, "self-test.txt");
            List<string> report = new List<string>(); int failures = 0;
            Action<string, Action> test = delegate(string name, Action body)
            { try { body(); report.Add("PASS " + name); } catch (Exception e) { failures++; report.Add("FAIL " + name + ": " + e.Message); } };
            test("startup shortcut persists exact target and supports paths with spaces",delegate
            {
                string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"startup test "+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
                string executable=Path.Combine(root,"Light Capture.exe");File.Copy(Application.ExecutablePath,executable);
                StartupRegistration registration=new StartupRegistration(Path.Combine(root,"Startup"));
                if(registration.IsEnabled(executable))throw new Exception("startup unexpectedly enabled");
                registration.Enable(executable);if(!new StartupRegistration(Path.Combine(root,"Startup")).IsEnabled(executable))throw new Exception("shortcut target or arguments lost");
                if(registration.IsEnabled(Application.ExecutablePath))throw new Exception("stale target is reported enabled");
                registration.Enable(Application.ExecutablePath);if(!registration.IsEnabled(Application.ExecutablePath))throw new Exception("moved executable target not updated");
                Equal(1,Directory.GetFiles(Path.Combine(root,"Startup"),"*.lnk").Length);
                registration.Disable();registration.Disable();if(registration.IsEnabled(Application.ExecutablePath))throw new Exception("disabled shortcut remains");
            });
            test("duplicate login startup stays quiet while explicit capture commands still route",delegate
            {
                if(Program.ShouldSendToRunning(new[]{"--startup"}))throw new Exception("login startup would request an unwanted screenshot");
                if(!Program.ShouldSendToRunning(new string[0]) || !Program.ShouldSendToRunning(new[]{"--capture"}) || !Program.ShouldSendToRunning(new[]{"--history"}) || !Program.ShouldSendToRunning(new[]{"--quit"}))throw new Exception("interactive command routing changed");
            });
            test("selection handles reverse dragging and clamps to bitmap", delegate
            {
                Equal(new Rectangle(10, 20, 90, 80), Drawing.Between(new Point(100,100), new Point(10,20)));
                Equal(new Rectangle(0, 0, 20, 30), Drawing.Clamp(new Rectangle(-10,-20,30,50), new Rectangle(0,0,200,200)));
            });
            test("edge-to-edge mouse selection includes every pixel in either drag direction",delegate
            {
                foreach(bool reverse in new[]{false,true})
                using(CaptureForm form=TestCapture(output))
                {
                    Point first=reverse?new Point(639,479):Point.Empty,last=reverse?Point.Empty:new Point(639,479);
                    Call(form,"OnDown",form,new MouseEventArgs(MouseButtons.Left,1,first.X,first.Y,0));
                    Call(form,"OnUp",form,new MouseEventArgs(MouseButtons.Left,1,last.X,last.Y,0));
                    using(Bitmap result=form.BuildResult())
                    {
                        Equal(new Size(640,480),result.Size);
                        Equal(Color.Magenta.ToArgb(),result.GetPixel(639,479).ToArgb());
                    }
                }
            });
            test("crop resize handles stay still on click and reach the final screen pixel",delegate
            {
                using(CaptureForm form=TestCapture(output))
                {
                    BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                    FieldInfo crop=typeof(CaptureForm).GetField("selection",flags);Rectangle initial=new Rectangle(20,100,200,180);crop.SetValue(form,initial);
                    foreach(Point handle in (Point[])typeof(CaptureForm).GetMethod("Handles",flags).Invoke(form,null))
                    {
                        Call(form,"OnDown",form,new MouseEventArgs(MouseButtons.Left,1,handle.X,handle.Y,0));
                        Call(form,"OnUp",form,new MouseEventArgs(MouseButtons.Left,1,handle.X,handle.Y,0));Equal(initial,crop.GetValue(form));
                    }
                    Call(form,"OnDown",form,new MouseEventArgs(MouseButtons.Left,1,219,279,0));
                    Call(form,"OnUp",form,new MouseEventArgs(MouseButtons.Left,1,900,800,0));
                    Equal(Rectangle.FromLTRB(20,100,640,480),crop.GetValue(form));
                }
            });
            test("lost native mouse capture ends a stroke once and restores the toolbar",delegate
            {
                using(CaptureForm form=TestCapture(output))
                {
                    BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                    typeof(CaptureForm).GetField("selection",flags).SetValue(form,new Rectangle(20,100,550,320));
                    form.Show();Native.ShowWindow(form.Handle,4);form.Update();Call(form,"SetTool",Tool.Arrow);
                    Call(form,"OnDown",form,new MouseEventArgs(MouseButtons.Left,1,80,150,0));
                    Call(form,"OnMove",form,new MouseEventArgs(MouseButtons.Left,0,180,200,0));
                    if(!form.Capture)throw new Exception("test did not acquire native mouse capture");form.Capture=false;
                    Equal(false,typeof(CaptureForm).GetField("dragging",flags).GetValue(form));
                    Equal(true,((Panel)typeof(CaptureForm).GetField("bar",flags).GetValue(form)).Visible);
                    List<Mark> marks=(List<Mark>)typeof(CaptureForm).GetField("marks",flags).GetValue(form);Equal(1,marks.Count);
                    Call(form,"OnMove",form,new MouseEventArgs(MouseButtons.None,0,300,300,0));
                    Call(form,"OnUp",form,new MouseEventArgs(MouseButtons.Left,1,300,300,0));Equal(1,marks.Count);Equal(new Point(180,200),marks[0].End);
                    // The host is intentionally offscreen; position the toolbar inside
                    // the synthetic frame for a visual check of its native controls.
                    ((Panel)typeof(CaptureForm).GetField("bar",flags).GetValue(form)).Location=new Point(20,7);
                    using(Bitmap frame=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(frame,form.ClientRectangle);frame.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"capture-ui-synthetic.png"),ImageFormat.Png);}
                    Call(form,"Undo");Equal(0,marks.Count);
                    Call(form,"SetTool",Tool.Pen);Call(form,"OnDown",form,new MouseEventArgs(MouseButtons.Left,1,80,150,0));Call(form,"OnMove",form,new MouseEventArgs(MouseButtons.Left,0,150,200,0));
                    Call(form,"OnKeys",form,new KeyEventArgs(Keys.Control|Keys.Z));Equal(0,marks.Count);Equal(false,form.Capture);
                }
            });
            test("history failure still exports exact PNG and output failures remain retryable",delegate
            {
                using(Bitmap image=DemoBitmap(new Size(640,480)))
                {
                    string path=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"export-without-history.png");
                    bool archived=CaptureForm.ExportResult(image,delegate{throw new UnauthorizedAccessException("simulated unavailable history");},delegate(Bitmap bitmap){bitmap.Save(path,ImageFormat.Png);});
                    Equal(false,archived);using(Bitmap saved=HistoryStore.Load(path)){Equal(image.Size,saved.Size);Equal(image.GetPixel(80,300),saved.GetPixel(80,300));}
                    int attempts=0;
                    try{CaptureForm.ExportResult(image,delegate{attempts++;},delegate{throw new IOException("simulated output failure");});throw new Exception("output error was hidden");}catch(IOException){}
                    Equal(1,attempts);
                    Equal(true,CaptureForm.ExportResult(image,delegate{attempts++;},delegate(Bitmap bitmap){Equal(image.Size,bitmap.Size);}));Equal(2,attempts);
                }
            });
            test("crop preserves exact source pixels and dimensions", delegate
            {
                using (Bitmap source = new Bitmap(120,100))
                {
                    for (int y=0;y<100;y++) for (int x=0;x<120;x++) source.SetPixel(x,y,Color.FromArgb(x*2,y*2,50));
                    using (Bitmap crop = Drawing.Render(source, new Rectangle(17,21,40,30), new Mark[0]))
                    { Equal(new Size(40,30),crop.Size); for(int y=0;y<30;y++) for(int x=0;x<40;x++) Equal(source.GetPixel(x+17,y+21),crop.GetPixel(x,y)); }
                }
            });
            test("all annotation tools render inside output", delegate
            {
                using (Bitmap source = DemoBitmap(new Size(640,480)))
                    foreach (Tool tool in new[] {Tool.Rectangle,Tool.Ellipse,Tool.Arrow,Tool.Pen,Tool.Text,Tool.Mosaic})
                    {
                        Mark mark = new Mark { Tool=tool,Start=new Point(75,285),End=new Point(290,390),Color=Color.Red,Width=3,Text="文字测试" };
                        mark.Points.Add(mark.Start);mark.Points.Add(mark.End);
                        // Mosaic spans a source color boundary so it must change pixels too.
                        if(tool==Tool.Mosaic) { mark.Start=new Point(290,270);mark.End=new Point(330,320); }
                        using(Bitmap plain=Drawing.Render(source,new Rectangle(50,250,400,200),new Mark[0]))
                        using(Bitmap result=Drawing.Render(source,new Rectangle(50,250,400,200),new[]{mark}))
                        {
                            bool changed=false;
                            for(int y=0;y<result.Height && !changed;y++) for(int x=0;x<result.Width;x++) if(result.GetPixel(x,y)!=plain.GetPixel(x,y)) {changed=true;break;}
                            if(!changed) throw new Exception(tool+" did not change output");
                            result.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"test-"+tool+".png"),ImageFormat.Png);
                        }
                    }
            });
            test("empty selection rejected",delegate
            { using(Bitmap b=new Bitmap(10,10)) { try { using(Bitmap ignored=Drawing.Render(b,Rectangle.Empty,new Mark[0])) {} } catch(ArgumentException) {return;} throw new Exception("accepted empty selection"); } });
            test("main chat and login windows do not masquerade as screenshots",delegate
            {
                Rectangle[] screens={new Rectangle(-1920,0,1920,1080),new Rectangle(0,0,2560,1440)};
                HashSet<IntPtr> before=new HashSet<IntPtr>{new IntPtr(1)};
                if(Routing.IsCaptureWindow(new WindowInfo{Handle=new IntPtr(1),Visible=true,Topmost=true,ClassName="QtMain",Bounds=screens[1]},before,screens)) throw new Exception("existing main window counted");
                if(Routing.IsCaptureWindow(new WindowInfo{Handle=new IntPtr(2),Visible=true,ClassName="QtLogin",Bounds=new Rectangle(200,200,350,500)},before,screens)) throw new Exception("login counted");
                if(Routing.IsCaptureWindow(new WindowInfo{Handle=new IntPtr(2),Visible=false,ClassName="Screenshot",Bounds=screens[1]},before,screens)) throw new Exception("hidden screenshot counted");
            });
            test("native screenshot recognized on negative-coordinate monitor",delegate
            {
                Rectangle[] screens={new Rectangle(-1920,-200,1920,1080),new Rectangle(0,0,2560,1440)};
                if(!Routing.IsCaptureWindow(new WindowInfo{Handle=new IntPtr(3),Visible=true,Topmost=true,ClassName="QtOverlay",Bounds=screens[0]},new HashSet<IntPtr>(),screens)) throw new Exception("missed fullscreen overlay");
                if(!Routing.IsCaptureWindow(new WindowInfo{Visible=true,ClassName="WeChatScreenshotWnd",Bounds=new Rectangle(0,0,600,500)},new HashSet<IntPtr>(),screens)) throw new Exception("missed named screenshot");
            });
            test("moving annotations preserves point geometry",delegate
            {
                Mark m=new Mark{Start=new Point(3,7),End=new Point(10,20)};m.Points.Add(new Point(6,8));m.Move(-20,40);
                Equal(new Point(-17,47),m.Start);Equal(new Point(-10,60),m.End);Equal(new Point(-14,48),m.Points[0]);
            });
            test("history persists PNG and skips consecutive duplicate images",delegate
            {
                string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"history-test-"+Guid.NewGuid().ToString("N"));
                HistoryStore history=new HistoryStore(root,root+".settings");
                using(Bitmap image=DemoBitmap(new Size(640,480)))
                {
                    string file=history.Add(image,"own");if(!File.Exists(file))throw new Exception("not persisted");
                    if(history.Add(image,"own")!=null)throw new Exception("duplicate retained");
                    using(Bitmap loaded=HistoryStore.Load(file))Equal(image.Size,loaded.Size);
                }
                Equal(1,history.Files().Length);
            });
            test("retention uses natural days and does not touch foreign files",delegate
            {
                string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"retention-test-"+Guid.NewGuid().ToString("N"));
                HistoryStore history=new HistoryStore(root,root+".settings");DateTime today=new DateTime(2026,10,16);
                string yesterday=Path.Combine(root,"20261015_235959_999_own_aabbcc.png"),current=Path.Combine(root,"20261016_000000_000_wechat_aabbcc.png"),foreign=Path.Combine(root,"keep-me.png");
                File.WriteAllText(yesterday,"fixture");File.WriteAllText(current,"fixture");File.WriteAllText(foreign,"fixture");
                Equal(1,history.Cleanup(today));if(File.Exists(yesterday)||!File.Exists(current)||!File.Exists(foreign))throw new Exception("wrong boundary");
                history.SetRetention(3);Equal(3,new HistoryStore(root,root+".settings").KeepDays);
                File.WriteAllText(yesterday,"fixture");Equal(0,history.Cleanup(today));Equal(2,history.Cleanup(today.AddDays(3)));
                if(!File.Exists(foreign))throw new Exception("removed unrelated file");
            });
            test("favorites survive restart and cleanup without altering PNG pixels",delegate
            {
                string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"favorite-retention-"+Guid.NewGuid().ToString("N"));
                HistoryStore store=new HistoryStore(root,root+".settings");string source;
                using(Bitmap sample=DemoBitmap(new Size(640,480)))source=store.Add(sample,"own");
                string favorite=Path.Combine(root,"20200101_000000_000_own_aabbcc.png"),ordinary=Path.Combine(root,"20200101_000000_001_wechat_aabbcc.png");
                File.Copy(source,favorite);File.Copy(source,ordinary);byte[] before=File.ReadAllBytes(favorite);
                store.SetFavorite(favorite,true);store.SetFavorite(favorite,true);
                HistoryStore restarted=new HistoryStore(root,root+".settings");if(!restarted.IsFavorite(favorite))throw new Exception("favorite was lost on restart");
                Equal(2,restarted.Cleanup(DateTime.Today.AddDays(1)));if(!File.Exists(favorite) || File.Exists(ordinary))throw new Exception("cleanup ignored favorite protection");
                if(!before.SequenceEqual(File.ReadAllBytes(favorite)))throw new Exception("favorite changed the PNG");
                restarted.SetFavorite(favorite,false);if(!File.Exists(favorite))throw new Exception("unfavorite deleted screenshot immediately");
                Equal(1,restarted.Cleanup(DateTime.Today));if(File.Exists(favorite))throw new Exception("unfavorite stayed exempt from cleanup");
                try{store.SetFavorite(Path.Combine(Path.GetDirectoryName(root),"20200101_000000_000_own_escape.png"),true);throw new Exception("allowed favorite outside history");}catch(ArgumentException){}
            });
            test("history favorite button persists state and favorites filter reloads correctly",delegate
            {
                string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"favorite-window-"+Guid.NewGuid().ToString("N"));
                HistoryStore store=new HistoryStore(root,root+".settings");string first;
                using(Bitmap sample=DemoBitmap(new Size(640,480))){first=store.Add(sample,"own");sample.SetPixel(0,0,Color.Red);store.Add(sample,"own");}
                using(HistoryForm form=new HistoryForm(store,delegate{}))
                {
                    form.PrepareToShow();form.Reload(first);
                    form.Location=new Point(-32000,-32000);form.Show();Native.ShowWindow(form.Handle,4);form.Update();
                    BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                    Button favorite=(Button)typeof(HistoryForm).GetField("favorite",flags).GetValue(form);
                    CheckBox filter=(CheckBox)typeof(HistoryForm).GetField("onlyFavorites",flags).GetValue(form);
                    favorite.PerformClick();if(!store.IsFavorite(first))throw new Exception("favorite button did not retain selected image");Equal("取消收藏",favorite.Text);
                    filter.Checked=true;Equal(1,form.DisplayedCount);
                    using(Bitmap frame=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(frame,new Rectangle(Point.Empty,frame.Size));frame.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"history-favorites-layout.png"),ImageFormat.Png);}
                    favorite.PerformClick();Equal(0,form.DisplayedCount);if(favorite.Enabled)throw new Exception("favorite action enabled with no selection");
                    filter.Checked=false;Equal(2,form.DisplayedCount);
                }
            });
            test("short click, hold threshold, cancellation and next press stay distinct",delegate
            {
                HoldGesture hold=new HoldGesture();hold.Begin(100);
                if(hold.Advance(699)||hold.SuppressClick)throw new Exception("short press became a hold");
                hold.End();if(hold.SuppressClick)throw new Exception("short click suppressed");
                hold.Begin(1000);if(!hold.Advance(1600)||!hold.SuppressClick)throw new Exception("hold did not fire");
                if(hold.Advance(1700))throw new Exception("hold fired twice");hold.End();
                if(!hold.SuppressClick)throw new Exception("hold released as a short click");
                hold.Begin(2000);hold.Cancel();if(hold.Advance(3000)||!hold.SuppressClick)throw new Exception("cancelled drag opened picker");
                hold.Begin(4000);hold.End();if(hold.SuppressClick)throw new Exception("previous hold blocked new short click");
                hold.Reset();if(hold.SuppressClick || hold.Active)throw new Exception("keyboard action blocked");
            });
            test("three custom colors and two pinned tools survive restart",delegate
            {
                string file=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"toolbar-"+Guid.NewGuid().ToString("N")+".settings");
                ToolbarPreferences settings=new ToolbarPreferences(file);
                Equal(3,settings.Colors.Length);Equal(2,settings.Pinned.Length);
                settings.Colors[0]=Color.FromArgb(14,181,166);settings.Colors[1]=Color.FromArgb(100,20,200);settings.Colors[2]=Color.White;settings.SelectedColor=1;
                settings.SetPinned(0,Tool.Text);settings.SetPinned(1,Tool.Mosaic);
                ToolbarPreferences reloaded=new ToolbarPreferences(file);
                for(int i=0;i<3;i++)Equal(settings.Colors[i].ToArgb(),reloaded.Colors[i].ToArgb());
                Equal(1,reloaded.SelectedColor);Equal(Tool.Text,reloaded.Pinned[0]);Equal(Tool.Mosaic,reloaded.Pinned[1]);
                reloaded.SetPinned(0,Tool.Mosaic);reloaded=new ToolbarPreferences(file);
                Equal(Tool.Mosaic,reloaded.Pinned[0]);Equal(Tool.Text,reloaded.Pinned[1]);
                if(ToolbarPreferences.UsesColor(Tool.Mosaic)||ToolbarPreferences.UsesColor(Tool.Select)||!ToolbarPreferences.UsesColor(Tool.Text))throw new Exception("wrong color options");
                Equal(6,ToolbarPreferences.AllTools.Length);
            });
            test("malformed toolbar settings retain safe defaults",delegate
            {
                string file=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"toolbar-invalid-"+Guid.NewGuid().ToString("N")+".settings");
                File.WriteAllLines(file,new[]{"color0=garbage","color1=FFFFFFF","tool0=Select","tool1=999","selectedColor=8"});
                ToolbarPreferences settings=new ToolbarPreferences(file);Equal(Tool.Rectangle,settings.Pinned[0]);Equal(Tool.Arrow,settings.Pinned[1]);Equal(0,settings.SelectedColor);
            });
            test("history thumbnails survive deferred native handle creation and repeated reload",delegate
            {
                string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"history-window-"+Guid.NewGuid().ToString("N"));
                HistoryStore store=new HistoryStore(root,root+".settings");
                using(Bitmap sample=DemoBitmap(new Size(640,480)))
                    for(int i=0;i<3;i++){sample.SetPixel(i,0,Color.FromArgb(i*60,30,90));store.Add(sample,"own");}
                using(HistoryForm form=new HistoryForm(store,delegate{}))
                {
                    BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic;
                    ImageList thumbs=(ImageList)typeof(HistoryForm).GetField("thumbs",fields).GetValue(form);
                    // The reported stack fails here, when the first visible history list materializes its images.
                    IntPtr nativeImages=thumbs.Handle;Equal(3,thumbs.Images.Count);
                    ListView list=(ListView)typeof(HistoryForm).GetField("list",fields).GetValue(form);IntPtr listHandle=list.Handle;
                    for(int i=0;i<4;i++){form.Reload(store.Files()[1]);Equal(3,thumbs.Images.Count);Equal(3,list.Items.Count);}
                    typeof(Control).GetMethod("RecreateHandle",fields).Invoke(list,null);nativeImages=thumbs.Handle;Equal(3,thumbs.Images.Count);Equal(3,list.Items.Count);
                }
            });
            test("unreadable history image is skipped without breaking valid entries",delegate
            {
                string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"history-corrupt-"+Guid.NewGuid().ToString("N"));
                HistoryStore store=new HistoryStore(root,root+".settings");
                using(Bitmap sample=DemoBitmap(new Size(640,480)))store.Add(sample,"own");
                string corrupt=Path.Combine(root,DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+"_own_badc0d.png");File.WriteAllText(corrupt,"invalid image fixture");
                using(HistoryForm form=new HistoryForm(store,delegate{}))
                {
                    form.PrepareToShow();Equal(1,form.DisplayedCount);form.Reload(null);Equal(1,form.DisplayedCount);
                    if(!File.Exists(corrupt))throw new Exception("unreadable original was removed");
                }
            });
            test("preview has an explicit list button and respects manual dismissal",delegate
            {
                string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"preview-card-"+Guid.NewGuid().ToString("N"));
                HistoryStore store=new HistoryStore(root,root+".settings");string file;
                using(Bitmap sample=DemoBitmap(new Size(640,480)))file=store.Add(sample,"own");
                string requested=null;
                using(PreviewCard card=new PreviewCard(delegate(string path){requested=path;}))
                {
                    card.LoadCapture(file);Equal(FormStartPosition.Manual,card.StartPosition);
                    Button button=card.Controls.OfType<Button>().Single(b=>b.Name=="OpenCaptureHistory");Equal("截图列表",button.Text);
                    typeof(Button).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(button,new object[]{EventArgs.Empty});Equal(file,requested);
                    card.Location=new Point(-32000,-32000);card.Show();Native.ShowWindow(card.Handle,4);card.Update();
                    using(Bitmap frame=new Bitmap(card.Width,card.Height))
                    {card.DrawToBitmap(frame,new Rectangle(Point.Empty,frame.Size));frame.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"preview-card-layout.png"),ImageFormat.Png);}
                    FormClosingEventArgs closing=new FormClosingEventArgs(CloseReason.UserClosing,false);
                    typeof(PreviewCard).GetMethod("OnFormClosing",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(card,new object[]{closing});
                    if(!closing.Cancel)throw new Exception("preview was destroyed instead of hidden");
                    card.RestoreAfterCapture();if(card.Visible)throw new Exception("manually dismissed preview reopened");
                }
            });
            test("preview counts down 15 visible seconds, pauses for capture and keeps history",delegate
            {
                string root=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"preview-timeout-"+Guid.NewGuid().ToString("N"));
                HistoryStore store=new HistoryStore(root,root+".settings");string file;
                using(Bitmap sample=DemoBitmap(new Size(640,480)))file=store.Add(sample,"own");
                using(PreviewCard card=new PreviewCard(delegate{}))
                {
                    card.LoadCapture(file);Equal(15,card.RemainingSeconds);
                    card.Location=new Point(-32000,-32000);card.Show();Native.ShowWindow(card.Handle,4);
                    System.Diagnostics.Stopwatch wait=System.Diagnostics.Stopwatch.StartNew();
                    while(card.RemainingSeconds==15 && wait.ElapsedMilliseconds<2500){Application.DoEvents();System.Threading.Thread.Sleep(20);}
                    if(card.RemainingSeconds>=15)throw new Exception("visible preview countdown did not start");
                    card.HideForCapture();int paused=card.RemainingSeconds;System.Threading.Thread.Sleep(250);Application.DoEvents();Equal(paused,card.RemainingSeconds);
                    card.RestoreAfterCapture();if(!card.Visible)throw new Exception("capture cancellation did not restore preview");
                    card.LoadCapture(file);Equal(15,card.RemainingSeconds);
                    if(!card.Text.Contains("15"))throw new Exception("countdown is missing from title");
                    wait.Restart();
                    while(card.Visible && wait.ElapsedMilliseconds<17500){Application.DoEvents();System.Threading.Thread.Sleep(20);}
                    if(card.Visible || wait.ElapsedMilliseconds<15000)throw new Exception("preview did not close at 15 seconds");
                    Equal(0,card.RemainingSeconds);if(!File.Exists(file))throw new Exception("closing preview deleted history");
                    card.RestoreAfterCapture();if(card.Visible)throw new Exception("expired preview reopened after capture");
                    card.LoadCapture(file);card.RestoreAfterCapture();Equal(15,card.RemainingSeconds);
                    if(!card.Visible)throw new Exception("new capture did not reset expired preview");
                    card.Close();if(card.Visible)throw new Exception("manual close stopped working");
                }
            });
            test("font size persists independently and old settings keep the default",delegate
            {
                string file=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"font-"+Guid.NewGuid().ToString("N")+".settings");
                File.WriteAllLines(file,new[]{"color0=FF0000","selectedColor=0"});
                ToolbarPreferences settings=new ToolbarPreferences(file);Equal(TextSize.Default,settings.FontSize);
                settings.FontSize=57;settings.Save();Equal(57,new ToolbarPreferences(file).FontSize);
                File.WriteAllLines(file,new[]{"textSize=9999"});Equal(TextSize.Default,new ToolbarPreferences(file).FontSize);
            });
            test("font picker number input and slider update the same live size",delegate
            {
                using(TextSizePicker picker=new TextSizePicker())
                {
                    int observed=0;picker.ValueChanged+=delegate(int value){observed=value;};
                    NumericUpDown number=picker.Controls.OfType<NumericUpDown>().Single();TrackBar slider=picker.Controls.OfType<TrackBar>().Single();
                    number.Value=37;Equal(37,picker.Value);Equal(37,slider.Value);Equal(37,observed);
                    slider.Value=84;Equal(84,(int)number.Value);Equal(84,observed);
                    number.Text="63";Equal(63,picker.Value);Equal(63,observed);
                    number.Text="999";picker.CommitInput();Equal(TextSize.Maximum,picker.Value);Equal(TextSize.Maximum,slider.Value);
                    picker.SetValue(-20,true);Equal(TextSize.Minimum,picker.Value);
                }
            });
            test("empty text preview never enters output and live size is committed exactly",delegate
            {
                string file=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"preview-"+Guid.NewGuid().ToString("N")+".settings");
                ToolbarPreferences settings=new ToolbarPreferences(file);
                BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                using(CaptureForm form=new CaptureForm(DemoBitmap(new Size(640,480)),new Rectangle(-32000,-32000,640,480),delegate{},delegate{},settings))
                {
                    Rectangle selection=new Rectangle(20,100,550,320);
                    typeof(CaptureForm).GetField("selection",flags).SetValue(form,selection);
                    typeof(CaptureForm).GetMethod("SetTool",flags).Invoke(form,new object[]{Tool.Text});
                    typeof(CaptureForm).GetMethod("SetTextSize",flags).Invoke(form,new object[]{44,false});
                    using(Bitmap frame=new Bitmap(640,480))
                    {
                        using(Graphics graphics=Graphics.FromImage(frame))typeof(CaptureForm).GetMethod("OnPaint",flags).Invoke(form,new object[]{new PaintEventArgs(graphics,new Rectangle(0,0,640,480))});
                        frame.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"font-size-preview.png"),ImageFormat.Png);
                        using(Bitmap result=form.BuildResult())using(Bitmap source=DemoBitmap(new Size(640,480)))
                        {
                            bool previewVisible=false;
                            for(int y=0;y<result.Height;y+=2)for(int x=0;x<result.Width;x+=2)
                            {
                                Equal(source.GetPixel(x+selection.X,y+selection.Y),result.GetPixel(x,y));
                                if(frame.GetPixel(x+selection.X,y+selection.Y)!=result.GetPixel(x,y))previewVisible=true;
                            }
                            if(!previewVisible)throw new Exception("preview was not painted");
                        }
                    }
                    typeof(CaptureForm).GetMethod("BeginText",flags).Invoke(form,new object[]{new Point(40,140)});
                    SceneTextBox editor=(SceneTextBox)typeof(CaptureForm).GetField("textInput",flags).GetValue(form);editor.Text="实际文字 Aa";
                    typeof(CaptureForm).GetMethod("SetTextSize",flags).Invoke(form,new object[]{72,false});Equal(72f,editor.Font.Size);
                    typeof(CaptureForm).GetMethod("CommitText",flags).Invoke(form,null);
                    List<Mark> marks=(List<Mark>)typeof(CaptureForm).GetField("marks",flags).GetValue(form);
                    Equal(1,marks.Count);Equal(72,marks[0].FontSize);Equal("实际文字 Aa",marks[0].Text);
                    using(Bitmap result=form.BuildResult())result.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"font-size-committed.png"),ImageFormat.Png);
                }
            });
            test("annotation hit testing follows visible outlines and text bounds",delegate
            {
                Mark rectangle=new Mark{Tool=Tool.Rectangle,Start=new Point(20,20),End=new Point(120,100),Width=3};
                if(!Drawing.HitMark(rectangle,new Point(50,20)) || Drawing.HitMark(rectangle,new Point(50,50)))throw new Exception("rectangle hit target includes empty interior");
                Mark ellipse=new Mark{Tool=Tool.Ellipse,Start=rectangle.Start,End=rectangle.End,Width=3};
                if(!Drawing.HitMark(ellipse,new Point(70,20)) || Drawing.HitMark(ellipse,new Point(20,20)))throw new Exception("ellipse hit target is rectangular");
                Mark pen=new Mark{Tool=Tool.Pen,Start=new Point(10,10),End=new Point(50,50),Width=3};pen.Points.Add(pen.Start);pen.Points.Add(pen.End);
                if(!Drawing.HitMark(pen,new Point(30,30)) || Drawing.HitMark(pen,new Point(10,50)))throw new Exception("pen hit target ignored its stroke");
                Mark text=new Mark{Tool=Tool.Text,Start=new Point(40,40),Text="editable\n文字",FontSize=32};
                Rectangle bounds=Drawing.MarkBounds(text);if(bounds.Height<50 || !Drawing.HitMark(text,new Point(45,45)))throw new Exception("multiline text bounds are incorrect");
            });
            test("pre-save shape edits move, resize, recolor and undo without moving crop",delegate
            {
                string config=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"edit-shape-"+Guid.NewGuid().ToString("N")+".settings");
                using(CaptureForm form=new CaptureForm(DemoBitmap(new Size(640,480)),new Rectangle(-32000,-32000,640,480),delegate{},delegate{},new ToolbarPreferences(config)))
                {
                    BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;Rectangle selection=new Rectangle(20,100,550,320);
                    typeof(CaptureForm).GetField("selection",flags).SetValue(form,selection);
                    List<Mark> marks=(List<Mark>)typeof(CaptureForm).GetField("marks",flags).GetValue(form);
                    marks.Add(new Mark{Tool=Tool.Rectangle,Start=new Point(80,160),End=new Point(200,240),Color=Color.Red,Width=3});
                    Call(form,"OnDown",form,new MouseEventArgs(MouseButtons.Left,1,120,160,0));Call(form,"OnMove",form,new MouseEventArgs(MouseButtons.Left,0,140,175,0));Call(form,"OnUp",form,new MouseEventArgs(MouseButtons.Left,1,140,175,0));
                    Equal(new Point(100,175),marks[0].Start);Equal(selection,typeof(CaptureForm).GetField("selection",flags).GetValue(form));
                    Call(form,"SelectColor",2);Equal(Color.FromArgb(78,163,255),marks[0].Color);Call(form,"Undo");Equal(Color.Red,marks[0].Color);Equal(new Point(100,175),marks[0].Start);
                    Call(form,"SelectMark",marks[0]);Call(form,"CycleSizeOrStroke");Equal(5,marks[0].Width);Call(form,"Undo");Equal(3,marks[0].Width);
                    Call(form,"SelectMark",marks[0]);Call(form,"OnDown",form,new MouseEventArgs(MouseButtons.Left,1,220,255,0));Call(form,"OnMove",form,new MouseEventArgs(MouseButtons.Left,0,260,300,0));Call(form,"OnUp",form,new MouseEventArgs(MouseButtons.Left,1,260,300,0));
                    Equal(new Point(260,300),marks[0].End);Call(form,"Undo");Equal(new Point(220,255),marks[0].End);
                    Call(form,"SelectMark",marks[0]);Call(form,"OnKeys",form,new KeyEventArgs(Keys.Delete));Equal(0,marks.Count);Call(form,"Undo");Equal(1,marks.Count);
                    Mark arrow=new Mark{Tool=Tool.Arrow,Start=new Point(300,180),End=new Point(400,250),Color=Color.Red,Width=3};marks.Add(arrow);Call(form,"SelectMark",arrow);
                    Call(form,"OnDown",form,new MouseEventArgs(MouseButtons.Left,1,400,250,0));Call(form,"OnMove",form,new MouseEventArgs(MouseButtons.Left,0,450,290,0));Call(form,"OnUp",form,new MouseEventArgs(MouseButtons.Left,1,450,290,0));
                    Equal(new Point(300,180),arrow.Start);Equal(new Point(450,290),arrow.End);Call(form,"Undo");Equal(new Point(400,250),marks[1].End);
                }
            });
            test("pre-save text reopens in place, commits once and Escape preserves original",delegate
            {
                string config=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"edit-text-"+Guid.NewGuid().ToString("N")+".settings");int archived=0;
                using(CaptureForm form=new CaptureForm(DemoBitmap(new Size(640,480)),new Rectangle(-32000,-32000,640,480),delegate{},delegate{archived++;},new ToolbarPreferences(config)))
                {
                    BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                    typeof(CaptureForm).GetField("selection",flags).SetValue(form,new Rectangle(20,100,550,320));
                    List<Mark> marks=(List<Mark>)typeof(CaptureForm).GetField("marks",flags).GetValue(form);
                    Mark text=new Mark{Tool=Tool.Text,Start=new Point(40,140),End=new Point(40,140),Text="原来的文字",Color=Color.Red,Width=3,FontSize=19};marks.Add(text);
                    marks.Add(new Mark{Tool=Tool.Rectangle,Start=new Point(300,180),End=new Point(400,250),Color=Color.Blue,Width=3});
                    Call(form,"OnCanvasDoubleClick",form,new MouseEventArgs(MouseButtons.Left,2,45,145,0));Equal(0,archived);
                    SceneTextBox editor=(SceneTextBox)typeof(CaptureForm).GetField("textInput",flags).GetValue(form);if(editor==null)throw new Exception("double-click did not reopen text");Equal(text.Text,editor.Text);
                    editor.Text="修改后的文字";Call(form,"SetTextSize",42,false);Call(form,"CommitText");Equal(2,marks.Count);Equal("修改后的文字",marks[0].Text);Equal(42,marks[0].FontSize);if(!Object.ReferenceEquals(text,marks[0]))throw new Exception("text layer was replaced or reordered");
                    Call(form,"EditText",text);editor=(SceneTextBox)typeof(CaptureForm).GetField("textInput",flags).GetValue(form);editor.Text="丢弃这次修改";Call(form,"SetTextSize",70,false);
                    typeof(Control).GetMethod("OnKeyDown",flags).Invoke(editor,new object[]{new KeyEventArgs(Keys.Escape)});Equal("修改后的文字",marks[0].Text);Equal(42,marks[0].FontSize);Equal(2,marks.Count);
                    Equal(42,((ToolbarPreferences)typeof(CaptureForm).GetField("preferences",flags).GetValue(form)).FontSize);
                    Call(form,"Undo");Equal("原来的文字",marks[0].Text);Equal(19,marks[0].FontSize);
                    using(Bitmap result=form.BuildResult())result.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"editable-annotations.png"),ImageFormat.Png);
                }
            });
            test("text font rendering uses explicit size rather than pen width",delegate
            {
                using(Bitmap source=new Bitmap(300,150))
                {
                    Mark one=new Mark{Tool=Tool.Text,Start=new Point(5,5),Text="Aa文字",Color=Color.Red,Width=3,FontSize=42};
                    Mark two=new Mark{Tool=Tool.Text,Start=one.Start,Text=one.Text,Color=one.Color,Width=8,FontSize=42};
                    using(Bitmap a=Drawing.Render(source,new Rectangle(0,0,300,150),new[]{one}))
                    using(Bitmap b=Drawing.Render(source,new Rectangle(0,0,300,150),new[]{two}))
                        for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++)Equal(a.GetPixel(x,y),b.GetPixel(x,y));
                }
            });
            test("native text editor preserves screenshot background while typing and deleting",delegate
            {
                using(Bitmap background=new Bitmap(240,100))
                {
                    for(int y=0;y<100;y++)for(int x=0;x<240;x++)background.SetPixel(x,y,Color.FromArgb(40+x%180,60+y,90+x%90));
                    using(OffscreenTestHost host=new OffscreenTestHost{ClientSize=new Size(260,120)})
                    using(SceneTextBox edit=new SceneTextBox(background){Location=Point.Empty,ForeColor=Color.White,Font=new Font("Microsoft YaHei UI",19,FontStyle.Regular,GraphicsUnit.Pixel)})
                    {
                        host.Editor=edit;host.Controls.Add(edit);IntPtr hostHandle=host.Handle;IntPtr childHandle=edit.Handle;
                        host.Show();Native.ShowWindow(host.Handle,4);host.Update();edit.Update();
                        foreach(string sample in new[]{"正在输入文字 abc","", "重写"})
                        {
                            edit.Text=sample;
                            using(Bitmap rendered=new Bitmap(240,100))
                            {
                                using(Graphics graphics=Graphics.FromImage(rendered))
                                {
                                    IntPtr dc=graphics.GetHdc();
                                    try{Native.SendMessage(edit.Handle,0x0014,dc,IntPtr.Zero);Native.SendMessage(edit.Handle,0x0318,dc,new IntPtr(12));}
                                    finally{graphics.ReleaseHdc(dc);}
                                }
                                rendered.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"text-editor-probe.png"),ImageFormat.Png);
                                if(edit.BackgroundRequests==0)throw new Exception("native editor did not request background during offscreen rendering");
                                for(int y=60;y<95;y+=7)for(int x=5;x<235;x+=11)Equal(background.GetPixel(x,y),rendered.GetPixel(x,y));
                                rendered.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),sample.Length==0?"text-editor-cleared.png":"text-editor-live.png"),ImageFormat.Png);
                            }
                        }
                        edit.Font.Dispose();
                    }
                }
            });
            AiSelfTests.Run(test, output);
            report.Add("Result: "+(failures==0?"PASS":"FAIL")+"; failures="+failures);
            File.WriteAllLines(output,report.ToArray()); return failures==0?0:1;
        }
        private static CaptureForm TestCapture(string output)
        {
            string config=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),"capture-"+Guid.NewGuid().ToString("N")+".settings");
            Bitmap scene=DemoBitmap(new Size(640,480));scene.SetPixel(639,479,Color.Magenta);
            return new CaptureForm(scene,new Rectangle(-32000,-32000,640,480),delegate{},delegate{},new ToolbarPreferences(config));
        }
        private sealed class OffscreenTestHost:Form
        {
            internal SceneTextBox Editor;
            internal OffscreenTestHost(){StartPosition=FormStartPosition.Manual;Location=new Point(-32000,-32000);ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;}
            protected override bool ShowWithoutActivation{get{return true;}}
            protected override void WndProc(ref Message message){if(Editor!=null && Editor.HandleBackground(ref message))return;base.WndProc(ref message);}
        }
        private static void Equal(object expected,object actual) { if(!expected.Equals(actual)) throw new Exception("expected "+expected+", got "+actual); }
        private static void Call(object target,string method,params object[] args){target.GetType().GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.DeclaredOnly).Invoke(target,args);}
    }
}
