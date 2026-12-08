using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LightTools
{
    internal static class HostTests
    {
        private sealed class FixtureTool : ILightTool
        {
            public string Id {get{return "fixture";}} public string Name {get{return "扩展工具";}} public string Shortcut {get{return "Alt+X";}} public string Description {get{return "测试模块";}}
            public ToolAction[] Actions {get{return new[]{new ToolAction("运行",delegate{})};}}
            public Control CreateSettings(){return Shell.Column();}public void SaveSettings(){}public void Dispose(){}
        }
        private static Color IconDot(Icon icon)
        {
            using (Bitmap bitmap = icon.ToBitmap())
                return bitmap.GetPixel(bitmap.Width * 5 / 8, bitmap.Height * 3 / 8);
        }
        internal static int Run(string root, bool textOnly = false)
        {
            Directory.CreateDirectory(root);List<string> report=new List<string>();int failures=0;
            Action<string,Action> test=delegate(string label,Action body){File.AppendAllText(Path.Combine(root,"progress.txt"),"START "+label+Environment.NewLine);try{body();report.Add("PASS "+label);}catch(Exception e){failures++;report.Add("FAIL "+label+": "+e);}File.AppendAllText(Path.Combine(root,"progress.txt"),"DONE "+label+Environment.NewLine);};
            if (textOnly) { TextTests.Run(test, root); report.Add("Result: "+(failures==0?"PASS":"FAIL")+"; failures="+failures);File.WriteAllLines(Path.Combine(root,"host.txt"),report.ToArray());return failures==0?0:1; }
            test("all screenshot regressions",delegate{if(LightCapture.SelfTests.Run(new[]{"--self-test",Path.Combine(root,"capture.txt")})!=0)throw new Exception("see capture.txt");});
            test("all audio regressions",delegate{if(LightAudio.Tests.Run(Path.Combine(root,"audio"))!=0)throw new Exception("see audio/self-test.txt");});
            test("shared API migration preserves ciphertext and existing shared preferences",delegate
            {
                string old=Path.Combine(root,"legacy","api.json"),shared=Path.Combine(root,"shared","api.json");
                LightCapture.AiSettingsStore store=new LightCapture.AiSettingsStore(old);store.Save(new LightCapture.AiSettings{ApiKey="fixture-never-real",Enabled=true});
                Program.MigrateApi(old,shared);if(File.ReadAllText(old)!=File.ReadAllText(shared))throw new Exception("ciphertext changed");
                LightCapture.AiSettingsStore target=new LightCapture.AiSettingsStore(shared);if(target.Load().ApiKey!="fixture-never-real")throw new Exception("DPAPI migration failed");
                target.Save(new LightCapture.AiSettings{Model="fixture-model"});Program.MigrateApi(old,shared);if(target.Load().Model!="fixture-model")throw new Exception("shared settings overwritten");
            });
            test("fresh installation without legacy API remains optional",delegate{string file=Path.Combine(root,"missing","new.json");Program.MigrateApi(Path.Combine(root,"none"),file);if(File.Exists(file))throw new Exception("unexpected file");});
            test("one startup shortcut validates exact executable and arguments",delegate{LightAudio.StartupRegistration startup=new LightAudio.StartupRegistration(Path.Combine(root,"Startup"),"LightTools","轻工具");startup.Enable(Application.ExecutablePath);if(!startup.IsEnabled(Application.ExecutablePath))throw new Exception("bad target");if(Path.GetFileName(startup.ShortcutPath)!="LightTools.lnk")throw new Exception("bad name");startup.Disable();if(startup.IsEnabled(Application.ExecutablePath))throw new Exception("not removed");});
            test("extensible tray catalog has at most two levels",delegate{using(ContextMenuStrip m=Host.BuildMenu(new ILightTool[]{new FixtureTool(),new FixtureTool()},delegate{},delegate{})){if(m.Items.Count!=5)throw new Exception("missing module");foreach(ToolStripItem item in m.Items){ToolStripMenuItem group=item as ToolStripMenuItem;if(group!=null)foreach(ToolStripItem child in group.DropDownItems)if(child is ToolStripMenuItem&&((ToolStripMenuItem)child).DropDownItems.Count!=0)throw new Exception("third level");}}});
            test("legacy CLI actions route to correct modules",delegate{if(Program.Route(new[]{"--capture"})!=1||Program.Route(new[]{"--history"})!=2||Program.Route(new[]{"--toggle"})!=3||Program.Route(new[]{"--audio"})!=4||Program.Route(new[]{"--ai-settings"})!=5||Program.Route(new[]{"--quit"})!=9)throw new Exception("route mismatch");});
            test("home displays VERSION while the assembly reports VERSION plus Git commit", delegate
            {
                if (Application.ProductVersion != ProductInfo.Version + "+" + ProductInfo.Commit) throw new Exception("assembly product version mismatch");
                using (var home = new HomeWindow(new[] { new FixtureTool() }, delegate { }))
                    if (!home.Controls.OfType<Label>().Any(label => label.Text.EndsWith(" · v" + ProductInfo.Version, StringComparison.Ordinal)))
                        throw new Exception("home display version mismatch");
            });
            test("Windows extracts the suite icon from all three EXEs and the tray indicator changes colour", delegate
            {
                Color mint = Color.FromArgb(0x31, 0xD6, 0x9D);
                Color red = Color.FromArgb(0xFF, 0x59, 0x67);
                foreach (string name in new[] { "LightTools.exe", "LightCapture.exe", "LightAudio.exe" })
                {
                    string target = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), name);
                    using (Icon icon = Icon.ExtractAssociatedIcon(target))
                        if (icon == null || IconDot(icon).ToArgb() != mint.ToArgb()) throw new Exception("Missing executable brand icon: " + name);
                }
                using (Icon idle = LightUi.AppIcons.Load(false, new Size(16, 16)))
                using (Icon recording = LightUi.AppIcons.Load(true, new Size(16, 16)))
                using (var home = new HomeWindow(new[] { new FixtureTool() }, delegate { }))
                {
                    if (idle == null || recording == null || IconDot(idle).ToArgb() != mint.ToArgb() ||
                        IconDot(recording).ToArgb() != red.ToArgb() || IconDot(home.Icon).ToArgb() != mint.ToArgb())
                        throw new Exception("Missing application, window or recording icon");
                }
            });
            string previous=LightCapture.AiSettingsStore.SharedPath;
            try
            {
                LightCapture.AiSettingsStore.SharedPath=Path.Combine(root,"ui","api.json");
                test("embedded API save keeps central settings open",delegate{using(LightCapture.AiSettingsForm form=new LightCapture.AiSettingsForm(LightCapture.AiSettingsStore.CurrentUser(),null,true)){form.TopLevel=false;form.CreateControl();if(!form.SaveForHost()||form.IsDisposed)throw new Exception("save closed editor");if(!File.Exists(LightCapture.AiSettingsStore.SharedPath))throw new Exception("wrong settings path");}});
                test("central settings renders and selects the shared API tab",delegate{using(SettingsWindow window=new SettingsWindow(new[]{new FixtureTool()},new LightAudio.StartupRegistration(Path.Combine(root,"ui-startup"),"LightTools","轻工具"))){window.SelectPage("api");window.Show();Application.DoEvents();using(Bitmap bitmap=new Bitmap(window.Width,window.Height)){window.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"settings-api.png"));}window.SelectPage("general");using(Bitmap bitmap=new Bitmap(window.Width,window.Height)){window.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"settings-general.png"));}window.Close();}});
            }
            finally{LightCapture.AiSettingsStore.SharedPath=previous;}
            DemandAndConversionTests.Run(test, root);
            TextTests.Run(test, root);
            DiagnosticsTests.Run(test, root);
            report.Add("Result: "+(failures==0?"PASS":"FAIL")+"; failures="+failures);File.WriteAllLines(Path.Combine(root,"host.txt"),report.ToArray());return failures==0?0:1;
        }
    }
}
