using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace LightCapture
{
    internal sealed class HoldGesture
    {
        internal const int Delay = 600;
        private long began;
        internal bool Active { get; private set; }
        internal bool SuppressClick { get; private set; }
        internal void Begin(long now) { began=now;Active=true;SuppressClick=false; }
        internal bool Advance(long now)
        {
            if(!Active || now-began<Delay)return false;
            Active=false;SuppressClick=true;return true;
        }
        internal double Progress(long now) { return Active?Math.Max(0,Math.Min(1,(now-began)/(double)Delay)):0; }
        internal void Cancel() { Active=false;SuppressClick=true; }
        internal void End() { Active=false; }
        internal void Reset() { Active=false;SuppressClick=false; }
    }

    internal sealed class LongPressButton : LightUi.UiButton
    {
        internal event EventHandler LongPressed;
        private readonly Timer timer=new Timer{Interval=25};
        private readonly Stopwatch watch=Stopwatch.StartNew();
        private readonly HoldGesture gesture=new HoldGesture();
        private int mouseDispatch;
        private bool releasingMouse;
        internal LongPressButton()
        {
            timer.Tick+=delegate
            {
                if((Control.MouseButtons&MouseButtons.Left)==0 || !Capture){CancelHold();return;}
                AdvanceHold();Invalidate();
            };
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Left && Enabled){gesture.Begin(watch.ElapsedMilliseconds);timer.Start();Invalidate();}
        }
        private void AdvanceHold()
        {
            if(!gesture.Advance(watch.ElapsedMilliseconds))return;
            timer.Stop();Invalidate();
            EventHandler handler=LongPressed;if(handler!=null)handler(this,EventArgs.Empty);
        }
        private void CancelHold(){if(gesture.Active)gesture.Cancel();timer.Stop();Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Left){AdvanceHold();gesture.End();timer.Stop();Invalidate();}
            base.OnMouseUp(e);
        }
        protected override void OnMouseLeave(EventArgs e){CancelHold();base.OnMouseLeave(e);}
        protected override void OnMouseCaptureChanged(EventArgs e)
        {if(!Capture && !releasingMouse)CancelHold();base.OnMouseCaptureChanged(e);}
        protected override void OnEnabledChanged(EventArgs e)
        {if(!Enabled)CancelHold();base.OnEnabledChanged(e);}
        protected override void OnKeyDown(KeyEventArgs e)
        {if(e.KeyCode==Keys.Space || e.KeyCode==Keys.Enter){timer.Stop();gesture.Reset();}base.OnKeyDown(e);}
        protected override void OnClick(EventArgs e)
        {if(mouseDispatch>0 && gesture.SuppressClick)return;base.OnClick(e);}
        protected override void WndProc(ref Message message)
        {
            bool mouse=message.Msg==0x0201 || message.Msg==0x0202 || message.Msg==0x0203;
            bool previousRelease=releasingMouse;
            if(mouse){mouseDispatch++;if(message.Msg==0x0202)releasingMouse=true;}
            try{base.WndProc(ref message);}
            finally{if(mouse){mouseDispatch--;releasingMouse=previousRelease;}}
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if(gesture.Active)
                using(Brush brush=new SolidBrush(LightUi.Theme.Dark.Accent))
                    e.Graphics.FillRectangle(brush,0,Height-2,(int)(Width*gesture.Progress(watch.ElapsedMilliseconds)),2);
        }
        protected override void Dispose(bool disposing)
        {if(disposing)timer.Dispose();base.Dispose(disposing);}
    }
}
