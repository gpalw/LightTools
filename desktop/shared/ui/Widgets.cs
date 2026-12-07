using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// 轻工具共用的界面控件。它们只负责外观，全部继承自标准 WinForms 控件，
// 所以功能代码里的 Button、Label、Panel 用法和反射测试都保持不变。
namespace LightUi
{
    internal enum ButtonKind { Secondary, Primary, Subtle, Danger, Dark, DarkPrimary }

    internal class UiButton : Button
    {
        private ButtonKind kind;
        private bool hover, pressed, selected;
        private Color swatch = Color.Empty;
        internal UiButton() : this(ButtonKind.Secondary) { }
        internal UiButton(ButtonKind buttonKind)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            kind = buttonKind; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand; Font = Theme.Body; Height = Theme.S(Theme.ControlHeight);
            Padding = Theme.S(14, 0, 14, 0); Margin = Theme.S(0, 0, 8, 0);
        }
        [DefaultValue(ButtonKind.Secondary)]
        internal ButtonKind Kind { get { return kind; } set { kind = value; Invalidate(); } }
        // 选中态：工具栏里的当前工具、分段按钮里的当前项。
        internal bool Selected { get { return selected; } set { if (selected != value) { selected = value; Invalidate(); } } }
        // 色块按钮：不画文字，画一个圆点。
        internal Color Swatch { get { return swatch; } set { swatch = value; Invalidate(); } }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size text = TextRenderer.MeasureText(String.IsNullOrEmpty(Text) ? " " : Text, Font, Size.Empty, TextFormatFlags.SingleLine);
            int width = swatch.IsEmpty ? text.Width + Padding.Horizontal : Theme.S(Theme.ControlHeight);
            int height = Math.Max(Theme.S(Theme.ControlHeight), text.Height + Theme.S(12));
            return new Size(Math.Max(MinimumSize.Width, width), Math.Max(MinimumSize.Height, height));
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { hover = pressed = false; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        private void Palette(out Color fill, out Color border, out Color ink)
        {
            bool on = Enabled; border = Color.Empty;
            switch (kind)
            {
                case ButtonKind.Primary:
                    fill = !on ? Theme.AccentDisabled : pressed ? Theme.AccentPressed : hover ? Theme.AccentHover : Theme.Accent; ink = Color.White; break;
                case ButtonKind.Danger:
                    fill = !on ? Theme.DangerSoft : pressed ? Theme.Mix(Theme.Danger, Color.Black, 0.2f) : hover ? Theme.Mix(Theme.Danger, Color.Black, 0.1f) : Theme.Danger; ink = on ? Color.White : Theme.TextFaint; break;
                case ButtonKind.Subtle:
                    fill = selected ? Theme.AccentSoft : !on ? Color.Empty : pressed ? Theme.Pressed : hover ? Theme.Hover : Color.Empty;
                    ink = !on ? Theme.TextFaint : selected ? Theme.AccentText : Theme.Text; break;
                case ButtonKind.Dark:
                    fill = selected ? Theme.Dark.Active : pressed ? Theme.Dark.Pressed : hover ? Theme.Dark.Hover : Theme.Dark.Surface;
                    ink = !on ? Theme.Dark.TextMuted : selected ? Theme.Dark.Accent : Theme.Dark.Text; break;
                case ButtonKind.DarkPrimary:
                    fill = !on ? Theme.Dark.Pressed : pressed ? Theme.Mix(Theme.Dark.Accent, Color.Black, 0.12f) : hover ? Theme.Dark.AccentHover : Theme.Dark.Accent;
                    ink = on ? Theme.Dark.AccentInk : Theme.Dark.TextMuted; break;
                default:
                    fill = selected ? Theme.AccentSoft : !on ? Theme.Window : pressed ? Theme.Pressed : hover ? Theme.Hover : Theme.Surface;
                    border = selected ? Theme.Mix(Theme.Accent, Color.White, 0.55f) : on ? Theme.BorderStrong : Theme.Border;
                    ink = !on ? Theme.TextFaint : selected ? Theme.AccentText : Theme.Text; break;
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Color fill, border, ink; Palette(out fill, out border, out ink);
            g.Clear(Theme.BackOf(Parent)); g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle box = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath shape = Theme.Round(box, Theme.S(Theme.Radius)))
            {
                if (!fill.IsEmpty) using (Brush brush = new SolidBrush(fill)) g.FillPath(brush, shape);
                if (!border.IsEmpty) using (Pen pen = new Pen(border)) g.DrawPath(pen, shape);
            }
            if (!swatch.IsEmpty)
            {
                int d = Math.Min(Width, Height) * 9 / 20; Rectangle dot = new Rectangle((Width - d) / 2, (Height - d) / 2, d, d);
                using (Brush brush = new SolidBrush(Enabled ? swatch : Theme.Mix(swatch, Color.Gray, 0.6f))) g.FillEllipse(brush, dot);
                if (selected) { dot.Inflate(Theme.S(3), Theme.S(3)); using (Pen ring = new Pen(kind == ButtonKind.Dark || kind == ButtonKind.DarkPrimary ? Theme.Dark.Text : Theme.Text, Math.Max(1.5f, Theme.ScaleFactor * 1.5f))) g.DrawEllipse(ring, dot); }
            }
            else
            {
                Rectangle text = new Rectangle(Padding.Left / 2, 0, Width - Padding.Left / 2 - Padding.Right / 2, Height);
                TextRenderer.DrawText(g, Text, Font, text, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            if (Focused && ShowFocusCues)
            {
                Rectangle ring = new Rectangle(2, 2, Width - 5, Height - 5);
                using (GraphicsPath shape = Theme.Round(ring, Math.Max(2, Theme.S(Theme.Radius) - 2)))
                using (Pen pen = new Pen(kind == ButtonKind.Primary ? Color.White : Theme.Accent)) { pen.DashStyle = DashStyle.Dot; g.DrawPath(pen, shape); }
            }
        }
    }

    // 白色圆角卡片。
    internal class UiCard : Panel
    {
        internal UiCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Theme.Surface; Padding = Theme.S(16, 14, 16, 14); Margin = Theme.S(0, 0, 0, 12);
        }
        internal Color BorderColor = Theme.Border;
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.BackOf(Parent)); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath shape = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Theme.S(Theme.Radius + 2)))
            using (Brush brush = new SolidBrush(BackColor)) using (Pen pen = new Pen(BorderColor)) { g.FillPath(brush, shape); g.DrawPath(pen, shape); }
        }
    }

    // 带底色的提示块（说明、隐私提示）。
    internal sealed class UiCallout : Label
    {
        private readonly Color fill;
        internal UiCallout(string text, Color background, Color ink)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            fill = background; Text = text; ForeColor = ink; BackColor = Color.Transparent; Font = Theme.Small; AutoSize = true; Padding = Theme.S(12, 9, 12, 9); Margin = Theme.S(0, 4, 0, 12);
        }
        internal static UiCallout Info(string text) { return new UiCallout(text, Theme.Info, Theme.InfoText); }
        public override Size GetPreferredSize(Size proposedSize)
        {
            int limit = MaximumSize.Width > 0 ? MaximumSize.Width : proposedSize.Width > 1 && proposedSize.Width < 100000 ? proposedSize.Width : Theme.S(560);
            Size text = TextRenderer.MeasureText(Text, Font, new Size(Math.Max(10, limit - Padding.Horizontal), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return new Size(Math.Min(limit, text.Width + Padding.Horizontal + 1), text.Height + Padding.Vertical);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.BackOf(Parent)); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath shape = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Theme.S(Theme.Radius))) using (Brush brush = new SolidBrush(fill)) g.FillPath(brush, shape);
            Rectangle inner = new Rectangle(Padding.Left, Padding.Top, Width - Padding.Horizontal, Height - Padding.Vertical);
            TextRenderer.DrawText(g, Text, Font, inner, ForeColor, TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
        }
    }

    // 小标签：快捷键、状态等。
    internal sealed class UiChip : Label
    {
        internal Color Fill = Theme.Hover;
        internal UiChip(string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Text = text; AutoSize = true; Font = Theme.Small; ForeColor = Theme.TextMuted; BackColor = Color.Transparent; Padding = Theme.S(8, 3, 8, 3); Margin = Theme.S(0, 2, 6, 2);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.BackOf(Parent)); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath shape = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Theme.S(5))) using (Brush brush = new SolidBrush(Fill)) g.FillPath(brush, shape);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    // 虚线框拖放区。Active 为 true 时（文件拖到上方）高亮。
    internal sealed class UiDropZone : Panel
    {
        private bool active;
        internal UiDropZone()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Theme.Surface; Padding = Theme.S(20, 20, 20, 20);
        }
        internal bool Active { get { return active; } set { if (active != value) { active = value; BackColor = value ? Theme.AccentSoft : Theme.Surface; Invalidate(true); } } }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.BackOf(Parent)); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath shape = Theme.Round(new Rectangle(1, 1, Width - 3, Height - 3), Theme.S(Theme.Radius + 4)))
            using (Brush brush = new SolidBrush(BackColor)) using (Pen pen = new Pen(active ? Theme.Accent : Theme.BorderStrong, Math.Max(1.2f, Theme.ScaleFactor * 1.3f)))
            { pen.DashStyle = DashStyle.Dash; pen.DashPattern = new[] { 4f, 3f }; g.FillPath(brush, shape); g.DrawPath(pen, shape); }
        }
    }

    // 窗口底部状态栏：上方一条细线，灰色文字。功能代码仍按 Label 使用。
    internal class UiStatus : Label
    {
        internal UiStatus()
        {
            SetStyle(ControlStyles.ResizeRedraw, true);
            ForeColor = Theme.TextMuted; BackColor = Theme.Surface; Font = Theme.Small; Padding = Theme.S(16, 8, 16, 6); TextAlign = ContentAlignment.MiddleLeft;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen line = new Pen(Theme.Border)) e.Graphics.DrawLine(line, 0, 0, Width, 0);
        }
    }

    // 圆角输入框外框：把无边框 TextBox 放进来，聚焦时边框变成品牌色。
    internal sealed class UiField : Panel
    {
        private readonly Control inner;
        internal UiField(Control input)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            inner = input; BackColor = Theme.Surface; Padding = Theme.S(10, 7, 8, 6); Margin = Theme.S(0, 0, 0, 0);
            TextBox box = input as TextBox; if (box != null) { box.BorderStyle = BorderStyle.None; box.BackColor = Theme.Surface; box.ForeColor = Theme.Text; }
            RichTextBox rich = input as RichTextBox; if (rich != null) rich.BorderStyle = BorderStyle.None;
            input.Dock = DockStyle.Fill; input.Margin = Padding.Empty; Controls.Add(input);
            input.GotFocus += delegate { Invalidate(); }; input.LostFocus += delegate { Invalidate(); };
            input.EnabledChanged += delegate { BackColor = input.Enabled ? Theme.Surface : Theme.Window; Invalidate(); };
            Height = input is TextBox && !((TextBox)input).Multiline ? Theme.S(Theme.ControlHeight) : Height;
        }
        internal Control Input { get { return inner; } }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.BackOf(Parent)); g.SmoothingMode = SmoothingMode.AntiAlias;
            Color edge = inner.ContainsFocus ? Theme.Accent : Theme.BorderStrong;
            using (GraphicsPath shape = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Theme.S(Theme.Radius)))
            using (Brush brush = new SolidBrush(BackColor)) using (Pen pen = new Pen(edge, inner.ContainsFocus ? 1.6f : 1f)) { g.FillPath(brush, shape); g.DrawPath(pen, shape); }
        }
        protected override void OnMouseDown(MouseEventArgs e) { inner.Focus(); base.OnMouseDown(e); }
    }

    // 分段式标签页，替代原生 TabControl。SelectedTab 的用法与 TabControl 一致。
    internal sealed class UiTabs : Panel
    {
        private sealed class Strip : Control
        {
            internal UiTabs Owner;
            internal int Hot = -1;
            internal Strip()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
                Cursor = Cursors.Hand;
            }
            internal Rectangle[] Segments()
            {
                int x = Owner.Inset + Theme.S(4), top = Theme.S(10), height = Height - top - Theme.S(10);
                Rectangle[] result = new Rectangle[Owner.titles.Count];
                for (int i = 0; i < result.Length; i++)
                {
                    int w = TextRenderer.MeasureText(Owner.titles[i], Theme.Strong).Width + Theme.S(28);
                    result[i] = new Rectangle(x, top + Theme.S(3), w, height - Theme.S(6)); x += w + Theme.S(2);
                }
                return result;
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics; g.Clear(Owner.HeaderColor); g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle[] segments = Segments(); if (segments.Length == 0) return;
                Rectangle track = Rectangle.FromLTRB(segments[0].Left - Theme.S(4), segments[0].Top - Theme.S(4), segments[segments.Length - 1].Right + Theme.S(4), segments[0].Bottom + Theme.S(4));
                using (GraphicsPath shape = Theme.Round(track, Theme.S(Theme.Radius + 2))) using (Brush brush = new SolidBrush(Theme.Hover)) g.FillPath(brush, shape);
                for (int i = 0; i < segments.Length; i++)
                {
                    bool on = i == Owner.selected;
                    if (on)
                    {
                        using (GraphicsPath shape = Theme.Round(segments[i], Theme.S(Theme.Radius)))
                        using (Brush brush = new SolidBrush(Theme.Surface)) using (Pen pen = new Pen(Theme.Border)) { g.FillPath(brush, shape); g.DrawPath(pen, shape); }
                    }
                    TextRenderer.DrawText(g, Owner.titles[i], on ? Theme.Strong : Theme.Body, segments[i], on ? Theme.Text : i == Hot ? Theme.Text : Theme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                }
                if (Owner.HeaderLine) using (Pen line = new Pen(Theme.Border)) g.DrawLine(line, 0, Height - 1, Width, Height - 1);
            }
            private int Hit(Point p) { Rectangle[] s = Segments(); for (int i = 0; i < s.Length; i++) if (s[i].Contains(p)) return i; return -1; }
            protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != Hot) { Hot = h; Invalidate(); } base.OnMouseMove(e); }
            protected override void OnMouseLeave(EventArgs e) { Hot = -1; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { int h = Hit(e.Location); if (h >= 0) Owner.SelectedIndex = h; base.OnMouseDown(e); }
        }
        private readonly Strip strip;
        private readonly Panel host;
        private readonly List<string> titles = new List<string>();
        private readonly List<Control> pages = new List<Control>();
        private int selected = -1;
        internal int Inset;
        internal bool HeaderLine = true;
        internal Color HeaderColor = Theme.Window;
        internal event EventHandler SelectedIndexChanged;
        internal UiTabs()
        {
            host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Window };
            strip = new Strip { Owner = this, Dock = DockStyle.Top, Height = Theme.S(52) };
            Controls.Add(host); Controls.Add(strip); Inset = Theme.S(12);
        }
        internal T AddPage<T>(string title, T content) where T : Control
        {
            titles.Add(title); pages.Add(content); content.Dock = DockStyle.Fill; content.Visible = false; host.Controls.Add(content);
            if (selected < 0) SelectedIndex = 0; strip.Invalidate(); return content;
        }
        internal int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (value < 0 || value >= pages.Count || value == selected) return;
                selected = value;
                for (int i = 0; i < pages.Count; i++) pages[i].Visible = i == selected;
                pages[selected].BringToFront(); strip.Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }
        internal Control SelectedTab
        {
            get { return selected < 0 ? null : pages[selected]; }
            set { int i = pages.IndexOf(value); if (i >= 0) SelectedIndex = i; }
        }
    }

    // 设置窗口左侧导航。
    internal sealed class UiNav : Control
    {
        private readonly List<string> keys = new List<string>(), titles = new List<string>();
        private int selected = -1, hot = -1;
        internal event Action<string> SelectedChanged;
        internal UiNav()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            BackColor = Theme.Sidebar; Cursor = Cursors.Hand; TabStop = true;
        }
        private int ItemHeight { get { return Theme.S(38); } }
        internal void Add(string key, string title) { keys.Add(key); titles.Add(title); Invalidate(); }
        internal bool Contains(string key) { return keys.Contains(key); }
        internal string SelectedKey
        {
            get { return selected < 0 ? null : keys[selected]; }
            set { int i = keys.IndexOf(value); if (i < 0 || i == selected) return; selected = i; Invalidate(); if (SelectedChanged != null) SelectedChanged(keys[i]); }
        }
        private Rectangle Item(int i) { return new Rectangle(Theme.S(10), Theme.S(4) + i * (ItemHeight + Theme.S(2)), Width - Theme.S(20), ItemHeight); }
        private int Hit(Point p) { for (int i = 0; i < keys.Count; i++) if (Item(i).Contains(p)) return i; return -1; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < keys.Count; i++)
            {
                Rectangle r = Item(i); bool on = i == selected;
                if (on || i == hot)
                    using (GraphicsPath shape = Theme.Round(r, Theme.S(Theme.Radius))) using (Brush brush = new SolidBrush(on ? Theme.Surface : Theme.Hover)) g.FillPath(brush, shape);
                if (on)
                {
                    using (GraphicsPath shape = Theme.Round(r, Theme.S(Theme.Radius))) using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, shape);
                    using (Brush bar = new SolidBrush(Theme.Accent)) g.FillRectangle(bar, r.Left + Theme.S(1), r.Top + Theme.S(9), Theme.S(3), r.Height - Theme.S(18));
                }
                Rectangle text = new Rectangle(r.Left + Theme.S(16), r.Top, r.Width - Theme.S(20), r.Height);
                TextRenderer.DrawText(g, titles[i], on ? Theme.Strong : Theme.Body, text, on ? Theme.Text : Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
            if (Focused && ShowFocusCues && selected >= 0) { Rectangle r = Item(selected); r.Inflate(-2, -2); ControlPaint.DrawFocusRectangle(g, r); }
        }
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != hot) { hot = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); int h = Hit(e.Location); if (h >= 0) SelectedKey = keys[h]; base.OnMouseDown(e); }
        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down && selected < keys.Count - 1) SelectedKey = keys[selected + 1];
            else if (e.KeyCode == Keys.Up && selected > 0) SelectedKey = keys[selected - 1];
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    // 托盘菜单与右键菜单：白底、圆角高亮、品牌色勾选。
    internal sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        private sealed class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
            public override Color MenuBorder { get { return Theme.BorderStrong; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuItemSelected { get { return Theme.Hover; } }
            public override Color SeparatorDark { get { return Theme.Border; } }
            public override Color SeparatorLight { get { return Theme.Border; } }
        }
        internal MenuRenderer() : base(new Colors()) { RoundedEdges = false; }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            Rectangle r = new Rectangle(Theme.S(4), 1, e.Item.Width - Theme.S(8), e.Item.Height - 2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath shape = Theme.Round(r, Theme.S(4))) using (Brush brush = new SolidBrush(Theme.Hover)) e.Graphics.FillPath(brush, shape);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Theme.TextFaint : e.Item is ToolStripMenuItem && ((ToolStripMenuItem)e.Item).Checked ? Theme.AccentText : Theme.Text;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.TextMuted; base.OnRenderArrow(e); }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen pen = new Pen(Theme.Border)) e.Graphics.DrawLine(pen, Theme.S(10), y, e.Item.Width - Theme.S(10), y);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; Rectangle r = e.ImageRectangle;
            using (Pen pen = new Pen(Theme.Accent, Math.Max(1.6f, Theme.ScaleFactor * 1.8f)))
            { pen.StartCap = pen.EndCap = LineCap.Round; g.DrawLines(pen, new[] { new PointF(r.Left + r.Width * 0.2f, r.Top + r.Height * 0.52f), new PointF(r.Left + r.Width * 0.42f, r.Top + r.Height * 0.74f), new PointF(r.Left + r.Width * 0.82f, r.Top + r.Height * 0.28f) }); }
        }
    }

    // 标准控件的统一样式。
    internal static class Kit
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr window, string app, string list);

        internal static void Window(Form form, Size client)
        {
            form.AutoScaleMode = AutoScaleMode.None; form.Font = Theme.Body; form.BackColor = Theme.Window; form.ForeColor = Theme.Text;
            AppIcons.SetWindowIcon(form);
            form.StartPosition = FormStartPosition.CenterScreen; form.ClientSize = Theme.S(client.Width, client.Height);
            form.Load += delegate
            {
                if (form.StartPosition != FormStartPosition.CenterScreen) return;
                Rectangle area = Screen.FromControl(form).WorkingArea;
                if (form.Width <= area.Width && form.Height <= area.Height) return;
                form.MinimumSize = new Size(Math.Min(form.MinimumSize.Width, area.Width), Math.Min(form.MinimumSize.Height, area.Height));
                Size fit = new Size(Math.Min(form.Width, area.Width), Math.Min(form.Height, area.Height));
                form.SetBounds(area.X + (area.Width - fit.Width) / 2, area.Y + (area.Height - fit.Height) / 2, fit.Width, fit.Height);
            };
        }
        internal static Label Text(string text, Font font, Color color)
        { return new Label { Text = text, Font = font, ForeColor = color, AutoSize = true, BackColor = Color.Transparent, Margin = Theme.S(0, 0, 0, 6) }; }
        internal static Label Title(string text) { return Text(text, Theme.Title, Theme.Text); }
        internal static Label Heading(string text) { Label l = Text(text, Theme.Heading, Theme.Text); l.Margin = Theme.S(0, 6, 0, 6); return l; }
        internal static Label Muted(string text) { return Text(text, Theme.Body, Theme.TextMuted); }
        internal static Label Caption(string text) { return Text(text, Theme.Small, Theme.TextFaint); }

        internal static UiButton Button(string name, string text, ButtonKind kind)
        { UiButton b = new UiButton(kind) { Name = name ?? "", Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink }; return b; }

        // 横向操作栏。
        internal static FlowLayoutPanel Toolbar()
        { return new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, BackColor = Theme.Surface, Padding = Theme.S(16, 12, 8, 4) }; }
        // 操作栏下方的细线。
        internal static Control Divider(DockStyle dock)
        {
            Panel line = new Panel { Dock = dock, BackColor = Theme.Border, Margin = Padding.Empty };
            if (dock == DockStyle.Left || dock == DockStyle.Right) line.Width = 1; else line.Height = 1;
            return line;
        }

        internal static void Input(Control control)
        {
            control.Font = Theme.Body; control.ForeColor = Theme.Text;
            ComboBox combo = control as ComboBox; if (combo != null) { combo.FlatStyle = FlatStyle.Flat; combo.BackColor = Theme.Surface; }
            NumericUpDown number = control as NumericUpDown; if (number != null) { number.BorderStyle = BorderStyle.FixedSingle; number.BackColor = Theme.Surface; }
            CheckBox check = control as CheckBox; if (check != null) { check.FlatStyle = FlatStyle.System; check.BackColor = Color.Transparent; }
        }
        internal static void Tree(TreeView tree)
        {
            tree.BorderStyle = BorderStyle.None; tree.BackColor = Theme.Surface; tree.ForeColor = Theme.Text; tree.Font = Theme.Body;
            tree.ItemHeight = Theme.S(26); tree.ShowLines = false; tree.FullRowSelect = true; tree.HotTracking = true; Explorer(tree);
        }
        internal static void List(ListView list)
        {
            list.BorderStyle = BorderStyle.None; list.BackColor = Theme.Surface; list.ForeColor = Theme.Text; list.Font = Theme.Body; Explorer(list);
            if (list.View != View.Details) return;
            list.OwnerDraw = true;
            list.DrawItem += delegate(object sender, DrawListViewItemEventArgs e) { e.DrawDefault = true; };
            list.DrawSubItem += delegate(object sender, DrawListViewSubItemEventArgs e) { e.DrawDefault = true; };
            list.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e)
            {
                using (Brush brush = new SolidBrush(Theme.Window)) e.Graphics.FillRectangle(brush, e.Bounds);
                using (Pen pen = new Pen(Theme.Border)) { e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1); e.Graphics.DrawLine(pen, e.Bounds.Right - 1, e.Bounds.Top + 6, e.Bounds.Right - 1, e.Bounds.Bottom - 7); }
                Rectangle text = new Rectangle(e.Bounds.Left + Theme.S(8), e.Bounds.Top, e.Bounds.Width - Theme.S(12), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.Small, text, Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            };
        }
        // 让 ListView / TreeView 使用资源管理器的现代选中样式。
        internal static void Explorer(Control control)
        {
            EventHandler apply = delegate
            {
                try { SetWindowTheme(control.Handle, "Explorer", null); }
                catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            };
            if (control.IsHandleCreated) apply(control, EventArgs.Empty); control.HandleCreated += apply;
        }
        internal static void Menu(ToolStrip menu)
        {
            menu.Renderer = new MenuRenderer(); menu.Font = Theme.Body; menu.BackColor = Theme.Surface; menu.Padding = Theme.S(2, 4, 2, 4);
            foreach (ToolStripItem item in menu.Items) MenuItem(item);
        }
        private static void MenuItem(ToolStripItem item)
        {
            if (!(item is ToolStripSeparator)) item.Padding = Theme.S(4, 4, 4, 4);
            ToolStripMenuItem group = item as ToolStripMenuItem;
            if (group != null && group.HasDropDownItems) Menu(group.DropDown);
        }
    }
}
