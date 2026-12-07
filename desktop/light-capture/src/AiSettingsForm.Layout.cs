using System.Drawing;
using System.Windows.Forms;
using LightUi;

namespace LightCapture
{
    // AI 设置的界面。独立窗口和“设置 → 共享 API”里嵌入的是同一套布局。只放布局。
    internal sealed partial class AiSettingsForm
    {
        private CheckBox enabled;
        private TextBox key;
        private ComboBox language, model;
        private Label status;
        private Button test, save, cancelTest, refreshModels;

        private void BuildLayout(AiSettings value, string loadError)
        {
            Text = embedded ? "共享 API" : "轻截图 · AI 设置"; Name = "AiSettingsWindow";
            Kit.Window(this, new Size(640, 560)); MinimumSize = embedded ? Size.Empty : Size;
            BackColor = embedded ? Theme.Surface : Theme.Window;

            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = embedded ? Theme.S(0, 4, 4, 0) : Theme.S(28, 24, 28, 18), ColumnCount = 2, AutoScroll = true, BackColor = BackColor };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.S(96))); layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            int row = 0;
            if (!embedded)
            {
                Label title = Kit.Heading("AI 设置"); layout.Controls.Add(title, 0, row); layout.SetColumnSpan(title, 2); row++;
                Label intro = Kit.Muted("用自己的 OpenAI 额度提取文字、翻译截图。"); intro.Margin = Theme.S(0, 0, 0, 14); layout.Controls.Add(intro, 0, row); layout.SetColumnSpan(intro, 2); row++;
            }
            enabled = new CheckBox { Name = "AiEnabled", Text = "启用 AI 功能", Checked = value.Enabled, AutoSize = true, Margin = Theme.S(0, 4, 0, 10) }; Kit.Input(enabled);
            layout.Controls.Add(enabled, 1, row++);

            TextBox address = new TextBox { Text = AiSettings.BaseUrl, ReadOnly = true, TabStop = false };
            UiField addressBox = Field(address); address.BackColor = addressBox.BackColor = Theme.Window; address.ForeColor = Theme.TextMuted;
            AddRow(layout, ref row, "服务地址", addressBox);
            key = new TextBox { Name = "ApiKey", Text = value.ApiKey, UseSystemPasswordChar = true, MaxLength = 512 };
            AddRow(layout, ref row, "API Key", Field(key));

            TableLayoutPanel modelRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Theme.S(0, 0, 0, 10), BackColor = Color.Transparent };
            modelRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); modelRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            model = new ComboBox { Name = "AiModel", MaxLength = 128, Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown, DropDownWidth = Theme.S(470), MaxDropDownItems = 12, IntegralHeight = false, Margin = Theme.S(0, 4, 0, 0) }; Kit.Input(model);
            model.Items.Add(value.Model); model.SelectedIndex = 0;
            refreshModels = Kit.Button("RefreshAiModels", "刷新模型", ButtonKind.Secondary); refreshModels.Margin = Theme.S(8, 0, 0, 0);
            modelRow.Controls.Add(model, 0, 0); modelRow.Controls.Add(refreshModels, 1, 0);
            AddRow(layout, ref row, "模型", modelRow);

            UiCallout note = UiCallout.Info("填入密钥后点“刷新模型”，再从下拉列表选择，也可直接输入名称。列表只说明账号可见，能否识字请点“测试识图”确认（会消耗少量额度）。\n密钥在本机加密保存；只在你主动操作时上传图片或文字，测试使用内置图片。");
            note.Dock = DockStyle.Top; note.AutoSize = true; note.Margin = Theme.S(0, 2, 0, 12);
            layout.Controls.Add(note, 1, row++);

            language = new ComboBox { Name = "DefaultLanguage", DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(220), Margin = Theme.S(0, 4, 0, 12) }; Kit.Input(language);
            language.Items.AddRange(AiSettings.Languages); language.SelectedItem = value.TargetLanguage;
            AddRow(layout, ref row, "默认译为", language);

            FlowLayoutPanel actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Theme.S(0, 4, 0, 8), BackColor = Color.Transparent };
            save = Kit.Button("SaveAiSettings", "保存", ButtonKind.Primary); save.MinimumSize = new Size(Theme.S(88), 0); if (embedded) save.Visible = false;
            test = Kit.Button("TestAiConnection", "测试识图", ButtonKind.Secondary);
            cancelTest = Kit.Button("CancelAiConnection", "取消请求", ButtonKind.Subtle); cancelTest.Enabled = false;
            actions.Controls.AddRange(new Control[] { save, test, cancelTest }); layout.Controls.Add(actions, 1, row++);

            status = new Label { Name = "AiSettingsStatus", Text = loadError ?? "填入密钥 → 刷新模型 → 选择模型 → 保存。\n“测试识图”可验证当前模型的图片识别能力。", AutoSize = true, MaximumSize = new Size(Theme.S(460), 0), ForeColor = Theme.TextMuted, Margin = Theme.S(0, 2, 0, 0) };
            layout.Controls.Add(status, 1, row++);
            layout.RowCount = row; for (int i = 0; i < row; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            layout.Resize += delegate { status.MaximumSize = new Size(System.Math.Max(Theme.S(200), layout.ClientSize.Width - Theme.S(130)), 0); };
        }
        private static UiField Field(TextBox box) { UiField field = new UiField(box) { Dock = DockStyle.Top, Margin = Theme.S(0, 0, 0, 10) }; return field; }
        private static void AddRow(TableLayoutPanel layout, ref int row, string text, Control input)
        {
            Label label = new Label { Text = text, AutoSize = true, ForeColor = Theme.TextMuted, Margin = Theme.S(0, 9, 8, 0) };
            if (input.Dock == DockStyle.None) input.Anchor = AnchorStyles.Left | AnchorStyles.Top;
            layout.Controls.Add(label, 0, row); layout.Controls.Add(input, 1, row); row++;
        }
    }
}
