using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LightCapture
{
    // A native editor keeps IME, caret, selection and clipboard behavior. Its background
    // is the exact frozen screenshot beneath it, including previous annotations.
    internal sealed class SceneTextBox : TextBox
    {
        private IntPtr backdropBrush;
        internal int BackgroundRequests;
        [DllImport("gdi32.dll")] private static extern IntPtr CreatePatternBrush(IntPtr bitmap);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr dc,int mode);
        [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr dc,int color);
        [DllImport("gdi32.dll")] private static extern bool SetBrushOrgEx(IntPtr dc,int x,int y,IntPtr previous);
        internal SceneTextBox(Bitmap backdrop)
        {
            BorderStyle=BorderStyle.None;Multiline=true;AcceptsReturn=true;WordWrap=false;AutoSize=false;
            Size=backdrop.Size;
            SetBackdrop(backdrop);
        }
        internal void SetBackdrop(Bitmap backdrop)
        {
            IntPtr bitmap=backdrop.GetHbitmap();
            try
            {
                IntPtr replacement=CreatePatternBrush(bitmap);if(replacement==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
                IntPtr previous=backdropBrush;backdropBrush=replacement;Size=backdrop.Size;
                if(previous!=IntPtr.Zero)DeleteObject(previous);Invalidate();
            }
            finally {DeleteObject(bitmap);}
        }
        internal bool HandleBackground(ref Message message)
        {
            if((message.Msg==0x0133 || message.Msg==0x0138) && message.LParam==Handle && backdropBrush!=IntPtr.Zero)
            {
                BackgroundRequests++;
                SetBkMode(message.WParam,1); // TRANSPARENT: no solid rectangle behind the glyphs.
                SetTextColor(message.WParam,ColorTranslator.ToWin32(ForeColor));
                SetBrushOrgEx(message.WParam,0,0,IntPtr.Zero);
                message.Result=backdropBrush;return true;
            }
            return false;
        }
        protected override void Dispose(bool disposing)
        {
            if(backdropBrush!=IntPtr.Zero){DeleteObject(backdropBrush);backdropBrush=IntPtr.Zero;}
            base.Dispose(disposing);
        }
    }
}
