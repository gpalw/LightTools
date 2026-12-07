using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LightCapture
{
    internal static class AiSelfTests
    {
        private const string FakeKey = "sk-local-contract-test-not-a-real-key";
        internal static void Run(Action<string, Action> test, string output)
        {
            string root = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)), "ai-tests-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
            string evidence = Path.GetDirectoryName(Path.GetFullPath(output));
            test("AI settings are opt-in and roundtrip the key using current-user encryption", delegate
            {
                AiSettingsStore store = new AiSettingsStore(Path.Combine(root, "settings.json"));
                if (store.Load().Enabled || store.Load().ApiKey != "") throw new Exception("AI must be disabled by default");
                AiSettings value = Ready(); store.Save(value);
                string disk = File.ReadAllText(store.PathName);
                if (disk.Contains(FakeKey) || disk.Contains("ApiKey")) throw new Exception("plaintext secret persisted");
                AiSettings loaded = store.Load(); Equal(FakeKey, loaded.ApiKey); Equal(value.Model, loaded.Model); Equal(true, loaded.Enabled);
                loaded.ApiKey = ""; loaded.Enabled = false; store.Save(loaded); Equal("", store.Load().ApiKey);
            });
            test("AI corrupt or undecryptable settings fail closed with an actionable message", delegate
            {
                string path = Path.Combine(root, "broken.json"); AiSettingsStore store = new AiSettingsStore(path);
                foreach (string bad in new[] { "{broken", "null", "{\"Version\":2}", "{\"Version\":1,\"ProtectedKey\":\"not-base64!\"}" })
                { File.WriteAllText(path, bad); Throws(delegate { store.Load(); }, "设置"); }
            });
            test("AI validation blocks missing key, disabled features and invalid model before transport", delegate
            {
                int sends = 0;
                using (AiClient client = new AiClient(new FakeHandler(delegate { sends++; return Task.FromResult(Reply("bad")); })))
                {
                    foreach (AiSettings value in new[] { new AiSettings(), new AiSettings { Enabled = true }, new AiSettings { Enabled = true, ApiKey = FakeKey, Model = "bad\r\nmodel" }, new AiSettings { Enabled = true, ApiKey = "bad key" } })
                        Throws(delegate { client.TranslateAsync(value, "hello", "简体中文", CancellationToken.None).GetAwaiter().GetResult(); }, null);
                }
                Equal(0, sends);
            });
            test("AI image contract sends only PNG crop to official Responses endpoint without storage", delegate
            {
                byte[] png; using (Bitmap bitmap = AiSettingsForm.ConnectionBitmap()) png = AiClient.EncodeImage(bitmap);
                using (AiClient client = new AiClient(new FakeHandler(async delegate(HttpRequestMessage request, CancellationToken cancellation)
                {
                    Equal(AiSettings.Endpoint, request.RequestUri.AbsoluteUri); Equal("POST", request.Method.Method);
                    Equal("Bearer", request.Headers.Authorization.Scheme); Equal(FakeKey, request.Headers.Authorization.Parameter);
                    string json = await request.Content.ReadAsStringAsync(); if (json.Contains(FakeKey)) throw new Exception("key leaked into body");
                    Dictionary<string, object> body = Obj(new JavaScriptSerializer().DeserializeObject(json)); Equal(false, body["store"]); Equal(AiSettings.DefaultModel, body["model"]);
                    object[] messages = (object[])body["input"]; object[] content = (object[])Obj(messages[0])["content"];
                    Equal(2, content.Length); Equal("input_image", Obj(content[1])["type"]); Equal("high", Obj(content[1])["detail"]);
                    string data = (string)Obj(content[1])["image_url"]; byte[] decoded = Convert.FromBase64String(data.Substring("data:image/png;base64,".Length));
                    if (!png.SequenceEqual(decoded)) throw new Exception("image changed");
                    using (MemoryStream stream = new MemoryStream(decoded)) using (Image image = Image.FromStream(stream)) Equal(new Size(640, 130), image.Size);
                    return Reply("LIGHTCAPTURE 2026");
                }))) Equal("LIGHTCAPTURE 2026", client.ExtractAsync(Ready(), png, CancellationToken.None).GetAwaiter().GetResult().Text);
            });
            test("AI translation sends edited Unicode text without resending the screenshot", delegate
            {
                using (AiClient client = new AiClient(new FakeHandler(async delegate(HttpRequestMessage request, CancellationToken cancellation)
                {
                    string json = await request.Content.ReadAsStringAsync(); Dictionary<string, object> body = Obj(new JavaScriptSerializer().DeserializeObject(json));
                    object[] messages = (object[])body["input"]; object[] content = (object[])Obj(messages[0])["content"];
                    Equal(1, content.Length); Equal("input_text", Obj(content[0])["type"]); Equal("原文\n\"quote\" \\ 你好🌏", Obj(content[0])["text"]);
                    if (json.Contains("input_image")) throw new Exception("translation reuploaded image");
                    if (!Convert.ToString(body["instructions"]).Contains("English")) throw new Exception("wrong target"); return Reply("Translation");
                }))) Equal("Translation", client.TranslateAsync(Ready(), "原文\n\"quote\" \\ 你好🌏", "English", CancellationToken.None).GetAwaiter().GetResult().Text);
            });
            test("AI response parser reads message output and usage while ignoring reasoning", delegate
            {
                string json = "{\"status\":\"completed\",\"output\":[{\"type\":\"reasoning\",\"summary\":[]},{\"type\":\"message\",\"role\":\"assistant\",\"content\":[{\"type\":\"output_text\",\"text\":\"第一行\"},{\"type\":\"output_text\",\"text\":\"second\"}]}],\"usage\":{\"input_tokens\":31,\"output_tokens\":12}}";
                AiResult result = AiClient.ParseResponse(json); Equal("第一行" + Environment.NewLine + "second", result.Text); Equal(31, result.InputTokens); Equal(12, result.OutputTokens);
                Throws(delegate { AiClient.ParseResponse("{broken"); }, null);
                Throws(delegate { AiClient.ParseResponse("{\"status\":\"incomplete\",\"output\":[]}"); }, "完整");
                Throws(delegate { AiClient.ParseResponse("{\"status\":\"completed\",\"output\":[]}"); }, "文字");
                Throws(delegate { AiClient.ParseResponse("{\"status\":\"completed\",\"output\":[{\"type\":\"message\",\"role\":\"assistant\",\"content\":[{\"type\":\"refusal\"}]}]}"); }, "处理");
            });
            test("AI HTTP errors do not echo secrets or server data and never retry automatically", delegate
            {
                foreach (int status in new[] { 400, 401, 403, 404, 413, 429, 500, 302 })
                {
                    int sends = 0;
                    using (AiClient client = new AiClient(new FakeHandler(delegate
                    { sends++; return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent("{\"error\":{\"code\":\"credit_balance_exhausted\",\"message\":\"" + FakeKey + "\"}}") }); })))
                    {
                        try { client.TranslateAsync(Ready(), "text", "English", CancellationToken.None).GetAwaiter().GetResult(); throw new Exception("accepted failed response"); }
                        catch (InvalidOperationException e) { if (e.Message.Contains(FakeKey)) throw new Exception("server echoed secret"); if (status == 429 && !e.Message.Contains("余额")) throw new Exception("quota message"); }
                    }
                    Equal(1, sends);
                }
            });
            test("AI network failure and cancellation have distinct outcomes", delegate
            {
                using (AiClient client = new AiClient(new FakeHandler(delegate { throw new HttpRequestException("private transport detail"); })))
                    Throws(delegate { client.TranslateAsync(Ready(), "test", "English", CancellationToken.None).GetAwaiter().GetResult(); }, "网络");
                using (CancellationTokenSource token = new CancellationTokenSource())
                using (AiClient client = new AiClient(new FakeHandler(async delegate(HttpRequestMessage request, CancellationToken cancellation) { await Task.Delay(10000, cancellation); return Reply("unexpected"); })))
                {
                    Task<AiResult> task = client.TranslateAsync(Ready(), "test", "English", token.Token); token.Cancel();
                    try { task.GetAwaiter().GetResult(); throw new Exception("cancel ignored"); } catch (OperationCanceledException) { }
                }
            });
            test("AI screenshot toolbar exports annotated pixels and history exposes both actions", delegate
            {
                Bitmap captured = null; bool translated = false; int archives = 0;
                using (CaptureForm form = new CaptureForm(SelfTests.DemoBitmap(new Size(640, 480)), new Rectangle(-32000, -32000, 640, 480), delegate { }, delegate { archives++; }, new ToolbarPreferences(Path.Combine(root, "toolbar.settings")), delegate(Bitmap image, bool translate) { captured = image; translated = translate; }))
                {
                    Set(form, "selection", new Rectangle(20, 100, 300, 180));
                    ((List<Mark>)Field(form, "marks")).Add(new Mark { Tool = Tool.Rectangle, Start = new Point(40, 120), End = new Point(100, 180), Color = Color.Red, Width = 3 });
                    if (form.Controls.Find("ExtractCaptureText", true).Length != 1 || form.Controls.Find("TranslateCaptureText", true).Length != 1) throw new Exception("missing actions");
                    using (Bitmap expected = form.BuildResult())
                    {
                        Invoke(form, "StartAi", true);
                        if (captured == null) throw new Exception("no crop");
                        using (captured) { Equal(expected.Size, captured.Size); Equal(expected.GetPixel(20, 20), captured.GetPixel(20, 20)); }
                    }
                    Equal(true, translated); Equal(1, archives);
                }
                HistoryStore history = new HistoryStore(Path.Combine(root, "history"), Path.Combine(root, "retention"));
                using (Bitmap bitmap = AiSettingsForm.ConnectionBitmap()) history.Add(bitmap, "wechat");
                using (HistoryForm form = new HistoryForm(history, delegate { }, delegate(Bitmap image, bool translate) { image.Dispose(); }))
                { Equal(1, form.Controls.Find("ExtractHistoryText", true).Length); Equal(1, form.Controls.Find("TranslateHistoryText", true).Length); Render(form, Path.Combine(evidence, "ai-history-layout.png")); }
            });
            test("AI size limits and target validation fail locally before any upload", delegate
            {
                using (Bitmap tooWide = new Bitmap(6001, 1)) Throws(delegate { AiClient.EncodeImage(tooWide); }, "太大");
                int sends = 0;
                using (AiClient client = new AiClient(new FakeHandler(delegate { sends++; return Task.FromResult(Reply("bad")); })))
                {
                    Throws(delegate { client.ExtractAsync(Ready(), new byte[0], CancellationToken.None).GetAwaiter().GetResult(); }, "截图");
                    Throws(delegate { client.TranslateAsync(Ready(), new string('a', 60001), "English", CancellationToken.None).GetAwaiter().GetResult(); }, "60000");
                    Throws(delegate { client.TranslateAsync(Ready(), "test", "unsupported", CancellationToken.None).GetAwaiter().GetResult(); }, "语言");
                }
                Equal(0, sends);
            });
            test("AI result workflow extracts then translates, edits invalidate translation, and stays usable", delegate
            {
                AiSettingsStore store = new AiSettingsStore(Path.Combine(root, "workflow.json")); store.Save(Ready()); int calls = 0;
                Func<AiClient> factory = delegate { return new AiClient(new FakeHandler(delegate { calls++; return Task.FromResult(Reply(calls == 1 ? "Hello world" : "你好，世界")); })); };
                using (AiResultForm form = Offscreen(new AiResultForm(AiSettingsForm.ConnectionBitmap(), false, store, factory)))
                {
                    form.Show(); PumpUntil(delegate { return ((TextBox)Field(form, "original")).Text.Length > 0 && Field(form, "pending") == null; });
                    RunResultOperation(form, "RunAsync", true, false);
                    Equal(2, calls); Equal("Hello world", ((TextBox)Field(form, "original")).Text); Equal("你好，世界", ((TextBox)Field(form, "translation")).Text);
                    Render(form, Path.Combine(evidence, "ai-result-layout.png"));
                    ((TextBox)Field(form, "original")).Text = "Edited original"; Equal("", ((TextBox)Field(form, "translation")).Text);
                    Equal(true, ((Button)Field(form, "translate")).Enabled);
                }
            });
            test("AI workflow preserves extracted original on translation failure and closing cancels requests", delegate
            {
                AiSettingsStore store = new AiSettingsStore(Path.Combine(root, "failure.json")); store.Save(Ready()); int calls = 0; bool cancelled = false;
                Func<AiClient> factory = delegate { return new AiClient(new FakeHandler(delegate { calls++; return Task.FromResult(calls == 1 ? Reply("Keep this original") : new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") }); })); };
                using (AiResultForm form = Offscreen(new AiResultForm(AiSettingsForm.ConnectionBitmap(), false, store, factory)))
                {
                    form.Show(); PumpUntil(delegate { return ((TextBox)Field(form, "original")).Text.Length > 0 && Field(form, "pending") == null; });
                    RunResultOperation(form, "RunAsync", true, false);
                    Equal("Keep this original", ((TextBox)Field(form, "original")).Text); Equal("", ((TextBox)Field(form, "translation")).Text);
                }
                Func<AiClient> waiting = delegate { return new AiClient(new FakeHandler(async delegate(HttpRequestMessage request, CancellationToken token) { try { await Task.Delay(10000, token); } catch (OperationCanceledException) { cancelled = true; throw; } return Reply("bad"); })); };
                using (AiResultForm form = Offscreen(new AiResultForm(AiSettingsForm.ConnectionBitmap(), false, store, waiting)))
                { form.Show(); Application.DoEvents(); form.Close(); PumpUntil(delegate { return cancelled; }); }
            });
            test("AI unconfigured windows do not call network and settings render with a masked key", delegate
            {
                AiSettingsStore store = new AiSettingsStore(Path.Combine(root, "absent.json")); int sends = 0;
                using (AiResultForm form = Offscreen(new AiResultForm(AiSettingsForm.ConnectionBitmap(), false, store, delegate { sends++; throw new Exception("network should not start"); })))
                { form.Show(); Application.DoEvents(); Equal(0, sends); if (!((Label)Field(form, "status")).Text.Contains("设置")) throw new Exception("no configuration guidance"); }
                using (AiSettingsForm form = new AiSettingsForm(store))
                { if (!((TextBox)Field(form, "key")).UseSystemPasswordChar) throw new Exception("key not masked"); Render(form, Path.Combine(evidence, "ai-settings-layout.png")); }
            });
            test("AI model discovery uses authenticated GET without inference and accepts an unselected model", delegate
            {
                int sends = 0;
                using (AiClient client = new AiClient(new FakeHandler(delegate(HttpRequestMessage request, CancellationToken token)
                {
                    sends++; Equal("GET", request.Method.Method); Equal(AiSettings.ModelsEndpoint, request.RequestUri.AbsoluteUri);
                    Equal(FakeKey, request.Headers.Authorization.Parameter); if (request.Content != null) throw new Exception("model listing must have no body");
                    return Task.FromResult(ModelReply("z-model", "a-model", "z-model", "text-embedding-3-small"));
                })))
                {
                    string[] models = client.ListModelsAsync(new AiSettings { Enabled = false, ApiKey = FakeKey, Model = "" }, CancellationToken.None).GetAwaiter().GetResult();
                    Equal("a-model,text-embedding-3-small,z-model", String.Join(",", models)); Equal(1, sends);
                }
            });
            test("AI model lists tolerate empty results and reject malformed data without guessing capabilities", delegate
            {
                Equal(0, AiClient.ParseModels("{\"data\":[]}").Length);
                string[] models = AiClient.ParseModels("{\"data\":[{\"id\":\"gpt-test\"},{\"id\":\"audio-only\"},{\"id\":\"\"},{\"id\":null},{\"id\":\"bad name\"},{}]}");
                Equal("audio-only,gpt-test", String.Join(",", models));
                foreach (string bad in new[] { "{broken", "null", "{}", "{\"data\":\"not-an-array\"}" }) Throws(delegate { AiClient.ParseModels(bad); }, "模型");
            });
            test("AI model refresh errors preserve permissions context, allow cancellation and do not retry", delegate
            {
                int sends = 0;
                using (AiClient client = new AiClient(new FakeHandler(delegate { sends++; return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("private detail") }); })))
                    Throws(delegate { client.ListModelsAsync(Ready(), CancellationToken.None).GetAwaiter().GetResult(); }, "读取权限");
                Equal(1, sends);
                using (CancellationTokenSource token = new CancellationTokenSource())
                using (AiClient client = new AiClient(new FakeHandler(async delegate(HttpRequestMessage request, CancellationToken cancellation) { await Task.Delay(10000, cancellation); return ModelReply("bad"); })))
                {
                    Task<string[]> task = client.ListModelsAsync(Ready(), token.Token); token.Cancel();
                    try { task.GetAwaiter().GetResult(); throw new Exception("cancel ignored"); } catch (OperationCanceledException) { }
                }
                using (AiClient client = new AiClient(new FakeHandler(delegate { sends++; return Task.FromResult(ModelReply("bad")); })))
                    Throws(delegate { client.ListModelsAsync(new AiSettings(), CancellationToken.None).GetAwaiter().GetResult(); }, "Key");
                Equal(1, sends);
            });
            test("AI settings dropdown refresh preserves choice, saves selected model, and invalidates old-key lists", delegate
            {
                AiSettingsStore store = new AiSettingsStore(Path.Combine(root, "picker.json")); store.Save(Ready()); int sends = 0;
                Func<AiClient> factory = delegate { return new AiClient(new FakeHandler(delegate { sends++; return Task.FromResult(ModelReply(AiSettings.DefaultModel, "account-model-z", "account-model-a")); })); };
                using (AiSettingsForm form = Offscreen(new AiSettingsForm(store, factory)))
                {
                    form.Show(); Application.DoEvents(); ComboBox model = (ComboBox)Field(form, "model");
                    Equal(ComboBoxStyle.DropDown, model.DropDownStyle); Equal(0, sends);
                    RefreshModels(form);
                    Equal(AiSettings.DefaultModel, model.Text); Equal(3, model.Items.Count); Equal(1, sends);
                    Render(form, Path.Combine(evidence, "ai-model-picker-layout.png"));
                    model.SelectedItem = "account-model-a"; ((Button)Field(form, "save")).PerformClick(); Equal("account-model-a", store.Load().Model);
                }
                using (AiSettingsForm form = Offscreen(new AiSettingsForm(store, factory)))
                {
                    form.Show(); Application.DoEvents(); ComboBox model = (ComboBox)Field(form, "model");
                    RefreshModels(form);
                    ((TextBox)Field(form, "key")).Text = FakeKey + "-changed"; Equal(0, model.Items.Count); Equal("account-model-a", model.Text); Equal(2, sends);
                }
            });
            test("AI model refresh failure keeps typed model and resets controls for retry", delegate
            {
                AiSettingsStore store = new AiSettingsStore(Path.Combine(root, "picker-fail.json")); store.Save(Ready());
                Func<AiClient> factory = delegate { return new AiClient(new FakeHandler(delegate { return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") }); })); };
                using (AiSettingsForm form = Offscreen(new AiSettingsForm(store, factory)))
                {
                    form.Show(); Application.DoEvents(); ComboBox model = (ComboBox)Field(form, "model"); model.Text = "custom-model";
                    RefreshModels(form);
                    Equal("custom-model", model.Text); Equal(true, ((Button)Field(form, "refreshModels")).Enabled); Equal(true, model.Enabled);
                }
            });
            test("image translation sends a single image request with strict position schema", delegate
            {
                using (AiClient client = new AiClient(new FakeHandler(async delegate(HttpRequestMessage request, CancellationToken token)
                {
                    Dictionary<string, object> body = Obj(new JavaScriptSerializer().DeserializeObject(await request.Content.ReadAsStringAsync()));
                    Equal(false, body["store"]); Dictionary<string, object> format = Obj(Obj(body["text"])["format"]);
                    Equal("json_schema", format["type"]); Equal(true, format["strict"]); Equal("screenshot_translation", format["name"]);
                    if (!Convert.ToString(Obj(((object[])Obj(((object[])body["input"])[0])["content"])[0])["text"]).Contains("简体中文")) throw new Exception("target language missing");
                    return Reply(RegionJson("Hello", "你好"));
                })))
                using (Bitmap bitmap = AiSettingsForm.ConnectionBitmap())
                {
                    ImageTranslation translated = client.TranslateImageAsync(Ready(), AiClient.EncodeImage(bitmap), "简体中文", CancellationToken.None).GetAwaiter().GetResult();
                    Equal(1, translated.Regions.Length); Equal("你好", translated.Regions[0].Translated); Equal(20, translated.InputTokens);
                }
            });
            test("image translation rejects malformed or unsafe coordinates including integer overflow", delegate
            {
                Equal(0, ImageTranslation.Parse(new AiResult { Text = "{\"regions\":[]}" }).Regions.Length);
                foreach (string json in new[] { "broken", "{}", RegionJson("", "target"), RegionJson("source", "target").Replace("\"width\":960", "\"width\":0"), RegionJson("source", "target").Replace("\"x\":20", "\"x\":2147483647"), RegionJson("source", "target").Replace("\"x\":20", "\"x\":900"), RegionJson("source", "target").Replace("\"x\":20", "\"x\":0.5") })
                    Throws(delegate { ImageTranslation.Parse(new AiResult { Text = json }); }, "位置");
            });
            test("image translation renderer preserves source and untouched pixels on light and dark backgrounds", delegate
            {
                foreach (Color color in new[] { Color.White, Color.FromArgb(24, 32, 44) })
                using (Bitmap source = new Bitmap(600, 200))
                {
                    using (Graphics g = Graphics.FromImage(source)) { g.Clear(color); using (Font font = new Font("Arial", 24)) g.DrawString("Original text", font, color == Color.White ? Brushes.Black : Brushes.White, 40, 60); }
                    Color before = source.GetPixel(45, 75);
                    TranslationRegion region = new TranslationRegion { Bounds = new Rectangle(50, 250, 700, 350), Source = "Original text", Translated = "翻译后的文字" };
                    using (TranslatedPicture rendered = ImageTranslationRenderer.Render(source, new[] { region }))
                    {
                        Equal(source.Size, rendered.Image.Size); Equal(color.ToArgb(), rendered.Image.GetPixel(1, 1).ToArgb()); Equal(before, source.GetPixel(45, 75));
                        Rectangle area = ImageTranslationRenderer.PixelBounds(region.Bounds, source.Size); int changed = 0;
                        for (int y = area.Top; y < area.Bottom; y += 2) for (int x = area.Left; x < area.Right; x += 2) if (source.GetPixel(x, y) != rendered.Image.GetPixel(x, y)) changed++;
                        if (changed < 10) throw new Exception("translation not drawn");
                        rendered.Image.Save(Path.Combine(evidence, color == Color.White ? "inline-light.png" : "inline-dark.png"), ImageFormat.Png);
                    }
                }
                Equal(new Rectangle(0, 0, 600, 200), ImageTranslationRenderer.PixelBounds(new Rectangle(0, 0, 1000, 1000), new Size(600, 200)));
            });
            test("image translation reports overflowing text instead of silently claiming a complete layout", delegate
            {
                using (Bitmap source = new Bitmap(200, 100))
                using (TranslatedPicture rendered = ImageTranslationRenderer.Render(source, new[] { new TranslationRegion { Bounds = new Rectangle(100, 100, 40, 40), Source = "a", Translated = new string('字', 300) } }))
                    Equal(1, rendered.OverflowCount);
            });
            test("inline image workflow renders, toggles original without requests, exports PNG and keeps usage visible", delegate
            {
                AiSettingsStore store = new AiSettingsStore(Path.Combine(root, "inline.json")); store.Save(Ready()); int sends = 0;
                Func<AiClient> factory = delegate { return new AiClient(new FakeHandler(delegate { sends++; return Task.FromResult(Reply(RegionJson("LIGHTCAPTURE 2026", "轻截图 2026"))); })); };
                using (AiResultForm form = Offscreen(new AiResultForm(AiSettingsForm.ConnectionBitmap(), true, store, factory)))
                {
                    form.Show(); PumpUntil(delegate { return Field(form, "translatedPicture") != null && Field(form, "pending") == null; });
                    Equal(1, sends); Equal("LIGHTCAPTURE 2026", ((TextBox)Field(form, "original")).Text); Equal("轻截图 2026", ((TextBox)Field(form, "translation")).Text);
                    TranslatedPicture result = (TranslatedPicture)Field(form, "translatedPicture");
                    Equal(result.Image, ((PictureBox)Field(form, "translatedPreview")).Image);
                    ((CheckBox)Field(form, "showOriginal")).Checked = true; Equal(Field(form, "screenshot"), ((PictureBox)Field(form, "translatedPreview")).Image);
                    ((CheckBox)Field(form, "showOriginal")).Checked = false; Equal(result.Image, ((PictureBox)Field(form, "translatedPreview")).Image);
                    ((CheckBox)Field(form, "actualSize")).Checked = true; Equal(result.Image.Size, ((PictureBox)Field(form, "translatedPreview")).Size);
                    ((CheckBox)Field(form, "actualSize")).Checked = false;
                    result.Image.Save(Path.Combine(evidence, "inline-export.png"), ImageFormat.Png); Equal(1, sends);
                    ((Label)Field(form, "status")).Text = "Copied";
                    if (!((Label)Field(form, "usageStatus")).Text.Contains("输入 20 / 输出 8")) throw new Exception("usage evidence lost");
                    Render(form, Path.Combine(evidence, "inline-result-layout.png"));
                    ((ComboBox)Field(form, "language")).SelectedItem = "English";
                    if (Field(form, "translatedPicture") != null || ((Button)Field(form, "copyImage")).Enabled) throw new Exception("stale image still exportable");
                }
            });
            test("inline image failure preserves the screenshot and leaves text fallback usable", delegate
            {
                AiSettingsStore store = new AiSettingsStore(Path.Combine(root, "inline-fail.json")); store.Save(Ready());
                Func<AiClient> factory = delegate { return new AiClient(new FakeHandler(delegate { return Task.FromResult(Reply("malformed layout")); })); };
                using (AiResultForm form = Offscreen(new AiResultForm(AiSettingsForm.ConnectionBitmap(), true, store, factory)))
                {
                    form.Show(); PumpUntil(delegate { return ((Label)Field(form, "status")).Text.Contains("位置数据") && Field(form, "pending") == null; });
                    Equal(Field(form, "screenshot"), ((PictureBox)Field(form, "translatedPreview")).Image); Equal(true, ((Button)Field(form, "extract")).Enabled);
                    Equal(false, ((Button)Field(form, "copyImage")).Enabled);
                }
            });
            test("inline translation keeps multiple document blocks in place on a synthetic interface", delegate
            {
                using (Bitmap source = new Bitmap(1000, 600))
                {
                    using (Graphics g = Graphics.FromImage(source))
                    using (Brush blue = new SolidBrush(Color.FromArgb(39, 70, 102)))
                    using (Font title = new Font("Microsoft YaHei UI", 30, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (Font heading = new Font("Microsoft YaHei UI", 24, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (Font body = new Font("Microsoft YaHei UI", 20, FontStyle.Regular, GraphicsUnit.Pixel))
                    {
                        g.Clear(Color.White); g.FillRectangle(blue, 0, 0, 1000, 100); g.DrawString("Order summary", title, Brushes.White, 40, 26);
                        g.DrawString("Delivery update", heading, Brushes.Black, 40, 140); g.DrawString("Your parcel will arrive tomorrow.", body, Brushes.Black, 40, 200);
                        g.FillRectangle(blue, 40, 300, 380, 64); g.DrawString("Track your shipment", body, Brushes.White, 60, 315);
                    }
                    TranslationRegion[] regions = {
                        new TranslationRegion { Bounds = new Rectangle(32, 33, 650, 107), Source = "Order summary", Translated = "订单摘要" },
                        new TranslationRegion { Bounds = new Rectangle(32, 221, 700, 84), Source = "Delivery update", Translated = "配送进度" },
                        new TranslationRegion { Bounds = new Rectangle(32, 325, 850, 77), Source = "Your parcel will arrive tomorrow.", Translated = "您的包裹将于明天送达。" },
                        new TranslationRegion { Bounds = new Rectangle(50, 513, 350, 77), Source = "Track your shipment", Translated = "查看物流" }
                    };
                    source.Save(Path.Combine(evidence, "inline-demo-original.png"), ImageFormat.Png);
                    using (TranslatedPicture rendered = ImageTranslationRenderer.Render(source, regions))
                    {
                        Equal(0, rendered.OverflowCount); Equal(source.GetPixel(10, 10), rendered.Image.GetPixel(10, 10)); Equal(source.GetPixel(950, 550), rendered.Image.GetPixel(950, 550));
                        rendered.Image.Save(Path.Combine(evidence, "inline-demo-translated.png"), ImageFormat.Png);
                    }
                }
            });
        }
        private static string RegionJson(string source, string target)
        { return new JavaScriptSerializer().Serialize(new { regions = new[] { new { x = 20, y = 200, width = 960, height = 600, source = source, translation = target } } }); }
        private static void RunResultOperation(AiResultForm form, string operation, params object[] args)
        {
            Task task = (Task)typeof(AiResultForm).GetMethod(operation, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, args);
            PumpUntil(delegate { return task.IsCompleted; }); task.GetAwaiter().GetResult();
        }
        private static HttpResponseMessage ModelReply(params string[] ids)
        { return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new JavaScriptSerializer().Serialize(new { data = ids.Select(id => new { id = id }).ToArray() }), Encoding.UTF8, "application/json") }; }
        private static void RefreshModels(AiSettingsForm form)
        {
            Task task = (Task)typeof(AiSettingsForm).GetMethod("RefreshModelsAsync", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
            PumpUntil(delegate { return task.IsCompleted; }); task.GetAwaiter().GetResult();
        }
        private static AiSettings Ready() { return new AiSettings { Enabled = true, ApiKey = FakeKey }; }
        private static Dictionary<string, object> Obj(object value) { return (Dictionary<string, object>)value; }
        private static HttpResponseMessage Reply(string text)
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new JavaScriptSerializer().Serialize(new { status = "completed", output = new[] { new { type = "message", role = "assistant", content = new[] { new { type = "output_text", text = text } } } }, usage = new { input_tokens = 20, output_tokens = 8 } }), Encoding.UTF8, "application/json") };
        }
        private sealed class FakeHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send;
            internal FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> action) { send = action; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            { return Task.Run(delegate { return send(request, cancellationToken); }); }
        }
        private static T Offscreen<T>(T form) where T : Form { form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-32000, -32000); form.ShowInTaskbar = false; return form; }
        private static void Render(Form form, string path)
        {
            Offscreen(form); form.Show(); Application.DoEvents();
            using (Bitmap bitmap = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(path, ImageFormat.Png); }
        }
        private static void PumpUntil(Func<bool> done)
        { DateTime end = DateTime.UtcNow.AddSeconds(8); while (!done()) { if (DateTime.UtcNow > end) throw new Exception("UI workflow timed out"); Application.DoEvents(); Thread.Sleep(5); } Application.DoEvents(); }
        private static object Field(object target, string name) { return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target); }
        private static void Set(object target, string name, object value) { target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value); }
        private static void Invoke(object target, string name, params object[] values) { target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, values); }
        private static void Equal(object expected, object actual) { if (!expected.Equals(actual)) throw new Exception("expected " + expected + ", got " + actual); }
        private static void Throws(Action action, string fragment)
        { try { action(); } catch (InvalidOperationException e) { if (fragment != null && !e.Message.Contains(fragment)) throw new Exception("wrong error: " + e.Message); return; } throw new Exception("expected validation failure"); }
    }
}
