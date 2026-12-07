using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LightAudio
{
    internal sealed class StartupRegistration
    {
        internal readonly string ShortcutPath;
        private readonly string product;
        internal StartupRegistration(string folder) : this(folder, "LightAudio", "轻录音") { }
        internal StartupRegistration(string folder, string name, string label) { ShortcutPath = Path.Combine(folder, name + ".lnk"); product = label; }
        internal static StartupRegistration CurrentUser() { return new StartupRegistration(Environment.GetFolderPath(Environment.SpecialFolder.Startup)); }
        private static object Read(object target, string property) { return target.GetType().InvokeMember(property, BindingFlags.GetProperty, null, target, null); }
        private static void Write(object target, string property, object value) { target.GetType().InvokeMember(property, BindingFlags.SetProperty, null, target, new[] { value }); }
        private static object Shortcut(object shell, string path) { return shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path }); }
        internal bool IsEnabled(string executable)
        {
            if (!File.Exists(ShortcutPath)) return false;
            object shell = null, link = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)); link = Shortcut(shell, ShortcutPath);
                return String.Equals(Convert.ToString(Read(link, "TargetPath")), Path.GetFullPath(executable), StringComparison.OrdinalIgnoreCase) && Convert.ToString(Read(link, "Arguments")) == "--startup";
            }
            catch (TargetInvocationException) { return false; }
            catch (COMException) { return false; }
            catch (IOException) { return false; }
            finally { if (link != null) Marshal.FinalReleaseComObject(link); if (shell != null) Marshal.FinalReleaseComObject(shell); }
        }
        internal void Enable(string executable)
        {
            executable = Path.GetFullPath(executable);
            if (!File.Exists(executable)) throw new FileNotFoundException("轻录音程序不存在。", executable);
            Directory.CreateDirectory(Path.GetDirectoryName(ShortcutPath));
            string temporary = Path.Combine(Path.GetDirectoryName(ShortcutPath), "LightAudio-" + Guid.NewGuid().ToString("N") + ".lnk");
            object shell = null, link = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)); link = Shortcut(shell, temporary);
                Write(link, "TargetPath", executable); Write(link, "Arguments", "--startup"); Write(link, "WorkingDirectory", Path.GetDirectoryName(executable));
                Write(link, "Description", product + " · 登录 Windows 后在托盘待机"); Write(link, "IconLocation", executable + ",0"); Write(link, "WindowStyle", 7);
                link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
                File.Copy(temporary, ShortcutPath, true);
                if (!IsEnabled(executable)) throw new IOException("登录启动快捷方式校验失败。");
            }
            finally
            {
                if (link != null) Marshal.FinalReleaseComObject(link); if (shell != null) Marshal.FinalReleaseComObject(shell);
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
        internal void Disable() { if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath); }
    }
}
