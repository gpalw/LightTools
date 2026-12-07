using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace LightCapture
{
    internal sealed class HistoryStore
    {
        internal readonly string Root;
        internal int KeepDays { get; private set; }
        internal event Action<string> Added;
        private string lastHash;
        private readonly string settings;
        internal HistoryStore(string root, string settingsFile)
        {
            Root = Path.GetFullPath(root); settings = settingsFile; Directory.CreateDirectory(Root);
            int days; KeepDays = File.Exists(settings) && Int32.TryParse(File.ReadAllText(settings).Trim(), out days) && days >= 1 && days <= 3650 ? days : 1;
        }
        internal void SetRetention(int days)
        { if (days < 1 || days > 3650) throw new ArgumentOutOfRangeException("days"); File.WriteAllText(settings, days.ToString(CultureInfo.InvariantCulture)); KeepDays = days; }
        private string FavoritePath(string file)
        {
            string full=Path.GetFullPath(file);
            if(!String.Equals(Path.GetDirectoryName(full),Root,StringComparison.OrdinalIgnoreCase) || !Timestamp(full).HasValue || !String.Equals(Path.GetExtension(full),".png",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("请选择历史中的截图");
            return full+".favorite";
        }
        internal bool IsFavorite(string file){return File.Exists(FavoritePath(file));}
        internal void SetFavorite(string file,bool favorite)
        {
            string marker=FavoritePath(file);
            if(!File.Exists(file))throw new FileNotFoundException("截图已不存在",file);
            if(favorite){using(FileStream stream=new FileStream(marker,FileMode.OpenOrCreate,FileAccess.Write,FileShare.Read)){stream.WriteByte(1);stream.Flush(true);}}
            else if(File.Exists(marker))File.Delete(marker);
        }
        internal string Add(Bitmap bitmap, string source)
        {
            byte[] data;
            using (MemoryStream stream = new MemoryStream()) { bitmap.Save(stream, ImageFormat.Png); data = stream.ToArray(); }
            string hash; using (SHA256 algorithm = SHA256.Create()) hash = Convert.ToBase64String(algorithm.ComputeHash(data));
            if (hash == lastHash) return null;
            string filename = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) + "_" + (source == "wechat" ? "wechat" : "own") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".png";
            string path = Path.Combine(Root, filename);
            // The history file is durable before the clipboard/editor can be closed.
            using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { stream.Write(data, 0, data.Length); stream.Flush(true); }
            lastHash = hash; if (Added != null) Added(path); return path;
        }
        internal string[] Files()
        { return Directory.GetFiles(Root, "*.png", SearchOption.TopDirectoryOnly).Where(f => Timestamp(f).HasValue).OrderByDescending(Path.GetFileName).ToArray(); }
        internal static DateTime? Timestamp(string path)
        {
            string name = Path.GetFileName(path); DateTime stamp;
            if (name.Length < 30 || !(name.Contains("_own_") || name.Contains("_wechat_"))) return null;
            return DateTime.TryParseExact(name.Substring(0, 19), "yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out stamp) ? stamp : (DateTime?)null;
        }
        internal int Cleanup(DateTime today)
        {
            DateTime cutoff = today.Date.AddDays(1 - KeepDays); int removed = 0;
            foreach (string file in Files())
            {
                DateTime? stamp = Timestamp(file);
                if (stamp.HasValue && stamp.Value < cutoff && !IsFavorite(file))
                {
                    try { File.Delete(file); removed++; }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
            return removed;
        }
        internal static Bitmap Load(string file)
        { using (Image image = Image.FromFile(file)) return new Bitmap(image); }
    }

    internal sealed class HistoryForm : Form
    {
        private readonly HistoryStore store;
        private readonly ListView list;
        private readonly ImageList thumbs;
        // ImageList retains source images until its native handle is created. Keep
        // thumbnails alive across first show / handle recreation, not just Add().
        private readonly List<Bitmap> thumbnailSources=new List<Bitmap>();
        private readonly PictureBox preview;
        private readonly Label details;
        private readonly Label empty;
        private readonly Action retention;
        private readonly Button favorite;
        private readonly CheckBox onlyFavorites;
        private readonly Action<Bitmap, bool> aiAction;
        private bool loading;
        private int unreadable;
        internal HistoryForm(HistoryStore archive, Action changeRetention, Action<Bitmap, bool> openAi = null)
        {
            store = archive; retention = changeRetention;
            aiAction = openAi;
            Text = "轻截图 · 截图历史"; StartPosition = FormStartPosition.CenterScreen; Size = new Size(940, 640); MinimumSize = new Size(740, 480);
            BackColor = Color.FromArgb(240, 244, 248); Font = new Font("Microsoft YaHei UI", 10);
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 51, Padding = new Padding(10, 8, 5, 5), BackColor = Color.White };
            AddButton(actions,"复制图片",delegate { CopySelected(); });
            AddButton(actions,"另存为…",delegate { SaveSelected(); });
            favorite=AddButton(actions,"收藏 / 保留",ToggleFavorite);favorite.Name="ToggleFavorite";
            onlyFavorites=new CheckBox{Text="只看收藏",AutoSize=true,Margin=new Padding(3,7,8,0)};onlyFavorites.CheckedChanged+=delegate{Reload(null);};actions.Controls.Add(onlyFavorites);
            AddButton(actions,"保留天数…",delegate { retention(); UpdateDetails(); });
            AddButton(actions,"刷新",delegate { Reload(null); });
            if (aiAction != null)
            {
                // Wrap actions on narrower windows instead of clipping AI buttons.
                actions.Height = 92; actions.WrapContents = true;
                AddButton(actions, "提取文字", delegate { OpenAi(false); }).Name = "ExtractHistoryText";
                AddButton(actions, "翻译", delegate { OpenAi(true); }).Name = "TranslateHistoryText";
            }
            details = new Label { Dock = DockStyle.Bottom, Height = 36, Padding = new Padding(12, 7, 0, 0), ForeColor = Color.DimGray };
            SplitContainer split = new SplitContainer { Size = new Size(900,500), Dock = DockStyle.Fill, SplitterDistance = 265, FixedPanel = FixedPanel.Panel1 };
            thumbs = new ImageList { ImageSize = new Size(176, 106), ColorDepth = ColorDepth.Depth32Bit };
            list = new ListView { Dock = DockStyle.Fill, View = View.LargeIcon, LargeImageList = thumbs, MultiSelect = false, HideSelection = false, BackColor = Color.White, BorderStyle = BorderStyle.None };
            preview = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(226, 232, 239), Padding = new Padding(14) };
            empty = new Label { Dock = DockStyle.Fill, Text = "还没有截图\n\n按 Alt+A 框选并完成，图片会自动出现在这里。", TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(91,107,123), Font = new Font("Microsoft YaHei UI",12), BackColor = preview.BackColor };
            preview.Controls.Add(empty);
            list.SelectedIndexChanged += delegate { if(!loading)SelectCurrent(); };
            list.DoubleClick += delegate { CopySelected(); };
            split.Panel1.Controls.Add(list); split.Panel2.Controls.Add(preview); Controls.Add(split); Controls.Add(details); Controls.Add(actions);
            KeyPreview = true; KeyDown += delegate(object sender, KeyEventArgs e) { if(e.Control && e.KeyCode == Keys.C) {CopySelected();e.SuppressKeyPress=true;} else if(e.KeyCode==Keys.Escape) Close(); };
            Reload(null);
        }
        private static Button AddButton(Control panel,string text,Action action)
        { Button b=new Button {Text=text,AutoSize=true,Height=32,FlatStyle=FlatStyle.Flat,BackColor=Color.White,Margin=new Padding(3,0,8,0)};b.Click+=delegate{action();};panel.Controls.Add(b);return b; }
        internal int DisplayedCount{get{return list.Items.Count;}}
        internal void PrepareToShow(){IntPtr imageHandle=thumbs.Handle;IntPtr listHandle=list.Handle;}
        internal void Reload(string selectFile)
        {
            if (IsDisposed || Disposing || loading) return;
            string selected = selectFile ?? SelectedFile();
            loading=true;unreadable=0;list.BeginUpdate();
            try
            {
                list.Items.Clear();thumbs.Images.Clear();ReleaseThumbnailSources();
                // Bound thumbnail memory; all retained images remain on disk.
                foreach (string file in store.Files().Where(f=>!onlyFavorites.Checked || store.IsFavorite(f)).Take(300))
                {
                    try
                    {
                        using(Bitmap image=HistoryStore.Load(file))
                        {
                            Bitmap thumb=new Bitmap(176,106);bool retained=false;
                            try
                            {
                                using(Graphics g=Graphics.FromImage(thumb))
                                {
                                    g.Clear(Color.FromArgb(233,238,244));double scale=Math.Min(176.0/image.Width,106.0/image.Height);
                                    int w=Math.Max(1,(int)(image.Width*scale)),h=Math.Max(1,(int)(image.Height*scale));
                                    g.DrawImage(image,(176-w)/2,(106-h)/2,w,h);
                                }
                                thumbnailSources.Add(thumb);retained=true;thumbs.Images.Add(thumb);
                            }
                            finally{if(!retained)thumb.Dispose();}
                        }
                        DateTime stamp=HistoryStore.Timestamp(file).Value;
                        string source=Path.GetFileName(file).Contains("_wechat_")?"微信":"轻截图";
                        ListViewItem item=new ListViewItem((store.IsFavorite(file)?"★ ":"")+stamp.ToString("MM-dd HH:mm:ss")+" · "+source,thumbs.Images.Count-1){Tag=file};list.Items.Add(item);
                        if(file==selected)item.Selected=true;
                    }
                    catch(Exception e)
                    {if(!IsImageReadFailure(e))throw;unreadable++;Program.Log("history skipped unreadable image: "+Path.GetFileName(file)+"; "+e.GetType().Name);}
                }
                if(list.SelectedItems.Count==0 && list.Items.Count>0)list.Items[0].Selected=true;
            }
            finally{list.EndUpdate();loading=false;}
            SelectCurrent();
        }
        private static bool IsImageReadFailure(Exception e)
        {return e is IOException || e is ArgumentException || e is UnauthorizedAccessException || e is OutOfMemoryException || e is System.Runtime.InteropServices.ExternalException;}
        private void ReleaseThumbnailSources(){foreach(Bitmap image in thumbnailSources)image.Dispose();thumbnailSources.Clear();}
        private string SelectedFile() { return list.SelectedItems.Count==0?null:list.SelectedItems[0].Tag as string; }
        private void UpdateDetails()
        { details.Text="已显示 "+list.Items.Count+" 张 · 普通截图保留 "+store.KeepDays+" 天 · 收藏长期保留"+(unreadable>0?" · "+unreadable+" 张暂时无法读取":""); }
        private void SelectCurrent()
        {
            if(loading || IsDisposed || Disposing)return;
            Image old=preview.Image;preview.Image=null;if(old!=null) old.Dispose();
            string file=SelectedFile();
            favorite.Enabled=file!=null;favorite.Text=file!=null && store.IsFavorite(file)?"取消收藏":"收藏 / 保留";
            if(file!=null)try{preview.Image=HistoryStore.Load(file);}catch(Exception e){if(!IsImageReadFailure(e))throw;Program.Log("history preview unavailable: "+e.GetType().Name);}
            empty.Text=file==null?(onlyFavorites.Checked?"还没有收藏\n\n取消“只看收藏”，选择截图后点击“收藏 / 保留”。":"还没有截图\n\n按 Alt+A 框选并完成，图片会自动出现在这里。") :"这张图片暂时无法读取\n\n可以选择列表里的其他截图。";
            empty.Visible=preview.Image==null;
            UpdateDetails();
        }
        private void CopySelected()
        {
            string file=SelectedFile();if(file==null)return;
            try {using(Bitmap b=HistoryStore.Load(file)) Clipboard.SetDataObject(new DataObject(DataFormats.Bitmap,b),true,6,80);details.Text="已复制，可 Ctrl+V 粘贴 · "+Path.GetFileName(file);}
            catch(Exception e){MessageBox.Show(this,e.Message,"复制未完成");}
        }
        private void OpenAi(bool translate)
        {
            string file = SelectedFile(); if (file == null || aiAction == null) return;
            Bitmap image = null;
            try { image = HistoryStore.Load(file); aiAction(image, translate); image = null; }
            catch (Exception) { MessageBox.Show(this, "截图暂时无法读取，请刷新列表后重试。", "轻截图"); }
            finally { if (image != null) image.Dispose(); }
        }
        private void ToggleFavorite()
        {
            string file=SelectedFile();if(file==null)return;
            try{store.SetFavorite(file,!store.IsFavorite(file));Reload(file);}
            catch(Exception e){MessageBox.Show(this,e.Message,"收藏设置未完成");}
        }
        private void SaveSelected()
        {
            string file=SelectedFile();if(file==null)return;
            using(SaveFileDialog dialog=new SaveFileDialog{Filter="PNG 图片|*.png",FileName=Path.GetFileName(file),OverwritePrompt=true})
            {
                if(dialog.ShowDialog(this)==DialogResult.OK)try{using(Bitmap b=HistoryStore.Load(file))b.Save(dialog.FileName,ImageFormat.Png);}catch(Exception e){MessageBox.Show(this,e.Message,"保存未完成");}
            }
        }
        protected override void Dispose(bool disposing)
        {if(disposing){loading=true;if(preview.Image!=null){Image old=preview.Image;preview.Image=null;old.Dispose();}list.LargeImageList=null;thumbs.Dispose();ReleaseThumbnailSources();}base.Dispose(disposing);}
    }

    internal sealed class PreviewCard : Form
    {
        private readonly PictureBox picture;
        private readonly Label caption;
        private string file;
        private readonly Action<string> open;
        private bool dismissed;
        private readonly System.Diagnostics.Stopwatch countdown=new System.Diagnostics.Stopwatch();
        private readonly System.Windows.Forms.Timer closeTimer;
        internal int RemainingSeconds {get{return Math.Max(0,15-(int)countdown.Elapsed.TotalSeconds);}}
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{CreateParams p=base.CreateParams;p.ExStyle|=0x08000000;return p;}}
        internal PreviewCard(Action<string> openHistory)
        {
            open=openHistory;FormBorderStyle=FormBorderStyle.FixedToolWindow;Text="轻截图 · 最近一张";ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;ClientSize=new Size(270,228);BackColor=Color.FromArgb(34,40,48);Font=new Font("Microsoft YaHei UI",9);
            picture=new PictureBox{Location=new Point(8,8),Size=new Size(254,145),SizeMode=PictureBoxSizeMode.Zoom,Cursor=Cursors.Hand,BackColor=Color.FromArgb(24,30,37)};
            caption=new Label{Location=new Point(8,157),Size=new Size(254,22),ForeColor=Color.FromArgb(196,207,218),TextAlign=ContentAlignment.MiddleCenter};
            Button copy=new Button{Text="复制",Name="CopyCapture",Location=new Point(8,184),Size=new Size(116,34),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(51,61,73),ForeColor=Color.White,TabStop=false};copy.FlatAppearance.BorderSize=0;
            Button history=new Button{Text="截图列表",Name="OpenCaptureHistory",Location=new Point(134,184),Size=new Size(128,34),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(49,214,157),ForeColor=Color.FromArgb(13,39,29),TabStop=false};history.FlatAppearance.BorderSize=0;
            copy.Click+=delegate{CopyCurrent();};history.Click+=delegate{open(file);};picture.Click+=delegate{open(file);};Controls.AddRange(new Control[]{picture,caption,copy,history});
            closeTimer=new System.Windows.Forms.Timer{Interval=200};closeTimer.Tick+=delegate{RefreshCountdown();};
        }
        internal void LoadCapture(string path)
        {
            Bitmap image=HistoryStore.Load(path);Image old=picture.Image;picture.Image=image;if(old!=null)old.Dispose();file=path;dismissed=false;
            caption.Text="已保存 · 随时从截图列表找回";
            countdown.Reset();RefreshCountdown();if(Visible){countdown.Start();closeTimer.Start();}
        }
        internal void Display(string path)
        {
            LoadCapture(path);
            Rectangle area=Screen.FromPoint(Cursor.Position).WorkingArea;Location=new Point(area.Right-Width-16,area.Bottom-Height-16);
            if(!Visible)Show();Native.ShowWindow(Handle,4);
        }
        internal void HideForCapture(){Hide();}
        internal void RestoreAfterCapture()
        {
            if(dismissed || file==null || !File.Exists(file) || IsDisposed)return;
            if(!Visible)Show();Native.ShowWindow(Handle,4);
        }
        internal void RefreshAvailability()
        {
            if(file!=null && !File.Exists(file))
            {Hide();Image old=picture.Image;picture.Image=null;if(old!=null)old.Dispose();file=null;}
        }
        private void CopyCurrent()
        {
            if(file==null)return;
            try{using(Bitmap image=HistoryStore.Load(file))Clipboard.SetDataObject(new DataObject(DataFormats.Bitmap,image),true,6,80);caption.Text="已复制 · 截图列表仍可找回";}
            catch(Exception e){caption.Text="复制未完成，请从列表重试";Program.Log("preview copy failed: "+e.Message);}
        }
        private void RefreshCountdown()
        {
            Text="轻截图 · "+RemainingSeconds+" 秒后关闭";
            if(RemainingSeconds==0){dismissed=true;Hide();}
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if(closeTimer==null)return;
            if(Visible && !dismissed){countdown.Start();closeTimer.Start();}
            else {countdown.Stop();closeTimer.Stop();}
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;dismissed=true;Hide();}base.OnFormClosing(e);}
        protected override void Dispose(bool disposing){if(disposing){countdown.Stop();if(closeTimer!=null)closeTimer.Dispose();if(picture.Image!=null)picture.Image.Dispose();}base.Dispose(disposing);}
    }
}
