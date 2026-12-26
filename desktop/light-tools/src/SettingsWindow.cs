using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace LightTools
{
    // 设置窗口的行为。界面布局在 SettingsWindow.Layout.cs。
    internal sealed partial class SettingsWindow : Form
    {
        private readonly LoginStartup registration;
        private readonly IEnumerable<ILightTool> tools;
        internal SettingsWindow(IEnumerable<ILightTool> modules, LoginStartup login)
        {
            tools = modules; registration = login;
            BuildLayout(tools);
            startup.Checked = registration.IsEnabled();
            save.Click += delegate { SaveAll(); };
            SelectPage("general");
        }
        internal void SelectPage(string page) { if (nav.Contains(page)) nav.SelectedKey = page; }
        private void SaveAll()
        {
            try
            {
                if (!api.SaveForHost()) { SelectPage("api"); status.Text = "请检查共享 API 设置。"; return; }
                foreach (ILightTool tool in tools) tool.SaveSettings();
                if (startup.Checked) registration.Enable(); else registration.Disable();
                status.Text = "设置已保存。";
            }
            catch (Exception e) { status.Text = "保存未完成：" + e.Message; }
        }
    }
}
