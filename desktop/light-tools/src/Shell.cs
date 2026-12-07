using System;
using System.Drawing;
using System.Windows.Forms;
using LightUi;

namespace LightTools
{
    // 设置页和小窗口用的排版积木。各工具的 CreateSettings() 只描述“放什么”，
    // 长什么样由这里和 shared/ui 决定。
    internal static class Shell
    {
        // 竖向内容栏：说明文字会随宽度自动换行。
        internal sealed class Stack : FlowLayoutPanel
        {
            internal Stack()
            {
                Dock = DockStyle.Fill; FlowDirection = FlowDirection.TopDown; WrapContents = false; AutoScroll = true;
                Padding = Theme.S(2, 2, 2, 2); BackColor = Color.Transparent;
            }
            private void Fit(Control child)
            {
                Label label = child as Label;
                if (label == null || !label.AutoSize || label is UiChip) return;
                int width = Math.Max(Theme.S(160), ClientSize.Width - Padding.Horizontal - label.Margin.Horizontal - SystemInformation.VerticalScrollBarWidth);
                if (label.MaximumSize.Width != width) label.MaximumSize = new Size(width, 0);
            }
            protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); Fit(e.Control); }
            protected override void OnClientSizeChanged(EventArgs e) { base.OnClientSizeChanged(e); foreach (Control child in Controls) Fit(child); }
        }

        internal static FlowLayoutPanel Column() { return new Stack(); }
        internal static Label Section(string text) { Label l = Kit.Heading(text); l.Font = Theme.Strong; l.Margin = Theme.S(0, 14, 0, 6); return l; }
        internal static Label Note(string text) { Label l = Kit.Muted(text); l.Margin = Theme.S(0, 2, 0, 8); return l; }
        internal static Label Callout(string text) { return UiCallout.Info(text); }
        internal static CheckBox Check(string text, bool on)
        { CheckBox c = new CheckBox { Text = text, Checked = on, AutoSize = true, Margin = Theme.S(0, 4, 0, 4) }; Kit.Input(c); return c; }

        // 一行：左侧标签 + 控件 + 可选单位。
        internal static Control Row(string label, Control input, string suffix)
        {
            FlowLayoutPanel row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Theme.S(0, 4, 0, 6), BackColor = Color.Transparent };
            Label caption = Kit.Muted(label); caption.Margin = Theme.S(0, 7, 12, 0); row.Controls.Add(caption);
            Kit.Input(input); input.Margin = Theme.S(0, 2, 8, 0); row.Controls.Add(input);
            if (suffix != null) { Label unit = Kit.Muted(suffix); unit.Margin = Theme.S(0, 7, 0, 0); row.Controls.Add(unit); }
            return row;
        }
        // 快捷键说明行：键帽 + 文字。
        internal static Control Key(string keys, string text)
        {
            FlowLayoutPanel row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Theme.S(0, 2, 0, 4), BackColor = Color.Transparent };
            UiChip chip = new UiChip(keys) { Font = Theme.Strong, ForeColor = Theme.Text, MinimumSize = new Size(Theme.S(64), 0) }; row.Controls.Add(chip);
            Label l = Kit.Muted(text); l.Margin = Theme.S(4, 4, 0, 0); row.Controls.Add(l); return row;
        }
        // 可选中的路径文字。
        internal static Control PathText(string path)
        {
            TextBox box = new TextBox { Text = path, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.TextMuted, Font = Theme.Small, Width = Theme.S(420), Margin = Theme.S(0, 2, 0, 8), TabStop = false };
            return box;
        }

        internal static Button Button(string text, Action run) { return Make(text, run, ButtonKind.Secondary); }
        internal static Button Primary(string text, Action run) { return Make(text, run, ButtonKind.Primary); }
        private static Button Make(string text, Action run, ButtonKind kind)
        { UiButton b = Kit.Button(null, text, kind); b.MinimumSize = new Size(Theme.S(96), 0); b.Click += delegate { run(); }; return b; }

        internal static void Style(Form f) { f.AutoScaleMode = AutoScaleMode.None; f.Font = Theme.Body; f.BackColor = Theme.Window; f.ForeColor = Theme.Text; f.StartPosition = FormStartPosition.CenterScreen; }
    }
}
