using System;
using System.Drawing;
using System.Windows.Forms;

namespace LightTools {
    // A translucent input surface, with no saved desktop image or activation.
    internal sealed class LiveTimerPicker : Form {
        internal Rectangle Result;
        Point origin;
        Rectangle selection;
        bool dragging, escape;
        internal LiveTimerPicker() {
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;
            TopMost=true;
            Bounds=SystemInformation.VirtualScreen;
            DoubleBuffered=true;
            BackColor=Color.Black;
            Opacity=0.36;
            Cursor=Cursors.Cross;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get { var p=base.CreateParams; p.ExStyle|=0x08000000; return p; }
        }
        protected override void OnShown(EventArgs e) {
            base.OnShown(e);
            escape=LightCapture.Native.RegisterHotKey(Handle,77,0x4000,27);
        }
        protected override void OnFormClosed(FormClosedEventArgs e) {
            if(escape) LightCapture.Native.UnregisterHotKey(Handle,77);
            base.OnFormClosed(e);
        }
        protected override void WndProc(ref Message m) {
            if(m.Msg==0x21) { m.Result=new IntPtr(3); return; }
            if(m.Msg==0x312 && m.WParam.ToInt32()==77) { Close(); return; }
            base.WndProc(ref m);
        }
        protected override void OnMouseDown(MouseEventArgs e) {
            if(e.Button==MouseButtons.Right) { Close(); return; }
            if(e.Button!=MouseButtons.Left) return;
            origin=e.Location; dragging=true; Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            if(!dragging) return;
            selection=LightCapture.Drawing.Between(origin,e.Location);
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e) {
            if(!dragging || e.Button!=MouseButtons.Left) return;
            dragging=false;
            Result=LightCapture.Drawing.Between(origin,e.Location);
            Result.Offset(Left,Top);
            Close();
        }
        protected override void OnPaint(PaintEventArgs e) {
            if(!dragging) {
                Rectangle monitor=Screen.FromPoint(Cursor.Position).Bounds;
                var rect=new Rectangle(monitor.Left-Left,monitor.Top-Top+24,monitor.Width,42);
                using(var font=new Font("Microsoft YaHei UI",14,FontStyle.Bold))
                    TextRenderer.DrawText(e.Graphics,"框选游戏时间 · 松开读取 · 右键取消",font,rect,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            } else {
                using(var pen=new Pen(Color.Aquamarine,4)) e.Graphics.DrawRectangle(pen,selection);
            }
        }
    }
}
