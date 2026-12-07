using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LightCapture
{
    internal sealed class StartupRegistration
    {
        internal readonly string ShortcutPath;
        internal StartupRegistration(string folder){ShortcutPath=Path.Combine(folder,"LightCapture.lnk");}
        internal static StartupRegistration CurrentUser(){return new StartupRegistration(Environment.GetFolderPath(Environment.SpecialFolder.Startup));}
        private static object Read(object target,string property){return target.GetType().InvokeMember(property,BindingFlags.GetProperty,null,target,null);}
        private static void Write(object target,string property,object value){target.GetType().InvokeMember(property,BindingFlags.SetProperty,null,target,new[]{value});}
        private static object Shortcut(object shell,string path){return shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});}
        internal bool IsEnabled(string executable)
        {
            if(!File.Exists(ShortcutPath))return false;
            object shell=null,link=null;
            try
            {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));link=Shortcut(shell,ShortcutPath);
                string target=(string)Read(link,"TargetPath"),arguments=(string)Read(link,"Arguments");
                return String.Equals(target,Path.GetFullPath(executable),StringComparison.OrdinalIgnoreCase) && arguments=="--startup";
            }
            finally{if(link!=null)Marshal.FinalReleaseComObject(link);if(shell!=null)Marshal.FinalReleaseComObject(shell);}
        }
        internal void Enable(string executable)
        {
            executable=Path.GetFullPath(executable);if(!File.Exists(executable))throw new FileNotFoundException("截图程序不存在",executable);
            Directory.CreateDirectory(Path.GetDirectoryName(ShortcutPath));
            string temporary=Path.Combine(Path.GetDirectoryName(ShortcutPath),"LightCapture-"+Guid.NewGuid().ToString("N")+".lnk");
            object shell=null,link=null;
            try
            {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));link=Shortcut(shell,temporary);
                Write(link,"TargetPath",executable);Write(link,"Arguments","--startup");Write(link,"WorkingDirectory",Path.GetDirectoryName(executable));
                Write(link,"Description","轻截图 · 登录 Windows 后运行");Write(link,"IconLocation",executable+",0");Write(link,"WindowStyle",7);
                link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
                File.Copy(temporary,ShortcutPath,true);
                if(!IsEnabled(executable))throw new IOException("启动快捷方式校验失败");
            }
            finally
            {
                if(link!=null)Marshal.FinalReleaseComObject(link);if(shell!=null)Marshal.FinalReleaseComObject(shell);
                if(File.Exists(temporary))File.Delete(temporary);
            }
        }
        internal void Disable(){if(File.Exists(ShortcutPath))File.Delete(ShortcutPath);}
        internal static void RemoveLegacyRunEntry()
        {
            using(RegistryKey key=Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run",true))
                if(key!=null)key.DeleteValue("LightCapture",false);
        }
    }
}
