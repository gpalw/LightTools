using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LightTools
{
    // 轻转换的行为。界面布局在 ConversionWindow.Layout.cs。
    internal sealed partial class ConversionWindow : Form, IWindowSession
    {
        private string source;
        private CancellationTokenSource pending;
        public event Action SessionClosed;
        internal ConversionWindow()
        {
            BuildLayout();
            choose.Click += delegate { Choose(); };
            convert.Click += async delegate { await ConvertAsync(); };
            cancel.Click += delegate { if (pending != null) pending.Cancel(); };
            format.SelectedIndexChanged += delegate { UpdateWarning(); }; UpdateWarning();
            DragEnter += delegate(object sender, DragEventArgs e) { e.Effect = pending == null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            DragDrop += delegate(object sender, DragEventArgs e) { string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[]; if (pending == null && paths != null) { if (paths.Length == 1) SelectFile(paths[0]); else status.Text = "一次请选择一张图片。"; } };
            FormClosed += delegate { if (SessionClosed != null) SessionClosed(); };
        }
        private void UpdateWarning() { warning.Text = format.SelectedIndex == 0 ? "PNG 保留透明度；JPEG 原图的细节不会因转为 PNG 而恢复。" : "此格式不保留透明度，透明区域将填充为白色。"; }
        private void Choose() { using (OpenFileDialog dialog = new OpenFileDialog { Filter = "支持的图片|*.png;*.jpg;*.jpeg;*.bmp|所有文件|*.*", Multiselect = false }) if (dialog.ShowDialog(this) == DialogResult.OK) SelectFile(dialog.FileName); }
        internal void SelectFile(string path)
        {
            if (pending != null) return;
            try { PictureInfo info = ImageConversion.Inspect(path); source = Path.GetFullPath(path); file.Text = Path.GetFileName(path) + " · " + info.Width + " × " + info.Height; status.Text = "已选择图片，转换后另存新文件。"; convert.Enabled = true; }
            catch (Exception e) { source = null; convert.Enabled = false; file.Text = "未选择有效图片"; status.Text = e is InvalidOperationException ? e.Message : "无法读取文件，请确认文件有效且可访问。"; }
        }
        private async Task ConvertAsync()
        {
            if (pending != null || source == null) return;
            PictureFormat target = (PictureFormat)format.SelectedIndex; string input = source, destination;
            using (SaveFileDialog dialog = new SaveFileDialog { Title = "另存转换图片", Filter = target == PictureFormat.Png ? "PNG 图片|*.png" : target == PictureFormat.Jpeg ? "JPEG 图片|*.jpg" : "BMP 图片|*.bmp", FileName = Path.GetFileNameWithoutExtension(input) + "_转换" + ImageConversion.Extension(target), InitialDirectory = Path.GetDirectoryName(input), AddExtension = true, OverwritePrompt = true })
            { if (dialog.ShowDialog(this) != DialogResult.OK) return; destination = dialog.FileName; }
            CancellationTokenSource token = new CancellationTokenSource(); pending = token; choose.Enabled = format.Enabled = convert.Enabled = false; cancel.Enabled = true; status.Text = "正在转换…";
            try { await Task.Run(delegate { ConversionWorker.Convert(Application.ExecutablePath, input, destination, target, token.Token); }); if (!IsDisposed) status.Text = "已另存：" + Path.GetFileName(destination); }
            catch (OperationCanceledException) { if (!IsDisposed) status.Text = "已取消转换。"; }
            catch (Exception e) { if (!IsDisposed) status.Text = e is InvalidOperationException ? e.Message : "未能保存，请确认目标文件夹可写且文件名未被使用。"; }
            finally { pending = null; token.Dispose(); if (!IsDisposed) { choose.Enabled = format.Enabled = true; convert.Enabled = source != null; cancel.Enabled = false; } }
        }
        public void Open() { Host.Reveal(this); }
        public void Cancel() { if (pending != null) pending.Cancel(); }
        protected override void Dispose(bool disposing) { if (disposing && pending != null) pending.Cancel(); base.Dispose(disposing); }
    }
}
