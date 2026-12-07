using System.Drawing;
using System.Windows.Forms;
using LightUi;

namespace LightCapture
{
    // 截图历史的界面：顶部操作栏、左侧缩略图列表、右侧大图预览、底部状态。只放布局。
    internal sealed partial class HistoryForm
    {
        private ListView list;
        private ImageList thumbs;
        private PictureBox preview;
        private Label details;
        private Label empty;
        private Button favorite, copy, saveAs, keepDays, refresh, extractText, translateText;
        private CheckBox onlyFavorites;

        private void BuildLayout()
        {
            Text = "轻截图 · 截图历史"; Kit.Window(this, new Size(980, 640)); MinimumSize = Theme.S(760, 480);

            FlowLayoutPanel actions = Kit.Toolbar(); actions.Padding = Theme.S(16, 12, 12, 8);
            copy = Kit.Button("CopyHistoryImage", "复制图片", ButtonKind.Primary);
            saveAs = Kit.Button("SaveHistoryImage", "另存为…", ButtonKind.Secondary);
            favorite = Kit.Button("ToggleFavorite", "收藏 / 保留", ButtonKind.Secondary);
            actions.Controls.AddRange(new Control[] { copy, saveAs, favorite });
            if (aiAction != null)
            {
                actions.Controls.Add(Gap());
                extractText = Kit.Button("ExtractHistoryText", "提取文字", ButtonKind.Secondary);
                translateText = Kit.Button("TranslateHistoryText", "翻译", ButtonKind.Secondary);
                actions.Controls.Add(extractText); actions.Controls.Add(translateText);
            }
            actions.Controls.Add(Gap());
            onlyFavorites = new CheckBox { Text = "只看收藏", AutoSize = true, Margin = Theme.S(4, 8, 12, 0) }; Kit.Input(onlyFavorites);
            keepDays = Kit.Button("HistoryRetention", "保留天数…", ButtonKind.Subtle);
            refresh = Kit.Button("RefreshHistory", "刷新", ButtonKind.Subtle);
            actions.Controls.AddRange(new Control[] { onlyFavorites, keepDays, refresh });

            details = new UiStatus { Dock = DockStyle.Bottom, Height = Theme.S(36) };

            SplitContainer split = new SplitContainer { Size = new Size(900, 500), Dock = DockStyle.Fill, SplitterDistance = Theme.S(250), FixedPanel = FixedPanel.Panel1, SplitterWidth = Theme.S(10), BackColor = Theme.Window };
            thumbs = new ImageList { ImageSize = new Size(176, 106), ColorDepth = ColorDepth.Depth32Bit };
            list = new ListView { Dock = DockStyle.Fill, View = View.LargeIcon, LargeImageList = thumbs, MultiSelect = false, HideSelection = false }; Kit.List(list);
            preview = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Canvas, Padding = Theme.S(14, 14, 14, 14) };
            empty = new Label { Dock = DockStyle.Fill, Text = "还没有截图\n\n按 Alt+A 框选并完成，图片会自动出现在这里。", TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.TextMuted, Font = Theme.Body, BackColor = preview.BackColor };
            preview.Controls.Add(empty);
            UiCard listCard = new UiCard { Dock = DockStyle.Fill, Padding = Theme.S(6, 8, 4, 8) }; listCard.Controls.Add(list);
            UiCard previewCard = new UiCard { Dock = DockStyle.Fill, Padding = Theme.S(1, 1, 1, 1), BackColor = Theme.Canvas }; previewCard.Controls.Add(preview);
            split.Panel1.Controls.Add(listCard); split.Panel2.Controls.Add(previewCard);
            Panel work = new Panel { Dock = DockStyle.Fill, Padding = Theme.S(14, 12, 14, 12) }; work.Controls.Add(split);

            Controls.Add(work); Controls.Add(Kit.Divider(DockStyle.Top)); Controls.Add(actions); Controls.Add(details);
        }
        private static Control Gap() { return new Panel { Width = Theme.S(10), Height = 1, Margin = Padding.Empty }; }
    }
}
