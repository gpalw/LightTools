using System;
using System.Drawing;
using System.Windows.Forms;

namespace LightCapture
{
    internal static class TextSize
    {
        internal const int Minimum=8,Maximum=160,Default=19;
        internal static int Clamp(int value){return Math.Max(Minimum,Math.Min(Maximum,value));}
        internal static Font CreateFont(int value){return new Font("Microsoft YaHei UI",Clamp(value),FontStyle.Regular,GraphicsUnit.Pixel);}
        internal static int Next(int value)
        {
            foreach(int size in new[]{14,19,24,32,48,64,96,128,160})if(size>value)return size;
            return 14;
        }
    }

    internal sealed class TextSizePicker : Panel
    {
        private readonly NumericUpDown number;
        private readonly TrackBar slider;
        private bool syncing;
        internal event Action<int> ValueChanged;
        internal event Action Confirmed;
        internal int Value{get{return (int)number.Value;}}
        internal TextSizePicker()
        {
            Size=new Size(314,116);BackColor=Color.FromArgb(34,40,48);Visible=false;
            Label title=new Label{Text="字号（px）",Location=new Point(12,12),Size=new Size(100,25),ForeColor=Color.White,TextAlign=ContentAlignment.MiddleLeft};
            number=new NumericUpDown{Minimum=TextSize.Minimum,Maximum=TextSize.Maximum,Value=TextSize.Default,Location=new Point(115,12),Width=85,Font=new Font("Microsoft YaHei UI",10),BackColor=Color.FromArgb(51,61,73),ForeColor=Color.White};
            Button done=new Button{Text="确定",Location=new Point(216,10),Size=new Size(83,29),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(49,214,157),ForeColor=Color.FromArgb(13,39,29),TabStop=false};
            done.FlatAppearance.BorderSize=0;done.Click+=delegate{CommitInput();if(Confirmed!=null)Confirmed();};
            slider=new TrackBar{Minimum=TextSize.Minimum,Maximum=TextSize.Maximum,Value=TextSize.Default,Location=new Point(7,46),Size=new Size(300,34),TickStyle=TickStyle.None,SmallChange=1,LargeChange=8,AutoSize=false};
            Label hint=new Label{Text="输入数字或拖动滑块 · 实时预览 · Esc 还原",Location=new Point(12,88),Size=new Size(295,23),ForeColor=Color.FromArgb(173,185,198)};
            number.ValueChanged+=delegate{if(!syncing)SetValue((int)number.Value,true);};
            slider.ValueChanged+=delegate{if(!syncing)SetValue(slider.Value,true);};
            // NumericUpDown normally waits for validation; preview valid typed values immediately.
            number.TextChanged+=delegate
            {
                int parsed;
                if(!syncing && Int32.TryParse(number.Text,out parsed) && parsed>=TextSize.Minimum && parsed<=TextSize.Maximum)SetValue(parsed,true);
            };
            Controls.AddRange(new Control[]{title,number,done,slider,hint});
        }
        internal void SetValue(int value,bool notify)
        {
            int normalized=TextSize.Clamp(value);
            syncing=true;try{number.Value=normalized;slider.Value=normalized;}finally{syncing=false;}
            if(notify && ValueChanged!=null)ValueChanged(normalized);
        }
        internal void CommitInput()
        {int parsed;if(Int32.TryParse(number.Text,out parsed))SetValue(TextSize.Clamp(parsed),true);else SetValue(Value,true);}
        internal void FocusNumber(){number.Focus();number.Select(0,number.Text.Length);}
        protected override void Dispose(bool disposing)
        {if(disposing)number.Font.Dispose();base.Dispose(disposing);}
    }
}
