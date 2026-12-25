using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using Microsoft.Win32;

namespace Toolbox.Core
{
    public sealed class ImportantSettingsDraft
    {
        public string DefaultOutputRoot { get; set; }
        public string ConflictPolicy { get; set; }
        public string ProviderPreset { get; set; }
        public string BaseUrl { get; set; }
        public string Model { get; set; }
        public bool UpdateApiKey { get; set; }
        public string PlainApiKey { get; set; }
        public string ExecutionMode { get; set; }
        public int AiTimeoutSeconds { get; set; }
        public int AiMaxToolRounds { get; set; }
        public bool AiAllowWorkspaceVision { get; set; }

        public ImportantSettingsDraft()
        {
            DefaultOutputRoot = "";
            ConflictPolicy = SettingsStore.ConflictAutoSuffix;
            ProviderPreset = "DeepSeek";
            BaseUrl = "";
            Model = "";
            UpdateApiKey = false;
            PlainApiKey = "";
            ExecutionMode = SettingsStore.ModeConfirmBeforeWrite;
            AiTimeoutSeconds = SettingsStore.DefaultAiTimeoutSeconds;
            AiMaxToolRounds = SettingsStore.DefaultAiMaxToolRounds;
            AiAllowWorkspaceVision = true;
        }
    }

    public sealed class ImageApiSettingsDraft
    {
        public string ImageProviderPreset { get; set; }
        public string ImageApiProtocol { get; set; }
        public string ImageBaseUrl { get; set; }
        public string ImageModel { get; set; }
        public bool UpdateImageApiKey { get; set; }
        public string PlainImageApiKey { get; set; }
        public bool ImageReuseMainAiKey { get; set; }
        public int ImageTimeoutSeconds { get; set; }
        public List<string> ImageCustomModels { get; set; }

        public ImageApiSettingsDraft()
        {
            ImageProviderPreset = SettingsStore.ImagePresetOpenAiCompat;
            ImageApiProtocol = SettingsStore.ImageProtocolOpenAiCompat;
            ImageBaseUrl = SettingsStore.DefaultImageBaseUrl;
            ImageModel = SettingsStore.DefaultImageModel;
            UpdateImageApiKey = false;
            PlainImageApiKey = "";
            ImageReuseMainAiKey = false;
            ImageTimeoutSeconds = SettingsStore.DefaultImageTimeoutSeconds;
            ImageCustomModels = new List<string>();
        }
    }

    public sealed class SettingsStore
    {
        public const string ModeConfirmBeforeWrite = "ConfirmBeforeWrite";
        public const string ModeAuto = "Auto";

        public const string ThemeLight = "Light";
        public const string ThemeDark = "Dark";
        public const string ThemeSystem = "System";

        public const string DockSideRight = "Right";
        public const string DockSideLeft = "Left";

        public const string ConflictAutoSuffix = "AutoSuffix";
        public const string ConflictOverwrite = "Overwrite";
        public const string ConflictSkip = "Skip";

        public const int CurrentSchemaVersion = 7;
        public const int DefaultAiTimeoutSeconds = 90;
        public const int MinAiTimeoutSeconds = 5;
        public const int MaxAiTimeoutSeconds = 600;
        public const int DefaultAiMaxToolRounds = 16;
        public const int MinAiMaxToolRounds = 1;
        public const int MaxAiMaxToolRounds = 32;

        // Unified Image / Relay API Constants
        public const string ImagePresetOpenAiCompat = "OpenAiCompat";
        public const string ImagePresetGeminiNative = "GeminiNative";
        public const string ImagePresetDoubaoSeedream = "DoubaoSeedream";
        public const string ImagePresetDashScopeWanx = "DashScopeWanx";
        public const string ImagePresetCustom = "Custom";

        public const string ImageProtocolOpenAiCompat = "OpenAiCompat";
        public const string ImageProtocolOpenAiChatImage = "OpenAiChatImage";
        public const string ImageProtocolGeminiNative = "GeminiNative";
        public const string ImageProtocolDoubaoSeedream = "DoubaoSeedream";
        public const string ImageProtocolDashScopeWanx = "DashScopeWanx";

        public const string DefaultImageModel = "gpt-image-2.6";
        public const string DefaultImageBaseUrl = "https://api.openai.com/v1";
        public const int DefaultImageTimeoutSeconds = 120;
        public const int MinImageTimeoutSeconds = 15;
        public const int MaxImageTimeoutSeconds = 600;

        public const string EnvSettingsPath = "TOOLBOX_SETTINGS_PATH";
        public const string EnvConfigDir = "TOOLBOX_CONFIG_DIR";
        public const string EnvLocalAppData = "TOOLBOX_LOCALAPPDATA";
        public const string LegacyEnvSettingsPath70 = "TOOLBOX70_SETTINGS_PATH";
        public const string LegacyEnvConfigDir70 = "TOOLBOX70_CONFIG_DIR";
        public const string LegacyEnvLocalAppData70 = "TOOLBOX70_LOCALAPPDATA";

        public const double DefaultCompactWidth = 360.0;
        public const double MinCompactWidth = 320.0;
        public const double MaxCompactWidth = 760.0;
        public const double DefaultCompactHeight = 0.0;
        public const double MinCompactHeight = 540.0;
        public const double MaxCompactHeight = 960.0;
        public const double DefaultWorkspaceWidth = 1240.0;
        public const double DefaultWorkspaceHeight = 0.0;
        public const double DefaultAiDockWidth = 0.0;
        public const double MinAiDockWidth = 300.0;
        public const double MaxAiDockWidth = 640.0;

        // Preserve DPAPI entropy strings untouched for 6.0-flash / 5.0 / 4.8 compatibility
        private static readonly byte[] DpapiEntropy60 = Encoding.UTF8.GetBytes("WangStudio.Toolbox60Flash.ApiKey.v1");
        private static readonly byte[] LegacyDpapiEntropy50 = Encoding.UTF8.GetBytes("WangStudio.Toolbox50.ApiKey.v1");
        private static readonly byte[] LegacyDpapiEntropy48 = Encoding.UTF8.GetBytes("WangStudio.Toolbox48.ApiKey.v1");

        // Dedicated DPAPI entropy for unified Image API key + legacy packaging plugin migration entropy
        private static readonly byte[] ImageApiDpapiEntropy = Encoding.UTF8.GetBytes("WangStudio.Toolbox10.ImageApi.ApiKey.v1");
        private static readonly byte[] LegacyPackagingDpapiEntropy = Encoding.UTF8.GetBytes("WangStudio.Toolbox10.PackagingDesign.ApiKey.v1");

        private static readonly string[] CoreRelayImageModels = new string[]
        {
            "gpt-image-2.6",
            "gpt-image-2.5-sunburst",
            "gpt-image-2.5-flare",
            "gemini-3.1-flash-image",
            "gemini-nano-banana-2.1",
            "gemini-2.5-flash-image",
            "doubao-seedream-5-5-261028",
            "wan2.6-image"
        };

        private static readonly string[] GeminiSuggestedImageModels = new string[]
        {
            "gemini-3.1-flash-image",
            "gemini-nano-banana-2.1",
            "gemini-2.5-flash-image"
        };

        private static readonly string[] DoubaoSuggestedImageModels = new string[]
        {
            "doubao-seedream-5-5-261028",
            "doubao-seedream-5-0-260128",
            "doubao-seedream-4-5"
        };

        private static readonly string[] DashScopeSuggestedImageModels = new string[]
        {
            "wan2.6-image",
            "wan2.7-image-pro"
        };

        private static readonly string[] PresetNames = new string[]
        {
            "DeepSeek",
            "Qwen",
            "OpenAI",
            "Gemini",
            "Ollama",
            "LMStudio",
            "Custom"
        };

        private string _filePath;
        private bool _decryptedWithLegacyEntropy;
        private bool _imageDecryptedWithLegacyEntropy;
        private string _themeMode;
        private bool _isDarkTheme;
        private string _layoutDockSide;
        private List<string> _imageCustomModels;

        public event Action<SettingsStore, string> Changed;

        public int SchemaVersion { get; set; }
        public string MigratedFromVersion { get; set; }
        public string BackupFilePath { get; set; }
        public string Backup50FilePath { get; set; }

        // Important / Validated Configuration
        public string ProviderPreset { get; set; }
        public string BaseUrl { get; set; }
        public string Model { get; set; }
        public string EncryptedApiKey { get; set; }
        public string ExecutionMode { get; set; }
        public int AiTimeoutSeconds { get; set; }
        public int AiMaxToolRounds { get; set; }
        public bool AiAllowWorkspaceVision { get; set; }
        public string DefaultOutputRoot { get; set; }
        public string ConflictPolicy { get; set; }

        // Unified Image / Relay API Configuration
        public string ImageProviderPreset { get; set; }
        public string ImageApiProtocol { get; set; }
        public string ImageBaseUrl { get; set; }
        public string ImageModel { get; set; }
        public string ImageEncryptedApiKey { get; set; }
        public bool ImageReuseMainAiKey { get; set; }
        public int ImageTimeoutSeconds { get; set; }
        public bool ImageLegacyConfigMigrated { get; set; }

        public List<string> ImageCustomModels
        {
            get
            {
                if (_imageCustomModels == null)
                    _imageCustomModels = new List<string>();
                return _imageCustomModels;
            }
            set
            {
                _imageCustomModels = CleanImageModelList(value);
            }
        }

        // General / Instant-Apply Options
        public string ThemeMode
        {
            get
            {
                if (!string.IsNullOrEmpty(_themeMode))
                    return _themeMode;
                return _isDarkTheme ? ThemeDark : ThemeLight;
            }
            set
            {
                string norm = NormalizeThemeMode(value);
                _themeMode = norm;
                if (string.Equals(norm, ThemeDark, StringComparison.OrdinalIgnoreCase))
                    _isDarkTheme = true;
                else if (string.Equals(norm, ThemeLight, StringComparison.OrdinalIgnoreCase))
                    _isDarkTheme = false;
            }
        }

        public bool IsDarkTheme
        {
            get { return _isDarkTheme; }
            set
            {
                _isDarkTheme = value;
                if (!string.Equals(_themeMode, ThemeSystem, StringComparison.OrdinalIgnoreCase))
                    _themeMode = value ? ThemeDark : ThemeLight;
            }
        }

        public string LayoutDockSide
        {
            get { return string.IsNullOrEmpty(_layoutDockSide) ? DockSideRight : _layoutDockSide; }
            set { _layoutDockSide = NormalizeLayoutDockSide(value); }
        }

        [ScriptIgnore]
        public bool IsMirroredLayout
        {
            get { return string.Equals(LayoutDockSide, DockSideLeft, StringComparison.OrdinalIgnoreCase); }
            set { LayoutDockSide = value ? DockSideLeft : DockSideRight; }
        }

        public ShellDockSide GetShellDockSide()
        {
            return IsMirroredLayout ? ShellDockSide.Left : ShellDockSide.Right;
        }

        public bool ReduceMotion { get; set; }
        public bool ConfirmOnCloseBusy { get; set; }
        public List<string> PinnedPlugins { get; set; }
        public bool SidebarCollapsed { get; set; }
        public double CompactWidth { get; set; }
        public double CompactHeight { get; set; }
        public double LastWorkspaceWidth { get; set; }
        public double LastWorkspaceHeight { get; set; }
        public double AiDockWidth { get; set; }
        public string LastMonitorDeviceName { get; set; }
        public List<string> RecentPrompts { get; set; }

        // Plugin Defaults (ONLY for creating new tasks; existing tasks keep their snapshot)
        public Dictionary<string, Dictionary<string, object>> PluginDefaults { get; set; }

        // Persisted Recent Tasks
        public List<RecentTaskRecord> RecentTasks { get; set; }

        [ScriptIgnore]
        public string FilePath
        {
            get { return _filePath; }
            set { _filePath = value; }
        }

        [ScriptIgnore]
        public bool HasLoadError { get; private set; }

        [ScriptIgnore]
        public string LoadError { get; private set; }

        [ScriptIgnore]
        public bool MigrationFailed { get; private set; }

        [ScriptIgnore]
        public string MigrationError { get; private set; }

        [ScriptIgnore]
        public bool IsUsingFallbackDefaults { get; private set; }

        [ScriptIgnore]
        public bool ApiKeyDecryptionFailed { get; private set; }

        [ScriptIgnore]
        public string ApiKeyWarning { get; private set; }

        [ScriptIgnore]
        public bool ImageApiKeyDecryptionFailed { get; private set; }

        [ScriptIgnore]
        public string ImageApiKeyWarning { get; private set; }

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

        private static string GetEffectiveLocalAppDataRoot()
        {
            string overrideLocal = GetEnvWithFallback(EnvLocalAppData, LegacyEnvLocalAppData70);
            if (!string.IsNullOrWhiteSpace(overrideLocal))
                return overrideLocal;
            return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }

        private static bool HasDirectConfigOverride()
        {
            return !string.IsNullOrWhiteSpace(GetEnvWithFallback(EnvSettingsPath, LegacyEnvSettingsPath70))
                || !string.IsNullOrWhiteSpace(GetEnvWithFallback(EnvConfigDir, LegacyEnvConfigDir70));
        }

        public static string DefaultPath
        {
            get
            {
                string explicitFile = GetEnvWithFallback(EnvSettingsPath, LegacyEnvSettingsPath70);
                if (!string.IsNullOrWhiteSpace(explicitFile))
                    return explicitFile;
                string explicitDir = GetEnvWithFallback(EnvConfigDir, LegacyEnvConfigDir70);
                if (!string.IsNullOrWhiteSpace(explicitDir))
                    return Path.Combine(explicitDir, ToolboxIdentity.SettingsFileName);
                string localAppData = GetEffectiveLocalAppDataRoot();
                return Path.Combine(localAppData, ToolboxIdentity.CompanyName, ToolboxIdentity.SettingsDirName, ToolboxIdentity.SettingsFileName);
            }
        }

        public static string Backup70Path
        {
            get
            {
                string localAppData = GetEffectiveLocalAppDataRoot();
                return Path.Combine(localAppData, ToolboxIdentity.CompanyName, ToolboxIdentity.SettingsDirName, ToolboxIdentity.Backup70FileName);
            }
        }

        public static string Backup60FlashPath
        {
            get
            {
                string localAppData = GetEffectiveLocalAppDataRoot();
                return Path.Combine(localAppData, ToolboxIdentity.CompanyName, ToolboxIdentity.SettingsDirName, ToolboxIdentity.Backup60FlashFileName);
            }
        }

        public static string Backup50Path
        {
            get
            {
                string localAppData = GetEffectiveLocalAppDataRoot();
                return Path.Combine(localAppData, ToolboxIdentity.CompanyName, ToolboxIdentity.SettingsDirName, ToolboxIdentity.Backup50FileName);
            }
        }

        public static string LegacyPath70
        {
            get
            {
                string localAppData = GetEffectiveLocalAppDataRoot();
                return Path.Combine(localAppData, ToolboxIdentity.CompanyName, ToolboxIdentity.LegacySettingsDirName70, ToolboxIdentity.SettingsFileName);
            }
        }

        public static string LegacyPath60Flash
        {
            get
            {
                string localAppData = GetEffectiveLocalAppDataRoot();
                return Path.Combine(localAppData, ToolboxIdentity.CompanyName, ToolboxIdentity.LegacySettingsDirName60Flash, ToolboxIdentity.SettingsFileName);
            }
        }

        public static string LegacyPath50
        {
            get
            {
                string localAppData = GetEffectiveLocalAppDataRoot();
                return Path.Combine(localAppData, ToolboxIdentity.CompanyName, ToolboxIdentity.LegacySettingsDirName50, ToolboxIdentity.SettingsFileName);
            }
        }

        public static string LegacyPath48
        {
            get
            {
                string localAppData = GetEffectiveLocalAppDataRoot();
                return Path.Combine(localAppData, ToolboxIdentity.CompanyName, ToolboxIdentity.LegacySettingsDirName48, ToolboxIdentity.SettingsFileName);
            }
        }

        public SettingsStore()
            : this(DefaultPath)
        {
        }

        public SettingsStore(string filePath)
        {
            _filePath = string.IsNullOrEmpty(filePath) ? DefaultPath : filePath;
            SchemaVersion = CurrentSchemaVersion;
            MigratedFromVersion = "";
            BackupFilePath = "";
            Backup50FilePath = "";
            ProviderPreset = "DeepSeek";
            BaseUrl = "https://api.deepseek.com/v1";
            Model = "deepseek-chat";
            EncryptedApiKey = "";
            ExecutionMode = ModeConfirmBeforeWrite;
            AiTimeoutSeconds = DefaultAiTimeoutSeconds;
            AiMaxToolRounds = DefaultAiMaxToolRounds;
            AiAllowWorkspaceVision = true;
            _themeMode = ThemeDark;
            _isDarkTheme = true;
            _layoutDockSide = DockSideRight;
            ReduceMotion = false;
            ConfirmOnCloseBusy = true;
            DefaultOutputRoot = "";
            ConflictPolicy = ConflictAutoSuffix;
            PinnedPlugins = new List<string>();
            SidebarCollapsed = true;
            CompactWidth = DefaultCompactWidth;
            CompactHeight = DefaultCompactHeight;
            LastWorkspaceWidth = DefaultWorkspaceWidth;
            LastWorkspaceHeight = DefaultWorkspaceHeight;
            AiDockWidth = DefaultAiDockWidth;
            LastMonitorDeviceName = "";
            RecentPrompts = new List<string>();
            PluginDefaults = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            RecentTasks = new List<RecentTaskRecord>();
            HasLoadError = false;
            LoadError = "";
            MigrationFailed = false;
            MigrationError = "";
            IsUsingFallbackDefaults = false;
            ApiKeyDecryptionFailed = false;
            ApiKeyWarning = "";
            ImageProviderPreset = ImagePresetOpenAiCompat;
            ImageApiProtocol = ImageProtocolOpenAiCompat;
            ImageBaseUrl = DefaultImageBaseUrl;
            ImageModel = DefaultImageModel;
            ImageEncryptedApiKey = "";
            ImageReuseMainAiKey = false;
            ImageTimeoutSeconds = DefaultImageTimeoutSeconds;
            ImageLegacyConfigMigrated = false;
            _imageCustomModels = new List<string>();
            ImageApiKeyDecryptionFailed = false;
            ImageApiKeyWarning = "";
        }

        public static string[] GetPresetNames()
        {
            string[] copy = new string[PresetNames.Length];
            Array.Copy(PresetNames, copy, PresetNames.Length);
            return copy;
        }

        public static bool TryGetPresetDefaults(string presetName, out string baseUrl, out string model)
        {
            baseUrl = "";
            model = "";
            if (string.IsNullOrWhiteSpace(presetName))
                return false;

            if (string.Equals(presetName, "DeepSeek", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl = "https://api.deepseek.com/v1";
                model = "deepseek-chat";
                return true;
            }
            if (string.Equals(presetName, "Qwen", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl = "https://dashscope.aliyuncs.com/compatible-mode/v1";
                model = "qwen-plus";
                return true;
            }
            if (string.Equals(presetName, "OpenAI", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl = "https://api.openai.com/v1";
                model = "gpt-4o-mini";
                return true;
            }
            if (string.Equals(presetName, "Gemini", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl = "https://generativelanguage.googleapis.com/v1beta/openai";
                model = "gemini-2.0-flash";
                return true;
            }
            if (string.Equals(presetName, "Ollama", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl = "http://localhost:11434/v1";
                model = "qwen2.5:7b";
                return true;
            }
            if (string.Equals(presetName, "LMStudio", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(presetName, "LM Studio", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl = "http://localhost:1234/v1";
                model = "local-model";
                return true;
            }
            if (string.Equals(presetName, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        public void ApplyPreset(string presetName)
        {
            if (string.IsNullOrWhiteSpace(presetName))
                return;

            string normalized = presetName.Trim();
            if (string.Equals(normalized, "LM Studio", StringComparison.OrdinalIgnoreCase))
                normalized = "LMStudio";

            string baseUrl;
            string model;
            if (!TryGetPresetDefaults(normalized, out baseUrl, out model))
                return;

            ProviderPreset = normalized;
            if (!string.Equals(normalized, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                BaseUrl = baseUrl;
                Model = model;
            }
        }

        public void SetApiKey(string plain)
        {
            _decryptedWithLegacyEntropy = false;
            ApiKeyDecryptionFailed = false;
            ApiKeyWarning = "";
            if (string.IsNullOrEmpty(plain))
            {
                EncryptedApiKey = "";
                return;
            }

            byte[] raw = Encoding.UTF8.GetBytes(plain);
            byte[] protectedBytes = ProtectedData.Protect(raw, DpapiEntropy60, DataProtectionScope.CurrentUser);
            EncryptedApiKey = Convert.ToBase64String(protectedBytes);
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
                ApiKeyWarning = "已保存的 API 密钥无法在当前环境解密，请在设置中重新输入并保存 API 密钥。";
                return "";
            }

            try
            {
                byte[] raw = ProtectedData.Unprotect(protectedBytes, DpapiEntropy60, DataProtectionScope.CurrentUser);
                _decryptedWithLegacyEntropy = false;
                ApiKeyDecryptionFailed = false;
                ApiKeyWarning = "";
                return Encoding.UTF8.GetString(raw);
            }
            catch
            {
            }

            try
            {
                byte[] raw50 = ProtectedData.Unprotect(protectedBytes, LegacyDpapiEntropy50, DataProtectionScope.CurrentUser);
                _decryptedWithLegacyEntropy = true;
                ApiKeyDecryptionFailed = false;
                ApiKeyWarning = "";
                return Encoding.UTF8.GetString(raw50);
            }
            catch
            {
            }

            try
            {
                byte[] raw48 = ProtectedData.Unprotect(protectedBytes, LegacyDpapiEntropy48, DataProtectionScope.CurrentUser);
                _decryptedWithLegacyEntropy = true;
                ApiKeyDecryptionFailed = false;
                ApiKeyWarning = "";
                return Encoding.UTF8.GetString(raw48);
            }
            catch
            {
                ApiKeyDecryptionFailed = true;
                ApiKeyWarning = "已保存的 API 密钥无法在当前环境解密，请在设置中重新输入并保存 API 密钥。";
                return "";
            }
        }

        public bool CheckApiKeyReadability()
        {
            if (string.IsNullOrEmpty(EncryptedApiKey))
            {
                ApiKeyDecryptionFailed = false;
                ApiKeyWarning = "";
                return true;
            }
            string unused = GetApiKey();
            return !ApiKeyDecryptionFailed && !string.IsNullOrEmpty(unused);
        }

        public bool HasApiKey()
        {
            return !string.IsNullOrEmpty(GetApiKey());
        }

        // ---------------- Unified Image / Relay API Helpers ----------------

        public static string NormalizeImageProviderPreset(string presetId)
        {
            if (string.IsNullOrWhiteSpace(presetId))
                return ImagePresetOpenAiCompat;
            string q = presetId.Trim();
            if (string.Equals(q, ImagePresetOpenAiCompat, StringComparison.OrdinalIgnoreCase)
                || q.IndexOf("OpenAI 兼容", StringComparison.OrdinalIgnoreCase) >= 0
                || q.IndexOf("中转", StringComparison.OrdinalIgnoreCase) >= 0)
                return ImagePresetOpenAiCompat;
            if (string.Equals(q, ImagePresetGeminiNative, StringComparison.OrdinalIgnoreCase)
                || q.IndexOf("Gemini", StringComparison.OrdinalIgnoreCase) >= 0
                || q.IndexOf("Nano Banana", StringComparison.OrdinalIgnoreCase) >= 0)
                return ImagePresetGeminiNative;
            if (string.Equals(q, ImagePresetDoubaoSeedream, StringComparison.OrdinalIgnoreCase)
                || q.IndexOf("Seedream", StringComparison.OrdinalIgnoreCase) >= 0
                || q.IndexOf("豆包", StringComparison.OrdinalIgnoreCase) >= 0
                || q.IndexOf("火山", StringComparison.OrdinalIgnoreCase) >= 0)
                return ImagePresetDoubaoSeedream;
            if (string.Equals(q, ImagePresetDashScopeWanx, StringComparison.OrdinalIgnoreCase)
                || q.IndexOf("万相", StringComparison.OrdinalIgnoreCase) >= 0
                || q.IndexOf("百炼", StringComparison.OrdinalIgnoreCase) >= 0
                || q.IndexOf("Wanx", StringComparison.OrdinalIgnoreCase) >= 0)
                return ImagePresetDashScopeWanx;
            if (string.Equals(q, ImagePresetCustom, StringComparison.OrdinalIgnoreCase)
                || q.IndexOf("自定义", StringComparison.OrdinalIgnoreCase) >= 0)
                return ImagePresetCustom;
            return ImagePresetOpenAiCompat;
        }

        public static string NormalizeImageApiProtocol(string protocol)
        {
            if (string.IsNullOrWhiteSpace(protocol))
                return ImageProtocolOpenAiCompat;
            string q = protocol.Trim();
            if (string.Equals(q, ImageProtocolOpenAiCompat, StringComparison.OrdinalIgnoreCase))
                return ImageProtocolOpenAiCompat;
            if (string.Equals(q, ImageProtocolOpenAiChatImage, StringComparison.OrdinalIgnoreCase))
                return ImageProtocolOpenAiChatImage;
            if (string.Equals(q, ImageProtocolGeminiNative, StringComparison.OrdinalIgnoreCase))
                return ImageProtocolGeminiNative;
            if (string.Equals(q, ImageProtocolDoubaoSeedream, StringComparison.OrdinalIgnoreCase))
                return ImageProtocolDoubaoSeedream;
            if (string.Equals(q, ImageProtocolDashScopeWanx, StringComparison.OrdinalIgnoreCase))
                return ImageProtocolDashScopeWanx;
            return ImageProtocolOpenAiCompat;
        }

        public static bool LooksLikeNonGoogleOpenAiV1Url(string baseUrl)
        {
            string raw = (baseUrl ?? "").Trim();
            if (string.IsNullOrEmpty(raw))
                return false;
            Uri uri;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out uri) || uri == null || string.IsNullOrWhiteSpace(uri.Host))
                return false;
            if (uri.Host.IndexOf("googleapis.com", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            string path = (uri.AbsolutePath ?? "").TrimEnd('/');
            return path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
                || path.IndexOf("/v1/", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string ResolveImagePresetForProtocol(string protocol, string currentPreset)
        {
            string normProto = NormalizeImageApiProtocol(protocol);
            string normPreset = NormalizeImageProviderPreset(currentPreset);

            if (string.Equals(normPreset, ImagePresetCustom, StringComparison.OrdinalIgnoreCase))
                return ImagePresetCustom;

            if (string.Equals(normProto, ImageProtocolOpenAiCompat, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normProto, ImageProtocolOpenAiChatImage, StringComparison.OrdinalIgnoreCase))
                return ImagePresetOpenAiCompat;

            if (string.Equals(normProto, ImageProtocolGeminiNative, StringComparison.OrdinalIgnoreCase))
                return ImagePresetGeminiNative;

            if (string.Equals(normProto, ImageProtocolDoubaoSeedream, StringComparison.OrdinalIgnoreCase))
                return ImagePresetDoubaoSeedream;

            if (string.Equals(normProto, ImageProtocolDashScopeWanx, StringComparison.OrdinalIgnoreCase))
                return ImagePresetDashScopeWanx;

            return ImagePresetOpenAiCompat;
        }

        public static void SyncImagePresetAndProtocol(ref string preset, ref string protocol, string baseUrl)
        {
            string normPreset = NormalizeImageProviderPreset(preset);
            string normProto = NormalizeImageApiProtocol(protocol);

            if (string.Equals(normPreset, ImagePresetGeminiNative, StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(normProto, ImageProtocolOpenAiCompat, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(normProto, ImageProtocolOpenAiChatImage, StringComparison.OrdinalIgnoreCase))
                {
                    normPreset = ImagePresetOpenAiCompat;
                }
                else if (string.Equals(normProto, ImageProtocolGeminiNative, StringComparison.OrdinalIgnoreCase)
                    && LooksLikeNonGoogleOpenAiV1Url(baseUrl))
                {
                    normPreset = ImagePresetOpenAiCompat;
                    normProto = ImageProtocolOpenAiCompat;
                }
                else
                {
                    normPreset = ResolveImagePresetForProtocol(normProto, normPreset);
                }
            }
            else if (!string.Equals(normPreset, ImagePresetCustom, StringComparison.OrdinalIgnoreCase))
            {
                normPreset = ResolveImagePresetForProtocol(normProto, normPreset);
            }

            preset = normPreset;
            protocol = normProto;
        }

        public static bool TryGetImagePresetDefaults(
            string presetId,
            out string protocol,
            out string baseUrl,
            out string model,
            out string displayName,
            out string notes)
        {
            string norm = NormalizeImageProviderPreset(presetId);
            if (string.Equals(norm, ImagePresetGeminiNative, StringComparison.OrdinalIgnoreCase))
            {
                protocol = ImageProtocolGeminiNative;
                baseUrl = "https://generativelanguage.googleapis.com";
                model = "gemini-3.1-flash-image";
                displayName = "Google Gemini 原生生图 (Nano Banana)";
                notes = "原生多图参考生图，支持产品实拍图 + Logo + 风格参考 + 刀线图同步输入（x-goog-api-key 请求头鉴权）。";
                return true;
            }
            if (string.Equals(norm, ImagePresetDoubaoSeedream, StringComparison.OrdinalIgnoreCase))
            {
                protocol = ImageProtocolDoubaoSeedream;
                baseUrl = "https://ark.cn-beijing.volces.com/api/v3";
                model = "doubao-seedream-5-5-261028";
                displayName = "火山方舟 · 豆包 Seedream";
                notes = "国内直连速度快、中文包装文字还原度高；支持单图及多参考图直出高清效果图。";
                return true;
            }
            if (string.Equals(norm, ImagePresetDashScopeWanx, StringComparison.OrdinalIgnoreCase))
            {
                protocol = ImageProtocolDashScopeWanx;
                baseUrl = "https://dashscope.aliyuncs.com";
                model = "wan2.6-image";
                displayName = "阿里百炼 · 通义万相";
                notes = "支持通义万相异步/同步任务提交与状态轮询，原生支持中文提示词与多模态参考图生成。";
                return true;
            }
            if (string.Equals(norm, ImagePresetCustom, StringComparison.OrdinalIgnoreCase))
            {
                protocol = ImageProtocolOpenAiCompat;
                baseUrl = "";
                model = DefaultImageModel;
                displayName = "自定义";
                notes = "自由选择协议类型（OpenAI 中转自动 / Chat 生图 / Gemini / 豆包 / 通义万相）并自定义任意 Base URL 与模型名。";
                return true;
            }

            protocol = ImageProtocolOpenAiCompat;
            baseUrl = DefaultImageBaseUrl;
            model = DefaultImageModel;
            displayName = "OpenAI 兼容 / API 中转站（推荐）";
            notes = "默认适配 One-API / New-API 等聚合中转站及 OpenAI 官方，默认模型 gpt-image-2.6；自动补全 /v1 且支持 /images 与 /chat 自动回退。";
            return true;
        }

        public static string[] GetImagePresetSuggestedModels(string presetId)
        {
            string norm = NormalizeImageProviderPreset(presetId);
            string[] src;
            if (string.Equals(norm, ImagePresetGeminiNative, StringComparison.OrdinalIgnoreCase))
                src = GeminiSuggestedImageModels;
            else if (string.Equals(norm, ImagePresetDoubaoSeedream, StringComparison.OrdinalIgnoreCase))
                src = DoubaoSuggestedImageModels;
            else if (string.Equals(norm, ImagePresetDashScopeWanx, StringComparison.OrdinalIgnoreCase))
                src = DashScopeSuggestedImageModels;
            else
                src = CoreRelayImageModels;

            string[] copy = new string[src.Length];
            Array.Copy(src, copy, src.Length);
            return copy;
        }

        public static string NormalizeImageRelayBaseUrl(string url)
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

            while (s.EndsWith("/v1/v1", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - 3).TrimEnd('/');
            }

            if (Regex.IsMatch(s, @"/v\d+(?:alpha|beta)?(?:/openai)?$", RegexOptions.IgnoreCase))
                return s;

            return s + "/v1";
        }

        public static string SanitizeImageApiKey(string rawKey)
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

        public void SetImageApiKey(string plainKey)
        {
            _imageDecryptedWithLegacyEntropy = false;
            ImageApiKeyDecryptionFailed = false;
            ImageApiKeyWarning = "";

            string clean = SanitizeImageApiKey(plainKey);
            if (string.IsNullOrEmpty(clean))
            {
                ImageEncryptedApiKey = "";
                return;
            }

            byte[] raw = Encoding.UTF8.GetBytes(clean);
            byte[] protectedBytes = ProtectedData.Protect(raw, ImageApiDpapiEntropy, DataProtectionScope.CurrentUser);
            ImageEncryptedApiKey = Convert.ToBase64String(protectedBytes);
        }

        public void ClearImageApiKey()
        {
            _imageDecryptedWithLegacyEntropy = false;
            ImageEncryptedApiKey = "";
            ImageApiKeyDecryptionFailed = false;
            ImageApiKeyWarning = "";
        }

        public string GetImageApiKey()
        {
            if (string.IsNullOrEmpty(ImageEncryptedApiKey))
            {
                _imageDecryptedWithLegacyEntropy = false;
                ImageApiKeyDecryptionFailed = false;
                ImageApiKeyWarning = "";
                return "";
            }

            byte[] protectedBytes;
            try
            {
                protectedBytes = Convert.FromBase64String(ImageEncryptedApiKey);
            }
            catch
            {
                ImageApiKeyDecryptionFailed = true;
                ImageApiKeyWarning = "已保存的图像引擎 API 密钥格式损坏，请在「设置 → AI → 图像引擎」中重新输入并保存。";
                return "";
            }

            try
            {
                byte[] raw = ProtectedData.Unprotect(protectedBytes, ImageApiDpapiEntropy, DataProtectionScope.CurrentUser);
                _imageDecryptedWithLegacyEntropy = false;
                ImageApiKeyDecryptionFailed = false;
                ImageApiKeyWarning = "";
                return Encoding.UTF8.GetString(raw);
            }
            catch
            {
            }

            try
            {
                byte[] legacyRaw = ProtectedData.Unprotect(protectedBytes, LegacyPackagingDpapiEntropy, DataProtectionScope.CurrentUser);
                _imageDecryptedWithLegacyEntropy = true;
                ImageApiKeyDecryptionFailed = false;
                ImageApiKeyWarning = "";
                return Encoding.UTF8.GetString(legacyRaw);
            }
            catch
            {
                ImageApiKeyDecryptionFailed = true;
                ImageApiKeyWarning = "已保存的图像引擎 API 密钥无法在当前 Windows 用户下解密，请在「设置 → AI → 图像引擎」中重新输入并保存。";
                return "";
            }
        }

        public bool CheckImageApiKeyReadability()
        {
            if (string.IsNullOrEmpty(ImageEncryptedApiKey))
            {
                ImageApiKeyDecryptionFailed = false;
                ImageApiKeyWarning = "";
                return true;
            }
            string unused = GetImageApiKey();
            return !ImageApiKeyDecryptionFailed && !string.IsNullOrEmpty(unused);
        }

        public bool HasOwnImageApiKey()
        {
            return !string.IsNullOrEmpty(GetImageApiKey());
        }

        public string GetMaskedImageApiKey()
        {
            string key = GetImageApiKey();
            if (string.IsNullOrEmpty(key))
                return ImageApiKeyDecryptionFailed ? "密钥解密失败（请重填）" : "";
            if (key.Length <= 8)
                return "••••••••";
            return key.Substring(0, 4) + "••••••" + key.Substring(key.Length - 4);
        }

        public string ResolveEffectiveImageApiKey(out string sourceLabel)
        {
            string own = GetImageApiKey();
            if (!string.IsNullOrEmpty(own))
            {
                sourceLabel = "独立生图密钥";
                return own;
            }

            if (ImageReuseMainAiKey)
            {
                string hostKey = SanitizeImageApiKey(GetApiKey());
                if (!string.IsNullOrEmpty(hostKey))
                {
                    sourceLabel = "复用主 AI 密钥";
                    return hostKey;
                }
            }

            sourceLabel = "未配置";
            return "";
        }

        public bool HasEffectiveImageApiKey()
        {
            string unused;
            return !string.IsNullOrEmpty(ResolveEffectiveImageApiKey(out unused));
        }

        public bool AddImageCustomModel(string modelName)
        {
            string clean = (modelName ?? "").Trim();
            if (string.IsNullOrEmpty(clean))
                return false;

            if (_imageCustomModels == null)
                _imageCustomModels = new List<string>();

            for (int i = 0; i < _imageCustomModels.Count; i++)
            {
                if (string.Equals(_imageCustomModels[i], clean, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            _imageCustomModels.Add(clean);
            return true;
        }

        public bool RemoveImageCustomModel(string modelName)
        {
            string clean = (modelName ?? "").Trim();
            if (string.IsNullOrEmpty(clean) || _imageCustomModels == null)
                return false;

            for (int i = 0; i < _imageCustomModels.Count; i++)
            {
                if (string.Equals(_imageCustomModels[i], clean, StringComparison.OrdinalIgnoreCase))
                {
                    _imageCustomModels.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        public List<string> GetAllSuggestedImageModels()
        {
            List<string> result = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string normPreset = NormalizeImageProviderPreset(ImageProviderPreset);
            string normProto = NormalizeImageApiProtocol(ImageApiProtocol);
            bool useCoreFirst = string.Equals(normPreset, ImagePresetOpenAiCompat, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normPreset, ImagePresetCustom, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normProto, ImageProtocolOpenAiCompat, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normProto, ImageProtocolOpenAiChatImage, StringComparison.OrdinalIgnoreCase);

            string[] baseList = useCoreFirst ? CoreRelayImageModels : GetImagePresetSuggestedModels(normPreset);
            for (int i = 0; i < baseList.Length; i++)
            {
                string m = (baseList[i] ?? "").Trim();
                if (!string.IsNullOrEmpty(m) && seen.Add(m))
                    result.Add(m);
            }

            if (_imageCustomModels != null)
            {
                for (int i = 0; i < _imageCustomModels.Count; i++)
                {
                    string m = (_imageCustomModels[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(m) && seen.Add(m))
                        result.Add(m);
                }
            }

            return result;
        }

        public void ApplyImageProviderPreset(string presetId)
        {
            string norm = NormalizeImageProviderPreset(presetId);
            ImageProviderPreset = norm;
            if (!string.Equals(norm, ImagePresetCustom, StringComparison.OrdinalIgnoreCase))
            {
                string proto, url, model, disp, notes;
                if (TryGetImagePresetDefaults(norm, out proto, out url, out model, out disp, out notes))
                {
                    ImageApiProtocol = proto;
                    ImageBaseUrl = url ?? "";
                    ImageModel = string.IsNullOrWhiteSpace(model) ? DefaultImageModel : model;
                }
            }
        }

        public void ResetImageApiDefaults()
        {
            ImageProviderPreset = ImagePresetOpenAiCompat;
            ImageApiProtocol = ImageProtocolOpenAiCompat;
            ImageBaseUrl = DefaultImageBaseUrl;
            ImageModel = DefaultImageModel;
            ClearImageApiKey();
            ImageReuseMainAiKey = false;
            ImageTimeoutSeconds = DefaultImageTimeoutSeconds;
            _imageCustomModels = new List<string>();
        }

        public ImageApiSettingsDraft CreateImageApiDraft()
        {
            ImageApiSettingsDraft draft = new ImageApiSettingsDraft();
            string preset = NormalizeImageProviderPreset(ImageProviderPreset);
            string proto = NormalizeImageApiProtocol(ImageApiProtocol);
            string url = ImageBaseUrl ?? DefaultImageBaseUrl;
            SyncImagePresetAndProtocol(ref preset, ref proto, url);
            draft.ImageProviderPreset = preset;
            draft.ImageApiProtocol = proto;
            draft.ImageBaseUrl = url;
            draft.ImageModel = string.IsNullOrWhiteSpace(ImageModel) ? DefaultImageModel : ImageModel;
            draft.UpdateImageApiKey = false;
            draft.PlainImageApiKey = "";
            draft.ImageReuseMainAiKey = ImageReuseMainAiKey;
            draft.ImageTimeoutSeconds = (ImageTimeoutSeconds >= MinImageTimeoutSeconds && ImageTimeoutSeconds <= MaxImageTimeoutSeconds)
                ? ImageTimeoutSeconds
                : DefaultImageTimeoutSeconds;
            draft.ImageCustomModels = _imageCustomModels != null ? new List<string>(_imageCustomModels) : new List<string>();
            return draft;
        }

        public SettingsValidationResult ValidateImageApiSettings(bool requireApiKey = false)
        {
            return ValidateImageApiDraft(CreateImageApiDraft(), requireApiKey);
        }

        public SettingsValidationResult ValidateImageApiDraft(ImageApiSettingsDraft draft, bool requireApiKey = false)
        {
            SettingsValidationResult res = new SettingsValidationResult();
            if (draft == null)
            {
                res.AddError("imageApiDraft", "图像引擎配置对象不能为空。");
                return res;
            }

            string url = (draft.ImageBaseUrl ?? "").Trim();
            if (string.IsNullOrEmpty(url))
            {
                res.AddError("imageBaseUrl", "请填写图像引擎的 Base URL（例如 https://你的中转域名/v1）。");
            }
            else
            {
                Uri uri;
                bool uriOk = Uri.TryCreate(url, UriKind.Absolute, out uri)
                    && uri != null
                    && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                    && !string.IsNullOrWhiteSpace(uri.Host);
                if (!uriOk)
                    res.AddError("imageBaseUrl", "图像引擎 Base URL 须为有效的 http:// 或 https:// 地址。");
            }

            string model = (draft.ImageModel ?? "").Trim();
            if (string.IsNullOrEmpty(model))
                res.AddError("imageModel", "请填写默认图像模型名称（例如 gpt-image-2.6）。");

            if (draft.ImageTimeoutSeconds < MinImageTimeoutSeconds || draft.ImageTimeoutSeconds > MaxImageTimeoutSeconds)
                res.AddError("imageTimeoutSeconds", "图像引擎请求超时须在 " + MinImageTimeoutSeconds + " 至 " + MaxImageTimeoutSeconds + " 秒之间。");

            if (requireApiKey)
            {
                string key = draft.UpdateImageApiKey
                    ? SanitizeImageApiKey(draft.PlainImageApiKey)
                    : GetImageApiKey();
                if (string.IsNullOrEmpty(key) && draft.ImageReuseMainAiKey)
                    key = SanitizeImageApiKey(GetApiKey());
                if (string.IsNullOrEmpty(key))
                    res.AddError("imageApiKey", "尚未配置可用的图像引擎 API 密钥，请在「设置 → AI → 图像引擎」中输入独立密钥或勾选复用主 AI 密钥。");
            }

            return res;
        }

        public bool TryApplyImageApiSettings(
            ImageApiSettingsDraft draft,
            out SettingsValidationResult validation,
            bool saveImmediately = true)
        {
            validation = ValidateImageApiDraft(draft, false);
            if (!validation.IsValid)
                return false;

            string preset = NormalizeImageProviderPreset(draft.ImageProviderPreset);
            string proto = NormalizeImageApiProtocol(draft.ImageApiProtocol);
            string url = (draft.ImageBaseUrl ?? "").Trim();
            SyncImagePresetAndProtocol(ref preset, ref proto, url);

            ImageProviderPreset = preset;
            ImageApiProtocol = proto;
            ImageBaseUrl = url;
            ImageModel = (draft.ImageModel ?? "").Trim();
            if (string.IsNullOrEmpty(ImageModel))
                ImageModel = DefaultImageModel;
            if (draft.UpdateImageApiKey)
            {
                SetImageApiKey(draft.PlainImageApiKey ?? "");
                ImageLegacyConfigMigrated = true;
            }
            ImageReuseMainAiKey = draft.ImageReuseMainAiKey;
            ImageTimeoutSeconds = draft.ImageTimeoutSeconds;
            if (draft.ImageCustomModels != null)
                _imageCustomModels = CleanImageModelList(draft.ImageCustomModels);

            if (saveImmediately)
                Save();

            RaiseChanged("ai-image");
            return true;
        }

        public void SaveImageApiSettings(bool saveImmediately = true)
        {
            Normalize();
            if (saveImmediately)
                Save();
            RaiseChanged("ai-image");
        }

        private static List<string> CleanImageModelList(IEnumerable<string> raw)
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

        private static string MapLegacyPackagingProtocol(object rawVal)
        {
            if (rawVal == null)
                return "";

            int enumInt;
            if (OutputPathGuard.TryConvertInt(rawVal, out enumInt))
            {
                // Matches Toolbox.PackagingDesign.ImageApiProtocol enum values:
                // 0 = GeminiNative, 1 = OpenAiCompat, 2 = DoubaoSeedream, 3 = DashScopeWanx, 4 = OpenAiChatImage
                switch (enumInt)
                {
                    case 0: return ImageProtocolGeminiNative;
                    case 1: return ImageProtocolOpenAiCompat;
                    case 2: return ImageProtocolDoubaoSeedream;
                    case 3: return ImageProtocolDashScopeWanx;
                    case 4: return ImageProtocolOpenAiChatImage;
                    default: return ImageProtocolOpenAiCompat;
                }
            }

            string s = Convert.ToString(rawVal, CultureInfo.InvariantCulture);
            return string.IsNullOrWhiteSpace(s) ? "" : NormalizeImageApiProtocol(s);
        }

        private static bool TryDecryptLegacyPackagingApiKey(string encryptedBase64, out string plainKey)
        {
            plainKey = "";
            if (string.IsNullOrWhiteSpace(encryptedBase64))
                return false;
            try
            {
                byte[] protectedBytes = Convert.FromBase64String(encryptedBase64.Trim());
                byte[] raw = ProtectedData.Unprotect(protectedBytes, LegacyPackagingDpapiEntropy, DataProtectionScope.CurrentUser);
                plainKey = SanitizeImageApiKey(Encoding.UTF8.GetString(raw));
                return !string.IsNullOrEmpty(plainKey);
            }
            catch
            {
                return false;
            }
        }

        private bool TryMigrateLegacyPackagingImageConfig(string settingsFilePath)
        {
            if (ImageLegacyConfigMigrated)
                return false;
            if (!string.IsNullOrEmpty(ImageEncryptedApiKey))
                return false;
            if (string.IsNullOrWhiteSpace(settingsFilePath))
                return false;

            try
            {
                string dir = Path.GetDirectoryName(settingsFilePath);
                if (string.IsNullOrEmpty(dir))
                    return false;
                string legacyPath = Path.Combine(dir, "packaging_design_config.json");
                if (!File.Exists(legacyPath))
                    return false;

                string json = File.ReadAllText(legacyPath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                    return false;

                JavaScriptSerializer serializer = CreateSerializer();
                Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(json);
                if (root == null || root.Count == 0)
                    return false;

                bool migratedAny = false;
                bool hostAtDefaults = string.Equals(ImageProviderPreset, ImagePresetOpenAiCompat, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(ImageApiProtocol, ImageProtocolOpenAiCompat, StringComparison.OrdinalIgnoreCase)
                    && string.Equals((ImageBaseUrl ?? "").Trim(), DefaultImageBaseUrl, StringComparison.OrdinalIgnoreCase)
                    && string.Equals((ImageModel ?? "").Trim(), DefaultImageModel, StringComparison.OrdinalIgnoreCase)
                    && !ImageReuseMainAiKey
                    && (_imageCustomModels == null || _imageCustomModels.Count == 0);

                object rawVal;
                if (hostAtDefaults)
                {
                    if (TryGetIgnoreCase(root, "ProviderPreset", out rawVal) && rawVal != null)
                    {
                        string presetStr = Convert.ToString(rawVal, CultureInfo.InvariantCulture);
                        if (!string.IsNullOrWhiteSpace(presetStr))
                        {
                            ImageProviderPreset = NormalizeImageProviderPreset(presetStr);
                            migratedAny = true;
                        }
                    }

                    if (TryGetIgnoreCase(root, "Protocol", out rawVal) && rawVal != null)
                    {
                        string mappedProto = MapLegacyPackagingProtocol(rawVal);
                        if (!string.IsNullOrEmpty(mappedProto))
                        {
                            ImageApiProtocol = mappedProto;
                            migratedAny = true;
                        }
                    }

                    if (TryGetIgnoreCase(root, "BaseUrl", out rawVal) && rawVal != null)
                    {
                        string urlStr = (Convert.ToString(rawVal, CultureInfo.InvariantCulture) ?? "").Trim();
                        if (!string.IsNullOrEmpty(urlStr))
                        {
                            ImageBaseUrl = urlStr;
                            migratedAny = true;
                        }
                    }

                    if (TryGetIgnoreCase(root, "Model", out rawVal) && rawVal != null)
                    {
                        string modelStr = (Convert.ToString(rawVal, CultureInfo.InvariantCulture) ?? "").Trim();
                        if (!string.IsNullOrEmpty(modelStr))
                        {
                            ImageModel = modelStr;
                            migratedAny = true;
                        }
                    }

                    if (TryGetIgnoreCase(root, "ReuseMainAiKey", out rawVal) && rawVal != null)
                    {
                        bool reuse;
                        if (OutputPathGuard.TryConvertBool(rawVal, out reuse))
                        {
                            ImageReuseMainAiKey = reuse;
                            migratedAny = true;
                        }
                    }

                    if (TryGetIgnoreCase(root, "TimeoutSeconds", out rawVal) && rawVal != null)
                    {
                        int ts;
                        if (OutputPathGuard.TryConvertInt(rawVal, out ts)
                            && ts >= MinImageTimeoutSeconds && ts <= MaxImageTimeoutSeconds)
                        {
                            ImageTimeoutSeconds = ts;
                            migratedAny = true;
                        }
                    }

                    if (TryGetIgnoreCase(root, "CustomModels", out rawVal) && rawVal != null)
                    {
                        IEnumerable listObj = rawVal as IEnumerable;
                        if (listObj != null && !(rawVal is string))
                        {
                            foreach (object item in listObj)
                            {
                                if (item == null) continue;
                                string m = Convert.ToString(item, CultureInfo.InvariantCulture);
                                if (AddImageCustomModel(m))
                                    migratedAny = true;
                            }
                        }
                    }
                }

                if (TryGetIgnoreCase(root, "EncryptedApiKey", out rawVal) && rawVal != null)
                {
                    string legacyEnc = (Convert.ToString(rawVal, CultureInfo.InvariantCulture) ?? "").Trim();
                    if (!string.IsNullOrEmpty(legacyEnc))
                    {
                        string decryptedPlain;
                        if (TryDecryptLegacyPackagingApiKey(legacyEnc, out decryptedPlain) && !string.IsNullOrEmpty(decryptedPlain))
                        {
                            SetImageApiKey(decryptedPlain);
                            migratedAny = true;
                        }
                    }
                }

                if (migratedAny)
                {
                    ImageLegacyConfigMigrated = true;
                    Normalize();
                }
                return migratedAny;
            }
            catch
            {
                return false;
            }
        }

        public bool IsAutoExecute()
        {
            return string.Equals(ExecutionMode, ModeAuto, StringComparison.OrdinalIgnoreCase);
        }

        public bool ResolveEffectiveDarkTheme()
        {
            if (string.Equals(ThemeMode, ThemeDark, StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(ThemeMode, ThemeLight, StringComparison.OrdinalIgnoreCase))
                return false;
            return DetectWindowsDarkTheme();
        }

        public static bool DetectWindowsDarkTheme()
        {
            try
            {
                object val = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme",
                    1);
                if (val is int)
                    return ((int)val) == 0;
                if (val != null)
                {
                    int n;
                    if (int.TryParse(val.ToString(), out n))
                        return n == 0;
                }
            }
            catch
            {
            }
            return false;
        }

        public bool ShouldReduceMotion()
        {
            if (ReduceMotion)
                return true;
            try
            {
                return !SystemParameters.ClientAreaAnimation;
            }
            catch
            {
                return false;
            }
        }

        // Instant-apply helper for General/Appearance toggles
        public void ApplyAppearanceOption(string themeMode, bool? reduceMotion, bool saveImmediately = true)
        {
            if (!string.IsNullOrWhiteSpace(themeMode))
                ThemeMode = themeMode;
            if (reduceMotion.HasValue)
                ReduceMotion = reduceMotion.Value;
            if (saveImmediately)
            {
                try { Save(); }
                catch { }
            }
            RaiseChanged("appearance");
        }

        public void ApplyLayoutDockSide(string side, bool saveImmediately = true)
        {
            LayoutDockSide = NormalizeLayoutDockSide(side);
            if (saveImmediately)
            {
                try { Save(); }
                catch { }
            }
            RaiseChanged("layout");
        }

        public void ApplyWorkspaceVisionOption(bool allow, bool saveImmediately = true)
        {
            AiAllowWorkspaceVision = allow;
            if (saveImmediately)
            {
                try { Save(); }
                catch { }
            }
            RaiseChanged("vision");
        }

        public void ApplyAiDockWidth(double width, bool saveImmediately = true)
        {
            AiDockWidth = NormalizeAiDockWidth(width);
            if (saveImmediately)
            {
                try { Save(); }
                catch { }
            }
            RaiseChanged("windowLayout");
        }

        public void ApplyWindowLayout(
            double? compactWidth,
            double? lastWorkspaceWidth,
            double? lastWorkspaceHeight,
            string monitorDeviceName,
            bool saveImmediately = true)
        {
            ApplyWindowLayout(compactWidth, null, lastWorkspaceWidth, lastWorkspaceHeight, monitorDeviceName, saveImmediately);
        }

        public void ApplyWindowLayout(
            double? compactWidth,
            double? compactHeight,
            double? lastWorkspaceWidth,
            double? lastWorkspaceHeight,
            string monitorDeviceName,
            bool saveImmediately = true)
        {
            if (compactWidth.HasValue)
                CompactWidth = NormalizeCompactWidth(compactWidth.Value);
            if (compactHeight.HasValue)
                CompactHeight = NormalizeCompactHeight(compactHeight.Value);
            if (lastWorkspaceWidth.HasValue)
                LastWorkspaceWidth = NormalizeWorkspaceWidth(lastWorkspaceWidth.Value);
            if (lastWorkspaceHeight.HasValue)
                LastWorkspaceHeight = NormalizeWorkspaceHeight(lastWorkspaceHeight.Value);
            if (monitorDeviceName != null)
                LastMonitorDeviceName = monitorDeviceName.Trim();
            if (saveImmediately)
            {
                try { Save(); }
                catch { }
            }
            RaiseChanged("windowLayout");
        }

        public ImportantSettingsDraft CreateImportantDraft()
        {
            ImportantSettingsDraft draft = new ImportantSettingsDraft();
            draft.DefaultOutputRoot = DefaultOutputRoot ?? "";
            draft.ConflictPolicy = ConflictPolicy ?? ConflictAutoSuffix;
            draft.ProviderPreset = ProviderPreset ?? "DeepSeek";
            draft.BaseUrl = BaseUrl ?? "";
            draft.Model = Model ?? "";
            draft.UpdateApiKey = false;
            draft.PlainApiKey = "";
            draft.ExecutionMode = ExecutionMode ?? ModeConfirmBeforeWrite;
            draft.AiTimeoutSeconds = AiTimeoutSeconds;
            draft.AiMaxToolRounds = AiMaxToolRounds;
            draft.AiAllowWorkspaceVision = AiAllowWorkspaceVision;
            return draft;
        }

        public SettingsValidationResult ValidateImportantDraft(ImportantSettingsDraft draft)
        {
            SettingsValidationResult res = new SettingsValidationResult();
            if (draft == null)
            {
                res.AddError("draft", "配置对象不能为空。");
                return res;
            }

            // 1. DefaultOutputRoot validation (empty is allowed => uses Desktop\提效工具箱输出)
            string outRoot = (draft.DefaultOutputRoot ?? "").Trim();
            if (outRoot.Length > 0)
            {
                char[] invalidChars = Path.GetInvalidPathChars();
                bool hasInvalid = false;
                for (int i = 0; i < invalidChars.Length; i++)
                {
                    if (outRoot.IndexOf(invalidChars[i]) >= 0)
                    {
                        hasInvalid = true;
                        break;
                    }
                }
                if (hasInvalid || outRoot.IndexOf('*') >= 0 || outRoot.IndexOf('?') >= 0)
                {
                    res.AddError("defaultOutputRoot", "输出目录包含非法路径字符。");
                }
                else
                {
                    try
                    {
                        if (!Path.IsPathRooted(outRoot))
                            res.AddError("defaultOutputRoot", "默认输出目录须为完整的绝对路径（例如 D:\\输出）。");
                        else
                            Path.GetFullPath(outRoot);
                    }
                    catch
                    {
                        res.AddError("defaultOutputRoot", "默认输出目录路径格式无效。");
                    }
                }
            }

            // 2. ConflictPolicy
            string conflict = (draft.ConflictPolicy ?? "").Trim();
            if (!string.Equals(conflict, ConflictAutoSuffix, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(conflict, ConflictOverwrite, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(conflict, ConflictSkip, StringComparison.OrdinalIgnoreCase))
            {
                res.AddError("conflictPolicy", "文件冲突策略无效。");
            }

            // 3. BaseUrl & Model
            string baseUrl = (draft.BaseUrl ?? "").Trim();
            string model = (draft.Model ?? "").Trim();
            bool hasNewKey = draft.UpdateApiKey && !string.IsNullOrWhiteSpace(draft.PlainApiKey);

            if (baseUrl.Length > 0)
            {
                Uri uri;
                bool uriOk = Uri.TryCreate(baseUrl, UriKind.Absolute, out uri)
                    && uri != null
                    && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                    && !string.IsNullOrWhiteSpace(uri.Host);
                if (!uriOk)
                    res.AddError("baseUrl", "API Base URL 须为有效的 http:// 或 https:// 地址。");
                if (model.Length == 0)
                    res.AddError("model", "配置了 Base URL 时，模型名称不能为空。");
            }
            else if (model.Length > 0 || hasNewKey)
            {
                res.AddError("baseUrl", "请填写有效的 API Base URL。");
            }

            // 4. ExecutionMode
            string mode = (draft.ExecutionMode ?? "").Trim();
            if (!string.Equals(mode, ModeConfirmBeforeWrite, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(mode, ModeAuto, StringComparison.OrdinalIgnoreCase))
            {
                res.AddError("executionMode", "AI 执行策略无效。");
            }

            // 5. Numeric bounds
            if (draft.AiTimeoutSeconds < MinAiTimeoutSeconds || draft.AiTimeoutSeconds > MaxAiTimeoutSeconds)
                res.AddError("aiTimeoutSeconds", "AI 请求超时须在 " + MinAiTimeoutSeconds + " 至 " + MaxAiTimeoutSeconds + " 秒之间。");
            if (draft.AiMaxToolRounds < MinAiMaxToolRounds || draft.AiMaxToolRounds > MaxAiMaxToolRounds)
                res.AddError("aiMaxToolRounds", "AI 最大工具轮次须在 " + MinAiMaxToolRounds + " 至 " + MaxAiMaxToolRounds + " 之间。");

            return res;
        }

        /// <summary>
        /// Atomically validates and applies important configuration.
        /// If validation fails, original values in memory and on disk are NEVER overwritten.
        /// </summary>
        public bool TryApplyImportantSettings(
            ImportantSettingsDraft draft,
            out SettingsValidationResult validation,
            bool saveImmediately = true)
        {
            validation = ValidateImportantDraft(draft);
            if (!validation.IsValid)
                return false;

            DefaultOutputRoot = (draft.DefaultOutputRoot ?? "").Trim();
            ConflictPolicy = NormalizeConflictPolicy(draft.ConflictPolicy);
            ProviderPreset = string.IsNullOrWhiteSpace(draft.ProviderPreset) ? "Custom" : draft.ProviderPreset.Trim();
            BaseUrl = (draft.BaseUrl ?? "").Trim();
            Model = (draft.Model ?? "").Trim();
            if (draft.UpdateApiKey)
                SetApiKey(draft.PlainApiKey ?? "");
            ExecutionMode = string.Equals(draft.ExecutionMode, ModeAuto, StringComparison.OrdinalIgnoreCase)
                ? ModeAuto
                : ModeConfirmBeforeWrite;
            AiTimeoutSeconds = draft.AiTimeoutSeconds;
            AiMaxToolRounds = draft.AiMaxToolRounds;
            AiAllowWorkspaceVision = draft.AiAllowWorkspaceVision;

            if (saveImmediately)
                Save();

            RaiseChanged("important");
            return true;
        }

        public SettingsValidationResult ValidateCurrent()
        {
            return ValidateImportantDraft(CreateImportantDraft());
        }

        public bool TrySaveValidated(out SettingsValidationResult validation)
        {
            validation = ValidateCurrent();
            if (!validation.IsValid)
                return false;
            Save();
            return true;
        }

        // ---------------- Plugin Defaults (ONLY for New Tasks) ----------------

        public static Dictionary<string, object> GetFactoryPluginDefaults(string pluginKey)
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (string.Equals(pluginKey, "art", StringComparison.OrdinalIgnoreCase))
            {
                d["scale"] = 20;
                d["page"] = 0;
                d["style"] = 0;
                d["smooth"] = true;
                d["splitLogo"] = true;
                d["folders"] = false;
                d["positions"] = false;
                return d;
            }
            if (string.Equals(pluginKey, "sn", StringComparison.OrdinalIgnoreCase))
            {
                d["format"] = 0;
                d["model"] = "MU627";
                d["month"] = "202606";
                d["color"] = "G";
                d["start"] = 1L;
                d["digits"] = 5;
                d["count"] = 100;
                d["perBox"] = 50;
                d["columns"] = 8;
                d["width"] = 50.0;
                d["height"] = 14.0;
                d["gapX"] = 1.0;
                d["gapY"] = 12.0;
                d["margin"] = 5.0;
                d["font"] = 2.1;
                d["label"] = true;
                d["svg"] = true;
                d["fixedSheet"] = true;
                d["totalW"] = 435.0;
                d["totalH"] = 196.0;
                d["cut"] = 2;
                d["padding"] = 1.0;
                d["stroke"] = 0.1;
                d["extension"] = 5.0;
                return d;
            }
            if (string.Equals(pluginKey, "proof", StringComparison.OrdinalIgnoreCase))
            {
                d["mode"] = 0;
                d["autoAlign"] = true;
                d["useOcr"] = true;
                d["defaultView"] = "diff";
                return d;
            }
            if (string.Equals(pluginKey, "dieline", StringComparison.OrdinalIgnoreCase))
            {
                d["material"] = "厚卡";
                d["board"] = 0.5;
                d["basis"] = 0;
                d["enableRelief"] = true;
                d["reliefGap"] = 0.0;
                d["slotWidth"] = 0.0;
                d["enableReverseCrease"] = false;
                d["exportSvg"] = true;
                d["exportDxf"] = true;
                d["exportPdf"] = true;
                d["exportWorkOrder"] = true;
                d["exportCheckSvg"] = true;
                d["showDimensions"] = true;
                d["keepDimensionsOnSwitch"] = false;
                return d;
            }
            return d;
        }

        public static IList<PluginSettingSchema> GetBuiltInPluginSettingSchemas(string pluginKey)
        {
            List<PluginSettingSchema> list = new List<PluginSettingSchema>();
            if (string.Equals(pluginKey, "art", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(new PluginSettingSchema
                {
                    Key = "scale",
                    Label = "导出倍率",
                    Group = "基本参数",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = 20,
                    RequiresManualSave = true,
                    Options = new List<PluginSettingOption>
                    {
                        new PluginSettingOption(20, "20× 高清"),
                        new PluginSettingOption(10, "10× 标准"),
                        new PluginSettingOption(5, "5× 快速"),
                        new PluginSettingOption(1, "1× 原大")
                    }
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "page",
                    Label = "页面范围",
                    Group = "基本参数",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = 0,
                    RequiresManualSave = true,
                    Options = new List<PluginSettingOption>
                    {
                        new PluginSettingOption(0, "自动识别"),
                        new PluginSettingOption(1, "仅第 1 页"),
                        new PluginSettingOption(2, "仅第 2 页"),
                        new PluginSettingOption(3, "仅第 3 页")
                    }
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "style",
                    Label = "键位配色",
                    Group = "基本参数",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = 0,
                    RequiresManualSave = true,
                    Options = new List<PluginSettingOption>
                    {
                        new PluginSettingOption(0, "自动匹配"),
                        new PluginSettingOption(1, "黑底白字"),
                        new PluginSettingOption(2, "透明底黑字"),
                        new PluginSettingOption(3, "透明底白字"),
                        new PluginSettingOption(4, "白底黑字")
                    }
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "smooth",
                    Label = "平滑描边",
                    Group = "输出选项",
                    Kind = PluginSettingKind.Toggle,
                    DefaultValue = true,
                    RequiresManualSave = true
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "splitLogo",
                    Label = "单独导出 Logo",
                    Group = "输出选项",
                    Kind = PluginSettingKind.Toggle,
                    DefaultValue = true,
                    RequiresManualSave = true
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "folders",
                    Label = "按文件建目录",
                    Group = "输出选项",
                    Kind = PluginSettingKind.CheckBox,
                    DefaultValue = false,
                    RequiresManualSave = true
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "positions",
                    Label = "导出 Logo 坐标",
                    Group = "输出选项",
                    Kind = PluginSettingKind.CheckBox,
                    DefaultValue = false,
                    RequiresManualSave = true
                });
                return list;
            }

            if (string.Equals(pluginKey, "sn", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(new PluginSettingSchema
                {
                    Key = "format",
                    Label = "条码标准",
                    Group = "编码默认",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = 0,
                    RequiresManualSave = true,
                    Options = new List<PluginSettingOption>
                    {
                        new PluginSettingOption(0, "Code 128"),
                        new PluginSettingOption(1, "Code 39"),
                        new PluginSettingOption(2, "Code 93"),
                        new PluginSettingOption(3, "ITF"),
                        new PluginSettingOption(4, "EAN-13"),
                        new PluginSettingOption(5, "EAN-8"),
                        new PluginSettingOption(6, "UPC-A")
                    }
                });
                list.Add(new PluginSettingSchema { Key = "model", Label = "默认型号", Group = "编码默认", Kind = PluginSettingKind.Text, DefaultValue = "MU627", RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "month", Label = "默认年月", Group = "编码默认", Kind = PluginSettingKind.Text, DefaultValue = "202606", RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "color", Label = "默认颜色代码", Group = "编码默认", Kind = PluginSettingKind.Text, DefaultValue = "G", RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "digits", Label = "流水位数", Group = "编码默认", Kind = PluginSettingKind.Integer, DefaultValue = 5, MinValue = 1, MaxValue = 14, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "count", Label = "默认生成数量", Group = "编码默认", Kind = PluginSettingKind.Integer, DefaultValue = 100, MinValue = 1, MaxValue = 100000, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "perBox", Label = "默认每箱数量", Group = "排版与导出", Kind = PluginSettingKind.Integer, DefaultValue = 50, MinValue = 1, MaxValue = 500, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "columns", Label = "每行列数", Group = "排版与导出", Kind = PluginSettingKind.Integer, DefaultValue = 8, MinValue = 1, MaxValue = 32, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "width", Label = "单码宽度", Group = "排版与导出", Kind = PluginSettingKind.Decimal, DefaultValue = 50.0, MinValue = 5, MaxValue = 1000, Unit = "mm", RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "height", Label = "单码高度", Group = "排版与导出", Kind = PluginSettingKind.Decimal, DefaultValue = 14.0, MinValue = 2, MaxValue = 1000, Unit = "mm", RequiresManualSave = true });
                list.Add(new PluginSettingSchema
                {
                    Key = "cut",
                    Label = "刀线模式",
                    Group = "排版与导出",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = 2,
                    RequiresManualSave = true,
                    Options = new List<PluginSettingOption>
                    {
                        new PluginSettingOption(0, "无刀线"),
                        new PluginSettingOption(1, "单码刀线"),
                        new PluginSettingOption(2, "整版刀线")
                    }
                });
                list.Add(new PluginSettingSchema { Key = "fixedSheet", Label = "固定整版尺寸", Group = "排版与导出", Kind = PluginSettingKind.Toggle, DefaultValue = true, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "label", Label = "显示下方编号", Group = "排版与导出", Kind = PluginSettingKind.Toggle, DefaultValue = true, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "svg", Label = "同时导出 SVG", Group = "排版与导出", Kind = PluginSettingKind.CheckBox, DefaultValue = true, RequiresManualSave = true });
                return list;
            }

            if (string.Equals(pluginKey, "proof", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(new PluginSettingSchema
                {
                    Key = "mode",
                    Label = "默认校验模式",
                    Group = "校验默认",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = 0,
                    RequiresManualSave = true,
                    Options = new List<PluginSettingOption>
                    {
                        new PluginSettingOption(0, "标准校验"),
                        new PluginSettingOption(1, "精细校验"),
                        new PluginSettingOption(2, "原始像素")
                    }
                });
                list.Add(new PluginSettingSchema { Key = "autoAlign", Label = "自动对齐画板", Group = "校验默认", Kind = PluginSettingKind.Toggle, DefaultValue = true, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "useOcr", Label = "启用文字 OCR 识别", Group = "校验默认", Kind = PluginSettingKind.Toggle, DefaultValue = true, RequiresManualSave = true });
                list.Add(new PluginSettingSchema
                {
                    Key = "defaultView",
                    Label = "默认视图模式",
                    Group = "校验默认",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = "diff",
                    RequiresManualSave = true,
                    Options = new List<PluginSettingOption>
                    {
                        new PluginSettingOption("diff", "差异"),
                        new PluginSettingOption("pair", "并排"),
                        new PluginSettingOption("old", "旧版"),
                        new PluginSettingOption("new", "新版")
                    }
                });
                return list;
            }

            if (string.Equals(pluginKey, "dieline", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(new PluginSettingSchema
                {
                    Key = "material",
                    Label = "默认纸材预设",
                    Group = "纸材与尺寸",
                    Description = "新建包装刀线任务时默认选用的纸张/瓦楞材质",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = "厚卡",
                    RequiresManualSave = true,
                    Options = new List<PluginSettingOption>
                    {
                        new PluginSettingOption("白卡", "白卡 · 0.35 mm"),
                        new PluginSettingOption("厚卡", "厚卡 · 0.5 mm"),
                        new PluginSettingOption("微瓦", "微瓦 · 1.0 mm"),
                        new PluginSettingOption("350对裱", "350对裱 · 1.2 mm"),
                        new PluginSettingOption("三层E瓦", "三层E瓦 · 1.5 mm"),
                        new PluginSettingOption("E瓦", "E 瓦（兼容旧配置）· 1.5 mm"),
                        new PluginSettingOption("三层B瓦", "三层B瓦 / 灰板 · 2.0 mm"),
                        new PluginSettingOption("灰板", "灰板（兼容旧配置）· 2.0 mm"),
                        new PluginSettingOption("五层瓦2.5", "五层瓦 · 2.5 mm"),
                        new PluginSettingOption("B瓦/五层3.0", "B瓦 / 五层瓦 · 3.0 mm"),
                        new PluginSettingOption("B瓦", "B 瓦（兼容旧配置）· 3.0 mm"),
                        new PluginSettingOption("五层瓦3.5", "五层瓦 · 3.5 mm"),
                        new PluginSettingOption("C瓦/五层4.0", "C瓦 / 五层瓦 · 4.0 mm"),
                        new PluginSettingOption("C瓦", "C 瓦（兼容旧配置）· 4.0 mm"),
                        new PluginSettingOption("厚瓦", "厚瓦 · 5.0 mm"),
                        new PluginSettingOption("自定义", "自定义纸厚")
                    }
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "board",
                    Label = "默认纸厚",
                    Group = "纸材与尺寸",
                    Description = "默认材料厚度（0–10 mm），自定义纸材或未匹配预设时生效",
                    Kind = PluginSettingKind.Decimal,
                    DefaultValue = 0.5,
                    MinValue = 0,
                    MaxValue = 10,
                    Unit = "mm",
                    RequiresManualSave = true
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "basis",
                    Label = "默认尺寸基准",
                    Group = "纸材与尺寸",
                    Description = "控制 L × W × H 对应的压线中心、内尺寸或外尺寸补偿",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = 0,
                    RequiresManualSave = true,
                    Options = new List<PluginSettingOption>
                    {
                        new PluginSettingOption(0, "压线中心"),
                        new PluginSettingOption(1, "内尺寸（+1×纸厚）"),
                        new PluginSettingOption(2, "外尺寸（−1×纸厚）")
                    }
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "enableRelief",
                    Label = "默认启用水口 / 避位清角槽",
                    Group = "生产工艺",
                    Description = "在折耳、侧翼、糊口与盖板交汇处自动开设避位水口，便于作业人员顺畅折盒",
                    Kind = PluginSettingKind.Toggle,
                    DefaultValue = true,
                    RequiresManualSave = true
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "reliefGap",
                    Label = "默认水口宽度",
                    Group = "生产工艺",
                    Description = "填 0 按纸厚自动计算（瓦楞 ≥ 2 mm，卡纸 ≥ 0.8 mm）",
                    Kind = PluginSettingKind.Decimal,
                    DefaultValue = 0.0,
                    MinValue = 0,
                    MaxValue = 8,
                    Unit = "mm",
                    RequiresManualSave = true
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "slotWidth",
                    Label = "默认实体锁槽宽",
                    Group = "生产工艺",
                    Description = "填 0 按纸厚自动计算（≥ 1.8 mm），替代零宽单切缝防插扣卡纸",
                    Kind = PluginSettingKind.Decimal,
                    DefaultValue = 0.0,
                    MinValue = 0,
                    MaxValue = 12,
                    Unit = "mm",
                    RequiresManualSave = true
                });
                list.Add(new PluginSettingSchema
                {
                    Key = "enableReverseCrease",
                    Label = "默认启用反压线图层",
                    Group = "生产工艺",
                    Description = "为双壁折边与回折结构输出独立紫色反压线（ReverseCrease）图层",
                    Kind = PluginSettingKind.Toggle,
                    DefaultValue = false,
                    RequiresManualSave = true
                });
                list.Add(new PluginSettingSchema { Key = "showDimensions", Label = "默认显示尺寸标注", Group = "画布与交互", Kind = PluginSettingKind.Toggle, DefaultValue = true, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "keepDimensionsOnSwitch", Label = "切换盒型时保留长宽高", Group = "画布与交互", Description = "在盒型库切换盒型时默认保留当前 L / W / H 与尺寸基准", Kind = PluginSettingKind.Toggle, DefaultValue = false, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "exportSvg", Label = "默认导出矢量 SVG", Group = "默认导出格式", Kind = PluginSettingKind.CheckBox, DefaultValue = true, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "exportDxf", Label = "默认导出 CAD DXF", Group = "默认导出格式", Kind = PluginSettingKind.CheckBox, DefaultValue = true, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "exportPdf", Label = "默认导出专色 PDF", Group = "默认导出格式", Kind = PluginSettingKind.CheckBox, DefaultValue = true, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "exportWorkOrder", Label = "默认导出工单说明（_工单.txt）", Group = "默认导出格式", Kind = PluginSettingKind.CheckBox, DefaultValue = true, RequiresManualSave = true });
                list.Add(new PluginSettingSchema { Key = "exportCheckSvg", Label = "默认导出核尺寸图（_核尺寸.svg）", Group = "默认导出格式", Kind = PluginSettingKind.CheckBox, DefaultValue = true, RequiresManualSave = true });
                return list;
            }

            return list;
        }

        public static SettingsValidationResult ValidateAgainstSchemas(
            IList<PluginSettingSchema> schemas,
            Dictionary<string, object> candidate)
        {
            SettingsValidationResult res = new SettingsValidationResult();
            if (schemas == null || schemas.Count == 0 || candidate == null)
                return res;

            for (int i = 0; i < schemas.Count; i++)
            {
                PluginSettingSchema s = schemas[i];
                if (s == null || string.IsNullOrWhiteSpace(s.Key))
                    continue;

                object raw;
                if (!TryGetIgnoreCase(candidate, s.Key, out raw))
                {
                    if (s.Required)
                        res.AddError(s.Key, s.Label + "不能为空。");
                    continue;
                }

                if (raw == null || (raw is string && string.IsNullOrWhiteSpace((string)raw)))
                {
                    if (s.Required)
                        res.AddError(s.Key, s.Label + "不能为空。");
                    continue;
                }

                if (s.Kind == PluginSettingKind.Integer)
                {
                    long v;
                    if (!OutputPathGuard.TryConvertLong(raw, out v))
                    {
                        res.AddError(s.Key, s.Label + "需填写有效整数。");
                        continue;
                    }
                    if (s.MinValue.HasValue && v < s.MinValue.Value)
                        res.AddError(s.Key, s.Label + "不能小于 " + s.MinValue.Value.ToString(CultureInfo.InvariantCulture) + "。");
                    if (s.MaxValue.HasValue && v > s.MaxValue.Value)
                        res.AddError(s.Key, s.Label + "不能大于 " + s.MaxValue.Value.ToString(CultureInfo.InvariantCulture) + "。");
                }
                else if (s.Kind == PluginSettingKind.Decimal)
                {
                    double v;
                    if (!OutputPathGuard.TryConvertDouble(raw, out v))
                    {
                        res.AddError(s.Key, s.Label + "需填写有效数字。");
                        continue;
                    }
                    if (s.MinValue.HasValue && v < s.MinValue.Value)
                        res.AddError(s.Key, s.Label + "不能小于 " + s.MinValue.Value.ToString(CultureInfo.InvariantCulture) + "。");
                    if (s.MaxValue.HasValue && v > s.MaxValue.Value)
                        res.AddError(s.Key, s.Label + "不能大于 " + s.MaxValue.Value.ToString(CultureInfo.InvariantCulture) + "。");
                }
                else if (s.Kind == PluginSettingKind.Toggle || s.Kind == PluginSettingKind.CheckBox)
                {
                    bool b;
                    if (!OutputPathGuard.TryConvertBool(raw, out b))
                        res.AddError(s.Key, s.Label + "需为有效的布尔值。");
                }
                else if (s.Kind == PluginSettingKind.Choice && s.Options != null && s.Options.Count > 0)
                {
                    bool matched = false;
                    string rawStr = Convert.ToString(raw, CultureInfo.InvariantCulture);
                    for (int j = 0; j < s.Options.Count; j++)
                    {
                        string optStr = Convert.ToString(s.Options[j].Value, CultureInfo.InvariantCulture);
                        if (string.Equals(rawStr, optStr, StringComparison.OrdinalIgnoreCase))
                        {
                            matched = true;
                            break;
                        }
                    }
                    if (!matched)
                        res.AddError(s.Key, s.Label + "选择了不支持的值。");
                }
            }

            return res;
        }

        public static SettingsValidationResult ValidateBuiltInPluginDefaults(string pluginKey, Dictionary<string, object> values)
        {
            SettingsValidationResult res = ValidateAgainstSchemas(GetBuiltInPluginSettingSchemas(pluginKey), values);
            if (values == null)
                return res;

            if (string.Equals(pluginKey, "art", StringComparison.OrdinalIgnoreCase))
            {
                object scaleObj;
                if (TryGetIgnoreCase(values, "scale", out scaleObj))
                {
                    int scale;
                    if (!OutputPathGuard.TryConvertInt(scaleObj, out scale)
                        || (scale != 1 && scale != 5 && scale != 10 && scale != 20))
                    {
                        if (res.IsValid)
                            res.AddError("scale", "导出倍率仅支持 1×、5×、10× 或 20×。");
                    }
                }
            }
            else if (string.Equals(pluginKey, "sn", StringComparison.OrdinalIgnoreCase))
            {
                CheckRangeLong(values, "start", "起始流水号", 0, 99999999999999L, res);
                CheckRangeInt(values, "digits", "流水位数", 1, 14, res);
                CheckRangeInt(values, "count", "生成数量", 1, 100000, res);
                CheckRangeInt(values, "perBox", "每箱数量", 1, 500, res);
                CheckRangeInt(values, "columns", "每行列数", 1, 32, res);
                CheckRangeDouble(values, "width", "单码宽度", 5, 1000, res);
                CheckRangeDouble(values, "height", "单码高度", 2, 1000, res);
                CheckRangeDouble(values, "gapX", "横向间距", 0, 500, res);
                CheckRangeDouble(values, "gapY", "纵向间距", 0, 500, res);
                CheckRangeDouble(values, "margin", "页边距", 0, 500, res);
                CheckRangeDouble(values, "extension", "画布外扩", 0, 500, res);
                CheckRangeDouble(values, "font", "字高", 0.5, 50, res);
                CheckRangeDouble(values, "totalW", "整版总宽", 1, 5000, res);
                CheckRangeDouble(values, "totalH", "整版总高", 1, 5000, res);
                CheckRangeDouble(values, "padding", "刀线内距/外扩", 0, 100, res);
                CheckRangeDouble(values, "stroke", "刀线线宽", 0.01, 2, res);

                if (res.IsValid)
                {
                    long start = 1;
                    int count = 100;
                    int digits = 5;
                    object tmp;
                    if (TryGetIgnoreCase(values, "start", out tmp)) OutputPathGuard.TryConvertLong(tmp, out start);
                    if (TryGetIgnoreCase(values, "count", out tmp)) OutputPathGuard.TryConvertInt(tmp, out count);
                    if (TryGetIgnoreCase(values, "digits", out tmp)) OutputPathGuard.TryConvertInt(tmp, out digits);
                    long last = start + count - 1;
                    if (last.ToString(CultureInfo.InvariantCulture).Length > digits)
                        res.AddError("count", "末号超出流水位数，请调大位数或减少默认数量。");
                }
            }
            else if (string.Equals(pluginKey, "dieline", StringComparison.OrdinalIgnoreCase))
            {
                CheckRangeDouble(values, "board", "默认纸厚", 0, 10, res);
                CheckRangeInt(values, "basis", "默认尺寸基准", 0, 2, res);
                CheckRangeDouble(values, "reliefGap", "默认水口宽度", 0, 8, res);
                CheckRangeDouble(values, "slotWidth", "默认实体锁槽宽", 0, 12, res);
            }

            return res;
        }

        /// <summary>
        /// Always returns a deep-cloned snapshot of plugin defaults for creating a NEW task.
        /// Mutating the returned dictionary NEVER affects stored defaults or other running tasks.
        /// </summary>
        public Dictionary<string, object> GetPluginDefaults(string pluginKey)
        {
            Dictionary<string, object> result = GetFactoryPluginDefaults(pluginKey);
            if (string.IsNullOrWhiteSpace(pluginKey) || PluginDefaults == null)
                return result;

            Dictionary<string, object> stored = FindPluginDefaultsLocked(pluginKey);
            if (stored != null)
            {
                foreach (KeyValuePair<string, object> kv in stored)
                {
                    if (!string.IsNullOrEmpty(kv.Key))
                        result[kv.Key] = OutputPathGuard.CloneValue(kv.Value);
                }
            }
            return result;
        }

        /// <summary>
        /// Validates and updates defaults for NEW tasks of a plugin.
        /// If validation fails, original defaults in memory and on disk are NEVER overwritten.
        /// </summary>
        public bool TryUpdatePluginDefaults(
            string pluginKey,
            Dictionary<string, object> values,
            Func<Dictionary<string, object>, SettingsValidationResult> customValidator,
            out SettingsValidationResult validation,
            bool saveImmediately = true)
        {
            validation = new SettingsValidationResult();
            if (string.IsNullOrWhiteSpace(pluginKey))
            {
                validation.AddError("pluginKey", "插件标识不能为空。");
                return false;
            }
            if (values == null)
            {
                validation.AddError("values", "默认值参数不能为空。");
                return false;
            }

            SettingsValidationResult builtInCheck = ValidateBuiltInPluginDefaults(pluginKey, values);
            validation.Merge(builtInCheck);
            if (customValidator != null)
            {
                SettingsValidationResult customCheck = customValidator(values);
                validation.Merge(customCheck);
            }

            if (!validation.IsValid)
                return false;

            if (PluginDefaults == null)
                PluginDefaults = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);

            Dictionary<string, object> merged = GetPluginDefaults(pluginKey);
            foreach (KeyValuePair<string, object> kv in values)
            {
                if (!string.IsNullOrEmpty(kv.Key))
                    merged[kv.Key] = NormalizePluginDefaultValue(pluginKey, kv.Key, kv.Value);
            }

            string normalizedKey = pluginKey.Trim();
            RemovePluginDefaultsKeyIgnoreCase(normalizedKey);
            PluginDefaults[normalizedKey] = OutputPathGuard.CloneDictionary(merged);

            if (saveImmediately)
                Save();

            RaiseChanged("plugin:" + normalizedKey);
            return true;
        }

        public void ResetPluginDefaults(string pluginKey, bool saveImmediately = true)
        {
            if (string.IsNullOrWhiteSpace(pluginKey))
                return;
            string normalizedKey = pluginKey.Trim();
            if (PluginDefaults != null)
                RemovePluginDefaultsKeyIgnoreCase(normalizedKey);
            if (saveImmediately)
                Save();
            RaiseChanged("plugin:" + normalizedKey);
        }

        // ---------------- Recent Prompts & Recent Tasks ----------------

        public void AddRecentPrompt(string prompt, int maxCount)
        {
            if (string.IsNullOrWhiteSpace(prompt))
                return;
            string trimmed = prompt.Trim();
            if (RecentPrompts == null)
                RecentPrompts = new List<string>();
            for (int i = RecentPrompts.Count - 1; i >= 0; i--)
            {
                if (string.Equals(RecentPrompts[i], trimmed, StringComparison.OrdinalIgnoreCase))
                    RecentPrompts.RemoveAt(i);
            }
            RecentPrompts.Insert(0, trimmed);
            if (maxCount > 0)
            {
                while (RecentPrompts.Count > maxCount)
                    RecentPrompts.RemoveAt(RecentPrompts.Count - 1);
            }
        }

        public void AddRecentTask(RecentTaskRecord record, int maxCount = 12, bool saveImmediately = false)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.PluginKey))
                return;
            if (RecentTasks == null)
                RecentTasks = new List<RecentTaskRecord>();

            RecentTaskRecord copy = record.Clone();
            if (string.IsNullOrWhiteSpace(copy.LastUsedUtc))
                copy.LastUsedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);

            for (int i = RecentTasks.Count - 1; i >= 0; i--)
            {
                RecentTaskRecord existing = RecentTasks[i];
                if (existing == null)
                {
                    RecentTasks.RemoveAt(i);
                    continue;
                }
                bool sameTaskId = !string.IsNullOrEmpty(copy.TaskId)
                    && string.Equals(existing.TaskId, copy.TaskId, StringComparison.OrdinalIgnoreCase);
                bool sameTitleAndPlugin = string.Equals(existing.PluginKey, copy.PluginKey, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(existing.Title, copy.Title, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(copy.Title);
                if (sameTaskId || sameTitleAndPlugin)
                    RecentTasks.RemoveAt(i);
            }

            RecentTasks.Insert(0, copy);
            if (maxCount > 0)
            {
                while (RecentTasks.Count > maxCount)
                    RecentTasks.RemoveAt(RecentTasks.Count - 1);
            }

            if (saveImmediately)
            {
                try { Save(); }
                catch { }
            }
            RaiseChanged("recent");
        }

        public void ClearRecentTasks(bool saveImmediately = false)
        {
            if (RecentTasks == null)
                RecentTasks = new List<RecentTaskRecord>();
            else
                RecentTasks.Clear();
            if (saveImmediately)
            {
                try { Save(); }
                catch { }
            }
            RaiseChanged("recent");
        }

        public string GetEffectiveOutputRoot()
        {
            if (!string.IsNullOrWhiteSpace(DefaultOutputRoot))
                return DefaultOutputRoot;
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(desktop))
                desktop = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return Path.Combine(desktop, "提效工具箱输出");
        }

        public SettingsStore Clone()
        {
            SettingsStore copy = new SettingsStore(_filePath);
            copy.SchemaVersion = SchemaVersion;
            copy.MigratedFromVersion = MigratedFromVersion;
            copy.BackupFilePath = BackupFilePath;
            copy.Backup50FilePath = Backup50FilePath;
            copy.ProviderPreset = ProviderPreset;
            copy.BaseUrl = BaseUrl;
            copy.Model = Model;
            copy.EncryptedApiKey = EncryptedApiKey;
            copy.ExecutionMode = ExecutionMode;
            copy.AiTimeoutSeconds = AiTimeoutSeconds;
            copy.AiMaxToolRounds = AiMaxToolRounds;
            copy.AiAllowWorkspaceVision = AiAllowWorkspaceVision;
            copy._themeMode = _themeMode;
            copy._isDarkTheme = _isDarkTheme;
            copy._layoutDockSide = _layoutDockSide;
            copy.ReduceMotion = ReduceMotion;
            copy.ConfirmOnCloseBusy = ConfirmOnCloseBusy;
            copy.DefaultOutputRoot = DefaultOutputRoot;
            copy.ConflictPolicy = ConflictPolicy;
            copy.PinnedPlugins = PinnedPlugins != null ? new List<string>(PinnedPlugins) : new List<string>();
            copy.SidebarCollapsed = SidebarCollapsed;
            copy.CompactWidth = CompactWidth;
            copy.CompactHeight = CompactHeight;
            copy.LastWorkspaceWidth = LastWorkspaceWidth;
            copy.LastWorkspaceHeight = LastWorkspaceHeight;
            copy.AiDockWidth = AiDockWidth;
            copy.LastMonitorDeviceName = LastMonitorDeviceName ?? "";
            copy.RecentPrompts = RecentPrompts != null ? new List<string>(RecentPrompts) : new List<string>();
            copy.HasLoadError = HasLoadError;
            copy.LoadError = LoadError ?? "";
            copy.MigrationFailed = MigrationFailed;
            copy.MigrationError = MigrationError ?? "";
            copy.IsUsingFallbackDefaults = IsUsingFallbackDefaults;
            copy.ApiKeyDecryptionFailed = ApiKeyDecryptionFailed;
            copy.ApiKeyWarning = ApiKeyWarning ?? "";
            copy.ImageProviderPreset = ImageProviderPreset;
            copy.ImageApiProtocol = ImageApiProtocol;
            copy.ImageBaseUrl = ImageBaseUrl;
            copy.ImageModel = ImageModel;
            copy.ImageEncryptedApiKey = ImageEncryptedApiKey;
            copy.ImageReuseMainAiKey = ImageReuseMainAiKey;
            copy.ImageTimeoutSeconds = ImageTimeoutSeconds;
            copy.ImageLegacyConfigMigrated = ImageLegacyConfigMigrated;
            copy.ImageCustomModels = _imageCustomModels != null ? new List<string>(_imageCustomModels) : new List<string>();
            copy.ImageApiKeyDecryptionFailed = ImageApiKeyDecryptionFailed;
            copy.ImageApiKeyWarning = ImageApiKeyWarning ?? "";
            copy.PluginDefaults = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            if (PluginDefaults != null)
            {
                foreach (KeyValuePair<string, Dictionary<string, object>> kv in PluginDefaults)
                    copy.PluginDefaults[kv.Key] = OutputPathGuard.CloneDictionary(kv.Value);
            }
            copy.RecentTasks = new List<RecentTaskRecord>();
            if (RecentTasks != null)
            {
                for (int i = 0; i < RecentTasks.Count; i++)
                {
                    if (RecentTasks[i] != null)
                        copy.RecentTasks.Add(RecentTasks[i].Clone());
                }
            }
            return copy;
        }

        // ---------------- Persistence & Backup / Auto-Migration (1.0 -> 7.0 -> 6.0-flash -> 5.0 -> 4.8) ----------------

        public static SettingsStore Load()
        {
            if (HasDirectConfigOverride()
                && string.IsNullOrWhiteSpace(GetEnvWithFallback(EnvLocalAppData, LegacyEnvLocalAppData70)))
            {
                return Load(DefaultPath);
            }
            return LoadWithMigration(
                DefaultPath,
                LegacyPath70,
                LegacyPath60Flash,
                LegacyPath50,
                LegacyPath48,
                Backup70Path,
                Backup60FlashPath,
                Backup50Path);
        }

        // Preserved 6.0-flash signature for backward compatibility and existing tests
        public static SettingsStore LoadWithMigration(
            string targetPath,
            string legacy50Path,
            string legacy48Path,
            string backup50Path)
        {
            return LoadWithMigration(targetPath, null, null, legacy50Path, legacy48Path, null, null, backup50Path);
        }

        public static SettingsStore LoadWithMigration(
            string targetPath,
            string legacy60FlashPath,
            string legacy50Path,
            string legacy48Path,
            string backup60FlashPath,
            string backup50Path)
        {
            return LoadWithMigration(targetPath, null, legacy60FlashPath, legacy50Path, legacy48Path, null, backup60FlashPath, backup50Path);
        }

        public static SettingsStore LoadWithMigration(
            string targetPath,
            string legacy70Path,
            string legacy60FlashPath,
            string legacy50Path,
            string legacy48Path,
            string backup70Path,
            string backup60FlashPath,
            string backup50Path)
        {
            string target = string.IsNullOrEmpty(targetPath) ? DefaultPath : targetPath;
            if (File.Exists(target))
                return Load(target);

            string targetDir = Path.GetDirectoryName(target) ?? "";

            if (!string.IsNullOrEmpty(legacy70Path) && File.Exists(legacy70Path))
            {
                string effectiveBackup70 = string.IsNullOrEmpty(backup70Path)
                    ? Path.Combine(targetDir, ToolboxIdentity.Backup70FileName)
                    : backup70Path;
                return MigrateFromLegacy(target, legacy70Path, "7.0", effectiveBackup70);
            }

            if (!string.IsNullOrEmpty(legacy60FlashPath) && File.Exists(legacy60FlashPath))
            {
                string effectiveBackup = string.IsNullOrEmpty(backup60FlashPath)
                    ? Path.Combine(targetDir, ToolboxIdentity.Backup60FlashFileName)
                    : backup60FlashPath;
                return MigrateFromLegacy(target, legacy60FlashPath, "6.0-flash", effectiveBackup);
            }

            if (!string.IsNullOrEmpty(legacy50Path) && File.Exists(legacy50Path))
            {
                string effectiveBackup = string.IsNullOrEmpty(backup50Path)
                    ? Path.Combine(targetDir, ToolboxIdentity.Backup50FileName)
                    : backup50Path;
                return MigrateFromLegacy(target, legacy50Path, "5.0", effectiveBackup);
            }

            if (!string.IsNullOrEmpty(legacy48Path) && File.Exists(legacy48Path))
            {
                string backup48 = Path.Combine(targetDir, ToolboxIdentity.Backup48FileName);
                return MigrateFromLegacy(target, legacy48Path, "4.8", backup48);
            }

            SettingsStore clean = new SettingsStore(target);
            clean.TryMigrateLegacyPackagingImageConfig(target);
            return clean;
        }

        private static SettingsStore MigrateFromLegacy(
            string target,
            string sourcePath,
            string sourceVersion,
            string backupPath)
        {
            SettingsStore fallback = new SettingsStore(target);

            // Step 1: Byte-for-byte backup of original source file ONLY ONCE (source stays read-only)
            string backupError;
            if (!TryCreateBackupCopy(sourcePath, backupPath, out backupError))
            {
                fallback.HasLoadError = true;
                fallback.MigrationFailed = true;
                fallback.IsUsingFallbackDefaults = true;
                fallback.MigrationError = "从 " + sourceVersion + " 备份旧配置失败：" + backupError + "；已保留原配置未覆盖。";
                fallback.LoadError = fallback.MigrationError;
                return fallback;
            }

            // Step 2: Strict parse of source file (corrupt JSON must NOT be overwritten with defaults)
            SettingsStore migrated;
            string parseError;
            if (!TryReadStrict(sourcePath, out migrated, out parseError))
            {
                fallback.HasLoadError = true;
                fallback.MigrationFailed = true;
                fallback.IsUsingFallbackDefaults = true;
                fallback.MigrationError = "从 " + sourceVersion + " 迁移配置失败：" + parseError + "；已保留原配置与备份未覆盖。";
                fallback.LoadError = fallback.MigrationError;
                return fallback;
            }

            migrated.FilePath = target;
            migrated.SchemaVersion = CurrentSchemaVersion;
            migrated.MigratedFromVersion = sourceVersion;
            migrated.BackupFilePath = backupPath;
            migrated.Backup50FilePath = backupPath;

            // Fill safe defaults only for missing optional newer enum fields prior to validation
            if (string.IsNullOrWhiteSpace(migrated.ConflictPolicy))
                migrated.ConflictPolicy = ConflictAutoSuffix;
            if (string.IsNullOrWhiteSpace(migrated.ExecutionMode))
                migrated.ExecutionMode = ModeConfirmBeforeWrite;
            if (string.IsNullOrWhiteSpace(migrated.ProviderPreset))
                migrated.ProviderPreset = "DeepSeek";

            // Step 3: Validate migrated important settings before writing target
            SettingsValidationResult validation = migrated.ValidateCurrent();
            if (!validation.IsValid)
            {
                fallback.HasLoadError = true;
                fallback.MigrationFailed = true;
                fallback.IsUsingFallbackDefaults = true;
                fallback.MigrationError = "从 " + sourceVersion + " 迁移配置校验未通过：" + validation.FirstError + " 已保留原配置与备份未覆盖。";
                fallback.LoadError = fallback.MigrationError;
                return fallback;
            }

            migrated.Normalize();
            migrated.CheckApiKeyReadability();
            migrated.TryMigrateLegacyPackagingImageConfig(target);
            migrated.CheckImageApiKeyReadability();

            // Step 4: Write temp file and atomically replace target
            try
            {
                migrated.Save(target);
            }
            catch
            {
                fallback.HasLoadError = true;
                fallback.MigrationFailed = true;
                fallback.IsUsingFallbackDefaults = true;
                fallback.MigrationError = "写入迁移后的 1.0 配置文件失败，已保留原配置与备份未覆盖。";
                fallback.LoadError = fallback.MigrationError;
                return fallback;
            }

            return migrated;
        }

        public static SettingsStore Load(string path)
        {
            string target = string.IsNullOrEmpty(path) ? DefaultPath : path;
            SettingsStore defaults = new SettingsStore(target);

            if (!File.Exists(target))
            {
                defaults.TryMigrateLegacyPackagingImageConfig(target);
                return defaults;
            }

            SettingsStore loaded;
            string errorReason;
            if (!TryReadStrict(target, out loaded, out errorReason))
            {
                defaults.HasLoadError = true;
                defaults.LoadError = errorReason + "；已保留原配置文件未覆盖，当前以默认配置运行。";
                defaults.IsUsingFallbackDefaults = true;
                return defaults;
            }

            loaded.FilePath = target;
            loaded.Normalize();
            loaded.CheckApiKeyReadability();
            if (loaded.TryMigrateLegacyPackagingImageConfig(target))
            {
                try { loaded.Save(target); }
                catch { }
            }
            loaded.CheckImageApiKeyReadability();
            return loaded;
        }

        private static bool TryReadStrict(string path, out SettingsStore loaded, out string errorReason)
        {
            loaded = null;
            errorReason = "";
            string json;
            try
            {
                json = File.ReadAllText(path, Encoding.UTF8);
            }
            catch
            {
                errorReason = "无法读取配置文件";
                return false;
            }

            if (string.IsNullOrWhiteSpace(json))
            {
                errorReason = "配置文件内容为空";
                return false;
            }

            try
            {
                JavaScriptSerializer serializer = CreateSerializer();
                object rootObj = serializer.DeserializeObject(json);
                if (!(rootObj is IDictionary<string, object>))
                {
                    errorReason = "配置文件格式损坏（根元素不是 JSON 对象）";
                    return false;
                }

                SettingsStore parsed = serializer.Deserialize<SettingsStore>(json);
                if (parsed == null)
                {
                    errorReason = "配置文件解析为空";
                    return false;
                }

                loaded = parsed;
                return true;
            }
            catch
            {
                errorReason = "配置文件 JSON 格式损坏";
                return false;
            }
        }

        public void Save()
        {
            Save(_filePath);
        }

        public void Save(string path)
        {
            string target = string.IsNullOrEmpty(path) ? DefaultPath : path;
            _filePath = target;
            SchemaVersion = CurrentSchemaVersion;
            UpgradeLegacyApiKeyIfNeeded();
            Normalize();

            string dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            JavaScriptSerializer serializer = CreateSerializer();
            string json = serializer.Serialize(this);

            string tempPath = target + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp";
            try
            {
                File.WriteAllText(tempPath, json, Encoding.UTF8);
                try
                {
                    if (File.Exists(target))
                        File.Replace(tempPath, target, null, true);
                    else
                        File.Move(tempPath, target);
                }
                catch
                {
                    if (File.Exists(target))
                        File.Delete(target);
                    File.Move(tempPath, target);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                        File.Delete(tempPath);
                }
                catch
                {
                }
                throw;
            }
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = int.MaxValue;
            return s;
        }

        private static bool TryCreateBackupCopy(string sourcePath, string backupPath, out string errorReason)
        {
            errorReason = "";
            if (string.IsNullOrEmpty(sourcePath) || string.IsNullOrEmpty(backupPath) || !File.Exists(sourcePath))
            {
                errorReason = "源配置文件不存在";
                return false;
            }
            try
            {
                string dir = Path.GetDirectoryName(backupPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                if (!File.Exists(backupPath))
                    File.Copy(sourcePath, backupPath, false);
                return File.Exists(backupPath);
            }
            catch
            {
                errorReason = "无法写入备份文件";
                return false;
            }
        }

        private void UpgradeLegacyApiKeyIfNeeded()
        {
            if (!string.IsNullOrEmpty(EncryptedApiKey))
            {
                string plain = GetApiKey();
                if (_decryptedWithLegacyEntropy && !string.IsNullOrEmpty(plain))
                    SetApiKey(plain);
            }
            if (!string.IsNullOrEmpty(ImageEncryptedApiKey))
            {
                string imgPlain = GetImageApiKey();
                if (_imageDecryptedWithLegacyEntropy && !string.IsNullOrEmpty(imgPlain))
                    SetImageApiKey(imgPlain);
            }
        }

        private static double NormalizeCompactWidth(double width)
        {
            if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0)
                return DefaultCompactWidth;
            if (width < MinCompactWidth) return MinCompactWidth;
            if (width > MaxCompactWidth) return MaxCompactWidth;
            return Math.Round(width, 1);
        }

        private static double NormalizeCompactHeight(double height)
        {
            if (double.IsNaN(height) || double.IsInfinity(height) || height <= 0)
                return DefaultCompactHeight;
            if (height < MinCompactHeight) return MinCompactHeight;
            if (height > MaxCompactHeight) return MaxCompactHeight;
            return Math.Round(height, 1);
        }

        private static double NormalizeWorkspaceWidth(double width)
        {
            if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0)
                return DefaultWorkspaceWidth;
            if (width < 400.0) return 400.0;
            if (width > 10000.0) return 10000.0;
            return Math.Round(width, 1);
        }

        private static double NormalizeWorkspaceHeight(double height)
        {
            if (double.IsNaN(height) || double.IsInfinity(height) || height <= 0)
                return DefaultWorkspaceHeight;
            if (height < 300.0) return 300.0;
            if (height > 10000.0) return 10000.0;
            return Math.Round(height, 1);
        }

        private static double NormalizeAiDockWidth(double width)
        {
            if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0.0)
                return DefaultAiDockWidth;
            if (width < MinAiDockWidth) return MinAiDockWidth;
            if (width > MaxAiDockWidth) return MaxAiDockWidth;
            return Math.Round(width, 1);
        }

        private void Normalize()
        {
            if (SchemaVersion <= 0)
                SchemaVersion = CurrentSchemaVersion;
            if (MigratedFromVersion == null)
                MigratedFromVersion = "";
            if (BackupFilePath == null)
                BackupFilePath = "";
            if (Backup50FilePath == null)
                Backup50FilePath = "";
            if (string.IsNullOrEmpty(BackupFilePath) && !string.IsNullOrEmpty(Backup50FilePath))
                BackupFilePath = Backup50FilePath;
            if (string.IsNullOrEmpty(Backup50FilePath) && !string.IsNullOrEmpty(BackupFilePath))
                Backup50FilePath = BackupFilePath;
            if (string.IsNullOrWhiteSpace(ProviderPreset))
                ProviderPreset = "DeepSeek";
            if (BaseUrl == null)
                BaseUrl = "";
            if (Model == null)
                Model = "";
            if (EncryptedApiKey == null)
                EncryptedApiKey = "";
            if (!string.Equals(ExecutionMode, ModeAuto, StringComparison.OrdinalIgnoreCase))
                ExecutionMode = ModeConfirmBeforeWrite;
            else
                ExecutionMode = ModeAuto;
            if (AiTimeoutSeconds < MinAiTimeoutSeconds || AiTimeoutSeconds > MaxAiTimeoutSeconds)
                AiTimeoutSeconds = DefaultAiTimeoutSeconds;
            if (AiMaxToolRounds < MinAiMaxToolRounds || AiMaxToolRounds > MaxAiMaxToolRounds)
                AiMaxToolRounds = DefaultAiMaxToolRounds;
            if (DefaultOutputRoot == null)
                DefaultOutputRoot = "";
            ConflictPolicy = NormalizeConflictPolicy(ConflictPolicy);
            if (string.IsNullOrEmpty(_themeMode))
                _themeMode = _isDarkTheme ? ThemeDark : ThemeLight;
            else
                _themeMode = NormalizeThemeMode(_themeMode);
            _layoutDockSide = NormalizeLayoutDockSide(_layoutDockSide);
            CompactWidth = NormalizeCompactWidth(CompactWidth);
            CompactHeight = NormalizeCompactHeight(CompactHeight);
            LastWorkspaceWidth = NormalizeWorkspaceWidth(LastWorkspaceWidth);
            LastWorkspaceHeight = NormalizeWorkspaceHeight(LastWorkspaceHeight);
            AiDockWidth = NormalizeAiDockWidth(AiDockWidth);
            if (LastMonitorDeviceName == null)
                LastMonitorDeviceName = "";
            if (PinnedPlugins == null)
                PinnedPlugins = new List<string>();
            if (RecentPrompts == null)
                RecentPrompts = new List<string>();
            if (PluginDefaults == null)
                PluginDefaults = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            if (RecentTasks == null)
                RecentTasks = new List<RecentTaskRecord>();
            if (LoadError == null)
                LoadError = "";
            if (MigrationError == null)
                MigrationError = "";
            if (ApiKeyWarning == null)
                ApiKeyWarning = "";
            if (ImageBaseUrl == null)
                ImageBaseUrl = DefaultImageBaseUrl;
            else
                ImageBaseUrl = ImageBaseUrl.Trim();
            string normImgPreset = NormalizeImageProviderPreset(ImageProviderPreset);
            string normImgProto = NormalizeImageApiProtocol(ImageApiProtocol);
            SyncImagePresetAndProtocol(ref normImgPreset, ref normImgProto, ImageBaseUrl);
            ImageProviderPreset = normImgPreset;
            ImageApiProtocol = normImgProto;
            if (string.IsNullOrWhiteSpace(ImageModel))
                ImageModel = DefaultImageModel;
            else
                ImageModel = ImageModel.Trim();
            if (ImageEncryptedApiKey == null)
                ImageEncryptedApiKey = "";
            if (ImageTimeoutSeconds < MinImageTimeoutSeconds || ImageTimeoutSeconds > MaxImageTimeoutSeconds)
                ImageTimeoutSeconds = DefaultImageTimeoutSeconds;
            _imageCustomModels = CleanImageModelList(_imageCustomModels);
            if (ImageApiKeyWarning == null)
                ImageApiKeyWarning = "";
        }

        private void RaiseChanged(string scope)
        {
            Action<SettingsStore, string> handler = Changed;
            if (handler != null)
            {
                try { handler(this, scope ?? ""); }
                catch { }
            }
        }

        private Dictionary<string, object> FindPluginDefaultsLocked(string pluginKey)
        {
            if (PluginDefaults == null)
                return null;
            Dictionary<string, object> found;
            if (PluginDefaults.TryGetValue(pluginKey, out found))
                return found;
            foreach (KeyValuePair<string, Dictionary<string, object>> kv in PluginDefaults)
            {
                if (string.Equals(kv.Key, pluginKey, StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            }
            return null;
        }

        private void RemovePluginDefaultsKeyIgnoreCase(string pluginKey)
        {
            if (PluginDefaults == null)
                return;
            List<string> toRemove = new List<string>();
            foreach (string k in PluginDefaults.Keys)
            {
                if (string.Equals(k, pluginKey, StringComparison.OrdinalIgnoreCase))
                    toRemove.Add(k);
            }
            for (int i = 0; i < toRemove.Count; i++)
                PluginDefaults.Remove(toRemove[i]);
        }

        private static string NormalizeThemeMode(string value)
        {
            if (string.Equals(value, ThemeDark, StringComparison.OrdinalIgnoreCase))
                return ThemeDark;
            if (string.Equals(value, ThemeSystem, StringComparison.OrdinalIgnoreCase))
                return ThemeSystem;
            return ThemeLight;
        }

        public static string NormalizeLayoutDockSide(string value)
        {
            if (string.Equals(value, DockSideLeft, StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "mirrored", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "mirror", StringComparison.OrdinalIgnoreCase))
                return DockSideLeft;
            return DockSideRight;
        }

        private static string NormalizeConflictPolicy(string value)
        {
            if (string.Equals(value, ConflictOverwrite, StringComparison.OrdinalIgnoreCase))
                return ConflictOverwrite;
            if (string.Equals(value, ConflictSkip, StringComparison.OrdinalIgnoreCase))
                return ConflictSkip;
            return ConflictAutoSuffix;
        }

        private static bool TryGetIgnoreCase(Dictionary<string, object> dict, string key, out object value)
        {
            value = null;
            if (dict == null || string.IsNullOrEmpty(key))
                return false;
            if (dict.TryGetValue(key, out value))
                return true;
            foreach (KeyValuePair<string, object> kv in dict)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = kv.Value;
                    return true;
                }
            }
            return false;
        }

        private static void CheckRangeInt(Dictionary<string, object> dict, string key, string label, int min, int max, SettingsValidationResult res)
        {
            object raw;
            if (!TryGetIgnoreCase(dict, key, out raw))
                return;
            int val;
            if (!OutputPathGuard.TryConvertInt(raw, out val) || val < min || val > max)
                res.AddError(key, label + "需为 " + min + " 至 " + max + " 之间的整数。");
        }

        private static void CheckRangeLong(Dictionary<string, object> dict, string key, string label, long min, long max, SettingsValidationResult res)
        {
            object raw;
            if (!TryGetIgnoreCase(dict, key, out raw))
                return;
            long val;
            if (!OutputPathGuard.TryConvertLong(raw, out val) || val < min || val > max)
                res.AddError(key, label + "需为有效的非负整数。");
        }

        private static void CheckRangeDouble(Dictionary<string, object> dict, string key, string label, double min, double max, SettingsValidationResult res)
        {
            object raw;
            if (!TryGetIgnoreCase(dict, key, out raw))
                return;
            double val;
            if (!OutputPathGuard.TryConvertDouble(raw, out val) || val < min || val > max)
                res.AddError(key, label + "需在 " + min.ToString(CultureInfo.InvariantCulture) + " 至 " + max.ToString(CultureInfo.InvariantCulture) + " 之间。");
        }

        private static object NormalizePluginDefaultValue(string pluginKey, string key, object val)
        {
            if (val == null)
                return null;
            IList<PluginSettingSchema> schemas = GetBuiltInPluginSettingSchemas(pluginKey);
            for (int i = 0; i < schemas.Count; i++)
            {
                PluginSettingSchema s = schemas[i];
                if (!string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (s.Kind == PluginSettingKind.Integer)
                {
                    int iv;
                    if (OutputPathGuard.TryConvertInt(val, out iv)) return iv;
                }
                else if (s.Kind == PluginSettingKind.Decimal)
                {
                    double dv;
                    if (OutputPathGuard.TryConvertDouble(val, out dv)) return dv;
                }
                else if (s.Kind == PluginSettingKind.Toggle || s.Kind == PluginSettingKind.CheckBox)
                {
                    bool bv;
                    if (OutputPathGuard.TryConvertBool(val, out bv)) return bv;
                }
                else if (s.Kind == PluginSettingKind.Choice && s.DefaultValue is int)
                {
                    int cv;
                    if (OutputPathGuard.TryConvertInt(val, out cv)) return cv;
                }
                break;
            }
            if (val is decimal)
                return (double)(decimal)val;
            return OutputPathGuard.CloneValue(val);
        }
    }
}
