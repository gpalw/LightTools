using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Globalization;

namespace LightTools {
    internal static class ClockReader {
        static string Normalize(string value) {
            return Regex.Replace(value.Normalize(System.Text.NormalizationForm.FormKC),@"\s+","").ToLowerInvariant();
        }
        static string Pattern(string format) {
            if(String.IsNullOrWhiteSpace(format) || format.Length>40) return null;
            string fmt=Normalize(format);
            var tokens=Regex.Matches(fmt,@"h+|m+|s+");
            string order="", pattern="^";
            int pos=0;
            foreach(Match item in tokens) {
                if(item.Length>2) return null;
                string unit=item.Value.Substring(0,1);
                if(item.Index==pos && pos!=0) return null;
                pattern+=Regex.Escape(fmt.Substring(pos,item.Index-pos));
                string size=unit=="s" && order=="" ? "{1,6}" :
                    unit=="s" && item.Length==2 ? "{2}" : "{1,2}";
                pattern+="(?<"+unit+">[0-9]"+size+")";
                order+=unit; pos=item.Index+item.Length;
            }
            if(order!="hms" && order!="ms" && order!="s") return null;
            return pattern+Regex.Escape(fmt.Substring(pos))+"$";
        }
        internal static bool Valid(string format) { return Pattern(format)!=null; }
        internal static int Parse(string raw,string format) {
            string pattern=Pattern(format);
            if(pattern==null || raw.Length>120) return -1;
            var match=Regex.Match(Normalize(raw).Replace('ø','0'),pattern);
            if(!match.Success) return -1;
            int h=match.Groups["h"].Success ? int.Parse(match.Groups["h"].Value) : 0;
            int m=match.Groups["m"].Success ? int.Parse(match.Groups["m"].Value) : 0;
            int s=int.Parse(match.Groups["s"].Value);
            if((match.Groups["h"].Success && m>59) || (match.Groups["m"].Success && s>59)) return -1;
            int value=h*3600+m*60+s;
            return value<=359999 ? value : -1;
        }

        internal static int Read(Bitmap source,string format) {
            string lang=Regex.IsMatch(format,@"[\u3400-\u9fff]") ? "zh-Hans-CN" : "en-US";
            var engine=OcrEngine.TryCreateFromLanguage(new Language(lang)) ?? OcrEngine.TryCreateFromUserProfileLanguages();
            if(engine==null) throw new InvalidOperationException("缺少 Windows 文字识别语言");
            int result=-1;
            foreach(int height in new[]{80,54,104,42}) {
                int width=(int)Math.Round((double)source.Width*height/source.Height);
                if(width<16 || width+32>OcrEngine.MaxImageDimension) return -1;
                using(var canvas=new Bitmap(width+32,height+32,PixelFormat.Format32bppArgb)) {
                    using(var g=Graphics.FromImage(canvas)) {
                        g.Clear(Color.White);
                        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        g.DrawImage(source,new Rectangle(16,16,width,height));
                    }
                    var bits=canvas.LockBits(new Rectangle(Point.Empty,canvas.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                    byte[] data=new byte[bits.Stride*bits.Height];
                    Marshal.Copy(bits.Scan0,data,0,data.Length);
                    canvas.UnlockBits(bits);
                    long sum=0; int low=255,high=0;
                    for(int y=16;y<16+height;y++) for(int x=16;x<16+width;x++) {
                        int i=4*(y*canvas.Width+x);
                        int v=(data[i]+2*data[i+1]+data[i+2])/4;
                        sum+=v; low=Math.Min(low,v); high=Math.Max(high,v);
                        data[i]=(byte)v;
                    }
                    if(high-low<24) return -1;
                    bool invert=sum*2<(long)(low+high)*width*height;
                    for(int y=16;y<16+height;y++) for(int x=16;x<16+width;x++) {
                        int i=4*(y*canvas.Width+x);
                        int v=255*(data[i]-low)/(high-low);
                        if(invert) v=255-v;
                        if(height==54) v=v>145 ? 255 : 0;
                        data[i]=data[i+1]=data[i+2]=(byte)v;
                    }
                    string raw=Recognize(engine,data,canvas.Width,canvas.Height); if(format.Contains(":")) raw=raw.Replace(".•",":").Replace("•.",":").Replace("••",":");
                    int value=Parse(raw,format);
                    if(value<0) continue;
                    if(result>=0 && result!=value) return -1;
                    if(result==value) return value;
                    result=value;
                }
            }
            return result;
        }

        static string Recognize(OcrEngine engine,byte[] data,int width,int height) {
            using(var writer=new Windows.Storage.Streams.DataWriter()) {
                writer.WriteBytes(data);
                using(var bitmap=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Bgra8,width,height,BitmapAlphaMode.Ignore)) {
                    var op=engine.RecognizeAsync(bitmap);
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    while(op.Status==Windows.Foundation.AsyncStatus.Started) {
                        if(clock.ElapsedMilliseconds>2500) { op.Cancel(); throw new TimeoutException(); }
                        System.Threading.Thread.Sleep(4);
                    }
                    return op.GetResults().Text;
                }
            }
        }
    }
}
