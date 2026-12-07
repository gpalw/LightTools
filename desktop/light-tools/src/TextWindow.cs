using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LightTools
{
    internal sealed class TextWindow : Form, IWindowSession
    {
        private sealed class Page { internal JsonNode Parent; internal int Offset; }
        [StructLayout(LayoutKind.Sequential)] private struct ScrollPoint { internal int X, Y; }
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, ref ScrollPoint point);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);
        internal const int PageSize = 200;
        private readonly RichTextBox editor;
        private readonly TreeView tree;
        private readonly Label position, status;
        private readonly System.Windows.Forms.Timer debounce, colour, flash;
        private readonly TextBox baseInput, baseOutput;
        private readonly Button format, compact, validate;
        private JsonSpans document;
        private CancellationTokenSource pending;
        private int version, parsedVersion = -1, colourIndex, colourEnd, flashStart, flashLength, flashVersion;
        private bool styling, closed;
        public event Action SessionClosed;
        internal JsonSpans Document { get { return document; } }
        internal RichTextBox Editor { get { return editor; } }
        internal TreeView Tree { get { return tree; } }
        internal TextWindow()
        {
            Name = "TextWindow"; Text = "轻文本 · JSON / Base64"; ClientSize = new Size(1060, 720); MinimumSize = new Size(780, 520); Shell.Style(this);
            TabControl tabs = new TabControl { Dock = DockStyle.Fill }; Controls.Add(tabs);
            TabPage json = new TabPage("JSON") { BackColor = BackColor }, b64 = new TabPage("Base64 · UTF-8") { BackColor = BackColor }; tabs.TabPages.Add(json); tabs.TabPages.Add(b64);
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 55, Padding = new Padding(10, 4, 0, 0), WrapContents = false, AutoScroll = true };
            actions.Controls.Add(Shell.Button("打开 UTF-8 JSON…", OpenFile));
            format = Shell.Button("格式化", async delegate { await Reformat(false); }); compact = Shell.Button("压缩", async delegate { await Reformat(true); }); validate = Shell.Button("校验 / 定位错误", async delegate { await ParseNow(); });
            actions.Controls.Add(format); actions.Controls.Add(compact); actions.Controls.Add(validate); actions.Controls.Add(Shell.Button("复制 JSON 路径", CopyPointer));
            status = new Label { Name = "JsonStatus", Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(10, 5, 0, 0), Text = "粘贴或打开 JSON。默认离线，不自动读取剪贴板，也不保存输入。" };
            SplitContainer split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(1000, 600), SplitterDistance = 280, FixedPanel = FixedPanel.Panel1 };
            tree = new TreeView { Name = "JsonTree", Dock = DockStyle.Fill, HideSelection = false, Font = new Font("Microsoft YaHei UI", 9) };
            editor = new JsonEditorBox { Name = "JsonEditor", Dock = DockStyle.Fill, Font = new Font("Consolas", 11), WordWrap = true, DetectUrls = false, AcceptsTab = true, MaxLength = JsonSpans.MaxCharacters, BackColor = Color.White, ForeColor = Color.FromArgb(30, 45, 62), HideSelection = false, BorderStyle = BorderStyle.None, LanguageOption = RichTextBoxLanguageOptions.UIFonts };
            ((JsonEditorBox)editor).PasteIssue = delegate(string message) { status.Text = message; };
            position = new Label { Name = "JsonPosition", Dock = DockStyle.Bottom, Height = 27, Padding = new Padding(6, 3, 0, 0), Text = "第 1 行，第 1 列" };
            split.Panel1.Controls.Add(tree); split.Panel2.Controls.Add(editor); split.Panel2.Controls.Add(position); json.Controls.Add(split); json.Controls.Add(status); json.Controls.Add(actions);
            debounce = new System.Windows.Forms.Timer { Interval = 300 }; debounce.Tick += async delegate { debounce.Stop(); await ParseNow(); };
            colour = new System.Windows.Forms.Timer { Interval = 16 }; colour.Tick += delegate { ColourBatch(); };
            flash = new System.Windows.Forms.Timer { Interval = 900 }; flash.Tick += delegate { ClearFlash(); };
            editor.TextChanged += delegate { if (!styling) Edited(); }; editor.SelectionChanged += delegate { if (!styling) UpdatePosition(); };
            editor.VScroll += delegate { ScheduleColour(); }; editor.HScroll += delegate { ScheduleColour(); };
            tree.BeforeExpand += delegate(object sender, TreeViewCancelEventArgs e) { Expand(e.Node); };
            tree.AfterSelect += delegate(object sender, TreeViewEventArgs e) { JsonNode node = e.Node == null ? null : e.Node.Tag as JsonNode; if (node != null) Navigate(node); };
            TableLayoutPanel baseLayout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 4 };
            baseLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45)); baseLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50)); baseLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50)); baseLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            baseLayout.Controls.Add(Shell.Note("UTF-8 文本与标准 Base64 互转。编码不是加密；不会执行解码结果。"), 0, 0);
            baseInput = new TextBox { Name = "Base64Input", Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both, WordWrap = false, Font = editor.Font, MaxLength = 4 * JsonSpans.MaxCharacters };
            baseOutput = new TextBox { Name = "Base64Output", Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both, WordWrap = false, ReadOnly = true, Font = editor.Font };
            FlowLayoutPanel baseActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            baseActions.Controls.Add(Shell.Button("UTF-8 编码为 Base64", delegate { Base64(true); })); baseActions.Controls.Add(Shell.Button("Base64 解码为 UTF-8", delegate { Base64(false); }));
            baseActions.Controls.Add(Shell.Button("复制结果", delegate { Copy(baseOutput.Text); }));
            baseLayout.Controls.Add(baseInput, 0, 1); baseLayout.Controls.Add(baseActions, 0, 2); baseLayout.Controls.Add(baseOutput, 0, 3); b64.Controls.Add(baseLayout);
            FormClosed += delegate { if (SessionClosed != null) SessionClosed(); };
        }
        private void Edited()
        {
            version++; parsedVersion = -1; document = null; if (pending != null) pending.Cancel(); colour.Stop(); flash.Stop(); tree.Nodes.Clear(); status.Text = editor.TextLength == 0 ? "粘贴或打开 JSON。" : "文本已修改，正在等待重新校验…"; debounce.Stop(); debounce.Start(); UpdatePosition();
        }
        private void UpdatePosition()
        {
            int at = editor.SelectionStart, line, column;
            if (document != null && parsedVersion == version) document.Location(at, out line, out column);
            else { int visual = editor.GetLineFromCharIndex(at); line = visual + 1; column = at - Math.Max(0, editor.GetFirstCharIndexFromLine(visual)) + 1; }
            position.Text = (document == null ? "显示第 " : "第 ") + line + " 行，第 " + column + " 列 · UTF-16 位置 " + at + " · 选中 " + editor.SelectionLength + " 字符";
        }
        private async Task<JsonSpans> ParseNow()
        {
            debounce.Stop(); if (pending != null) pending.Cancel();
            string snapshot = editor.Text; int revision = version; CancellationTokenSource token = new CancellationTokenSource(); pending = token;
            if (snapshot.Length == 0) { pending = null; token.Dispose(); return null; }
            status.Text = "正在校验 JSON…";
            try
            {
                JsonSpans result = await Task.Run(delegate { return JsonSpans.Parse(snapshot, token.Token); }, token.Token);
                if (closed || revision != version) return null;
                Apply(result, revision); return result;
            }
            catch (OperationCanceledException) { return null; }
            catch (JsonProblem e) { if (!closed && revision == version) { document = null; parsedVersion = -1; tree.Nodes.Clear(); status.Text = e.Description; Highlight(e.Offset, e.Offset < editor.TextLength ? 1 : 0); } return null; }
            catch (Exception) { if (!closed && revision == version) status.Text = "文本无法处理，请缩小内容后重试。"; return null; }
            finally { if (pending == token) pending = null; token.Dispose(); }
        }
        private void Apply(JsonSpans parsed, int revision)
        {
            document = parsed; parsedVersion = revision; tree.BeginUpdate();
            try { tree.Nodes.Clear(); TreeNode root = Node(parsed.Root); tree.Nodes.Add(root); root.Expand(); }
            finally { tree.EndUpdate(); }
            status.Text = "JSON 校验通过 · 树按需展开（每页 200 项） · 数字原文保留"; ScheduleColour(); UpdatePosition();
        }
        private static string Label(JsonNode node)
        {
            string key = node.Parent == null ? "$" : node.Parent.Kind == JsonKind.Array ? "[" + node.Index + "]" : node.Key;
            key = key.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t"); if (key.Length > 64) key = key.Substring(0, 64) + "…";
            if (node.Kind == JsonKind.Array || node.Kind == JsonKind.Object) return key + (node.Kind == JsonKind.Array ? " [" : " {") + node.Children.Count + " 项" + (node.Kind == JsonKind.Array ? "]" : "}");
            int size = Math.Min(node.Length, 64); return key + ": " + node.Document.Text.Substring(node.Start, size) + (size < node.Length ? "…" : "");
        }
        private TreeNode Node(JsonNode value) { TreeNode n = new TreeNode(Label(value)) { Tag = value }; if (value.Children.Count != 0) n.Nodes.Add(new TreeNode("展开…")); return n; }
        private void Expand(TreeNode treeNode)
        {
            Page page = treeNode.Tag as Page; JsonNode node = treeNode.Tag as JsonNode;
            if (page == null && (node == null || treeNode.Nodes.Count != 1 || treeNode.Nodes[0].Tag != null)) return;
            if (page != null && (treeNode.Nodes.Count != 1 || treeNode.Nodes[0].Tag != null)) return;
            JsonNode parent = page == null ? node : page.Parent; int offset = page == null ? 0 : page.Offset;
            if (parent.Document != document || parsedVersion != version) return;
            tree.BeginUpdate();
            try
            {
                treeNode.Nodes.Clear(); int end = Math.Min(offset + PageSize, parent.Children.Count);
                for (int i = offset; i < end; i++) treeNode.Nodes.Add(Node(parent.Children[i]));
                if (end < parent.Children.Count) { TreeNode next = new TreeNode("更多项（从 " + end + " 开始）…") { Tag = new Page { Parent = parent, Offset = end } }; next.Nodes.Add(new TreeNode("展开…")); treeNode.Nodes.Add(next); }
            }
            finally { tree.EndUpdate(); }
        }
        internal bool Navigate(JsonNode node)
        {
            if (node == null || node.Document != document || parsedVersion != version || node.Start < 0 || node.Start + node.Length > editor.TextLength) return false;
            Highlight(node.Start, node.Length); int line, column; document.Location(node.Start, out line, out column);
            status.Text = "已定位：" + (node.Pointer() == "" ? "根" : node.Pointer()) + " · 第 " + line + " 行，第 " + column + " 列"; return true;
        }
        private void Highlight(int start, int length)
        {
            ClearFlash(); start = Math.Max(0, Math.Min(start, editor.TextLength)); length = Math.Min(length, editor.TextLength - start);
            Style(delegate { editor.Select(start, 0); editor.ScrollToCaret(); ScrollPoint scroll = CaptureScroll(); editor.Select(start, length); editor.SelectionBackColor = Color.FromArgb(255, 235, 165); Restore(scroll); });
            flashStart = start; flashLength = length; flashVersion = version; flash.Start(); UpdatePosition();
        }
        private void ClearFlash()
        {
            flash.Stop(); if (flashLength == 0 || flashVersion != version) { flashLength = 0; return; }
            Style(delegate { int start = editor.SelectionStart, length = editor.SelectionLength; ScrollPoint scroll = CaptureScroll(); editor.Select(flashStart, flashLength); editor.SelectionBackColor = Color.White; editor.Select(start, length); Restore(scroll); }); flashLength = 0;
        }
        private void CopyPointer()
        {
            JsonNode node = tree.SelectedNode == null ? null : tree.SelectedNode.Tag as JsonNode;
            if (node == null || node.Document != document || parsedVersion != version) { status.Text = "请先校验 JSON 并选择树节点。"; return; }
            Copy(node.Pointer()); bool duplicate = false;
            for (JsonNode at = node; at.Parent != null; at = at.Parent) if (at.Parent.Kind == JsonKind.Object && at.Parent.Children.Count(n => n.Key == at.Key) > 1) duplicate = true;
            status.Text = duplicate ? "已复制 JSON Pointer；对象有重复键，路径不能唯一定位，树节点仍按各自原文定位。" : "已复制 JSON Pointer：" + (node.Pointer() == "" ? "（根的空指针）" : node.Pointer());
        }
        private async Task Reformat(bool minify)
        {
            format.Enabled = compact.Enabled = validate.Enabled = false;
            try
            {
                JsonSpans parsed = await ParseNow(); if (parsed == null || closed) return; int revision = version;
                string result = await Task.Run(delegate { return parsed.Format(minify); }); if (closed || revision != version) return;
                editor.Text = result; await ParseNow();
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { if (!closed) status.Text = e is InvalidOperationException ? e.Message : "格式化未完成，原文已保留。"; }
            finally { if (!closed) format.Enabled = compact.Enabled = validate.Enabled = true; }
        }
        internal static string ReadUtf8(string path)
        {
            using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (input.Length > 4L * JsonSpans.MaxCharacters) throw new InvalidOperationException("文件过大，最多支持 8 MiB 的 UTF-8 文件。");
                byte[] bytes = new byte[(int)input.Length]; int count = 0; while (count < bytes.Length) { int read = input.Read(bytes, count, bytes.Length - count); if (read == 0) throw new IOException("文件不完整。"); count += read; }
                int bom = bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191 ? 3 : 0;
                string text; try { text = new UTF8Encoding(false, true).GetString(bytes, bom, bytes.Length - bom); } catch (DecoderFallbackException) { throw new InvalidOperationException("文件不是有效的 UTF-8 文本，请以 UTF-8 导出后重试。"); }
                if (text.Length > JsonSpans.MaxCharacters) throw new InvalidOperationException("文本超过 2 Mi 个 UTF-16 字符上限。"); return text;
            }
        }
        private void OpenFile() { using (OpenFileDialog dialog = new OpenFileDialog { Filter = "JSON / 文本|*.json;*.txt|所有文件|*.*" }) if (dialog.ShowDialog(this) == DialogResult.OK) try { editor.Text = ReadUtf8(dialog.FileName); } catch (Exception e) { status.Text = e is InvalidOperationException ? e.Message : "文件无法读取；现有文本已保留。"; } }
        private void Base64(bool encode) { try { baseOutput.Text = encode ? TextBase64.Encode(baseInput.Text) : TextBase64.Decode(baseInput.Text); } catch (InvalidOperationException e) { baseOutput.Text = ""; MessageBox.Show(this, e.Message, "Base64 UTF-8"); } }
        private void Copy(string text) { try { Clipboard.SetDataObject(text, true, 4, 50); } catch (Exception) { status.Text = "复制失败，请选择文本后按 Ctrl+C 重试。"; } }
        private ScrollPoint CaptureScroll() { ScrollPoint p = new ScrollPoint(); SendMessage(editor.Handle, 0x04dd, IntPtr.Zero, ref p); return p; }
        private void Restore(ScrollPoint p) { SendMessage(editor.Handle, 0x04de, IntPtr.Zero, ref p); }
        private void Style(Action action)
        {
            bool redraw = editor.IsHandleCreated && editor.Visible; styling = true;
            if (redraw) SendMessage(editor.Handle, 0x000b, IntPtr.Zero, IntPtr.Zero);
            try { action(); }
            finally { if (redraw && !editor.IsDisposed) { SendMessage(editor.Handle, 0x000b, new IntPtr(1), IntPtr.Zero); editor.Invalidate(); } styling = false; }
        }
        private void ScheduleColour()
        {
            if (styling || closed || document == null || parsedVersion != version || !editor.IsHandleCreated) return;
            int top = editor.GetCharIndexFromPosition(new Point(1, 1)); int bottom = editor.GetCharIndexFromPosition(new Point(Math.Max(1, editor.ClientSize.Width - 2), Math.Max(1, editor.ClientSize.Height - 2)));
            colourEnd = Math.Min(editor.TextLength, Math.Min(Math.Max(top, bottom) + 256, top + 10000));
            int low = 0, high = document.Tokens.Count;
            while (low < high) { int mid = (low + high) / 2; if (document.Tokens[mid].Start + document.Tokens[mid].Length < top) low = mid + 1; else high = mid; }
            colourIndex = low; colour.Start();
        }
        private void ColourBatch()
        {
            if (document == null || parsedVersion != version || closed) { colour.Stop(); return; }
            int start = editor.SelectionStart, length = editor.SelectionLength; ScrollPoint scroll = CaptureScroll(); Stopwatch time = Stopwatch.StartNew();
            Style(delegate
            {
                int processed = 0;
                while (colourIndex < document.Tokens.Count && document.Tokens[colourIndex].Start <= colourEnd && processed++ < 96 && time.ElapsedMilliseconds < 5)
                {
                    JsonToken t = document.Tokens[colourIndex++];
                    Color ink = t.Ink == JsonInk.Key ? Color.FromArgb(0, 90, 165) : t.Ink == JsonInk.String ? Color.FromArgb(25, 125, 70) : t.Ink == JsonInk.Number ? Color.FromArgb(166, 75, 12) : t.Ink == JsonInk.Boolean ? Color.FromArgb(125, 50, 160) : t.Ink == JsonInk.Null ? Color.Gray : Color.FromArgb(30, 45, 62);
                    editor.Select(t.Start, t.Length); editor.SelectionColor = ink;
                    if (flashLength == 0 || flashVersion != version || t.Start + t.Length <= flashStart || t.Start >= flashStart + flashLength) editor.SelectionBackColor = Color.White;
                }
                editor.Select(start, length); Restore(scroll);
            });
            if (colourIndex >= document.Tokens.Count || document.Tokens[colourIndex].Start > colourEnd) colour.Stop();
        }
        // Exercises the same display-text/span binding without asynchronous timing in UI regression tests.
        internal void SetAndParseForTest(string text) { editor.Text = text; debounce.Stop(); if (pending != null) pending.Cancel(); Apply(JsonSpans.Parse(editor.Text, CancellationToken.None), version); }
        public void Open() { Host.Reveal(this); }
        public void Cancel() { if (pending != null) pending.Cancel(); }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !closed) { closed = true; if (pending != null) pending.Cancel(); if (debounce != null) debounce.Dispose(); if (colour != null) colour.Dispose(); if (flash != null) flash.Dispose(); document = null; }
            base.Dispose(disposing);
        }
    }
}
