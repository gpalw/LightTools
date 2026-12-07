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
        internal static void Copy(IWin32Window owner, string text)
        {
            if (String.IsNullOrWhiteSpace(text)) return;
            try { Clipboard.SetDataObject(text, true, 6, 80); }
            catch (Exception) { MessageBox.Show(owner, "剪贴板暂时不可用，请选择文字后按 Ctrl+C 重试。", "轻截图"); }
        }
    }

    // AI 设置的行为。界面布局在 AiSettingsForm.Layout.cs。
    internal sealed partial class AiSettingsForm : Form
    {
        private readonly AiSettingsStore store;
        private readonly Func<AiClient> createClient;
        private CancellationTokenSource pending;
        private readonly bool embedded;
        internal AiSettingsForm(AiSettingsStore settingsStore, Func<AiClient> clientFactory = null, bool embedInSettings = false)
        {
            embedded = embedInSettings;
            store = settingsStore; createClient = clientFactory ?? delegate { return new AiClient(); }; AiSettings value; string loadError = null;
            try { value = store.Load(); } catch (InvalidOperationException e) { value = new AiSettings(); loadError = e.Message; }
            BuildLayout(value, loadError);
            refreshModels.Click += async delegate { await RefreshModelsAsync(); };
            test.Click += async delegate { await TestAsync(); };
            save.Click += delegate { Save(); };
            cancelTest.Click += delegate { if (pending != null) pending.Cancel(); };
            AcceptButton = save;
            key.TextChanged += delegate
            {
                if (!String.IsNullOrWhiteSpace(key.Text)) enabled.Checked = true;
                string selected = model.Text; model.Items.Clear(); model.Text = selected;
                status.Text = "密钥已修改，请重新刷新模型列表。修改尚未保存。";
            };
            FormClosing += delegate { if (pending != null) pending.Cancel(); };
        }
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

    // 文字提取与翻译窗口的行为。界面布局在 AiResultForm.Layout.cs。
    internal sealed partial class AiResultForm : Form
    {
        private readonly AiSettingsStore store;
        private readonly Bitmap screenshot;
        private TranslatedPicture translatedPicture;
        private readonly Func<AiClient> createClient;
        private CancellationTokenSource pending;
        private int inputTokens, outputTokens;
        internal AiResultForm(Bitmap image, bool initialTranslation, AiSettingsStore settingsStore, Func<AiClient> clientFactory = null)
        {
            screenshot = image; store = settingsStore;
            createClient = clientFactory ?? delegate { return new AiClient(); };
            BuildLayout(initialTranslation);
            extract.Click += async delegate { await RunAsync(false, true); };
            translate.Click += async delegate { await RunAsync(true, false); };
            translateImage.Click += async delegate { await RunImageAsync(); };
            copyOriginal.Click += delegate { AiUi.Copy(this, original.Text); };
            copyTranslation.Click += delegate { AiUi.Copy(this, translation.Text); };
            settings.Click += delegate { if (AiUi.SettingsRequested != null) { AiUi.SettingsRequested(); return; } using (AiSettingsForm form = new AiSettingsForm(store)) if (form.ShowDialog(this) == DialogResult.OK) LoadLanguage(); };
            stop.Click += delegate { if (pending != null) pending.Cancel(); };
            copyImage.Click += delegate { CopyTranslatedImage(); };
            saveImage.Click += delegate { SaveTranslatedImage(); };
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
