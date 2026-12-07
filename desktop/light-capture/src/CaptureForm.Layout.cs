using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LightUi;

namespace LightCapture
{
    // 截图编辑浮层的工具栏：按钮排布、提示文字和选中态外观。只放布局与外观，
    // 按钮点下去做什么由 CaptureForm.cs 里的方法决定。
    internal sealed partial class CaptureForm
    {
        private Panel bar;
        private FlowLayoutPanel toolRow, actionRow;
        private readonly Button[] pinnedButtons = new Button[2];
        private readonly Button[] colorButtons = new Button[3];
        private Button selectButton, moreButton, widthButton;
        private FlowLayoutPanel colorSlots;
        private Label toolStatus;
        private TextSizePicker textSizePicker;
        private readonly ToolTip tips = new ToolTip();
        private readonly Color accent = Theme.Dark.Accent;

        private void BuildToolbar()
        {
            int pad = Theme.S(8), rowWidth = Theme.S(488), rowHeight = Theme.S(34), gap = Theme.S(6);
            bar = new Panel { Size = new Size(rowWidth + pad * 2, pad * 2 + rowHeight * 2 + gap), BackColor = Theme.Dark.Background, Visible = false, Padding = new Padding(pad) };
            bar.Resize += delegate { using (GraphicsPath shape = Theme.Round(new Rectangle(0, 0, bar.Width, bar.Height), Theme.S(10))) bar.Region = new Region(shape); };
            bar.Paint += delegate(object sender, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath shape = Theme.Round(new Rectangle(0, 0, bar.Width - 1, bar.Height - 1), Theme.S(10))) using (Pen pen = new Pen(Theme.Dark.Border)) e.Graphics.DrawPath(pen, shape);
            };
            toolRow = new FlowLayoutPanel { Location = new Point(pad, pad), Size = new Size(rowWidth, rowHeight), WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty };
            actionRow = new FlowLayoutPanel { Location = new Point(pad, pad + rowHeight + gap), Size = new Size(rowWidth, rowHeight), WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty };
            bar.Controls.Add(toolRow); bar.Controls.Add(actionRow); Controls.Add(bar);

            selectButton = AddButton(toolRow, "选区/编辑", 82, delegate { CommitText(); SetTool(Tool.Select); }, "点击标注选中，拖动移动；双击文字修改；Delete 删除；空白处移动选区");
            for (int i = 0; i < 2; i++)
            {
                int slot = i;
                pinnedButtons[i] = AddButton(toolRow, ToolbarPreferences.ToolName(preferences.Pinned[i]), 64, delegate { CommitText(); SetTool(preferences.Pinned[slot]); }, "短按使用；长按更换常用工具，自动记住", delegate { ShowPinnedMenu(slot); });
            }
            moreButton = AddButton(toolRow, "更多 ▾", 70, delegate { ShowAllTools(); }, "查看全部标注工具");
            AddButton(toolRow, "撤销", 56, delegate { Undo(); }, "Ctrl+Z");
            toolStatus = new Label { AutoSize = false, Size = new Size(Theme.S(120), rowHeight), ForeColor = Theme.Dark.TextMuted, TextAlign = ContentAlignment.MiddleLeft, Margin = Theme.S(8, 0, 0, 0), Font = Theme.Small };
            toolRow.Controls.Add(toolStatus);

            colorSlots = new FlowLayoutPanel { Size = new Size(Theme.S(3 * 36), rowHeight), Margin = Theme.S(0, 0, 6, 0), WrapContents = false, BackColor = Color.Transparent };
            actionRow.Controls.Add(colorSlots);
            for (int i = 0; i < 3; i++)
            {
                int slot = i;
                colorButtons[i] = AddButton(colorSlots, "", 34, delegate { SelectColor(slot); }, "短按使用颜色 " + (slot + 1) + "；长按改色，自动记住", delegate { CustomizeColor(slot); });
                ((UiButton)colorButtons[i]).Swatch = preferences.Colors[i]; colorButtons[i].Margin = Theme.S(0, 0, 2, 0);
            }
            widthButton = AddButton(actionRow, "粗细 3", 74, CycleSizeOrStroke, "文字：短按切换字号，长按输入或滑动调节；其他工具切换粗细", delegate { if (tool == Tool.Text) ShowTextSizePicker(); else CycleSizeOrStroke(); });
            AddButton(actionRow, "重选", 52, delegate { ResetSelection(); }, "清除选区和标注，重新框选");
            AddButton(actionRow, "保存", 52, delegate { Save(); }, "Ctrl+S · 保存 PNG");
            AddButton(actionRow, "取消", 52, delegate { Close(); }, "Esc / 右键");
            Button done = AddButton(actionRow, "完成 ✓", 82, delegate { Finish(); }, "Enter / 双击 / Ctrl+C · 复制截图");
            ((UiButton)done).Kind = ButtonKind.DarkPrimary; done.Font = Theme.Strong;

            if (aiAction != null)
            {
                Panel line = new Panel { Location = new Point(pad, pad + rowHeight * 2 + gap * 2), Size = new Size(rowWidth, 1), BackColor = Theme.Dark.Border };
                FlowLayoutPanel aiRow = new FlowLayoutPanel { Location = new Point(pad, pad + rowHeight * 2 + gap * 3 + 1), Size = new Size(rowWidth, rowHeight), WrapContents = false, BackColor = Color.Transparent };
                bar.Height = pad * 2 + rowHeight * 3 + gap * 3 + 1;
                bar.Controls.Add(line); bar.Controls.Add(aiRow);
                AddButton(aiRow, "提取文字", 86, delegate { StartAi(false); }, "提取选区内的文字，需要配置 OpenAI API").Name = "ExtractCaptureText";
                AddButton(aiRow, "翻译", 64, delegate { StartAi(true); }, "提取并翻译选区，需要配置 OpenAI API").Name = "TranslateCaptureText";
                aiRow.Controls.Add(new Label { Text = "AI · 按需使用，需在设置中配置 API", ForeColor = Theme.Dark.TextMuted, Font = Theme.Small, Size = new Size(Theme.S(240), rowHeight), TextAlign = ContentAlignment.MiddleLeft, Margin = Theme.S(8, 0, 0, 0) });
            }
            textSizePicker = new TextSizePicker(); Controls.Add(textSizePicker);
            textSizePicker.ValueChanged += delegate(int value) { SetTextSize(value, false); };
            textSizePicker.Confirmed += delegate { CloseTextSizePicker(true); };
        }

        private Button AddButton(FlowLayoutPanel row, string text, int width, Action action, string tip, Action longPress = null)
        {
            UiButton button = longPress == null ? new UiButton(ButtonKind.Dark) : new LongPressButton { Kind = ButtonKind.Dark };
            button.Text = text; button.Size = new Size(Theme.S(width), Theme.S(34)); button.Margin = Theme.S(0, 0, 4, 0); button.TabStop = false; button.Font = Theme.Small;
            if (longPress != null) ((LongPressButton)button).LongPressed += delegate { longPress(); };
            button.Click += delegate { if (textSizePicker != null && textSizePicker.Visible && button != widthButton) CloseTextSizePicker(true); action(); };
            row.Controls.Add(button); tips.SetToolTip(button, tip); return button;
        }

        // 根据当前工具、颜色和选中标注刷新工具栏的显示状态。
        private void RefreshToolOptions()
        {
            for (int i = 0; i < 2; i++)
            {
                pinnedButtons[i].Text = ToolbarPreferences.ToolName(preferences.Pinned[i]);
                ((UiButton)pinnedButtons[i]).Selected = preferences.Pinned[i] == tool;
            }
            ((UiButton)selectButton).Selected = tool == Tool.Select;
            bool extra = tool != Tool.Select && Array.IndexOf(preferences.Pinned, tool) < 0;
            moreButton.Text = extra ? ToolbarPreferences.ToolName(tool) + " ▾" : "更多 ▾"; ((UiButton)moreButton).Selected = extra;
            toolStatus.Text = selectedMark != null ? "拖动 · Del 删除" : tool == Tool.Select ? "点击标注编辑" : tool == Tool.Mosaic ? "马赛克 · 无颜色" : "当前：" + ToolbarPreferences.ToolName(tool);
            // Keep the options row stable in width while hiding irrelevant color controls.
            foreach (Control control in colorSlots.Controls) control.Visible = ToolbarPreferences.UsesColor(tool);
            for (int i = 0; i < 3; i++) { UiButton swatch = (UiButton)colorButtons[i]; swatch.Swatch = preferences.Colors[i]; swatch.Selected = preferences.SelectedColor == i; }
            widthButton.Text = tool == Tool.Mosaic ? "颗粒 " + (8 + strokeWidth * 2) : tool == Tool.Text ? "字号 " + preferences.FontSize : "粗细 " + strokeWidth;
            widthButton.Visible = tool != Tool.Select;
        }
    }
}
