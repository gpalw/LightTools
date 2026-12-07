using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LightCapture
{
    internal enum Tool { Select, Rectangle, Ellipse, Arrow, Pen, Text, Mosaic }
    internal sealed class Mark
    {
        internal Tool Tool;
        internal Point Start, End;
        internal Color Color;
        internal int Width;
        internal int FontSize;
        internal string Text;
        internal List<Point> Points = new List<Point>();
        internal Mark Clone(){Mark copy=(Mark)MemberwiseClone();copy.Points=new List<Point>(Points);return copy;}
        internal void Move(int dx, int dy)
        {
            Start.Offset(dx, dy); End.Offset(dx, dy);
            for (int i = 0; i < Points.Count; i++) { Point p = Points[i]; p.Offset(dx, dy); Points[i] = p; }
        }
    }
    internal static class Drawing
    {
        internal static Rectangle Between(Point a, Point b)
        { return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)); }
        internal static Rectangle Clamp(Rectangle r, Rectangle bounds)
        { return Rectangle.Intersect(r, bounds); }
        internal static Rectangle MarkBounds(Mark mark)
        {
            if(mark.Tool==Tool.Text)
            {
                using(Bitmap surface=new Bitmap(1,1))using(Graphics g=Graphics.FromImage(surface))using(Font font=TextSize.CreateFont(mark.FontSize>0?mark.FontSize:19))
                {SizeF size=g.MeasureString(mark.Text??"",font,10000,StringFormat.GenericTypographic);return new Rectangle(mark.Start,new Size(Math.Max(1,(int)Math.Ceiling(size.Width)),Math.Max(1,(int)Math.Ceiling(size.Height))));}
            }
            Rectangle bounds=Between(mark.Start,mark.End);
            if(mark.Tool==Tool.Pen)foreach(Point point in mark.Points)bounds=Rectangle.FromLTRB(Math.Min(bounds.Left,point.X),Math.Min(bounds.Top,point.Y),Math.Max(bounds.Right,point.X),Math.Max(bounds.Bottom,point.Y));
            bounds.Width=Math.Max(1,bounds.Width);bounds.Height=Math.Max(1,bounds.Height);return bounds;
        }
        internal static bool HitMark(Mark mark,Point point)
        {
            Rectangle bounds=MarkBounds(mark);
            if(mark.Tool==Tool.Text || mark.Tool==Tool.Mosaic)return bounds.Contains(point);
            using(GraphicsPath path=new GraphicsPath())using(Pen tolerance=new Pen(Color.Black,Math.Max(10,mark.Width+6)))
            {
                if(mark.Tool==Tool.Rectangle)path.AddRectangle(bounds);
                else if(mark.Tool==Tool.Ellipse)path.AddEllipse(bounds);
                else if(mark.Tool==Tool.Arrow)path.AddLine(mark.Start,mark.End);
                else if(mark.Tool==Tool.Pen && mark.Points.Count>1)path.AddLines(mark.Points.ToArray());
                else return Math.Abs(point.X-mark.Start.X)<=6 && Math.Abs(point.Y-mark.Start.Y)<=6;
                return path.IsOutlineVisible(point,tolerance);
            }
        }
        internal static void DrawMark(Graphics g, Bitmap source, Mark m)
        {
            Rectangle r = Between(m.Start, m.End);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(m.Color, m.Width))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                if (m.Tool == Tool.Rectangle && r.Width > 0 && r.Height > 0) g.DrawRectangle(pen, r);
                else if (m.Tool == Tool.Ellipse && r.Width > 0 && r.Height > 0) g.DrawEllipse(pen, r);
                else if (m.Tool == Tool.Arrow && m.Start != m.End)
                {
                    using (AdjustableArrowCap cap = new AdjustableArrowCap(4, 5, true))
                    { pen.CustomEndCap = cap; g.DrawLine(pen, m.Start, m.End); }
                }
                else if (m.Tool == Tool.Pen)
                {
                    if (m.Points.Count > 1) g.DrawLines(pen, m.Points.ToArray());
                    else using (Brush brush = new SolidBrush(m.Color)) g.FillEllipse(brush, m.Start.X - m.Width / 2, m.Start.Y - m.Width / 2, m.Width, m.Width);
                }
                else if (m.Tool == Tool.Text && !String.IsNullOrWhiteSpace(m.Text))
                {
                    using (Font font = TextSize.CreateFont(m.FontSize>0?m.FontSize:13+m.Width*2))
                    using (Brush brush = new SolidBrush(m.Color)) g.DrawString(m.Text, font, brush, m.Start, StringFormat.GenericTypographic);
                }
                else if (m.Tool == Tool.Mosaic)
                {
                    r.Intersect(new Rectangle(Point.Empty, source.Size));
                    if (r.Width == 0 || r.Height == 0) return;
                    int block = 8 + m.Width * 2;
                    using (Bitmap small = new Bitmap(Math.Max(1, r.Width / block), Math.Max(1, r.Height / block)))
                    {
                        using (Graphics sg = Graphics.FromImage(small))
                        { sg.InterpolationMode = InterpolationMode.HighQualityBilinear; sg.DrawImage(source, new Rectangle(Point.Empty, small.Size), r, GraphicsUnit.Pixel); }
                        InterpolationMode old = g.InterpolationMode; PixelOffsetMode offset = g.PixelOffsetMode;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(small, r, new Rectangle(Point.Empty, small.Size), GraphicsUnit.Pixel);
                        g.InterpolationMode = old; g.PixelOffsetMode = offset;
                    }
                }
            }
        }
        internal static Bitmap Render(Bitmap source, Rectangle selection, IEnumerable<Mark> marks)
        {
            selection = Clamp(selection, new Rectangle(Point.Empty, source.Size));
            if (selection.Width < 1 || selection.Height < 1) throw new ArgumentException("选区不能为空");
            Bitmap result = new Bitmap(selection.Width, selection.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.DrawImage(source, new Rectangle(Point.Empty, selection.Size), selection, GraphicsUnit.Pixel);
                g.TranslateTransform(-selection.X, -selection.Y);
                foreach (Mark m in marks) DrawMark(g, source, m);
            }
            return result;
        }
    }
}
