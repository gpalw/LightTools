using System.Drawing;
using System.Windows.Forms;
using LightUi;
using WinLabel = System.Windows.Forms.Label;

namespace LightTools
{
    // 轻文本的界面：JSON 页（工具栏、结构树、编辑器、状态栏）和 Base64 页。只放布局。
    internal sealed partial class TextWindow
    {
        private RichTextBox editor;
        private TreeView tree;
        private WinLabel position, status;
        private TextBox baseInput, baseOutput;
        private Button open, format, compact, validate, copyPointer, encode, decode, copyResult;

        private void BuildLayout()
        {
            Name = "TextWindow"; Text = "轻文本 · JSON / Base64"; Kit.Window(this, new Size(1080, 720)); MinimumSize = Theme.S(800, 540);
            UiTabs tabs = new UiTabs { Dock = DockStyle.Fill, HeaderColor = Theme.Surface };
            Controls.Add(tabs);

            // ── JSON ──
            Panel json = new Panel { BackColor = Theme.Window };
            FlowLayoutPanel actions = Kit.Toolbar(); actions.WrapContents = false; actions.AutoScroll = true; actions.Padding = Theme.S(14, 10, 8, 10);
            open = Kit.Button("OpenJsonFile", "打开文件…", ButtonKind.Secondary);
            format = Kit.Button("FormatJson", "格式化", ButtonKind.Primary);
            compact = Kit.Button("CompactJson", "压缩", ButtonKind.Secondary);
            validate = Kit.Button("ValidateJson", "校验 / 定位错误", ButtonKind.Secondary);
            copyPointer = Kit.Button("CopyJsonPointer", "复制 JSON 路径", ButtonKind.Subtle);
            Control gap = new Panel { Width = Theme.S(10), Height = 1, Margin = Padding.Empty };
            actions.Controls.AddRange(new Control[] { open, gap, format, compact, validate, copyPointer });

            SplitContainer split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(1000, 600), SplitterDistance = Theme.S(290), FixedPanel = FixedPanel.Panel1, SplitterWidth = Theme.S(8), BackColor = Theme.Window };
            Panel treeBox = new UiCard { Dock = DockStyle.Fill, Padding = Theme.S(6, 8, 4, 8), Margin = Padding.Empty };
            tree = new TreeView { Name = "JsonTree", Dock = DockStyle.Fill, HideSelection = false }; Kit.Tree(tree); treeBox.Controls.Add(tree);
            Panel editorBox = new UiCard { Dock = DockStyle.Fill, Padding = Theme.S(14, 10, 6, 6), Margin = Padding.Empty };
            editor = new JsonEditorBox { Name = "JsonEditor", Dock = DockStyle.Fill, Font = Theme.Mono, WordWrap = true, DetectUrls = false, AcceptsTab = true, MaxLength = JsonSpans.MaxCharacters, BackColor = Theme.Surface, ForeColor = Theme.Syntax.Punctuation, HideSelection = false, BorderStyle = BorderStyle.None, LanguageOption = RichTextBoxLanguageOptions.UIFonts };
            position = new WinLabel { Name = "JsonPosition", Dock = DockStyle.Bottom, Height = Theme.S(26), Font = Theme.Small, ForeColor = Theme.TextFaint, BackColor = Theme.Surface, TextAlign = ContentAlignment.MiddleRight, Padding = Theme.S(0, 0, 8, 0), Text = "第 1 行，第 1 列" };
            editorBox.Controls.Add(editor); editorBox.Controls.Add(position);
            split.Panel1.Controls.Add(treeBox); split.Panel2.Controls.Add(editorBox);
            Panel work = new Panel { Dock = DockStyle.Fill, Padding = Theme.S(14, 12, 14, 12), BackColor = Theme.Window }; work.Controls.Add(split);

            status = new UiStatus { Name = "JsonStatus", Dock = DockStyle.Bottom, Height = Theme.S(38), Text = "粘贴或打开 JSON。默认离线，不自动读取剪贴板，也不保存输入。" };
            json.Controls.Add(work); json.Controls.Add(Kit.Divider(DockStyle.Top)); json.Controls.Add(actions); json.Controls.Add(status);
            tabs.AddPage("JSON", json);

            // ── Base64 ──
            TableLayoutPanel base64 = new TableLayoutPanel { ColumnCount = 1, RowCount = 6, Padding = Theme.S(22, 16, 22, 18), BackColor = Theme.Window };
            base64.RowStyles.Add(new RowStyle(SizeType.AutoSize)); base64.RowStyles.Add(new RowStyle(SizeType.AutoSize)); base64.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            base64.RowStyles.Add(new RowStyle(SizeType.AutoSize)); base64.RowStyles.Add(new RowStyle(SizeType.AutoSize)); base64.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            UiCallout note = UiCallout.Info("UTF-8 文本与标准 Base64 互转。编码不是加密；不会执行解码结果。"); note.AutoSize = true; note.Dock = DockStyle.Top;
            baseInput = new TextBox { Name = "Base64Input", Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = Theme.Mono, MaxLength = 4 * JsonSpans.MaxCharacters };
            baseOutput = new TextBox { Name = "Base64Output", Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, ReadOnly = true, Font = Theme.Mono };
            UiField inputBox = new UiField(baseInput) { Dock = DockStyle.Fill }, outputBox = new UiField(baseOutput) { Dock = DockStyle.Fill };
            FlowLayoutPanel buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Theme.S(0, 10, 0, 6) };
            encode = Kit.Button("EncodeBase64", "编码为 Base64 ↓", ButtonKind.Primary);
            decode = Kit.Button("DecodeBase64", "解码为 UTF-8 ↓", ButtonKind.Secondary);
            copyResult = Kit.Button("CopyBase64Result", "复制结果", ButtonKind.Subtle);
            buttons.Controls.AddRange(new Control[] { encode, decode, copyResult });
            base64.Controls.Add(note, 0, 0); base64.Controls.Add(Caption("输入"), 0, 1); base64.Controls.Add(inputBox, 0, 2);
            base64.Controls.Add(buttons, 0, 3); base64.Controls.Add(Caption("结果"), 0, 4); base64.Controls.Add(outputBox, 0, 5);
            tabs.AddPage("Base64 · UTF-8", base64);
        }
        private static WinLabel Caption(string text) { WinLabel l = Kit.Text(text, Theme.Strong, Theme.TextMuted); l.Margin = Theme.S(0, 4, 0, 6); return l; }
    }
}
