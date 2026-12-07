using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LightCapture
{
    internal sealed class AiSettings
    {
        internal const string BaseUrl = "https://api.openai.com/v1";
        internal const string Endpoint = BaseUrl + "/responses";
        internal const string ModelsEndpoint = BaseUrl + "/models";
        internal const string DefaultModel = "gpt-5.4-mini";
        internal static readonly string[] Languages = { "简体中文", "繁體中文", "English", "日本語", "한국어", "Français", "Deutsch", "Español" };
        internal bool Enabled;
        internal string ApiKey = "";
        internal string Model = DefaultModel;
        internal string TargetLanguage = Languages[0];
        internal AiSettings Copy() { return (AiSettings)MemberwiseClone(); }
        internal static bool IsValidModel(string value) { return value != null && Regex.IsMatch(value, @"^[A-Za-z0-9][A-Za-z0-9._:-]{0,127}$"); }
        internal void ValidateApiKey()
        {
            ApiKey = (ApiKey ?? "").Trim();
            if (ApiKey.Length > 512 || Regex.IsMatch(ApiKey, @"\s")) throw new InvalidOperationException("API Key 不能包含空格或换行，请重新粘贴。");
            if (String.IsNullOrEmpty(ApiKey)) throw new InvalidOperationException("请先在 AI 设置中填写 API Key。");
        }
        internal void Validate(bool requireReady)
        {
            Model = (Model ?? "").Trim(); ApiKey = (ApiKey ?? "").Trim();
            if (!IsValidModel(Model)) throw new InvalidOperationException("请填写有效的模型名称，例如 " + DefaultModel + "。");
            if (Array.IndexOf(Languages, TargetLanguage) < 0) throw new InvalidOperationException("请选择翻译目标语言。");
            if (ApiKey.Length > 512 || Regex.IsMatch(ApiKey, @"\s")) throw new InvalidOperationException("API Key 不能包含空格或换行，请重新粘贴。");
            if ((Enabled || requireReady) && String.IsNullOrEmpty(ApiKey)) throw new InvalidOperationException("请先在 AI 设置中填写 API Key。");
            if (requireReady && !Enabled) throw new InvalidOperationException("AI 功能尚未启用，请打开 AI 设置并勾选启用。");
        }
    }

    // Only this Windows user can decrypt the key. Settings never contain a plaintext key.
    internal sealed class AiSettingsStore
    {
        internal readonly string PathName;
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("LightCapture.OpenAI.v1");
        public sealed class StoredSettings
        {
            public int Version { get; set; }
            public bool Enabled { get; set; }
            public string Model { get; set; }
            public string TargetLanguage { get; set; }
            public string ProtectedKey { get; set; }
        }
        internal AiSettingsStore(string path) { PathName = path; }
        internal static string SharedPath;
        internal static AiSettingsStore CurrentUser() { return new AiSettingsStore(SharedPath ?? Path.Combine(Program.DataDir, "ai-settings.json")); }
        internal AiSettings Load()
        {
            if (!File.Exists(PathName)) return new AiSettings();
            try
            {
                StoredSettings saved = new JavaScriptSerializer().Deserialize<StoredSettings>(File.ReadAllText(PathName));
                if (saved == null || saved.Version != 1) throw new FormatException();
                AiSettings value = new AiSettings { Enabled = saved.Enabled, Model = saved.Model, TargetLanguage = saved.TargetLanguage };
                if (!String.IsNullOrEmpty(saved.ProtectedKey))
                {
                    byte[] clear = ProtectedData.Unprotect(Convert.FromBase64String(saved.ProtectedKey), Entropy, DataProtectionScope.CurrentUser);
                    try { value.ApiKey = Encoding.UTF8.GetString(clear); } finally { Array.Clear(clear, 0, clear.Length); }
                }
                value.Validate(false); return value;
            }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException || e is CryptographicException || e is ArgumentException || e is InvalidOperationException || e is FormatException)) throw;
                throw new InvalidOperationException("AI 设置无法读取，或密钥不属于当前 Windows 用户。请在 AI 设置中重新填写并保存。");
            }
        }
        internal void Save(AiSettings settings)
        {
            AiSettings value = settings.Copy(); value.Validate(false);
            string protectedKey = "";
            if (!String.IsNullOrEmpty(value.ApiKey))
            {
                byte[] clear = Encoding.UTF8.GetBytes(value.ApiKey);
                try { protectedKey = Convert.ToBase64String(ProtectedData.Protect(clear, Entropy, DataProtectionScope.CurrentUser)); }
                finally { Array.Clear(clear, 0, clear.Length); }
            }
            string json = new JavaScriptSerializer().Serialize(new StoredSettings { Version = 1, Enabled = value.Enabled, Model = value.Model, TargetLanguage = value.TargetLanguage, ProtectedKey = protectedKey });
            string directory = Path.GetDirectoryName(Path.GetFullPath(PathName)); Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, ".ai-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { byte[] bytes = Encoding.UTF8.GetBytes(json); stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                if (File.Exists(PathName)) File.Replace(temp, PathName, null); else File.Move(temp, PathName);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
