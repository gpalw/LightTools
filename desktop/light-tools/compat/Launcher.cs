using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
internal static class Launcher
{
    [STAThread] private static void Main(string[] args)
    {
        string target=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"LightTools.exe");
        try
        {
            bool audio=Path.GetFileNameWithoutExtension(Application.ExecutablePath).Equals("LightAudio",StringComparison.OrdinalIgnoreCase);
            string[] forwarded=args.Length==0?new[]{audio?"--audio":"--history"}:args;
            Process.Start(new ProcessStartInfo(target,String.Join(" ",forwarded.Select(x=>"\""+x.Replace("\"","")+"\"").ToArray())){WorkingDirectory=Path.GetDirectoryName(target),UseShellExecute=true});
        }
        catch(Exception e){if(!args.Contains("--startup"))MessageBox.Show("请启动同目录的轻工具：\n"+e.Message,"轻工具");}
    }
}
