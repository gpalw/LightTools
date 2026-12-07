using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// 轻工具共用的视觉规范：颜色、字体、尺寸都只在这里定义。
// 想换配色、字号或圆角，改这个文件即可，不需要碰各窗口的功能代码。
// 注意：构建使用 .NET Framework 自带的 C# 5 编译器，这里不要用 C# 6 及以上语法。
namespace LightUi
{
    internal static class Theme
    {
        // ── 浅色窗口 ─────────────────────────────────────────────
        internal static readonly Color Window = Hex(0xF4F5F7);        // 窗口底色
        internal static readonly Color Surface = Color.White;         // 卡片、输入框
        internal static readonly Color Sidebar = Hex(0xEEF0F3);       // 设置侧栏
        internal static readonly Color Hover = Hex(0xE9ECF0);         // 浅色悬停
        internal static readonly Color Pressed = Hex(0xDFE3E8);       // 浅色按下
        internal static readonly Color Border = Hex(0xE1E4E9);        // 分隔线、卡片边框
        internal static readonly Color BorderStrong = Hex(0xC9CFD7);  // 输入框、次要按钮边框
        internal static readonly Color Text = Hex(0x1D2127);          // 正文
        internal static readonly Color TextMuted = Hex(0x5A636F);     // 说明文字
        internal static readonly Color TextFaint = Hex(0x8C949F);     // 次要提示、禁用
        internal static readonly Color Canvas = Hex(0xE7EAEE);        // 图片预览底色

        // 品牌色：沿用原来的薄荷绿，浅色背景上用更深的一档保证对比度。
        internal static readonly Color Accent = Hex(0x0E8A68);
        internal static readonly Color AccentHover = Hex(0x0B7759);
        internal static readonly Color AccentPressed = Hex(0x09654B);
        internal static readonly Color AccentSoft = Hex(0xE2F3EC);
        internal static readonly Color AccentText = Hex(0x0A6A50);
        internal static readonly Color AccentDisabled = Hex(0xA9D3C5);
        internal static readonly Color Danger = Hex(0xC93C3C);
        internal static readonly Color DangerSoft = Hex(0xFBECEC);
        internal static readonly Color Info = Hex(0xEEF4FB);
        internal static readonly Color InfoText = Hex(0x355476);
        internal static readonly Color Highlight = Hex(0xFFE9A8);     // 编辑器定位闪烁

        // ── 深色浮层：截图工具栏、预览卡、录音徽标 ───────────────
        internal static class Dark
        {
            internal static readonly Color Background = Hex(0x1C2127);
            internal static readonly Color Surface = Hex(0x2A3038);
            internal static readonly Color Hover = Hex(0x353C46);
            internal static readonly Color Pressed = Hex(0x414955);
            internal static readonly Color Border = Hex(0x39414C);
            internal static readonly Color Active = Hex(0x1D4A3D);
            internal static readonly Color Text = Hex(0xE8ECF1);
            internal static readonly Color TextMuted = Hex(0x9AA5B2);
            internal static readonly Color Accent = Hex(0x31D69D);
            internal static readonly Color AccentHover = Hex(0x4BE0AC);
            internal static readonly Color AccentInk = Hex(0x0B2A20);
            internal static readonly Color Recording = Hex(0xFF5967);
            internal static readonly Color Working = Hex(0x67B5FF);
            internal static readonly Color Canvas = Hex(0x14181D);
        }

        // ── JSON 语法着色 ────────────────────────────────────────
        internal static class Syntax
        {
            internal static readonly Color Key = Hex(0x0B5CAD);
            internal static readonly Color String = Hex(0x18794E);
            internal static readonly Color Number = Hex(0xB0530E);
            internal static readonly Color Boolean = Hex(0x7A3FB0);
            internal static readonly Color Null = Hex(0x8C949F);
            internal static readonly Color Punctuation = Hex(0x3B434D);
        }

        // ── 字体 ────────────────────────────────────────────────
        internal static readonly string UiFamily = Pick("Microsoft YaHei UI", "Segoe UI");
        internal static readonly string MonoFamily = Pick("Cascadia Mono", "Consolas");
        internal static readonly Font Body = new Font(UiFamily, 9.75f);
        internal static readonly Font Small = new Font(UiFamily, 9f);
        internal static readonly Font Strong = new Font(UiFamily, 9.75f, FontStyle.Bold);
        internal static readonly Font Heading = new Font(UiFamily, 12f, FontStyle.Bold);
        internal static readonly Font Title = new Font(UiFamily, 17f, FontStyle.Bold);
        internal static readonly Font Mono = new Font(MonoFamily, 10.5f);

        // ── 尺寸（96 DPI 下的像素，使用时经 S() 按屏幕缩放） ──────
        internal const int Radius = 6;
        internal const int ControlHeight = 34;
        internal const int Gap = 8;
        internal const int PagePadding = 22;
        internal const int SidebarWidth = 184;
        internal const int FooterHeight = 64;

        private static readonly float scale = ReadScale();
        internal static float ScaleFactor { get { return scale; } }
        internal static int S(int pixels) { return (int)Math.Round(pixels * scale); }
        internal static Size S(int width, int height) { return new Size(S(width), S(height)); }
        internal static Padding S(int left, int top, int right, int bottom) { return new Padding(S(left), S(top), S(right), S(bottom)); }

        internal static Color Hex(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        internal static Color Mix(Color a, Color b, float amount)
        {
            amount = Math.Max(0, Math.Min(1, amount));
            return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));
        }

        internal static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Min(Math.Min(r.Width, r.Height), radius * 2);
            if (d <= 1) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // 透明背景的控件向上找第一个实色背景。
        internal static Color BackOf(Control control)
        {
            for (Control c = control; c != null; c = c.Parent)
                if (c.BackColor.A == 255) return c.BackColor;
            return Window;
        }

        private static string Pick(string preferred, string fallback)
        {
            try { using (Font probe = new Font(preferred, 10f)) if (String.Equals(probe.Name, preferred, StringComparison.OrdinalIgnoreCase)) return preferred; }
            catch (ArgumentException) { }
            return fallback;
        }
        private static float ReadScale()
        {
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1f, g.DpiX / 96f); }
            catch (Exception) { return 1f; }
        }
    }
}
