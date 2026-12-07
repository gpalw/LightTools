using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using LightUi;

namespace LightTools
{
    // 主窗口：每个工具一张卡片。只负责展示，点击后调用工具自己的 Actions。
    internal sealed class HomeWindow : Form
    {
        internal HomeWindow(IEnumerable<ILightTool> modules, Action openSettings)
        {
            ILightTool[] tools = modules.ToArray();
            Name = "HomeWindow"; Text = "轻工具"; Kit.Window(this, new Size(660, 160 + 172 * ((tools.Length + 1) / 2))); MinimumSize = Theme.S(600, 460);

            Panel header = new Panel { Dock = DockStyle.Top, Height = Theme.S(104), Padding = Theme.S(28, 24, 28, 0) };
            Label title = Kit.Title("轻工具"); title.Location = new Point(Theme.S(26), Theme.S(22));
            Label tagline = Kit.Muted("体积小，用完即走。默认离线，按需打开。"); tagline.Location = new Point(Theme.S(28), Theme.S(60));
            UiButton settings = Kit.Button("OpenSettings", "设置", ButtonKind.Secondary); settings.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            settings.Location = new Point(header.Width - Theme.S(28) - settings.PreferredSize.Width, Theme.S(28)); settings.Click += delegate { openSettings(); };
            header.Controls.Add(title); header.Controls.Add(tagline); header.Controls.Add(settings);
            header.Resize += delegate { settings.Left = header.ClientSize.Width - Theme.S(28) - settings.Width; };

            TableLayoutPanel grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = Theme.S(22, 0, 22, 8), BackColor = Theme.Window };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            int rows = (tools.Length + 1) / 2; grid.RowCount = rows;
            for (int r = 0; r < rows; r++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / rows));
            for (int i = 0; i < tools.Length; i++) grid.Controls.Add(Card(tools[i]), i % 2, i / 2);

            Label footer = new Label { Dock = DockStyle.Bottom, Height = Theme.S(40), Padding = Theme.S(28, 0, 28, 8), ForeColor = Theme.TextFaint, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft,
                Text = "托盘图标右键可打开全部功能 · v" + Application.ProductVersion };
            Controls.Add(grid); Controls.Add(footer); Controls.Add(header);
        }

        private static Control Card(ILightTool tool)
        {
            UiCard card = new UiCard { Dock = DockStyle.Fill, Margin = Theme.S(6, 6, 6, 6), Padding = Theme.S(20, 18, 20, 16) };
            TableLayoutPanel body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, BackColor = Color.Transparent };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize)); body.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Label name = Kit.Heading(tool.Name); name.Margin = Theme.S(0, 0, 0, 6);
            UiChip key = new UiChip(tool.Shortcut) { Anchor = AnchorStyles.Top | AnchorStyles.Right, Margin = Theme.S(0, 2, 0, 0) };
            Label about = new Label { Text = tool.Description, Dock = DockStyle.Fill, ForeColor = Theme.TextMuted, Margin = Theme.S(0, 2, 0, 8) };
            ToolAction main = tool.Actions[0];
            UiButton open = Kit.Button("Open_" + tool.Id, ShortLabel(main.Label), ButtonKind.Primary); open.Margin = Padding.Empty; open.MinimumSize = new Size(Theme.S(112), 0);
            open.Click += delegate { main.Run(); };
            body.Controls.Add(name, 0, 0); body.Controls.Add(key, 1, 0); body.Controls.Add(about, 0, 1); body.SetColumnSpan(about, 2); body.Controls.Add(open, 0, 2);
            card.Controls.Add(body); return card;
        }
        // “开始截图 · Alt+A” → “开始截图”：快捷键已经在卡片右上角显示。
        private static string ShortLabel(string label)
        {
            int dot = label.IndexOf(" · ", StringComparison.Ordinal);
            return (dot > 0 ? label.Substring(0, dot) : label).TrimEnd('…');
        }
    }
}
