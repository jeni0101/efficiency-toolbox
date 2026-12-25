using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;

namespace Toolbox.Core
{
    public static class PluginCategory
    {
        public const string Prepress = "prepress";
        public const string Labeling = "labeling";
        public const string Quality = "quality";
        public const string Packaging = "packaging";
        public const string BatchFiles = "batch_files";
        public const string External = "external";

        public static string DisplayName(string category)
        {
            if (string.Equals(category, Prepress, StringComparison.OrdinalIgnoreCase))
                return "印前与文版";
            if (string.Equals(category, Labeling, StringComparison.OrdinalIgnoreCase))
                return "标识与条码";
            if (string.Equals(category, Quality, StringComparison.OrdinalIgnoreCase))
                return "质检与比对";
            if (string.Equals(category, Packaging, StringComparison.OrdinalIgnoreCase))
                return "包装与刀线";
            if (string.Equals(category, BatchFiles, StringComparison.OrdinalIgnoreCase))
                return "批量与文档";
            if (string.Equals(category, External, StringComparison.OrdinalIgnoreCase))
                return "扩展插件";
            return string.IsNullOrEmpty(category) ? "扩展插件" : category;
        }

        public static int SortOrder(string category)
        {
            if (string.Equals(category, Prepress, StringComparison.OrdinalIgnoreCase))
                return 10;
            if (string.Equals(category, Labeling, StringComparison.OrdinalIgnoreCase))
                return 20;
            if (string.Equals(category, Quality, StringComparison.OrdinalIgnoreCase))
                return 30;
            if (string.Equals(category, Packaging, StringComparison.OrdinalIgnoreCase))
                return 35;
            if (string.Equals(category, BatchFiles, StringComparison.OrdinalIgnoreCase))
                return 40;
            if (string.Equals(category, External, StringComparison.OrdinalIgnoreCase))
                return 90;
            return 80;
        }

        public static string[] AllKeys()
        {
            return new string[] { Prepress, Labeling, Quality, Packaging, BatchFiles, External };
        }
    }

    public sealed class PluginDescriptor
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Summary { get; set; }
        public string IconGeoKey { get; set; }
        public string EmptyIconGeoKey { get; set; }
        public string EmptyHintText { get; set; }
        public string AccentKey { get; set; }
        public string Shortcut { get; set; }
        public string HelpTopicId { get; set; }
        public string[] Keywords { get; set; }
        public string[] SupportedExtensions { get; set; }
        public int Order { get; set; }
        public string Version { get; set; }
        public bool IsExternal { get; set; }
        public bool SupportsMultiInstance { get; set; }
        public bool HasSettingsPage { get; set; }

        public PluginDescriptor()
        {
            Key = "";
            Name = "";
            Category = PluginCategory.External;
            Summary = "";
            IconGeoKey = "";
            EmptyIconGeoKey = "";
            EmptyHintText = "";
            AccentKey = "AccentBrush";
            Shortcut = "";
            HelpTopicId = "";
            Keywords = new string[0];
            SupportedExtensions = new string[0];
            Order = 100;
            Version = "1.0.0";
            IsExternal = false;
            SupportsMultiInstance = false;
            HasSettingsPage = false;
        }

        public string GetEffectiveHelpTopicId()
        {
            if (!string.IsNullOrWhiteSpace(HelpTopicId))
                return HelpTopicId.Trim();
            if (string.Equals(Key, "sn", StringComparison.OrdinalIgnoreCase))
                return HelpTopicIds.Serial;
            if (string.Equals(Key, "art", StringComparison.OrdinalIgnoreCase))
                return HelpTopicIds.Art;
            if (string.Equals(Key, "proof", StringComparison.OrdinalIgnoreCase))
                return HelpTopicIds.Proof;
            if (string.Equals(Key, "dieline", StringComparison.OrdinalIgnoreCase))
                return HelpTopicIds.Dieline;
            if (string.Equals(Key, "home", StringComparison.OrdinalIgnoreCase))
                return HelpTopicIds.Home;
            return string.IsNullOrWhiteSpace(Key) ? HelpTopicIds.QuickStart : Key;
        }

        public string GetEffectiveEmptyIconGeoKey()
        {
            if (!string.IsNullOrWhiteSpace(EmptyIconGeoKey))
                return EmptyIconGeoKey;
            if (!string.IsNullOrWhiteSpace(IconGeoKey))
                return IconGeoKey;
            return "IconGeoExt";
        }

        public string GetEffectiveIconGeoKey()
        {
            if (!string.IsNullOrWhiteSpace(IconGeoKey))
                return IconGeoKey;
            return "IconGeoExt";
        }

        public bool MatchesExtension(string path)
        {
            if (string.IsNullOrEmpty(path) || SupportedExtensions == null || SupportedExtensions.Length == 0)
                return false;
            string ext = Path.GetExtension(path);
            if (string.IsNullOrEmpty(ext))
                return false;
            for (int i = 0; i < SupportedExtensions.Length; i++)
            {
                string candidate = SupportedExtensions[i];
                if (string.IsNullOrEmpty(candidate))
                    continue;
                if (!candidate.StartsWith("."))
                    candidate = "." + candidate;
                if (string.Equals(ext, candidate, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public bool MatchesQuery(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
                return true;
            string q = query.Trim();
            if (!string.IsNullOrEmpty(Name) && Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (!string.IsNullOrEmpty(Key) && Key.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (!string.IsNullOrEmpty(Summary) && Summary.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            string catName = PluginCategory.DisplayName(Category);
            if (!string.IsNullOrEmpty(catName) && catName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (Keywords != null)
            {
                for (int i = 0; i < Keywords.Length; i++)
                {
                    if (!string.IsNullOrEmpty(Keywords[i]) && Keywords[i].IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            return false;
        }
    }

    public interface IPluginHost
    {
        Window OwnerWindow { get; }
        string OutputRoot { get; }
        void Navigate(string pluginKey);
        void OpenAnotherWindow(string pluginKey);
        void OpenPath(string path);
        void NotifyStatus(string message);
        object GetSettings();
    }

    public interface IPluginHostV2 : IPluginHost
    {
        SettingsStore Settings { get; }
        PluginManager PluginManager { get; }
        IToolTaskSession ActiveSession { get; }

        IToolTaskSession OpenOrFocusTool(string pluginKey);
        IToolTaskSession CreateNewTask(string pluginKey, ToolPrefillPayload prefill = null);
        IToolTaskSession GetTaskSession(string taskId);
        void CloseTask(string taskId);

        void OpenHelp(string topicId);
        void OpenSettings(string sectionKey = null, string pluginKey = null);

        Dictionary<string, object> GetPluginDefaults(string pluginKey);
        SettingsValidationResult SavePluginDefaults(string pluginKey, Dictionary<string, object> values);

        void RecordRecentTask(RecentTaskRecord record);
        void ShowToast(string message, string level = "info");
    }

    public sealed class AiUiScreenshot
    {
        public bool Success { get; set; }
        public string Error { get; set; }
        public string FilePath { get; set; }
        public string Base64Jpeg { get; set; }
        public string MimeType { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public string Caption { get; set; }

        public AiUiScreenshot()
        {
            Success = false;
            Error = "";
            FilePath = "";
            Base64Jpeg = "";
            MimeType = "image/jpeg";
            Caption = "";
        }

        public static AiUiScreenshot Fail(string error)
        {
            return new AiUiScreenshot
            {
                Success = false,
                Error = string.IsNullOrWhiteSpace(error) ? "无法截取当前工具界面。" : error
            };
        }
    }

    public interface IAiWorkspaceInspector
    {
        Dictionary<string, object> CaptureLiveWorkspaceState();
        string FormatLiveWorkspaceContextForPrompt();
        AiUiScreenshot CaptureWorkspaceScreenshot(string target = "active", int maxEdgePx = 1152);
        void SetThemeMode(string themeMode);
        Dictionary<string, object> ManageWorkspaceTabs(string action, string pluginKey, string taskId);
    }

    public interface IAiActivityHost
    {
        bool IsAiBusy { get; }
        string CurrentAiPhaseText { get; }
        event Action<bool, string> AiActivityChanged;
        void RequestStopAiTurn();
    }

    public interface IAiConversationBridge
    {
        bool SendPromptToMainAi(string prompt, IList<string> attachmentPaths, bool autoSend);
        bool IsMainAiConfigured();
    }

    public sealed class DielinePanelZone
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public double XMm { get; set; }
        public double YMm { get; set; }
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
        public string Role { get; set; }

        public DielinePanelZone()
        {
            Key = "";
            Label = "";
            Role = "";
        }
    }

    public sealed class DielineSegmentDto
    {
        public double X1 { get; set; }
        public double Y1 { get; set; }
        public double X2 { get; set; }
        public double Y2 { get; set; }
        public int Layer { get; set; }

        public DielineSegmentDto()
        {
        }

        public DielineSegmentDto(double x1, double y1, double x2, double y2, int layer)
        {
            X1 = x1;
            Y1 = y1;
            X2 = x2;
            Y2 = y2;
            Layer = layer;
        }
    }

    public sealed class DielineDesignSnapshot
    {
        public bool HasDieline { get; set; }
        public string SourceTabTitle { get; set; }
        public string SourceTaskId { get; set; }
        public int BoxId { get; set; }
        public string BoxCode { get; set; }
        public string BoxName { get; set; }
        public string Category { get; set; }
        public string StyleFamily { get; set; }
        public double LengthMm { get; set; }
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
        public double PaperThicknessMm { get; set; }
        public string PaperName { get; set; }
        public string SizeBasisName { get; set; }
        public double FlatWidthMm { get; set; }
        public double FlatHeightMm { get; set; }
        public double OffsetXMm { get; set; }
        public double OffsetYMm { get; set; }
        public string SpecJson { get; set; }
        public string Error { get; set; }
        public List<DielineSegmentDto> Segments { get; set; }
        public List<DielinePanelZone> PanelZones { get; set; }
        public byte[] BlueprintPngBytes { get; set; }

        public DielineDesignSnapshot()
        {
            SourceTabTitle = "";
            SourceTaskId = "";
            BoxCode = "";
            BoxName = "";
            Category = "";
            StyleFamily = "";
            PaperName = "";
            SizeBasisName = "";
            SpecJson = "";
            Error = "";
            Segments = new List<DielineSegmentDto>();
            PanelZones = new List<DielinePanelZone>();
        }

        public static DielineDesignSnapshot Empty(string error = null)
        {
            return new DielineDesignSnapshot
            {
                HasDieline = false,
                Error = error ?? ""
            };
        }
    }

    public interface IDielineDesignBridge
    {
        DielineDesignSnapshot CaptureActiveDielineSnapshot(int blueprintMaxEdgePx = 1280);
        DielineDesignSnapshot LoadDielineFromJson(string json, int blueprintMaxEdgePx = 1280);
    }

    public enum AiToolSafety
    {
        ReadOnly,
        AutoRun,
        ConfirmBeforeWrite
    }

    public sealed class AiConfirmationSpec
    {
        public string Title { get; set; }
        public string Summary { get; set; }
        public Dictionary<string, string> Details { get; set; }
        public string ConfirmLabel { get; set; }
        public string CancelLabel { get; set; }

        public AiConfirmationSpec()
        {
            Title = "确认执行操作";
            Summary = "";
            Details = new Dictionary<string, string>();
            ConfirmLabel = "确认执行";
            CancelLabel = "取消";
        }
    }

    public sealed class AiToolResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public Dictionary<string, object> Data { get; set; }
        public List<string> PreviewPaths { get; set; }
        public string OutputFolder { get; set; }
        public string ReportPath { get; set; }
        public string NavigateKey { get; set; }
        public string NavigateLabel { get; set; }
        public bool NeedsConfirmation { get; set; }
        public AiConfirmationSpec Confirmation { get; set; }
        public string TargetTaskId { get; set; }
        public ToolPrefillPayload PrefillPayload { get; set; }
        public List<string> MissingFields { get; set; }

        public AiToolResult()
        {
            Message = "";
            Data = new Dictionary<string, object>();
            PreviewPaths = new List<string>();
            OutputFolder = "";
            ReportPath = "";
            NavigateKey = "";
            NavigateLabel = "";
            NeedsConfirmation = false;
            TargetTaskId = "";
            MissingFields = new List<string>();
        }

        public static AiToolResult Ok(string message)
        {
            return Ok(message, null);
        }

        public static AiToolResult Ok(string message, Dictionary<string, object> data)
        {
            AiToolResult res = new AiToolResult();
            res.Success = true;
            res.Message = message ?? "";
            if (data != null)
                res.Data = data;
            return res;
        }

        public static AiToolResult Fail(string message)
        {
            AiToolResult res = new AiToolResult();
            res.Success = false;
            res.Message = message ?? "";
            return res;
        }

        public static AiToolResult Confirm(AiConfirmationSpec confirmation, string message)
        {
            AiToolResult res = new AiToolResult();
            res.Success = true;
            res.NeedsConfirmation = true;
            res.Confirmation = confirmation;
            res.Message = message ?? (confirmation != null ? confirmation.Summary : "");
            return res;
        }

        public static AiToolResult Prefill(ToolPrefillPayload payload, string message)
        {
            AiToolResult res = new AiToolResult();
            res.Success = true;
            res.PrefillPayload = payload;
            res.NavigateKey = payload != null ? (payload.PluginKey ?? "") : "";
            res.Message = message ?? "";
            if (payload != null && payload.MissingFields != null)
                res.MissingFields = new List<string>(payload.MissingFields);
            return res;
        }
    }

    public interface IAiTool
    {
        string Name { get; }
        string Description { get; }
        string ParametersJsonSchema { get; }
        AiToolSafety Safety { get; }
        string PluginKey { get; }
        AiConfirmationSpec BuildConfirmation(Dictionary<string, object> args);
        AiToolResult Execute(Dictionary<string, object> args, Action<string> progress, CancellationToken ct);
    }

    public interface IToolPlugin
    {
        PluginDescriptor Descriptor { get; }
        void Initialize(IPluginHost host);
        FrameworkElement CreateView();
        bool IsBusy { get; }
        string StatusBadgeText { get; }
        bool CanAcceptFiles(string[] paths);
        void AcceptFiles(string[] paths);
        IEnumerable<IAiTool> GetAiTools();
        void StopCurrentWork();
    }

    public interface IToolPluginV2 : IToolPlugin
    {
        IToolTaskSession CreateTaskSession(ToolTaskContext context);
        FrameworkElement CreateTaskView(ToolTaskContext context);
        IList<PluginSettingSchema> GetSettingSchemas();
        Dictionary<string, object> GetFactoryDefaults();
        SettingsValidationResult ValidateDefaults(Dictionary<string, object> candidate);
        IList<PluginHelpTopicRegistration> GetHelpTopics();
    }

    public abstract class ToolPluginBase : IToolPluginV2
    {
        protected IPluginHost Host { get; private set; }
        protected IPluginHostV2 HostV2 { get { return Host as IPluginHostV2; } }

        public abstract PluginDescriptor Descriptor { get; }

        public virtual void Initialize(IPluginHost host)
        {
            Host = host;
        }

        public abstract IToolTaskSession CreateTaskSession(ToolTaskContext context);

        public virtual FrameworkElement CreateTaskView(ToolTaskContext context)
        {
            IToolTaskSession session = CreateTaskSession(context);
            return session != null ? session.View : null;
        }

        public virtual FrameworkElement CreateView()
        {
            SettingsStore settings = Host != null ? (Host.GetSettings() as SettingsStore) : null;
            string key = Descriptor != null ? Descriptor.Key : "tool";
            Dictionary<string, object> defaults = settings != null
                ? settings.GetPluginDefaults(key)
                : GetFactoryDefaults();
            string outRoot = Host != null ? Host.OutputRoot : "";
            ToolTaskContext ctx = new ToolTaskContext(key, Host, settings, outRoot, defaults, null);
            return CreateTaskView(ctx);
        }

        public virtual bool IsBusy
        {
            get
            {
                if (HostV2 != null && HostV2.PluginManager != null && Descriptor != null)
                {
                    IList<IToolTaskSession> list = HostV2.PluginManager.GetSessionsByPlugin(Descriptor.Key);
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i].IsBusy)
                            return true;
                    }
                }
                return false;
            }
        }

        public virtual string StatusBadgeText
        {
            get { return IsBusy ? "运行中" : ""; }
        }

        public virtual bool CanAcceptFiles(string[] paths)
        {
            return false;
        }

        public virtual void AcceptFiles(string[] paths)
        {
            if (HostV2 != null && Descriptor != null)
            {
                IToolTaskSession session = HostV2.OpenOrFocusTool(Descriptor.Key);
                if (session != null && session.CanAcceptFiles(paths))
                    session.AcceptFiles(paths);
            }
        }

        public virtual IEnumerable<IAiTool> GetAiTools()
        {
            return new IAiTool[0];
        }

        public virtual void StopCurrentWork()
        {
            if (HostV2 != null && HostV2.PluginManager != null && Descriptor != null)
            {
                IList<IToolTaskSession> list = HostV2.PluginManager.GetSessionsByPlugin(Descriptor.Key);
                for (int i = 0; i < list.Count; i++)
                {
                    try { list[i].CancelWork(); }
                    catch { }
                }
            }
        }

        public virtual IList<PluginSettingSchema> GetSettingSchemas()
        {
            return new List<PluginSettingSchema>();
        }

        public virtual Dictionary<string, object> GetFactoryDefaults()
        {
            Dictionary<string, object> result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            IList<PluginSettingSchema> schemas = GetSettingSchemas();
            if (schemas != null)
            {
                for (int i = 0; i < schemas.Count; i++)
                {
                    PluginSettingSchema s = schemas[i];
                    if (s != null && !string.IsNullOrWhiteSpace(s.Key))
                        result[s.Key] = OutputPathGuard.CloneValue(s.DefaultValue);
                }
            }
            return result;
        }

        public virtual SettingsValidationResult ValidateDefaults(Dictionary<string, object> candidate)
        {
            return SettingsStore.ValidateAgainstSchemas(GetSettingSchemas(), candidate);
        }

        public virtual IList<PluginHelpTopicRegistration> GetHelpTopics()
        {
            return new List<PluginHelpTopicRegistration>();
        }
    }

    public sealed class PluginLoadReport
    {
        public string Source { get; set; }
        public string PluginName { get; set; }
        public string Key { get; set; }
        public bool IsExternal { get; set; }
        public bool Loaded { get; set; }
        public string Error { get; set; }
        public string Warning { get; set; }

        public PluginLoadReport()
        {
            Source = "";
            PluginName = "";
            Key = "";
            IsExternal = false;
            Loaded = false;
            Error = "";
            Warning = "";
        }
    }
}
