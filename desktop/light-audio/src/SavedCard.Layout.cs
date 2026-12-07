using System.Drawing;
using System.Windows.Forms;
using LightUi;

namespace LightAudio
{
    // 录音保存提示卡的界面。只放布局。
    internal sealed partial class SavedCard
    {
        private Label heading, detail;
        private Button play, listButton;

        private void BuildLayout()
        {
            Text = "轻录音 · 已截取声音"; Name = "AudioSavedCard"; FormBorderStyle = FormBorderStyle.FixedToolWindow; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true;
            AutoScaleMode = AutoScaleMode.None; ClientSize = Theme.S(340, 150); BackColor = Theme.Surface; Font = Theme.Body;
            int pad = Theme.S(18), width = ClientSize.Width - pad * 2;
            heading = new Label { Name = "SavedHeading", Location = new Point(pad, Theme.S(14)), Size = new Size(width, Theme.S(28)), Font = Theme.Heading, ForeColor = Theme.AccentText };
            detail = new Label { Location = new Point(pad, Theme.S(46)), Size = new Size(width, Theme.S(44)), ForeColor = Theme.TextMuted };
            FlowLayoutPanel buttons = new FlowLayoutPanel { Location = new Point(pad, ClientSize.Height - Theme.S(52)), Size = new Size(width, Theme.S(38)), WrapContents = false };
            play = Ui.Button(buttons, "ListenSavedAudio", "▶ 试听", ButtonKind.Primary);
            listButton = Ui.Button(buttons, "OpenAudioList", "录音列表", ButtonKind.Secondary);
            Controls.AddRange(new Control[] { heading, detail, buttons });
        }
    }
}
