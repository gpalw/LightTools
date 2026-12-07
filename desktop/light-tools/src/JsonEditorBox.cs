using System;
using System.Windows.Forms;

namespace LightTools
{
    internal sealed class JsonEditorBox : RichTextBox
    {
        internal Action<string> PasteIssue;
        internal void InsertPlain(string text)
        {
            if ((long)TextLength - SelectionLength + text.Length > JsonSpans.MaxCharacters) { if (PasteIssue != null) PasteIssue("粘贴内容超过 2 Mi 个字符上限，原文未被截断或替换。"); return; }
            SelectedText = text;
        }
        private void UserPaste()
        {
            // This is called only by an explicit paste gesture, never by startup or a timer.
            try { if (Clipboard.ContainsText(TextDataFormat.UnicodeText)) InsertPlain(Clipboard.GetText(TextDataFormat.UnicodeText)); }
            catch (Exception) { if (PasteIssue != null) PasteIssue("剪贴板暂时无法读取，请重试。"); }
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V) || keyData == (Keys.Shift | Keys.Insert)) { UserPaste(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x0302) { UserPaste(); return; } base.WndProc(ref m); }
    }
}
