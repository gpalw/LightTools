using System.Drawing;
using System.Windows.Forms;
using LightUi;

namespace LightTools
{
    // 轻转换的界面：顶部说明、拖放区、格式选择、操作按钮、底部状态。只放布局。
    internal sealed partial class ConversionWindow
    {
        private Label file, status, warning;
        private ComboBox format;
        private Button choose, convert, cancel;
        private UiDropZone zone;

        private void BuildLayout()
        {
            Name = "ConversionWindow"; Text = "轻转换 · 本地图片"; Kit.Window(this, new Size(620, 470)); MinimumSize = Theme.S(560, 460); AllowDrop = true;

            Panel body = new Panel { Dock = DockStyle.Fill, Padding = Theme.S(28, 24, 28, 18) };
            Label title = Kit.Heading("转换图片"); title.Dock = DockStyle.Top;
            Label intro = Kit.Muted("拖入一张图片，选择目标格式，另存为新文件。全程在本机处理，不上传。"); intro.Dock = DockStyle.Top; intro.AutoSize = false; intro.Height = Theme.S(30);

            zone = new UiDropZone { Dock = DockStyle.Fill };
            TableLayoutPanel center = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, BackColor = Color.Transparent };
            center.RowStyles.Add(new RowStyle(SizeType.Percent, 50)); for (int i = 0; i < 3; i++) center.RowStyles.Add(new RowStyle(SizeType.AutoSize)); center.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            Label drop = new Label { Text = "把图片拖到这里", Font = Theme.Heading, ForeColor = Theme.Text, AutoSize = true, Anchor = AnchorStyles.None, BackColor = Color.Transparent, Margin = Theme.S(0, 0, 0, 4) };
            file = new Label { Name = "ConversionSource", Text = "支持 PNG / JPEG / BMP；最大 32 MiB、800 万像素。", ForeColor = Theme.TextMuted, AutoSize = true, Anchor = AnchorStyles.None, BackColor = Color.Transparent, Margin = Theme.S(0, 0, 0, 12) };
            choose = Kit.Button("ChooseImage", "选择图片…", ButtonKind.Secondary); choose.Anchor = AnchorStyles.None; choose.Margin = Padding.Empty;
            center.Controls.Add(drop, 0, 1); center.Controls.Add(file, 0, 2); center.Controls.Add(choose, 0, 3); zone.Controls.Add(center);

            Panel options = new Panel { Dock = DockStyle.Bottom, Height = Theme.S(118), Padding = Theme.S(0, 16, 0, 0) };
            FlowLayoutPanel formatRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
            Label formatLabel = Kit.Muted("目标格式"); formatLabel.Margin = Theme.S(0, 7, 12, 0);
            format = new ComboBox { Name = "TargetFormat", DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(220) }; Kit.Input(format);
            format.Items.AddRange(new object[] { "PNG（保留透明度）", "JPEG（白色背景）", "BMP（白色背景）" }); format.SelectedIndex = 0;
            formatRow.Controls.Add(formatLabel); formatRow.Controls.Add(format);
            warning = new Label { Dock = DockStyle.Top, AutoSize = false, Height = Theme.S(26), ForeColor = Theme.TextFaint, Font = Theme.Small, Padding = Theme.S(76, 6, 0, 0) };
            FlowLayoutPanel buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = false };
            convert = Kit.Button("ConvertAndSave", "转换并另存…", ButtonKind.Primary); convert.Enabled = false;
            cancel = Kit.Button("CancelConversion", "取消转换", ButtonKind.Subtle); cancel.Enabled = false;
            buttons.Controls.Add(convert); buttons.Controls.Add(cancel);
            options.Controls.Add(buttons); options.Controls.Add(warning); options.Controls.Add(formatRow);

            body.Controls.Add(zone); body.Controls.Add(options); body.Controls.Add(intro); body.Controls.Add(title);
            status = new UiStatus { Name = "ConversionStatus", Dock = DockStyle.Bottom, Height = Theme.S(36), Text = "单文件转换，不覆盖原图或已有文件。" };
            Controls.Add(body); Controls.Add(status);

            // 整个窗口都能接收拖放：子控件把拖放事件转给窗口，由功能代码统一处理。
            AcceptDrops(this);
            DragEnter += delegate(object sender, DragEventArgs e) { zone.Active = e.Data.GetDataPresent(DataFormats.FileDrop); };
            DragLeave += delegate { zone.Active = false; };
            DragDrop += delegate { zone.Active = false; };
        }
        private void AcceptDrops(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (!(child is ComboBox) && !(child is Button))
                {
                    child.AllowDrop = true;
                    child.DragEnter += delegate(object sender, DragEventArgs e) { OnDragEnter(e); };
                    child.DragOver += delegate(object sender, DragEventArgs e) { OnDragOver(e); };
                    child.DragLeave += delegate(object sender, System.EventArgs e) { OnDragLeave(e); };
                    child.DragDrop += delegate(object sender, DragEventArgs e) { OnDragDrop(e); };
                }
                AcceptDrops(child);
            }
        }
    }
}
