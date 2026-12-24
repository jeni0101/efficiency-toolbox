using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Toolbox.Core;
using Forms = System.Windows.Forms;

namespace Toolbox.PackagingDesign
{
    /// <summary>
    /// 「包装设计」外部插件主视图（加载嵌入资源 PackagingDesignView.xaml）。
    /// 集成了自由提示词主导工作流、16 枚标准矢量认证图标图库、60fps 多光标协同绘制画板、
    /// 以及中转站优先（默认 gpt-image-2.6）自定义生图模型面板。
    /// </summary>
    public sealed class PackagingDesignView : UserControl
    {
        private const double NarrowBreakpoint = 840.0;

        private readonly PackagingDesignSession _session;
        private readonly UserControl _root;
        private readonly InlineBanner _banner;
        private readonly PackagingCollabCanvas _collabCanvas;

        private readonly Dictionary<string, Button> _categoryChipBtns = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Button> _layoutTemplateBtns = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Button> _certTileBtns = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);

        // Layout & drawer controls
        private ColumnDefinition _rightPanelCol;
        private Border _rightPanel;
        private Border _drawerBackdrop;
        private Button _toggleParamsBtn;
        private Button _closeDrawerBtn;

        // Top toolbar controls
        private Button _dielineBadgeBtn;
        private TextBlock _dielineBadgeText;
        private Button _syncDielineBtn;
        private Button _importDielineJsonBtn;
        private RadioButton _viewModeFlatBtn;
        private RadioButton _viewMode3DBtn;
        private StackPanel _showDielineHost;
        private CheckBox _showDielineToggle;
        private Button _replayCollabBtn;
        private Border _bannerHost;

        // Preview canvas controls
        private Border _previewViewport;
        private Canvas _artworkCanvas;
        private Border _artworkFrame;
        private Image _previewImage;
        private Grid _collabOverlayHost;
        private Border _emptyStatePanel;
        private TextBlock _emptyStateTitle;
        private TextBlock _emptyStateSubtitle;
        private Button _emptySyncBtn;
        private Button _emptyQuickFlatBtn;
        private Border _dropOverlay;

        // Bottom strip controls
        private Button _zoomOutBtn;
        private Button _zoomResetBtn;
        private TextBlock _zoomLabel;
        private Button _zoomInBtn;
        private Button _fitBtn;
        private TextBlock _canvasMetaText;
        private Button _exportFlatBtn;
        private Button _exportCurrentBtn;
        private Button _openOutputDirBtn;
        private TextBlock _galleryCountText;
        private StackPanel _galleryStripPanel;
        private TextBlock _galleryEmptyText;

        // Right 3-tab navigation (API settings live in unified 设置 → AI → 生图 API)
        private RadioButton _tabContent;
        private RadioButton _tabRefs;
        private RadioButton _tabGenerate;
        private StackPanel _panelContent;
        private StackPanel _panelRefs;
        private StackPanel _panelGenerate;
        private ScrollViewer _paramsScroll;

        // Tab 1: Content (Prompt-first + Cert Library + Optional Layout/Style Inspiration)
        private TextBox _briefPromptBox;
        private Button _clearBriefPromptBtn;
        private Border _clarificationHintCard;
        private TextBlock _clarificationHintTitle;
        private TextBlock _clarificationHintDetail;
        private WrapPanel _promptInspirationChipsPanel;
        private Button _fillCategorySampleBtn;
        private WrapPanel _categoryChipsPanel;
        private TextBox _productNameBox;
        private TextBox _modelCodeBox;
        private TextBox _brandNameBox;
        private TextBox _taglineBox;
        private TextBox _sellingPointsBox;
        private TextBox _specSummaryBox;
        private TextBlock _certSelectedCountText;
        private Button _clearCertsBtn;
        private WrapPanel _certPresetChipsPanel;
        private WrapPanel _certIconsGridPanel;
        private TextBlock _certSummaryText;
        private WrapPanel _layoutTemplateChipsPanel;
        private TextBlock _layoutTemplateDescText;
        private ComboBox _visualStyleCombo;
        private TextBlock _visualStyleDescText;
        private Button _clearColorsBtn;
        private WrapPanel _colorSwatchesPanel;
        private Border _primaryColorPreview;
        private TextBox _primaryColorBox;
        private Border _accentColorPreview;
        private TextBox _accentColorBox;
        private Button _refreshFlatPreviewBtn;
        private Button _saveDefaultsBtn;

        // Tab 2: References
        private CheckBox _attachDielineRefToggle;
        private Image _dielineBlueprintThumb;
        private TextBlock _dielineRefTitle;
        private TextBlock _dielineRefMeta;
        private Button _refSyncDielineBtn;
        private Border _productPhotoDropCard;
        private TextBlock _productPhotoCountText;
        private Button _addProductPhotoBtn;
        private StackPanel _productPhotoListPanel;
        private Border _logoDropCard;
        private TextBlock _logoCountText;
        private Button _addLogoBtn;
        private StackPanel _logoListPanel;
        private Border _styleRefDropCard;
        private TextBlock _styleRefCountText;
        private Button _addStyleRefBtn;
        private StackPanel _styleRefListPanel;
        private Button _clearAllRefsBtn;

        // Tab 3: Generate
        private Border _apiStatusBanner;
        private Border _genApiStatusIcon;
        private TextBlock _genApiStatusTitle;
        private TextBlock _genApiStatusDetail;
        private Button _openImageApiSettingsBtn;
        private RadioButton _genModeFlatBtn;
        private RadioButton _genMode3DBtn;
        private StackPanel _angleSection;
        private ComboBox _renderAngleCombo;
        private ComboBox _aspectRatioCombo;
        private ComboBox _outputSizeCombo;
        private RadioButton _variant1Btn;
        private RadioButton _variant2Btn;
        private RadioButton _variant3Btn;
        private RadioButton _variant4Btn;
        private Button _autoBuildPromptBtn;
        private TextBox _promptPreviewBox;

        // Pinned footer
        private Button _outputDirCompactBtn;
        private TextBlock _outputDirLabel;
        private TextBlock _footerSummaryText;
        private Button _generatePrimaryBtn;
        private ContentControl _generatePrimaryIcon;
        private TextBlock _generatePrimaryLabel;

        // Instance-scoped interaction state
        private bool _syncingUi;
        private bool _detached;
        private bool _narrowMode;
        private bool _isDraggingCanvas;
        private Point _dragAnchor;
        private bool _userEditedCompiledPrompt;
        private string _compiledPromptOverride = "";
        private BitmapSource _currentCanvasBitmap;
        private byte[] _lastDecodedCanvasBytes;
        private byte[] _lastDecodedBlueprintBytes;
        private Rect _lastArtboardViewportRect = Rect.Empty;

        public PackagingDesignSession Session { get { return _session; } }
        public PackagingCollabCanvas CollabCanvas { get { return _collabCanvas; } }

        public PackagingDesignView(PackagingDesignSession session)
        {
            if (session == null)
                throw new ArgumentNullException("session");
            _session = session;

            UiTheme.EnsureLoaded();
            using (Stream stream = typeof(PackagingDesignView).Assembly.GetManifestResourceStream("PackagingDesignView.xaml"))
            {
                if (stream == null)
                    throw new InvalidOperationException("缺少嵌入资源 PackagingDesignView.xaml");
                _root = (UserControl)XamlReader.Load(stream);
            }
            UiTheme.ApplyTypographyToElement(_root);
            Content = _root;

            _banner = new InlineBanner();
            _collabCanvas = new PackagingCollabCanvas();
            SyncReduceMotionToCollabCanvas();

            ResolveElements();
            ConfigureIcons();
            PopulateStaticControls();
            WireEvents();

            UiTheme.ThemeChanged += OnThemeChanged;
            _session.SessionUpdated += OnSessionUpdated;

            SyncAllFromSession(true);
            UpdateResponsiveLayout();
        }

        /// <summary>
        /// 供自动化测试与视觉截图审查调用的确定性协同画板推进入口：
        /// 在当前画板上启动多光标协同绘制并步进至指定秒数（例如 0.85s）。
        /// </summary>
        public void StartCollabDemoForAudit(double stepSeconds, bool liveAiMode = false)
        {
            if (_detached || _collabCanvas == null)
                return;

            SyncReduceMotionToCollabCanvas();
            _collabCanvas.SetReduceMotion(false);
            LayoutCanvasArtwork();

            Rect artRect = ResolveArtboardViewportRect();
            _collabCanvas.SetArtboardViewportRect(artRect);
            Rect normRect = ComputeCurrentNormalizedDielineRect();
            string title = _session.GetActiveDesignTitleForCollab();
            List<string> certCodes = _session.GetActiveCertificationCodes();

            if (liveAiMode)
            {
                _collabCanvas.StartLiveAiMode(_session.Dieline, normRect, title, certCodes, delegate { _collabCanvas.StopImmediate(); });
            }
            else
            {
                _collabCanvas.PlayDesignShowcase(_session.Dieline, normRect, title, certCodes, null, null);
            }

            _collabCanvas.StepForAudit(stepSeconds);
        }

        public void SelectRightTabForAudit(string tabKey)
        {
            if (string.IsNullOrWhiteSpace(tabKey))
                return;
            SwitchRightTab(tabKey.Trim().ToLowerInvariant());
        }

        private T Find<T>(string name) where T : class
        {
            return _root.FindName(name) as T;
        }

        private void ResolveElements()
        {
            _rightPanelCol = Find<ColumnDefinition>("RightPanelCol");
            _rightPanel = Find<Border>("RightPanel");
            _drawerBackdrop = Find<Border>("DrawerBackdrop");
            _toggleParamsBtn = Find<Button>("ToggleParamsBtn");
            _closeDrawerBtn = Find<Button>("CloseDrawerBtn");

            _dielineBadgeBtn = Find<Button>("DielineBadgeBtn");
            _dielineBadgeText = Find<TextBlock>("DielineBadgeText");
            _syncDielineBtn = Find<Button>("SyncDielineBtn");
            _importDielineJsonBtn = Find<Button>("ImportDielineJsonBtn");
            _viewModeFlatBtn = Find<RadioButton>("ViewModeFlatBtn");
            _viewMode3DBtn = Find<RadioButton>("ViewMode3DBtn");
            _showDielineHost = Find<StackPanel>("ShowDielineHost");
            _showDielineToggle = Find<CheckBox>("ShowDielineToggle");
            _replayCollabBtn = Find<Button>("ReplayCollabBtn");
            _bannerHost = Find<Border>("BannerHost");
            if (_bannerHost != null) _bannerHost.Child = _banner;

            _previewViewport = Find<Border>("PreviewViewport");
            _artworkCanvas = Find<Canvas>("ArtworkCanvas");
            _artworkFrame = Find<Border>("ArtworkFrame");
            _previewImage = Find<Image>("PreviewImage");
            _collabOverlayHost = Find<Grid>("CollabOverlayHost");
            if (_collabOverlayHost != null)
            {
                _collabCanvas.HorizontalAlignment = HorizontalAlignment.Stretch;
                _collabCanvas.VerticalAlignment = VerticalAlignment.Stretch;
                _collabOverlayHost.Children.Add(_collabCanvas);
            }
            _emptyStatePanel = Find<Border>("EmptyStatePanel");
            _emptyStateTitle = Find<TextBlock>("EmptyStateTitle");
            _emptyStateSubtitle = Find<TextBlock>("EmptyStateSubtitle");
            _emptySyncBtn = Find<Button>("EmptySyncBtn");
            _emptyQuickFlatBtn = Find<Button>("EmptyQuickFlatBtn");
            _dropOverlay = Find<Border>("DropOverlay");

            _zoomOutBtn = Find<Button>("ZoomOutBtn");
            _zoomResetBtn = Find<Button>("ZoomResetBtn");
            _zoomLabel = Find<TextBlock>("ZoomLabel");
            _zoomInBtn = Find<Button>("ZoomInBtn");
            _fitBtn = Find<Button>("FitBtn");
            _canvasMetaText = Find<TextBlock>("CanvasMetaText");
            _exportFlatBtn = Find<Button>("ExportFlatBtn");
            _exportCurrentBtn = Find<Button>("ExportCurrentBtn");
            _openOutputDirBtn = Find<Button>("OpenOutputDirBtn");
            _galleryCountText = Find<TextBlock>("GalleryCountText");
            _galleryStripPanel = Find<StackPanel>("GalleryStripPanel");
            _galleryEmptyText = Find<TextBlock>("GalleryEmptyText");

            _tabContent = Find<RadioButton>("TabContent");
            _tabRefs = Find<RadioButton>("TabRefs");
            _tabGenerate = Find<RadioButton>("TabGenerate");
            _panelContent = Find<StackPanel>("PanelContent");
            _panelRefs = Find<StackPanel>("PanelRefs");
            _panelGenerate = Find<StackPanel>("PanelGenerate");
            _paramsScroll = Find<ScrollViewer>("ParamsScroll");

            _briefPromptBox = Find<TextBox>("BriefPromptBox");
            _clearBriefPromptBtn = Find<Button>("ClearBriefPromptBtn");
            _clarificationHintCard = Find<Border>("ClarificationHintCard");
            _clarificationHintTitle = Find<TextBlock>("ClarificationHintTitle");
            _clarificationHintDetail = Find<TextBlock>("ClarificationHintDetail");
            _promptInspirationChipsPanel = Find<WrapPanel>("PromptInspirationChipsPanel");
            _fillCategorySampleBtn = Find<Button>("FillCategorySampleBtn");
            _categoryChipsPanel = Find<WrapPanel>("CategoryChipsPanel");
            _productNameBox = Find<TextBox>("ProductNameBox");
            _modelCodeBox = Find<TextBox>("ModelCodeBox");
            _brandNameBox = Find<TextBox>("BrandNameBox");
            _taglineBox = Find<TextBox>("TaglineBox");
            _sellingPointsBox = Find<TextBox>("SellingPointsBox");
            _specSummaryBox = Find<TextBox>("SpecSummaryBox");
            _certSelectedCountText = Find<TextBlock>("CertSelectedCountText");
            _clearCertsBtn = Find<Button>("ClearCertsBtn");
            _certPresetChipsPanel = Find<WrapPanel>("CertPresetChipsPanel");
            _certIconsGridPanel = Find<WrapPanel>("CertIconsGridPanel");
            _certSummaryText = Find<TextBlock>("CertSummaryText");
            _layoutTemplateChipsPanel = Find<WrapPanel>("LayoutTemplateChipsPanel");
            _layoutTemplateDescText = Find<TextBlock>("LayoutTemplateDescText");
            _visualStyleCombo = Find<ComboBox>("VisualStyleCombo");
            _visualStyleDescText = Find<TextBlock>("VisualStyleDescText");
            _clearColorsBtn = Find<Button>("ClearColorsBtn");
            _colorSwatchesPanel = Find<WrapPanel>("ColorSwatchesPanel");
            _primaryColorPreview = Find<Border>("PrimaryColorPreview");
            _primaryColorBox = Find<TextBox>("PrimaryColorBox");
            _accentColorPreview = Find<Border>("AccentColorPreview");
            _accentColorBox = Find<TextBox>("AccentColorBox");
            _refreshFlatPreviewBtn = Find<Button>("RefreshFlatPreviewBtn");
            _saveDefaultsBtn = Find<Button>("SaveDefaultsBtn");

            _attachDielineRefToggle = Find<CheckBox>("AttachDielineRefToggle");
            _dielineBlueprintThumb = Find<Image>("DielineBlueprintThumb");
            _dielineRefTitle = Find<TextBlock>("DielineRefTitle");
            _dielineRefMeta = Find<TextBlock>("DielineRefMeta");
            _refSyncDielineBtn = Find<Button>("RefSyncDielineBtn");
            _productPhotoDropCard = Find<Border>("ProductPhotoDropCard");
            _productPhotoCountText = Find<TextBlock>("ProductPhotoCountText");
            _addProductPhotoBtn = Find<Button>("AddProductPhotoBtn");
            _productPhotoListPanel = Find<StackPanel>("ProductPhotoListPanel");
            _logoDropCard = Find<Border>("LogoDropCard");
            _logoCountText = Find<TextBlock>("LogoCountText");
            _addLogoBtn = Find<Button>("AddLogoBtn");
            _logoListPanel = Find<StackPanel>("LogoListPanel");
            _styleRefDropCard = Find<Border>("StyleRefDropCard");
            _styleRefCountText = Find<TextBlock>("StyleRefCountText");
            _addStyleRefBtn = Find<Button>("AddStyleRefBtn");
            _styleRefListPanel = Find<StackPanel>("StyleRefListPanel");
            _clearAllRefsBtn = Find<Button>("ClearAllRefsBtn");

            _apiStatusBanner = Find<Border>("ApiStatusBanner");
            _genApiStatusIcon = Find<Border>("GenApiStatusIcon");
            _genApiStatusTitle = Find<TextBlock>("GenApiStatusTitle");
            _genApiStatusDetail = Find<TextBlock>("GenApiStatusDetail");
            _openImageApiSettingsBtn = Find<Button>("OpenImageApiSettingsBtn");
            _genModeFlatBtn = Find<RadioButton>("GenModeFlatBtn");
            _genMode3DBtn = Find<RadioButton>("GenMode3DBtn");
            _angleSection = Find<StackPanel>("AngleSection");
            _renderAngleCombo = Find<ComboBox>("RenderAngleCombo");
            _aspectRatioCombo = Find<ComboBox>("AspectRatioCombo");
            _outputSizeCombo = Find<ComboBox>("OutputSizeCombo");
            _variant1Btn = Find<RadioButton>("Variant1Btn");
            _variant2Btn = Find<RadioButton>("Variant2Btn");
            _variant3Btn = Find<RadioButton>("Variant3Btn");
            _variant4Btn = Find<RadioButton>("Variant4Btn");
            _autoBuildPromptBtn = Find<Button>("AutoBuildPromptBtn");
            _promptPreviewBox = Find<TextBox>("PromptPreviewBox");

            _outputDirCompactBtn = Find<Button>("OutputDirCompactBtn");
            _outputDirLabel = Find<TextBlock>("OutputDirLabel");
            _footerSummaryText = Find<TextBlock>("FooterSummaryText");
            _generatePrimaryBtn = Find<Button>("GeneratePrimaryBtn");
            _generatePrimaryIcon = Find<ContentControl>("GeneratePrimaryIcon");
            _generatePrimaryLabel = Find<TextBlock>("GeneratePrimaryLabel");

            // Isolate RadioButton GroupNames strictly per task session
            string gid = _session.TaskId;
            if (_viewModeFlatBtn != null) _viewModeFlatBtn.GroupName = "PackViewMode_" + gid;
            if (_viewMode3DBtn != null) _viewMode3DBtn.GroupName = "PackViewMode_" + gid;
            if (_tabContent != null) _tabContent.GroupName = "PackRightTabs_" + gid;
            if (_tabRefs != null) _tabRefs.GroupName = "PackRightTabs_" + gid;
            if (_tabGenerate != null) _tabGenerate.GroupName = "PackRightTabs_" + gid;
            if (_genModeFlatBtn != null) _genModeFlatBtn.GroupName = "PackGenMode_" + gid;
            if (_genMode3DBtn != null) _genMode3DBtn.GroupName = "PackGenMode_" + gid;
            if (_variant1Btn != null) _variant1Btn.GroupName = "PackVariants_" + gid;
            if (_variant2Btn != null) _variant2Btn.GroupName = "PackVariants_" + gid;
            if (_variant3Btn != null) _variant3Btn.GroupName = "PackVariants_" + gid;
            if (_variant4Btn != null) _variant4Btn.GroupName = "PackVariants_" + gid;
        }

        private void ConfigureIcons()
        {
            Border dielineBadgeIcon = Find<Border>("DielineBadgeIcon");
            if (dielineBadgeIcon != null)
                dielineBadgeIcon.Child = UiTheme.BuildStrokeIcon("IconGeoDieline", 14, "IconDefaultBrush");

            Border replayIcon = Find<Border>("ReplayCollabIcon");
            if (replayIcon != null)
                replayIcon.Child = UiTheme.BuildStrokeIcon("IconGeoSparkleSmall", 13, "IconDefaultBrush");

            ContentControl toggleParamsIcon = Find<ContentControl>("ToggleParamsIcon");
            if (toggleParamsIcon != null)
                toggleParamsIcon.Content = UiTheme.BuildStrokeIcon("IconGeoPanelRight", 15, "IconDefaultBrush");

            Border emptyIconHost = Find<Border>("EmptyStateIconHost");
            if (emptyIconHost != null)
                emptyIconHost.Child = UiTheme.BuildStrokeIcon("IconGeoPackDesign", 30, "IconMutedBrush");

            if (_closeDrawerBtn != null)
                UiTheme.ConfigureIconButton(_closeDrawerBtn, "IconGeoClose", 13, "收起右侧参数面板", null, "IconDefaultBrush");
            if (_zoomOutBtn != null)
                UiTheme.ConfigureIconButton(_zoomOutBtn, "IconGeoMinus", 13, "缩小预览", null, "IconDefaultBrush");
            if (_zoomInBtn != null)
                UiTheme.ConfigureIconButton(_zoomInBtn, "IconGeoPlus", 13, "放大预览", null, "IconDefaultBrush");
            if (_openOutputDirBtn != null)
                UiTheme.ConfigureIconButton(_openOutputDirBtn, "IconGeoFolder", 14, "打开输出目录", null, "IconDefaultBrush");

            ContentControl outDirIcon = Find<ContentControl>("OutputDirIcon");
            if (outDirIcon != null)
                outDirIcon.Content = UiTheme.BuildStrokeIcon("IconGeoFolder", 14, "IconMutedBrush");

            if (_generatePrimaryIcon != null)
                _generatePrimaryIcon.Content = UiTheme.BuildStrokeIcon("IconGeoSparkle", 15, "PrimaryBtnFg");

            if (_syncDielineBtn != null)
                AutomationProperties.SetName(_syncDielineBtn, "同步当前包装刀线");
            if (_replayCollabBtn != null)
                AutomationProperties.SetName(_replayCollabBtn, "演示多光标协同绘制");
            if (_generatePrimaryBtn != null)
                AutomationProperties.SetName(_generatePrimaryBtn, "AI 生成刀线平面稿");
        }

        private void PopulateStaticControls()
        {
            // 1. Category chips
            if (_categoryChipsPanel != null)
            {
                _categoryChipsPanel.Children.Clear();
                _categoryChipBtns.Clear();
                for (int i = 0; i < PackagingPresets.Categories.Length; i++)
                {
                    ProductCategoryPreset cat = PackagingPresets.Categories[i];
                    Button chip = new Button
                    {
                        Content = cat.ShortChipLabel,
                        Height = 26,
                        Padding = new Thickness(9, 0, 9, 0),
                        Margin = new Thickness(0, 0, 5, 5),
                        FontSize = 11.5,
                        ToolTip = cat.DisplayName + "（点击切换品类并自动补全参考文案与默认认证）"
                    };
                    chip.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonCompact");
                    string capturedKey = cat.Key;
                    chip.Click += delegate { OnCategoryChipClicked(capturedKey); };
                    _categoryChipBtns[cat.Key] = chip;
                    _categoryChipsPanel.Children.Add(chip);
                }
            }

            // 2. Certification Regional Presets + 16 Authentic Vector Icon Tiles
            if (_certPresetChipsPanel != null)
            {
                _certPresetChipsPanel.Children.Clear();
                for (int i = 0; i < PackagingCertIcons.Presets.Length; i++)
                {
                    CertificationPreset cp = PackagingCertIcons.Presets[i];
                    Button presetBtn = new Button
                    {
                        Content = cp.Name,
                        Height = 23,
                        Padding = new Thickness(8, 0, 8, 0),
                        Margin = new Thickness(0, 0, 5, 5),
                        FontSize = 11,
                        ToolTip = "一键勾选：" + PackagingCertIcons.FormatShortCodes(cp.IconIds)
                    };
                    presetBtn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButtonCompact");
                    string presetKey = cp.Key;
                    presetBtn.Click += delegate
                    {
                        _session.ApplyCertificationPreset(presetKey);
                        TriggerFlatRefreshWithCollab(false);
                    };
                    _certPresetChipsPanel.Children.Add(presetBtn);
                }
            }

            RebuildCertIconTiles();

            // 3. Optional Layout Archetype Chips (starts with 跟随提示词（自由）!)
            if (_layoutTemplateChipsPanel != null)
            {
                _layoutTemplateChipsPanel.Children.Clear();
                _layoutTemplateBtns.Clear();
                for (int i = 0; i < PackagingPresets.LayoutTemplates.Length; i++)
                {
                    LayoutTemplatePreset tpl = PackagingPresets.LayoutTemplates[i];
                    string chipText = string.IsNullOrWhiteSpace(tpl.Tag)
                        ? tpl.DisplayName
                        : (tpl.DisplayName + " · " + tpl.Tag);
                    Button btn = new Button
                    {
                        Content = chipText,
                        Height = 26,
                        Padding = new Thickness(9, 0, 9, 0),
                        Margin = new Thickness(0, 0, 5, 5),
                        FontSize = 11.5,
                        ToolTip = tpl.Description
                    };
                    btn.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonCompact");
                    string capturedKey = tpl.Key;
                    btn.Click += delegate { OnLayoutTemplateChipClicked(capturedKey); };
                    _layoutTemplateBtns[tpl.Key] = btn;
                    _layoutTemplateChipsPanel.Children.Add(btn);
                }
            }

            // 4. Optional Visual styles dropdown & color theme swatches
            if (_visualStyleCombo != null)
            {
                _visualStyleCombo.Items.Clear();
                for (int i = 0; i < PackagingPresets.VisualStyles.Length; i++)
                {
                    VisualStylePreset st = PackagingPresets.VisualStyles[i];
                    _visualStyleCombo.Items.Add(new ComboBoxItem { Content = st.DisplayName, Tag = st.Key });
                }
            }

            if (_colorSwatchesPanel != null)
            {
                _colorSwatchesPanel.Children.Clear();
                for (int i = 0; i < PackagingPresets.VisualStyles.Length; i++)
                {
                    VisualStylePreset st = PackagingPresets.VisualStyles[i];
                    if (PackagingPresets.IsPromptDriven(st.Key))
                        continue;
                    Button swatchBtn = BuildColorSwatchButton(st);
                    _colorSwatchesPanel.Children.Add(swatchBtn);
                }
            }

            // 5. Render angles (quiet secondary), aspect ratios, output sizes
            if (_renderAngleCombo != null)
            {
                _renderAngleCombo.Items.Clear();
                for (int i = 0; i < PackagingPresets.RenderAngles.Length; i++)
                {
                    RenderAnglePreset a = PackagingPresets.RenderAngles[i];
                    _renderAngleCombo.Items.Add(new ComboBoxItem { Content = a.DisplayName, Tag = a.Key });
                }
            }

            if (_aspectRatioCombo != null)
            {
                _aspectRatioCombo.Items.Clear();
                for (int i = 0; i < PackagingPresets.AspectRatios.Length; i++)
                    _aspectRatioCombo.Items.Add(PackagingPresets.AspectRatios[i]);
            }

            if (_outputSizeCombo != null)
            {
                _outputSizeCombo.Items.Clear();
                for (int i = 0; i < PackagingPresets.OutputSizes.Length; i++)
                    _outputSizeCombo.Items.Add(PackagingPresets.OutputSizes[i]);
            }
        }

        private void RebuildCertIconTiles()
        {
            if (_certIconsGridPanel == null) return;
            _certIconsGridPanel.Children.Clear();
            _certTileBtns.Clear();

            for (int i = 0; i < PackagingCertIcons.AllIcons.Length; i++)
            {
                CertificationIconInfo info = PackagingCertIcons.AllIcons[i];
                bool selected = _session.Brief != null && _session.Brief.HasCertification(info.Id);

                Button tile = new Button
                {
                    Width = 72,
                    Height = 46,
                    Padding = new Thickness(4, 3, 4, 3),
                    Margin = new Thickness(0, 0, 5, 5),
                    ToolTip = info.Code + " · " + info.Name + "（" + info.Category + " / " + info.Region + "）\n" + info.Description
                };
                tile.SetResourceReference(
                    FrameworkElement.StyleProperty,
                    selected ? "PrimaryButtonCompact" : "SecondaryButtonCompact");
                AutomationProperties.SetName(tile, "认证图标 " + info.Code + " " + info.Name);

                StackPanel stack = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                Brush iconBrush = UiTheme.Brush(selected ? "PrimaryBtnFg" : "IconPrimaryBrush");
                FrameworkElement vec = PackagingCertIcons.CreateWpfPreviewElement(info.Id, iconBrush, 18.0);
                if (vec != null)
                {
                    vec.HorizontalAlignment = HorizontalAlignment.Center;
                    vec.Margin = new Thickness(0, 0, 0, 2);
                    stack.Children.Add(vec);
                }

                TextBlock codeLbl = new TextBlock
                {
                    Text = info.Code,
                    FontSize = 10,
                    FontWeight = selected ? FontWeights.Medium : FontWeights.Normal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                codeLbl.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    selected ? "PrimaryBtnFg" : "TextSecondaryBrush");
                stack.Children.Add(codeLbl);

                tile.Content = stack;
                string capturedId = info.Id;
                tile.Click += delegate
                {
                    _session.ToggleCertificationIcon(capturedId);
                    TriggerFlatRefreshWithCollab(false);
                };

                _certTileBtns[info.Id] = tile;
                _certIconsGridPanel.Children.Add(tile);
            }

            UpdateCertSummaryLabels();
        }

        private void UpdateCertSummaryLabels()
        {
            List<string> activeIds = _session.Brief != null ? _session.Brief.GetEffectiveCertificationIds() : new List<string>();
            if (_certSelectedCountText != null)
                _certSelectedCountText.Text = "已选 " + activeIds.Count + " 项";
            if (_certSummaryText != null)
            {
                if (activeIds.Count == 0)
                    _certSummaryText.Text = "未勾选认证标识（点击上方预设或任意图标即可排入背面合规区与 1:1 SVG）";
                else
                    _certSummaryText.Text = "当前已选：" + PackagingCertIcons.FormatShortCodes(activeIds) + "（同步至 2D 平面稿、1:1 SVG 与 AI 提示词）";
            }
        }

        private Button BuildColorSwatchButton(VisualStylePreset style)
        {
            Button btn = new Button
            {
                Height = 25,
                Padding = new Thickness(7, 0, 8, 0),
                Margin = new Thickness(0, 0, 5, 5),
                ToolTip = "应用参考配色：" + style.DisplayName + "（" + style.PrimaryColorHex + " / " + style.AccentColorHex + "）"
            };
            btn.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonCompact");

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Border primaryDot = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(0),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            primaryDot.SetResourceReference(Border.BorderBrushProperty, "BorderBrushStrong");
            primaryDot.Background = TryParseSwatchBrush(style.PrimaryColorHex);

            Border accentDot = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(0),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            accentDot.SetResourceReference(Border.BorderBrushProperty, "BorderBrushStrong");
            accentDot.Background = TryParseSwatchBrush(style.AccentColorHex);

            TextBlock lbl = new TextBlock
            {
                Text = style.DisplayName.Length > 4 ? style.DisplayName.Substring(0, 4) : style.DisplayName,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

            row.Children.Add(primaryDot);
            row.Children.Add(accentDot);
            row.Children.Add(lbl);
            btn.Content = row;

            string styleKey = style.Key;
            btn.Click += delegate
            {
                _session.ApplyVisualStyle(styleKey, true);
                TriggerFlatRefreshWithCollab(true);
            };
            return btn;
        }

        private void WireEvents()
        {
            SizeChanged += delegate
            {
                UpdateResponsiveLayout();
                LayoutCanvasArtwork();
            };

            PreviewDragOver += OnViewPreviewDragOver;
            DragLeave += OnViewDragLeave;
            Drop += OnViewDrop;

            // Top bar
            if (_dielineBadgeBtn != null) _dielineBadgeBtn.Click += delegate { HandleSyncDielineClick(); };
            if (_syncDielineBtn != null) _syncDielineBtn.Click += delegate { HandleSyncDielineClick(); };
            if (_importDielineJsonBtn != null) _importDielineJsonBtn.Click += delegate { PromptImportDielineJson(); };
            if (_viewModeFlatBtn != null)
                _viewModeFlatBtn.Checked += delegate
                {
                    if (_syncingUi) return;
                    _session.ViewMode = PackagingGenerationMode.FlatDielineArtwork;
                };
            if (_viewMode3DBtn != null)
                _viewMode3DBtn.Checked += delegate
                {
                    if (_syncingUi) return;
                    _session.ViewMode = PackagingGenerationMode.Studio3DMockup;
                };
            if (_showDielineToggle != null)
                _showDielineToggle.Click += delegate
                {
                    if (_syncingUi) return;
                    _session.ShowDielineOverlay = _showDielineToggle.IsChecked == true;
                };
            if (_replayCollabBtn != null)
                _replayCollabBtn.Click += delegate
                {
                    PlayCollabShowcaseOnCanvas(false);
                };
            if (_toggleParamsBtn != null)
                _toggleParamsBtn.Click += delegate
                {
                    _session.IsRightPanelOpen = !_session.IsRightPanelOpen;
                    UpdateResponsiveLayout();
                    LayoutCanvasArtwork();
                };
            if (_closeDrawerBtn != null)
                _closeDrawerBtn.Click += delegate
                {
                    _session.IsRightPanelOpen = false;
                    UpdateResponsiveLayout();
                };
            if (_drawerBackdrop != null)
                _drawerBackdrop.MouseLeftButtonDown += delegate
                {
                    _session.IsRightPanelOpen = false;
                    UpdateResponsiveLayout();
                };

            // Empty state actions
            if (_emptySyncBtn != null) _emptySyncBtn.Click += delegate { HandleSyncDielineClick(); };
            if (_emptyQuickFlatBtn != null)
                _emptyQuickFlatBtn.Click += delegate { TriggerFlatRefreshWithCollab(true); };

            // Canvas pan & zoom
            if (_previewViewport != null)
            {
                _previewViewport.SizeChanged += delegate { LayoutCanvasArtwork(); };
                _previewViewport.MouseWheel += OnViewportMouseWheel;
                _previewViewport.MouseLeftButtonDown += OnViewportMouseDown;
                _previewViewport.MouseMove += OnViewportMouseMove;
                _previewViewport.MouseLeftButtonUp += OnViewportMouseUp;
                _previewViewport.LostMouseCapture += delegate { _isDraggingCanvas = false; };
            }

            if (_zoomOutBtn != null) _zoomOutBtn.Click += delegate { ApplyZoom(1.0 / 1.25, null); };
            if (_zoomInBtn != null) _zoomInBtn.Click += delegate { ApplyZoom(1.25, null); };
            if (_zoomResetBtn != null) _zoomResetBtn.Click += delegate { FitView(); };
            if (_fitBtn != null) _fitBtn.Click += delegate { FitView(); };

            // Quick export buttons
            if (_exportFlatBtn != null) _exportFlatBtn.Click += delegate { HandleExportFlatClick(); };
            if (_exportCurrentBtn != null) _exportCurrentBtn.Click += delegate { HandleExportCurrentClick(); };
            if (_openOutputDirBtn != null) _openOutputDirBtn.Click += delegate { _session.OpenFolderPath(null); };

            // Right 3 tabs
            if (_tabContent != null) _tabContent.Checked += delegate { SwitchRightTab("content"); };
            if (_tabRefs != null) _tabRefs.Checked += delegate { SwitchRightTab("refs"); };
            if (_tabGenerate != null) _tabGenerate.Checked += delegate { SwitchRightTab("generate"); };

            // Tab 1: Content
            if (_briefPromptBox != null)
                _briefPromptBox.TextChanged += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.CustomPrompt = _briefPromptBox.Text ?? "";
                    _userEditedCompiledPrompt = false;
                    _compiledPromptOverride = "";
                    UpdateClarificationHintCard();
                };
            if (_clearBriefPromptBtn != null)
                _clearBriefPromptBtn.Click += delegate
                {
                    _session.Brief.CustomPrompt = "";
                    _userEditedCompiledPrompt = false;
                    _compiledPromptOverride = "";
                    if (_briefPromptBox != null) _briefPromptBox.Text = "";
                    UpdateClarificationHintCard();
                };
            if (_fillCategorySampleBtn != null)
                _fillCategorySampleBtn.Click += delegate
                {
                    _session.ApplyCategoryPreset(_session.Brief.CategoryKey, true);
                    TriggerFlatRefreshWithCollab(true);
                    _session.NotifyToast("已填充参考文案与默认认证标识并刷新预览", ToastLevel.Success);
                };
            if (_productNameBox != null) _productNameBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_modelCodeBox != null) _modelCodeBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_brandNameBox != null) _brandNameBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_taglineBox != null) _taglineBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_sellingPointsBox != null) _sellingPointsBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_specSummaryBox != null) _specSummaryBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_clearCertsBtn != null)
                _clearCertsBtn.Click += delegate
                {
                    _session.ClearCertifications();
                    TriggerFlatRefreshWithCollab(false);
                };
            if (_clearColorsBtn != null)
                _clearColorsBtn.Click += delegate
                {
                    _session.Brief.PrimaryColorHex = "";
                    _session.Brief.AccentColorHex = "";
                    _session.Brief.StyleKey = PackagingPresets.PromptDrivenKey;
                    SyncAllFromSession(false);
                    TriggerFlatRefreshWithCollab(false);
                };
            if (_primaryColorBox != null)
                _primaryColorBox.TextChanged += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.PrimaryColorHex = (_primaryColorBox.Text ?? "").Trim();
                    UpdateColorSwatchPreviews();
                };
            if (_accentColorBox != null)
                _accentColorBox.TextChanged += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.AccentColorHex = (_accentColorBox.Text ?? "").Trim();
                    UpdateColorSwatchPreviews();
                };
            if (_visualStyleCombo != null)
                _visualStyleCombo.SelectionChanged += delegate
                {
                    if (_syncingUi) return;
                    ComboBoxItem item = _visualStyleCombo.SelectedItem as ComboBoxItem;
                    if (item != null && item.Tag is string)
                    {
                        _session.ApplyVisualStyle((string)item.Tag, true);
                        UpdateVisualStyleDescription();
                        TriggerFlatRefreshWithCollab(true);
                    }
                };
            if (_refreshFlatPreviewBtn != null)
                _refreshFlatPreviewBtn.Click += delegate
                {
                    ReadContentInputsIntoBrief();
                    TriggerFlatRefreshWithCollab(true);
                };
            if (_saveDefaultsBtn != null)
                _saveDefaultsBtn.Click += delegate
                {
                    ReadContentInputsIntoBrief();
                    _session.SaveCurrentAsPluginDefaults();
                };

            // Tab 2: References
            if (_attachDielineRefToggle != null)
                _attachDielineRefToggle.Click += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.AttachDielineBlueprintAsRef = _attachDielineRefToggle.IsChecked == true;
                    UpdatePromptBoxPreview();
                };
            if (_refSyncDielineBtn != null) _refSyncDielineBtn.Click += delegate { HandleSyncDielineClick(); };
            if (_addProductPhotoBtn != null) _addProductPhotoBtn.Click += delegate { PromptAddReferenceImages(ReferenceImageRole.ProductPhoto, true); };
            if (_addLogoBtn != null) _addLogoBtn.Click += delegate { PromptAddReferenceImages(ReferenceImageRole.BrandLogo, false); };
            if (_addStyleRefBtn != null) _addStyleRefBtn.Click += delegate { PromptAddReferenceImages(ReferenceImageRole.StyleReference, true); };
            if (_clearAllRefsBtn != null)
                _clearAllRefsBtn.Click += delegate
                {
                    _session.ClearReferenceImages(null);
                    _session.NotifyToast("已清空全部参考图", ToastLevel.Info);
                };

            WireRoleDropCard(_productPhotoDropCard, ReferenceImageRole.ProductPhoto);
            WireRoleDropCard(_logoDropCard, ReferenceImageRole.BrandLogo);
            WireRoleDropCard(_styleRefDropCard, ReferenceImageRole.StyleReference);

            // Tab 3: Generate
            if (_openImageApiSettingsBtn != null) _openImageApiSettingsBtn.Click += delegate { _session.OpenUnifiedImageApiSettings(); };
            if (_genModeFlatBtn != null)
                _genModeFlatBtn.Checked += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.Mode = PackagingGenerationMode.FlatDielineArtwork;
                    _userEditedCompiledPrompt = false;
                    UpdateGenerateTabControls();
                    UpdateBusyAndCtaState();
                };
            if (_genMode3DBtn != null)
                _genMode3DBtn.Checked += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.Mode = PackagingGenerationMode.Studio3DMockup;
                    _userEditedCompiledPrompt = false;
                    UpdateGenerateTabControls();
                    UpdateBusyAndCtaState();
                };
            if (_renderAngleCombo != null)
                _renderAngleCombo.SelectionChanged += delegate
                {
                    if (_syncingUi) return;
                    ComboBoxItem item = _renderAngleCombo.SelectedItem as ComboBoxItem;
                    if (item != null && item.Tag is string)
                    {
                        _session.Brief.AngleKey = (string)item.Tag;
                        _userEditedCompiledPrompt = false;
                        UpdatePromptBoxPreview();
                    }
                };
            if (_aspectRatioCombo != null)
                _aspectRatioCombo.SelectionChanged += delegate
                {
                    if (_syncingUi) return;
                    if (_aspectRatioCombo.SelectedItem != null)
                        _session.Brief.AspectRatio = _aspectRatioCombo.SelectedItem.ToString();
                };
            if (_outputSizeCombo != null)
                _outputSizeCombo.SelectionChanged += delegate
                {
                    if (_syncingUi) return;
                    if (_outputSizeCombo.SelectedItem != null)
                        _session.Brief.OutputSize = _outputSizeCombo.SelectedItem.ToString();
                };
            if (_variant1Btn != null) _variant1Btn.Checked += delegate { SetVariantCountFromUi(1); };
            if (_variant2Btn != null) _variant2Btn.Checked += delegate { SetVariantCountFromUi(2); };
            if (_variant3Btn != null) _variant3Btn.Checked += delegate { SetVariantCountFromUi(3); };
            if (_variant4Btn != null) _variant4Btn.Checked += delegate { SetVariantCountFromUi(4); };
            if (_autoBuildPromptBtn != null)
                _autoBuildPromptBtn.Click += delegate
                {
                    ReadContentInputsIntoBrief();
                    _userEditedCompiledPrompt = false;
                    _compiledPromptOverride = "";
                    UpdatePromptBoxPreview();
                    _session.NotifyToast("已按当前提示词、刀线与认证图标刷新完整生图指令", ToastLevel.Info);
                };
            if (_promptPreviewBox != null)
                _promptPreviewBox.TextChanged += delegate
                {
                    if (_syncingUi) return;
                    _userEditedCompiledPrompt = true;
                    _compiledPromptOverride = _promptPreviewBox.Text ?? "";
                };

            // Pinned footer
            if (_outputDirCompactBtn != null) _outputDirCompactBtn.Click += delegate { PromptChooseOutputFolder(); };
            if (_generatePrimaryBtn != null) _generatePrimaryBtn.Click += delegate { HandlePrimaryGenerateClick(); };
        }

        // ==================== Multi-Cursor Collaborative Canvas Integration ====================

        private void SyncReduceMotionToCollabCanvas()
        {
            if (_collabCanvas == null) return;
            bool reduce = false;
            try
            {
                if (_session.Settings != null && _session.Settings.ReduceMotion)
                    reduce = true;
            }
            catch
            {
            }
            _collabCanvas.SetReduceMotion(reduce);
        }

        private Rect ResolveArtboardViewportRect()
        {
            if (!_lastArtboardViewportRect.IsEmpty && _lastArtboardViewportRect.Width > 24 && _lastArtboardViewportRect.Height > 24)
                return _lastArtboardViewportRect;

            if (_previewViewport != null && _previewViewport.ActualWidth > 40 && _previewViewport.ActualHeight > 40)
            {
                double vw = _previewViewport.ActualWidth;
                double vh = _previewViewport.ActualHeight;
                double pad = 28.0;
                return new Rect(pad, pad, Math.Max(60.0, vw - pad * 2.0), Math.Max(60.0, vh - pad * 2.0));
            }
            return new Rect(28, 28, 640, 480);
        }

        private Rect ComputeCurrentNormalizedDielineRect()
        {
            if (_session.LatestFlatRender != null && _session.LatestFlatRender.CanvasMmWidth > 1.0 && _session.LatestFlatRender.CanvasMmHeight > 1.0)
            {
                return PackagingCollabCanvas.ComputeNormalizedDielineRect(
                    _session.Dieline,
                    _session.LatestFlatRender.CanvasMmWidth,
                    _session.LatestFlatRender.CanvasMmHeight,
                    _session.LatestFlatRender.MarginMm);
            }
            return PackagingCollabCanvas.ComputeNormalizedDielineRect(_session.Dieline, _session.ShowDielineOverlay);
        }

        private void TriggerFlatRefreshWithCollab(bool playChoreography)
        {
            ReadContentInputsIntoBrief();
            if (!playChoreography || _collabCanvas == null || _session.IsBusy)
            {
                FlatArtworkRenderResult instant = _session.RenderOfflineFlatPreview(true, true);
                if (instant != null && _currentCanvasBitmap == null)
                    FitView();
                return;
            }

            PlayCollabShowcaseOnCanvas(true);
        }

        private void PlayCollabShowcaseOnCanvas(bool renderNewFlatAtMidpoint)
        {
            if (_detached || _collabCanvas == null || _session.IsBusy)
                return;

            SyncReduceMotionToCollabCanvas();
            if (renderNewFlatAtMidpoint && _session.LatestFlatRender == null)
            {
                // Ensure an initial artboard image exists so the cursors visibly draw onto the dieline immediately
                _session.RenderOfflineFlatPreview(true, true);
                FitView();
            }

            LayoutCanvasArtwork();
            _collabCanvas.SetArtboardViewportRect(ResolveArtboardViewportRect());
            Rect normRect = ComputeCurrentNormalizedDielineRect();
            string title = _session.GetActiveDesignTitleForCollab();
            List<string> certCodes = _session.GetActiveCertificationCodes();

            Action midpoint = null;
            if (renderNewFlatAtMidpoint)
            {
                midpoint = delegate
                {
                    if (!_detached)
                    {
                        _session.RenderOfflineFlatPreview(true, true);
                        LayoutCanvasArtwork();
                        _collabCanvas.SetArtboardViewportRect(ResolveArtboardViewportRect());
                    }
                };
            }

            _collabCanvas.PlayDesignShowcase(_session.Dieline, normRect, title, certCodes, midpoint, null);
        }

        // ==================== Sync UI From Session ====================

        private void OnSessionUpdated()
        {
            if (_detached) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!_detached)
                    SyncAllFromSession(false);
            }));
        }

        internal void SyncAllFromSession(bool resetViewport)
        {
            if (_detached) return;
            _syncingUi = true;
            try
            {
                // Top strip
                if (_dielineBadgeText != null)
                    _dielineBadgeText.Text = _session.FormatDielineBadgeText();
                if (_viewModeFlatBtn != null)
                    _viewModeFlatBtn.IsChecked = _session.ViewMode == PackagingGenerationMode.FlatDielineArtwork;
                if (_viewMode3DBtn != null)
                    _viewMode3DBtn.IsChecked = _session.ViewMode == PackagingGenerationMode.Studio3DMockup;
                if (_showDielineToggle != null)
                    _showDielineToggle.IsChecked = _session.ShowDielineOverlay;
                if (_showDielineHost != null)
                    _showDielineHost.Visibility = _session.ViewMode == PackagingGenerationMode.FlatDielineArtwork
                        ? Visibility.Visible
                        : Visibility.Collapsed;

                // Right tab active state
                SyncActiveRightTabVisuals();

                // Tab 1: Content
                PackagingBrief b = _session.Brief;
                SetTextIfDifferent(_briefPromptBox, b.CustomPrompt);
                HighlightActiveCategoryChip(b.CategoryKey);
                HighlightActiveLayoutTemplateChip(b.LayoutTemplateKey);
                SetTextIfDifferent(_productNameBox, b.ProductName);
                SetTextIfDifferent(_modelCodeBox, b.ModelCode);
                SetTextIfDifferent(_brandNameBox, b.BrandName);
                SetTextIfDifferent(_taglineBox, b.Tagline);
                SetTextIfDifferent(_sellingPointsBox, b.SellingPoints);
                SetTextIfDifferent(_specSummaryBox, b.SpecSummary);
                SelectComboByTag(_visualStyleCombo, b.StyleKey);
                UpdateVisualStyleDescription();
                UpdateLayoutTemplateDescription();
                SetTextIfDifferent(_primaryColorBox, b.PrimaryColorHex);
                SetTextIfDifferent(_accentColorBox, b.AccentColorHex);
                UpdateColorSwatchPreviews();
                RebuildCertIconTiles();
                UpdateClarificationHintCard();

                // Tab 2: References
                if (_attachDielineRefToggle != null)
                    _attachDielineRefToggle.IsChecked = b.AttachDielineBlueprintAsRef;
                UpdateDielineRefPreview();
                RebuildReferenceLists();

                // Tab 3: Generate
                if (_genModeFlatBtn != null)
                    _genModeFlatBtn.IsChecked = b.Mode == PackagingGenerationMode.FlatDielineArtwork;
                if (_genMode3DBtn != null)
                    _genMode3DBtn.IsChecked = b.Mode == PackagingGenerationMode.Studio3DMockup;
                SelectComboByTag(_renderAngleCombo, b.AngleKey);
                SelectComboByString(_aspectRatioCombo, b.AspectRatio);
                SelectComboByString(_outputSizeCombo, b.OutputSize);
                int vc = b.GetClampedVariantCount();
                if (_variant1Btn != null) _variant1Btn.IsChecked = (vc == 1);
                if (_variant2Btn != null) _variant2Btn.IsChecked = (vc == 2);
                if (_variant3Btn != null) _variant3Btn.IsChecked = (vc == 3);
                if (_variant4Btn != null) _variant4Btn.IsChecked = (vc == 4);
                UpdateGenerateTabControls();
                UpdateGenerateApiStatusCard();

                // Footer & output dir
                SyncOutputDirAndFooterUi();
                UpdateBusyAndCtaState();

                if (resetViewport)
                {
                    _session.Zoom = 1.0;
                    _session.Pan = new Vector(0, 0);
                }
            }
            finally
            {
                _syncingUi = false;
            }

            RefreshPreviewCanvas(resetViewport);
            RebuildGalleryStrip();
        }

        private void SyncActiveRightTabVisuals()
        {
            string tab = _session.ActiveRightTab;
            if (_tabContent != null) _tabContent.IsChecked = string.Equals(tab, "content", StringComparison.Ordinal);
            if (_tabRefs != null) _tabRefs.IsChecked = string.Equals(tab, "refs", StringComparison.Ordinal);
            if (_tabGenerate != null) _tabGenerate.IsChecked = string.Equals(tab, "generate", StringComparison.Ordinal);

            if (_panelContent != null) _panelContent.Visibility = string.Equals(tab, "content", StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
            if (_panelRefs != null) _panelRefs.Visibility = string.Equals(tab, "refs", StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
            if (_panelGenerate != null) _panelGenerate.Visibility = string.Equals(tab, "generate", StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SwitchRightTab(string tabKey)
        {
            _session.ActiveRightTab = tabKey;
            SyncActiveRightTabVisuals();
            if (string.Equals(_session.ActiveRightTab, "generate", StringComparison.Ordinal))
            {
                UpdateGenerateApiStatusCard();
                UpdatePromptBoxPreview();
            }
            if (_paramsScroll != null)
                _paramsScroll.ScrollToTop();
        }

        private void UpdateClarificationHintCard()
        {
            if (_clarificationHintCard == null) return;
            DesignClarificationResult clar = _session.EvaluateClarifications();
            if (clar == null || !clar.NeedsClarification)
            {
                _clarificationHintCard.Visibility = Visibility.Collapsed;
                return;
            }

            _clarificationHintCard.Visibility = Visibility.Visible;
            if (_clarificationHintTitle != null)
                _clarificationHintTitle.Text = string.IsNullOrWhiteSpace(clar.Summary)
                    ? "自由提示词待补充（点下方灵感 1 键填入）："
                    : clar.Summary;

            if (_clarificationHintDetail != null)
            {
                if (clar.Questions != null && clar.Questions.Count > 0)
                {
                    int show = Math.Min(2, clar.Questions.Count);
                    List<string> lines = new List<string>();
                    for (int i = 0; i < show; i++)
                        lines.Add("• " + clar.Questions[i]);
                    _clarificationHintDetail.Text = string.Join("\n", lines.ToArray());
                    _clarificationHintDetail.Visibility = Visibility.Visible;
                }
                else
                {
                    _clarificationHintDetail.Visibility = Visibility.Collapsed;
                }
            }

            if (_promptInspirationChipsPanel != null)
            {
                _promptInspirationChipsPanel.Children.Clear();
                if (clar.SuggestedPrompts != null)
                {
                    for (int i = 0; i < clar.SuggestedPrompts.Count && i < 3; i++)
                    {
                        string promptText = clar.SuggestedPrompts[i];
                        string shortLbl = promptText.Length > 18 ? (promptText.Substring(0, 18) + "…") : promptText;
                        Button chip = new Button
                        {
                            Content = shortLbl,
                            Height = 24,
                            Padding = new Thickness(8, 0, 8, 0),
                            Margin = new Thickness(0, 0, 5, 4),
                            FontSize = 11,
                            ToolTip = "点击填入：" + promptText
                        };
                        chip.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonCompact");
                        chip.Click += delegate
                        {
                            _session.Brief.CustomPrompt = promptText;
                            _userEditedCompiledPrompt = false;
                            _compiledPromptOverride = "";
                            if (_briefPromptBox != null) _briefPromptBox.Text = promptText;
                            UpdateClarificationHintCard();
                            TriggerFlatRefreshWithCollab(true);
                        };
                        _promptInspirationChipsPanel.Children.Add(chip);
                    }
                }
            }
        }

        private void HighlightActiveCategoryChip(string activeKey)
        {
            foreach (KeyValuePair<string, Button> kv in _categoryChipBtns)
            {
                bool active = string.Equals(kv.Key, activeKey, StringComparison.OrdinalIgnoreCase);
                kv.Value.SetResourceReference(
                    FrameworkElement.StyleProperty,
                    active ? "PrimaryButtonCompact" : "SecondaryButtonCompact");
            }
        }

        private void HighlightActiveLayoutTemplateChip(string activeKey)
        {
            string eff = string.IsNullOrWhiteSpace(activeKey) ? PackagingPresets.PromptDrivenKey : activeKey;
            foreach (KeyValuePair<string, Button> kv in _layoutTemplateBtns)
            {
                bool active = string.Equals(kv.Key, eff, StringComparison.OrdinalIgnoreCase);
                kv.Value.SetResourceReference(
                    FrameworkElement.StyleProperty,
                    active ? "PrimaryButtonCompact" : "SecondaryButtonCompact");
            }
        }

        private void OnCategoryChipClicked(string categoryKey)
        {
            ReadContentInputsIntoBrief();
            bool shouldOverwrite = IsBriefUsingSampleOrEmpty();
            _session.ApplyCategoryPreset(categoryKey, shouldOverwrite);
            TriggerFlatRefreshWithCollab(true);
        }

        private void OnLayoutTemplateChipClicked(string layoutKey)
        {
            ReadContentInputsIntoBrief();
            bool syncStyle = !PackagingPresets.IsPromptDriven(layoutKey)
                && string.IsNullOrWhiteSpace(_session.Brief.CustomPrompt);
            _session.ApplyLayoutTemplate(layoutKey, syncStyle);
            TriggerFlatRefreshWithCollab(true);
        }

        private bool IsBriefUsingSampleOrEmpty()
        {
            PackagingBrief b = _session.Brief;
            if (b == null) return true;
            if (string.IsNullOrWhiteSpace(b.ProductName) && string.IsNullOrWhiteSpace(b.Tagline))
                return true;
            for (int i = 0; i < PackagingPresets.Categories.Length; i++)
            {
                ProductCategoryPreset c = PackagingPresets.Categories[i];
                if (string.Equals((b.ProductName ?? "").Trim(), c.DefaultProductName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private void OnBriefTextEdited()
        {
            if (_syncingUi) return;
            ReadContentInputsIntoBrief();
            _session.IsDirty = true;
            SyncOutputDirAndFooterUi();
        }

        private void ReadContentInputsIntoBrief()
        {
            if (_session.Brief == null) return;
            if (_briefPromptBox != null) _session.Brief.CustomPrompt = (_briefPromptBox.Text ?? "").Trim();
            if (_productNameBox != null) _session.Brief.ProductName = (_productNameBox.Text ?? "").Trim();
            if (_modelCodeBox != null) _session.Brief.ModelCode = (_modelCodeBox.Text ?? "").Trim();
            if (_brandNameBox != null) _session.Brief.BrandName = (_brandNameBox.Text ?? "").Trim();
            if (_taglineBox != null) _session.Brief.Tagline = (_taglineBox.Text ?? "").Trim();
            if (_sellingPointsBox != null) _session.Brief.SellingPoints = (_sellingPointsBox.Text ?? "").Trim();
            if (_specSummaryBox != null) _session.Brief.SpecSummary = (_specSummaryBox.Text ?? "").Trim();
            if (_primaryColorBox != null) _session.Brief.PrimaryColorHex = (_primaryColorBox.Text ?? "").Trim();
            if (_accentColorBox != null) _session.Brief.AccentColorHex = (_accentColorBox.Text ?? "").Trim();
        }

        private void UpdateLayoutTemplateDescription()
        {
            if (_layoutTemplateDescText == null) return;
            LayoutTemplatePreset tpl = PackagingPresets.GetLayoutTemplate(_session.Brief.LayoutTemplateKey);
            _layoutTemplateDescText.Text = tpl != null ? (tpl.Description ?? "") : "";
        }

        private void UpdateVisualStyleDescription()
        {
            if (_visualStyleDescText == null) return;
            VisualStylePreset st = PackagingPresets.GetVisualStyle(_session.Brief.StyleKey);
            if (st == null)
            {
                _visualStyleDescText.Text = "";
                return;
            }
            _visualStyleDescText.Text = string.IsNullOrWhiteSpace(st.FinishDescription)
                ? (st.Description ?? "")
                : (st.Description + " · " + st.FinishDescription);
        }

        private void UpdateColorSwatchPreviews()
        {
            if (_primaryColorPreview != null)
                _primaryColorPreview.Background = TryParseSwatchBrush(_session.Brief.PrimaryColorHex);
            if (_accentColorPreview != null)
                _accentColorPreview.Background = TryParseSwatchBrush(_session.Brief.AccentColorHex);
        }

        private static Brush TryParseSwatchBrush(string hex)
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                string raw = hex.Trim();
                if (!raw.StartsWith("#"))
                    raw = "#" + raw;
                try
                {
                    object parsed = ColorConverter.ConvertFromString(raw); // plugin-lint: allow-canvas-color
                    if (parsed is Color)
                    {
                        SolidColorBrush b = new SolidColorBrush((Color)parsed); // plugin-lint: allow-canvas-color
                        b.Freeze();
                        return b;
                    }
                }
                catch
                {
                }
            }
            return UiTheme.Brush("InputBg");
        }

        // ==================== Canvas Rendering, Zoom & Pan ====================

        private void RefreshPreviewCanvas(bool resetViewport)
        {
            string caption;
            byte[] imageBytes = _session.GetActiveCanvasImageBytes(out caption);

            if (imageBytes == null || imageBytes.Length == 0)
            {
                _currentCanvasBitmap = null;
                _lastDecodedCanvasBytes = null;
                if (_previewImage != null) _previewImage.Source = null;
                if (_artworkFrame != null) _artworkFrame.Visibility = Visibility.Collapsed;
                if (_emptyStatePanel != null) _emptyStatePanel.Visibility = Visibility.Visible;

                if (_session.ViewMode == PackagingGenerationMode.Studio3DMockup)
                {
                    if (_emptyStateTitle != null) _emptyStateTitle.Text = "暂无 3D 预览图";
                    if (_emptyStateSubtitle != null)
                        _emptyStateSubtitle.Text = "当前版本重点聚焦 2D 刀线平面包装设计；你可以切回「刀线平面稿」体验矢量排版、认证图标库与中转站 AI 生图。";
                }
                else
                {
                    if (_emptyStateTitle != null) _emptyStateTitle.Text = "同步刀线开始 2D 平面包装设计";
                    if (_emptyStateSubtitle != null)
                        _emptyStateSubtitle.Text = "一键读取当前「包装刀线」结构，自由输入设计提示词并勾选认证图标，即时生成刀线平面排版或调用中转 API（默认 gpt-image-2.6）生成高清包装稿。";
                }

                if (_canvasMetaText != null)
                {
                    _canvasMetaText.Text = "滚轮缩放 (25%–500%) · 拖拽平移 · 双击复位";
                    _canvasMetaText.ToolTip = _canvasMetaText.Text;
                }
                UpdateZoomLabel();
                return;
            }

            if (!ReferenceEquals(imageBytes, _lastDecodedCanvasBytes))
            {
                _currentCanvasBitmap = PackagingDesignSession.DecodeBitmapSource(imageBytes, 0);
                _lastDecodedCanvasBytes = imageBytes;
            }

            if (_previewImage != null)
                _previewImage.Source = _currentCanvasBitmap;
            if (_artworkFrame != null)
                _artworkFrame.Visibility = _currentCanvasBitmap != null ? Visibility.Visible : Visibility.Collapsed;
            if (_emptyStatePanel != null)
                _emptyStatePanel.Visibility = _currentCanvasBitmap != null ? Visibility.Collapsed : Visibility.Visible;

            if (_canvasMetaText != null)
            {
                string meta = string.IsNullOrWhiteSpace(caption) ? "就绪 · 滚轮缩放 · 拖拽平移" : caption;
                _canvasMetaText.Text = meta;
                _canvasMetaText.ToolTip = meta;
            }

            if (resetViewport)
            {
                _session.Zoom = 1.0;
                _session.Pan = new Vector(0, 0);
            }
            LayoutCanvasArtwork();
            UpdateZoomLabel();
        }

        private void LayoutCanvasArtwork()
        {
            if (_previewViewport == null || _artworkFrame == null || _currentCanvasBitmap == null)
                return;

            double vw = _previewViewport.ActualWidth;
            double vh = _previewViewport.ActualHeight;
            if (vw < 20 || vh < 20)
                return;

            double imgW = _currentCanvasBitmap.PixelWidth;
            double imgH = _currentCanvasBitmap.PixelHeight;
            if (imgW <= 0 || imgH <= 0)
                return;

            double pad = 28.0;
            double availW = Math.Max(40.0, vw - pad * 2.0);
            double availH = Math.Max(40.0, vh - pad * 2.0);

            double fitScale = Math.Min(availW / imgW, availH / imgH);
            double drawW = Math.Max(20.0, imgW * fitScale * _session.Zoom);
            double drawH = Math.Max(20.0, imgH * fitScale * _session.Zoom);

            _artworkFrame.Width = drawW;
            _artworkFrame.Height = drawH;

            double left = Math.Round((vw - drawW) * 0.5 + _session.Pan.X);
            double top = Math.Round((vh - drawH) * 0.5 + _session.Pan.Y);
            Canvas.SetLeft(_artworkFrame, left);
            Canvas.SetTop(_artworkFrame, top);

            _lastArtboardViewportRect = new Rect(left, top, drawW, drawH);
            if (_collabCanvas != null)
                _collabCanvas.SetArtboardViewportRect(_lastArtboardViewportRect);

            UpdateZoomLabel();
        }

        private void FitView()
        {
            _session.Zoom = 1.0;
            _session.Pan = new Vector(0, 0);
            LayoutCanvasArtwork();
        }

        private void ApplyZoom(double factor, Point? cursorInViewport)
        {
            if (_previewViewport == null)
                return;

            double oldZoom = _session.Zoom;
            double newZoom = Math.Max(0.25, Math.Min(5.0, oldZoom * factor));
            if (Math.Abs(newZoom - oldZoom) < 0.0001)
                return;

            if (cursorInViewport.HasValue)
            {
                double vw = _previewViewport.ActualWidth;
                double vh = _previewViewport.ActualHeight;
                double cx = cursorInViewport.Value.X - vw * 0.5;
                double cy = cursorInViewport.Value.Y - vh * 0.5;
                double ratio = newZoom / oldZoom;
                double nextPanX = cx - (cx - _session.Pan.X) * ratio;
                double nextPanY = cy - (cy - _session.Pan.Y) * ratio;
                _session.Pan = new Vector(nextPanX, nextPanY);
            }

            _session.Zoom = newZoom;
            LayoutCanvasArtwork();
        }

        private void UpdateZoomLabel()
        {
            if (_zoomLabel != null)
                _zoomLabel.Text = Math.Round(_session.Zoom * 100.0).ToString(CultureInfo.InvariantCulture) + "%";
        }

        private void OnViewportMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_currentCanvasBitmap == null) return;
            double factor = e.Delta > 0 ? 1.15 : (1.0 / 1.15);
            Point pt = e.GetPosition(_previewViewport);
            ApplyZoom(factor, pt);
            e.Handled = true;
        }

        private void OnViewportMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_currentCanvasBitmap == null) return;
            if (e.ClickCount == 2)
            {
                FitView();
                e.Handled = true;
                return;
            }
            _isDraggingCanvas = true;
            _dragAnchor = e.GetPosition(_previewViewport);
            _previewViewport.CaptureMouse();
            e.Handled = true;
        }

        private void OnViewportMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDraggingCanvas) return;
            Point cur = e.GetPosition(_previewViewport);
            Vector delta = cur - _dragAnchor;
            _dragAnchor = cur;
            _session.Pan = new Vector(_session.Pan.X + delta.X, _session.Pan.Y + delta.Y);
            LayoutCanvasArtwork();
        }

        private void OnViewportMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDraggingCanvas) return;
            _isDraggingCanvas = false;
            if (_previewViewport.IsMouseCaptured)
                _previewViewport.ReleaseMouseCapture();
        }

        // ==================== Thumbnail Gallery Strip ====================

        private void RebuildGalleryStrip()
        {
            if (_galleryStripPanel == null)
                return;

            _galleryStripPanel.Children.Clear();
            IList<PackagingDesignResult> items = _session.Gallery;
            if (_galleryCountText != null)
                _galleryCountText.Text = items.Count + " 张";
            if (_galleryEmptyText != null)
                _galleryEmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            for (int i = 0; i < items.Count; i++)
            {
                PackagingDesignResult rec = items[i];
                bool isSelected = ReferenceEquals(_session.SelectedResult, rec);

                Border card = new Border
                {
                    Width = 96,
                    Padding = new Thickness(4),
                    Margin = new Thickness(0, 0, 8, 0),
                    BorderThickness = new Thickness(isSelected ? 1.5 : 1.0),
                    Cursor = Cursors.Hand,
                    SnapsToDevicePixels = true
                };
                card.SetResourceReference(Border.CornerRadiusProperty, "RadiusInner");
                card.SetResourceReference(Border.BackgroundProperty, isSelected ? "SelectedBg" : "DrawerSurfaceBg");
                card.SetResourceReference(Border.BorderBrushProperty, isSelected ? "FocusRingBrush" : "BorderBrushSubtle");

                Grid cardGrid = new Grid();
                cardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
                cardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                Border thumbBox = new Border
                {
                    CornerRadius = new CornerRadius(0),
                    ClipToBounds = true
                };
                thumbBox.SetResourceReference(Border.BackgroundProperty, "CanvasBg");
                byte[] thumbBytes = PackagingDesignSession.ReadResultBytes(rec);
                BitmapSource thumbBmp = PackagingDesignSession.DecodeBitmapSource(thumbBytes, 140);
                if (thumbBmp != null)
                {
                    Image img = new Image
                    {
                        Source = thumbBmp,
                        Stretch = Stretch.Uniform
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    thumbBox.Child = img;
                }
                Grid.SetRow(thumbBox, 0);
                cardGrid.Children.Add(thumbBox);

                Button delBtn = new Button
                {
                    Width = 18,
                    Height = 18,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2, 2, 0),
                    ToolTip = "移除此条历史记录"
                };
                delBtn.SetResourceReference(FrameworkElement.StyleProperty, "IconButtonCompact");
                UiTheme.ConfigureIconButton(delBtn, "IconGeoClose", 9, "删除历史缩略图", null, "IconDefaultBrush");
                string delId = rec.Id;
                delBtn.Click += delegate(object s, RoutedEventArgs ev)
                {
                    ev.Handled = true;
                    _session.DeleteGalleryItem(delId);
                };
                Grid.SetRow(delBtn, 0);
                cardGrid.Children.Add(delBtn);

                string tag = rec.Mode == PackagingGenerationMode.Studio3DMockup
                    ? "3D 预览"
                    : (rec.IsOfflineLayout ? "2D 排版" : "2D AI");
                TextBlock meta = new TextBlock
                {
                    Text = tag + " · " + rec.Timestamp.ToString("HH:mm", CultureInfo.InvariantCulture),
                    FontSize = 10.5,
                    Margin = new Thickness(2, 3, 2, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                meta.SetResourceReference(TextBlock.ForegroundProperty, isSelected ? "TextPrimaryBrush" : "TextMutedBrush");
                Grid.SetRow(meta, 1);
                cardGrid.Children.Add(meta);

                card.Child = cardGrid;
                string pickId = rec.Id;
                card.MouseLeftButtonDown += delegate
                {
                    _session.SelectGalleryItem(pickId);
                };

                _galleryStripPanel.Children.Add(card);
            }
        }

        // ==================== References Tab ====================

        private void UpdateDielineRefPreview()
        {
            if (_session.HasDieline)
            {
                if (_dielineRefTitle != null)
                    _dielineRefTitle.Text = _session.FormatDielineBadgeText();
                if (_dielineRefMeta != null)
                    _dielineRefMeta.Text = "展开 " + PackagingDesignSession.FormatMm(_session.Dieline.FlatWidthMm)
                        + "×" + PackagingDesignSession.FormatMm(_session.Dieline.FlatHeightMm) + " mm";

                byte[] bp = _session.Dieline.BlueprintPngBytes;
                if (bp != null && bp.Length > 0 && !ReferenceEquals(bp, _lastDecodedBlueprintBytes))
                {
                    _lastDecodedBlueprintBytes = bp;
                    if (_dielineBlueprintThumb != null)
                        _dielineBlueprintThumb.Source = PackagingDesignSession.DecodeBitmapSource(bp, 140);
                }
            }
            else
            {
                _lastDecodedBlueprintBytes = null;
                if (_dielineBlueprintThumb != null) _dielineBlueprintThumb.Source = null;
                if (_dielineRefTitle != null) _dielineRefTitle.Text = "尚未同步刀线结构图";
                if (_dielineRefMeta != null) _dielineRefMeta.Text = "点击右侧「同步」或顶部「导入刀线.json」";
            }
        }

        private void RebuildReferenceLists()
        {
            RebuildRoleRefList(ReferenceImageRole.ProductPhoto, _productPhotoListPanel, _productPhotoCountText, "产品图");
            RebuildRoleRefList(ReferenceImageRole.BrandLogo, _logoListPanel, _logoCountText, "Logo");
            RebuildRoleRefList(ReferenceImageRole.StyleReference, _styleRefListPanel, _styleRefCountText, "风格参考");
        }

        private void RebuildRoleRefList(ReferenceImageRole role, StackPanel host, TextBlock countLabel, string roleTag)
        {
            if (host == null) return;
            host.Children.Clear();

            List<ReferenceImageItem> items = _session.GetReferenceImagesByRole(role);
            if (countLabel != null)
                countLabel.Text = items.Count + " 张";

            for (int i = 0; i < items.Count; i++)
            {
                ReferenceImageItem item = items[i];
                Border rowBorder = new Border
                {
                    Padding = new Thickness(6),
                    Margin = new Thickness(0, 0, 0, 6),
                    BorderThickness = new Thickness(1)
                };
                rowBorder.SetResourceReference(Border.CornerRadiusProperty, "RadiusInner");
                rowBorder.SetResourceReference(Border.BackgroundProperty, "DrawerSurfaceBg");
                rowBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Border thumbWrap = new Border
                {
                    Width = 42,
                    Height = 42,
                    CornerRadius = new CornerRadius(0),
                    Margin = new Thickness(0, 0, 8, 0),
                    ClipToBounds = true
                };
                thumbWrap.SetResourceReference(Border.BackgroundProperty, "CanvasBg");
                BitmapSource bmp = !string.IsNullOrWhiteSpace(item.FilePath)
                    ? PackagingDesignSession.DecodeBitmapFromFile(item.FilePath, 96)
                    : PackagingDesignSession.DecodeBitmapSource(item.InlineBytes, 96);
                if (bmp != null)
                {
                    Image img = new Image { Source = bmp, Stretch = Stretch.Uniform };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    thumbWrap.Child = img;
                }
                Grid.SetColumn(thumbWrap, 0);
                g.Children.Add(thumbWrap);

                StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                TextBlock nameText = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(item.Label) ? Path.GetFileName(item.FilePath) : item.Label,
                    FontSize = 12,
                    FontWeight = FontWeights.Medium,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                nameText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                info.Children.Add(nameText);

                string sub = roleTag;
                if (item.PixelWidth > 0 && item.PixelHeight > 0)
                    sub += " · " + item.PixelWidth + "×" + item.PixelHeight;
                TextBlock subText = new TextBlock
                {
                    Text = sub,
                    FontSize = 11,
                    Margin = new Thickness(0, 2, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                subText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                info.Children.Add(subText);
                Grid.SetColumn(info, 1);
                g.Children.Add(info);

                Button delBtn = new Button
                {
                    Width = 26,
                    Height = 26,
                    Margin = new Thickness(6, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "移除参考图"
                };
                delBtn.SetResourceReference(FrameworkElement.StyleProperty, "IconButtonCompact");
                UiTheme.ConfigureIconButton(delBtn, "IconGeoTrash", 12, "移除参考图", null, "IconMutedBrush");
                string capturedId = item.Id;
                delBtn.Click += delegate
                {
                    _session.RemoveReferenceImage(capturedId);
                };
                Grid.SetColumn(delBtn, 2);
                g.Children.Add(delBtn);

                rowBorder.Child = g;
                host.Children.Add(rowBorder);
            }
        }

        private void PromptAddReferenceImages(ReferenceImageRole role, bool multiSelect)
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "选择" + ReferenceImageItem.GetRoleDisplayName(role);
            dlg.Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp|所有文件 (*.*)|*.*";
            dlg.Multiselect = multiSelect;
            if (dlg.ShowDialog() != true)
                return;

            int added = 0;
            for (int i = 0; i < dlg.FileNames.Length; i++)
            {
                try
                {
                    _session.AddReferenceImage(dlg.FileNames[i], role);
                    added++;
                }
                catch
                {
                }
            }
            if (added > 0)
            {
                if (_session.HasDieline && _session.ViewMode == PackagingGenerationMode.FlatDielineArtwork)
                    TriggerFlatRefreshWithCollab(true);
                _session.NotifyToast("已添加 " + added + " 张" + ReferenceImageItem.GetRoleDisplayName(role), ToastLevel.Success);
            }
        }

        private void WireRoleDropCard(Border card, ReferenceImageRole role)
        {
            if (card == null) return;
            card.PreviewDragOver += delegate(object s, DragEventArgs e)
            {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    e.Handled = true;
                }
            };
            card.Drop += delegate(object s, DragEventArgs e)
            {
                if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop))
                    return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length == 0) return;

                int added = 0;
                for (int i = 0; i < files.Length; i++)
                {
                    if (ReferenceImageItem.IsSupportedImageFile(files[i]))
                    {
                        try
                        {
                            _session.AddReferenceImage(files[i], role);
                            added++;
                        }
                        catch
                        {
                        }
                    }
                }
                if (added > 0)
                {
                    if (_session.HasDieline && _session.ViewMode == PackagingGenerationMode.FlatDielineArtwork)
                        TriggerFlatRefreshWithCollab(true);
                    _session.NotifyToast("已添加 " + added + " 张" + ReferenceImageItem.GetRoleDisplayName(role), ToastLevel.Success);
                }
                e.Handled = true;
            };
        }

        // ==================== Generate Tab ====================

        private void UpdateGenerateTabControls()
        {
            bool is3D = _session.Brief.Mode == PackagingGenerationMode.Studio3DMockup;
            if (_angleSection != null)
                _angleSection.Visibility = is3D ? Visibility.Visible : Visibility.Collapsed;
            UpdatePromptBoxPreview();
        }

        private void SetVariantCountFromUi(int count)
        {
            if (_syncingUi) return;
            _session.Brief.VariantCount = count;
            SyncOutputDirAndFooterUi();
        }

        private void UpdatePromptBoxPreview()
        {
            if (_promptPreviewBox == null) return;
            string displayPrompt = _userEditedCompiledPrompt && !string.IsNullOrWhiteSpace(_compiledPromptOverride)
                ? _compiledPromptOverride
                : _session.BuildAutoPrompt();

            bool prev = _syncingUi;
            _syncingUi = true;
            try
            {
                if (!string.Equals(_promptPreviewBox.Text, displayPrompt, StringComparison.Ordinal))
                    _promptPreviewBox.Text = displayPrompt;
            }
            finally
            {
                _syncingUi = prev;
            }
        }

        private void UpdateGenerateApiStatusCard()
        {
            if (_apiStatusBanner == null) return;

            bool ready = _session.HasEffectiveApiKey();
            PackagingProviderPresetInfo preset = PackagingApiConfigStore.GetPreset(_session.ApiConfig.ProviderPreset);
            string model = string.IsNullOrWhiteSpace(_session.ApiConfig.Model)
                ? PackagingApiConfigStore.DefaultImageModel
                : _session.ApiConfig.Model.Trim();
            string providerLabel = preset != null && !string.IsNullOrWhiteSpace(preset.DisplayName)
                ? preset.DisplayName
                : (_session.ApiConfig.ProviderPreset ?? "中转站");

            if (ready)
            {
                _apiStatusBanner.SetResourceReference(Border.BackgroundProperty, "SuccessSoftBrush");
                _apiStatusBanner.SetResourceReference(Border.BorderBrushProperty, "SuccessBorderBrush");
                if (_genApiStatusIcon != null)
                    _genApiStatusIcon.Child = UiTheme.BuildStrokeIcon("IconGeoCheckCircle", 16, "SuccessBrush");

                if (_genApiStatusTitle != null)
                    _genApiStatusTitle.Text = "生图 API 已就绪 · " + model;
                if (_genApiStatusDetail != null)
                    _genApiStatusDetail.Text = providerLabel + "（" + _session.ResolveEffectiveApiKeySource() + "）";
                if (_openImageApiSettingsBtn != null)
                    _openImageApiSettingsBtn.Content = "更改设置";
            }
            else
            {
                _apiStatusBanner.SetResourceReference(Border.BackgroundProperty, "WarningSoftBrush");
                _apiStatusBanner.SetResourceReference(Border.BorderBrushProperty, "WarningBorderBrush");
                if (_genApiStatusIcon != null)
                    _genApiStatusIcon.Child = UiTheme.BuildStrokeIcon("IconGeoAlert", 16, "WarningBrush");
                if (_genApiStatusTitle != null)
                    _genApiStatusTitle.Text = "未配置生图 API Key";
                if (_genApiStatusDetail != null)
                    _genApiStatusDetail.Text = "离线 2D 排版仍可正常使用 · 可前往「设置 → AI → 生图 API」配置";
                if (_openImageApiSettingsBtn != null)
                    _openImageApiSettingsBtn.Content = "前往设置配置";
            }
        }

        // ==================== Primary Actions & Export ====================

        private void HandleSyncDielineClick()
        {
            bool ok = _session.TrySyncActiveDieline(true, false);
            if (ok)
            {
                HideBanner();
                FitView();
                PlayCollabShowcaseOnCanvas(false);
            }
            else
            {
                ShowBanner("未检测到已打开的包装刀线，可先前往「包装刀线」生成盒型，或导入本地 .json 刀线文件。", ToastLevel.Warning, "导入刀线.json", delegate { PromptImportDielineJson(); });
            }
        }

        private void PromptImportDielineJson()
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "选择包装刀线参数文件 (.json)";
            dlg.Filter = "包装刀线参数 (*.json)|*.json|所有文件 (*.*)|*.*";
            if (dlg.ShowDialog() != true)
                return;

            if (_session.LoadDielineFromJsonFile(dlg.FileName, true, false))
            {
                HideBanner();
                FitView();
                PlayCollabShowcaseOnCanvas(false);
            }
        }

        private async void HandlePrimaryGenerateClick()
        {
            if (_session.IsBusy)
            {
                _session.CancelWork();
                if (_collabCanvas != null)
                    _collabCanvas.StopImmediate();
                _session.NotifyToast("正在停止当前生图任务…", ToastLevel.Info);
                return;
            }

            ReadContentInputsIntoBrief();
            _session.ReloadApiConfigFromDisk();

            if (!_session.HasEffectiveApiKey())
            {
                ShowBanner("尚未配置生图 API 密钥，请前往「设置 → AI → 生图 API」填入中转 Key（默认模型 gpt-image-2.6）后重试。", ToastLevel.Warning, "前往设置配置", delegate
                {
                    _session.OpenUnifiedImageApiSettings();
                });
                _session.NotifyToast("尚未配置生图 API Key，请在「设置 → AI → 生图 API」中配置", ToastLevel.Warning);
                _session.OpenUnifiedImageApiSettings();
                return;
            }

            HideBanner();

            // Launch live 60fps 4-cursor collaborative drawing over the visible artboard!
            SyncReduceMotionToCollabCanvas();
            if (_session.LatestFlatRender == null && _session.HasDieline)
            {
                _session.RenderOfflineFlatPreview(false, true);
                FitView();
            }
            LayoutCanvasArtwork();
            if (_collabCanvas != null)
            {
                _collabCanvas.SetArtboardViewportRect(ResolveArtboardViewportRect());
                _collabCanvas.StartLiveAiMode(
                    _session.Dieline,
                    ComputeCurrentNormalizedDielineRect(),
                    _session.GetActiveDesignTitleForCollab(),
                    _session.GetActiveCertificationCodes(),
                    delegate { _session.CancelWork(); });
            }

            string promptOverride = _userEditedCompiledPrompt && !string.IsNullOrWhiteSpace(_compiledPromptOverride)
                ? _compiledPromptOverride
                : null;

            ImageGenerationResponse resp = await _session.GenerateAiAsync(null, CancellationToken.None, promptOverride);
            if (_detached) return;

            if (resp != null && resp.Success)
            {
                if (_collabCanvas != null && _collabCanvas.IsAnimating)
                {
                    _collabCanvas.FinishWithReveal(
                        delegate
                        {
                            if (!_detached)
                            {
                                RefreshPreviewCanvas(true);
                                RebuildGalleryStrip();
                            }
                        },
                        null);
                }
                else
                {
                    FitView();
                }

                string note = !string.IsNullOrWhiteSpace(resp.AssistantNote) ? (" · " + resp.AssistantNote) : "";
                _session.NotifyToast("已生成 " + (resp.Images != null ? resp.Images.Count : 0) + " 张包装设计稿" + note, ToastLevel.Success);
            }
            else
            {
                if (_collabCanvas != null)
                    _collabCanvas.StopImmediate();
                if (resp != null && !string.IsNullOrWhiteSpace(resp.ErrorMessage))
                {
                    ShowBanner("生图未完成：" + resp.ErrorMessage, ToastLevel.Error, "检查生图 API 设置", delegate { _session.OpenUnifiedImageApiSettings(); });
                    _session.NotifyToast(resp.ErrorMessage, ToastLevel.Error);
                }
            }
        }

        private void HandleExportFlatClick()
        {
            try
            {
                ReadContentInputsIntoBrief();
                PackagingExportResult res = _session.ExportFlatPackageNow();
                if (res != null)
                {
                    ShowBanner("已导出平面稿 PNG 与含矢量认证图标的 1:1 mm SVG 至：" + res.OutputDirectory, ToastLevel.Success, "打开目录", delegate { _session.OpenFolderPath(res.OutputDirectory); });
                    _session.NotifyToast("已导出平面稿 PNG/SVG（" + res.WrittenFiles.Count + " 个文件）", ToastLevel.Success);
                }
            }
            catch (Exception ex)
            {
                _session.NotifyToast("导出平面稿失败：" + ex.Message, ToastLevel.Error);
            }
        }

        private void HandleExportCurrentClick()
        {
            try
            {
                PackagingExportResult res = _session.ExportCurrentPreviewNow();
                if (res != null)
                {
                    ShowBanner("已导出当前设计图至：" + res.OutputDirectory, ToastLevel.Success, "打开目录", delegate { _session.OpenFolderPath(res.OutputDirectory); });
                    _session.NotifyToast("已导出当前设计图", ToastLevel.Success);
                }
            }
            catch (Exception ex)
            {
                _session.NotifyToast("导出失败：" + ex.Message, ToastLevel.Error);
            }
        }

        private void PromptChooseOutputFolder()
        {
            using (Forms.FolderBrowserDialog dlg = new Forms.FolderBrowserDialog())
            {
                dlg.Description = "选择包装设计输出根目录";
                if (!string.IsNullOrWhiteSpace(_session.OutputRoot) && Directory.Exists(_session.OutputRoot))
                    dlg.SelectedPath = _session.OutputRoot;
                if (dlg.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    _session.OutputRoot = dlg.SelectedPath;
                    SyncOutputDirAndFooterUi();
                    _session.NotifyToast("已更新本任务输出目录", ToastLevel.Info);
                }
            }
        }

        private void SyncOutputDirAndFooterUi()
        {
            string dir = _session.GetPackagingOutputRoot();
            if (_outputDirLabel != null)
                _outputDirLabel.Text = ShortenMiddle(dir, 36);
            if (_outputDirCompactBtn != null)
                _outputDirCompactBtn.ToolTip = "当前输出目录：" + dir + "\n点击更改输出目录";

            if (_footerSummaryText != null)
            {
                List<string> segs = new List<string>();
                if (_session.HasDieline)
                    segs.Add((_session.Dieline.BoxCode ?? "刀线") + " " + PackagingDesignSession.FormatDimensions(_session.Dieline));
                else
                    segs.Add("未同步刀线");
                int certCount = _session.Brief != null ? _session.Brief.GetEffectiveCertificationIds().Count : 0;
                segs.Add(certCount + " 项认证");
                segs.Add(_session.ApiConfig.Model ?? PackagingApiConfigStore.DefaultImageModel);
                _footerSummaryText.Text = string.Join(" · ", segs.ToArray());
            }
        }

        private void UpdateBusyAndCtaState()
        {
            bool busy = _session.IsBusy;
            if (busy)
            {
                if (_generatePrimaryBtn != null)
                    _generatePrimaryBtn.SetResourceReference(FrameworkElement.StyleProperty, "DangerButton");
                if (_generatePrimaryIcon != null)
                    _generatePrimaryIcon.Content = UiTheme.BuildStrokeIcon("IconGeoStop", 14, "TextOnDangerBrush");
                if (_generatePrimaryLabel != null)
                    _generatePrimaryLabel.Text = "停止生成";
            }
            else
            {
                if (_generatePrimaryBtn != null)
                    _generatePrimaryBtn.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
                if (_generatePrimaryIcon != null)
                    _generatePrimaryIcon.Content = UiTheme.BuildStrokeIcon("IconGeoSparkle", 15, "PrimaryBtnFg");
                if (_generatePrimaryLabel != null)
                {
                    _generatePrimaryLabel.Text = _session.Brief.Mode == PackagingGenerationMode.FlatDielineArtwork
                        ? "AI 生成刀线平面稿"
                        : "AI 生成 3D 预览";
                }
            }
        }

        // ==================== Drag & Drop, Banner, Responsive Layout, Cleanup ====================

        private void OnViewPreviewDragOver(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (_session.CanAcceptFiles(files))
                {
                    e.Effects = DragDropEffects.Copy;
                    if (_dropOverlay != null) _dropOverlay.Visibility = Visibility.Visible;
                    e.Handled = true;
                    return;
                }
            }
            e.Effects = DragDropEffects.None;
        }

        private void OnViewDragLeave(object sender, DragEventArgs e)
        {
            if (_dropOverlay != null)
                _dropOverlay.Visibility = Visibility.Collapsed;
        }

        private void OnViewDrop(object sender, DragEventArgs e)
        {
            if (_dropOverlay != null)
                _dropOverlay.Visibility = Visibility.Collapsed;

            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop))
                return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (_session.CanAcceptFiles(files))
            {
                _session.AcceptFiles(files);
                e.Handled = true;
            }
        }

        private void ShowBanner(string message, ToastLevel level, string actionText, Action onAction)
        {
            if (_bannerHost == null) return;
            _bannerHost.Visibility = Visibility.Visible;
            _banner.Show(message, level, actionText, onAction, true);
        }

        private void HideBanner()
        {
            _banner.Hide();
            if (_bannerHost != null)
                _bannerHost.Visibility = Visibility.Collapsed;
        }

        private void UpdateResponsiveLayout()
        {
            if (_rightPanelCol == null || _rightPanel == null)
                return;

            double width = ActualWidth;
            bool nextNarrow = width > 10 && width < NarrowBreakpoint;
            _narrowMode = nextNarrow;

            if (_narrowMode)
            {
                _rightPanelCol.Width = new GridLength(0);
                Grid.SetColumn(_rightPanel, 0);
                Grid.SetColumnSpan(_rightPanel, 2);
                _rightPanel.HorizontalAlignment = HorizontalAlignment.Right;
                _rightPanel.Width = Math.Min(364.0, Math.Max(290.0, width - 32.0));
                _rightPanel.Visibility = _session.IsRightPanelOpen ? Visibility.Visible : Visibility.Collapsed;
                if (_drawerBackdrop != null)
                    _drawerBackdrop.Visibility = _session.IsRightPanelOpen ? Visibility.Visible : Visibility.Collapsed;
                if (_closeDrawerBtn != null)
                    _closeDrawerBtn.Visibility = Visibility.Visible;
            }
            else
            {
                Grid.SetColumn(_rightPanel, 1);
                Grid.SetColumnSpan(_rightPanel, 1);
                _rightPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
                _rightPanel.Width = double.NaN;
                _rightPanelCol.Width = _session.IsRightPanelOpen ? new GridLength(364.0) : new GridLength(0);
                _rightPanel.Visibility = _session.IsRightPanelOpen ? Visibility.Visible : Visibility.Collapsed;
                if (_drawerBackdrop != null)
                    _drawerBackdrop.Visibility = Visibility.Collapsed;
                if (_closeDrawerBtn != null)
                    _closeDrawerBtn.Visibility = Visibility.Collapsed;
            }
        }

        private void OnThemeChanged(bool isDark)
        {
            if (_detached) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_detached) return;
                RebuildCertIconTiles();
                UpdateGenerateApiStatusCard();
                UpdateBusyAndCtaState();
                RebuildGalleryStrip();
            }));
        }

        internal void DetachFromSession()
        {
            if (_detached) return;
            _detached = true;
            if (_collabCanvas != null)
                _collabCanvas.StopImmediate();
            UiTheme.ThemeChanged -= OnThemeChanged;
            _session.SessionUpdated -= OnSessionUpdated;
        }

        // ==================== Small UI Helpers ====================

        private static void SetTextIfDifferent(TextBox box, string value)
        {
            if (box == null) return;
            string next = value ?? "";
            if (!string.Equals(box.Text, next, StringComparison.Ordinal))
                box.Text = next;
        }

        private static void SelectComboByTag(ComboBox combo, string tagValue)
        {
            if (combo == null || string.IsNullOrWhiteSpace(tagValue)) return;
            for (int i = 0; i < combo.Items.Count; i++)
            {
                ComboBoxItem item = combo.Items[i] as ComboBoxItem;
                if (item != null && item.Tag is string && string.Equals((string)item.Tag, tagValue, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }

        private static void SelectComboByString(ComboBox combo, string text)
        {
            if (combo == null || string.IsNullOrWhiteSpace(text)) return;
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (string.Equals(Convert.ToString(combo.Items[i], CultureInfo.InvariantCulture), text, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }

        private static string ShortenMiddle(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLen)
                return text ?? "";
            int keep = Math.Max(6, (maxLen - 1) / 2);
            return text.Substring(0, keep) + "…" + text.Substring(text.Length - keep);
        }
    }
}
