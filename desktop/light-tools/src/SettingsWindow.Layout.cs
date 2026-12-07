using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using LightUi;

namespace LightTools
{
    // 设置窗口的界面：左侧导航、右侧内容卡片、底部保存栏。只放布局，不放功能。
    internal sealed partial class SettingsWindow
    {
        private UiNav nav;
        private Panel content;
        private readonly Dictionary<string, Control> pages = new Dictionary<string, Control>();
        private CheckBox startup;
        private LightCapture.AiSettingsForm api;
        private Label status;
        private Button save;

        private void BuildLayout(IEnumerable<ILightTool> modules)
        {
            Text = "轻工具 · 设置"; Kit.Window(this, new Size(880, 650)); MinimumSize = Theme.S(780, 580);

            Panel side = new Panel { Dock = DockStyle.Left, Width = Theme.S(Theme.SidebarWidth), BackColor = Theme.Sidebar, Padding = Theme.S(0, 20, 0, 12) };
            Label heading = new Label { Text = "设置", Font = Theme.Heading, ForeColor = Theme.Text, Dock = DockStyle.Top, Height = Theme.S(44), Padding = Theme.S(22, 0, 0, 10), TextAlign = ContentAlignment.TopLeft };
            nav = new UiNav { Dock = DockStyle.Fill };
            side.Controls.Add(nav); side.Controls.Add(heading);

            Panel footer = new Panel { Dock = DockStyle.Bottom, Height = Theme.S(Theme.FooterHeight), BackColor = Theme.Surface, Padding = Theme.S(28, 14, 24, 14) };
            footer.Paint += delegate(object sender, PaintEventArgs e) { using (Pen line = new Pen(Theme.Border)) e.Graphics.DrawLine(line, 0, 0, footer.Width, 0); };
            save = Kit.Button("SaveAllSettings", "保存设置", ButtonKind.Primary); save.AutoSize = false; save.Dock = DockStyle.Right; save.Width = Theme.S(124);
            status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.TextMuted, Text = "修改后点击“保存设置”生效。" };
            footer.Controls.Add(status); footer.Controls.Add(save);

            content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Window, Padding = Theme.S(32, 24, 32, 20) };
            // 后加入的先停靠：侧栏占满左侧整列，底栏只在内容区下方。
            Controls.Add(content); Controls.Add(footer); Controls.Add(Kit.Divider(DockStyle.Left)); Controls.Add(side);

            FlowLayoutPanel general = Shell.Column();
            general.Controls.Add(Shell.Section("启动"));
            startup = Shell.Check("登录 Windows 后自动启动轻工具", false); general.Controls.Add(startup);
            general.Controls.Add(Shell.Note("登录时只预载轻截图，其他工具在第一次使用时才加载。"));
            general.Controls.Add(Shell.Section("快捷键"));
            general.Controls.Add(Shell.Key("Alt+A", "截图"));
            general.Controls.Add(Shell.Key("Alt+V", "开始 / 停止录音"));
            general.Controls.Add(Shell.Section("入口"));
            general.Controls.Add(Shell.Note("所有工具都在托盘图标里。双击托盘图标打开主窗口，右键查看全部功能。"));
            AddPage("general", "常规", "启动方式与全局快捷键", general);

            foreach (ILightTool tool in modules) AddPage(tool.Id, tool.Name, tool.Description, tool.CreateSettings());

            api = new LightCapture.AiSettingsForm(LightCapture.AiSettingsStore.CurrentUser(), null, true) { TopLevel = false, FormBorderStyle = FormBorderStyle.None, Dock = DockStyle.Fill, MinimumSize = Size.Empty };
            AddPage("api", "共享 API", "截图的文字提取与翻译共用一份 OpenAI 配置", api); api.Show();

            nav.SelectedChanged += ShowPage;
        }

        private void AddPage(string key, string title, string description, Control body)
        {
            Panel page = new Panel { Dock = DockStyle.Fill, Visible = false, BackColor = Theme.Window };
            Panel header = new Panel { Dock = DockStyle.Top, Height = Theme.S(70), BackColor = Theme.Window };
            Label name = new Label { Text = title, Font = Theme.Title, ForeColor = Theme.Text, AutoSize = true, Location = new Point(0, 0) };
            Label about = new Label { Text = description, ForeColor = Theme.TextMuted, AutoSize = true, Location = new Point(Theme.S(2), Theme.S(38)) };
            header.Controls.Add(name); header.Controls.Add(about);
            UiCard card = new UiCard { Dock = DockStyle.Fill, Padding = Theme.S(24, 14, 20, 14) };
            body.Dock = DockStyle.Fill; card.Controls.Add(body);
            page.Controls.Add(card); page.Controls.Add(header);
            content.Controls.Add(page); pages[key] = page; nav.Add(key, title);
        }
        private void ShowPage(string key)
        {
            foreach (KeyValuePair<string, Control> page in pages) page.Value.Visible = page.Key == key;
            if (pages.ContainsKey(key)) pages[key].BringToFront();
        }
    }
}
