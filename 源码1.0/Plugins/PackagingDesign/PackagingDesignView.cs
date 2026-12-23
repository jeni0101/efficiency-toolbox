using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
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
    /// 遵循提效工具箱 1.0 视觉令牌、双主题动态资源、直角原稿画布与零私有模板规范。
    /// </summary>
    public sealed class PackagingDesignView : UserControl
    {
        private const double NarrowBreakpoint = 820.0;

        private readonly PackagingDesignSession _session;
        private readonly UserControl _root;
        private readonly InlineBanner _banner;
        private readonly LoadingOverlay _loadingOverlay;

        private readonly Dictionary<string, Button> _categoryChipBtns = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        private readonly ImageApiProtocol[] _protocolOrder = new ImageApiProtocol[]
        {
            ImageApiProtocol.GeminiNative,
            ImageApiProtocol.OpenAiCompat,
            ImageApiProtocol.DoubaoSeedream,
            ImageApiProtocol.DashScopeWanx,
            ImageApiProtocol.OpenAiChatImage
        };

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
        private Border _bannerHost;

        // Preview canvas controls
        private Border _previewViewport;
        private Canvas _artworkCanvas;
        private Border _artworkFrame;
        private Image _previewImage;
        private Border _emptyStatePanel;
        private TextBlock _emptyStateTitle;
        private TextBlock _emptyStateSubtitle;
        private Button _emptySyncBtn;
        private Button _emptyQuickFlatBtn;
        private Border _dropOverlay;
        private Grid _loadingOverlayHost;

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

        // Right 4-tab navigation
        private RadioButton _tabContent;
        private RadioButton _tabRefs;
        private RadioButton _tabGenerate;
        private RadioButton _tabApi;
        private StackPanel _panelContent;
        private StackPanel _panelRefs;
        private StackPanel _panelGenerate;
        private StackPanel _panelApi;
        private ScrollViewer _paramsScroll;

        // Tab 1: Content
        private Button _fillCategorySampleBtn;
        private WrapPanel _categoryChipsPanel;
        private TextBox _productNameBox;
        private TextBox _modelCodeBox;
        private TextBox _brandNameBox;
        private TextBox _taglineBox;
        private TextBox _sellingPointsBox;
        private TextBox _specSummaryBox;
        private ComboBox _visualStyleCombo;
        private TextBlock _visualStyleDescText;
        private WrapPanel _colorSwatchesPanel;
        private Border _primaryColorPreview;
        private TextBox _primaryColorBox;
        private Border _accentColorPreview;
        private TextBox _accentColorBox;
        private CheckBox _includeComplianceCheck;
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
        private Border _genApiStatusCard;
        private Border _genApiStatusIcon;
        private TextBlock _genApiStatusTitle;
        private TextBlock _genApiStatusDetail;
        private Button _jumpToApiTabBtn;
        private RadioButton _genMode3DBtn;
        private RadioButton _genModeFlatBtn;
        private StackPanel _angleSection;
        private ComboBox _renderAngleCombo;
        private ComboBox _aspectRatioCombo;
        private ComboBox _outputSizeCombo;
        private RadioButton _variant1Btn;
        private RadioButton _variant2Btn;
        private RadioButton _variant3Btn;
        private RadioButton _variant4Btn;
        private Button _autoBuildPromptBtn;
        private Button _clearCustomPromptBtn;
        private TextBox _promptPreviewBox;

        // Tab 4: API
        private ComboBox _apiPresetCombo;
        private TextBlock _apiPresetNotesText;
        private ComboBox _apiProtocolCombo;
        private TextBox _apiBaseUrlBox;
        private TextBox _apiModelBox;
        private WrapPanel _apiModelChipsPanel;
        private PasswordBox _apiKeyPasswordBox;
        private Button _clearApiKeyBtn;
        private TextBlock _apiKeyStatusText;
        private CheckBox _reuseMainAiKeyCheck;
        private TextBlock _mainAiKeyHintText;
        private TextBox _apiTimeoutBox;
        private Border _apiResultBanner;
        private TextBlock _apiResultBannerText;
        private Button _testApiBtn;
        private Button _saveApiConfigBtn;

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
        private bool _pendingClearApiKey;
        private bool _isTestingApi;
        private CancellationTokenSource _apiTestCts;
        private BitmapSource _currentCanvasBitmap;
        private byte[] _lastDecodedCanvasBytes;
        private byte[] _lastDecodedBlueprintBytes;

        public PackagingDesignSession Session { get { return _session; } }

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
            _loadingOverlay = new LoadingOverlay();

            ResolveElements();
            ConfigureIcons();
            PopulateStaticControls();
            WireEvents();

            UiTheme.ThemeChanged += OnThemeChanged;
            _session.SessionUpdated += OnSessionUpdated;

            SyncAllFromSession(true);
            SyncApiTabFromConfig();
            UpdateResponsiveLayout();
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
            _bannerHost = Find<Border>("BannerHost");
            if (_bannerHost != null) _bannerHost.Child = _banner;

            _previewViewport = Find<Border>("PreviewViewport");
            _artworkCanvas = Find<Canvas>("ArtworkCanvas");
            _artworkFrame = Find<Border>("ArtworkFrame");
            _previewImage = Find<Image>("PreviewImage");
            _emptyStatePanel = Find<Border>("EmptyStatePanel");
            _emptyStateTitle = Find<TextBlock>("EmptyStateTitle");
            _emptyStateSubtitle = Find<TextBlock>("EmptyStateSubtitle");
            _emptySyncBtn = Find<Button>("EmptySyncBtn");
            _emptyQuickFlatBtn = Find<Button>("EmptyQuickFlatBtn");
            _dropOverlay = Find<Border>("DropOverlay");
            _loadingOverlayHost = Find<Grid>("LoadingOverlayHost");
            if (_loadingOverlayHost != null)
                _loadingOverlayHost.Children.Add(_loadingOverlay);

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
            _tabApi = Find<RadioButton>("TabApi");
            _panelContent = Find<StackPanel>("PanelContent");
            _panelRefs = Find<StackPanel>("PanelRefs");
            _panelGenerate = Find<StackPanel>("PanelGenerate");
            _panelApi = Find<StackPanel>("PanelApi");
            _paramsScroll = Find<ScrollViewer>("ParamsScroll");

            _fillCategorySampleBtn = Find<Button>("FillCategorySampleBtn");
            _categoryChipsPanel = Find<WrapPanel>("CategoryChipsPanel");
            _productNameBox = Find<TextBox>("ProductNameBox");
            _modelCodeBox = Find<TextBox>("ModelCodeBox");
            _brandNameBox = Find<TextBox>("BrandNameBox");
            _taglineBox = Find<TextBox>("TaglineBox");
            _sellingPointsBox = Find<TextBox>("SellingPointsBox");
            _specSummaryBox = Find<TextBox>("SpecSummaryBox");
            _visualStyleCombo = Find<ComboBox>("VisualStyleCombo");
            _visualStyleDescText = Find<TextBlock>("VisualStyleDescText");
            _colorSwatchesPanel = Find<WrapPanel>("ColorSwatchesPanel");
            _primaryColorPreview = Find<Border>("PrimaryColorPreview");
            _primaryColorBox = Find<TextBox>("PrimaryColorBox");
            _accentColorPreview = Find<Border>("AccentColorPreview");
            _accentColorBox = Find<TextBox>("AccentColorBox");
            _includeComplianceCheck = Find<CheckBox>("IncludeComplianceCheck");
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

            _genApiStatusCard = Find<Border>("GenApiStatusCard");
            _genApiStatusIcon = Find<Border>("GenApiStatusIcon");
            _genApiStatusTitle = Find<TextBlock>("GenApiStatusTitle");
            _genApiStatusDetail = Find<TextBlock>("GenApiStatusDetail");
            _jumpToApiTabBtn = Find<Button>("JumpToApiTabBtn");
            _genMode3DBtn = Find<RadioButton>("GenMode3DBtn");
            _genModeFlatBtn = Find<RadioButton>("GenModeFlatBtn");
            _angleSection = Find<StackPanel>("AngleSection");
            _renderAngleCombo = Find<ComboBox>("RenderAngleCombo");
            _aspectRatioCombo = Find<ComboBox>("AspectRatioCombo");
            _outputSizeCombo = Find<ComboBox>("OutputSizeCombo");
            _variant1Btn = Find<RadioButton>("Variant1Btn");
            _variant2Btn = Find<RadioButton>("Variant2Btn");
            _variant3Btn = Find<RadioButton>("Variant3Btn");
            _variant4Btn = Find<RadioButton>("Variant4Btn");
            _autoBuildPromptBtn = Find<Button>("AutoBuildPromptBtn");
            _clearCustomPromptBtn = Find<Button>("ClearCustomPromptBtn");
            _promptPreviewBox = Find<TextBox>("PromptPreviewBox");

            _apiPresetCombo = Find<ComboBox>("ApiPresetCombo");
            _apiPresetNotesText = Find<TextBlock>("ApiPresetNotesText");
            _apiProtocolCombo = Find<ComboBox>("ApiProtocolCombo");
            _apiBaseUrlBox = Find<TextBox>("ApiBaseUrlBox");
            _apiModelBox = Find<TextBox>("ApiModelBox");
            _apiModelChipsPanel = Find<WrapPanel>("ApiModelChipsPanel");
            _apiKeyPasswordBox = Find<PasswordBox>("ApiKeyPasswordBox");
            _clearApiKeyBtn = Find<Button>("ClearApiKeyBtn");
            _apiKeyStatusText = Find<TextBlock>("ApiKeyStatusText");
            _reuseMainAiKeyCheck = Find<CheckBox>("ReuseMainAiKeyCheck");
            _mainAiKeyHintText = Find<TextBlock>("MainAiKeyHintText");
            _apiTimeoutBox = Find<TextBox>("ApiTimeoutBox");
            _apiResultBanner = Find<Border>("ApiResultBanner");
            _apiResultBannerText = Find<TextBlock>("ApiResultBannerText");
            _testApiBtn = Find<Button>("TestApiBtn");
            _saveApiConfigBtn = Find<Button>("SaveApiConfigBtn");

            _outputDirCompactBtn = Find<Button>("OutputDirCompactBtn");
            _outputDirLabel = Find<TextBlock>("OutputDirLabel");
            _footerSummaryText = Find<TextBlock>("FooterSummaryText");
            _generatePrimaryBtn = Find<Button>("GeneratePrimaryBtn");
            _generatePrimaryIcon = Find<ContentControl>("GeneratePrimaryIcon");
            _generatePrimaryLabel = Find<TextBlock>("GeneratePrimaryLabel");

            // Isolate RadioButton GroupNames strictly per task session (safe multi-instance tabs)
            string gid = _session.TaskId;
            if (_viewModeFlatBtn != null) _viewModeFlatBtn.GroupName = "PackViewMode_" + gid;
            if (_viewMode3DBtn != null) _viewMode3DBtn.GroupName = "PackViewMode_" + gid;
            if (_tabContent != null) _tabContent.GroupName = "PackRightTabs_" + gid;
            if (_tabRefs != null) _tabRefs.GroupName = "PackRightTabs_" + gid;
            if (_tabGenerate != null) _tabGenerate.GroupName = "PackRightTabs_" + gid;
            if (_tabApi != null) _tabApi.GroupName = "PackRightTabs_" + gid;
            if (_genMode3DBtn != null) _genMode3DBtn.GroupName = "PackGenMode_" + gid;
            if (_genModeFlatBtn != null) _genModeFlatBtn.GroupName = "PackGenMode_" + gid;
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
            if (_generatePrimaryBtn != null)
                AutomationProperties.SetName(_generatePrimaryBtn, "AI 生成包装效果图");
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
                        Padding = new Thickness(10, 0, 10, 0),
                        Margin = new Thickness(0, 0, 6, 6),
                        FontSize = 11.5,
                        ToolTip = cat.DisplayName + "（点击切换品类并自动补全示例文案）"
                    };
                    chip.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonCompact");
                    string capturedKey = cat.Key;
                    chip.Click += delegate { OnCategoryChipClicked(capturedKey); };
                    _categoryChipBtns[cat.Key] = chip;
                    _categoryChipsPanel.Children.Add(chip);
                }
            }

            // 2. Visual styles dropdown & color theme swatches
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
                    Button swatchBtn = BuildColorSwatchButton(st);
                    _colorSwatchesPanel.Children.Add(swatchBtn);
                }
            }

            // 3. Render angles, aspect ratios, output sizes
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

            // 4. API Presets & Protocol modes
            if (_apiPresetCombo != null)
            {
                _apiPresetCombo.Items.Clear();
                PackagingProviderPresetInfo[] presets = PackagingApiConfigStore.GetPresets();
                for (int i = 0; i < presets.Length; i++)
                    _apiPresetCombo.Items.Add(new ComboBoxItem { Content = presets[i].DisplayName, Tag = presets[i].PresetId });
            }

            if (_apiProtocolCombo != null)
            {
                _apiProtocolCombo.Items.Clear();
                for (int i = 0; i < _protocolOrder.Length; i++)
                {
                    ImageApiProtocol proto = _protocolOrder[i];
                    _apiProtocolCombo.Items.Add(new ComboBoxItem
                    {
                        Content = PackagingApiConfigStore.GetProtocolDisplayName(proto),
                        Tag = proto
                    });
                }
            }
        }

        private Button BuildColorSwatchButton(VisualStylePreset style)
        {
            Button btn = new Button
            {
                Height = 26,
                Padding = new Thickness(7, 0, 8, 0),
                Margin = new Thickness(0, 0, 6, 6),
                ToolTip = style.DisplayName + "（" + style.PrimaryColorHex + " / " + style.AccentColorHex + "）"
            };
            btn.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonCompact");

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Border primaryDot = new Border
            {
                Width = 11,
                Height = 11,
                CornerRadius = new CornerRadius(0),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            primaryDot.SetResourceReference(Border.BorderBrushProperty, "BorderBrushStrong");
            primaryDot.Background = TryParseSwatchBrush(style.PrimaryColorHex);

            Border accentDot = new Border
            {
                Width = 11,
                Height = 11,
                CornerRadius = new CornerRadius(0),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 6, 0),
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
                if (_session.HasDieline && _session.ViewMode == PackagingGenerationMode.FlatDielineArtwork)
                    _session.RenderOfflineFlatPreview(true, true);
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

            // Whole-view drag & drop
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
                _emptyQuickFlatBtn.Click += delegate
                {
                    _session.RenderOfflineFlatPreview(true, false);
                };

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

            // Right 4 tabs
            if (_tabContent != null) _tabContent.Checked += delegate { SwitchRightTab("content"); };
            if (_tabRefs != null) _tabRefs.Checked += delegate { SwitchRightTab("refs"); };
            if (_tabGenerate != null) _tabGenerate.Checked += delegate { SwitchRightTab("generate"); };
            if (_tabApi != null) _tabApi.Checked += delegate { SwitchRightTab("api"); };

            // Tab 1: Content
            if (_fillCategorySampleBtn != null)
                _fillCategorySampleBtn.Click += delegate
                {
                    _session.ApplyCategoryPreset(_session.Brief.CategoryKey, true);
                    _session.RenderOfflineFlatPreview(true, true);
                    _session.NotifyToast("已按当前品类填充示例文案并刷新预览", ToastLevel.Success);
                };
            if (_productNameBox != null) _productNameBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_modelCodeBox != null) _modelCodeBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_brandNameBox != null) _brandNameBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_taglineBox != null) _taglineBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_sellingPointsBox != null) _sellingPointsBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_specSummaryBox != null) _specSummaryBox.TextChanged += delegate { OnBriefTextEdited(); };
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
                    }
                };
            if (_includeComplianceCheck != null)
                _includeComplianceCheck.Click += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.IncludeComplianceIcons = _includeComplianceCheck.IsChecked == true;
                };
            if (_refreshFlatPreviewBtn != null)
                _refreshFlatPreviewBtn.Click += delegate
                {
                    ReadContentInputsIntoBrief();
                    FlatArtworkRenderResult res = _session.RenderOfflineFlatPreview(true, false);
                    if (res != null)
                    {
                        FitView();
                        _session.NotifyToast("已刷新 2D 刀线平面排版预览", ToastLevel.Success);
                    }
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
                    UpdatePromptBoxIfAuto();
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
            if (_jumpToApiTabBtn != null) _jumpToApiTabBtn.Click += delegate { SwitchRightTab("api"); };
            if (_genMode3DBtn != null)
                _genMode3DBtn.Checked += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.Mode = PackagingGenerationMode.Studio3DMockup;
                    UpdateGenerateTabControls();
                };
            if (_genModeFlatBtn != null)
                _genModeFlatBtn.Checked += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.Mode = PackagingGenerationMode.FlatDielineArtwork;
                    UpdateGenerateTabControls();
                };
            if (_renderAngleCombo != null)
                _renderAngleCombo.SelectionChanged += delegate
                {
                    if (_syncingUi) return;
                    ComboBoxItem item = _renderAngleCombo.SelectedItem as ComboBoxItem;
                    if (item != null && item.Tag is string)
                    {
                        _session.Brief.AngleKey = (string)item.Tag;
                        UpdatePromptBoxIfAuto();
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
                    _session.Brief.CustomPrompt = "";
                    string built = _session.BuildAutoPrompt();
                    _syncingUi = true;
                    try
                    {
                        if (_promptPreviewBox != null)
                            _promptPreviewBox.Text = built;
                    }
                    finally { _syncingUi = false; }
                    _session.NotifyToast("已根据当前刀线与文案自动生成提示词", ToastLevel.Info);
                };
            if (_clearCustomPromptBtn != null)
                _clearCustomPromptBtn.Click += delegate
                {
                    _session.Brief.CustomPrompt = "";
                    UpdatePromptBoxIfAuto();
                };
            if (_promptPreviewBox != null)
                _promptPreviewBox.TextChanged += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.CustomPrompt = _promptPreviewBox.Text ?? "";
                };

            // Tab 4: API
            if (_apiPresetCombo != null)
                _apiPresetCombo.SelectionChanged += OnApiPresetSelectionChanged;
            if (_clearApiKeyBtn != null)
                _clearApiKeyBtn.Click += delegate
                {
                    _pendingClearApiKey = true;
                    if (_apiKeyPasswordBox != null) _apiKeyPasswordBox.Password = "";
                    if (_apiKeyStatusText != null) _apiKeyStatusText.Text = "将清除已保存的独立生图密钥（请点击「保存配置」生效）";
                };
            if (_apiKeyPasswordBox != null)
                _apiKeyPasswordBox.PasswordChanged += delegate
                {
                    if (_syncingUi) return;
                    if (!string.IsNullOrEmpty(_apiKeyPasswordBox.Password))
                        _pendingClearApiKey = false;
                };
            if (_reuseMainAiKeyCheck != null)
                _reuseMainAiKeyCheck.Click += delegate
                {
                    UpdateMainAiKeyHint();
                };
            if (_testApiBtn != null) _testApiBtn.Click += delegate { RunTestApiConnectionAsync(); };
            if (_saveApiConfigBtn != null) _saveApiConfigBtn.Click += delegate { SaveApiConfigFromUi(); };

            // Pinned footer
            if (_outputDirCompactBtn != null) _outputDirCompactBtn.Click += delegate { PromptChooseOutputFolder(); };
            if (_generatePrimaryBtn != null) _generatePrimaryBtn.Click += delegate { HandlePrimaryGenerateClick(); };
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
                HighlightActiveCategoryChip(b.CategoryKey);
                SetTextIfDifferent(_productNameBox, b.ProductName);
                SetTextIfDifferent(_modelCodeBox, b.ModelCode);
                SetTextIfDifferent(_brandNameBox, b.BrandName);
                SetTextIfDifferent(_taglineBox, b.Tagline);
                SetTextIfDifferent(_sellingPointsBox, b.SellingPoints);
                SetTextIfDifferent(_specSummaryBox, b.SpecSummary);
                SelectComboByTag(_visualStyleCombo, b.StyleKey);
                UpdateVisualStyleDescription();
                SetTextIfDifferent(_primaryColorBox, b.PrimaryColorHex);
                SetTextIfDifferent(_accentColorBox, b.AccentColorHex);
                UpdateColorSwatchPreviews();
                if (_includeComplianceCheck != null)
                    _includeComplianceCheck.IsChecked = b.IncludeComplianceIcons;

                // Tab 2: References
                if (_attachDielineRefToggle != null)
                    _attachDielineRefToggle.IsChecked = b.AttachDielineBlueprintAsRef;
                UpdateDielineRefPreview();
                RebuildReferenceLists();

                // Tab 3: Generate
                if (_genMode3DBtn != null)
                    _genMode3DBtn.IsChecked = b.Mode == PackagingGenerationMode.Studio3DMockup;
                if (_genModeFlatBtn != null)
                    _genModeFlatBtn.IsChecked = b.Mode == PackagingGenerationMode.FlatDielineArtwork;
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
                UpdateBusyOverlayAndCta();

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
            if (_tabApi != null) _tabApi.IsChecked = string.Equals(tab, "api", StringComparison.Ordinal);

            if (_panelContent != null) _panelContent.Visibility = string.Equals(tab, "content", StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
            if (_panelRefs != null) _panelRefs.Visibility = string.Equals(tab, "refs", StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
            if (_panelGenerate != null) _panelGenerate.Visibility = string.Equals(tab, "generate", StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
            if (_panelApi != null) _panelApi.Visibility = string.Equals(tab, "api", StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SwitchRightTab(string tabKey)
        {
            _session.ActiveRightTab = tabKey;
            SyncActiveRightTabVisuals();
            if (string.Equals(tabKey, "generate", StringComparison.Ordinal))
            {
                UpdateGenerateApiStatusCard();
                UpdatePromptBoxIfAuto();
            }
            else if (string.Equals(tabKey, "api", StringComparison.Ordinal))
            {
                SyncApiTabFromConfig();
            }
            if (_paramsScroll != null)
                _paramsScroll.ScrollToTop();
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

        private void OnCategoryChipClicked(string categoryKey)
        {
            ReadContentInputsIntoBrief();
            bool shouldOverwrite = IsBriefUsingSampleOrEmpty();
            _session.ApplyCategoryPreset(categoryKey, shouldOverwrite);
            if (_session.HasDieline && _session.ViewMode == PackagingGenerationMode.FlatDielineArtwork)
                _session.RenderOfflineFlatPreview(true, true);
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
            if (_productNameBox != null) _session.Brief.ProductName = (_productNameBox.Text ?? "").Trim();
            if (_modelCodeBox != null) _session.Brief.ModelCode = (_modelCodeBox.Text ?? "").Trim();
            if (_brandNameBox != null) _session.Brief.BrandName = (_brandNameBox.Text ?? "").Trim();
            if (_taglineBox != null) _session.Brief.Tagline = (_taglineBox.Text ?? "").Trim();
            if (_sellingPointsBox != null) _session.Brief.SellingPoints = (_sellingPointsBox.Text ?? "").Trim();
            if (_specSummaryBox != null) _session.Brief.SpecSummary = (_specSummaryBox.Text ?? "").Trim();
            if (_primaryColorBox != null) _session.Brief.PrimaryColorHex = (_primaryColorBox.Text ?? "").Trim();
            if (_accentColorBox != null) _session.Brief.AccentColorHex = (_accentColorBox.Text ?? "").Trim();
        }

        private void UpdateVisualStyleDescription()
        {
            if (_visualStyleDescText == null) return;
            VisualStylePreset st = PackagingPresets.GetVisualStyle(_session.Brief.StyleKey);
            _visualStyleDescText.Text = st != null ? (st.Description + " · " + st.FinishDescription) : "";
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
                    if (_emptyStateTitle != null) _emptyStateTitle.Text = "暂无 3D 包装效果图";
                    if (_emptyStateSubtitle != null)
                        _emptyStateSubtitle.Text = _session.HasEffectiveApiKey()
                            ? "已就绪生图 API，点击底部「AI 生成包装效果图」即可生成商业级 3D 棚拍效果图。"
                            : "配置自定义生图 API 密钥后即可生成高清 3D 效果图；当前也可切回「刀线平面稿」免费预览离线 2D 排版。";
                }
                else
                {
                    if (_emptyStateTitle != null) _emptyStateTitle.Text = "同步刀线开始包装设计";
                    if (_emptyStateSubtitle != null)
                        _emptyStateSubtitle.Text = "支持一键读取当前「包装刀线」结构，先免费生成 2D 刀线平面布局，再调用自配生图 API 生成高清 3D 效果图。";
                }

                if (_canvasMetaText != null)
                    _canvasMetaText.Text = "滚轮缩放 (25%–500%) · 拖拽平移 · 双击复位";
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

            double left = (vw - drawW) * 0.5 + _session.Pan.X;
            double top = (vh - drawH) * 0.5 + _session.Pan.Y;
            Canvas.SetLeft(_artworkFrame, Math.Round(left));
            Canvas.SetTop(_artworkFrame, Math.Round(top));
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

                // Strictly right-angle artwork thumbnail (CornerRadius="0")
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

                // Delete button on top-right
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

                // Bottom label row
                string tag = rec.Mode == PackagingGenerationMode.Studio3DMockup
                    ? "3D 效果"
                    : (rec.IsOfflineLayout ? "2D 离线" : "2D AI");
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

                // Right-angled 42x42 thumbnail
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
                    _session.RenderOfflineFlatPreview(true, true);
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
                        _session.RenderOfflineFlatPreview(true, true);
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
            UpdatePromptBoxIfAuto();
        }

        private void SetVariantCountFromUi(int count)
        {
            if (_syncingUi) return;
            _session.Brief.VariantCount = count;
            SyncOutputDirAndFooterUi();
        }

        private void UpdatePromptBoxIfAuto()
        {
            if (_promptPreviewBox == null) return;
            string displayPrompt = string.IsNullOrWhiteSpace(_session.Brief.CustomPrompt)
                ? _session.BuildAutoPrompt()
                : _session.Brief.CustomPrompt;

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
            if (_genApiStatusCard == null) return;

            bool ready = _session.HasEffectiveApiKey();
            if (ready)
            {
                _genApiStatusCard.SetResourceReference(Border.BackgroundProperty, "SuccessSoftBrush");
                _genApiStatusCard.SetResourceReference(Border.BorderBrushProperty, "SuccessBorderBrush");
                if (_genApiStatusIcon != null)
                    _genApiStatusIcon.Child = UiTheme.BuildStrokeIcon("IconGeoCheckCircle", 16, "SuccessBrush");

                PackagingProviderPresetInfo preset = PackagingApiConfigStore.GetPreset(_session.ApiConfig.ProviderPreset);
                if (_genApiStatusTitle != null)
                    _genApiStatusTitle.Text = "生图 API 已就绪（" + _session.ResolveEffectiveApiKeySource() + "）";
                if (_genApiStatusDetail != null)
                    _genApiStatusDetail.Text = preset.DisplayName + " · 模型：" + (_session.ApiConfig.Model ?? "");
                if (_jumpToApiTabBtn != null)
                    _jumpToApiTabBtn.Content = "切换 API";
            }
            else
            {
                _genApiStatusCard.SetResourceReference(Border.BackgroundProperty, "WarningSoftBrush");
                _genApiStatusCard.SetResourceReference(Border.BorderBrushProperty, "WarningBorderBrush");
                if (_genApiStatusIcon != null)
                    _genApiStatusIcon.Child = UiTheme.BuildStrokeIcon("IconGeoAlert", 16, "WarningBrush");
                if (_genApiStatusTitle != null)
                    _genApiStatusTitle.Text = "尚未配置生图 API 密钥";
                if (_genApiStatusDetail != null)
                    _genApiStatusDetail.Text = "前往【API】页填入独立生图 Key 或勾选复用主 AI 密钥，即可一键 AI 生图。";
                if (_jumpToApiTabBtn != null)
                    _jumpToApiTabBtn.Content = "去配置";
            }
        }

        // ==================== API Config Tab ====================

        private void SyncApiTabFromConfig()
        {
            _session.ReloadApiConfigFromDisk();
            PackagingApiConfigStore cfg = _session.ApiConfig;

            _syncingUi = true;
            try
            {
                _pendingClearApiKey = false;
                SelectComboByTag(_apiPresetCombo, cfg.ProviderPreset);
                SelectProtocolCombo(cfg.Protocol);
                if (_apiBaseUrlBox != null) _apiBaseUrlBox.Text = cfg.BaseUrl ?? "";
                if (_apiModelBox != null) _apiModelBox.Text = cfg.Model ?? "";
                if (_apiKeyPasswordBox != null) _apiKeyPasswordBox.Password = "";
                if (_reuseMainAiKeyCheck != null) _reuseMainAiKeyCheck.IsChecked = cfg.ReuseMainAiKey;
                if (_apiTimeoutBox != null) _apiTimeoutBox.Text = cfg.TimeoutSeconds.ToString(CultureInfo.InvariantCulture);

                RebuildApiPresetHintsAndChips(cfg.ProviderPreset);
                UpdateApiKeyStatusDisplay(cfg);
                UpdateMainAiKeyHint();
            }
            finally
            {
                _syncingUi = false;
            }
        }

        private void OnApiPresetSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingUi) return;
            ComboBoxItem item = _apiPresetCombo.SelectedItem as ComboBoxItem;
            if (item == null || !(item.Tag is string)) return;
            string presetId = (string)item.Tag;
            PackagingProviderPresetInfo info = PackagingApiConfigStore.GetPreset(presetId);

            _syncingUi = true;
            try
            {
                if (!string.Equals(presetId, PackagingApiConfigStore.PresetCustom, StringComparison.OrdinalIgnoreCase))
                {
                    SelectProtocolCombo(info.Protocol);
                    if (_apiBaseUrlBox != null) _apiBaseUrlBox.Text = info.DefaultBaseUrl ?? "";
                    if (_apiModelBox != null) _apiModelBox.Text = info.DefaultModel ?? "";
                }
                RebuildApiPresetHintsAndChips(presetId);
            }
            finally
            {
                _syncingUi = false;
            }
        }

        private void RebuildApiPresetHintsAndChips(string presetId)
        {
            PackagingProviderPresetInfo info = PackagingApiConfigStore.GetPreset(presetId);
            if (_apiPresetNotesText != null)
                _apiPresetNotesText.Text = info != null ? (info.Notes ?? "") : "";

            if (_apiModelChipsPanel == null) return;
            _apiModelChipsPanel.Children.Clear();
            if (info == null || info.SuggestedModels == null || info.SuggestedModels.Length == 0)
                return;

            for (int i = 0; i < info.SuggestedModels.Length; i++)
            {
                string modelName = info.SuggestedModels[i];
                Button chip = new Button
                {
                    Content = modelName,
                    Height = 24,
                    Padding = new Thickness(8, 0, 8, 0),
                    Margin = new Thickness(0, 0, 5, 5),
                    FontSize = 11,
                    ToolTip = "点击填入模型名：" + modelName
                };
                chip.SetResourceReference(FrameworkElement.StyleProperty, "GhostButtonCompact");
                chip.Click += delegate
                {
                    if (_apiModelBox != null) _apiModelBox.Text = modelName;
                };
                _apiModelChipsPanel.Children.Add(chip);
            }
        }

        private void UpdateApiKeyStatusDisplay(PackagingApiConfigStore cfg)
        {
            if (_apiKeyStatusText == null) return;
            if (cfg.ApiKeyDecryptionFailed)
            {
                _apiKeyStatusText.Text = cfg.ApiKeyWarning;
                _apiKeyStatusText.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            }
            else if (cfg.HasOwnApiKey())
            {
                _apiKeyStatusText.Text = "已加密保存（DPAPI）：" + cfg.GetMaskedApiKey() + "（留空保存将保留原密钥）";
                _apiKeyStatusText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
            }
            else
            {
                _apiKeyStatusText.Text = "尚未保存独立生图密钥（将通过 Windows DPAPI 本地加密保存）";
                _apiKeyStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            }
        }

        private void UpdateMainAiKeyHint()
        {
            if (_mainAiKeyHintText == null) return;
            bool hostHasKey = _session.Settings != null && !string.IsNullOrWhiteSpace(_session.Settings.GetApiKey());
            if (hostHasKey)
                _mainAiKeyHintText.Text = "检测到宿主已配置主 AI 密钥，勾选后可在未设独立密钥时自动复用。";
            else
                _mainAiKeyHintText.Text = "宿主当前尚未配置主 AI 密钥，建议在上方填入专用生图 API Key。";
        }

        private PackagingApiConfigStore BuildDraftApiConfigFromUi()
        {
            PackagingApiConfigStore draft = _session.ApiConfig.Clone();

            ComboBoxItem presetItem = _apiPresetCombo != null ? (_apiPresetCombo.SelectedItem as ComboBoxItem) : null;
            if (presetItem != null && presetItem.Tag is string)
                draft.ProviderPreset = (string)presetItem.Tag;

            ComboBoxItem protoItem = _apiProtocolCombo != null ? (_apiProtocolCombo.SelectedItem as ComboBoxItem) : null;
            if (protoItem != null && protoItem.Tag is ImageApiProtocol)
                draft.Protocol = (ImageApiProtocol)protoItem.Tag;

            if (_apiBaseUrlBox != null) draft.BaseUrl = (_apiBaseUrlBox.Text ?? "").Trim();
            if (_apiModelBox != null) draft.Model = (_apiModelBox.Text ?? "").Trim();
            if (_reuseMainAiKeyCheck != null) draft.ReuseMainAiKey = _reuseMainAiKeyCheck.IsChecked == true;

            int timeout;
            if (_apiTimeoutBox != null && int.TryParse((_apiTimeoutBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out timeout))
                draft.TimeoutSeconds = timeout;

            string typedKey = _apiKeyPasswordBox != null ? (_apiKeyPasswordBox.Password ?? "") : "";
            if (_pendingClearApiKey)
            {
                draft.ClearApiKey();
            }
            else if (!string.IsNullOrWhiteSpace(typedKey))
            {
                draft.SetApiKey(typedKey);
            }

            return draft;
        }

        private void SaveApiConfigFromUi()
        {
            PackagingApiConfigStore draft = BuildDraftApiConfigFromUi();
            SettingsValidationResult val = draft.Validate(_session.Settings, false);
            if (!val.IsValid)
            {
                ShowApiResultBanner(false, "配置校验未通过：" + val.FirstError);
                _session.NotifyToast(val.FirstError, ToastLevel.Error);
                return;
            }

            try
            {
                draft.Save();
                _pendingClearApiKey = false;
                if (_apiKeyPasswordBox != null) _apiKeyPasswordBox.Password = "";
                _session.ReloadApiConfigFromDisk();
                UpdateApiKeyStatusDisplay(_session.ApiConfig);
                UpdateGenerateApiStatusCard();
                ShowApiResultBanner(true, "已加密保存生图 API 配置（当前密钥状态：" + _session.ResolveEffectiveApiKeySource() + "）。");
                _session.NotifyToast("生图 API 配置已保存", ToastLevel.Success);
            }
            catch (Exception ex)
            {
                ShowApiResultBanner(false, "保存生图 API 配置失败：" + ex.Message);
                _session.NotifyToast("保存失败：" + ex.Message, ToastLevel.Error);
            }
        }

        private async void RunTestApiConnectionAsync()
        {
            if (_isTestingApi) return;

            PackagingApiConfigStore draft = BuildDraftApiConfigFromUi();
            SettingsValidationResult val = draft.Validate(_session.Settings, true);
            if (!val.IsValid)
            {
                ShowApiResultBanner(false, val.FirstError);
                return;
            }

            _isTestingApi = true;
            if (_testApiBtn != null)
            {
                _testApiBtn.IsEnabled = false;
                _testApiBtn.Content = "测试中…";
            }
            ShowApiResultBanner(true, "正在测试接口连通性与密钥鉴权…");

            CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            _apiTestCts = cts;
            try
            {
                ConnectionTestResult res = await _session.TestApiConfigAsync(draft, cts.Token);
                if (_detached) return;

                if (res != null && res.Success)
                {
                    string text = res.Message + (res.ElapsedMs > 0 ? ("（耗时 " + res.ElapsedMs + " ms）") : "");
                    if (!string.IsNullOrWhiteSpace(res.Detail))
                        text += "\n" + res.Detail;
                    ShowApiResultBanner(true, text);
                    _session.NotifyToast("生图 API 连接测试成功", ToastLevel.Success);
                }
                else
                {
                    string err = res != null ? (res.Message + (string.IsNullOrWhiteSpace(res.Detail) ? "" : ("\n" + res.Detail))) : "连接测试失败。";
                    ShowApiResultBanner(false, err);
                    _session.NotifyToast("生图 API 连接测试失败", ToastLevel.Error);
                }
            }
            catch (OperationCanceledException)
            {
                if (!_detached)
                    ShowApiResultBanner(false, "连接测试超时或已取消。");
            }
            catch (Exception ex)
            {
                if (!_detached)
                    ShowApiResultBanner(false, "连接测试异常：" + ex.Message);
            }
            finally
            {
                _isTestingApi = false;
                if (ReferenceEquals(_apiTestCts, cts))
                    _apiTestCts = null;
                try { cts.Dispose(); }
                catch { }

                if (!_detached && _testApiBtn != null)
                {
                    _testApiBtn.IsEnabled = true;
                    _testApiBtn.Content = "测试连接";
                }
            }
        }

        private void ShowApiResultBanner(bool success, string message)
        {
            if (_apiResultBanner == null || _apiResultBannerText == null)
                return;
            _apiResultBanner.SetResourceReference(Border.BackgroundProperty, success ? "SuccessSoftBrush" : "DangerSoftBrush");
            _apiResultBanner.SetResourceReference(Border.BorderBrushProperty, success ? "SuccessBorderBrush" : "DangerBorderBrush");
            _apiResultBannerText.Text = message ?? "";
            _apiResultBanner.Visibility = Visibility.Visible;
        }

        // ==================== Primary Actions & Export ====================

        private void HandleSyncDielineClick()
        {
            bool ok = _session.TrySyncActiveDieline(true, false);
            if (ok)
            {
                HideBanner();
                FitView();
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
            }
        }

        private async void HandlePrimaryGenerateClick()
        {
            if (_session.IsBusy)
            {
                _session.CancelWork();
                _session.NotifyToast("正在停止当前生图任务…", ToastLevel.Info);
                return;
            }

            ReadContentInputsIntoBrief();
            _session.ReloadApiConfigFromDisk();

            if (!_session.HasEffectiveApiKey())
            {
                SwitchRightTab("api");
                ShowBanner("尚未配置生图 API 密钥，请在右侧【API】面板填写密钥或勾选「复用主 AI 密钥」后重试。", ToastLevel.Warning, "刷新离线平面稿", delegate
                {
                    _session.RenderOfflineFlatPreview(true, false);
                });
                _session.NotifyToast("请先在【API】页配置生图 API 密钥", ToastLevel.Warning);
                return;
            }

            HideBanner();
            ImageGenerationResponse resp = await _session.GenerateAiAsync(null, CancellationToken.None);
            if (_detached) return;

            if (resp != null && resp.Success)
            {
                FitView();
                string note = !string.IsNullOrWhiteSpace(resp.AssistantNote) ? (" · " + resp.AssistantNote) : "";
                _session.NotifyToast("已生成 " + (resp.Images != null ? resp.Images.Count : 0) + " 张包装效果图" + note, ToastLevel.Success);
            }
            else if (resp != null && !string.IsNullOrWhiteSpace(resp.ErrorMessage))
            {
                ShowBanner("生图未完成：" + resp.ErrorMessage, ToastLevel.Error, "检查 API 配置", delegate { SwitchRightTab("api"); });
                _session.NotifyToast(resp.ErrorMessage, ToastLevel.Error);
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
                    ShowBanner("已导出平面稿 PNG / 1:1 mm SVG 至：" + res.OutputDirectory, ToastLevel.Success, "打开目录", delegate { _session.OpenFolderPath(res.OutputDirectory); });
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
                    ShowBanner("已导出当前效果图至：" + res.OutputDirectory, ToastLevel.Success, "打开目录", delegate { _session.OpenFolderPath(res.OutputDirectory); });
                    _session.NotifyToast("已导出当前效果图", ToastLevel.Success);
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
                ProductCategoryPreset cat = PackagingPresets.GetCategory(_session.Brief.CategoryKey);
                segs.Add(cat.ShortChipLabel);
                segs.Add(_session.ReferenceImages.Count + " 张参考图");
                _footerSummaryText.Text = string.Join(" · ", segs.ToArray());
            }
        }

        private void UpdateBusyOverlayAndCta()
        {
            bool busy = _session.IsBusy;
            if (busy)
            {
                _loadingOverlay.Show(
                    string.IsNullOrWhiteSpace(_session.BusyMessage) ? "正在生成包装效果图…" : _session.BusyMessage,
                    true,
                    delegate { _session.CancelWork(); });
                if (_generatePrimaryBtn != null)
                    _generatePrimaryBtn.SetResourceReference(FrameworkElement.StyleProperty, "DangerButton");
                if (_generatePrimaryIcon != null)
                    _generatePrimaryIcon.Content = UiTheme.BuildStrokeIcon("IconGeoStop", 14, "TextOnDangerBrush");
                if (_generatePrimaryLabel != null)
                    _generatePrimaryLabel.Text = "停止生成";
            }
            else
            {
                _loadingOverlay.Hide();
                if (_generatePrimaryBtn != null)
                    _generatePrimaryBtn.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
                if (_generatePrimaryIcon != null)
                    _generatePrimaryIcon.Content = UiTheme.BuildStrokeIcon("IconGeoSparkle", 15, "PrimaryBtnFg");
                if (_generatePrimaryLabel != null)
                {
                    _generatePrimaryLabel.Text = _session.Brief.Mode == PackagingGenerationMode.FlatDielineArtwork
                        ? "AI 生成刀线平面稿"
                        : "AI 生成包装效果图";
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
                _rightPanel.Width = Math.Min(348.0, Math.Max(280.0, width - 32.0));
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
                _rightPanelCol.Width = _session.IsRightPanelOpen ? new GridLength(348.0) : new GridLength(0);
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
                UpdateGenerateApiStatusCard();
                UpdateBusyOverlayAndCta();
                RebuildGalleryStrip();
            }));
        }

        internal void DetachFromSession()
        {
            if (_detached) return;
            _detached = true;
            UiTheme.ThemeChanged -= OnThemeChanged;
            _session.SessionUpdated -= OnSessionUpdated;
            CancellationTokenSource testCts = _apiTestCts;
            if (testCts != null)
            {
                try { testCts.Cancel(); }
                catch { }
            }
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

        private void SelectProtocolCombo(ImageApiProtocol proto)
        {
            if (_apiProtocolCombo == null) return;
            for (int i = 0; i < _apiProtocolCombo.Items.Count; i++)
            {
                ComboBoxItem item = _apiProtocolCombo.Items[i] as ComboBoxItem;
                if (item != null && item.Tag is ImageApiProtocol && (ImageApiProtocol)item.Tag == proto)
                {
                    _apiProtocolCombo.SelectedIndex = i;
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
