using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace LightAudio
{
    internal enum RecordingState { Idle, Starting, Recording, Saving, Complete, Error }
    internal static class Ui
    {
        internal static readonly Color Background = Color.FromArgb(241, 245, 249), Dark = Color.FromArgb(29, 39, 52), Accent = Color.FromArgb(49, 214, 157);
        internal static string Duration(TimeSpan time) { return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"mm\:ss"); }
        internal static Button Button(Control parent, string name, string text, Action action)
        {
            Button button = new Button { Name = name, Text = text, AutoSize = true, Height = 34, Padding = new Padding(6, 2, 6, 2), Margin = new Padding(0, 0, 8, 0), FlatStyle = FlatStyle.Flat, BackColor = Color.White };
            button.FlatAppearance.BorderColor = Color.FromArgb(199, 210, 222); button.Click += delegate { action(); }; parent.Controls.Add(button); return button;
        }
    }
    internal sealed class RecordingBadge : Form
    {
        internal RecordingState State { get; private set; }
        private TimeSpan elapsed;
        private float peak, phase;
        private Point dragPoint, originalLocation;
        private bool dragging, moved, positioned;
        internal event Action ToggleRequested;
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams value = base.CreateParams; value.ExStyle |= 0x08000080; return value; } }
        internal RecordingBadge()
        {
            Name = "RecordingBadge"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None; ClientSize = new Size(116, 150); BackColor = Ui.Dark; Cursor = Cursors.Hand; AccessibleName = "轻录音 · 仅系统声音";
            using (GraphicsPath shape = new GraphicsPath())
            {
                shape.AddArc(0, 0, 24, 24, 180, 90); shape.AddArc(Width - 25, 0, 24, 24, 270, 90); shape.AddArc(Width - 25, Height - 25, 24, 24, 0, 90); shape.AddArc(0, Height - 25, 24, 24, 90, 90); shape.CloseFigure(); Region = new Region(shape);
            }
            MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { dragging = true; moved = false; dragPoint = Cursor.Position; originalLocation = Location; Capture = true; } };
            MouseMove += delegate { if (!dragging) return; Point delta = new Point(Cursor.Position.X - dragPoint.X, Cursor.Position.Y - dragPoint.Y); if (Math.Abs(delta.X) + Math.Abs(delta.Y) > 4) moved = true; if (moved) Location = new Point(originalLocation.X + delta.X, originalLocation.Y + delta.Y); };
            MouseUp += delegate { if (!dragging) return; dragging = false; Capture = false; if (!moved && ToggleRequested != null) ToggleRequested(); };
        }
        internal void Display(RecordingState state)
        {
            State = state;
            Text = state == RecordingState.Saving ? "轻录音 · 正在保存" : state == RecordingState.Complete ? "轻录音 · 录音完成" : state == RecordingState.Error ? "轻录音 · 录音未完成" : "轻录音 · 正在录音";
            if (!positioned) { Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea; Location = new Point(area.Right - Width - 24, area.Bottom - Height - 190); positioned = true; }
            if (!Visible) Show(); Native.ShowWindow(Handle, 4); Invalidate();
        }
        internal void Animate(TimeSpan duration, float level) { elapsed = duration; peak = level; phase += 0.13f; if (Visible) Invalidate(); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                // Alt+F4 must not dispose the badge that later recordings reuse.
                e.Cancel = true;
                if (State == RecordingState.Starting || State == RecordingState.Recording) { if (ToggleRequested != null) ToggleRequested(); }
                else if (State != RecordingState.Saving) Hide();
            }
            base.OnFormClosing(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Color color = State == RecordingState.Complete ? Ui.Accent : State == RecordingState.Saving || State == RecordingState.Starting ? Color.FromArgb(103, 181, 255) : Color.FromArgb(255, 89, 103);
            using (Pen track = new Pen(Color.FromArgb(63, 76, 94), 3)) g.DrawEllipse(track, 30, 15, 56, 56);
            using (Pen ring = new Pen(color, 3))
            {
                if (State == RecordingState.Saving || State == RecordingState.Starting) g.DrawArc(ring, 30, 15, 56, 56, phase * 90, 95);
                else if (State == RecordingState.Recording) { ring.Color = Color.FromArgb(140 + (int)(90 * (0.5 + 0.5 * Math.Sin(phase))), color); g.DrawEllipse(ring, 30, 15, 56, 56); }
            }
            using (Pen pen = new Pen(color, 3))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (State == RecordingState.Complete) g.DrawLines(pen, new[] { new Point(43, 44), new Point(54, 55), new Point(74, 32) });
                else if (State == RecordingState.Error) { g.DrawLine(pen, 58, 29, 58, 46); g.DrawEllipse(pen, 57, 54, 2, 2); }
                else
                {
                    for (int i = 0; i < 5; i++) { float height = 5 + 22 * Math.Min(1, peak * 6 + 0.12f) * (float)(0.5 + 0.5 * Math.Sin(phase * 2 + i)); g.DrawLine(pen, 42 + i * 8, 43 - height / 2, 42 + i * 8, 43 + height / 2); }
                }
            }
            using (Font time = new Font("Segoe UI", 14, FontStyle.Bold))
            using (Font label = new Font("Microsoft YaHei UI", 9))
            using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(Ui.Duration(elapsed), time, Brushes.White, new RectangleF(0, 76, Width, 25), center);
                using (Brush ink = new SolidBrush(color)) g.DrawString(State == RecordingState.Saving ? "正在保存…" : State == RecordingState.Starting ? "准备录音…" : State == RecordingState.Complete ? "录音完成" : State == RecordingState.Error ? "录音未完成" : "Alt+V 停止", label, ink, new RectangleF(0, 102, Width, 23), center);
                using (Brush source = new SolidBrush(Color.FromArgb(159, 176, 195))) g.DrawString("仅系统声音", label, source, new RectangleF(0, 126, Width, 19), center);
            }
        }
    }
    internal sealed class SavedCard : Form
    {
        private readonly Label heading, detail;
        private readonly Button play;
        private readonly Timer hideTimer;
        private string path;
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams value = base.CreateParams; value.ExStyle |= 0x08000080; return value; } }
        internal SavedCard(Action<string> listen, Action<string> openList)
        {
            Text = "轻录音 · 已截取声音"; Name = "AudioSavedCard"; FormBorderStyle = FormBorderStyle.FixedToolWindow; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true;
            ClientSize = new Size(330, 143); BackColor = Color.White; Font = new Font("Microsoft YaHei UI", 10);
            heading = new Label { Name = "SavedHeading", Location = new Point(16, 12), Size = new Size(295, 28), Font = new Font(Font, FontStyle.Bold), ForeColor = Color.FromArgb(28, 112, 85) };
            detail = new Label { Location = new Point(16, 45), Size = new Size(295, 40), ForeColor = Color.DimGray };
            FlowLayoutPanel buttons = new FlowLayoutPanel { Location = new Point(16, 96), Size = new Size(298, 36) };
            play = Ui.Button(buttons, "ListenSavedAudio", "▶ 试听", delegate { hideTimer.Stop(); Hide(); if (path != null) listen(path); });
            Ui.Button(buttons, "OpenAudioList", "录音列表", delegate { Hide(); openList(path); });
            Controls.AddRange(new Control[] { heading, detail, buttons });
            hideTimer = new Timer { Interval = 12000 }; hideTimer.Tick += delegate { hideTimer.Stop(); Hide(); };
        }
        internal void Display(RecordingResult result)
        {
            path = result.Path; heading.Text = String.IsNullOrEmpty(result.Error) ? "✓ 已截取声音" : "录音中断 · 已保留片段";
            detail.Text = Ui.Duration(result.Duration) + " · WAV 声音片段\n" + (result.Peak < 0.001f ? "本次未检测到声音，请检查播放内容。" : result.ReachedLimit ? "已达到单次 1 小时上限。" : "可试听，也可稍后从录音列表找回。"); play.Enabled = path != null;
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea; Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
            if (!Visible) Show(); Native.ShowWindow(Handle, 4); hideTimer.Stop(); hideTimer.Start();
        }
        protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; hideTimer.Stop(); Hide(); } base.OnFormClosing(e); }
        protected override void Dispose(bool disposing) { if (disposing) hideTimer.Dispose(); base.Dispose(disposing); }
    }
    internal sealed class LibraryForm : Form
    {
        private readonly ClipStore store;
        private readonly ListView list;
        private readonly Label status;
        private readonly Button record;
        private readonly Action<string> listen;
        private bool realClose;
        internal LibraryForm(ClipStore clips, Action toggle, Action<string> play, Action stopPlayback)
        {
            store = clips; listen = play; Name = "AudioLibrary"; Text = "轻录音 · 声音片段"; StartPosition = FormStartPosition.CenterScreen; Size = new Size(790, 520); MinimumSize = new Size(680, 400);
            Font = new Font("Microsoft YaHei UI", 10); BackColor = Ui.Background;
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 58, Padding = new Padding(14, 10, 5, 0) };
            record = Ui.Button(actions, "ToggleRecording", "● 开始录音 · Alt+V", toggle);
            Ui.Button(actions, "PlayClip", "▶ 试听", delegate { Clip clip = Selected(); if (clip != null) play(clip.Path); });
            Ui.Button(actions, "StopPlayback", "停止试听", stopPlayback);
            Ui.Button(actions, "RenameClip", "重命名", RenameSelected);
            Ui.Button(actions, "SaveClipAs", "另存为…", SaveSelected);
            Ui.Button(actions, "OpenAudioFolder", "打开文件夹", delegate { System.Diagnostics.Process.Start(store.Root); });
            list = new ListView { Name = "AudioClips", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, BorderStyle = BorderStyle.None };
            list.Columns.Add("声音片段", 240); list.Columns.Add("时长", 85); list.Columns.Add("大小", 90); list.Columns.Add("时间", 200);
            list.DoubleClick += delegate { Clip clip = Selected(); if (clip != null) listen(clip.Path); };
            status = new Label { Name = "RecorderStatus", Dock = DockStyle.Bottom, Height = 58, Padding = new Padding(14, 9, 0, 0), ForeColor = Color.DimGray, Text = "Alt+V 开始，再按一次停止并保存。\n来源：仅系统播放声音；本工具不采集麦克风。" };
            Controls.Add(list); Controls.Add(status); Controls.Add(actions);
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (!realClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
            Reload(null);
        }
        internal void SetStatus(RecordingState state, string message)
        { record.Enabled = state != RecordingState.Saving; record.Text = state == RecordingState.Recording || state == RecordingState.Starting ? "■ 停止并保存 · Alt+V" : state == RecordingState.Saving ? "正在保存…" : "● 开始录音 · Alt+V"; status.Text = message; }
        internal void Reload(string selected)
        {
            list.BeginUpdate(); try
            {
                list.Items.Clear();
                foreach (Clip clip in store.List())
                { ListViewItem item = new ListViewItem(new[] { clip.Title, Ui.Duration(clip.Duration), (clip.Bytes / 1048576.0).ToString("0.00") + " MB", clip.Time.ToString("MM-dd HH:mm:ss") }) { Tag = clip }; list.Items.Add(item); if (clip.Path == selected) item.Selected = true; }
                if (list.SelectedItems.Count == 0 && list.Items.Count > 0) list.Items[0].Selected = true;
            }
            finally { list.EndUpdate(); }
        }
        private Clip Selected() { return list.SelectedItems.Count == 0 ? null : list.SelectedItems[0].Tag as Clip; }
        private void RenameSelected()
        {
            Clip clip = Selected(); if (clip == null) return;
            using (Form dialog = new Form { Text = "重命名声音片段", ClientSize = new Size(390, 120), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, Font = Font })
            {
                TextBox title = new TextBox { Text = clip.Title, MaxLength = 80, Location = new Point(18, 18), Width = 350 };
                Button save = new Button { Text = "保存", Location = new Point(270, 68), Size = new Size(95, 32), DialogResult = DialogResult.OK }; dialog.Controls.AddRange(new Control[] { title, save }); dialog.AcceptButton = save;
                if (dialog.ShowDialog(this) == DialogResult.OK) try { store.Rename(clip.Path, title.Text); Reload(clip.Path); } catch (Exception e) { MessageBox.Show(this, e.Message, "名称未保存"); }
            }
        }
        private void SaveSelected()
        {
            Clip clip = Selected(); if (clip == null) return;
            using (SaveFileDialog dialog = new SaveFileDialog { Filter = "WAV 声音片段|*.wav", FileName = "声音片段_" + clip.Time.ToString("yyyyMMdd_HHmmss") + ".wav", AddExtension = true, OverwritePrompt = true })
                if (dialog.ShowDialog(this) == DialogResult.OK) try { if (!String.Equals(System.IO.Path.GetFullPath(dialog.FileName), System.IO.Path.GetFullPath(clip.Path), StringComparison.OrdinalIgnoreCase)) File.Copy(clip.Path, dialog.FileName, true); status.Text = "声音片段已另存。"; } catch (Exception e) { MessageBox.Show(this, e.Message, "另存未完成"); }
        }
        internal void CloseForExit() { realClose = true; Close(); }
    }
}
