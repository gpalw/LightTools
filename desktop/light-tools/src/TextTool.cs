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
            FlowLayoutPanel p = Shell.Column(); p.Controls.Add(Shell.Note("只在主动打开时加载；默认离线，不上传，不保存输入或读取剪贴板历史。\nJSON 数字保留原文，树节点按解析产生的文本范围定位。\n上限：2 Mi 个 UTF-16 字符、50000 节点、128 层。"));
            p.Controls.Add(Shell.Note("树每页 200 项，按需展开；编辑器显示行列位置并按可见区域着色。\nBase64 是编码，不是加密；解码结果只作为 UTF-8 文本显示。")); return p;
        }
        public void SaveSettings() { }
        public void Dispose() { if (Loaded) session.Current.SessionClosed -= OnClosed; session.Dispose(); }
    }
}
