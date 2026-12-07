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
        // 颜色统一来自 shared/ui/Theme.cs。
        internal static readonly Color Background = LightUi.Theme.Window, Dark = LightUi.Theme.Dark.Background, Accent = LightUi.Theme.Dark.Accent;
        internal static string Duration(TimeSpan time) { return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"mm\:ss"); }
        internal static Button Button(Control parent, string name, string text, LightUi.ButtonKind kind)
        {
            LightUi.UiButton button = LightUi.Kit.Button(name, text, kind);
            parent.Controls.Add(button); return button;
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
            Color color = State == RecordingState.Complete ? Ui.Accent : State == RecordingState.Saving || State == RecordingState.Starting ? LightUi.Theme.Dark.Working : LightUi.Theme.Dark.Recording;
            using (Pen track = new Pen(LightUi.Theme.Dark.Hover, 3)) g.DrawEllipse(track, 30, 15, 56, 56);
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
            using (Font time = new Font("Segoe UI", 15, FontStyle.Bold))
            using (Font label = new Font(LightUi.Theme.UiFamily, 9))
            using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(Ui.Duration(elapsed), time, Brushes.White, new RectangleF(0, 76, Width, 25), center);
                using (Brush ink = new SolidBrush(color)) g.DrawString(State == RecordingState.Saving ? "正在保存…" : State == RecordingState.Starting ? "准备录音…" : State == RecordingState.Complete ? "录音完成" : State == RecordingState.Error ? "录音未完成" : "Alt+V 停止", label, ink, new RectangleF(0, 102, Width, 23), center);
                using (Brush source = new SolidBrush(LightUi.Theme.Dark.TextMuted)) g.DrawString("仅系统声音", label, source, new RectangleF(0, 126, Width, 19), center);
            }
        }
    }
    // 录音保存提示卡的行为。界面布局在 SavedCard.Layout.cs。
    internal sealed partial class SavedCard : Form
    {
        private readonly Timer hideTimer;
        private string path;
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams value = base.CreateParams; value.ExStyle |= 0x08000080; return value; } }
        internal SavedCard(Action<string> listen, Action<string> openList)
        {
            BuildLayout();
            play.Click += delegate { hideTimer.Stop(); Hide(); if (path != null) listen(path); };
            listButton.Click += delegate { Hide(); openList(path); };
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
    // 录音列表的行为。界面布局在 LibraryForm.Layout.cs。
    internal sealed partial class LibraryForm : Form
    {
        private readonly ClipStore store;
        private readonly Action<string> listen;
        private bool realClose;
        internal LibraryForm(ClipStore clips, Action toggle, Action<string> play, Action stopPlayback)
        {
            store = clips; listen = play;
            BuildLayout();
            record.Click += delegate { toggle(); };
            playClip.Click += delegate { Clip clip = Selected(); if (clip != null) play(clip.Path); };
            stopClip.Click += delegate { stopPlayback(); };
            rename.Click += delegate { RenameSelected(); };
            saveAs.Click += delegate { SaveSelected(); };
            openFolder.Click += delegate { System.Diagnostics.Process.Start(store.Root); };
            list.DoubleClick += delegate { Clip clip = Selected(); if (clip != null) listen(clip.Path); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (!realClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
            Reload(null);
        }
        internal void SetStatus(RecordingState state, string message)
        { record.Enabled = state != RecordingState.Saving; record.Text = state == RecordingState.Recording || state == RecordingState.Starting ? "■ 停止并保存 · Alt+V" : state == RecordingState.Saving ? "正在保存…" : "● 开始录音 · Alt+V"; ShowRecording(state == RecordingState.Recording || state == RecordingState.Starting); status.Text = message; }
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
            using (Form dialog = RenameDialog())
            {
                TextBox title = new TextBox { Text = clip.Title, MaxLength = 80 }; RenameDialogControls(dialog, title);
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
