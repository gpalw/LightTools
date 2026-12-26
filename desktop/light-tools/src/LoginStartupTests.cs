using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LightTools
{
    // O-012 登录启动走引导程序的验收测试（PO 依据验收标准编写，实现方不得修改）。
    // 只操作测试目录里的模拟 Startup 文件夹，不碰真实启动项。
    internal static class LoginStartupTests
    {
        private static void Require(bool value, string message) { if (!value) throw new Exception(message); }

        private sealed class Link { internal string Target, Arguments, WorkingDirectory; }
        private static object Shell() { return Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)); }
        private static void MakeLink(string path, string target, string arguments)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            object shell = Shell(), link = null;
            try
            {
                link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                link.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { target });
                link.GetType().InvokeMember("Arguments", BindingFlags.SetProperty, null, link, new object[] { arguments });
                link.GetType().InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(target) });
                link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            finally { if (link != null) Marshal.FinalReleaseComObject(link); Marshal.FinalReleaseComObject(shell); }
        }
        private static Link ReadLink(string path)
        {
            object shell = Shell(), link = null;
            try
            {
                link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                Func<string, string> get = name => Convert.ToString(link.GetType().InvokeMember(name, BindingFlags.GetProperty, null, link, null));
                return new Link { Target = get("TargetPath"), Arguments = get("Arguments"), WorkingDirectory = get("WorkingDirectory") };
            }
            finally { if (link != null) Marshal.FinalReleaseComObject(link); Marshal.FinalReleaseComObject(shell); }
        }
        private static bool Same(string a, string b) { return String.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        // 模拟一个引导程序安装：<root>\LightUpdater.exe 和 <root>\versions.d\<v>\LightTools.exe。
        private sealed class Install
        {
            internal string Root, Startup, Updater;
            internal string App(string version)
            {
                string exe = Path.Combine(Root, "versions.d", version, "LightTools.exe");
                Directory.CreateDirectory(Path.GetDirectoryName(exe)); if (!File.Exists(exe)) File.WriteAllText(exe, "app " + version);
                return exe;
            }
            internal LoginStartup As(string version) { return new LoginStartup(Startup, App(version)); }
            internal string Shortcut { get { return Path.Combine(Startup, "LightTools.lnk"); } }
        }
        private static Install NewInstall(string evidence, string label)
        {
            string dir = Path.Combine(evidence, "login-" + label + "-" + Guid.NewGuid().ToString("N"));
            Install install = new Install { Root = Path.Combine(dir, "Programs", "LightTools"), Startup = Path.Combine(dir, "Startup") };
            Directory.CreateDirectory(install.Root); Directory.CreateDirectory(install.Startup);
            install.Updater = Path.Combine(install.Root, "LightUpdater.exe"); File.WriteAllText(install.Updater, "bootstrap");
            return install;
        }

        internal static void Run(Action<string, Action> test, string evidence)
        {
            test("O-012 an installed app is recognised from its version slot and targets the bootstrap", delegate
            {
                Install i = NewInstall(evidence, "detect");
                LoginStartup login = i.As("1.3.0");
                Require(Same(login.InstallRoot, i.Root), "install root not detected");
                Require(Same(login.DesiredTarget, i.Updater), "login target must be LightUpdater.exe");
                Require(Same(login.ShortcutPath, i.Shortcut), "shortcut must be Startup\\LightTools.lnk");
            });
            test("O-012 a portable app or a version folder without the bootstrap targets itself", delegate
            {
                string dir = Path.Combine(evidence, "login-portable-" + Guid.NewGuid().ToString("N"));
                string portable = Path.Combine(dir, "Tools", "LightTools.exe"); Directory.CreateDirectory(Path.GetDirectoryName(portable)); File.WriteAllText(portable, "portable");
                LoginStartup login = new LoginStartup(Path.Combine(dir, "Startup"), portable);
                Require(login.InstallRoot == null && Same(login.DesiredTarget, portable), "portable app must target itself");
                string orphan = Path.Combine(dir, "Orphan", "versions.d", "1.3.0", "LightTools.exe"); Directory.CreateDirectory(Path.GetDirectoryName(orphan)); File.WriteAllText(orphan, "orphan");
                LoginStartup noBootstrap = new LoginStartup(Path.Combine(dir, "Startup"), orphan);
                Require(noBootstrap.InstallRoot == null && Same(noBootstrap.DesiredTarget, orphan), "a version folder without LightUpdater.exe is portable");
            });
            test("O-012 enabling writes the bootstrap with --startup and every version of the same install sees it", delegate
            {
                Install i = NewInstall(evidence, "enable");
                LoginStartup newer = i.As("1.3.0"), older = i.As("1.2.0");
                Require(!newer.IsEnabled() && newer.Inspect() == LoginTarget.None, "nothing enabled yet");
                newer.Enable();
                Link link = ReadLink(i.Shortcut);
                Require(Same(link.Target, i.Updater) && link.Arguments == "--startup", "shortcut must run LightUpdater.exe --startup");
                Require(Same(link.WorkingDirectory, i.Root), "working directory must be the install root");
                Require(newer.Inspect() == LoginTarget.Bootstrap && newer.IsEnabled(), "new version must see its bootstrap link");
                Require(older.Inspect() == LoginTarget.Bootstrap && older.IsEnabled(), "old version of the same install must see it too");
            });
            test("O-012 an old version saving settings never writes its own version path back", delegate
            {
                Install i = NewInstall(evidence, "writeback");
                i.As("1.3.0").Enable();
                i.As("1.2.0").Enable();
                Link link = ReadLink(i.Shortcut);
                Require(Same(link.Target, i.Updater), "old process wrote a version path back: " + link.Target);
            });
            test("O-012 a legacy version-path link is owned, reported, and migrated by Enable", delegate
            {
                Install i = NewInstall(evidence, "legacy");
                MakeLink(i.Shortcut, i.App("1.2.0"), "--startup");
                LoginStartup login = i.As("1.3.0");
                Require(login.Inspect() == LoginTarget.LegacyVersion && login.IsEnabled(), "legacy link of this install must count as enabled");
                login.Enable();
                Require(Same(ReadLink(i.Shortcut).Target, i.Updater), "Enable must migrate the legacy link to the bootstrap");
            });
            test("O-012 a link that belongs to another installation is never changed or deleted", delegate
            {
                Install i = NewInstall(evidence, "foreign"), other = NewInstall(evidence, "other");
                foreach (string target in new[] { other.Updater, other.App("1.3.0") })
                {
                    MakeLink(i.Shortcut, target, "--startup");
                    LoginStartup login = i.As("1.3.0");
                    Require(login.Inspect() == LoginTarget.Foreign && !login.IsEnabled(), "another install's link must be foreign: " + target);
                    Require(!login.Disable() && File.Exists(i.Shortcut), "Disable must keep a foreign link");
                    bool refused = false;
                    try { login.Enable(); } catch (InvalidOperationException) { refused = true; }
                    Require(refused && Same(ReadLink(i.Shortcut).Target, target), "Enable must refuse to overwrite a foreign link");
                }
                MakeLink(i.Shortcut, i.Updater, "--open");
                Require(i.As("1.3.0").Inspect() == LoginTarget.Foreign, "own bootstrap with other arguments is not a login link");
            });
            test("O-012 disabling removes only this install's link and never the updater or audio links", delegate
            {
                Install i = NewInstall(evidence, "disable");
                string update = Path.Combine(i.Startup, "LightTools-Update.lnk"), audio = Path.Combine(i.Startup, "LightAudio.lnk");
                MakeLink(update, i.Updater, "--watch"); MakeLink(audio, i.App("1.3.0"), "--startup");
                LoginStartup login = i.As("1.3.0");
                login.Enable();
                Require(login.Disable() && !File.Exists(i.Shortcut), "own link must be removed");
                Require(File.Exists(update) && File.Exists(audio), "Disable touched the update checker or LightAudio link");
                Require(login.Disable(), "disabling when nothing is enabled succeeds");
                MakeLink(i.Shortcut, i.App("1.2.0"), "--startup");
                Require(login.Disable() && !File.Exists(i.Shortcut), "a legacy link of this install must be removable");
            });
            test("O-012 diagnostics describe the login target and the update check separately", delegate
            {
                Install i = NewInstall(evidence, "describe");
                LoginStartup login = i.As("1.3.0");
                string[] lines = login.DescribeLines();
                Require(lines.Contains("login-start=none") && lines.Contains("update-check=enabled"), "fresh install lines wrong: " + String.Join(";", lines));
                login.Enable();
                File.WriteAllText(Path.Combine(i.Root, "disabled"), "off");
                lines = login.DescribeLines();
                Require(lines.Contains("login-start=bootstrap") && lines.Contains("update-check=paused"), "paused updates must not change the login line: " + String.Join(";", lines));
                MakeLink(i.Shortcut, i.App("1.2.0"), "--startup");
                Require(login.DescribeLines().Contains("login-start=legacy-version"), "legacy link not described");
                string dir = Path.Combine(evidence, "login-describe-portable-" + Guid.NewGuid().ToString("N"));
                string portable = Path.Combine(dir, "LightTools.exe"); Directory.CreateDirectory(dir); File.WriteAllText(portable, "portable");
                LoginStartup alone = new LoginStartup(Path.Combine(dir, "Startup"), portable);
                alone.Enable();
                lines = alone.DescribeLines();
                Require(lines.Contains("login-start=portable") && lines.Contains("update-check=not-installed"), "portable lines wrong: " + String.Join(";", lines));
            });
        }
    }
}
