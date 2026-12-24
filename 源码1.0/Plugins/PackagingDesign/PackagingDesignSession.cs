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
        private byte[] _activeAiFlatBytes;
        private PackagingDesignResult _selectedResult;
        private double _zoom = 1.0;
        private Vector _pan = new Vector(0, 0);

        private CancellationTokenSource _activeCts;
        private bool _isGenerating;
        private string _busyMessage = "";

        public event Action SessionUpdated;

        public PackagingDesignSession(ToolTaskContext context, PackagingDesignPlugin plugin)
            : base(
                context,
                !string.IsNullOrWhiteSpace(context != null ? context.Title : null)
                    ? context.Title
                    : (context != null ? context.MakeTabTitle("包装设计") : "包装设计"),
                PackagingDesignPlugin.HelpTopicOverviewId)
        {
            _plugin = plugin;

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
            get { return _isGenerating || base.IsBusy; }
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
            NotifyToast("请在主程序「设置 → AI → 生图 API」中配置生图密钥与模型。", ToastLevel.Info);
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
            return PackagingImageClient.EvaluateDesignClarifications(_brief, _dieline, _referenceImages);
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
            List<ReferenceImageItem> list = new List<ReferenceImageItem>();
            for (int i = 0; i < _referenceImages.Count; i++)
                list.Add(_referenceImages[i].Clone());

            if (_brief != null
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
            _activeAiFlatBytes = null;
            _viewMode = PackagingGenerationMode.FlatDielineArtwork;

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
            _busyMessage = "4 位 AI 设计师协同绘制中…";
            RunState = TaskRunState.Running;
            StatusText = _busyMessage;
            RaiseSessionUpdated();

            try
            {
                PackagingBrief briefSnapshot = _brief.Clone();
                DielineDesignSnapshot dielineSnapshot = _dieline;
                List<ReferenceImageItem> refsSnapshot = BuildEffectiveRequestReferences();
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
                            FlatArtworkRenderResult comp = PackagingArtworkRenderer.CompositeAiArtworkOnDieline(
                                dielineSnapshot,
                                img.Bytes,
                                _showDielineOverlay,
                                2200);
                            if (comp != null)
                            {
                                _latestFlatRender = comp;
                                _activeAiFlatBytes = img.Bytes;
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
                                    LastOutputDir = expFlat.OutputDirectory ?? "";
                                }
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
                _brief.ApplyCategoryPreset(preset, !hasExplicitName);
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
            if (customPrompt != null) _brief.CustomPrompt = customPrompt.Trim();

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
                snap.CustomData["certifications"] = _brief.GetEffectiveCertificationIds();
                snap.CustomData["mode"] = _brief.Mode.ToString();
            }
            snap.CustomData["viewMode"] = _viewMode.ToString();
            snap.CustomData["referenceImageCount"] = _referenceImages.Count;
            snap.CustomData["galleryCount"] = _gallery.Count;
            snap.CustomData["hasEffectiveApiKey"] = HasEffectiveApiKey();
            snap.CustomData["apiProvider"] = ApiConfig.ProviderPreset ?? "";
            snap.CustomData["apiModel"] = ApiConfig.Model ?? "";
            return snap;
        }

        public override void OnActivated()
        {
            base.OnActivated();
            if (!HasDieline)
            {
                TrySyncActiveDieline(true, true);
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
