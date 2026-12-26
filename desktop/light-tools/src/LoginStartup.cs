using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LightTools
{
    internal enum LoginTarget { None, Bootstrap, Portable, LegacyVersion, Foreign }

    internal sealed class LoginStartup
    {
        private readonly LightAudio.StartupRegistration shortcut;
        internal string ShortcutPath { get { return shortcut.ShortcutPath; } }
        internal string InstallRoot { get; private set; }
        internal string DesiredTarget { get; private set; }

        internal static LoginStartup CurrentUser()
        {
            return new LoginStartup(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Application.ExecutablePath);
        }

        internal LoginStartup(string startupFolder, string executable)
        {
            shortcut = new LightAudio.StartupRegistration(startupFolder, "LightTools", "轻工具");
            DesiredTarget = Path.GetFullPath(executable);
            string root = VersionRoot(DesiredTarget);
            if (root == null) return;
            string updater = Path.Combine(root, "LightUpdater.exe");
            if (!File.Exists(updater)) return;
            InstallRoot = root;
            DesiredTarget = updater;
        }

        private static bool Same(string a, string b)
        {
            return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // Only the exact versions.d\X.Y.Z\LightTools.exe layout belongs to a bootstrap.
        private static string VersionRoot(string path)
        {
            if (!Same(Path.GetFileName(path), "LightTools.exe")) return null;
            string slot = Path.GetDirectoryName(path);
            if (String.IsNullOrEmpty(slot)) return null;
            string versions = Path.GetDirectoryName(slot);
            if (!Same(Path.GetFileName(versions), "versions.d")) return null;
            string[] fields = Path.GetFileName(slot).Split('.');
            if (fields.Length != 3) return null;
            foreach (string field in fields)
            {
                uint n;
                if (!UInt32.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out n)
                    || field != n.ToString(CultureInfo.InvariantCulture)) return null;
            }
            return Path.GetDirectoryName(versions);
        }

        private static string Read(object link, string property)
        {
            return Convert.ToString(link.GetType().InvokeMember(property, BindingFlags.GetProperty, null, link, null));
        }

        internal LoginTarget Inspect()
        {
            object shell = null, link = null;
            try
            {
                if ((File.GetAttributes(ShortcutPath) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                    return LoginTarget.Foreign;
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
                link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { ShortcutPath });
                if (Read(link, "Arguments") != "--startup") return LoginTarget.Foreign;
                string target = Read(link, "TargetPath");
                if (!Path.IsPathRooted(target)) return LoginTarget.Foreign;
                target = Path.GetFullPath(target);
                if (Same(target, DesiredTarget))
                    return InstallRoot == null ? LoginTarget.Portable : LoginTarget.Bootstrap;
                if (InstallRoot != null && Same(VersionRoot(target), InstallRoot)) return LoginTarget.LegacyVersion;
                return LoginTarget.Foreign;
            }
            catch (FileNotFoundException) { return LoginTarget.None; }
            catch (DirectoryNotFoundException) { return LoginTarget.None; }
            catch (Exception e)
            {
                if (!(e is TargetInvocationException || e is COMException || e is IOException ||
                      e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)) throw;
                // Treat unreadable links as foreign so saving other settings cannot remove them.
                return LoginTarget.Foreign;
            }
            finally
            {
                if (link != null) Marshal.FinalReleaseComObject(link);
                if (shell != null) Marshal.FinalReleaseComObject(shell);
            }
        }

        internal bool IsEnabled()
        {
            LoginTarget target = Inspect();
            return target == LoginTarget.Bootstrap || target == LoginTarget.Portable || target == LoginTarget.LegacyVersion;
        }

        internal void Enable()
        {
            if (Inspect() == LoginTarget.Foreign)
                throw new InvalidOperationException("登录启动快捷方式属于其他安装或无法读取，已保留原文件。");
            shortcut.Enable(DesiredTarget);
        }

        internal bool Disable()
        {
            LoginTarget target = Inspect();
            if (target == LoginTarget.Foreign) return false;
            if (target != LoginTarget.None) shortcut.Disable();
            return true;
        }

        internal string[] DescribeLines()
        {
            LoginTarget target = Inspect();
            string kind = target == LoginTarget.LegacyVersion ? "legacy-version" : target.ToString().ToLowerInvariant();
            string update = InstallRoot == null ? "not-installed" :
                File.Exists(Path.Combine(InstallRoot, "disabled")) ? "paused" : "enabled";
            return new[] { "login-start=" + kind, "update-check=" + update };
        }
    }
}
