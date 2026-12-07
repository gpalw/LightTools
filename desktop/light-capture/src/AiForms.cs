using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LightCapture
{
    internal static class AiUi
    {
        internal static Action SettingsRequested;
        internal static readonly Color Background = Color.FromArgb(242, 246, 250);
        internal static readonly Color Ink = Color.FromArgb(30, 45, 62);
        internal static Button Button(string name, string text, EventHandler click)
        {
            Button button = new Button { Name = name, Text = text, AutoSize = true, Height = 34, Padding = new Padding(7, 2, 7, 2), Margin = new Padding(0, 0, 8, 0), FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Ink };
            button.FlatAppearance.BorderColor = Color.FromArgb(204, 214, 224); button.Click += click; return button;
        }
        internal static TextBox Editor(string name)
        { return new TextBox { Name = name, Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, AcceptsReturn = true, WordWrap = true, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Microsoft YaHei UI", 10), BackColor = Color.White }; }
        internal static void Copy(IWin32Window owner, string text)
        {
            if (String.IsNullOrWhiteSpace(text)) return;
            try { Clipboard.SetDataObject(text, true, 6, 80); }
            catch (Exception) { MessageBox.Show(owner, "剪贴板暂时不可用，请选择文字后按 Ctrl+C 重试。", "轻截图"); }
        }
    }

    internal sealed class AiSettingsForm : Form
    {
        private readonly AiSettingsStore store;
        private readonly CheckBox enabled;
        private readonly TextBox key;
        private readonly ComboBox language, model;
        private readonly Label status;
        private readonly Button test, save, cancelTest, refreshModels;
        private readonly Func<AiClient> createClient;
        private CancellationTokenSource pending;
        private readonly bool embedded;
        internal AiSettingsForm(AiSettingsStore settingsStore, Func<AiClient> clientFactory = null, bool embedInSettings = false)
        {
            embedded = embedInSettings;
            store = settingsStore; createClient = clientFactory ?? delegate { return new AiClient(); }; AiSettings value; string loadError = null;
            try { value = store.Load(); } catch (InvalidOperationException e) { value = new AiSettings(); loadError = e.Message; }
            Text = embedded ? "共享 API" : "轻截图 · AI 设置"; Name = "AiSettingsWindow"; StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font; Font = new Font("Microsoft YaHei UI", 10); ClientSize = new Size(700, 550); MinimumSize = Size;
            BackColor = AiUi.Background; ForeColor = AiUi.Ink;
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22), ColumnCount = 2, RowCount = 9 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108)); layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 42, 38, 45, 45, 45, 96, 52, 40, 60 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            Label title = new Label { Text = embedded ? "轻工具共用一份 OpenAI API 配置" : "用自己的 OpenAI 额度提取文字、翻译截图", Dock = DockStyle.Fill, Font = new Font(Font, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
            layout.Controls.Add(title, 0, 0); layout.SetColumnSpan(title, 2);
            enabled = new CheckBox { Name = "AiEnabled", Text = "启用 AI 功能", Checked = value.Enabled, AutoSize = true, Anchor = AnchorStyles.Left };
            layout.Controls.Add(enabled, 1, 1);
            AddLabel(layout, "服务地址", 2); layout.Controls.Add(new TextBox { Text = AiSettings.BaseUrl, ReadOnly = true, Dock = DockStyle.Top, TabStop = false }, 1, 2);
            AddLabel(layout, "API Key", 3); key = new TextBox { Name = "ApiKey", Text = value.ApiKey, UseSystemPasswordChar = true, MaxLength = 512, Dock = DockStyle.Top }; layout.Controls.Add(key, 1, 3);
            AddLabel(layout, "模型", 4);
            TableLayoutPanel modelRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = 37, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            modelRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); modelRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            model = new ComboBox { Name = "AiModel", MaxLength = 128, Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDown, DropDownWidth = 470, MaxDropDownItems = 12, IntegralHeight = false };
            model.Items.Add(value.Model); model.SelectedIndex = 0;
            refreshModels = AiUi.Button("RefreshAiModels", "刷新模型", async delegate { await RefreshModelsAsync(); }); refreshModels.Dock = DockStyle.Top; refreshModels.Margin = new Padding(8, 0, 0, 0);
            modelRow.Controls.Add(model, 0, 0); modelRow.Controls.Add(refreshModels, 1, 0); layout.Controls.Add(modelRow, 1, 4);
            Label note = new Label { Text = "填入密钥后点“刷新模型”，再从下拉列表选择，也可直接输入名称。\n列表仅表示账号可见，能否识字请点“测试识图”确认，会消耗少量额度。\n密钥在本机加密；仅在主动操作时上传图片或文字，测试使用内置图片。", Dock = DockStyle.Fill, ForeColor = Color.DimGray };
            layout.Controls.Add(note, 0, 5); layout.SetColumnSpan(note, 2);
            AddLabel(layout, "默认译为", 6); language = new ComboBox { Name = "DefaultLanguage", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top }; language.Items.AddRange(AiSettings.Languages); language.SelectedItem = value.TargetLanguage; layout.Controls.Add(language, 1, 6);
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            test = AiUi.Button("TestAiConnection", "测试识图", async delegate { await TestAsync(); });
            save = AiUi.Button("SaveAiSettings", "保存", delegate { Save(); });
            if (embedded) save.Visible = false;
            cancelTest = AiUi.Button("CancelAiConnection", "取消请求", delegate { if (pending != null) pending.Cancel(); }); cancelTest.Enabled = false;
            actions.Controls.AddRange(new Control[] { save, test, cancelTest }); layout.Controls.Add(actions, 0, 7); layout.SetColumnSpan(actions, 2);
            status = new Label { Name = "AiSettingsStatus", Text = loadError ?? "填入密钥 → 刷新模型 → 选择模型 → 保存。\n“测试识图”可验证当前模型的图片识别能力。", Dock = DockStyle.Fill, ForeColor = Color.DimGray }; layout.Controls.Add(status, 0, 8); layout.SetColumnSpan(status, 2);
            Controls.Add(layout); AcceptButton = save;
            key.TextChanged += delegate
            {
                if (!String.IsNullOrWhiteSpace(key.Text)) enabled.Checked = true;
                string selected = model.Text; model.Items.Clear(); model.Text = selected;
                status.Text = "密钥已修改，请重新刷新模型列表。修改尚未保存。";
            };
            FormClosing += delegate { if (pending != null) pending.Cancel(); };
        }
        private static void AddLabel(TableLayoutPanel layout, string text, int row)
        { layout.Controls.Add(new Label { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft, Padding = new Padding(0, 3, 0, 0) }, 0, row); }
        private AiSettings Read(bool requireReady)
        {
            AiSettings value = new AiSettings { Enabled = enabled.Checked, ApiKey = key.Text, Model = model.Text, TargetLanguage = Convert.ToString(language.SelectedItem) };
            value.Validate(requireReady); return value;
        }
        private void Save()
        {
            SaveForHost();
        }
        internal bool SaveForHost()
        {
            if (pending != null) { status.Text = "请等待当前请求完成或取消后再保存。"; return false; }
            try { store.Save(Read(false)); if (embedded) status.Text = "共享 API 设置已保存。"; else { DialogResult = DialogResult.OK; Close(); } return true; }
            catch (Exception e) { status.Text = "保存未完成：" + e.Message; }
            return false;
        }
        private async Task RefreshModelsAsync()
        {
            if (pending != null) return;
            // Listing models only needs a key; it must work even with an empty model field or AI disabled.
            AiSettings value = new AiSettings { ApiKey = key.Text };
            try { value.ValidateApiKey(); } catch (InvalidOperationException e) { status.Text = e.Message; return; }
            string selected = model.Text;
            CancellationTokenSource token = new CancellationTokenSource(); pending = token; SetBusy(true); status.Text = "正在从服务地址读取账号模型列表…";
            try
            {
                using (AiClient client = createClient())
                {
                    string[] models = await client.ListModelsAsync(value, token.Token);
                    if (IsDisposed || Disposing) return;
                    model.BeginUpdate();
                    try { model.Items.Clear(); model.Items.AddRange(models); RestoreModel(selected); }
                    finally { model.EndUpdate(); }
                    status.Text = models.Length == 0 ? "接口没有返回模型。可手动填写，或检查密钥的模型读取权限。" :
                        "已读取 " + models.Length + " 个模型，请展开下拉框选择。\n" + (Array.IndexOf(models, selected) < 0 ? "当前填写的模型未在列表中；" : "") + "列表不保证识字能力，可用“测试识图”验证。";
                }
            }
            catch (OperationCanceledException) { if (!IsDisposed && !Disposing) status.Text = "已取消读取模型，保留原有选择。"; }
            catch (Exception e) { if (!IsDisposed && !Disposing) status.Text = (e is InvalidOperationException ? e.Message : "模型列表读取失败，请检查设置后重试。") + "\n仍可手动填写模型名称。"; }
            finally { pending = null; token.Dispose(); if (!IsDisposed && !Disposing) { SetBusy(false); RestoreModel(selected); } }
        }
        private async Task TestAsync()
        {
            if (pending != null) return;
            AiSettings value;
            try { value = Read(true); } catch (InvalidOperationException e) { status.Text = e.Message; return; }
            CancellationTokenSource token = new CancellationTokenSource(); pending = token; SetBusy(true); status.Text = "正在测试密钥、模型及图片识别…";
            try
            {
                byte[] image;
                using (Bitmap bitmap = ConnectionBitmap()) image = AiClient.EncodeImage(bitmap);
                using (AiClient client = createClient())
                {
                    AiResult result = await client.ExtractAsync(value, image, token.Token);
                    if (IsDisposed || Disposing) return;
                    if (result.Text.IndexOf("LIGHTCAPTURE", StringComparison.OrdinalIgnoreCase) < 0 || result.Text.IndexOf("2026", StringComparison.Ordinal) < 0)
                        status.Text = "接口已响应，但测试图文字识别不准确，请检查模型。";
                    else status.Text = "测试通过：文字识别可用。请点击保存。";
                }
            }
            catch (OperationCanceledException) { if (!IsDisposed && !Disposing) status.Text = "已取消测试。服务端可能已处理请求。"; }
            catch (Exception e) { if (!IsDisposed && !Disposing) status.Text = e is InvalidOperationException ? e.Message : "测试未完成，请检查设置后重试。"; }
            finally { pending = null; token.Dispose(); if (!IsDisposed && !Disposing) SetBusy(false); }
        }
        internal static Bitmap ConnectionBitmap()
        {
            Bitmap bitmap = new Bitmap(640, 130);
            using (Graphics g = Graphics.FromImage(bitmap)) using (Font font = new Font("Arial", 32, FontStyle.Bold))
            { g.Clear(Color.White); g.DrawString("LIGHTCAPTURE 2026", font, Brushes.Black, 20, 35); }
            return bitmap;
        }
        private void SetBusy(bool busy)
        { test.Enabled = refreshModels.Enabled = save.Enabled = key.Enabled = model.Enabled = language.Enabled = enabled.Enabled = !busy; cancelTest.Enabled = busy; }
        private void RestoreModel(string selected)
        { model.SelectedIndex = model.FindStringExact(selected); model.Text = selected; }
        protected override void Dispose(bool disposing)
        { if (disposing && pending != null) pending.Cancel(); base.Dispose(disposing); }
    }

    internal sealed class AiResultForm : Form
    {
        private readonly AiSettingsStore store;
        private readonly Bitmap screenshot;
        private readonly PictureBox picture;
        private readonly TextBox original, translation;
        private readonly ComboBox language;
        private readonly Label status;
        private readonly Button extract, translate, settings, stop;
        private readonly Label usageStatus;
        private readonly Button translateImage, copyImage, saveImage;
        private readonly TabControl views;
        private readonly TabPage imageTab, textTab;
        private readonly PictureBox translatedPreview;
        private readonly Panel imageViewport;
        private readonly CheckBox showOriginal, actualSize;
        private TranslatedPicture translatedPicture;
        private readonly Func<AiClient> createClient;
        private CancellationTokenSource pending;
        private int inputTokens, outputTokens;
        internal AiResultForm(Bitmap image, bool initialTranslation, AiSettingsStore settingsStore, Func<AiClient> clientFactory = null)
        {
            screenshot = image; store = settingsStore;
            createClient = clientFactory ?? delegate { return new AiClient(); };
            Text = "轻截图 · 文字提取与翻译"; Name = "AiResultWindow"; StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font; Font = new Font("Microsoft YaHei UI", 10); ClientSize = new Size(1060, 700); MinimumSize = new Size(850, 560); BackColor = AiUi.Background; ForeColor = AiUi.Ink;
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 55, Padding = new Padding(14, 10, 8, 0), WrapContents = false };
            extract = AiUi.Button("ExtractText", "提取文字", async delegate { await RunAsync(false, true); });
            translate = AiUi.Button("TranslateText", "翻译文字", async delegate { await RunAsync(true, false); });
            translateImage = AiUi.Button("TranslateImage", "原位翻译", async delegate { await RunImageAsync(); });
            Button copyOriginal = AiUi.Button("CopyOriginal", "复制原文", delegate { AiUi.Copy(this, original.Text); });
            Button copyTranslation = AiUi.Button("CopyTranslation", "复制译文", delegate { AiUi.Copy(this, translation.Text); });
            settings = AiUi.Button("OpenAiSettings", "AI 设置…", delegate { if (AiUi.SettingsRequested != null) { AiUi.SettingsRequested(); return; } using (AiSettingsForm form = new AiSettingsForm(store)) if (form.ShowDialog(this) == DialogResult.OK) LoadLanguage(); });
            stop = AiUi.Button("CancelAiRequest", "取消请求", delegate { if (pending != null) pending.Cancel(); }); stop.Enabled = false;
            actions.Controls.AddRange(new Control[] { translateImage, extract, translate, copyOriginal, copyTranslation, settings, stop });
            FlowLayoutPanel options = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(14, 0, 8, 0), WrapContents = false };
            options.Controls.Add(new Label { Text = "翻译为", AutoSize = true, Padding = new Padding(0, 5, 8, 0) });
            language = new ComboBox { Name = "TranslationLanguage", DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 }; language.Items.AddRange(AiSettings.Languages); language.SelectedIndex = 0; options.Controls.Add(language);
            options.Controls.Add(new Label { Text = "原位翻译保留布局；文字对照中可编辑原文。", AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(12, 5, 0, 0) });
            TableLayoutPanel body = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14, 0, 14, 0), ColumnCount = 2, RowCount = 1 };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30)); body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70)); body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            GroupBox imageGroup = new GroupBox { Text = "本次截图", Dock = DockStyle.Fill, Padding = new Padding(10), Margin = new Padding(0, 0, 12, 0) };
            picture = new PictureBox { Image = screenshot, Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(228, 234, 241) }; imageGroup.Controls.Add(picture); body.Controls.Add(imageGroup, 0, 0);
            TableLayoutPanel textPanels = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) }; textPanels.RowStyles.Add(new RowStyle(SizeType.Percent, 50)); textPanels.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            GroupBox sourceGroup = new GroupBox { Text = "原文", Dock = DockStyle.Fill, Padding = new Padding(10), Margin = new Padding(0, 0, 0, 8) };
            GroupBox translatedGroup = new GroupBox { Text = "译文", Dock = DockStyle.Fill, Padding = new Padding(10), Margin = new Padding(0) };
            original = AiUi.Editor("OriginalText"); translation = AiUi.Editor("TranslatedText"); sourceGroup.Controls.Add(original); translatedGroup.Controls.Add(translation);
            textPanels.Controls.Add(sourceGroup, 0, 0); textPanels.Controls.Add(translatedGroup, 0, 1); body.Controls.Add(textPanels, 1, 0);
            status = new Label { Name = "AiResultStatus", Dock = DockStyle.Bottom, Height = 65, Padding = new Padding(14, 10, 14, 0), Text = "正在准备…", ForeColor = Color.DimGray };
            usageStatus = new Label { Name = "AiUsageStatus", Dock = DockStyle.Bottom, Height = 29, Padding = new Padding(14, 4, 0, 0), Text = "本窗口尚无成功 API 调用。", ForeColor = Color.DimGray };
            views = new TabControl { Name = "TranslationViews", Dock = DockStyle.Fill, Padding = new Point(18, 7) };
            imageTab = new TabPage("图片翻译") { BackColor = AiUi.Background, Padding = new Padding(10) };
            textTab = new TabPage("文字对照") { BackColor = AiUi.Background }; textTab.Controls.Add(body);
            imageViewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.FromArgb(222, 229, 237) };
            translatedPreview = new PictureBox { Name = "TranslatedImagePreview", Image = screenshot, Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom }; imageViewport.Controls.Add(translatedPreview);
            FlowLayoutPanel imageActions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, WrapContents = false };
            showOriginal = new CheckBox { Name = "ShowOriginalImage", Text = "显示原图", AutoSize = true, Margin = new Padding(0, 7, 14, 0), Enabled = false };
            actualSize = new CheckBox { Name = "ActualImageSize", Text = "实际大小", AutoSize = true, Margin = new Padding(0, 7, 14, 0) };
            copyImage = AiUi.Button("CopyTranslatedImage", "复制译图", delegate { CopyTranslatedImage(); }); copyImage.Enabled = false;
            saveImage = AiUi.Button("SaveTranslatedImage", "另存译图…", delegate { SaveTranslatedImage(); }); saveImage.Enabled = false;
            imageActions.Controls.AddRange(new Control[] { showOriginal, actualSize, copyImage, saveImage, new Label { Text = "近似排版，请核对小字和复杂背景。", AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 7, 0, 0) } });
            imageTab.Controls.Add(imageViewport); imageTab.Controls.Add(imageActions); views.TabPages.AddRange(new[] { imageTab, textTab });
            views.SelectedTab = initialTranslation ? imageTab : textTab;
            Controls.Add(views); Controls.Add(status); Controls.Add(usageStatus); Controls.Add(options); Controls.Add(actions);
            original.TextChanged += delegate { if (pending == null) { translation.Clear(); ClearTranslatedImage(); } };
            translation.TextChanged += delegate { if (pending == null) ClearTranslatedImage(); };
            language.SelectedIndexChanged += delegate { if (pending == null) { translation.Clear(); ClearTranslatedImage(); } };
            showOriginal.CheckedChanged += delegate { RefreshImagePreview(); };
            actualSize.CheckedChanged += delegate { RefreshImagePreview(); };
            LoadLanguage();
            Shown += async delegate { if (initialTranslation) await RunImageAsync(); else await RunAsync(false, false); };
            FormClosing += delegate { if (pending != null) pending.Cancel(); };
        }
        private void LoadLanguage()
        { try { language.SelectedItem = store.Load().TargetLanguage; } catch (InvalidOperationException) { } }
        private void Usage(AiResult result) { inputTokens += result.InputTokens; outputTokens += result.OutputTokens; UpdateUsage(); }
        private void UpdateUsage() { usageStatus.Text = "本窗口 API 用量：输入 " + inputTokens + " / 输出 " + outputTokens + " tokens（接口返回的累计计数，账单以平台为准）。"; }
        private async Task RunAsync(bool wantTranslation, bool forceExtract)
        {
            if (pending != null) return;
            views.SelectedTab = textTab;
            AiSettings value;
            try { value = store.Load(); value.Validate(true); }
            catch (InvalidOperationException e) { status.Text = e.Message + "\n配置后点击“提取文字”或“翻译”。"; return; }
            CancellationTokenSource token = new CancellationTokenSource(); pending = token; SetBusy(true);
            try
            {
                using (AiClient client = createClient())
                {
                    if (forceExtract || String.IsNullOrWhiteSpace(original.Text))
                    {
                        status.Text = "正在提取文字，图片将发送至 OpenAI…";
                        byte[] png = AiClient.EncodeImage(screenshot);
                        AiResult extracted = await client.ExtractAsync(value, png, token.Token);
                        if (IsDisposed || Disposing) return;
                        Usage(extracted); translation.Clear(); ClearTranslatedImage();
                        if (extracted.Text == "[NO_TEXT]") { original.Clear(); status.Text = "截图中没有识别到可读文字。"; return; }
                        original.Text = extracted.Text;
                    }
                    if (wantTranslation)
                    {
                        status.Text = "正在翻译，原文将发送至 OpenAI…";
                        AiResult translated = await client.TranslateAsync(value, original.Text, Convert.ToString(language.SelectedItem), token.Token);
                        if (IsDisposed || Disposing) return;
                        Usage(translated); translation.Text = translated.Text; ClearTranslatedImage();
                    }
                    status.Text = (wantTranslation ? "翻译完成。" : "文字已提取，可编辑、复制或继续翻译。") + "\n本窗口累计用量：输入 " + inputTokens + " / 输出 " + outputTokens + " tokens。";
                }
            }
            catch (OperationCanceledException) { if (!IsDisposed && !Disposing) status.Text = "已取消请求，已有文字会保留。服务端可能已处理此次请求。"; }
            catch (Exception e) { if (!IsDisposed && !Disposing) status.Text = e is InvalidOperationException ? e.Message : "处理未完成，请检查设置后重试。"; }
            finally { pending = null; token.Dispose(); if (!IsDisposed && !Disposing) SetBusy(false); }
        }
        private async Task RunImageAsync()
        {
            if (pending != null) return;
            views.SelectedTab = imageTab;
            AiSettings value;
            try { value = store.Load(); value.Validate(true); }
            catch (InvalidOperationException e) { status.Text = e.Message + "\n配置后点击“原位翻译”。"; return; }
            CancellationTokenSource token = new CancellationTokenSource(); pending = token; SetBusy(true);
            status.Text = "正在识别文字位置并翻译，图片将发送至 OpenAI…";
            try
            {
                using (AiClient client = createClient())
                {
                    ImageTranslation result = await client.TranslateImageAsync(value, AiClient.EncodeImage(screenshot), Convert.ToString(language.SelectedItem), token.Token);
                    if (IsDisposed || Disposing) return;
                    inputTokens += result.InputTokens; outputTokens += result.OutputTokens; UpdateUsage();
                    if (result.Regions.Length == 0) { status.Text = "截图中没有识别到可翻译的文字。"; return; }
                    TranslatedPicture rendered = ImageTranslationRenderer.Render(screenshot, result.Regions);
                    ClearTranslatedImage(); translatedPicture = rendered;
                    original.Text = String.Join(Environment.NewLine, result.Regions.Select(region => region.Source));
                    translation.Text = String.Join(Environment.NewLine, result.Regions.Select(region => region.Translated));
                    showOriginal.Checked = false; RefreshImagePreview();
                    status.Text = "原位翻译完成，共 " + result.Regions.Length + " 个文字区域。" + (rendered.OverflowCount > 0 ? "其中 " + rendered.OverflowCount + " 处空间不足，请在文字对照中核对完整译文。" : "可切换原图核对，或复制、另存译图。") +
                        "\n本窗口累计用量：输入 " + inputTokens + " / 输出 " + outputTokens + " tokens。位置与背景为近似处理。";
                }
            }
            catch (OperationCanceledException) { if (!IsDisposed && !Disposing) status.Text = "已取消原位翻译，已有结果会保留。服务端可能已处理请求。"; }
            catch (Exception e) { if (!IsDisposed && !Disposing) status.Text = (e is InvalidOperationException ? e.Message : "原位翻译未完成。") + "\n可先提取文字，再用“翻译文字”处理。"; }
            finally { pending = null; token.Dispose(); if (!IsDisposed && !Disposing) SetBusy(false); }
        }
        private void RefreshImagePreview()
        {
            Image image = translatedPicture != null && !showOriginal.Checked ? translatedPicture.Image : screenshot;
            translatedPreview.Image = image;
            if (actualSize.Checked) { translatedPreview.Dock = DockStyle.None; translatedPreview.SizeMode = PictureBoxSizeMode.Normal; translatedPreview.Location = Point.Empty; translatedPreview.Size = image.Size; }
            else { translatedPreview.Dock = DockStyle.Fill; translatedPreview.SizeMode = PictureBoxSizeMode.Zoom; imageViewport.AutoScrollPosition = Point.Empty; }
        }
        private void ClearTranslatedImage()
        {
            bool hadTranslated = translatedPicture != null;
            translatedPreview.Image = screenshot;
            if (translatedPicture != null) { translatedPicture.Dispose(); translatedPicture = null; }
            showOriginal.Checked = false; UpdateImageActions(); RefreshImagePreview();
            if (hadTranslated && pending == null) status.Text = "文字或目标语言已修改，请重新原位翻译，或使用“翻译文字”。";
        }
        private void UpdateImageActions()
        { copyImage.Enabled = saveImage.Enabled = showOriginal.Enabled = translatedPicture != null && pending == null; }
        private void CopyTranslatedImage()
        {
            if (translatedPicture == null) return;
            try { Clipboard.SetDataObject(new DataObject(DataFormats.Bitmap, translatedPicture.Image), true, 6, 80); status.Text = "已复制译图，可 Ctrl+V 粘贴。"; }
            catch (Exception) { status.Text = "复制未完成，请重试或另存译图。"; }
        }
        private void SaveTranslatedImage()
        {
            if (translatedPicture == null) return;
            using (SaveFileDialog dialog = new SaveFileDialog { Filter = "PNG 图片|*.png", FileName = "译图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png", AddExtension = true, OverwritePrompt = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { translatedPicture.Image.Save(dialog.FileName, ImageFormat.Png); status.Text = "译图已另存，原截图保留。"; }
                catch (Exception) { status.Text = "保存未完成，请选择可写入的位置重试。"; }
            }
        }
        private void SetBusy(bool busy)
        { extract.Enabled = translate.Enabled = translateImage.Enabled = settings.Enabled = original.Enabled = translation.Enabled = language.Enabled = !busy; stop.Enabled = busy; UpdateImageActions(); }
        protected override void Dispose(bool disposing)
        { if (disposing) { if (pending != null) pending.Cancel(); picture.Image = null; translatedPreview.Image = null; if (translatedPicture != null) translatedPicture.Dispose(); screenshot.Dispose(); } base.Dispose(disposing); }
    }
}
