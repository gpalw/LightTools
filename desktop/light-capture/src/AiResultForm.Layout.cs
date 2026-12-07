using System.Drawing;
using System.Windows.Forms;
using LightUi;

namespace LightCapture
{
    // 文字提取与翻译窗口的界面：顶部操作栏、两个视图（图片翻译 / 文字对照）、底部状态。只放布局。
    internal sealed partial class AiResultForm
    {
        private PictureBox picture;
        private TextBox original, translation;
        private ComboBox language;
        private Label status;
        private Button extract, translate, settings, stop;
        private Label usageStatus;
        private Button translateImage, copyImage, saveImage, copyOriginal, copyTranslation;
        private UiTabs views;
        private Panel imageTab, textTab;
        private PictureBox translatedPreview;
        private Panel imageViewport;
        private CheckBox showOriginal, actualSize;

        private void BuildLayout(bool initialTranslation)
        {
            Text = "轻截图 · 文字提取与翻译"; Name = "AiResultWindow"; Kit.Window(this, new Size(1080, 720)); MinimumSize = Theme.S(860, 580);

            // 顶部操作栏
            FlowLayoutPanel actions = Kit.Toolbar(); actions.WrapContents = true; actions.Padding = Theme.S(16, 12, 12, 8);
            translateImage = Kit.Button("TranslateImage", "原位翻译", ButtonKind.Primary);
            extract = Kit.Button("ExtractText", "提取文字", ButtonKind.Secondary);
            translate = Kit.Button("TranslateText", "翻译文字", ButtonKind.Secondary);
            Label target = Kit.Muted("译为"); target.Margin = Theme.S(10, 8, 6, 0);
            language = new ComboBox { Name = "TranslationLanguage", DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(130), Margin = Theme.S(0, 4, 14, 0) }; Kit.Input(language);
            language.Items.AddRange(AiSettings.Languages); language.SelectedIndex = 0;
            settings = Kit.Button("OpenAiSettings", "AI 设置…", ButtonKind.Subtle);
            stop = Kit.Button("CancelAiRequest", "取消请求", ButtonKind.Subtle); stop.Enabled = false;
            actions.Controls.AddRange(new Control[] { translateImage, extract, translate, target, language, settings, stop });

            views = new UiTabs { Dock = DockStyle.Fill, Name = "TranslationViews" };

            // 图片翻译
            imageTab = new Panel { BackColor = Theme.Window, Padding = Theme.S(14, 0, 14, 12) };
            FlowLayoutPanel imageActions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = Theme.S(0, 0, 0, 8) };
            showOriginal = new CheckBox { Name = "ShowOriginalImage", Text = "显示原图", AutoSize = true, Margin = Theme.S(2, 8, 14, 0), Enabled = false }; Kit.Input(showOriginal);
            actualSize = new CheckBox { Name = "ActualImageSize", Text = "实际大小", AutoSize = true, Margin = Theme.S(0, 8, 18, 0) }; Kit.Input(actualSize);
            copyImage = Kit.Button("CopyTranslatedImage", "复制译图", ButtonKind.Secondary); copyImage.Enabled = false;
            saveImage = Kit.Button("SaveTranslatedImage", "另存译图…", ButtonKind.Secondary); saveImage.Enabled = false;
            Label imageHint = Kit.Caption("近似排版，请核对小字和复杂背景。"); imageHint.Margin = Theme.S(6, 9, 0, 0);
            imageActions.Controls.AddRange(new Control[] { showOriginal, actualSize, copyImage, saveImage, imageHint });
            UiCard imageCard = new UiCard { Dock = DockStyle.Fill, Padding = Theme.S(1, 1, 1, 1), BackColor = Theme.Canvas };
            imageViewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Canvas };
            translatedPreview = new PictureBox { Name = "TranslatedImagePreview", Image = screenshot, Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Canvas };
            imageViewport.Controls.Add(translatedPreview); imageCard.Controls.Add(imageViewport);
            imageTab.Controls.Add(imageCard); imageTab.Controls.Add(imageActions);

            // 文字对照
            textTab = new Panel { BackColor = Theme.Window, Padding = Theme.S(14, 0, 14, 12) };
            TableLayoutPanel body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = Theme.Window };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32)); body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 50)); body.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            picture = new PictureBox { Image = screenshot, Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Canvas };
            Control shot = Pane("本次截图", null, picture); shot.Margin = Theme.S(0, 0, 10, 0); body.Controls.Add(shot, 0, 0); body.SetRowSpan(shot, 2);
            original = Editor("OriginalText"); translation = Editor("TranslatedText");
            copyOriginal = Kit.Button("CopyOriginal", "复制原文", ButtonKind.Subtle); copyTranslation = Kit.Button("CopyTranslation", "复制译文", ButtonKind.Subtle);
            Control source = Pane("原文", copyOriginal, new UiField(original)); source.Margin = Theme.S(0, 0, 0, 10);
            Control result = Pane("译文", copyTranslation, new UiField(translation)); result.Margin = Padding.Empty;
            body.Controls.Add(source, 1, 0); body.Controls.Add(result, 1, 1); textTab.Controls.Add(body);

            views.AddPage("图片翻译", imageTab); views.AddPage("文字对照", textTab);
            views.SelectedTab = initialTranslation ? (Control)imageTab : textTab;

            // 底部状态
            Panel footer = new Panel { Dock = DockStyle.Bottom, Height = Theme.S(84), BackColor = Theme.Surface };
            status = new UiStatus { Name = "AiResultStatus", Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft, Padding = Theme.S(16, 10, 16, 0), Text = "正在准备…", Font = Theme.Body };
            usageStatus = new Label { Name = "AiUsageStatus", Dock = DockStyle.Bottom, Height = Theme.S(28), Padding = Theme.S(16, 0, 16, 6), Text = "本窗口尚无成功 API 调用。", ForeColor = Theme.TextFaint, Font = Theme.Small, BackColor = Theme.Surface, TextAlign = ContentAlignment.MiddleLeft };
            footer.Controls.Add(status); footer.Controls.Add(usageStatus);

            Controls.Add(views); Controls.Add(Kit.Divider(DockStyle.Top)); Controls.Add(actions); Controls.Add(footer);
        }
        private static TextBox Editor(string name)
        { return new TextBox { Name = name, Multiline = true, ScrollBars = ScrollBars.Both, AcceptsReturn = true, WordWrap = true, Font = Theme.Body }; }
        // 一个带标题的白色面板，右上角可放一个按钮。
        private static Control Pane(string title, Button action, Control content)
        {
            UiCard card = new UiCard { Dock = DockStyle.Fill, Padding = Theme.S(14, 8, 10, 12) };
            Panel head = new Panel { Dock = DockStyle.Top, Height = Theme.S(38), BackColor = Color.Transparent };
            Label name = Kit.Text(title, Theme.Strong, Theme.Text); name.Location = new Point(0, Theme.S(9)); head.Controls.Add(name);
            if (action != null) { action.Dock = DockStyle.Right; action.AutoSize = true; head.Controls.Add(action); }
            Panel space = new Panel { Dock = DockStyle.Fill, Padding = Theme.S(0, 0, 4, 0), BackColor = Color.Transparent }; content.Dock = DockStyle.Fill; space.Controls.Add(content);
            card.Controls.Add(space); card.Controls.Add(head); return card;
        }
    }
}
