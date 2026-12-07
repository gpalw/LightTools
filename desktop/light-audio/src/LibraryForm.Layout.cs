using System.Drawing;
using System.Windows.Forms;
using LightUi;

namespace LightAudio
{
    // 录音列表的界面：顶部操作栏、片段列表、底部状态。只放布局与外观。
    internal sealed partial class LibraryForm
    {
        private ListView list;
        private Label status;
        private Button record, playClip, stopClip, rename, saveAs, openFolder;

        private void BuildLayout()
        {
            Name = "AudioLibrary"; Text = "轻录音 · 声音片段"; Kit.Window(this, new Size(800, 520)); MinimumSize = Theme.S(680, 400);

            FlowLayoutPanel actions = Kit.Toolbar(); actions.Padding = Theme.S(16, 12, 12, 8);
            record = Ui.Button(actions, "ToggleRecording", "● 开始录音 · Alt+V", ButtonKind.Primary); record.Margin = Theme.S(0, 0, 18, 0);
            playClip = Ui.Button(actions, "PlayClip", "▶ 试听", ButtonKind.Secondary);
            stopClip = Ui.Button(actions, "StopPlayback", "停止试听", ButtonKind.Secondary);
            rename = Ui.Button(actions, "RenameClip", "重命名", ButtonKind.Subtle);
            saveAs = Ui.Button(actions, "SaveClipAs", "另存为…", ButtonKind.Subtle);
            openFolder = Ui.Button(actions, "OpenAudioFolder", "打开文件夹", ButtonKind.Subtle);

            list = new ListView { Name = "AudioClips", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
            list.Columns.Add("声音片段", Theme.S(280)); list.Columns.Add("时长", Theme.S(90)); list.Columns.Add("大小", Theme.S(100)); list.Columns.Add("时间", Theme.S(170));
            Kit.List(list);
            UiCard card = new UiCard { Dock = DockStyle.Fill, Padding = Theme.S(4, 4, 4, 4) }; card.Controls.Add(list);
            Panel work = new Panel { Dock = DockStyle.Fill, Padding = Theme.S(14, 12, 14, 12) }; work.Controls.Add(card);

            status = new UiStatus { Name = "RecorderStatus", Dock = DockStyle.Bottom, Height = Theme.S(56), TextAlign = ContentAlignment.MiddleLeft, Text = "Alt+V 开始，再按一次停止并保存。\n来源：仅系统播放声音；本工具不采集麦克风。" };
            Controls.Add(work); Controls.Add(Kit.Divider(DockStyle.Top)); Controls.Add(actions); Controls.Add(status);
        }
        // 录音中时，录音按钮变成红色“停止”。
        private void ShowRecording(bool recording) { ((UiButton)record).Kind = recording ? ButtonKind.Danger : ButtonKind.Primary; }

        private Form RenameDialog()
        {
            Form dialog = new Form { Text = "重命名声音片段", FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false };
            Kit.Window(dialog, new Size(400, 128)); dialog.StartPosition = FormStartPosition.CenterParent; return dialog;
        }
        private static Button RenameDialogControls(Form dialog, TextBox title)
        {
            UiField field = new UiField(title) { Location = new Point(Theme.S(18), Theme.S(18)), Width = Theme.S(364) };
            UiButton save = new UiButton(ButtonKind.Primary) { Text = "保存", Location = new Point(Theme.S(284), Theme.S(76)), Size = Theme.S(98, 34), DialogResult = DialogResult.OK };
            dialog.Controls.AddRange(new Control[] { field, save }); dialog.AcceptButton = save; return save;
        }
    }
}
