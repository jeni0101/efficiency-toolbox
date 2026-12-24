using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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
        public const int CurrentSchemaVersion = 2;
        public const string ConfigFileName = "packaging_design_config.json";
        public const string DefaultImageModel = "gpt-image-2.6";
        public const int DefaultTimeoutSeconds = 120;
        public const int MinTimeoutSeconds = 15;
        public const int MaxTimeoutSeconds = 600;

        public const string PresetOpenAiCompat = "OpenAiCompat";
        public const string PresetGeminiNative = "GeminiNative";
        public const string PresetDoubaoSeedream = "DoubaoSeedream";
        public const string PresetDashScopeWanx = "DashScopeWanx";
        public const string PresetCustom = "Custom";

        private static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("WangStudio.Toolbox10.PackagingDesign.ApiKey.v1");

        private static readonly string[] CoreRelayModels = new string[]
        {
            "gpt-image-2.6",
            "gpt-image-1.5",
            "gpt-image-1",
            "gemini-2.5-flash-image",
            "nano-banana-2",
            "doubao-seedream-5-0",
            "flux-2-pro"
        };

        private static readonly PackagingProviderPresetInfo[] Presets = new PackagingProviderPresetInfo[]
        {
            new PackagingProviderPresetInfo
            {
                PresetId = PresetOpenAiCompat,
                DisplayName = "OpenAI 兼容 / API 中转站（推荐）",
                Protocol = ImageApiProtocol.OpenAiCompat,
                DefaultBaseUrl = "https://api.openai.com/v1",
                DefaultModel = DefaultImageModel,
                SuggestedModels = CoreRelayModels,
                Notes = "默认适配 One-API / New-API 等聚合中转站及 OpenAI 官方，默认模型 gpt-image-2.6；自动补全 /v1 且支持 /images/edits、/images/generations 与 /chat/completions 自动回退。",
                SupportsReferenceImages = true
            },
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
                    "nano-banana-2",
                    "gemini-3-pro-image-preview",
                    "gemini-2.0-flash-exp-image-generation"
                },
                Notes = "原生多图参考生图，支持产品实拍图 + Logo + 风格参考 + 刀线图同步输入（x-goog-api-key 请求头鉴权）。",
                SupportsReferenceImages = true
            },
            new PackagingProviderPresetInfo
            {
                PresetId = PresetDoubaoSeedream,
                DisplayName = "火山方舟 · 豆包 Seedream",
                Protocol = ImageApiProtocol.DoubaoSeedream,
                DefaultBaseUrl = "https://ark.cn-beijing.volces.com/api/v3",
                DefaultModel = "doubao-seedream-5-0",
                SuggestedModels = new string[]
                {
                    "doubao-seedream-5-0",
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
                DefaultModel = DefaultImageModel,
                SuggestedModels = CoreRelayModels,
                Notes = "自由选择协议类型（OpenAI 中转自动 / Chat 生图 / Gemini / 豆包 / 通义万相）并自定义任意 Base URL 与模型名。",
                SupportsReferenceImages = true
            }
        };

        private string _filePath;
        private List<string> _customModels;
        private SettingsStore _boundHostSettings;

        public int SchemaVersion { get; set; }
        public string ProviderPreset { get; set; }
        public ImageApiProtocol Protocol { get; set; }
        public string BaseUrl { get; set; }
        public string Model { get; set; }
        public string EncryptedApiKey { get; set; }
        public bool ReuseMainAiKey { get; set; }
        public int TimeoutSeconds { get; set; }
        public string ExtraHeadersJson { get; set; }

        public List<string> CustomModels
        {
            get
            {
                if (_customModels == null)
                    _customModels = new List<string>();
                return _customModels;
            }
            set
            {
                _customModels = CleanModelList(value);
            }
        }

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

        [ScriptIgnore]
        public bool IsHostBacked
        {
            get { return _boundHostSettings != null; }
        }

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
            ProviderPreset = PresetOpenAiCompat;
            Protocol = ImageApiProtocol.OpenAiCompat;
            BaseUrl = "https://api.openai.com/v1";
            Model = DefaultImageModel;
            EncryptedApiKey = "";
            ReuseMainAiKey = false;
            TimeoutSeconds = DefaultTimeoutSeconds;
            ExtraHeadersJson = "";
            _customModels = new List<string>();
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

        public static ImageApiProtocol ParseProtocol(string rawProtocol)
        {
            if (string.IsNullOrWhiteSpace(rawProtocol))
                return ImageApiProtocol.OpenAiCompat;

            string p = rawProtocol.Trim();
            if (string.Equals(p, SettingsStore.ImageProtocolOpenAiChatImage, StringComparison.OrdinalIgnoreCase))
                return ImageApiProtocol.OpenAiChatImage;
            if (string.Equals(p, SettingsStore.ImageProtocolGeminiNative, StringComparison.OrdinalIgnoreCase))
                return ImageApiProtocol.GeminiNative;
            if (string.Equals(p, SettingsStore.ImageProtocolDoubaoSeedream, StringComparison.OrdinalIgnoreCase))
                return ImageApiProtocol.DoubaoSeedream;
            if (string.Equals(p, SettingsStore.ImageProtocolDashScopeWanx, StringComparison.OrdinalIgnoreCase))
                return ImageApiProtocol.DashScopeWanx;
            return ImageApiProtocol.OpenAiCompat;
        }

        public static PackagingApiConfigStore FromHostSettings(SettingsStore hostSettings)
        {
            PackagingApiConfigStore store = new PackagingApiConfigStore();
            if (hostSettings != null)
                store.SyncFromHostSettings(hostSettings);
            return store;
        }

        public void SyncFromHostSettings(SettingsStore hostSettings)
        {
            if (hostSettings == null)
                return;

            _boundHostSettings = hostSettings;
            ProviderPreset = string.IsNullOrWhiteSpace(hostSettings.ImageProviderPreset)
                ? PresetOpenAiCompat
                : hostSettings.ImageProviderPreset.Trim();
            Protocol = ParseProtocol(hostSettings.ImageApiProtocol);
            BaseUrl = (hostSettings.ImageBaseUrl ?? "").Trim();
            Model = string.IsNullOrWhiteSpace(hostSettings.ImageModel)
                ? DefaultImageModel
                : hostSettings.ImageModel.Trim();
            ReuseMainAiKey = hostSettings.ImageReuseMainAiKey;
            TimeoutSeconds = hostSettings.ImageTimeoutSeconds;
            CustomModels = hostSettings.ImageCustomModels != null
                ? new List<string>(hostSettings.ImageCustomModels)
                : new List<string>();
            EncryptedApiKey = "";
            ApiKeyDecryptionFailed = hostSettings.ImageApiKeyDecryptionFailed;
            ApiKeyWarning = hostSettings.ImageApiKeyWarning ?? "";
            Normalize();
        }

        public static string GetProtocolDisplayName(ImageApiProtocol protocol)
        {
            switch (protocol)
            {
                case ImageApiProtocol.OpenAiCompat: return "OpenAI 兼容 / 中转站自动 (/images & /chat)";
                case ImageApiProtocol.OpenAiChatImage: return "OpenAI Chat 中转生图 (/chat/completions)";
                case ImageApiProtocol.GeminiNative: return "Gemini 原生生图 (generateContent)";
                case ImageApiProtocol.DoubaoSeedream: return "火山方舟 · 豆包 Seedream";
                case ImageApiProtocol.DashScopeWanx: return "阿里百炼 · 通义万相 (异步/多模态)";
                default: return "OpenAI 兼容 / 中转站自动";
            }
        }

        /// <summary>
        /// Normalizes any OpenAI-compatible or relay Base URL into a clean versioned root
        /// (e.g. https://api.relay.com -> https://api.relay.com/v1; strips /images/generations,
        /// /images/edits, /chat/completions, /models and collapses duplicate /v1/v1 segments).
        /// </summary>
        public static string NormalizeRelayBaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return "";

            string s = url.Trim();
            int queryIdx = s.IndexOf('?');
            if (queryIdx > 0)
                s = s.Substring(0, queryIdx);
            int hashIdx = s.IndexOf('#');
            if (hashIdx > 0)
                s = s.Substring(0, hashIdx);

            s = s.TrimEnd('/');
            if (s.Length == 0)
                return "";

            string[] endpointSuffixes = new string[]
            {
                "/images/generations",
                "/images/edits",
                "/images/variations",
                "/chat/completions",
                "/completions",
                "/responses",
                "/models"
            };

            bool stripped = true;
            while (stripped)
            {
                stripped = false;
                for (int i = 0; i < endpointSuffixes.Length; i++)
                {
                    if (s.EndsWith(endpointSuffixes[i], StringComparison.OrdinalIgnoreCase))
                    {
                        s = s.Substring(0, s.Length - endpointSuffixes[i].Length).TrimEnd('/');
                        stripped = true;
                    }
                }
            }

            // Collapse accidental repeated /v1/v1 segments
            while (s.EndsWith("/v1/v1", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - 3).TrimEnd('/');
            }

            // Preserve explicit versioned paths (/v1, /v2, /v3, /v4, /v1beta, /v1beta/openai, /compatible-mode/v1)
            if (Regex.IsMatch(s, @"/v\d+(?:alpha|beta)?(?:/openai)?$", RegexOptions.IgnoreCase))
                return s;

            return s + "/v1";
        }

        public void ApplyPreset(string presetId)
        {
            PackagingProviderPresetInfo info = GetPreset(presetId);
            ProviderPreset = info.PresetId;
            if (!string.Equals(info.PresetId, PresetCustom, StringComparison.OrdinalIgnoreCase))
            {
                Protocol = info.Protocol;
                BaseUrl = info.DefaultBaseUrl ?? "";
                Model = info.DefaultModel ?? DefaultImageModel;
            }
        }

        public bool AddCustomModel(string modelName)
        {
            string clean = (modelName ?? "").Trim();
            if (string.IsNullOrEmpty(clean))
                return false;

            if (_customModels == null)
                _customModels = new List<string>();

            for (int i = 0; i < _customModels.Count; i++)
            {
                if (string.Equals(_customModels[i], clean, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            _customModels.Add(clean);
            return true;
        }

        public bool RemoveCustomModel(string modelName)
        {
            string clean = (modelName ?? "").Trim();
            if (string.IsNullOrEmpty(clean) || _customModels == null)
                return false;

            for (int i = 0; i < _customModels.Count; i++)
            {
                if (string.Equals(_customModels[i], clean, StringComparison.OrdinalIgnoreCase))
                {
                    _customModels.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        public List<string> GetAllSuggestedModels()
        {
            List<string> result = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            bool useCoreFirst = string.Equals(ProviderPreset, PresetOpenAiCompat, StringComparison.OrdinalIgnoreCase)
                || string.Equals(ProviderPreset, PresetCustom, StringComparison.OrdinalIgnoreCase)
                || Protocol == ImageApiProtocol.OpenAiCompat
                || Protocol == ImageApiProtocol.OpenAiChatImage;

            if (useCoreFirst)
            {
                for (int i = 0; i < CoreRelayModels.Length; i++)
                {
                    if (seen.Add(CoreRelayModels[i]))
                        result.Add(CoreRelayModels[i]);
                }
            }
            else
            {
                PackagingProviderPresetInfo preset = GetPreset(ProviderPreset);
                if (preset != null && preset.SuggestedModels != null)
                {
                    for (int i = 0; i < preset.SuggestedModels.Length; i++)
                    {
                        string m = (preset.SuggestedModels[i] ?? "").Trim();
                        if (!string.IsNullOrEmpty(m) && seen.Add(m))
                            result.Add(m);
                    }
                }
            }

            if (_customModels != null)
            {
                for (int i = 0; i < _customModels.Count; i++)
                {
                    string m = (_customModels[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(m) && seen.Add(m))
                        result.Add(m);
                }
            }

            return result;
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
            _boundHostSettings = null;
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
            _boundHostSettings = null;
            EncryptedApiKey = "";
            ApiKeyDecryptionFailed = false;
            ApiKeyWarning = "";
        }

        public string GetApiKey()
        {
            if (_boundHostSettings != null)
            {
                string hostOwn = SanitizeApiKey(_boundHostSettings.GetImageApiKey());
                ApiKeyDecryptionFailed = _boundHostSettings.ImageApiKeyDecryptionFailed;
                ApiKeyWarning = _boundHostSettings.ImageApiKeyWarning ?? "";
                return hostOwn;
            }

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
            if (_boundHostSettings != null)
                return _boundHostSettings.HasOwnImageApiKey();
            return !string.IsNullOrEmpty(GetApiKey());
        }

        public string GetMaskedApiKey()
        {
            if (_boundHostSettings != null)
                return _boundHostSettings.GetMaskedImageApiKey();

            string key = GetApiKey();
            if (string.IsNullOrEmpty(key))
                return ApiKeyDecryptionFailed ? "密钥解密失败（请重填）" : "";
            if (key.Length <= 8)
                return "••••••••";
            return key.Substring(0, 4) + "••••••" + key.Substring(key.Length - 4);
        }

        public string ResolveEffectiveApiKey(SettingsStore hostSettings, out string keySourceLabel)
        {
            SettingsStore effectiveHost = hostSettings ?? _boundHostSettings;

            if (effectiveHost != null)
            {
                string hostSource;
                string hostImageKey = SanitizeApiKey(effectiveHost.ResolveEffectiveImageApiKey(out hostSource));
                if (!string.IsNullOrEmpty(hostImageKey))
                {
                    keySourceLabel = string.IsNullOrWhiteSpace(hostSource) ? "统一生图密钥" : hostSource;
                    return hostImageKey;
                }
                if (_boundHostSettings != null)
                {
                    keySourceLabel = "未配置";
                    return "";
                }
            }

            string own = GetApiKey();
            if (!string.IsNullOrEmpty(own))
            {
                keySourceLabel = "独立生图密钥";
                return own;
            }

            if (ReuseMainAiKey && effectiveHost != null)
            {
                string hostKey = SanitizeApiKey(effectiveHost.GetApiKey());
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
                res.AddError("baseUrl", "请填写生图 API 的 Base URL（如 https://你的中转域名/v1）。");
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
                res.AddError("model", "请填写生图模型名称（如 gpt-image-2.6 / gemini-2.5-flash-image）。");

            if (TimeoutSeconds < MinTimeoutSeconds || TimeoutSeconds > MaxTimeoutSeconds)
                res.AddError("timeoutSeconds", "请求超时须在 " + MinTimeoutSeconds + " 至 " + MaxTimeoutSeconds + " 秒之间。");

            if (requireApiKey)
            {
                string source;
                string key = ResolveEffectiveApiKey(hostSettings, out source);
                if (string.IsNullOrEmpty(key))
                    res.AddError("apiKey", "尚未配置可用的生图 API 密钥，请前往「设置 → AI → 生图 API」输入中转站密钥或勾选复用主 AI 密钥。");
            }

            return res;
        }

        private static List<string> CleanModelList(IEnumerable<string> raw)
        {
            List<string> list = new List<string>();
            if (raw == null)
                return list;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string item in raw)
            {
                string clean = (item ?? "").Trim();
                if (!string.IsNullOrEmpty(clean) && seen.Add(clean))
                    list.Add(clean);
            }
            return list;
        }

        private void Normalize()
        {
            if (SchemaVersion <= 0)
                SchemaVersion = CurrentSchemaVersion;
            if (string.IsNullOrWhiteSpace(ProviderPreset))
                ProviderPreset = PresetOpenAiCompat;
            if (!Enum.IsDefined(typeof(ImageApiProtocol), Protocol))
                Protocol = ImageApiProtocol.OpenAiCompat;
            BaseUrl = (BaseUrl ?? "").Trim();
            Model = (Model ?? "").Trim();
            if (string.IsNullOrEmpty(Model))
                Model = DefaultImageModel;
            EncryptedApiKey = EncryptedApiKey ?? "";
            ExtraHeadersJson = ExtraHeadersJson ?? "";
            _customModels = CleanModelList(_customModels);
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
            SchemaVersion = CurrentSchemaVersion;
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
            copy.CustomModels = _customModels != null ? new List<string>(_customModels) : new List<string>();
            copy._boundHostSettings = _boundHostSettings;
            return copy;
        }
    }
}
