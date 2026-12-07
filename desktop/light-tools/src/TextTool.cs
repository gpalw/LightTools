using System;
using System.Windows.Forms;

namespace LightTools
{
    internal sealed class TextTool : ILightTool
    {
        private readonly DemandSession<IWindowSession> session;
        internal bool Loaded { get { return session.Current != null; } }
        internal TextTool(Func<IWindowSession> create) { session = new DemandSession<IWindowSession>(create); }
        internal void Open() { if (!Loaded) session.Get().SessionClosed += OnClosed; session.Current.Open(); }
        private void OnClosed() { if (Loaded) session.Current.SessionClosed -= OnClosed; session.Release(); }
        internal void CancelWork() { if (Loaded) session.Current.Cancel(); }
        public string Id { get { return "text"; } }
        public string Name { get { return "轻文本"; } }
        public string Shortcut { get { return "JSON / Base64"; } }
        public string Description { get { return "JSON 树与精准定位、格式化、校验及 UTF-8 Base64 互转"; } }
        public ToolAction[] Actions { get { return new[] { new ToolAction("打开 JSON / Base64…", Open) }; } }
        public Control CreateSettings()
        {
            FlowLayoutPanel p = Shell.Column();
            p.Controls.Add(Shell.Section("JSON"));
            p.Controls.Add(Shell.Note("格式化、压缩、校验并定位错误。树节点按解析出的原文范围定位，数字保留原文。"));
            p.Controls.Add(Shell.Note("树每页 200 项按需展开；编辑器按可见区域着色，并显示行列位置。"));
            p.Controls.Add(Shell.Section("Base64"));
            p.Controls.Add(Shell.Note("UTF-8 文本与标准 Base64 互转。Base64 是编码，不是加密；解码结果只作为文本显示。"));
            p.Controls.Add(Shell.Section("限制"));
            p.Controls.Add(Shell.Note("最多 2 Mi 个 UTF-16 字符、50000 个节点、128 层嵌套。"));
            p.Controls.Add(Shell.Callout("只在主动打开时加载。默认离线，不上传，不保存输入，也不读取剪贴板历史。")); return p;
        }
        public void SaveSettings() { }
        public void Dispose() { if (Loaded) session.Current.SessionClosed -= OnClosed; session.Dispose(); }
    }
}
