using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LightTools
{
    internal sealed class ConversionWindow : Form, IWindowSession
    {
        private string source;
        private readonly Label file, status, warning;
        private readonly ComboBox format;
        private readonly Button choose, convert, cancel;
        private CancellationTokenSource pending;
        public event Action SessionClosed;
        internal ConversionWindow()
        {
            Name = "ConversionWindow"; Text = "轻转换 · 本地图片"; ClientSize = new Size(650, 390); MinimumSize = new Size(620, 420); Shell.Style(this); AllowDrop = true;
            FlowLayoutPanel p = Shell.Column(); Controls.Add(p); p.Controls.Add(Shell.Note("拖入一张图片，选择目标格式，另存为新文件。\n全程在本机处理，不上传。"));
            choose = Shell.Button("选择图片…", Choose); choose.Name = "ChooseImage"; p.Controls.Add(choose);
            file = Shell.Note("支持 PNG / JPEG / BMP；最大 32 MiB、800 万像素。"); file.Name = "ConversionSource"; p.Controls.Add(file);
            format = new ComboBox { Name = "TargetFormat", DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 }; format.Items.AddRange(new object[] { "PNG（保留透明度）", "JPEG（白色背景）", "BMP（白色背景）" }); format.SelectedIndex = 0; p.Controls.Add(format);
            warning = Shell.Note(""); format.SelectedIndexChanged += delegate { warning.Text = format.SelectedIndex == 0 ? "PNG 保留透明度；JPEG 原图的细节不会因转为 PNG 而恢复。" : "此格式不保留透明度，透明区域将填充为白色。"; }; p.Controls.Add(warning);
            FlowLayoutPanel buttons = new FlowLayoutPanel { AutoSize = true };
            convert = Shell.Button("转换并另存…", async delegate { await ConvertAsync(); }); convert.Name = "ConvertAndSave"; convert.Enabled = false;
            cancel = Shell.Button("取消转换", delegate { if (pending != null) pending.Cancel(); }); cancel.Enabled = false;
            buttons.Controls.Add(convert); buttons.Controls.Add(cancel); p.Controls.Add(buttons); status = Shell.Note("单文件转换，不覆盖原图或已有文件。"); status.Name = "ConversionStatus"; p.Controls.Add(status);
            DragEnter += delegate(object sender, DragEventArgs e) { e.Effect = pending == null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            DragDrop += delegate(object sender, DragEventArgs e) { string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[]; if (pending == null && paths != null) { if (paths.Length == 1) SelectFile(paths[0]); else status.Text = "一次请选择一张图片。"; } };
            FormClosed += delegate { if (SessionClosed != null) SessionClosed(); };
        }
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
