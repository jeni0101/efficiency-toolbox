using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    public sealed class PackagingProviderPresetInfo
    {
        public string PresetId { get; set; }
        public string DisplayName { get; set; }
        public ImageApiProtocol Protocol { get; set; }
        public string DefaultBaseUrl { get; set; }
        public string DefaultModel { get; set; }
        public string[] SuggestedModels { get; set; }
        public string Notes { get; set; }
        public bool SupportsReferenceImages { get; set; }

        public PackagingProviderPresetInfo()
        {
            PresetId = "Custom";
            DisplayName = "自定义兼容 API";
            Protocol = ImageApiProtocol.OpenAiCompat;
            DefaultBaseUrl = "";
            DefaultModel = "";
            SuggestedModels = new string[0];
            Notes = "";
            SupportsReferenceImages = true;
        }
    }

    public sealed class PackagingApiConfigStore
    {
        public const int CurrentSchemaVersion = 1;
        public const string ConfigFileName = "packaging_design_config.json";
        public const int DefaultTimeoutSeconds = 120;
        public const int MinTimeoutSeconds = 15;
        public const int MaxTimeoutSeconds = 600;

        public const string PresetGeminiNative = "GeminiNative";
        public const string PresetOpenAiCompat = "OpenAiCompat";
        public const string PresetDoubaoSeedream = "DoubaoSeedream";
        public const string PresetDashScopeWanx = "DashScopeWanx";
        public const string PresetCustom = "Custom";

        private static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("WangStudio.Toolbox10.PackagingDesign.ApiKey.v1");

        private static readonly PackagingProviderPresetInfo[] Presets = new PackagingProviderPresetInfo[]
        {
            new PackagingProviderPresetInfo
            {
                PresetId = PresetGeminiNative,
                DisplayName = "Google Gemini 原生生图 (Nano Banana)",
                Protocol = ImageApiProtocol.GeminiNative,
                DefaultBaseUrl = "https://generativelanguage.googleapis.com",
                DefaultModel = "gemini-2.5-flash-image",
                SuggestedModels = new string[]
                {
                    "gemini-2.5-flash-image",
                    "gemini-2.0-flash-exp-image-generation",
                    "gemini-3-pro-image-preview"
                },
                Notes = "原生多图参考生图，支持产品实拍图 + Logo + 风格参考 + 刀线图同步输入（x-goog-api-key 请求头鉴权）。",
                SupportsReferenceImages = true
            },
            new PackagingProviderPresetInfo
            {
                PresetId = PresetOpenAiCompat,
                DisplayName = "OpenAI 官方 / 兼容聚合中转",
                Protocol = ImageApiProtocol.OpenAiCompat,
                DefaultBaseUrl = "https://api.openai.com/v1",
                DefaultModel = "gpt-image-1",
                SuggestedModels = new string[]
                {
                    "gpt-image-1",
                    "gpt-image-1-mini",
                    "dall-e-3"
                },
                Notes = "支持标准 /images/edits 多图编辑与 /images/generations 文生图；兼容 OneAPI / NewAPI 等中转站（自动兼容 chat 生图回退）。",
                SupportsReferenceImages = true
            },
            new PackagingProviderPresetInfo
            {
                PresetId = PresetDoubaoSeedream,
                DisplayName = "火山方舟 · 豆包 Seedream",
                Protocol = ImageApiProtocol.DoubaoSeedream,
                DefaultBaseUrl = "https://ark.cn-beijing.volces.com/api/v3",
                DefaultModel = "doubao-seedream-4-5-251128",
                SuggestedModels = new string[]
                {
                    "doubao-seedream-4-5-251128",
                    "doubao-seedream-4-0-250828",
                    "doubao-seedream-3-0-t2i-250415"
                },
                Notes = "国内直连速度快、中文包装文字还原度高；支持单图及多参考图（Base64 Data URI）直出高清效果图。",
                SupportsReferenceImages = true
            },
            new PackagingProviderPresetInfo
            {
                PresetId = PresetDashScopeWanx,
                DisplayName = "阿里百炼 · 通义万相",
                Protocol = ImageApiProtocol.DashScopeWanx,
                DefaultBaseUrl = "https://dashscope.aliyuncs.com",
                DefaultModel = "wan2.6-image",
                SuggestedModels = new string[]
                {
                    "wan2.6-image",
                    "wanx2.1-t2i-turbo",
                    "wanx2.1-t2i-plus",
                    "wanx2.1-imageedit"
                },
                Notes = "支持通义万相异步/同步任务提交与状态轮询，原生支持中文提示词与多模态参考图生成。",
                SupportsReferenceImages = true
            },
            new PackagingProviderPresetInfo
            {
                PresetId = PresetCustom,
                DisplayName = "自定义兼容 API",
                Protocol = ImageApiProtocol.OpenAiCompat,
                DefaultBaseUrl = "",
                DefaultModel = "",
                SuggestedModels = new string[0],
                Notes = "自由选择协议类型（Gemini / OpenAI / OpenAI Chat 生图 / 豆包 / 通义万相）并填写自定义 Base URL、模型与密钥。",
                SupportsReferenceImages = true
            }
        };

        private string _filePath;

        public int SchemaVersion { get; set; }
        public string ProviderPreset { get; set; }
        public ImageApiProtocol Protocol { get; set; }
        public string BaseUrl { get; set; }
        public string Model { get; set; }
        public string EncryptedApiKey { get; set; }
        public bool ReuseMainAiKey { get; set; }
        public int TimeoutSeconds { get; set; }
        public string ExtraHeadersJson { get; set; }

        [ScriptIgnore]
        public string FilePath
        {
            get { return _filePath; }
            set { _filePath = value; }
        }

        [ScriptIgnore]
        public bool ApiKeyDecryptionFailed { get; private set; }

        [ScriptIgnore]
        public string ApiKeyWarning { get; private set; }

        [ScriptIgnore]
        public bool HasLoadError { get; private set; }

        [ScriptIgnore]
        public string LoadError { get; private set; }

        private static string GetEnvWithFallback(string primaryKey, string fallbackKey)
        {
            string val = Environment.GetEnvironmentVariable(primaryKey);
            if (!string.IsNullOrWhiteSpace(val))
                return val.Trim();
            string fb = Environment.GetEnvironmentVariable(fallbackKey);
            if (!string.IsNullOrWhiteSpace(fb))
                return fb.Trim();
            return null;
        }

        public static string DefaultConfigPath
        {
            get
            {
                string explicitDir = GetEnvWithFallback(SettingsStore.EnvConfigDir, SettingsStore.LegacyEnvConfigDir70);
                if (!string.IsNullOrWhiteSpace(explicitDir))
                    return Path.Combine(explicitDir, ConfigFileName);

                string localAppData = GetEnvWithFallback(SettingsStore.EnvLocalAppData, SettingsStore.LegacyEnvLocalAppData70);
                if (string.IsNullOrWhiteSpace(localAppData))
                    localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

                return Path.Combine(localAppData, ToolboxIdentity.CompanyName, ToolboxIdentity.SettingsDirName, ConfigFileName);
            }
        }

        public PackagingApiConfigStore()
            : this(null)
        {
        }

        public PackagingApiConfigStore(string filePath)
        {
            _filePath = string.IsNullOrWhiteSpace(filePath) ? DefaultConfigPath : filePath.Trim();
            SchemaVersion = CurrentSchemaVersion;
            ProviderPreset = PresetGeminiNative;
            Protocol = ImageApiProtocol.GeminiNative;
            BaseUrl = "https://generativelanguage.googleapis.com";
            Model = "gemini-2.5-flash-image";
            EncryptedApiKey = "";
            ReuseMainAiKey = false;
            TimeoutSeconds = DefaultTimeoutSeconds;
            ExtraHeadersJson = "";
            ApiKeyDecryptionFailed = false;
            ApiKeyWarning = "";
            HasLoadError = false;
            LoadError = "";
        }

        public static PackagingProviderPresetInfo[] GetPresets()
        {
            PackagingProviderPresetInfo[] copy = new PackagingProviderPresetInfo[Presets.Length];
            Array.Copy(Presets, copy, Presets.Length);
            return copy;
        }

        public static PackagingProviderPresetInfo GetPreset(string presetId)
        {
            if (!string.IsNullOrWhiteSpace(presetId))
            {
                string q = presetId.Trim();
                for (int i = 0; i < Presets.Length; i++)
                {
                    if (string.Equals(Presets[i].PresetId, q, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(Presets[i].DisplayName, q, StringComparison.OrdinalIgnoreCase))
                    {
                        return Presets[i];
                    }
                }
            }
            return Presets[Presets.Length - 1];
        }

        public static string GetProtocolDisplayName(ImageApiProtocol protocol)
        {
            switch (protocol)
            {
                case ImageApiProtocol.GeminiNative: return "Gemini 原生生图 (generateContent)";
                case ImageApiProtocol.OpenAiCompat: return "OpenAI 兼容 (/images/edits & generations)";
                case ImageApiProtocol.DoubaoSeedream: return "火山方舟 · 豆包 Seedream";
                case ImageApiProtocol.DashScopeWanx: return "阿里百炼 · 通义万相 (异步/多模态)";
                case ImageApiProtocol.OpenAiChatImage: return "OpenAI Chat 兼容生图 (/chat/completions)";
                default: return "OpenAI 兼容";
            }
        }

        public void ApplyPreset(string presetId)
        {
            PackagingProviderPresetInfo info = GetPreset(presetId);
            ProviderPreset = info.PresetId;
            if (!string.Equals(info.PresetId, PresetCustom, StringComparison.OrdinalIgnoreCase))
            {
                Protocol = info.Protocol;
                BaseUrl = info.DefaultBaseUrl ?? "";
                Model = info.DefaultModel ?? "";
            }
        }

        public static string SanitizeApiKey(string rawKey)
        {
            if (string.IsNullOrWhiteSpace(rawKey))
                return "";

            StringBuilder sb = new StringBuilder(rawKey.Length);
            for (int i = 0; i < rawKey.Length; i++)
            {
                char ch = rawKey[i];
                if (ch == '\r' || ch == '\n'
                    || ch == '\uFEFF' || ch == '\u200B' || ch == '\u200C'
                    || ch == '\u200D' || ch == '\u200E' || ch == '\u200F')
                {
                    continue;
                }
                if (ch == '\u00A0' || ch == '\u3000')
                    ch = ' ';
                sb.Append(ch);
            }

            string s = sb.ToString().Trim();
            bool stripped = true;
            while (stripped && s.Length > 0)
            {
                stripped = false;
                if (s.Length >= 2)
                {
                    char first = s[0];
                    char last = s[s.Length - 1];
                    if ((first == '"' && last == '"')
                        || (first == '\'' && last == '\'')
                        || (first == '`' && last == '`')
                        || (first == '\u201C' && last == '\u201D')
                        || (first == '\u2018' && last == '\u2019'))
                    {
                        s = s.Substring(1, s.Length - 2).Trim();
                        stripped = true;
                        continue;
                    }
                }
                if (s.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring("Authorization:".Length).Trim();
                    stripped = true;
                    continue;
                }
                if (s.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                    || s.StartsWith("Bearer\t", StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(6).Trim();
                    stripped = true;
                }
            }

            return s;
        }

        public void SetApiKey(string plainApiKey)
        {
            ApiKeyDecryptionFailed = false;
            ApiKeyWarning = "";

            string clean = SanitizeApiKey(plainApiKey);
            if (string.IsNullOrEmpty(clean))
            {
                EncryptedApiKey = "";
                return;
            }

            byte[] raw = Encoding.UTF8.GetBytes(clean);
            byte[] protectedBytes = ProtectedData.Protect(raw, DpapiEntropy, DataProtectionScope.CurrentUser);
            EncryptedApiKey = Convert.ToBase64String(protectedBytes);
        }

        public void ClearApiKey()
        {
            EncryptedApiKey = "";
            ApiKeyDecryptionFailed = false;
            ApiKeyWarning = "";
        }

        public string GetApiKey()
        {
            if (string.IsNullOrEmpty(EncryptedApiKey))
            {
                ApiKeyDecryptionFailed = false;
                ApiKeyWarning = "";
                return "";
            }

            byte[] protectedBytes;
            try
            {
                protectedBytes = Convert.FromBase64String(EncryptedApiKey);
            }
            catch
            {
                ApiKeyDecryptionFailed = true;
                ApiKeyWarning = "已保存的生图 API 密钥格式损坏，请重新输入并保存。";
                return "";
            }

            try
            {
                byte[] raw = ProtectedData.Unprotect(protectedBytes, DpapiEntropy, DataProtectionScope.CurrentUser);
                ApiKeyDecryptionFailed = false;
                ApiKeyWarning = "";
                return Encoding.UTF8.GetString(raw);
            }
            catch
            {
                ApiKeyDecryptionFailed = true;
                ApiKeyWarning = "已保存的生图 API 密钥无法在当前 Windows 用户下解密，请重新输入并保存。";
                return "";
            }
        }

        public bool HasOwnApiKey()
        {
            return !string.IsNullOrEmpty(GetApiKey());
        }

        public string GetMaskedApiKey()
        {
            string key = GetApiKey();
            if (string.IsNullOrEmpty(key))
                return ApiKeyDecryptionFailed ? "密钥解密失败（请重填）" : "";
            if (key.Length <= 8)
                return "••••••••";
            return key.Substring(0, 4) + "••••••" + key.Substring(key.Length - 4);
        }

        public string ResolveEffectiveApiKey(SettingsStore hostSettings, out string keySourceLabel)
        {
            string own = GetApiKey();
            if (!string.IsNullOrEmpty(own))
            {
                keySourceLabel = "独立生图密钥";
                return own;
            }

            if (ReuseMainAiKey && hostSettings != null)
            {
                string hostKey = SanitizeApiKey(hostSettings.GetApiKey());
                if (!string.IsNullOrEmpty(hostKey))
                {
                    keySourceLabel = "复用主 AI 密钥";
                    return hostKey;
                }
            }

            keySourceLabel = "未配置";
            return "";
        }

        public bool HasEffectiveApiKey(SettingsStore hostSettings)
        {
            string unused;
            return !string.IsNullOrEmpty(ResolveEffectiveApiKey(hostSettings, out unused));
        }

        public SettingsValidationResult Validate(SettingsStore hostSettings = null, bool requireApiKey = false)
        {
            SettingsValidationResult res = new SettingsValidationResult();

            string url = (BaseUrl ?? "").Trim();
            if (string.IsNullOrEmpty(url))
            {
                res.AddError("baseUrl", "请填写生图 API 的 Base URL。");
            }
            else
            {
                Uri uri;
                bool ok = Uri.TryCreate(url, UriKind.Absolute, out uri)
                    && uri != null
                    && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                    && !string.IsNullOrWhiteSpace(uri.Host);
                if (!ok)
                    res.AddError("baseUrl", "Base URL 须为有效的 http:// 或 https:// 地址。");
            }

            string model = (Model ?? "").Trim();
            if (string.IsNullOrEmpty(model))
                res.AddError("model", "请填写生图模型名称（如 gemini-2.5-flash-image / gpt-image-1）。");

            if (TimeoutSeconds < MinTimeoutSeconds || TimeoutSeconds > MaxTimeoutSeconds)
                res.AddError("timeoutSeconds", "请求超时须在 " + MinTimeoutSeconds + " 至 " + MaxTimeoutSeconds + " 秒之间。");

            if (requireApiKey)
            {
                string source;
                string key = ResolveEffectiveApiKey(hostSettings, out source);
                if (string.IsNullOrEmpty(key))
                    res.AddError("apiKey", "尚未配置可用的生图 API 密钥，请在【API】页输入独立密钥或勾选复用主 AI 密钥。");
            }

            return res;
        }

        private void Normalize()
        {
            if (SchemaVersion <= 0)
                SchemaVersion = CurrentSchemaVersion;
            if (string.IsNullOrWhiteSpace(ProviderPreset))
                ProviderPreset = PresetGeminiNative;
            if (!Enum.IsDefined(typeof(ImageApiProtocol), Protocol))
                Protocol = ImageApiProtocol.OpenAiCompat;
            BaseUrl = (BaseUrl ?? "").Trim();
            Model = (Model ?? "").Trim();
            EncryptedApiKey = EncryptedApiKey ?? "";
            ExtraHeadersJson = ExtraHeadersJson ?? "";
            if (TimeoutSeconds < MinTimeoutSeconds || TimeoutSeconds > MaxTimeoutSeconds)
                TimeoutSeconds = DefaultTimeoutSeconds;
        }

        public static PackagingApiConfigStore Load(string filePath = null)
        {
            string targetPath = string.IsNullOrWhiteSpace(filePath) ? DefaultConfigPath : filePath.Trim();
            PackagingApiConfigStore store = new PackagingApiConfigStore(targetPath);

            if (!File.Exists(targetPath))
                return store;

            try
            {
                string json = File.ReadAllText(targetPath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                    return store;

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                PackagingApiConfigStore loaded = serializer.Deserialize<PackagingApiConfigStore>(json);
                if (loaded != null)
                {
                    loaded.FilePath = targetPath;
                    loaded.Normalize();
                    // Probe readability once without throwing
                    if (!string.IsNullOrEmpty(loaded.EncryptedApiKey))
                    {
                        string unused = loaded.GetApiKey();
                        if (unused == null) { }
                    }
                    return loaded;
                }
            }
            catch (Exception ex)
            {
                store.HasLoadError = true;
                store.LoadError = "读取生图 API 配置失败，已回退默认配置：" + ex.Message;
            }

            return store;
        }

        public void Save()
        {
            Normalize();
            string targetPath = string.IsNullOrWhiteSpace(_filePath) ? DefaultConfigPath : _filePath;
            string dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            string json = serializer.Serialize(this);
            UTF8Encoding utf8NoBom = new UTF8Encoding(false);

            string tempPath = targetPath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                File.WriteAllText(tempPath, json, utf8NoBom);
                if (File.Exists(targetPath))
                {
                    try
                    {
                        File.Replace(tempPath, targetPath, null, true);
                    }
                    catch
                    {
                        File.Copy(tempPath, targetPath, true);
                        try { File.Delete(tempPath); }
                        catch { }
                    }
                }
                else
                {
                    File.Move(tempPath, targetPath);
                }
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); }
                    catch { }
                }
            }
        }

        public PackagingApiConfigStore Clone()
        {
            PackagingApiConfigStore copy = new PackagingApiConfigStore(_filePath);
            copy.SchemaVersion = SchemaVersion;
            copy.ProviderPreset = ProviderPreset;
            copy.Protocol = Protocol;
            copy.BaseUrl = BaseUrl;
            copy.Model = Model;
            copy.EncryptedApiKey = EncryptedApiKey;
            copy.ReuseMainAiKey = ReuseMainAiKey;
            copy.TimeoutSeconds = TimeoutSeconds;
            copy.ExtraHeadersJson = ExtraHeadersJson;
            return copy;
        }
    }
}
