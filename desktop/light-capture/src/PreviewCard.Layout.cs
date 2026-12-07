using System.Drawing;
using System.Windows.Forms;
using LightUi;

namespace LightCapture
{
    // 预览卡片的界面：深色小窗，缩略图 + 提示 + 两个按钮。标题栏显示倒计时。只放布局。
    internal sealed partial class PreviewCard
    {
        private PictureBox picture;
        private Label caption;
        private Button copy, history;

        private void BuildLayout()
        {
            FormBorderStyle = FormBorderStyle.FixedToolWindow; Text = "轻截图 · 最近一张"; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; ClientSize = Theme.S(280, 236); BackColor = Theme.Dark.Background; Font = Theme.Small;
            int pad = Theme.S(10), width = ClientSize.Width - pad * 2;
            picture = new PictureBox { Location = new Point(pad, pad), Size = new Size(width, Theme.S(148)), SizeMode = PictureBoxSizeMode.Zoom, Cursor = Cursors.Hand, BackColor = Theme.Dark.Canvas };
            caption = new Label { Location = new Point(pad, pad + Theme.S(152)), Size = new Size(width, Theme.S(24)), ForeColor = Theme.Dark.TextMuted, TextAlign = ContentAlignment.MiddleCenter };
            int half = (width - Theme.S(8)) / 2, top = ClientSize.Height - pad - Theme.S(34);
            copy = new UiButton(ButtonKind.Dark) { Text = "复制", Name = "CopyCapture", Location = new Point(pad, top), Size = new Size(half, Theme.S(34)), TabStop = false };
            history = new UiButton(ButtonKind.DarkPrimary) { Text = "截图列表", Name = "OpenCaptureHistory", Location = new Point(pad + half + Theme.S(8), top), Size = new Size(width - half - Theme.S(8), Theme.S(34)), TabStop = false };
            Controls.AddRange(new Control[] { picture, caption, copy, history });
        }
    }
}
