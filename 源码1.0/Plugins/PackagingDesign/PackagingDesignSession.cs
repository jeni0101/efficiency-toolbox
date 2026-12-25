using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    /// <summary>
    /// 单个「包装设计」任务标签的完全隔离会话实例。
    /// 所有刀线快照、包装文案、认证图标选择、排版/风格灵感、参考图、生成历史、画布缩放与取消令牌均严格按实例隔离，零静态可变状态。
    /// </summary>
    public sealed class PackagingDesignSession : ToolTaskSessionBase
    {
        private readonly PackagingDesignPlugin _plugin;
        private readonly List<ReferenceImageItem> _referenceImages = new List<ReferenceImageItem>();
        private readonly List<PackagingDesignResult> _gallery = new List<PackagingDesignResult>();

        private PackagingDesignView _view;
        private DielineDesignSnapshot _dieline;
        private PackagingBrief _brief;
        private PackagingApiConfigStore _apiConfig;
        private SettingsStore _subscribedSettings;

        private PackagingGenerationMode _viewMode = PackagingGenerationMode.FlatDielineArtwork;
        private bool _showDielineOverlay = true;
        private string _activeRightTab = "content"; // content | refs | generate
        private bool _isRightPanelOpen = true;
        private bool _isDirty;

        private FlatArtworkRenderResult _latestFlatRender;
        private bool _flatRenderMatchesCurrentConfig;
        private byte[] _activeAiFlatBytes;
        private PackagingDesignResult _selectedResult;
        private double _zoom = 1.0;
        private Vector _pan = new Vector(0, 0);

        private CancellationTokenSource _activeCts;
        private bool _isGenerating;
        private bool _isInquiringBrief;
        private bool _isRetouchingProduct;
        private bool _isOptimizingCurves;
        private string _busyMessage = "";
        private PackagingPipelineStage _pipelineStage = PackagingPipelineStage.NotStarted;
        private bool _preferRetouchedProductForGeneration = true;

        public event Action SessionUpdated;

        public List<KeyValuePair<string, string>> BriefInquiryHistory { get; private set; }
        public DesignClarificationResult LastAiInquiryResult { get; private set; }
        public bool IsInquiringBrief { get { return _isInquiringBrief; } }
        public PackagingPipelineStage PipelineStage { get { return _pipelineStage; } }
        public bool IsRetouchingProduct { get { return _isRetouchingProduct; } }
        public bool IsOptimizingCurves { get { return _isOptimizingCurves; } }
        public string LastPipelineError { get; private set; }
        public RetouchedProductAsset LatestRetouchedProduct { get; private set; }
        public GeneratedFlatBitmapAsset LatestFlatBitmap { get; private set; }
        public BitmapLayoutOptimizationPlan LastBitmapOptimization { get; private set; }
        public string LastCurvedSvgPath { get; private set; }

        public bool PreferRetouchedProductForGeneration
        {
            get { return _preferRetouchedProductForGeneration; }
            set
            {
                if (_preferRetouchedProductForGeneration != value)
                {
                    _preferRetouchedProductForGeneration = value;
                    RaiseSessionUpdated();
                }
            }
        }

        public bool HasRetouchedProduct
        {
            get
            {
                if (LatestRetouchedProduct == null)
                    return false;
                if (LatestRetouchedProduct.ImageBytes != null && LatestRetouchedProduct.ImageBytes.Length > 0)
                    return true;
                return !string.IsNullOrWhiteSpace(LatestRetouchedProduct.RetouchedFilePath)
                    && File.Exists(LatestRetouchedProduct.RetouchedFilePath);
            }
        }

        public bool HasGeneratedFlatBitmap
        {
            get
            {
                if (LatestFlatBitmap == null)
                    return false;
                if (LatestFlatBitmap.ImageBytes != null && LatestFlatBitmap.ImageBytes.Length > 0)
                    return true;
                return !string.IsNullOrWhiteSpace(LatestFlatBitmap.BitmapFilePath)
                    && File.Exists(LatestFlatBitmap.BitmapFilePath);
            }
        }

        public bool HasCurvedSvgOutput
        {
            get
            {
                if (_latestFlatRender != null && !string.IsNullOrWhiteSpace(_latestFlatRender.CurvedSvgContent))
                    return true;
                return !string.IsNullOrWhiteSpace(LastCurvedSvgPath) && File.Exists(LastCurvedSvgPath);
            }
        }

        public int LastOutlinedCurveCount
        {
            get
            {
                if (_latestFlatRender != null && _latestFlatRender.OutlinedCurvePathCount > 0)
                    return _latestFlatRender.OutlinedCurvePathCount;
                return LastBitmapOptimization != null ? LastBitmapOptimization.OutlinedCurvePathCount : 0;
            }
        }

        public int LastVectorizedMotifCount
        {
            get
            {
                if (_latestFlatRender != null && _latestFlatRender.VectorizedMotifPathCount > 0)
                    return _latestFlatRender.VectorizedMotifPathCount;
                return LastBitmapOptimization != null ? LastBitmapOptimization.VectorizedMotifPathCount : 0;
            }
        }

        public string PipelineStageLabel
        {
            get
            {
                switch (_pipelineStage)
                {
                    case PackagingPipelineStage.AnalyzingBrief: return "需求待确认";
                    case PackagingPipelineStage.RetouchingProduct: return "精修产品图";
                    case PackagingPipelineStage.GeneratingFlatBitmap: return "生成平面位图";
                    case PackagingPipelineStage.OptimizingAndOutlining: return "排版并转曲";
                    case PackagingPipelineStage.Completed: return "已完成转曲";
                    default: return "待分析";
                }
            }
        }

        public PackagingDesignSession(ToolTaskContext context, PackagingDesignPlugin plugin)
            : base(
                context,
                !string.IsNullOrWhiteSpace(context != null ? context.Title : null)
                    ? context.Title
                    : (context != null ? context.MakeTabTitle("包装设计") : "包装设计"),
                PackagingDesignPlugin.HelpTopicOverviewId)
        {
            _plugin = plugin;
            BriefInquiryHistory = new List<KeyValuePair<string, string>>();

            if (string.IsNullOrWhiteSpace(OutputRoot))
            {
                OutputRoot = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "提效工具箱输出");
            }

            string defaultCategory = context != null ? context.GetDefaultString("defaultCategory", "earbuds") : "earbuds";
            _brief = PackagingBrief.CreateDefaultForCategory(defaultCategory);
            _brief.Mode = PackagingGenerationMode.FlatDielineArtwork;
            ApplyDefaultsInternal(context != null ? context.DefaultsSnapshot : null);
            _showDielineOverlay = _brief.ShowDielineOverlayInFlat;

            SettingsStore hostSettings = Settings;
            _apiConfig = hostSettings != null
                ? PackagingApiConfigStore.FromHostSettings(hostSettings)
                : PackagingApiConfigStore.Load();

            if (hostSettings != null)
            {
                _subscribedSettings = hostSettings;
                _subscribedSettings.Changed += OnHostSettingsChanged;
            }

            // Silently sync currently active dieline if one is already open in the workspace
            TrySyncActiveDieline(true, true);

            if (context != null && context.InitialPrefill != null)
                ApplyPrefill(context.InitialPrefill);

            UpdateSubtitleAndStatus();
        }

        public PackagingDesignPlugin Plugin { get { return _plugin; } }
        public IPluginHost Host { get { return Context.Host; } }
        public IPluginHostV2 HostV2 { get { return Context.HostV2; } }
        public SettingsStore Settings
        {
            get
            {
                if (Context.Settings != null)
                    return Context.Settings;
                return Context.Host != null ? (Context.Host.GetSettings() as SettingsStore) : null;
            }
        }

        public DielineDesignSnapshot Dieline { get { return _dieline; } }
        public bool HasDieline { get { return _dieline != null && _dieline.HasDieline; } }
        public PackagingBrief Brief { get { return _brief; } }
        public PackagingApiConfigStore ApiConfig
        {
            get
            {
                if (_apiConfig == null)
                {
                    SettingsStore st = Settings;
                    _apiConfig = st != null ? PackagingApiConfigStore.FromHostSettings(st) : PackagingApiConfigStore.Load();
                }
                return _apiConfig;
            }
        }

        public IList<ReferenceImageItem> ReferenceImages { get { return _referenceImages; } }
        public IList<PackagingDesignResult> Gallery { get { return _gallery; } }
        public PackagingDesignResult SelectedResult { get { return _selectedResult; } }
        public FlatArtworkRenderResult LatestFlatRender { get { return _latestFlatRender; } }
        public bool HasFreshFlatRender { get { return _latestFlatRender != null && _flatRenderMatchesCurrentConfig; } }

        public PackagingGenerationMode ViewMode
        {
            get { return _viewMode; }
            set
            {
                if (_viewMode != value)
                {
                    _viewMode = value;
                    RaiseSessionUpdated();
                }
            }
        }

        public bool ShowDielineOverlay
        {
            get { return _showDielineOverlay; }
            set
            {
                if (_showDielineOverlay != value)
                {
                    _showDielineOverlay = value;
                    if (_brief != null)
                        _brief.ShowDielineOverlayInFlat = value;
                    RefreshFlatOverlayIfNeeded();
                    RaiseSessionUpdated();
                }
            }
        }

        public string ActiveRightTab
        {
            get { return string.IsNullOrEmpty(_activeRightTab) ? "content" : _activeRightTab; }
            set
            {
                string next = string.IsNullOrWhiteSpace(value) ? "content" : value.Trim().ToLowerInvariant();
                if (next != "content" && next != "refs" && next != "generate")
                    next = "generate";
                if (!string.Equals(_activeRightTab, next, StringComparison.Ordinal))
                {
                    _activeRightTab = next;
                    RaiseSessionUpdated();
                }
            }
        }

        public bool IsRightPanelOpen
        {
            get { return _isRightPanelOpen; }
            set { _isRightPanelOpen = value; }
        }

        public bool IsDirty
        {
            get { return _isDirty; }
            set { _isDirty = value; }
        }

        public double Zoom
        {
            get { return _zoom; }
            set { _zoom = Math.Max(0.25, Math.Min(5.0, value)); }
        }

        public Vector Pan
        {
            get { return _pan; }
            set { _pan = value; }
        }

        public override bool IsBusy
        {
            get { return _isGenerating || _isRetouchingProduct || _isOptimizingCurves || base.IsBusy; }
        }

        public string BusyMessage
        {
            get { return _busyMessage ?? ""; }
        }

        public override FrameworkElement View
        {
            get { return EnsureView(); }
        }

        internal PackagingDesignView EnsureView()
        {
            if (_view == null)
                _view = new PackagingDesignView(this);
            return _view;
        }

        public IDielineDesignBridge ResolveDielineBridge()
        {
            IDielineDesignBridge direct = Context.Host as IDielineDesignBridge;
            if (direct != null)
                return direct;
            if (Context.HostV2 != null && Context.HostV2.PluginManager != null)
            {
                IToolPlugin dielinePlugin = Context.HostV2.PluginManager.Get("dieline");
                IDielineDesignBridge viaPlugin = dielinePlugin as IDielineDesignBridge;
                if (viaPlugin != null)
                    return viaPlugin;
            }
            return null;
        }

        public IAiActivityHost ResolveAiActivityHost()
        {
            return Context != null ? (Context.Host as IAiActivityHost) : null;
        }

        public int GetSubBoxCount()
        {
            if (_dieline == null || !_dieline.HasDieline || _dieline.PanelZones == null)
                return 0;
            int count = 0;
            for (int i = 0; i < _dieline.PanelZones.Count; i++)
            {
                DielinePanelZone z = _dieline.PanelZones[i];
                if (z != null && string.Equals((z.Role ?? "").Trim(), "sub_box", StringComparison.OrdinalIgnoreCase))
                    count++;
            }
            return count;
        }

        public bool HasReferenceRole(ReferenceImageRole role)
        {
            for (int i = 0; i < _referenceImages.Count; i++)
            {
                if (_referenceImages[i] != null && _referenceImages[i].Role == role)
                    return true;
            }
            return false;
        }

        public List<DistilledSampleBenchmark> GetMatchedBenchmarks(int maxCount = 2)
        {
            return PackagingDesignSystems.MatchBenchmarks(_brief, _dieline, HasReferenceRole(ReferenceImageRole.ProductPhoto), maxCount);
        }

        /// <summary>最新一次审美审查报告缓存（初始为 null，RenderOfflineFlatPreview 后自动更新，优先为像素实审报告）。</summary>
        public AestheticAuditReport LastAestheticAudit { get; private set; }

        /// <summary>最新一次 2D 平面渲染的 V3 7 步设计逻辑链蓝图缓存（初始为 null，RenderOfflineFlatPreview 后自动更新）。</summary>
        public DesignLogicPlan LastDesignLogicPlan { get; private set; }

        /// <summary>获取当前简报与刀线匹配到的 100 行业 DNA 诊断结果（供 UI 与 Prompt 共享）。</summary>
        public IndustryMatchResult GetMatchedIndustry()
        {
            try
            {
                IndustryMatchResult matched = PackagingIndustryCatalog.MatchIndustry(_brief, _dieline);
                if (matched != null)
                    return matched;
            }
            catch
            {
            }
            return new IndustryMatchResult();
        }

        /// <summary>对当前设计系统与刀线执行零依赖量化审美审查，并缓存最新报告供视图徽章绑定。</summary>
        public AestheticAuditReport EvaluateCurrentAestheticAudit()
        {
            try
            {
                ResolvedDesignSystem sys = null;
                try
                {
                    sys = PackagingDesignSystems.Resolve(_brief, _dieline);
                }
                catch
                {
                    sys = null;
                }
                IndustryMatchResult industry = GetMatchedIndustry();
                AestheticAuditReport report = PackagingAestheticEngine.Evaluate(_brief, sys, _dieline, industry);
                if (report != null)
                {
                    LastAestheticAudit = report;
                    return report;
                }
            }
            catch
            {
            }
            return new AestheticAuditReport();
        }

        public void ReloadApiConfigFromDisk()
        {
            SettingsStore st = Settings;
            if (st != null)
            {
                if (_apiConfig == null)
                    _apiConfig = PackagingApiConfigStore.FromHostSettings(st);
                else
                    _apiConfig.SyncFromHostSettings(st);
            }
            else
            {
                _apiConfig = PackagingApiConfigStore.Load();
            }
            RaiseSessionUpdated();
        }

        public void OpenUnifiedImageApiSettings()
        {
            if (HostV2 != null)
            {
                HostV2.OpenSettings(SettingsWindow.SectionAiImage);
                return;
            }
            NotifyToast("请在主程序「设置 → AI → 图像引擎」中配置图像引擎密钥与模型。", ToastLevel.Info);
        }

        private void OnHostSettingsChanged(SettingsStore store, string category)
        {
            if (IsDisposed)
                return;
            if (string.IsNullOrWhiteSpace(category)
                || string.Equals(category, "ai-image", StringComparison.OrdinalIgnoreCase)
                || string.Equals(category, "important", StringComparison.OrdinalIgnoreCase)
                || string.Equals(category, "reset", StringComparison.OrdinalIgnoreCase)
                || string.Equals(category, "all", StringComparison.OrdinalIgnoreCase))
            {
                if (_apiConfig == null)
                    _apiConfig = PackagingApiConfigStore.FromHostSettings(store);
                else
                    _apiConfig.SyncFromHostSettings(store);
                RaiseSessionUpdated();
            }
        }

        public bool HasEffectiveApiKey()
        {
            return ApiConfig.HasEffectiveApiKey(Settings);
        }

        public string ResolveEffectiveApiKeySource()
        {
            string source;
            ApiConfig.ResolveEffectiveApiKey(Settings, out source);
            return source ?? "未配置";
        }

        public string FormatDielineBadgeText()
        {
            if (!HasDieline)
                return "未同步刀线";

            string code = string.IsNullOrWhiteSpace(_dieline.BoxCode) ? "刀线" : _dieline.BoxCode.Trim();
            string name = string.IsNullOrWhiteSpace(_dieline.BoxName) ? "" : _dieline.BoxName.Trim();
            string dim = FormatDimensions(_dieline);
            string head = string.IsNullOrEmpty(name) ? code : (code + " " + name);
            return string.IsNullOrEmpty(dim) ? head : (head + " · " + dim);
        }

        public static string FormatDimensions(DielineDesignSnapshot snap)
        {
            if (snap == null || !snap.HasDieline)
                return "";
            string l = FormatMm(snap.LengthMm);
            string w = FormatMm(snap.WidthMm);
            if (snap.HeightMm > 0.01)
                return l + "×" + w + "×" + FormatMm(snap.HeightMm) + " mm";
            return l + "×" + w + " mm";
        }

        public static string FormatMm(double value)
        {
            if (Math.Abs(value - Math.Round(value)) < 0.05)
                return ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture);
            return value.ToString("0.#", CultureInfo.InvariantCulture);
        }

        public bool TrySyncActiveDieline(bool autoRenderFlat, bool silent)
        {
            IDielineDesignBridge bridge = ResolveDielineBridge();
            if (bridge == null)
            {
                if (!silent)
                    NotifyToast("未检测到包装刀线桥接接口，请确认主程序已升级至最新版本。", ToastLevel.Warning);
                return false;
            }

            DielineDesignSnapshot snap;
            try
            {
                snap = bridge.CaptureActiveDielineSnapshot(1280);
            }
            catch (Exception ex)
            {
                if (!silent)
                    NotifyToast("同步当前刀线失败：" + ex.Message, ToastLevel.Error);
                return false;
            }

            if (snap == null || !snap.HasDieline)
            {
                if (!silent)
                {
                    string msg = (snap != null && !string.IsNullOrWhiteSpace(snap.Error))
                        ? snap.Error
                        : "当前尚未打开包装刀线，请先在「包装刀线」中生成盒型，或导入 .json 刀线文件。";
                    NotifyToast(msg, ToastLevel.Warning);
                }
                return false;
            }

            _dieline = snap;
            _activeAiFlatBytes = null;
            _flatRenderMatchesCurrentConfig = false;
            _isDirty = true;

            if (autoRenderFlat)
            {
                RenderOfflineFlatPreview(true, silent);
            }

            UpdateSubtitleAndStatus();
            RaiseSessionUpdated();

            if (!silent)
                NotifyToast("已同步刀线：" + FormatDielineBadgeText(), ToastLevel.Success);
            return true;
        }

        public bool LoadDielineFromJsonFile(string filePath, bool autoRenderFlat, bool silent)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                if (!silent)
                    NotifyToast("找不到指定的刀线 .json 文件。", ToastLevel.Error);
                return false;
            }

            FileInfo fi = new FileInfo(filePath);
            if (fi.Length > 512 * 1024)
            {
                if (!silent)
                    NotifyToast("刀线 .json 文件过大（超过 512 KB）。", ToastLevel.Error);
                return false;
            }

            string json = File.ReadAllText(filePath, Encoding.UTF8);
            return LoadDielineFromJsonString(json, Path.GetFileName(filePath), autoRenderFlat, silent);
        }

        public bool LoadDielineFromJsonString(string json, string sourceLabel, bool autoRenderFlat, bool silent)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                if (!silent)
                    NotifyToast("刀线 JSON 内容为空。", ToastLevel.Warning);
                return false;
            }

            IDielineDesignBridge bridge = ResolveDielineBridge();
            if (bridge == null)
            {
                if (!silent)
                    NotifyToast("未检测到包装刀线解析引擎，无法加载 .json。", ToastLevel.Error);
                return false;
            }

            DielineDesignSnapshot snap;
            try
            {
                snap = bridge.LoadDielineFromJson(json, 1280);
            }
            catch (Exception ex)
            {
                if (!silent)
                    NotifyToast("解析刀线 JSON 失败：" + ex.Message, ToastLevel.Error);
                return false;
            }

            if (snap == null || !snap.HasDieline)
            {
                if (!silent)
                {
                    string msg = (snap != null && !string.IsNullOrWhiteSpace(snap.Error))
                        ? snap.Error
                        : "无法识别该 .json 刀线文件格式。";
                    NotifyToast(msg, ToastLevel.Error);
                }
                return false;
            }

            if (string.IsNullOrWhiteSpace(snap.SourceTabTitle) && !string.IsNullOrWhiteSpace(sourceLabel))
                snap.SourceTabTitle = sourceLabel;

            _dieline = snap;
            _activeAiFlatBytes = null;
            _flatRenderMatchesCurrentConfig = false;
            _isDirty = true;

            if (autoRenderFlat)
            {
                RenderOfflineFlatPreview(true, silent);
            }

            UpdateSubtitleAndStatus();
            RaiseSessionUpdated();

            if (!silent)
                NotifyToast("已载入刀线：" + FormatDielineBadgeText(), ToastLevel.Success);
            return true;
        }

        public void ApplyCategoryPreset(string categoryKey, bool overwriteNonEmpty)
        {
            ProductCategoryPreset preset = PackagingPresets.GetCategory(categoryKey);
            if (_brief == null)
                _brief = new PackagingBrief();
            _brief.ApplyCategoryPreset(preset, overwriteNonEmpty);
            if (overwriteNonEmpty)
                LastAiInquiryResult = null;
            _isDirty = true;
            UpdateSubtitleAndStatus();
            RaiseSessionUpdated();
        }

        public void ApplyLayoutTemplate(string layoutKey, bool applyRecommendedStyle)
        {
            LayoutTemplatePreset tpl = PackagingPresets.GetLayoutTemplate(layoutKey);
            if (_brief == null)
                _brief = new PackagingBrief();
            _brief.ApplyLayoutTemplatePreset(tpl, applyRecommendedStyle);
            _isDirty = true;
            UpdateSubtitleAndStatus();
            RaiseSessionUpdated();
        }

        public void ApplyVisualStyle(string styleKey, bool syncColors)
        {
            VisualStylePreset style = PackagingPresets.GetVisualStyle(styleKey);
            if (_brief == null)
                _brief = new PackagingBrief();

            if (PackagingPresets.IsPromptDriven(style.Key))
            {
                _brief.StyleKey = PackagingPresets.PromptDrivenKey;
                if (syncColors)
                {
                    _brief.PrimaryColorHex = "";
                    _brief.AccentColorHex = "";
                }
            }
            else if (syncColors)
            {
                _brief.ApplyVisualStylePreset(style);
            }
            else
            {
                _brief.StyleKey = style.Key;
            }

            _isDirty = true;
            RaiseSessionUpdated();
        }

        public void SetDesignAgentEnabled(string agentKey, bool enabled)
        {
            if (_brief == null || string.IsNullOrWhiteSpace(agentKey))
                return;
            _brief.SetAgentEnabled(agentKey, enabled);
            _flatRenderMatchesCurrentConfig = false;
            _isDirty = true;
            RaiseSessionUpdated();
        }

        public void EnableAllDesignAgents()
        {
            if (_brief == null)
                return;
            _brief.EnableAllAgents();
            _flatRenderMatchesCurrentConfig = false;
            _isDirty = true;
            RaiseSessionUpdated();
        }

        public void ToggleCertificationIcon(string iconId)
        {
            if (_brief == null || string.IsNullOrWhiteSpace(iconId))
                return;
            _brief.ToggleCertification(iconId);
            _isDirty = true;
            RaiseSessionUpdated();
        }

        public void ApplyCertificationPreset(string presetKey)
        {
            if (_brief == null)
                return;
            CertificationPreset preset = PackagingCertIcons.FindPreset(presetKey);
            if (preset == null)
                return;
            _brief.SetSelectedCertifications(preset.IconIds);
            _isDirty = true;
            RaiseSessionUpdated();
        }

        public void ClearCertifications()
        {
            if (_brief == null)
                return;
            _brief.SetSelectedCertifications(new string[0]);
            _isDirty = true;
            RaiseSessionUpdated();
        }

        public List<string> GetActiveCertificationCodes()
        {
            List<string> codes = new List<string>();
            if (_brief == null)
                return codes;
            List<string> ids = _brief.GetEffectiveCertificationIds();
            for (int i = 0; i < ids.Count; i++)
            {
                CertificationIconInfo info = PackagingCertIcons.FindById(ids[i]);
                if (info != null && !string.IsNullOrWhiteSpace(info.Code))
                    codes.Add(info.Code);
                else if (!string.IsNullOrWhiteSpace(ids[i]))
                    codes.Add(ids[i].ToUpperInvariant());
            }
            return codes;
        }

        public string GetActiveDesignTitleForCollab()
        {
            if (_brief == null)
                return "包装平面排版";
            if (!PackagingPresets.IsPromptDriven(_brief.LayoutTemplateKey))
            {
                LayoutTemplatePreset tpl = PackagingPresets.GetLayoutTemplate(_brief.LayoutTemplateKey);
                if (tpl != null && !string.IsNullOrWhiteSpace(tpl.DisplayName))
                    return tpl.DisplayName;
            }
            if (!PackagingPresets.IsPromptDriven(_brief.StyleKey))
            {
                VisualStylePreset st = PackagingPresets.GetVisualStyle(_brief.StyleKey);
                if (st != null && !string.IsNullOrWhiteSpace(st.DisplayName))
                    return st.DisplayName;
            }
            if (!string.IsNullOrWhiteSpace(_brief.CustomPrompt))
            {
                string trimmed = _brief.CustomPrompt.Trim();
                return trimmed.Length > 18 ? (trimmed.Substring(0, 18) + "…") : trimmed;
            }
            ProductCategoryPreset cat = PackagingPresets.GetCategory(_brief.CategoryKey);
            return (cat != null ? cat.ShortChipLabel : "包装") + " · 刀线平面设计";
        }

        public DesignClarificationResult EvaluateClarifications()
        {
            return PackagingImageClient.EvaluateDesignClarifications(
                _brief, _dieline, _referenceImages, HasRetouchedProduct, HasGeneratedFlatBitmap);
        }

        public DesignClarificationResult AnalyzeBriefNow()
        {
            DesignClarificationResult result = EvaluateClarifications();
            LastAiInquiryResult = result;
            if (result != null && result.NeedsClarification)
                _pipelineStage = PackagingPipelineStage.AnalyzingBrief;
            else if (HasReferenceRole(ReferenceImageRole.ProductPhoto) && !HasRetouchedProduct)
                _pipelineStage = PackagingPipelineStage.RetouchingProduct;
            else if (!HasGeneratedFlatBitmap)
                _pipelineStage = PackagingPipelineStage.GeneratingFlatBitmap;
            else if (!HasCurvedSvgOutput)
                _pipelineStage = PackagingPipelineStage.OptimizingAndOutlining;
            else
                _pipelineStage = PackagingPipelineStage.Completed;
            RaiseSessionUpdated();
            return result;
        }

        public ReferenceImageItem GetEffectiveProductPhotoReference()
        {
            if (HasRetouchedProduct && _preferRetouchedProductForGeneration)
            {
                byte[] bytes = LoadRetouchedProductBytes();
                if (bytes != null && bytes.Length > 0)
                {
                    ReferenceImageItem retouchedRef = ReferenceImageItem.FromBytes(
                        bytes,
                        "image/png",
                        ReferenceImageRole.ProductPhoto,
                        "精修产品图.png");
                    if (!string.IsNullOrWhiteSpace(LatestRetouchedProduct.RetouchedFilePath))
                        retouchedRef.FilePath = LatestRetouchedProduct.RetouchedFilePath;
                    return retouchedRef;
                }
            }

            for (int i = 0; i < _referenceImages.Count; i++)
            {
                if (_referenceImages[i] != null && _referenceImages[i].Role == ReferenceImageRole.ProductPhoto)
                    return _referenceImages[i].Clone();
            }
            return null;
        }

        public void ClearRetouchedProduct()
        {
            LatestRetouchedProduct = null;
            _flatRenderMatchesCurrentConfig = false;
            RaiseSessionUpdated();
        }

        public void ClearGeneratedFlatBitmap()
        {
            LatestFlatBitmap = null;
            _activeAiFlatBytes = null;
            _flatRenderMatchesCurrentConfig = false;
            RaiseSessionUpdated();
        }

        private byte[] LoadRetouchedProductBytes()
        {
            if (LatestRetouchedProduct == null)
                return null;
            if (LatestRetouchedProduct.ImageBytes != null && LatestRetouchedProduct.ImageBytes.Length > 0)
                return LatestRetouchedProduct.ImageBytes;
            if (!string.IsNullOrWhiteSpace(LatestRetouchedProduct.RetouchedFilePath) && File.Exists(LatestRetouchedProduct.RetouchedFilePath))
            {
                try { return File.ReadAllBytes(LatestRetouchedProduct.RetouchedFilePath); }
                catch { }
            }
            return null;
        }

        private byte[] LoadGeneratedFlatBitmapBytes()
        {
            if (LatestFlatBitmap != null)
            {
                if (LatestFlatBitmap.ImageBytes != null && LatestFlatBitmap.ImageBytes.Length > 0)
                    return LatestFlatBitmap.ImageBytes;
                if (!string.IsNullOrWhiteSpace(LatestFlatBitmap.BitmapFilePath) && File.Exists(LatestFlatBitmap.BitmapFilePath))
                {
                    try { return File.ReadAllBytes(LatestFlatBitmap.BitmapFilePath); }
                    catch { }
                }
            }
            if (_activeAiFlatBytes != null && _activeAiFlatBytes.Length > 0)
                return _activeAiFlatBytes;
            return null;
        }

        /// <summary>
        /// Stage 2: Uses the configured relay image model to commercially studio-retouch an uploaded product photo.
        /// Saves the high-res PNG asset, updates LatestRetouchedProduct, and fires SessionUpdated.
        /// Returns null and sets LastPipelineError on failure.
        /// </summary>
        public async Task<RetouchedProductAsset> RetouchProductPhotoAsync(
            string sourceRefIdOrPath,
            string retouchStyle,
            Action<string> progress,
            CancellationToken externalCt)
        {
            LastPipelineError = "";
            if (IsBusy)
            {
                LastPipelineError = "当前任务正在执行中，请稍候或先停止当前任务。";
                return null;
            }

            ReferenceImageItem sourceRef = ResolveSourceProductPhotoForRetouch(sourceRefIdOrPath);
            if (sourceRef == null)
            {
                LastPipelineError = "请先上传一张客户产品实拍图后再执行 AI 产品精修。";
                return null;
            }

            ReloadApiConfigFromDisk();
            SettingsValidationResult val = ApiConfig.Validate(Settings, true);
            if (!val.IsValid)
            {
                LastPipelineError = val.FirstError;
                return null;
            }

            CancellationTokenSource ownCts = new CancellationTokenSource();
            CancellationTokenSource linkedCts = externalCt.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(ownCts.Token, externalCt)
                : null;
            CancellationToken effectiveCt = linkedCts != null ? linkedCts.Token : ownCts.Token;

            _activeCts = ownCts;
            _isRetouchingProduct = true;
            _pipelineStage = PackagingPipelineStage.RetouchingProduct;
            _busyMessage = "AI 正在商业棚拍精修产品图…";
            RunState = TaskRunState.Running;
            StatusText = _busyMessage;
            RaiseSessionUpdated();

            try
            {
                PackagingBrief briefSnap = _brief != null ? _brief.Clone() : new PackagingBrief();
                string effStyle = !string.IsNullOrWhiteSpace(retouchStyle)
                    ? retouchStyle.Trim()
                    : (briefSnap.ProductRetouchStyle ?? "studio_clean");
                if (_brief != null)
                    _brief.ProductRetouchStyle = effStyle;

                PackagingApiConfigStore cfgSnap = ApiConfig.Clone();
                SettingsStore hostSettings = Settings;
                ProductRetouchRequest req = new ProductRetouchRequest();
                req.Brief = briefSnap;
                req.SourcePhoto = sourceRef.Clone();
                req.RetouchStyle = effStyle;
                req.OutputSize = "1024x1024";

                Action<string> forwardProgress = delegate(string msg)
                {
                    if (!string.IsNullOrWhiteSpace(msg))
                    {
                        _busyMessage = msg;
                        StatusText = msg;
                        if (progress != null)
                        {
                            try { progress(msg); } catch { }
                        }
                        RaiseSessionUpdated();
                    }
                };

                ImageGenerationResponse resp = await Task.Run(async delegate
                {
                    PackagingImageClient client = new PackagingImageClient();
                    return await client.RetouchProductPhotoAsync(cfgSnap, hostSettings, req, forwardProgress, effectiveCt).ConfigureAwait(false);
                }, effectiveCt).ConfigureAwait(false);

                if (resp == null || !resp.Success || resp.Images == null || resp.Images.Count == 0 || resp.Images[0].Bytes == null || resp.Images[0].Bytes.Length == 0)
                {
                    LastPipelineError = (resp != null && !string.IsNullOrWhiteSpace(resp.ErrorMessage))
                        ? resp.ErrorMessage
                        : "产品图精修未能返回有效图像。";
                    RunState = TaskRunState.Error;
                    StatusText = LastPipelineError;
                    return null;
                }

                GeneratedImagePayload img = resp.Images[0];
                byte[] finalRetouchedBytes = ApplyStudioAlphaMattingSafe(img.Bytes);
                string savedPath = SavePipelineAssetPng("精修产品图", "retouched_product", finalRetouchedBytes);

                RetouchedProductAsset asset = new RetouchedProductAsset();
                asset.SourceReferenceId = sourceRef.Id ?? "";
                asset.SourceFilePath = sourceRef.FilePath ?? "";
                asset.RetouchedFilePath = savedPath;
                asset.StyleInstruction = effStyle;
                asset.ProviderName = resp.ProviderName ?? cfgSnap.ProviderPreset;
                asset.ModelName = resp.ModelName ?? cfgSnap.Model;
                asset.Width = img.Width;
                asset.Height = img.Height;
                asset.ElapsedMs = resp.ElapsedMs;
                asset.ImageBytes = finalRetouchedBytes;

                LatestRetouchedProduct = asset;
                _pipelineStage = PackagingPipelineStage.GeneratingFlatBitmap;
                _flatRenderMatchesCurrentConfig = false;
                RunState = TaskRunState.Completed;
                StatusText = "产品图精修完成（" + asset.Width + "×" + asset.Height + " px）";
                return asset;
            }
            catch (OperationCanceledException)
            {
                LastPipelineError = "已取消产品图精修任务。";
                RunState = TaskRunState.Cancelled;
                StatusText = LastPipelineError;
                return null;
            }
            catch (Exception ex)
            {
                LastPipelineError = "产品图精修失败：" + ex.Message;
                RunState = TaskRunState.Error;
                StatusText = LastPipelineError;
                return null;
            }
            finally
            {
                _isRetouchingProduct = false;
                _busyMessage = "";
                if (ReferenceEquals(_activeCts, ownCts))
                    _activeCts = null;
                if (linkedCts != null) { try { linkedCts.Dispose(); } catch { } }
                try { ownCts.Dispose(); } catch { }
                UpdateSubtitleAndStatus();
                RaiseSessionUpdated();
            }
        }

        /// <summary>
        /// Stage 4: Runs bitmap-driven layout optimization and converts ALL typography, frames, barcode,
        /// certification marks, and dielines to true vector curves (&lt;path&gt;, zero &lt;text&gt; elements).
        /// </summary>
        public async Task<FlatArtworkRenderResult> OptimizeBitmapAndOutlineCurvesAsync(
            bool exportCurvedPackage,
            Action<string> progress,
            CancellationToken externalCt)
        {
            LastPipelineError = "";
            if (IsBusy)
            {
                LastPipelineError = "当前任务正在执行中，请稍候。";
                return null;
            }

            if (!HasDieline)
                TrySyncActiveDieline(false, true);

            _isOptimizingCurves = true;
            _pipelineStage = PackagingPipelineStage.OptimizingAndOutlining;
            _busyMessage = "正在分析位图区域、优化排版并转为矢量曲线…";
            RunState = TaskRunState.Running;
            StatusText = _busyMessage;
            RaiseSessionUpdated();

            try
            {
                if (progress != null)
                {
                    try { progress(_busyMessage); } catch { }
                }

                DielineDesignSnapshot dielineSnap = _dieline;
                PackagingBrief briefSnap = _brief != null ? _brief.Clone() : new PackagingBrief();
                briefSnap.EnableVectorCurveExport = true;
                byte[] flatBytes = LoadGeneratedFlatBitmapBytes();
                byte[] retouchedBytes = LoadRetouchedProductBytes();
                List<ReferenceImageItem> refsSnap = BuildEffectiveRequestReferences(false);
                bool overlay = _showDielineOverlay;
                SettingsStore hostSettingsSnap = Settings;

                // Optional AI Vision + 2D Saliency analysis before final vector curve layout
                BitmapLayoutOptimizationPlan visionOpt = null;
                byte[] analysisBytes = (flatBytes != null && flatBytes.Length > 0) ? flatBytes : retouchedBytes;
                if (analysisBytes != null && analysisBytes.Length > 0)
                {
                    BitmapLayoutOptimizationPlan saliencyBase = null;
                    try
                    {
                        using (MemoryStream ams = new MemoryStream(analysisBytes))
                        using (System.Drawing.Image aImg = System.Drawing.Image.FromStream(ams))
                        using (System.Drawing.Bitmap aBmp = new System.Drawing.Bitmap(aImg))
                        {
                            saliencyBase = PackagingArtworkRenderer.AnalyzeBitmapForLayout(
                                aBmp, briefSnap, dielineSnap, PackagingArtworkRenderer.FindPrimaryDisplayZone(dielineSnap));
                        }
                    }
                    catch { saliencyBase = null; }

                    if (saliencyBase != null)
                    {
                        visionOpt = await PackagingImageClient.AnalyzeBitmapWithVisionAsync(
                            hostSettingsSnap, analysisBytes, briefSnap, saliencyBase, externalCt).ConfigureAwait(false);
                    }
                }

                FlatArtworkRenderResult result = await Task.Run(delegate
                {
                    externalCt.ThrowIfCancellationRequested();
                    return PackagingArtworkRenderer.CompositeAndOptimizeBitmapToCurves(
                        dielineSnap,
                        flatBytes,
                        retouchedBytes,
                        briefSnap,
                        refsSnap,
                        overlay,
                        2200,
                        visionOpt);
                }, externalCt).ConfigureAwait(false);

                if (result == null)
                {
                    LastPipelineError = "位图排版优化与转曲未产出结果。";
                    RunState = TaskRunState.Error;
                    StatusText = LastPipelineError;
                    return null;
                }

                _latestFlatRender = result;
                _flatRenderMatchesCurrentConfig = true;
                LastBitmapOptimization = result.BitmapOptimization;
                LastDesignLogicPlan = result.LogicPlan;
                _viewMode = PackagingGenerationMode.FlatDielineArtwork;

                PackagingExportResult exported = null;
                if (exportCurvedPackage)
                {
                    string conflictPolicy = Settings != null && !string.IsNullOrWhiteSpace(Settings.ConflictPolicy)
                        ? Settings.ConflictPolicy
                        : SettingsStore.ConflictAutoSuffix;
                    exported = PackagingArtworkRenderer.ExportFlatPackage(
                        GetPackagingOutputRoot(),
                        dielineSnap,
                        briefSnap,
                        result,
                        conflictPolicy);
                    if (exported != null)
                    {
                        LastOutputDir = exported.OutputDirectory ?? "";
                        LastCurvedSvgPath = !string.IsNullOrWhiteSpace(exported.CurvedSvgPath) ? exported.CurvedSvgPath : (exported.SvgPath ?? "");
                        RecordRecentExportSafe(exported);
                    }
                }

                byte[] activeBytes = SelectFlatBytes(result, _showDielineOverlay);
                if (activeBytes != null && activeBytes.Length > 0)
                {
                    PackagingDesignResult rec = new PackagingDesignResult();
                    rec.Mode = PackagingGenerationMode.FlatDielineArtwork;
                    rec.IsOfflineLayout = !result.UsedEmbeddedFlatBitmap;
                    rec.Width = result.PixelWidth;
                    rec.Height = result.PixelHeight;
                    rec.ProviderName = result.UsedEmbeddedFlatBitmap ? "AI 位图 + 矢量转曲引擎" : "产品图 + 矢量转曲引擎";
                    rec.ModelName = LatestFlatBitmap != null && !string.IsNullOrWhiteSpace(LatestFlatBitmap.ModelName)
                        ? LatestFlatBitmap.ModelName
                        : "转曲排版引擎";
                    rec.PromptUsed = result.BitmapOptimization != null ? (result.BitmapOptimization.Summary ?? "") : "位图优化排版并转为矢量曲线";
                    rec.ImageBytes = activeBytes;
                    if (exported != null)
                    {
                        rec.FilePath = !string.IsNullOrWhiteSpace(exported.PreviewPngPath) ? exported.PreviewPngPath : exported.CleanPngPath;
                        rec.CleanFilePath = exported.CleanPngPath ?? "";
                        rec.SvgFilePath = exported.SvgPath ?? "";
                    }
                    _gallery.Insert(0, rec);
                    TrimGallery();
                    _selectedResult = rec;
                }

                _pipelineStage = PackagingPipelineStage.Completed;
                RunState = TaskRunState.Completed;
                StatusText = "已完成位图排版优化与矢量转曲（" + result.OutlinedCurvePathCount + " 条矢量路径，0 活字依赖）";
                return result;
            }
            catch (OperationCanceledException)
            {
                LastPipelineError = "已取消位图排版优化与转曲任务。";
                RunState = TaskRunState.Cancelled;
                StatusText = LastPipelineError;
                return null;
            }
            catch (Exception ex)
            {
                LastPipelineError = "位图优化排版与转曲失败：" + ex.Message;
                RunState = TaskRunState.Error;
                StatusText = LastPipelineError;
                return null;
            }
            finally
            {
                _isOptimizingCurves = false;
                _busyMessage = "";
                UpdateSubtitleAndStatus();
                RaiseSessionUpdated();
            }
        }

        public PackagingExportResult ExportCurvedSvgPackageNow()
        {
            if (_brief != null)
                _brief.EnableVectorCurveExport = true;

            if (_latestFlatRender == null || string.IsNullOrWhiteSpace(_latestFlatRender.CurvedSvgContent))
            {
                byte[] flatBytes = LoadGeneratedFlatBitmapBytes();
                byte[] retouchedBytes = LoadRetouchedProductBytes();
                _latestFlatRender = PackagingArtworkRenderer.CompositeAndOptimizeBitmapToCurves(
                    _dieline,
                    flatBytes,
                    retouchedBytes,
                    _brief,
                    _referenceImages,
                    _showDielineOverlay,
                    2200);
                if (_latestFlatRender != null)
                    LastBitmapOptimization = _latestFlatRender.BitmapOptimization;
            }

            PackagingExportResult res = ExportFlatPackageNow();
            if (res != null)
            {
                LastCurvedSvgPath = !string.IsNullOrWhiteSpace(res.CurvedSvgPath) ? res.CurvedSvgPath : (res.SvgPath ?? "");
                _pipelineStage = PackagingPipelineStage.Completed;
                RaiseSessionUpdated();
            }
            return res;
        }

        private ReferenceImageItem ResolveSourceProductPhotoForRetouch(string sourceRefIdOrPath)
        {
            if (!string.IsNullOrWhiteSpace(sourceRefIdOrPath))
            {
                string trimmed = sourceRefIdOrPath.Trim();
                for (int i = 0; i < _referenceImages.Count; i++)
                {
                    ReferenceImageItem r = _referenceImages[i];
                    if (r == null) continue;
                    if (string.Equals(r.Id, trimmed, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(r.FilePath, trimmed, StringComparison.OrdinalIgnoreCase))
                    {
                        return r;
                    }
                }
                if (File.Exists(trimmed) && ReferenceImageItem.IsSupportedImageFile(trimmed))
                {
                    return AddReferenceImage(trimmed, ReferenceImageRole.ProductPhoto);
                }
            }

            for (int i = 0; i < _referenceImages.Count; i++)
            {
                if (_referenceImages[i] != null && _referenceImages[i].Role == ReferenceImageRole.ProductPhoto)
                    return _referenceImages[i];
            }
            return null;
        }

        private static byte[] ApplyStudioAlphaMattingSafe(byte[] rawPngBytes)
        {
            if (rawPngBytes == null || rawPngBytes.Length == 0)
                return rawPngBytes;
            try
            {
                using (MemoryStream ms = new MemoryStream(rawPngBytes))
                using (System.Drawing.Image srcImg = System.Drawing.Image.FromStream(ms))
                using (System.Drawing.Bitmap srcBmp = new System.Drawing.Bitmap(srcImg))
                {
                    bool wasMatted;
                    using (System.Drawing.Bitmap matted = PackagingArtworkRenderer.RemoveStudioBackgroundToAlpha(srcBmp, out wasMatted))
                    {
                        if (matted == null || !wasMatted)
                            return rawPngBytes;
                        using (MemoryStream outMs = new MemoryStream())
                        {
                            matted.Save(outMs, System.Drawing.Imaging.ImageFormat.Png);
                            byte[] outBytes = outMs.ToArray();
                            return outBytes.Length > 0 ? outBytes : rawPngBytes;
                        }
                    }
                }
            }
            catch
            {
                return rawPngBytes;
            }
        }

        private string SavePipelineAssetPng(string subFolderName, string prefix, byte[] pngBytes)
        {
            if (pngBytes == null || pngBytes.Length == 0)
                return "";
            try
            {
                string dir = Path.Combine(GetPackagingOutputRoot(), subFolderName);
                Directory.CreateDirectory(dir);
                string fileName = prefix + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)
                    + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".png";
                string path = Path.Combine(dir, fileName);
                File.WriteAllBytes(path, pngBytes);
                return path;
            }
            catch
            {
                return "";
            }
        }

        public static string NormalizeTextureMode(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "auto";
            string s = raw.Trim().ToLowerInvariant().Replace("-", "_").Replace(" ", "");
            if (s == "pure_flat" || s == "pureflat" || s == "flat" || s == "none" || s == "纯色" || s == "无纹" || s == "无底纹" || s == "纯净无纹" || s == "纯平")
                return "pure_flat";
            if (s == "subtle_paper" || s == "subtlepaper" || s == "paper" || s == "纸感" || s == "微纸感" || s == "克制纸感" || s == "特种纸")
                return "subtle_paper";
            if (s == "craft_pattern" || s == "craftpattern" || s == "pattern" || s == "craft" || s == "暗纹" || s == "工艺暗纹" || s == "精致暗纹" || s == "纹理")
                return "craft_pattern";
            if (s == "auto" || s == "自动" || s == "跟随" || s == "跟随需求")
                return "auto";
            return "auto";
        }

        public static string FormatTextureModeDisplay(string mode)
        {
            string norm = NormalizeTextureMode(mode);
            if (norm == "pure_flat") return "纯净无纹";
            if (norm == "subtle_paper") return "克制纸感";
            if (norm == "craft_pattern") return "精致暗纹";
            return "跟随需求";
        }

        public static string NormalizeLayoutDirection(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "auto";
            string s = raw.Trim().ToLowerInvariant().Replace("-", "_").Replace(" ", "");
            if (s == "minimal_frameless" || s == "minimalframeless" || s == "frameless" || s == "minimal" || s == "无框留白" || s == "无框极简" || s == "极简无框")
                return "minimal_frameless";
            if (s == "editorial_type" || s == "editorialtype" || s == "editorial" || s == "左对齐编辑" || s == "编辑排版" || s == "左对齐")
                return "editorial_type";
            if (s == "color_block_360" || s == "colorblock360" || s == "color_block" || s == "colorblock" || s == "跨面撞色" || s == "撞色海报" || s == "色块拼接")
                return "color_block_360";
            if (s == "oriental_open" || s == "orientalopen" || s == "oriental" || s == "东方留白" || s == "新中式" || s == "东方题签")
                return "oriental_open";
            if (s == "luxury_plaque" || s == "luxuryplaque" || s == "luxury" || s == "plaque" || s == "典藏铭牌" || s == "静奢铭牌" || s == "轻奢铭牌")
                return "luxury_plaque";
            if (s == "tech_poster" || s == "techposter" || s == "tech" || s == "poster" || s == "工业海报" || s == "科技海报" || s == "机能海报")
                return "tech_poster";
            if (s == "auto" || s == "自动" || s == "跟随")
                return "auto";
            return "auto";
        }

        public static string FormatLayoutDirectionDisplay(string direction)
        {
            string norm = NormalizeLayoutDirection(direction);
            if (norm == "minimal_frameless") return "无框留白";
            if (norm == "editorial_type") return "左对齐编辑";
            if (norm == "color_block_360") return "跨面撞色";
            if (norm == "oriental_open") return "东方留白";
            if (norm == "luxury_plaque") return "典藏铭牌";
            if (norm == "tech_poster") return "工业海报";
            return "自动";
        }

        public void SetTextureMode(string textureMode)
        {
            if (_brief == null)
                return;
            string norm = NormalizeTextureMode(textureMode);
            if (!string.Equals(_brief.TextureMode, norm, StringComparison.OrdinalIgnoreCase))
            {
                _brief.TextureMode = norm;
                _flatRenderMatchesCurrentConfig = false;
                _isDirty = true;
                RaiseSessionUpdated();
            }
        }

        public void SetLayoutDirection(string layoutDirection)
        {
            if (_brief == null)
                return;
            string norm = NormalizeLayoutDirection(layoutDirection);
            if (!string.Equals(_brief.LayoutDirection, norm, StringComparison.OrdinalIgnoreCase))
            {
                _brief.LayoutDirection = norm;
                _flatRenderMatchesCurrentConfig = false;
                _isDirty = true;
                RaiseSessionUpdated();
            }
        }

        public IAiConversationBridge ResolveMainAiConversationBridge()
        {
            IAiConversationBridge viaV2 = HostV2 as IAiConversationBridge;
            if (viaV2 != null)
                return viaV2;
            IAiConversationBridge viaHost = Host as IAiConversationBridge;
            if (viaHost != null)
                return viaHost;
            return _plugin != null ? _plugin.GetConversationBridge() : null;
        }

        public bool IsMainAiConfigured()
        {
            IAiConversationBridge bridge = ResolveMainAiConversationBridge();
            if (bridge != null)
            {
                try { return bridge.IsMainAiConfigured(); }
                catch { }
            }
            SettingsStore st = Settings;
            return st != null
                && st.HasApiKey()
                && !string.IsNullOrWhiteSpace(st.BaseUrl)
                && !string.IsNullOrWhiteSpace(st.Model);
        }

        public async Task<DesignClarificationResult> RunAiBriefInquiryAsync(string userNote, CancellationToken ct)
        {
            if (_isInquiringBrief)
                return LastAiInquiryResult ?? EvaluateClarifications();

            string trimmedNote = string.IsNullOrWhiteSpace(userNote) ? "" : userNote.Trim();
            if (!string.IsNullOrEmpty(trimmedNote))
            {
                AppendInquiryHistoryEntry("user", trimmedNote);
                if (_brief != null && string.IsNullOrWhiteSpace(_brief.CustomPrompt))
                {
                    _brief.CustomPrompt = trimmedNote;
                }
            }

            _isInquiringBrief = true;
            RaiseSessionUpdated();

            try
            {
                SettingsStore mainAiSettings = Settings;
                PackagingBrief briefSnap = _brief != null ? _brief.Clone() : new PackagingBrief();
                DielineDesignSnapshot dielineSnap = _dieline;
                List<ReferenceImageItem> refsSnap = BuildEffectiveRequestReferences(false);
                List<KeyValuePair<string, string>> historySnap = new List<KeyValuePair<string, string>>(BriefInquiryHistory);

                DesignClarificationResult result = await Task.Run(async delegate
                {
                    return await PackagingImageClient.RequestAiBriefInquiryAsync(
                        mainAiSettings,
                        briefSnap,
                        dielineSnap,
                        refsSnap,
                        trimmedNote,
                        historySnap,
                        ct).ConfigureAwait(false);
                }, ct).ConfigureAwait(false);

                if (result == null)
                    result = EvaluateClarifications();

                LastAiInquiryResult = result;

                StringBuilder aiSummary = new StringBuilder();
                if (!string.IsNullOrWhiteSpace(result.Summary))
                    aiSummary.Append(result.Summary.Trim());
                if (result.Questions != null && result.Questions.Count > 0)
                {
                    if (aiSummary.Length > 0) aiSummary.Append(" ");
                    aiSummary.Append(string.Join("；", result.Questions.ToArray()));
                }
                if (aiSummary.Length > 0)
                    AppendInquiryHistoryEntry("assistant", aiSummary.ToString());

                return result;
            }
            catch (OperationCanceledException)
            {
                return LastAiInquiryResult ?? EvaluateClarifications();
            }
            catch
            {
                DesignClarificationResult fallback = EvaluateClarifications();
                LastAiInquiryResult = fallback;
                return fallback;
            }
            finally
            {
                _isInquiringBrief = false;
                RaiseSessionUpdated();
            }
        }

        public void ApplyDirectionOption(DesignDirectionOption option)
        {
            if (option == null || _brief == null)
                return;

            if (!string.IsNullOrWhiteSpace(option.PromptSnippet))
                _brief.CustomPrompt = option.PromptSnippet.Trim();

            if (!string.IsNullOrWhiteSpace(option.TextureMode))
                _brief.TextureMode = NormalizeTextureMode(option.TextureMode);

            if (!string.IsNullOrWhiteSpace(option.LayoutDirection))
                _brief.LayoutDirection = NormalizeLayoutDirection(option.LayoutDirection);

            _brief.PrimaryColorHex = string.IsNullOrWhiteSpace(option.PrimaryHex) ? "" : option.PrimaryHex.Trim();
            _brief.AccentColorHex = string.IsNullOrWhiteSpace(option.AccentHex) ? "" : option.AccentHex.Trim();
            _brief.BriefConfirmedByUser = true;

            if (!string.IsNullOrWhiteSpace(option.Title))
                AppendInquiryHistoryEntry("user", "选定创意方案：" + option.Title.Trim());

            _flatRenderMatchesCurrentConfig = false;
            _isDirty = true;
            StatusText = "已应用方案：" + (string.IsNullOrWhiteSpace(option.Title) ? "自定义创意方向" : option.Title.Trim());
            UpdateSubtitleAndStatus();
            RaiseSessionUpdated();
        }

        public bool SendCurrentBriefToMainAiChat(string extraQuestion, bool autoSend)
        {
            IAiConversationBridge bridge = ResolveMainAiConversationBridge();
            if (bridge == null)
            {
                NotifyToast("当前宿主版本不支持联动右侧主 AI 对话栏。", ToastLevel.Warning);
                return false;
            }

            DesignClarificationResult clar = LastAiInquiryResult ?? EvaluateClarifications();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("请作为包装平面设计总监，基于当前「包装设计」项目继续多轮沟通与方案深化：");

            if (HasDieline)
            {
                int subBoxCount = GetSubBoxCount();
                sb.Append("- 刀线结构：").Append(FormatDielineBadgeText())
                  .Append("（展开 ").Append(FormatMm(_dieline.FlatWidthMm)).Append("×").Append(FormatMm(_dieline.FlatHeightMm)).Append(" mm");
                if (subBoxCount > 0)
                    sb.Append("，含 ").Append(subBoxCount).Append(" 个子盒");
                sb.AppendLine("）");
            }
            else
            {
                sb.AppendLine("- 刀线结构：尚未同步刀线");
            }

            if (_brief != null)
            {
                ProductCategoryPreset cat = PackagingPresets.GetCategory(_brief.CategoryKey);
                sb.Append("- 产品信息：").Append(cat != null ? cat.DisplayName : "自定义");
                if (!string.IsNullOrWhiteSpace(_brief.BrandName))
                    sb.Append(" · 品牌 ").Append(_brief.BrandName.Trim());
                if (!string.IsNullOrWhiteSpace(_brief.ProductName))
                    sb.Append(" · 产品 ").Append(_brief.ProductName.Trim());
                if (!string.IsNullOrWhiteSpace(_brief.ModelCode))
                    sb.Append(" (").Append(_brief.ModelCode.Trim()).Append(")");
                sb.AppendLine();

                if (!string.IsNullOrWhiteSpace(_brief.Tagline))
                    sb.AppendLine("- 主标语：" + _brief.Tagline.Trim());
                if (!string.IsNullOrWhiteSpace(_brief.CustomPrompt))
                    sb.AppendLine("- 当前设计想法：" + _brief.CustomPrompt.Trim());
                sb.AppendLine("- 偏好设定：版式方向「" + FormatLayoutDirectionDisplay(_brief.LayoutDirection)
                    + "」 · 底面质感「" + FormatTextureModeDisplay(_brief.TextureMode) + "」");
                if (!string.IsNullOrWhiteSpace(_brief.PrimaryColorHex) || !string.IsNullOrWhiteSpace(_brief.AccentColorHex))
                    sb.AppendLine("- 指定色值：主色 " + (_brief.PrimaryColorHex ?? "不限") + " / 点缀色 " + (_brief.AccentColorHex ?? "不限"));
            }

            List<string> attachmentPaths = new List<string>();
            List<string> refNames = new List<string>();
            for (int i = 0; i < _referenceImages.Count; i++)
            {
                ReferenceImageItem item = _referenceImages[i];
                if (item == null) continue;
                refNames.Add(ReferenceImageItem.GetRoleDisplayName(item.Role) + "「" + (string.IsNullOrWhiteSpace(item.Label) ? "图片" : item.Label) + "」");
                if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
                    attachmentPaths.Add(item.FilePath);
            }
            if (refNames.Count > 0)
                sb.AppendLine("- 已上传参考图：" + string.Join("、", refNames.ToArray()));

            if (clar != null && clar.Questions != null && clar.Questions.Count > 0 && clar.NeedsClarification)
            {
                sb.AppendLine("- 待确认创意问题：" + string.Join("；", clar.Questions.ToArray()));
            }

            if (!string.IsNullOrWhiteSpace(extraQuestion))
            {
                sb.AppendLine();
                sb.Append("我的补充说明：").Append(extraQuestion.Trim());
            }
            else
            {
                sb.AppendLine();
                sb.Append("请先核对我的需求和参考图，向我提出 2-3 个最关键的定调问题，并给出 3 套风格/版式/底纹质感截然不同的具体创意方向供我挑选。");
            }

            bool ok = false;
            try
            {
                ok = bridge.SendPromptToMainAi(sb.ToString().Trim(), attachmentPaths, autoSend);
            }
            catch (Exception ex)
            {
                NotifyToast("发送至主 AI 对话栏失败：" + ex.Message, ToastLevel.Error);
                return false;
            }

            if (ok)
            {
                NotifyToast(autoSend ? "已将当前包装需求发往右侧主 AI 对话栏" : "已将当前包装需求填入右侧主 AI 输入框", ToastLevel.Success);
            }
            else
            {
                NotifyToast("未能打开右侧主 AI 对话栏，请稍后重试。", ToastLevel.Warning);
            }
            return ok;
        }

        private void AppendInquiryHistoryEntry(string role, string content)
        {
            if (string.IsNullOrWhiteSpace(content))
                return;
            if (BriefInquiryHistory == null)
                BriefInquiryHistory = new List<KeyValuePair<string, string>>();
            BriefInquiryHistory.Add(new KeyValuePair<string, string>(string.IsNullOrWhiteSpace(role) ? "user" : role, content.Trim()));
            const int maxTurns = 24;
            while (BriefInquiryHistory.Count > maxTurns)
                BriefInquiryHistory.RemoveAt(0);
        }

        public ReferenceImageItem AddReferenceImage(string filePath, ReferenceImageRole role)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("找不到参考图片文件。", filePath);
            if (!ReferenceImageItem.IsSupportedImageFile(filePath))
                throw new ArgumentException("仅支持 PNG / JPG / JPEG / WEBP / BMP 图片格式。");

            for (int i = 0; i < _referenceImages.Count; i++)
            {
                if (_referenceImages[i].Role == role
                    && string.Equals(_referenceImages[i].FilePath, filePath, StringComparison.OrdinalIgnoreCase))
                {
                    return _referenceImages[i];
                }
            }

            ReferenceImageItem item = ReferenceImageItem.FromFile(filePath, role);
            _referenceImages.Add(item);
            _isDirty = true;
            RaiseSessionUpdated();
            return item;
        }

        public bool RemoveReferenceImage(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                return false;
            for (int i = _referenceImages.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_referenceImages[i].Id, itemId, StringComparison.OrdinalIgnoreCase))
                {
                    _referenceImages.RemoveAt(i);
                    _isDirty = true;
                    RaiseSessionUpdated();
                    return true;
                }
            }
            return false;
        }

        public void ClearReferenceImages(ReferenceImageRole? roleFilter)
        {
            if (roleFilter.HasValue)
            {
                for (int i = _referenceImages.Count - 1; i >= 0; i--)
                {
                    if (_referenceImages[i].Role == roleFilter.Value)
                        _referenceImages.RemoveAt(i);
                }
            }
            else
            {
                _referenceImages.Clear();
            }
            _isDirty = true;
            RaiseSessionUpdated();
        }

        public List<ReferenceImageItem> GetReferenceImagesByRole(ReferenceImageRole role)
        {
            List<ReferenceImageItem> list = new List<ReferenceImageItem>();
            for (int i = 0; i < _referenceImages.Count; i++)
            {
                if (_referenceImages[i].Role == role)
                    list.Add(_referenceImages[i]);
            }
            return list;
        }

        public List<ReferenceImageItem> BuildEffectiveRequestReferences()
        {
            return BuildEffectiveRequestReferences(false);
        }

        public List<ReferenceImageItem> BuildEffectiveRequestReferences(bool optimizeProductPhotos)
        {
            List<ReferenceImageItem> list = new List<ReferenceImageItem>();
            ResolvedDesignSystem resolvedSys = null;
            bool useRetouched = HasRetouchedProduct && _preferRetouchedProductForGeneration;
            bool insertedRetouched = false;

            if (optimizeProductPhotos && !useRetouched && HasReferenceRole(ReferenceImageRole.ProductPhoto))
            {
                try { resolvedSys = PackagingDesignSystems.Resolve(_brief, _dieline); }
                catch { resolvedSys = null; }
            }

            if (useRetouched)
            {
                ReferenceImageItem retouchedRef = GetEffectiveProductPhotoReference();
                if (retouchedRef != null)
                {
                    list.Add(retouchedRef);
                    insertedRetouched = true;
                }
            }

            for (int i = 0; i < _referenceImages.Count; i++)
            {
                ReferenceImageItem clone = _referenceImages[i].Clone();
                if (insertedRetouched && clone.Role == ReferenceImageRole.ProductPhoto)
                    continue;
                if (optimizeProductPhotos && clone.Role == ReferenceImageRole.ProductPhoto)
                {
                    TryOptimizeProductPhotoReference(clone, resolvedSys);
                }
                list.Add(clone);
            }

            bool is3dMode = _brief != null && _brief.Mode == PackagingGenerationMode.Studio3DMockup;
            if (is3dMode
                && _brief.AttachDielineBlueprintAsRef
                && HasDieline
                && _dieline.BlueprintPngBytes != null
                && _dieline.BlueprintPngBytes.Length > 0)
            {
                string label = "当前刀线结构图（" + FormatDielineBadgeText() + "）";
                list.Add(ReferenceImageItem.FromBytes(_dieline.BlueprintPngBytes, "image/png", ReferenceImageRole.DielineBlueprint, label));
            }
            return list;
        }

        private static void TryOptimizeProductPhotoReference(ReferenceImageItem item, ResolvedDesignSystem sys)
        {
            if (item == null)
                return;
            try
            {
                string mime;
                byte[] raw = item.LoadBytes(1400, out mime);
                if (raw == null || raw.Length == 0)
                    return;

                System.Drawing.Color panelGround = sys != null
                    ? sys.Ground
                    : System.Drawing.Color.FromArgb(255, 245, 247, 250); // plugin-lint: allow-canvas-color
                bool isDark = sys != null && sys.IsDarkGround;

                using (MemoryStream ms = new MemoryStream(raw))
                using (System.Drawing.Image srcImg = System.Drawing.Image.FromStream(ms))
                using (System.Drawing.Bitmap rawBmp = new System.Drawing.Bitmap(srcImg))
                {
                    bool wasCutout;
                    using (System.Drawing.Bitmap optBmp = PackagingArtworkRenderer.OptimizeProductPhotoForPackaging(rawBmp, panelGround, isDark, out wasCutout))
                    {
                        if (optBmp == null || !wasCutout)
                            return;

                        using (MemoryStream outMs = new MemoryStream())
                        {
                            optBmp.Save(outMs, System.Drawing.Imaging.ImageFormat.Png);
                            byte[] pngBytes = outMs.ToArray();
                            if (pngBytes.Length > 0)
                            {
                                item.InlineBytes = pngBytes;
                                item.MimeType = "image/png";
                                item.PixelWidth = optBmp.Width;
                                item.PixelHeight = optBmp.Height;
                                item.FileSizeBytes = pngBytes.Length;
                            }
                        }
                    }
                }
            }
            catch
            {
                // Preserve original bytes cleanly if any image format edge case occurs
            }
        }

        public string BuildAutoPrompt()
        {
            List<ReferenceImageItem> refs = BuildEffectiveRequestReferences();
            PackagingGenerationMode mode = _brief != null ? _brief.Mode : PackagingGenerationMode.FlatDielineArtwork;
            return PackagingImageClient.BuildPackagingPrompt(_brief, _dieline, mode, refs);
        }

        public FlatArtworkRenderResult RenderOfflineFlatPreview(bool recordInGallery, bool silent)
        {
            if (!HasDieline)
            {
                IDielineDesignBridge bridge = ResolveDielineBridge();
                if (bridge != null)
                {
                    try
                    {
                        DielineDesignSnapshot live = bridge.CaptureActiveDielineSnapshot(1280);
                        if (live != null && live.HasDieline)
                            _dieline = live;
                    }
                    catch
                    {
                    }
                }
            }

            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            FlatArtworkRenderResult render;
            try
            {
                render = PackagingArtworkRenderer.RenderOfflineFlatLayout(
                    _dieline,
                    _brief,
                    _referenceImages,
                    _showDielineOverlay,
                    2200);
            }
            catch (Exception ex)
            {
                if (!silent)
                    NotifyToast("生成平面预览失败：" + ex.Message, ToastLevel.Error);
                return null;
            }
            sw.Stop();

            if (render == null)
                return null;

            _latestFlatRender = render;
            _flatRenderMatchesCurrentConfig = true;
            _activeAiFlatBytes = null;
            _viewMode = PackagingGenerationMode.FlatDielineArtwork;
            LastDesignLogicPlan = render != null ? render.LogicPlan : null;

            try
            {
                LastAestheticAudit = render != null && render.PixelAuditReport != null
                    ? render.PixelAuditReport
                    : EvaluateCurrentAestheticAudit();
            }
            catch
            {
            }

            byte[] activeBytes = SelectFlatBytes(render, _showDielineOverlay);

            if (recordInGallery && activeBytes != null && activeBytes.Length > 0)
            {
                PackagingDesignResult rec = new PackagingDesignResult();
                rec.Mode = PackagingGenerationMode.FlatDielineArtwork;
                rec.IsOfflineLayout = true;
                rec.Width = render.PixelWidth;
                rec.Height = render.PixelHeight;
                rec.ElapsedMs = sw.ElapsedMilliseconds;
                rec.ProviderName = "本地工业排版引擎";
                rec.ModelName = HasDieline ? (_dieline.BoxCode ?? "刀线排版") : "标准包装版面";
                rec.PromptUsed = "2D 刀线平面稿 · " + (_brief != null ? (_brief.ProductName ?? "") : "");
                rec.ImageBytes = activeBytes;

                if (_gallery.Count > 0 && _gallery[0].IsOfflineLayout && string.IsNullOrEmpty(_gallery[0].FilePath))
                {
                    _gallery[0] = rec;
                }
                else
                {
                    _gallery.Insert(0, rec);
                    TrimGallery();
                }
                _selectedResult = rec;
            }

            StatusText = "平面预览已更新";
            UpdateSubtitleAndStatus();
            RaiseSessionUpdated();
            return render;
        }

        private void RefreshFlatOverlayIfNeeded()
        {
            if (_activeAiFlatBytes != null && _activeAiFlatBytes.Length > 0 && HasDieline)
            {
                try
                {
                    _latestFlatRender = PackagingArtworkRenderer.CompositeAiArtworkOnDieline(
                        _dieline,
                        _activeAiFlatBytes,
                        _brief,
                        _referenceImages,
                        _showDielineOverlay,
                        2200);
                    if (_selectedResult != null && _selectedResult.Mode == PackagingGenerationMode.FlatDielineArtwork && !_selectedResult.IsOfflineLayout)
                    {
                        _selectedResult.ImageBytes = SelectFlatBytes(_latestFlatRender, _showDielineOverlay);
                    }
                }
                catch
                {
                }
                return;
            }

            if (_latestFlatRender != null)
            {
                byte[] updated = SelectFlatBytes(_latestFlatRender, _showDielineOverlay);
                if (updated == null || updated.Length == 0)
                {
                    RenderOfflineFlatPreview(false, true);
                }
                else if (_selectedResult != null && _selectedResult.IsOfflineLayout)
                {
                    _selectedResult.ImageBytes = updated;
                }
            }
        }

        private static byte[] SelectFlatBytes(FlatArtworkRenderResult render, bool withDieline)
        {
            if (render == null)
                return null;
            if (withDieline)
            {
                if (render.PreviewPngBytes != null && render.PreviewPngBytes.Length > 0)
                    return render.PreviewPngBytes;
                return render.CleanArtworkPngBytes;
            }
            if (render.CleanArtworkPngBytes != null && render.CleanArtworkPngBytes.Length > 0)
                return render.CleanArtworkPngBytes;
            return render.PreviewPngBytes;
        }

        public byte[] GetActiveCanvasImageBytes(out string caption)
        {
            caption = "";
            if (_viewMode == PackagingGenerationMode.FlatDielineArtwork)
            {
                if (_selectedResult != null
                    && _selectedResult.Mode == PackagingGenerationMode.FlatDielineArtwork)
                {
                    if (_latestFlatRender != null)
                    {
                        byte[] flatBytes = SelectFlatBytes(_latestFlatRender, _showDielineOverlay);
                        if (flatBytes != null && flatBytes.Length > 0)
                        {
                            caption = BuildResultCaption(_selectedResult, _latestFlatRender.PixelWidth, _latestFlatRender.PixelHeight);
                            return flatBytes;
                        }
                    }
                    byte[] selBytes = ReadResultBytes(_selectedResult);
                    if (selBytes != null && selBytes.Length > 0)
                    {
                        caption = BuildResultCaption(_selectedResult, _selectedResult.Width, _selectedResult.Height);
                        return selBytes;
                    }
                }

                if (_latestFlatRender != null)
                {
                    byte[] b = SelectFlatBytes(_latestFlatRender, _showDielineOverlay);
                    if (b != null && b.Length > 0)
                    {
                        caption = string.Format(
                            CultureInfo.InvariantCulture,
                            "刀线平面稿 · {0}×{1} px · 展开 {2}×{3} mm",
                            _latestFlatRender.PixelWidth,
                            _latestFlatRender.PixelHeight,
                            FormatMm(_latestFlatRender.CanvasMmWidth),
                            FormatMm(_latestFlatRender.CanvasMmHeight));
                        return b;
                    }
                }
                return null;
            }

            // Secondary 3D mode
            PackagingDesignResult target3d = null;
            if (_selectedResult != null && _selectedResult.Mode == PackagingGenerationMode.Studio3DMockup)
            {
                target3d = _selectedResult;
            }
            else
            {
                for (int i = 0; i < _gallery.Count; i++)
                {
                    if (_gallery[i].Mode == PackagingGenerationMode.Studio3DMockup)
                    {
                        target3d = _gallery[i];
                        break;
                    }
                }
            }

            if (target3d != null)
            {
                byte[] b3d = ReadResultBytes(target3d);
                if (b3d != null && b3d.Length > 0)
                {
                    caption = BuildResultCaption(target3d, target3d.Width, target3d.Height);
                    return b3d;
                }
            }
            return null;
        }

        private string BuildResultCaption(PackagingDesignResult rec, int w, int h)
        {
            if (rec == null)
                return "";
            StringBuilder sb = new StringBuilder();
            sb.Append(rec.ModeDisplayName);
            if (w > 0 && h > 0)
                sb.Append(" · ").Append(w).Append("×").Append(h).Append(" px");
            if (!string.IsNullOrWhiteSpace(rec.ModelName))
                sb.Append(" · ").Append(rec.ModelName);
            if (rec.ElapsedMs > 0)
            {
                if (rec.ElapsedMs >= 1000)
                    sb.Append(" · ").Append((rec.ElapsedMs / 1000.0).ToString("0.1", CultureInfo.InvariantCulture)).Append("s");
                else
                    sb.Append(" · ").Append(rec.ElapsedMs).Append("ms");
            }
            return sb.ToString();
        }

        public static byte[] ReadResultBytes(PackagingDesignResult result)
        {
            if (result == null)
                return null;
            if (result.ImageBytes != null && result.ImageBytes.Length > 0)
                return result.ImageBytes;
            if (!string.IsNullOrWhiteSpace(result.FilePath) && File.Exists(result.FilePath))
            {
                try { return File.ReadAllBytes(result.FilePath); }
                catch { }
            }
            return null;
        }

        public static BitmapSource DecodeBitmapSource(byte[] bytes, int decodePixelWidth)
        {
            if (bytes == null || bytes.Length == 0)
                return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    if (decodePixelWidth > 0)
                        bmp.DecodePixelWidth = decodePixelWidth;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        public static BitmapSource DecodeBitmapFromFile(string filePath, int decodePixelWidth)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return null;
            try
            {
                byte[] data = File.ReadAllBytes(filePath);
                return DecodeBitmapSource(data, decodePixelWidth);
            }
            catch
            {
                return null;
            }
        }

        public void SelectGalleryItem(string resultId)
        {
            if (string.IsNullOrWhiteSpace(resultId))
                return;
            for (int i = 0; i < _gallery.Count; i++)
            {
                if (string.Equals(_gallery[i].Id, resultId, StringComparison.OrdinalIgnoreCase))
                {
                    _selectedResult = _gallery[i];
                    _viewMode = _selectedResult.Mode;
                    RaiseSessionUpdated();
                    return;
                }
            }
        }

        public bool DeleteGalleryItem(string resultId)
        {
            if (string.IsNullOrWhiteSpace(resultId))
                return false;
            for (int i = _gallery.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_gallery[i].Id, resultId, StringComparison.OrdinalIgnoreCase))
                {
                    bool wasSelected = ReferenceEquals(_selectedResult, _gallery[i]);
                    _gallery.RemoveAt(i);
                    if (wasSelected)
                        _selectedResult = _gallery.Count > 0 ? _gallery[0] : null;
                    RaiseSessionUpdated();
                    return true;
                }
            }
            return false;
        }

        public async Task<ImageGenerationResponse> GenerateAiAsync(Action<string> progress, CancellationToken externalCt, string promptOverride = null)
        {
            if (_isGenerating)
                return new ImageGenerationResponse { Success = false, ErrorMessage = "当前任务正在生成中，请稍候或先停止当前生成。" };

            ReloadApiConfigFromDisk();
            SettingsValidationResult val = ApiConfig.Validate(Settings, true);
            if (!val.IsValid)
            {
                return new ImageGenerationResponse
                {
                    Success = false,
                    ErrorMessage = val.FirstError
                };
            }

            CancellationTokenSource ownCts = new CancellationTokenSource();
            CancellationTokenSource linkedCts = externalCt.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(ownCts.Token, externalCt)
                : null;
            CancellationToken effectiveCt = linkedCts != null ? linkedCts.Token : ownCts.Token;

            _activeCts = ownCts;
            _isGenerating = true;
            LastPipelineError = "";
            if (_brief == null || _brief.Mode == PackagingGenerationMode.FlatDielineArtwork)
                _pipelineStage = PackagingPipelineStage.GeneratingFlatBitmap;
            _busyMessage = "AI 正在生成包装平面设计位图…";
            RunState = TaskRunState.Running;
            StatusText = _busyMessage;
            RaiseSessionUpdated();

            try
            {
                PackagingBrief briefSnapshot = _brief.Clone();
                DielineDesignSnapshot dielineSnapshot = _dieline;
                List<ReferenceImageItem> refsSnapshot = BuildEffectiveRequestReferences(true);
                PackagingApiConfigStore cfgSnapshot = ApiConfig.Clone();
                SettingsStore hostSettings = Settings;

                ImageGenerationRequest req = new ImageGenerationRequest();
                req.Brief = briefSnapshot;
                req.Dieline = dielineSnapshot;
                req.ReferenceImages = refsSnapshot;
                req.Mode = briefSnapshot.Mode;
                req.PromptOverride = !string.IsNullOrWhiteSpace(promptOverride) ? promptOverride.Trim() : "";
                req.AspectRatio = briefSnapshot.AspectRatio;
                req.OutputSize = briefSnapshot.OutputSize;
                req.VariantCount = briefSnapshot.GetClampedVariantCount();

                Action<string> forwardProgress = delegate(string msg)
                {
                    if (!string.IsNullOrWhiteSpace(msg))
                    {
                        _busyMessage = msg;
                        StatusText = msg;
                        if (progress != null)
                        {
                            try { progress(msg); }
                            catch { }
                        }
                        RaiseSessionUpdated();
                    }
                };

                ImageGenerationResponse response = await Task.Run(async delegate
                {
                    PackagingImageClient client = new PackagingImageClient();
                    return await client.GenerateAsync(cfgSnapshot, hostSettings, req, forwardProgress, effectiveCt).ConfigureAwait(false);
                }, effectiveCt).ConfigureAwait(false);

                if (response == null)
                {
                    RunState = TaskRunState.Error;
                    StatusText = "生图请求未返回结果。";
                    return new ImageGenerationResponse { Success = false, ErrorMessage = "生图请求未返回结果。" };
                }

                if (!response.Success || response.Images == null || response.Images.Count == 0)
                {
                    RunState = TaskRunState.Error;
                    StatusText = string.IsNullOrWhiteSpace(response.ErrorMessage) ? "生图失败" : response.ErrorMessage;
                    return response;
                }

                string conflictPolicy = Settings != null && !string.IsNullOrWhiteSpace(Settings.ConflictPolicy)
                    ? Settings.ConflictPolicy
                    : SettingsStore.ConflictAutoSuffix;
                string targetRoot = GetPackagingOutputRoot();
                List<PackagingDesignResult> created = new List<PackagingDesignResult>();

                for (int i = 0; i < response.Images.Count; i++)
                {
                    GeneratedImagePayload img = response.Images[i];
                    if (img == null || img.Bytes == null || img.Bytes.Length == 0)
                        continue;

                    PackagingDesignResult rec = new PackagingDesignResult();
                    rec.Mode = briefSnapshot.Mode;
                    rec.IsOfflineLayout = false;
                    rec.PromptUsed = !string.IsNullOrWhiteSpace(img.RevisedPrompt) ? img.RevisedPrompt : (response.PromptUsed ?? "");
                    rec.ProviderName = response.ProviderName ?? cfgSnapshot.ProviderPreset;
                    rec.ModelName = response.ModelName ?? cfgSnapshot.Model;
                    rec.AssistantNote = response.AssistantNote ?? "";
                    rec.Width = img.Width;
                    rec.Height = img.Height;
                    rec.ElapsedMs = response.ElapsedMs;

                    if (briefSnapshot.Mode == PackagingGenerationMode.FlatDielineArtwork && HasDieline)
                    {
                        try
                        {
                            // Record Stage 3 raw packaging flat design bitmap
                            string rawBitmapPath = SavePipelineAssetPng("平面位图", "flat_bitmap", img.Bytes);
                            DielinePanelZone heroZ = PackagingArtworkRenderer.FindPrimaryDisplayZone(dielineSnapshot);
                            GeneratedFlatBitmapAsset flatAsset = new GeneratedFlatBitmapAsset();
                            flatAsset.BitmapFilePath = rawBitmapPath;
                            flatAsset.TargetPanelKey = heroZ != null && !string.IsNullOrWhiteSpace(heroZ.Key) ? heroZ.Key : "front";
                            flatAsset.PromptUsed = rec.PromptUsed;
                            flatAsset.ProviderName = rec.ProviderName;
                            flatAsset.ModelName = rec.ModelName;
                            flatAsset.Width = img.Width;
                            flatAsset.Height = img.Height;
                            flatAsset.ElapsedMs = response.ElapsedMs;
                            flatAsset.UsedRetouchedProduct = HasRetouchedProduct && _preferRetouchedProductForGeneration;
                            flatAsset.ImageBytes = img.Bytes;
                            if (i == 0)
                                LatestFlatBitmap = flatAsset;

                            // Immediately execute Stage 4: Bitmap-Driven Layout Optimization & Vector Curve Conversion
                            _pipelineStage = PackagingPipelineStage.OptimizingAndOutlining;
                            byte[] retouchedBytes = LoadRetouchedProductBytes();
                            FlatArtworkRenderResult comp = PackagingArtworkRenderer.CompositeAndOptimizeBitmapToCurves(
                                dielineSnapshot,
                                img.Bytes,
                                retouchedBytes,
                                briefSnapshot,
                                refsSnapshot,
                                _showDielineOverlay,
                                2200);
                            if (comp != null)
                            {
                                _latestFlatRender = comp;
                                _activeAiFlatBytes = img.Bytes;
                                LastBitmapOptimization = comp.BitmapOptimization;
                                rec.ImageBytes = SelectFlatBytes(comp, _showDielineOverlay);
                                rec.Width = comp.PixelWidth;
                                rec.Height = comp.PixelHeight;

                                PackagingExportResult expFlat = PackagingArtworkRenderer.ExportFlatPackage(
                                    targetRoot,
                                    dielineSnapshot,
                                    briefSnapshot,
                                    comp,
                                    conflictPolicy);
                                if (expFlat != null)
                                {
                                    rec.FilePath = !string.IsNullOrWhiteSpace(expFlat.PreviewPngPath) ? expFlat.PreviewPngPath : expFlat.CleanPngPath;
                                    rec.CleanFilePath = expFlat.CleanPngPath ?? "";
                                    rec.SvgFilePath = expFlat.SvgPath ?? "";
                                    LastCurvedSvgPath = !string.IsNullOrWhiteSpace(expFlat.CurvedSvgPath) ? expFlat.CurvedSvgPath : (expFlat.SvgPath ?? "");
                                    LastOutputDir = expFlat.OutputDirectory ?? "";
                                }
                                _pipelineStage = PackagingPipelineStage.Completed;
                            }
                            else
                            {
                                rec.ImageBytes = img.Bytes;
                            }
                        }
                        catch
                        {
                            rec.ImageBytes = img.Bytes;
                        }
                    }
                    else
                    {
                        rec.ImageBytes = img.Bytes;
                        try
                        {
                            PackagingExportResult exp = PackagingArtworkRenderer.ExportResultAsset(
                                targetRoot,
                                dielineSnapshot,
                                briefSnapshot,
                                rec,
                                conflictPolicy);
                            if (exp != null)
                            {
                                if (!string.IsNullOrWhiteSpace(exp.PreviewPngPath))
                                    rec.FilePath = exp.PreviewPngPath;
                                if (!string.IsNullOrWhiteSpace(exp.OutputDirectory))
                                    LastOutputDir = exp.OutputDirectory;
                            }
                        }
                        catch
                        {
                        }
                    }

                    created.Add(rec);
                }

                for (int i = created.Count - 1; i >= 0; i--)
                    _gallery.Insert(0, created[i]);
                TrimGallery();

                if (created.Count > 0)
                {
                    _selectedResult = created[0];
                    _viewMode = created[0].Mode;
                    RecordRecentTaskSafe(created[0]);
                }

                RunState = TaskRunState.Completed;
                StatusText = "已生成 " + created.Count + " 张" + (briefSnapshot.Mode == PackagingGenerationMode.FlatDielineArtwork ? "刀线平面稿" : "包装预览图");
                return response;
            }
            catch (OperationCanceledException)
            {
                RunState = TaskRunState.Cancelled;
                StatusText = "已停止当前生图任务";
                return new ImageGenerationResponse { Success = false, ErrorMessage = "已取消当前生图任务。" };
            }
            catch (Exception ex)
            {
                RunState = TaskRunState.Error;
                StatusText = "生图失败：" + ex.Message;
                return new ImageGenerationResponse { Success = false, ErrorMessage = ex.Message };
            }
            finally
            {
                _isGenerating = false;
                _busyMessage = "";
                if (ReferenceEquals(_activeCts, ownCts))
                    _activeCts = null;
                if (linkedCts != null)
                {
                    try { linkedCts.Dispose(); }
                    catch { }
                }
                try { ownCts.Dispose(); }
                catch { }
                UpdateSubtitleAndStatus();
                RaiseSessionUpdated();
            }
        }

        public async Task<ConnectionTestResult> TestApiConfigAsync(PackagingApiConfigStore candidate, CancellationToken ct)
        {
            PackagingApiConfigStore cfg = candidate != null ? candidate.Clone() : ApiConfig.Clone();
            SettingsStore hostSettings = Settings;
            return await Task.Run(async delegate
            {
                PackagingImageClient client = new PackagingImageClient();
                return await client.TestConnectionAsync(cfg, hostSettings, ct).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
        }

        public async Task<ModelListResult> FetchApiModelsAsync(PackagingApiConfigStore candidate, CancellationToken ct)
        {
            PackagingApiConfigStore cfg = candidate != null ? candidate.Clone() : ApiConfig.Clone();
            SettingsStore hostSettings = Settings;
            return await Task.Run(async delegate
            {
                PackagingImageClient client = new PackagingImageClient();
                return await client.FetchModelsAsync(cfg, hostSettings, ct).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
        }

        public PackagingExportResult ExportFlatPackageNow()
        {
            if (_latestFlatRender == null)
            {
                RenderOfflineFlatPreview(true, true);
            }
            if (_latestFlatRender == null)
                throw new InvalidOperationException("尚未生成平面排版稿，请先同步刀线或刷新平面预览。");

            string conflictPolicy = Settings != null && !string.IsNullOrWhiteSpace(Settings.ConflictPolicy)
                ? Settings.ConflictPolicy
                : SettingsStore.ConflictAutoSuffix;
            PackagingExportResult res = PackagingArtworkRenderer.ExportFlatPackage(
                GetPackagingOutputRoot(),
                _dieline,
                _brief,
                _latestFlatRender,
                conflictPolicy);
            if (res != null && !string.IsNullOrWhiteSpace(res.OutputDirectory))
            {
                LastOutputDir = res.OutputDirectory;
                if (_selectedResult != null && _selectedResult.Mode == PackagingGenerationMode.FlatDielineArtwork)
                {
                    _selectedResult.FilePath = !string.IsNullOrWhiteSpace(res.PreviewPngPath) ? res.PreviewPngPath : res.CleanPngPath;
                    _selectedResult.CleanFilePath = res.CleanPngPath ?? "";
                    _selectedResult.SvgFilePath = res.SvgPath ?? "";
                }
                RecordRecentExportSafe(res);
            }
            StatusText = "已导出平面稿 PNG/SVG";
            RaiseSessionUpdated();
            return res;
        }

        public PackagingExportResult ExportCurrentPreviewNow()
        {
            if (_viewMode == PackagingGenerationMode.FlatDielineArtwork && _latestFlatRender != null)
                return ExportFlatPackageNow();

            PackagingDesignResult target = _selectedResult;
            if (target == null && _gallery.Count > 0)
                target = _gallery[0];
            if (target == null)
                throw new InvalidOperationException("当前暂无可导出的设计图。");

            string conflictPolicy = Settings != null && !string.IsNullOrWhiteSpace(Settings.ConflictPolicy)
                ? Settings.ConflictPolicy
                : SettingsStore.ConflictAutoSuffix;
            PackagingExportResult res = PackagingArtworkRenderer.ExportResultAsset(
                GetPackagingOutputRoot(),
                _dieline,
                _brief,
                target,
                conflictPolicy);
            if (res != null && !string.IsNullOrWhiteSpace(res.OutputDirectory))
            {
                LastOutputDir = res.OutputDirectory;
                if (!string.IsNullOrWhiteSpace(res.PreviewPngPath))
                    target.FilePath = res.PreviewPngPath;
                RecordRecentExportSafe(res);
            }
            StatusText = "已导出当前设计图";
            RaiseSessionUpdated();
            return res;
        }

        public string GetPackagingOutputRoot()
        {
            string baseRoot = !string.IsNullOrWhiteSpace(OutputRoot)
                ? OutputRoot.Trim()
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "提效工具箱输出");
            return Path.Combine(baseRoot, "包装设计");
        }

        public override bool CanAcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0 || IsBusy)
                return false;
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                if (string.IsNullOrWhiteSpace(p) || !File.Exists(p))
                    continue;
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext == ".json" || ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".webp")
                    return true;
            }
            return false;
        }

        public override void AcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return;

            RunOnUi(delegate
            {
                int addedImages = 0;
                bool loadedDieline = false;

                for (int i = 0; i < paths.Length; i++)
                {
                    string p = paths[i];
                    if (string.IsNullOrWhiteSpace(p) || !File.Exists(p))
                        continue;

                    string ext = Path.GetExtension(p).ToLowerInvariant();
                    if (ext == ".json")
                    {
                        if (LoadDielineFromJsonFile(p, true, false))
                            loadedDieline = true;
                    }
                    else if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".webp")
                    {
                        ReferenceImageRole guessed = GuessRoleFromFileName(Path.GetFileNameWithoutExtension(p));
                        try
                        {
                            AddReferenceImage(p, guessed);
                            addedImages++;
                        }
                        catch
                        {
                        }
                    }
                }

                if (addedImages > 0)
                {
                    if (HasDieline && _viewMode == PackagingGenerationMode.FlatDielineArtwork)
                        RenderOfflineFlatPreview(true, true);
                    NotifyToast("已添加 " + addedImages + " 张参考图片", ToastLevel.Success);
                }
                else if (!loadedDieline)
                {
                    NotifyToast("未找到可导入的图片（PNG/JPG/WEBP）或刀线 .json 文件。", ToastLevel.Warning);
                }
            });
        }

        public static ReferenceImageRole GuessRoleFromFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return ReferenceImageRole.ProductPhoto;
            string lower = name.ToLowerInvariant();
            if (lower.IndexOf("logo", StringComparison.Ordinal) >= 0
                || lower.IndexOf("商标", StringComparison.Ordinal) >= 0
                || lower.IndexOf("徽标", StringComparison.Ordinal) >= 0
                || lower.IndexOf("标志", StringComparison.Ordinal) >= 0)
            {
                return ReferenceImageRole.BrandLogo;
            }
            if (lower.IndexOf("style", StringComparison.Ordinal) >= 0
                || lower.IndexOf("mood", StringComparison.Ordinal) >= 0
                || lower.IndexOf("风格", StringComparison.Ordinal) >= 0
                || lower.IndexOf("参考", StringComparison.Ordinal) >= 0)
            {
                return ReferenceImageRole.StyleReference;
            }
            return ReferenceImageRole.ProductPhoto;
        }

        public override Dictionary<string, object> CaptureAsDefaults()
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            d["defaultCategory"] = _brief != null ? (_brief.CategoryKey ?? "earbuds") : "earbuds";
            d["defaultLayoutTemplate"] = _brief != null ? (_brief.LayoutTemplateKey ?? PackagingPresets.PromptDrivenKey) : PackagingPresets.PromptDrivenKey;
            d["defaultStyle"] = _brief != null ? (_brief.StyleKey ?? PackagingPresets.PromptDrivenKey) : PackagingPresets.PromptDrivenKey;
            d["defaultMode"] = (_brief != null && _brief.Mode == PackagingGenerationMode.Studio3DMockup) ? "3d" : "flat";
            d["defaultAspectRatio"] = _brief != null ? (_brief.AspectRatio ?? "1:1") : "1:1";
            d["defaultOutputSize"] = _brief != null ? (_brief.OutputSize ?? "1024x1024") : "1024x1024";
            d["defaultVariantCount"] = _brief != null ? _brief.GetClampedVariantCount() : 1;
            d["autoAttachDielineRef"] = _brief == null || _brief.AttachDielineBlueprintAsRef;
            d["showDielineOverlay"] = _showDielineOverlay;
            d["defaultCertifications"] = _brief != null && _brief.SelectedCertificationIds != null
                ? string.Join(",", _brief.SelectedCertificationIds.ToArray())
                : "ce,fcc,rohs,weee,bluetooth";
            d["defaultEnabledAgents"] = _brief != null && _brief.EnabledAgentKeys != null
                ? string.Join(",", _brief.EnabledAgentKeys.ToArray())
                : string.Join(",", PackagingDesignAgentKeys.AllKeys);
            return d;
        }

        public override void ApplyDefaults(Dictionary<string, object> defaults)
        {
            base.ApplyDefaults(defaults);
            ApplyDefaultsInternal(defaults);
            RaiseSessionUpdated();
        }

        private void ApplyDefaultsInternal(Dictionary<string, object> defaults)
        {
            if (defaults == null || _brief == null)
                return;

            string cat = GetDictString(defaults, "defaultCategory");
            if (!string.IsNullOrWhiteSpace(cat))
                _brief.ApplyCategoryPreset(PackagingPresets.GetCategory(cat), true);

            string layout = GetDictString(defaults, "defaultLayoutTemplate");
            if (!string.IsNullOrWhiteSpace(layout))
                _brief.LayoutTemplateKey = PackagingPresets.GetLayoutTemplate(layout).Key;

            string style = GetDictString(defaults, "defaultStyle");
            if (!string.IsNullOrWhiteSpace(style))
            {
                VisualStylePreset st = PackagingPresets.GetVisualStyle(style);
                if (PackagingPresets.IsPromptDriven(st.Key))
                    _brief.StyleKey = PackagingPresets.PromptDrivenKey;
                else
                    _brief.ApplyVisualStylePreset(st);
            }

            string mode = GetDictString(defaults, "defaultMode");
            if (string.Equals(mode, "3d", StringComparison.OrdinalIgnoreCase))
                _brief.Mode = PackagingGenerationMode.Studio3DMockup;
            else if (string.Equals(mode, "flat", StringComparison.OrdinalIgnoreCase))
                _brief.Mode = PackagingGenerationMode.FlatDielineArtwork;

            string certs = GetDictString(defaults, "defaultCertifications");
            if (certs != null)
                _brief.SetSelectedCertificationsFromCsv(certs);

            string agentsCsv = GetDictString(defaults, "defaultEnabledAgents");
            if (agentsCsv != null)
                _brief.SetEnabledAgentsFromCsv(agentsCsv);

            string ar = GetDictString(defaults, "defaultAspectRatio");
            if (!string.IsNullOrWhiteSpace(ar))
                _brief.AspectRatio = ar;

            string sz = GetDictString(defaults, "defaultOutputSize");
            if (!string.IsNullOrWhiteSpace(sz))
                _brief.OutputSize = sz;

            int vc;
            if (TryGetDictInt(defaults, "defaultVariantCount", out vc) && vc >= 1 && vc <= 4)
                _brief.VariantCount = vc;

            bool bv;
            if (TryGetDictBool(defaults, "autoAttachDielineRef", out bv))
                _brief.AttachDielineBlueprintAsRef = bv;
            if (TryGetDictBool(defaults, "showDielineOverlay", out bv))
            {
                _brief.ShowDielineOverlayInFlat = bv;
                _showDielineOverlay = bv;
            }
            if (TryGetDictBool(defaults, "includeComplianceIcons", out bv))
                _brief.IncludeComplianceIcons = bv;
        }

        public bool SaveCurrentAsPluginDefaults()
        {
            Dictionary<string, object> snapshot = CaptureAsDefaults();
            SettingsValidationResult val;
            if (HostV2 != null)
            {
                val = HostV2.SavePluginDefaults(PackagingDesignPlugin.PluginKeyName, snapshot);
            }
            else if (Settings != null)
            {
                Settings.TryUpdatePluginDefaults(
                    PackagingDesignPlugin.PluginKeyName,
                    snapshot,
                    _plugin != null ? (Func<Dictionary<string, object>, SettingsValidationResult>)_plugin.ValidateDefaults : null,
                    out val,
                    true);
            }
            else
            {
                val = _plugin != null ? _plugin.ValidateDefaults(snapshot) : SettingsValidationResult.Valid();
            }

            if (val != null && !val.IsValid)
            {
                NotifyToast(val.FirstError, ToastLevel.Error);
                return false;
            }

            NotifyToast("已将当前设计参数设为新建任务默认（不影响已打开标签）", ToastLevel.Success);
            return true;
        }

        public override ToolPrefillResult ApplyPrefill(ToolPrefillPayload payload)
        {
            if (payload == null)
                return ToolPrefillResult.Ok("");

            if (payload.Parameters != null)
                ApplyConfigureParameters(payload.Parameters);
            if (payload.AttachedFiles != null && payload.AttachedFiles.Length > 0)
                AcceptFiles(payload.AttachedFiles);
            RaiseSessionUpdated();
            return ToolPrefillResult.Ok("已应用包装设计预填参数。");
        }

        public void ApplyConfigureParameters(Dictionary<string, object> args)
        {
            if (args == null)
                return;

            string cat = GetDictString(args, "category", "categoryKey", "productCategory");
            if (!string.IsNullOrWhiteSpace(cat))
            {
                ProductCategoryPreset preset = PackagingPresets.GetCategory(cat);
                bool hasExplicitName = !string.IsNullOrWhiteSpace(GetDictString(args, "productName", "name"));
                bool currentIsSampleOrBlank = IsSampleOrBlankProductName(_brief.ProductName);
                _brief.ApplyCategoryPreset(preset, !hasExplicitName && currentIsSampleOrBlank);
            }

            string layout = GetDictString(args, "layout_template", "layoutTemplate", "layoutTemplateKey", "layout");
            if (!string.IsNullOrWhiteSpace(layout))
                _brief.ApplyLayoutTemplatePreset(PackagingPresets.GetLayoutTemplate(layout), false);

            string style = GetDictString(args, "style", "styleKey", "visualStyle");
            if (!string.IsNullOrWhiteSpace(style))
            {
                VisualStylePreset st = PackagingPresets.GetVisualStyle(style);
                if (PackagingPresets.IsPromptDriven(st.Key))
                    _brief.StyleKey = PackagingPresets.PromptDrivenKey;
                else
                    _brief.ApplyVisualStylePreset(st);
            }

            string certPreset = GetDictString(args, "certificationPreset", "certPreset");
            if (!string.IsNullOrWhiteSpace(certPreset))
            {
                CertificationPreset cp = PackagingCertIcons.FindPreset(certPreset);
                if (cp != null)
                    _brief.SetSelectedCertifications(cp.IconIds);
            }

            object certsObj = FindDictValue(args, "certifications", "certificationIds", "selectedCertificationIds", "certs");
            if (certsObj != null)
            {
                string certStr = certsObj as string;
                if (certStr != null)
                {
                    _brief.SetSelectedCertificationsFromCsv(certStr);
                }
                else
                {
                    IEnumerable en = certsObj as IEnumerable;
                    if (en != null)
                    {
                        List<string> ids = new List<string>();
                        foreach (object item in en)
                        {
                            if (item == null) continue;
                            string s = Convert.ToString(item, CultureInfo.InvariantCulture);
                            if (!string.IsNullOrWhiteSpace(s))
                                ids.Add(s.Trim());
                        }
                        _brief.SetSelectedCertifications(ids);
                    }
                }
            }

            object agentsObj = FindDictValue(args, "enabledAgents", "enabled_agents", "designAgents", "agents");
            if (agentsObj != null)
            {
                string agentStr = agentsObj as string;
                if (agentStr != null)
                {
                    _brief.SetEnabledAgentsFromCsv(agentStr);
                }
                else
                {
                    IEnumerable en = agentsObj as IEnumerable;
                    if (en != null)
                    {
                        List<string> keys = new List<string>();
                        foreach (object item in en)
                        {
                            if (item == null) continue;
                            string s = Convert.ToString(item, CultureInfo.InvariantCulture);
                            if (!string.IsNullOrWhiteSpace(s))
                                keys.Add(s.Trim());
                        }
                        _brief.SetEnabledAgents(keys);
                    }
                }
            }

            string productName = GetDictString(args, "productName", "name");
            if (productName != null) _brief.ProductName = productName.Trim();

            string modelCode = GetDictString(args, "modelCode", "model");
            if (modelCode != null) _brief.ModelCode = modelCode.Trim();

            string brandName = GetDictString(args, "brandName", "brand");
            if (brandName != null) _brief.BrandName = brandName.Trim();

            string tagline = GetDictString(args, "tagline", "slogan", "subtitle");
            if (tagline != null) _brief.Tagline = tagline.Trim();

            string sellingPoints = GetDictString(args, "sellingPoints", "features", "highlights");
            if (sellingPoints != null) _brief.SellingPoints = sellingPoints.Trim();

            string specSummary = GetDictString(args, "specSummary", "specs", "specification");
            if (specSummary != null) _brief.SpecSummary = specSummary.Trim();

            string primaryHex = GetDictString(args, "primaryColorHex", "primaryColor");
            if (primaryHex != null) _brief.PrimaryColorHex = primaryHex.Trim();

            string accentHex = GetDictString(args, "accentColorHex", "accentColor");
            if (accentHex != null) _brief.AccentColorHex = accentHex.Trim();

            string textureMode = GetDictString(args, "textureMode", "texture_mode", "texture");
            if (!string.IsNullOrWhiteSpace(textureMode))
                _brief.TextureMode = NormalizeTextureMode(textureMode);

            string layoutDirection = GetDictString(args, "layoutDirection", "layout_direction", "direction");
            if (!string.IsNullOrWhiteSpace(layoutDirection))
                _brief.LayoutDirection = NormalizeLayoutDirection(layoutDirection);

            bool briefConfirmed;
            if (TryGetDictBool(args, "briefConfirmed", out briefConfirmed)
                || TryGetDictBool(args, "brief_confirmed", out briefConfirmed)
                || TryGetDictBool(args, "briefConfirmedByUser", out briefConfirmed))
            {
                _brief.BriefConfirmedByUser = briefConfirmed;
            }

            string targetMarket = GetDictString(args, "targetMarket", "target_market", "market");
            if (targetMarket != null) _brief.TargetMarket = targetMarket.Trim();

            string retouchStyle = GetDictString(args, "productRetouchStyle", "retouchStyle", "retouch_style");
            if (!string.IsNullOrWhiteSpace(retouchStyle)) _brief.ProductRetouchStyle = retouchStyle.Trim();

            bool optBool;
            if (TryGetDictBool(args, "reserveCleanZonesForVectorCurves", out optBool))
                _brief.ReserveCleanZonesForVectorCurves = optBool;
            if (TryGetDictBool(args, "overlayTypographyOnHeroBitmap", out optBool))
                _brief.OverlayTypographyOnHeroBitmap = optBool;
            if (TryGetDictBool(args, "enableVectorCurveExport", out optBool))
                _brief.EnableVectorCurveExport = optBool;
            if (TryGetDictBool(args, "embedHighResBitmapInSvg", out optBool))
                _brief.EmbedHighResBitmapInSvg = optBool;
            if (TryGetDictBool(args, "includeBarcode", out optBool))
                _brief.IncludeBarcode = optBool;
            if (TryGetDictBool(args, "enableMotifVectorization", out optBool))
                _brief.EnableMotifVectorization = optBool;

            string angle = GetDictString(args, "angle", "angleKey", "renderAngle");
            if (!string.IsNullOrWhiteSpace(angle))
                _brief.AngleKey = PackagingPresets.GetRenderAngle(angle).Key;

            string mode = GetDictString(args, "mode", "generationMode");
            if (!string.IsNullOrWhiteSpace(mode))
            {
                string m = mode.Trim().ToLowerInvariant();
                if (m == "flat" || m == "2d" || m == "flatdielineartwork" || m.IndexOf("平面", StringComparison.Ordinal) >= 0)
                    _brief.Mode = PackagingGenerationMode.FlatDielineArtwork;
                else if (m == "3d" || m == "mockup" || m == "studio3dmockup" || m.IndexOf("立体", StringComparison.Ordinal) >= 0)
                    _brief.Mode = PackagingGenerationMode.Studio3DMockup;
            }

            string ar = GetDictString(args, "aspectRatio");
            if (!string.IsNullOrWhiteSpace(ar)) _brief.AspectRatio = ar.Trim();

            string sz = GetDictString(args, "outputSize", "size", "resolution");
            if (!string.IsNullOrWhiteSpace(sz)) _brief.OutputSize = sz.Trim();

            int vc;
            if (TryGetDictInt(args, "variantCount", out vc) && vc >= 1 && vc <= 4)
                _brief.VariantCount = vc;

            string customPrompt = GetDictString(args, "customPrompt", "prompt", "designPrompt");
            bool clearCustomPrompt = false;
            TryGetDictBool(args, "clearCustomPrompt", out clearCustomPrompt);
            if (clearCustomPrompt)
                _brief.CustomPrompt = "";
            else if (!string.IsNullOrWhiteSpace(customPrompt))
                _brief.CustomPrompt = customPrompt.Trim();

            bool bv;
            if (TryGetDictBool(args, "includeComplianceIcons", out bv))
                _brief.IncludeComplianceIcons = bv;
            if (TryGetDictBool(args, "attachDielineBlueprintAsRef", out bv))
                _brief.AttachDielineBlueprintAsRef = bv;
            if (TryGetDictBool(args, "showDielineOverlay", out bv))
            {
                _brief.ShowDielineOverlayInFlat = bv;
                _showDielineOverlay = bv;
            }

            string logoPath = GetDictString(args, "logoPath", "brandLogoPath");
            if (!string.IsNullOrWhiteSpace(logoPath) && File.Exists(logoPath))
            {
                try { AddReferenceImage(logoPath, ReferenceImageRole.BrandLogo); }
                catch { }
            }
            string stylePath = GetDictString(args, "styleRefPath", "styleReferencePath");
            if (!string.IsNullOrWhiteSpace(stylePath) && File.Exists(stylePath))
            {
                try { AddReferenceImage(stylePath, ReferenceImageRole.StyleReference); }
                catch { }
            }
            string prodPath = GetDictString(args, "productPhotoPath", "productImagePath");
            if (!string.IsNullOrWhiteSpace(prodPath) && File.Exists(prodPath))
            {
                try { AddReferenceImage(prodPath, ReferenceImageRole.ProductPhoto); }
                catch { }
            }

            _flatRenderMatchesCurrentConfig = false;
            _isDirty = true;
            UpdateSubtitleAndStatus();
            RaiseSessionUpdated();
        }

        public override TaskStateSnapshot GetSnapshot()
        {
            TaskStateSnapshot snap = base.GetSnapshot();
            snap.CustomData["hasDieline"] = HasDieline;
            snap.CustomData["dielineBadge"] = FormatDielineBadgeText();
            if (HasDieline)
            {
                snap.CustomData["boxCode"] = _dieline.BoxCode ?? "";
                snap.CustomData["boxName"] = _dieline.BoxName ?? "";
                snap.CustomData["lengthMm"] = _dieline.LengthMm;
                snap.CustomData["widthMm"] = _dieline.WidthMm;
                snap.CustomData["heightMm"] = _dieline.HeightMm;
                snap.CustomData["flatWidthMm"] = _dieline.FlatWidthMm;
                snap.CustomData["flatHeightMm"] = _dieline.FlatHeightMm;
            }
            if (_brief != null)
            {
                snap.CustomData["category"] = _brief.CategoryKey ?? "";
                snap.CustomData["productName"] = _brief.ProductName ?? "";
                snap.CustomData["brandName"] = _brief.BrandName ?? "";
                snap.CustomData["layoutTemplate"] = _brief.LayoutTemplateKey ?? PackagingPresets.PromptDrivenKey;
                snap.CustomData["style"] = _brief.StyleKey ?? PackagingPresets.PromptDrivenKey;
                snap.CustomData["textureMode"] = _brief.TextureMode ?? "auto";
                snap.CustomData["layoutDirection"] = _brief.LayoutDirection ?? "auto";
                snap.CustomData["briefConfirmedByUser"] = _brief.BriefConfirmedByUser;
                snap.CustomData["certifications"] = _brief.GetEffectiveCertificationIds();
                snap.CustomData["enabledAgents"] = new List<string>(_brief.EnabledAgentKeys);
                snap.CustomData["mode"] = _brief.Mode.ToString();
            }
            snap.CustomData["viewMode"] = _viewMode.ToString();
            snap.CustomData["referenceImageCount"] = _referenceImages.Count;
            snap.CustomData["has_product_photo"] = HasReferenceRole(ReferenceImageRole.ProductPhoto);
            snap.CustomData["has_brand_logo"] = HasReferenceRole(ReferenceImageRole.BrandLogo);
            snap.CustomData["galleryCount"] = _gallery.Count;
            snap.CustomData["subBoxCount"] = GetSubBoxCount();
            snap.CustomData["hasEffectiveApiKey"] = HasEffectiveApiKey();
            snap.CustomData["image_api_ready"] = HasEffectiveApiKey();
            snap.CustomData["apiProvider"] = ApiConfig.ProviderPreset ?? "";
            snap.CustomData["apiModel"] = ApiConfig.Model ?? "";
            snap.CustomData["image_model"] = string.IsNullOrWhiteSpace(ApiConfig.Model) ? PackagingApiConfigStore.DefaultImageModel : ApiConfig.Model.Trim();
            snap.CustomData["pipelineStage"] = _pipelineStage.ToString();
            snap.CustomData["pipelineStageLabel"] = PipelineStageLabel;
            snap.CustomData["hasRetouchedProduct"] = HasRetouchedProduct;
            snap.CustomData["hasGeneratedFlatBitmap"] = HasGeneratedFlatBitmap;
            snap.CustomData["hasCurvedSvgOutput"] = HasCurvedSvgOutput;
            snap.CustomData["outlinedCurveCount"] = LastOutlinedCurveCount;
            snap.CustomData["vectorizedMotifCount"] = LastVectorizedMotifCount;
            snap.CustomData["lastCurvedSvgPath"] = LastCurvedSvgPath ?? "";
            return snap;
        }

        public override void OnActivated()
        {
            base.OnActivated();
            if (!HasDieline)
            {
                TrySyncActiveDieline(true, true);
            }
            if (_view != null)
            {
                _view.SyncHostAiActivityOnActivated();
            }
        }

        public override void CancelWork()
        {
            CancellationTokenSource cts = _activeCts;
            if (cts != null)
            {
                try { cts.Cancel(); }
                catch { }
            }
            base.CancelWork();
        }

        protected override void DisposeManaged()
        {
            CancelWork();
            if (_subscribedSettings != null)
            {
                _subscribedSettings.Changed -= OnHostSettingsChanged;
                _subscribedSettings = null;
            }
            if (_view != null)
            {
                _view.DetachFromSession();
                _view = null;
            }
        }

        public void NotifyToast(string message, ToastLevel level)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;
            if (HostV2 != null)
            {
                string lv = "info";
                if (level == ToastLevel.Success) lv = "success";
                else if (level == ToastLevel.Warning) lv = "warning";
                else if (level == ToastLevel.Error) lv = "error";
                HostV2.ShowToast(message, lv);
            }
            else if (Host != null)
            {
                Host.NotifyStatus(message);
            }
        }

        public void OpenFolderPath(string path)
        {
            string target = !string.IsNullOrWhiteSpace(path) ? path : (!string.IsNullOrWhiteSpace(LastOutputDir) ? LastOutputDir : GetPackagingOutputRoot());
            try
            {
                if (!Directory.Exists(target) && !File.Exists(target))
                    Directory.CreateDirectory(target);
                if (Host != null)
                    Host.OpenPath(target);
            }
            catch (Exception ex)
            {
                NotifyToast("无法打开目录：" + ex.Message, ToastLevel.Error);
            }
        }

        public void RunOnUi(Action action)
        {
            if (action == null)
                return;
            Dispatcher d = (_view != null ? _view.Dispatcher : null)
                ?? (Host != null && Host.OwnerWindow != null ? Host.OwnerWindow.Dispatcher : null)
                ?? (Application.Current != null ? Application.Current.Dispatcher : null);
            if (d == null || d.CheckAccess())
                action();
            else
                d.BeginInvoke(action);
        }

        private void UpdateSubtitleAndStatus()
        {
            List<string> parts = new List<string>();
            if (HasDieline)
                parts.Add(_dieline.BoxCode ?? "刀线");
            if (_brief != null)
            {
                ProductCategoryPreset cat = PackagingPresets.GetCategory(_brief.CategoryKey);
                if (cat != null && !string.IsNullOrWhiteSpace(cat.ShortChipLabel))
                    parts.Add(cat.ShortChipLabel);
                if (!string.IsNullOrWhiteSpace(_brief.ProductName))
                    parts.Add(_brief.ProductName.Length > 14 ? (_brief.ProductName.Substring(0, 14) + "…") : _brief.ProductName);
            }
            Subtitle = string.Join(" · ", parts.ToArray());
        }

        private void TrimGallery()
        {
            const int maxItems = 24;
            while (_gallery.Count > maxItems)
                _gallery.RemoveAt(_gallery.Count - 1);
        }

        private void RecordRecentTaskSafe(PackagingDesignResult rec)
        {
            if (HostV2 == null || rec == null)
                return;
            try
            {
                RecentTaskRecord r = new RecentTaskRecord();
                r.TaskId = TaskId;
                r.PluginKey = PackagingDesignPlugin.PluginKeyName;
                r.PluginName = "包装设计";
                r.IconGeoKey = "IconGeoPackDesign";
                r.Title = !string.IsNullOrWhiteSpace(_brief.ProductName) ? _brief.ProductName : "包装平面设计";
                r.Subtitle = rec.ModeDisplayName + (HasDieline ? (" · " + FormatDielineBadgeText()) : "");
                r.OutputDir = LastOutputDir ?? "";
                if (!string.IsNullOrWhiteSpace(rec.FilePath))
                    r.FilePaths.Add(rec.FilePath);
                HostV2.RecordRecentTask(r);
            }
            catch
            {
            }
        }

        private void RecordRecentExportSafe(PackagingExportResult res)
        {
            if (HostV2 == null || res == null)
                return;
            try
            {
                RecentTaskRecord r = new RecentTaskRecord();
                r.TaskId = TaskId;
                r.PluginKey = PackagingDesignPlugin.PluginKeyName;
                r.PluginName = "包装设计";
                r.IconGeoKey = "IconGeoPackDesign";
                r.Title = !string.IsNullOrWhiteSpace(_brief.ProductName) ? _brief.ProductName : "包装设计导出";
                r.Subtitle = res.Summary ?? FormatDielineBadgeText();
                r.OutputDir = res.OutputDirectory ?? "";
                if (res.WrittenFiles != null)
                {
                    for (int i = 0; i < res.WrittenFiles.Count && i < 5; i++)
                        r.FilePaths.Add(res.WrittenFiles[i]);
                }
                HostV2.RecordRecentTask(r);
            }
            catch
            {
            }
        }

        private void RaiseSessionUpdated()
        {
            Action handler = SessionUpdated;
            if (handler != null)
            {
                try { handler(); }
                catch { }
            }
            RaiseStateChanged();
        }

        private static bool IsSampleOrBlankProductName(string productName)
        {
            if (string.IsNullOrWhiteSpace(productName))
                return true;
            string cur = productName.Trim();
            for (int i = 0; i < PackagingPresets.Categories.Length; i++)
            {
                if (string.Equals(cur, PackagingPresets.Categories[i].DefaultProductName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static object FindDictValue(Dictionary<string, object> dict, params string[] keys)
        {
            if (dict == null || keys == null)
                return null;
            for (int i = 0; i < keys.Length; i++)
            {
                string k = keys[i];
                object val;
                if (dict.TryGetValue(k, out val) && val != null)
                    return val;
                foreach (KeyValuePair<string, object> kv in dict)
                {
                    if (string.Equals(kv.Key, k, StringComparison.OrdinalIgnoreCase) && kv.Value != null)
                        return kv.Value;
                }
            }
            return null;
        }

        private static string GetDictString(Dictionary<string, object> dict, params string[] keys)
        {
            object val = FindDictValue(dict, keys);
            if (val == null)
                return null;
            return Convert.ToString(val, CultureInfo.InvariantCulture);
        }

        private static bool TryGetDictInt(Dictionary<string, object> dict, string key, out int value)
        {
            value = 0;
            string s = GetDictString(dict, key);
            if (string.IsNullOrWhiteSpace(s))
                return false;
            return int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryGetDictBool(Dictionary<string, object> dict, string key, out bool value)
        {
            value = false;
            if (dict == null)
                return false;
            foreach (KeyValuePair<string, object> kv in dict)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase) && kv.Value != null)
                    return OutputPathGuard.TryConvertBool(kv.Value, out value);
            }
            return false;
        }
    }
}
