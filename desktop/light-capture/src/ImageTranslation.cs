using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Web.Script.Serialization;

namespace LightCapture
{
    internal sealed class TranslationRegion
    {
        internal Rectangle Bounds;
        internal string Source, Translated;
    }
    internal sealed class ImageTranslation
    {
        internal TranslationRegion[] Regions;
        internal int InputTokens, OutputTokens;
        internal static ImageTranslation Parse(AiResult response)
        {
            try
            {
                Dictionary<string, object> root = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }.DeserializeObject(response.Text) as Dictionary<string, object>;
                object data; object[] items = root != null && root.TryGetValue("regions", out data) ? data as object[] : null;
                if (items == null || items.Length > 128) throw new FormatException();
                List<TranslationRegion> regions = new List<TranslationRegion>(); int characters = 0;
                foreach (object item in items)
                {
                    Dictionary<string, object> block = item as Dictionary<string, object>;
                    if (block == null) throw new FormatException();
                    int x = Coordinate(block, "x"), y = Coordinate(block, "y"), width = Coordinate(block, "width"), height = Coordinate(block, "height");
                    object sourceValue, translatedValue;
                    string source = block.TryGetValue("source", out sourceValue) ? sourceValue as string : null;
                    string translated = block.TryGetValue("translation", out translatedValue) ? translatedValue as string : null;
                    if (x < 0 || y < 0 || x > 1000 || y > 1000 || width < 1 || height < 1 || width > 1000 || height > 1000 || x + width > 1000 || y + height > 1000 || String.IsNullOrWhiteSpace(source) || String.IsNullOrWhiteSpace(translated)) throw new FormatException();
                    characters += source.Length + translated.Length; if (characters > 100000) throw new FormatException();
                    regions.Add(new TranslationRegion { Bounds = new Rectangle(x, y, width, height), Source = source, Translated = translated });
                }
                return new ImageTranslation { Regions = regions.ToArray(), InputTokens = response.InputTokens, OutputTokens = response.OutputTokens };
            }
            catch (Exception e)
            {
                if (!(e is ArgumentException || e is InvalidOperationException || e is FormatException || e is OverflowException)) throw;
                throw new InvalidOperationException("图片翻译的位置数据不完整，请缩小框选范围后重试；也可先提取文字，再翻译文字。");
            }
        }
        private static int Coordinate(Dictionary<string, object> item, string name)
        { object value; if (!item.TryGetValue(name, out value) || !(value is int)) throw new FormatException(); return (int)value; }
    }
    internal sealed class TranslatedPicture : IDisposable
    {
        internal Bitmap Image;
        internal int OverflowCount;
        public void Dispose() { if (Image != null) { Image.Dispose(); Image = null; } }
    }
    internal static class ImageTranslationRenderer
    {
        internal static Rectangle PixelBounds(Rectangle normalized, Size size)
        {
            int left = (int)Math.Floor(normalized.Left * size.Width / 1000.0), top = (int)Math.Floor(normalized.Top * size.Height / 1000.0);
            int right = (int)Math.Ceiling(normalized.Right * size.Width / 1000.0), bottom = (int)Math.Ceiling(normalized.Bottom * size.Height / 1000.0);
            return Rectangle.Intersect(Rectangle.FromLTRB(left, top, right, bottom), new Rectangle(Point.Empty, size));
        }
        internal static Color Background(Bitmap image, Rectangle area)
        {
            List<int> red = new List<int>(), green = new List<int>(), blue = new List<int>();
            // Sample the perimeter, where text ink is less likely than inside the block.
            Action<int, int> sample = delegate(int x, int y)
            { Color color = image.GetPixel(Math.Max(0, Math.Min(image.Width - 1, x)), Math.Max(0, Math.Min(image.Height - 1, y))); red.Add(color.R); green.Add(color.G); blue.Add(color.B); };
            for (int i = 0; i < 16; i++)
            {
                int x = area.Left + i * Math.Max(0, area.Width - 1) / 15, y = area.Top + i * Math.Max(0, area.Height - 1) / 15;
                sample(x, area.Top); sample(x, area.Bottom - 1); sample(area.Left, y); sample(area.Right - 1, y);
            }
            red.Sort(); green.Sort(); blue.Sort(); return Color.FromArgb(red[red.Count / 2], green[green.Count / 2], blue[blue.Count / 2]);
        }
        internal static TranslatedPicture Render(Bitmap source, TranslationRegion[] regions)
        {
            Bitmap image = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            TranslatedPicture result = new TranslatedPicture { Image = image };
            try
            {
                using (Graphics g = Graphics.FromImage(image))
                using (StringFormat format = new StringFormat(StringFormat.GenericDefault))
                {
                    g.DrawImageUnscaled(source, 0, 0); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    format.Trimming = StringTrimming.EllipsisCharacter; format.FormatFlags = StringFormatFlags.LineLimit;
                    Rectangle[] areas = regions.Select(region => PixelBounds(region.Bounds, source.Size)).ToArray();
                    Color[] backgrounds = areas.Select(area => Background(source, area)).ToArray();
                    // Paint all backgrounds first so adjacent regions do not erase translated text.
                    for (int i = 0; i < regions.Length; i++) using (Brush background = new SolidBrush(backgrounds[i])) g.FillRectangle(background, areas[i]);
                    for (int i = 0; i < regions.Length; i++)
                    {
                        Rectangle area = areas[i]; if (area.Width < 3 || area.Height < 3) { result.OverflowCount++; continue; }
                        int padding = area.Height >= 24 && area.Width >= 40 ? 2 : 0;
                        RectangleF textArea = RectangleF.FromLTRB(area.Left + padding, area.Top + padding, area.Right - padding, area.Bottom - padding);
                        float minimum = Math.Min(7, Math.Max(3, area.Height / 2f));
                        float size = Math.Min(64, Math.Max(minimum, area.Height * 0.72f)); bool fits = false;
                        for (; size >= minimum; size -= 0.5f)
                        {
                            using (Font font = new Font("Microsoft YaHei UI", size, FontStyle.Regular, GraphicsUnit.Pixel))
                            {
                                int fitted, lines;
                                g.MeasureString(regions[i].Translated, font, textArea.Size, format, out fitted, out lines);
                                if (fitted >= regions[i].Translated.Length && font.GetHeight(g) <= textArea.Height) { fits = true; break; }
                            }
                        }
                        if (!fits) { size = minimum; result.OverflowCount++; }
                        Color bg = backgrounds[i]; int luminance = (bg.R * 299 + bg.G * 587 + bg.B * 114) / 1000;
                        using (Font font = new Font("Microsoft YaHei UI", size, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (Brush ink = new SolidBrush(luminance >= 145 ? Color.FromArgb(22, 30, 40) : Color.FromArgb(248, 250, 252)))
                        {
                            GraphicsState state = g.Save();
                            try { g.SetClip(area); g.DrawString(regions[i].Translated, font, ink, textArea, format); }
                            finally { g.Restore(state); }
                        }
                    }
                }
                return result;
            }
            catch { result.Dispose(); throw; }
        }
    }
}
