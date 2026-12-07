using System;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace LightCapture
{
    internal sealed class ToolbarPreferences
    {
        internal readonly Color[] Colors = { Color.FromArgb(255,81,93), Color.FromArgb(255,202,68), Color.FromArgb(78,163,255) };
        internal readonly Tool[] Pinned = { Tool.Rectangle, Tool.Arrow };
        internal int SelectedColor;
        internal int FontSize=TextSize.Default;
        private readonly string path;
        internal static readonly Tool[] AllTools = { Tool.Rectangle, Tool.Ellipse, Tool.Arrow, Tool.Pen, Tool.Text, Tool.Mosaic };
        internal ToolbarPreferences(string filename)
        {
            path = filename;
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] parts=line.Split('='); if(parts.Length!=2)continue;
                for(int i=0;i<3;i++)
                {
                    int rgb;
                    if(parts[0]=="color"+i && parts[1].Length==6 && Int32.TryParse(parts[1],NumberStyles.HexNumber,CultureInfo.InvariantCulture,out rgb))Colors[i]=Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);
                }
                for(int i=0;i<2;i++)
                {
                    Tool parsed;
                    if(parts[0]=="tool"+i && Enum.TryParse<Tool>(parts[1],out parsed) && IsAnnotation(parsed))Pinned[i]=parsed;
                }
                int selected;
                if(parts[0]=="selectedColor" && Int32.TryParse(parts[1],out selected) && selected>=0 && selected<3)SelectedColor=selected;
                int fontSize;
                if(parts[0]=="textSize" && Int32.TryParse(parts[1],out fontSize) && fontSize>=TextSize.Minimum && fontSize<=TextSize.Maximum)FontSize=fontSize;
            }
            if(Pinned[0]==Pinned[1])Pinned[1]=Pinned[0]==Tool.Arrow?Tool.Rectangle:Tool.Arrow;
        }
        internal static bool IsAnnotation(Tool tool) { return Array.IndexOf(AllTools,tool)>=0; }
        internal static bool UsesColor(Tool tool) { return IsAnnotation(tool) && tool!=Tool.Mosaic; }
        internal static string ToolName(Tool tool)
        {
            switch(tool)
            {
                case Tool.Select:return "选区";case Tool.Rectangle:return "矩形";case Tool.Ellipse:return "椭圆";
                case Tool.Arrow:return "箭头";case Tool.Pen:return "画笔";case Tool.Text:return "文字";default:return "马赛克";
            }
        }
        internal void SetPinned(int slot,Tool tool)
        {
            if(slot<0 || slot>1 || !IsAnnotation(tool))throw new ArgumentOutOfRangeException("slot");
            int other=1-slot;
            if(Pinned[other]==tool)Pinned[other]=Pinned[slot];
            Pinned[slot]=tool;Save();
        }
        internal void Save()
        {
            string[] lines=new string[7];
            for(int i=0;i<3;i++)lines[i]="color"+i+"="+(Colors[i].ToArgb()&0xffffff).ToString("X6",CultureInfo.InvariantCulture);
            lines[3]="tool0="+Pinned[0];lines[4]="tool1="+Pinned[1];lines[5]="selectedColor="+SelectedColor;
            lines[6]="textSize="+FontSize.ToString(CultureInfo.InvariantCulture);
            string temp=path+".tmp"; File.WriteAllLines(temp,lines);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }
    }
}
