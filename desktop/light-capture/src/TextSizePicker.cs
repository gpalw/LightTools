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
            Size=LightUi.Theme.S(314,118);BackColor=LightUi.Theme.Dark.Background;Visible=false;
            Label title=new Label{Text="字号（px）",Location=new Point(LightUi.Theme.S(12),LightUi.Theme.S(14)),Size=LightUi.Theme.S(96,25),ForeColor=LightUi.Theme.Dark.Text,TextAlign=ContentAlignment.MiddleLeft,Font=LightUi.Theme.Small};
            number=new NumericUpDown{Minimum=TextSize.Minimum,Maximum=TextSize.Maximum,Value=TextSize.Default,Location=new Point(LightUi.Theme.S(110),LightUi.Theme.S(13)),Width=LightUi.Theme.S(88),Font=new Font(LightUi.Theme.UiFamily,10),BackColor=LightUi.Theme.Dark.Surface,ForeColor=LightUi.Theme.Dark.Text,BorderStyle=BorderStyle.FixedSingle};
            Button done=new LightUi.UiButton(LightUi.ButtonKind.DarkPrimary){Text="确定",Location=new Point(LightUi.Theme.S(214),LightUi.Theme.S(10)),Size=LightUi.Theme.S(88,32),TabStop=false};
            done.Click+=delegate{CommitInput();if(Confirmed!=null)Confirmed();};
            slider=new TrackBar{Minimum=TextSize.Minimum,Maximum=TextSize.Maximum,Value=TextSize.Default,Location=new Point(LightUi.Theme.S(7),LightUi.Theme.S(48)),Size=LightUi.Theme.S(300,34),TickStyle=TickStyle.None,SmallChange=1,LargeChange=8,AutoSize=false,BackColor=LightUi.Theme.Dark.Background};
            Label hint=new Label{Text="输入数字或拖动滑块 · 实时预览 · Esc 还原",Location=new Point(LightUi.Theme.S(12),LightUi.Theme.S(88)),Size=LightUi.Theme.S(295,23),ForeColor=LightUi.Theme.Dark.TextMuted,Font=LightUi.Theme.Small};
            Resize+=delegate{using(System.Drawing.Drawing2D.GraphicsPath shape=LightUi.Theme.Round(new Rectangle(0,0,Width,Height),LightUi.Theme.S(10)))Region=new Region(shape);};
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
