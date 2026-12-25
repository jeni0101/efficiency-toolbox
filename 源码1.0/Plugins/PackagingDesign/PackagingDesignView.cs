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
using System.Windows.Shapes;
using Microsoft.Win32;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    /// <summary>
    /// 「包装设计」外部插件主视图（加载嵌入资源 PackagingDesignView.xaml）。
    /// 统一 6px 建筑感输入体系，零冗余控件与调试角标，支持：精修产品图 -> 生成平面位图 -> 排版优化与矢量转曲。
    /// </summary>
    public sealed class PackagingDesignView : UserControl
    {
        private const double NarrowBreakpoint = 840.0;
        private const double RightPanelWidth = 344.0;

        private readonly PackagingDesignSession _session;
        private readonly UserControl _root;
        private readonly InlineBanner _banner;
        private readonly PackagingCollabCanvas _collabCanvas;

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
        private Button _showDielineHostBtn;
        private Border _showDielineDot;
        private TextBlock _showDielineLabel;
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

        // Right 3-tab navigation
        private RadioButton _tabContent;
        private RadioButton _tabRefs;
        private RadioButton _tabGenerate;
        private StackPanel _panelContent;
        private StackPanel _panelRefs;
        private StackPanel _panelGenerate;
        private ScrollViewer _paramsScroll;

        // Tab 1: 设计
        private TextBox _briefPromptBox;
        private TextBlock _briefPromptPlaceholder;
        private Button _clearBriefPromptBtn;
        private Button _refreshFlatPreviewBtn;
        private ComboBox _categoryCombo;
        private TextBox _brandNameBox;
        private TextBox _productNameBox;
        private TextBox _taglineBox;
        private Button _toggleMoreCopyBtn;
        private TextBlock _moreCopyToggleLabel;
        private StackPanel _moreCopyPanel;
        private TextBox _modelCodeBox;
        private TextBox _sellingPointsBox;
        private TextBox _specSummaryBox;
        private TextBlock _certSelectedCountText;
        private Button _clearCertsBtn;
        private Button _toggleCertGridBtn;
        private WrapPanel _certActivePillsPanel;
        private Border _certPickerDrawer;
        private WrapPanel _certPresetChipsPanel;
        private System.Windows.Controls.Primitives.UniformGrid _certIconsGridPanel;
        private CheckBox _includeBarcodeToggle;
        private Button _toggleStyleSectionBtn;
        private TextBlock _styleSectionToggleLabel;
        private StackPanel _styleSectionPanel;
        private ComboBox _layoutTemplateCombo;
        private ComboBox _visualStyleCombo;
        private Button _clearColorsBtn;
        private WrapPanel _colorSwatchesPanel;
        private Border _primaryColorPreview;
        private TextBox _primaryColorBox;
        private Border _accentColorPreview;
        private TextBox _accentColorBox;

        // Tab 2: 素材
        private TextBlock _productPhotoCountText;
        private Button _addProductPhotoBtn;
        private Border _productPhotoDropCard;
        private TextBlock _productPhotoEmptyHint;
        private StackPanel _productPhotoListPanel;
        private Border _retouchCompareCard;
        private Border _retouchStatusBadge;
        private TextBlock _retouchStatusBadgeText;
        private TextBlock _retouchCompareMeta;
        private RadioButton _retouchShowAfterBtn;
        private RadioButton _retouchShowBeforeBtn;
        private Button _clearRetouchBtn;
        private Border _retouchStudioMatFrame;
        private Image _retouchCompareImage;
        private Button _retouchProductBtn;
        private ContentControl _retouchProductIcon;
        private TextBlock _retouchProductLabel;
        private TextBlock _logoCountText;
        private Button _addLogoBtn;
        private Border _logoDropCard;
        private TextBlock _logoEmptyHint;
        private StackPanel _logoListPanel;
        private TextBlock _styleRefCountText;
        private Button _addStyleRefBtn;
        private Border _styleRefDropCard;
        private TextBlock _styleRefEmptyHint;
        private WrapPanel _styleRefListPanel;
        private Button _clearAllRefsBtn;

        // Tab 3: 生成
        private Border _apiStatusBanner;
        private Ellipse _engineStatusDot;
        private TextBlock _genApiStatusTitle;
        private Button _openImageApiSettingsBtn;
        private ComboBox _relayModelCombo;
        private Border _step1Dot;
        private TextBlock _step1DotText;
        private TextBlock _step1StatusText;
        private Button _step1RunBtn;
        private Border _step2Dot;
        private TextBlock _step2DotText;
        private TextBlock _step2StatusText;
        private Button _step2RunBtn;
        private Border _step3Dot;
        private TextBlock _step3DotText;
        private TextBlock _step3StatusText;
        private Button _step3RunBtn;
        private StackPanel _angleSection;
        private ComboBox _renderAngleCombo;
        private ComboBox _aspectRatioCombo;
        private ComboBox _outputSizeCombo;
        private RadioButton _variant1Btn;
        private RadioButton _variant2Btn;
        private RadioButton _variant3Btn;
        private RadioButton _variant4Btn;
        private CheckBox _outlineTextToggle;
        private CheckBox _embedBitmapToggle;
        private CheckBox _vectorizeMotifsToggle;
        private Button _togglePromptPreviewBtn;
        private TextBlock _promptPreviewToggleLabel;
        private StackPanel _promptPreviewPanel;
        private Button _autoBuildPromptBtn;
        private TextBox _promptPreviewBox;

        // Pinned footer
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
        private bool _isMoreCopyExpanded;
        private bool _isCertPickerExpanded;
        private bool _isStyleSectionExpanded;
        private bool _isPromptPreviewExpanded;
        private bool _showRetouchedPreview = true;
        private bool _userEditedCompiledPrompt;
        private string _compiledPromptOverride = "";
        private BitmapSource _currentCanvasBitmap;
        private byte[] _lastDecodedCanvasBytes;
        private byte[] _lastDecodedRetouchBytes;
        private BitmapSource _cachedRetouchBitmap;
        private string _lastRetouchOrigPath = "";
        private BitmapSource _cachedRetouchOrigBitmap;
        private Rect _lastArtboardViewportRect = Rect.Empty;

        // Live Host AI-Turn Collaboration State
        private IAiActivityHost _aiActivityHost;
        private bool _subscribedToAiActivity;
        private bool _isHostAiTurnRunning;
        private bool _isViewLoaded;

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
            UpdateStudioMatBackdrop();
            PopulateStaticControls();
            WireEvents();

            _aiActivityHost = _session.ResolveAiActivityHost();
            Loaded += OnViewLoaded;
            Unloaded += OnViewUnloaded;
            SubscribeHostAiActivity();

            UiTheme.ThemeChanged += OnThemeChanged;
            _session.SessionUpdated += OnSessionUpdated;

            SyncAllFromSession(true);
            UpdateResponsiveLayout();
        }

        public void StartCollabDemoForAudit(double stepSeconds, bool liveAiMode = false)
        {
            if (_detached || _collabCanvas == null)
                return;

            SyncReduceMotionToCollabCanvas();
            _collabCanvas.SetReduceMotion(false);
            SyncEnabledAgentsToCollabCanvas();
            LayoutCanvasArtwork();

            Rect artRect = ResolveArtboardViewportRect();
            _collabCanvas.SetArtboardViewportRect(artRect);
            Rect normRect = ComputeCurrentNormalizedDielineRect();
            string title = _session.GetActiveDesignTitleForCollab();
            List<string> certCodes = _session.GetActiveCertificationCodes();

            if (liveAiMode)
                _collabCanvas.StartLiveAiMode(_session.Dieline, normRect, title, certCodes, delegate { _collabCanvas.StopImmediate(); });
            else
                _collabCanvas.PlayDesignShowcase(_session.Dieline, normRect, title, certCodes, null, null);

            _collabCanvas.StepForAudit(stepSeconds);
        }

        public void SimulateHostAiActivityForAudit(bool isBusy, string phaseText, double stepSeconds = -1.0)
        {
            if (_detached || _collabCanvas == null)
                return;

            ApplyHostAiActivity(isBusy, phaseText, true);

            if (stepSeconds >= 0.0 && _collabCanvas.IsAnimating)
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
            _showDielineHostBtn = Find<Button>("ShowDielineHostBtn");
            _showDielineDot = Find<Border>("ShowDielineDot");
            _showDielineLabel = Find<TextBlock>("ShowDielineLabel");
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

            // Tab 1: 设计
            _briefPromptBox = Find<TextBox>("BriefPromptBox");
            _briefPromptPlaceholder = Find<TextBlock>("BriefPromptPlaceholder");
            _clearBriefPromptBtn = Find<Button>("ClearBriefPromptBtn");
            _refreshFlatPreviewBtn = Find<Button>("RefreshFlatPreviewBtn");
            _categoryCombo = Find<ComboBox>("CategoryCombo");
            _brandNameBox = Find<TextBox>("BrandNameBox");
            _productNameBox = Find<TextBox>("ProductNameBox");
            _taglineBox = Find<TextBox>("TaglineBox");
            _toggleMoreCopyBtn = Find<Button>("ToggleMoreCopyBtn");
            _moreCopyToggleLabel = Find<TextBlock>("MoreCopyToggleLabel");
            _moreCopyPanel = Find<StackPanel>("MoreCopyPanel");
            _modelCodeBox = Find<TextBox>("ModelCodeBox");
            _sellingPointsBox = Find<TextBox>("SellingPointsBox");
            _specSummaryBox = Find<TextBox>("SpecSummaryBox");
            _certSelectedCountText = Find<TextBlock>("CertSelectedCountText");
            _clearCertsBtn = Find<Button>("ClearCertsBtn");
            _toggleCertGridBtn = Find<Button>("ToggleCertGridBtn");
            _certActivePillsPanel = Find<WrapPanel>("CertActivePillsPanel");
            _certPickerDrawer = Find<Border>("CertPickerDrawer");
            _certPresetChipsPanel = Find<WrapPanel>("CertPresetChipsPanel");
            _certIconsGridPanel = Find<System.Windows.Controls.Primitives.UniformGrid>("CertIconsGridPanel");
            _includeBarcodeToggle = Find<CheckBox>("IncludeBarcodeToggle");
            _toggleStyleSectionBtn = Find<Button>("ToggleStyleSectionBtn");
            _styleSectionToggleLabel = Find<TextBlock>("StyleSectionToggleLabel");
            _styleSectionPanel = Find<StackPanel>("StyleSectionPanel");
            _layoutTemplateCombo = Find<ComboBox>("LayoutTemplateCombo");
            _visualStyleCombo = Find<ComboBox>("VisualStyleCombo");
            _clearColorsBtn = Find<Button>("ClearColorsBtn");
            _colorSwatchesPanel = Find<WrapPanel>("ColorSwatchesPanel");
            _primaryColorPreview = Find<Border>("PrimaryColorPreview");
            _primaryColorBox = Find<TextBox>("PrimaryColorBox");
            _accentColorPreview = Find<Border>("AccentColorPreview");
            _accentColorBox = Find<TextBox>("AccentColorBox");

            // Tab 2: 素材
            _productPhotoCountText = Find<TextBlock>("ProductPhotoCountText");
            _addProductPhotoBtn = Find<Button>("AddProductPhotoBtn");
            _productPhotoDropCard = Find<Border>("ProductPhotoDropCard");
            _productPhotoEmptyHint = Find<TextBlock>("ProductPhotoEmptyHint");
            _productPhotoListPanel = Find<StackPanel>("ProductPhotoListPanel");
            _retouchCompareCard = Find<Border>("RetouchCompareCard");
            _retouchStatusBadge = Find<Border>("RetouchStatusBadge");
            _retouchStatusBadgeText = Find<TextBlock>("RetouchStatusBadgeText");
            _retouchCompareMeta = Find<TextBlock>("RetouchCompareMeta");
            _retouchShowAfterBtn = Find<RadioButton>("RetouchShowAfterBtn");
            _retouchShowBeforeBtn = Find<RadioButton>("RetouchShowBeforeBtn");
            _clearRetouchBtn = Find<Button>("ClearRetouchBtn");
            _retouchStudioMatFrame = Find<Border>("RetouchStudioMatFrame");
            _retouchCompareImage = Find<Image>("RetouchCompareImage");
            _retouchProductBtn = Find<Button>("RetouchProductBtn");
            _retouchProductIcon = Find<ContentControl>("RetouchProductIcon");
            _retouchProductLabel = Find<TextBlock>("RetouchProductLabel");
            _logoCountText = Find<TextBlock>("LogoCountText");
            _addLogoBtn = Find<Button>("AddLogoBtn");
            _logoDropCard = Find<Border>("LogoDropCard");
            _logoEmptyHint = Find<TextBlock>("LogoEmptyHint");
            _logoListPanel = Find<StackPanel>("LogoListPanel");
            _styleRefCountText = Find<TextBlock>("StyleRefCountText");
            _addStyleRefBtn = Find<Button>("AddStyleRefBtn");
            _styleRefDropCard = Find<Border>("StyleRefDropCard");
            _styleRefEmptyHint = Find<TextBlock>("StyleRefEmptyHint");
            _styleRefListPanel = Find<WrapPanel>("StyleRefListPanel");
            _clearAllRefsBtn = Find<Button>("ClearAllRefsBtn");

            // Tab 3: 生成
            _apiStatusBanner = Find<Border>("ApiStatusBanner");
            _engineStatusDot = Find<Ellipse>("EngineStatusDot");
            _genApiStatusTitle = Find<TextBlock>("GenApiStatusTitle");
            _openImageApiSettingsBtn = Find<Button>("OpenImageApiSettingsBtn");
            _relayModelCombo = Find<ComboBox>("RelayModelCombo");
            _step1Dot = Find<Border>("Step1Dot");
            _step1DotText = Find<TextBlock>("Step1DotText");
            _step1StatusText = Find<TextBlock>("Step1StatusText");
            _step1RunBtn = Find<Button>("Step1RunBtn");
            _step2Dot = Find<Border>("Step2Dot");
            _step2DotText = Find<TextBlock>("Step2DotText");
            _step2StatusText = Find<TextBlock>("Step2StatusText");
            _step2RunBtn = Find<Button>("Step2RunBtn");
            _step3Dot = Find<Border>("Step3Dot");
            _step3DotText = Find<TextBlock>("Step3DotText");
            _step3StatusText = Find<TextBlock>("Step3StatusText");
            _step3RunBtn = Find<Button>("Step3RunBtn");
            _angleSection = Find<StackPanel>("AngleSection");
            _renderAngleCombo = Find<ComboBox>("RenderAngleCombo");
            _aspectRatioCombo = Find<ComboBox>("AspectRatioCombo");
            _outputSizeCombo = Find<ComboBox>("OutputSizeCombo");
            _variant1Btn = Find<RadioButton>("Variant1Btn");
            _variant2Btn = Find<RadioButton>("Variant2Btn");
            _variant3Btn = Find<RadioButton>("Variant3Btn");
            _variant4Btn = Find<RadioButton>("Variant4Btn");
            _outlineTextToggle = Find<CheckBox>("OutlineTextToggle");
            _embedBitmapToggle = Find<CheckBox>("EmbedBitmapToggle");
            _vectorizeMotifsToggle = Find<CheckBox>("VectorizeMotifsToggle");
            _togglePromptPreviewBtn = Find<Button>("TogglePromptPreviewBtn");
            _promptPreviewToggleLabel = Find<TextBlock>("PromptPreviewToggleLabel");
            _promptPreviewPanel = Find<StackPanel>("PromptPreviewPanel");
            _autoBuildPromptBtn = Find<Button>("AutoBuildPromptBtn");
            _promptPreviewBox = Find<TextBox>("PromptPreviewBox");

            // Pinned footer
            _footerSummaryText = Find<TextBlock>("FooterSummaryText");
            _generatePrimaryBtn = Find<Button>("GeneratePrimaryBtn");
            _generatePrimaryIcon = Find<ContentControl>("GeneratePrimaryIcon");
            _generatePrimaryLabel = Find<TextBlock>("GeneratePrimaryLabel");

            // Isolate RadioButton GroupNames per task session
            string gid = _session.TaskId;
            if (_viewModeFlatBtn != null) _viewModeFlatBtn.GroupName = "PackViewMode_" + gid;
            if (_viewMode3DBtn != null) _viewMode3DBtn.GroupName = "PackViewMode_" + gid;
            if (_tabContent != null) _tabContent.GroupName = "PackRightTabs_" + gid;
            if (_tabRefs != null) _tabRefs.GroupName = "PackRightTabs_" + gid;
            if (_tabGenerate != null) _tabGenerate.GroupName = "PackRightTabs_" + gid;
            if (_variant1Btn != null) _variant1Btn.GroupName = "PackVariants_" + gid;
            if (_variant2Btn != null) _variant2Btn.GroupName = "PackVariants_" + gid;
            if (_variant3Btn != null) _variant3Btn.GroupName = "PackVariants_" + gid;
            if (_variant4Btn != null) _variant4Btn.GroupName = "PackVariants_" + gid;
            if (_retouchShowAfterBtn != null) _retouchShowAfterBtn.GroupName = "PackRetouchCompare_" + gid;
            if (_retouchShowBeforeBtn != null) _retouchShowBeforeBtn.GroupName = "PackRetouchCompare_" + gid;
        }

        private void ConfigureIcons()
        {
            Border dielineBadgeIcon = Find<Border>("DielineBadgeIcon");
            if (dielineBadgeIcon != null)
                dielineBadgeIcon.Child = UiTheme.BuildStrokeIcon("IconGeoDieline", 13, "IconDefaultBrush");

            Border replayIcon = Find<Border>("ReplayCollabIcon");
            if (replayIcon != null)
                replayIcon.Child = UiTheme.BuildStrokeIcon("IconGeoSparkleSmall", 13, "IconMutedBrush");

            ContentControl toggleParamsIcon = Find<ContentControl>("ToggleParamsIcon");
            if (toggleParamsIcon != null)
                toggleParamsIcon.Content = UiTheme.BuildStrokeIcon("IconGeoPanelRight", 14, "IconDefaultBrush");

            Border emptyIconHost = Find<Border>("EmptyStateIconHost");
            if (emptyIconHost != null)
                emptyIconHost.Child = UiTheme.BuildStrokeIcon("IconGeoPackDesign", 26, "IconMutedBrush");

            if (_closeDrawerBtn != null)
                UiTheme.ConfigureIconButton(_closeDrawerBtn, "IconGeoClose", 12, "收起面板", null, "IconDefaultBrush");
            if (_zoomOutBtn != null)
                UiTheme.ConfigureIconButton(_zoomOutBtn, "IconGeoMinus", 12, "缩小", null, "IconDefaultBrush");
            if (_zoomInBtn != null)
                UiTheme.ConfigureIconButton(_zoomInBtn, "IconGeoPlus", 12, "放大", null, "IconDefaultBrush");
            if (_openOutputDirBtn != null)
                UiTheme.ConfigureIconButton(_openOutputDirBtn, "IconGeoFolder", 13, "打开输出目录", null, "IconDefaultBrush");
            if (_clearRetouchBtn != null)
                UiTheme.ConfigureIconButton(_clearRetouchBtn, "IconGeoClose", 10, "清除精修图", null, "IconMutedBrush");
            if (_retouchProductIcon != null)
                _retouchProductIcon.Content = UiTheme.BuildStrokeIcon("IconGeoSparkleSmall", 13, "IconPrimaryBrush");
            if (_generatePrimaryIcon != null)
                _generatePrimaryIcon.Content = UiTheme.BuildStrokeIcon("IconGeoSparkle", 15, "PrimaryBtnFg");

            if (_syncDielineBtn != null)
                AutomationProperties.SetName(_syncDielineBtn, "同步当前包装刀线");
            if (_replayCollabBtn != null)
                AutomationProperties.SetName(_replayCollabBtn, "演示协同绘制");
            if (_generatePrimaryBtn != null)
                AutomationProperties.SetName(_generatePrimaryBtn, "生成平面位图");
        }

        /// <summary>
        /// Renders a subtle theme-responsive studio transparency checkerboard inside the product retouch preview mat
        /// so transparent-alpha retouched product cutouts read clearly without a harsh stark-white or pitch-black box.
        /// </summary>
        private void UpdateStudioMatBackdrop()
        {
            if (_retouchStudioMatFrame == null)
                return;

            Brush tileA = UiTheme.Brush(UiTheme.IsDark ? "SurfaceBg" : "CanvasBg");
            Brush tileB = UiTheme.Brush(UiTheme.IsDark ? "SurfaceElevatedBg" : "SurfaceElevatedBg");

            DrawingGroup dg = new DrawingGroup();
            dg.Children.Add(new GeometryDrawing(tileA, null, new RectangleGeometry(new Rect(0, 0, 14, 14))));
            GeometryGroup checks = new GeometryGroup();
            checks.Children.Add(new RectangleGeometry(new Rect(0, 0, 7, 7)));
            checks.Children.Add(new RectangleGeometry(new Rect(7, 7, 7, 7)));
            dg.Children.Add(new GeometryDrawing(tileB, null, checks));
            dg.Freeze();

            DrawingBrush checker = new DrawingBrush(dg);
            checker.TileMode = TileMode.Tile;
            checker.Viewport = new Rect(0, 0, 14, 14);
            checker.ViewportUnits = BrushMappingMode.Absolute;
            checker.Freeze();

            _retouchStudioMatFrame.Background = checker;
        }

        private void PopulateStaticControls()
        {
            if (_categoryCombo != null)
            {
                _categoryCombo.Items.Clear();
                for (int i = 0; i < PackagingPresets.Categories.Length; i++)
                {
                    ProductCategoryPreset cat = PackagingPresets.Categories[i];
                    _categoryCombo.Items.Add(new ComboBoxItem { Content = cat.DisplayName, Tag = cat.Key });
                }
            }

            if (_certPresetChipsPanel != null)
            {
                _certPresetChipsPanel.Children.Clear();
                for (int i = 0; i < PackagingCertIcons.Presets.Length; i++)
                {
                    CertificationPreset cp = PackagingCertIcons.Presets[i];
                    Button presetBtn = new Button
                    {
                        Content = cp.Name,
                        Height = 22,
                        Padding = new Thickness(7, 0, 7, 0),
                        Margin = new Thickness(0, 0, 4, 4),
                        FontSize = 11,
                        ToolTip = PackagingCertIcons.FormatShortCodes(cp.IconIds)
                    };
                    presetBtn.SetResourceReference(FrameworkElement.StyleProperty, "InspectorToolbarButton");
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

            if (_layoutTemplateCombo != null)
            {
                _layoutTemplateCombo.Items.Clear();
                for (int i = 0; i < PackagingPresets.LayoutTemplates.Length; i++)
                {
                    LayoutTemplatePreset tpl = PackagingPresets.LayoutTemplates[i];
                    string label = PackagingPresets.IsPromptDriven(tpl.Key) ? "自动" : tpl.DisplayName;
                    _layoutTemplateCombo.Items.Add(new ComboBoxItem { Content = label, Tag = tpl.Key });
                }
            }

            if (_visualStyleCombo != null)
            {
                _visualStyleCombo.Items.Clear();
                for (int i = 0; i < PackagingPresets.VisualStyles.Length; i++)
                {
                    VisualStylePreset st = PackagingPresets.VisualStyles[i];
                    string label = PackagingPresets.IsPromptDriven(st.Key) ? "自动" : st.DisplayName;
                    _visualStyleCombo.Items.Add(new ComboBoxItem { Content = label, Tag = st.Key });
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
                    _colorSwatchesPanel.Children.Add(BuildColorSwatchButton(st));
                }
            }

            if (_renderAngleCombo != null)
            {
                _renderAngleCombo.Items.Clear();
                for (int i = 0; i < PackagingPresets.RenderAngles.Length; i++)
                {
                    RenderAnglePreset a = PackagingPresets.RenderAngles[i];
                    _renderAngleCombo.Items.Add(new ComboBoxItem { Content = a.ShortLabel, Tag = a.Key });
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

            PopulateRelayModelsDropdown();
        }

        private void PopulateRelayModelsDropdown()
        {
            if (_relayModelCombo == null)
                return;

            List<string> models = _session.ApiConfig.GetAllSuggestedModels();
            string activeModel = string.IsNullOrWhiteSpace(_session.ApiConfig.Model)
                ? PackagingApiConfigStore.DefaultImageModel
                : _session.ApiConfig.Model.Trim();

            bool foundActive = false;
            for (int i = 0; i < models.Count; i++)
            {
                if (string.Equals(models[i], activeModel, StringComparison.OrdinalIgnoreCase))
                {
                    foundActive = true;
                    break;
                }
            }
            if (!foundActive && !string.IsNullOrWhiteSpace(activeModel))
                models.Insert(0, activeModel);

            bool prev = _syncingUi;
            _syncingUi = true;
            try
            {
                _relayModelCombo.Items.Clear();
                for (int i = 0; i < models.Count; i++)
                    _relayModelCombo.Items.Add(models[i]);
                SelectComboByString(_relayModelCombo, activeModel);
            }
            finally
            {
                _syncingUi = prev;
            }
        }

        private void RebuildCertIconTiles()
        {
            if (_certIconsGridPanel == null)
                return;

            _certIconsGridPanel.Children.Clear();
            _certTileBtns.Clear();

            for (int i = 0; i < PackagingCertIcons.AllIcons.Length; i++)
            {
                CertificationIconInfo info = PackagingCertIcons.AllIcons[i];
                bool selected = _session.Brief != null && _session.Brief.HasCertification(info.Id);

                Button tile = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Height = 40,
                    Padding = new Thickness(3, 2, 3, 2),
                    Margin = new Thickness(2),
                    ToolTip = info.Code + " · " + info.Name
                };
                tile.SetResourceReference(
                    FrameworkElement.StyleProperty,
                    selected ? "PrimaryButtonCompact" : "InspectorToolbarButton");
                if (!selected)
                {
                    tile.SetResourceReference(Control.BackgroundProperty, "DrawerSurfaceBg");
                    tile.SetResourceReference(Control.BorderBrushProperty, "BorderBrushSubtle");
                    tile.BorderThickness = new Thickness(1);
                }
                AutomationProperties.SetName(tile, "认证图标 " + info.Code);

                StackPanel stack = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                Brush iconBrush = UiTheme.Brush(selected ? "PrimaryBtnFg" : "IconPrimaryBrush");
                FrameworkElement vec = PackagingCertIcons.CreateWpfPreviewElement(info.Id, iconBrush, 15.0);
                if (vec != null)
                {
                    vec.HorizontalAlignment = HorizontalAlignment.Center;
                    vec.Margin = new Thickness(0, 0, 0, 2);
                    stack.Children.Add(vec);
                }

                TextBlock codeLbl = new TextBlock
                {
                    Text = info.Code,
                    FontSize = 10.5,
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

            RebuildActiveCertPills();
        }

        private void RebuildActiveCertPills()
        {
            List<string> activeIds = _session.Brief != null ? _session.Brief.GetEffectiveCertificationIds() : new List<string>();
            if (_certSelectedCountText != null)
                _certSelectedCountText.Text = activeIds.Count.ToString(CultureInfo.InvariantCulture);

            if (_certActivePillsPanel == null)
                return;
            _certActivePillsPanel.Children.Clear();

            if (activeIds.Count == 0)
            {
                TextBlock emptyLbl = new TextBlock
                {
                    Text = "未选择",
                    FontSize = 11.5,
                    Margin = new Thickness(1, 2, 0, 2)
                };
                emptyLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                _certActivePillsPanel.Children.Add(emptyLbl);
                return;
            }

            for (int i = 0; i < activeIds.Count; i++)
            {
                string id = activeIds[i];
                CertificationIconInfo info = PackagingCertIcons.FindById(id);
                string code = info != null && !string.IsNullOrWhiteSpace(info.Code) ? info.Code : id.ToUpperInvariant();

                Button pill = new Button
                {
                    Content = code,
                    Height = 22,
                    Padding = new Thickness(8, 0, 8, 0),
                    Margin = new Thickness(0, 0, 4, 4),
                    FontSize = 11,
                    ToolTip = info != null ? (info.Name + "（点击移除）") : "点击移除"
                };
                pill.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonCompact");
                string capturedId = id;
                pill.Click += delegate
                {
                    _session.ToggleCertificationIcon(capturedId);
                    TriggerFlatRefreshWithCollab(false);
                };
                _certActivePillsPanel.Children.Add(pill);
            }
        }

        private Button BuildColorSwatchButton(VisualStylePreset style)
        {
            Button btn = new Button
            {
                Height = 24,
                Padding = new Thickness(6, 0, 7, 0),
                Margin = new Thickness(0, 0, 4, 4),
                BorderThickness = new Thickness(1),
                ToolTip = style.DisplayName + " (" + style.PrimaryColorHex + " / " + style.AccentColorHex + ")"
            };
            btn.SetResourceReference(FrameworkElement.StyleProperty, "InspectorToolbarButton");
            btn.SetResourceReference(Control.BackgroundProperty, "SurfaceBg");
            btn.SetResourceReference(Control.BorderBrushProperty, "BorderBrushSubtle");

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Border primaryDot = new Border
            {
                Width = 9,
                Height = 9,
                CornerRadius = new CornerRadius(0),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            primaryDot.SetResourceReference(Border.BorderBrushProperty, "BorderBrushStrong");
            primaryDot.Background = TryParseSwatchBrush(style.PrimaryColorHex);

            Border accentDot = new Border
            {
                Width = 9,
                Height = 9,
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
                    _session.Brief.Mode = PackagingGenerationMode.FlatDielineArtwork;
                    _session.ViewMode = PackagingGenerationMode.FlatDielineArtwork;
                    _userEditedCompiledPrompt = false;
                    UpdateGenerateTabControls();
                    UpdateBusyAndCtaState();
                };
            if (_viewMode3DBtn != null)
                _viewMode3DBtn.Checked += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.Mode = PackagingGenerationMode.Studio3DMockup;
                    _session.ViewMode = PackagingGenerationMode.Studio3DMockup;
                    _userEditedCompiledPrompt = false;
                    UpdateGenerateTabControls();
                    UpdateBusyAndCtaState();
                };
            if (_showDielineHostBtn != null)
                _showDielineHostBtn.Click += delegate
                {
                    if (_syncingUi) return;
                    _session.ShowDielineOverlay = !_session.ShowDielineOverlay;
                };
            if (_replayCollabBtn != null)
                _replayCollabBtn.Click += delegate { PlayCollabShowcaseOnCanvas(false); };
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
            if (_emptyQuickFlatBtn != null) _emptyQuickFlatBtn.Click += delegate { TriggerFlatRefreshWithCollab(true); };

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

            // Bottom quick export buttons
            if (_exportFlatBtn != null) _exportFlatBtn.Click += delegate { HandleExportCurvedSvgClick(); };
            if (_exportCurrentBtn != null) _exportCurrentBtn.Click += delegate { HandleExportPngClick(); };
            if (_openOutputDirBtn != null) _openOutputDirBtn.Click += delegate { _session.OpenFolderPath(null); };

            // Right 3 tabs
            if (_tabContent != null) _tabContent.Checked += delegate { SwitchRightTab("content"); };
            if (_tabRefs != null) _tabRefs.Checked += delegate { SwitchRightTab("refs"); };
            if (_tabGenerate != null) _tabGenerate.Checked += delegate { SwitchRightTab("generate"); };

            // Tab 1: 设计
            if (_briefPromptBox != null)
                _briefPromptBox.TextChanged += delegate
                {
                    UpdateBriefPlaceholderVisibility();
                    if (_syncingUi) return;
                    _session.Brief.CustomPrompt = _briefPromptBox.Text ?? "";
                    _userEditedCompiledPrompt = false;
                    _compiledPromptOverride = "";
                };
            if (_clearBriefPromptBtn != null)
                _clearBriefPromptBtn.Click += delegate
                {
                    _session.Brief.CustomPrompt = "";
                    _session.Brief.BriefConfirmedByUser = false;
                    _userEditedCompiledPrompt = false;
                    _compiledPromptOverride = "";
                    if (_briefPromptBox != null) _briefPromptBox.Text = "";
                    UpdateBriefPlaceholderVisibility();
                };
            if (_refreshFlatPreviewBtn != null)
                _refreshFlatPreviewBtn.Click += delegate
                {
                    ReadContentInputsIntoBrief();
                    TriggerFlatRefreshWithCollab(true);
                };
            if (_categoryCombo != null)
                _categoryCombo.SelectionChanged += delegate
                {
                    if (_syncingUi) return;
                    ComboBoxItem item = _categoryCombo.SelectedItem as ComboBoxItem;
                    if (item != null && item.Tag is string)
                    {
                        ReadContentInputsIntoBrief();
                        _session.ApplyCategoryPreset((string)item.Tag, IsBriefUsingSampleOrEmpty());
                        TriggerFlatRefreshWithCollab(false);
                    }
                };

            if (_brandNameBox != null) _brandNameBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_productNameBox != null) _productNameBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_taglineBox != null) _taglineBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_modelCodeBox != null) _modelCodeBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_sellingPointsBox != null) _sellingPointsBox.TextChanged += delegate { OnBriefTextEdited(); };
            if (_specSummaryBox != null) _specSummaryBox.TextChanged += delegate { OnBriefTextEdited(); };

            if (_toggleMoreCopyBtn != null)
                _toggleMoreCopyBtn.Click += delegate
                {
                    _isMoreCopyExpanded = !_isMoreCopyExpanded;
                    if (_moreCopyPanel != null) _moreCopyPanel.Visibility = _isMoreCopyExpanded ? Visibility.Visible : Visibility.Collapsed;
                    if (_moreCopyToggleLabel != null) _moreCopyToggleLabel.Text = _isMoreCopyExpanded ? "收起" : "展开";
                };

            if (_clearCertsBtn != null)
                _clearCertsBtn.Click += delegate
                {
                    _session.ClearCertifications();
                    TriggerFlatRefreshWithCollab(false);
                };
            if (_toggleCertGridBtn != null)
                _toggleCertGridBtn.Click += delegate
                {
                    _isCertPickerExpanded = !_isCertPickerExpanded;
                    if (_certPickerDrawer != null) _certPickerDrawer.Visibility = _isCertPickerExpanded ? Visibility.Visible : Visibility.Collapsed;
                    if (_toggleCertGridBtn != null) _toggleCertGridBtn.Content = _isCertPickerExpanded ? "收起" : "选择";
                };
            if (_includeBarcodeToggle != null)
                _includeBarcodeToggle.Click += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.IncludeBarcode = _includeBarcodeToggle.IsChecked == true;
                    _session.IsDirty = true;
                    TriggerFlatRefreshWithCollab(false);
                };

            if (_toggleStyleSectionBtn != null)
                _toggleStyleSectionBtn.Click += delegate
                {
                    _isStyleSectionExpanded = !_isStyleSectionExpanded;
                    if (_styleSectionPanel != null) _styleSectionPanel.Visibility = _isStyleSectionExpanded ? Visibility.Visible : Visibility.Collapsed;
                    if (_styleSectionToggleLabel != null) _styleSectionToggleLabel.Text = _isStyleSectionExpanded ? "收起" : "展开";
                };
            if (_layoutTemplateCombo != null)
                _layoutTemplateCombo.SelectionChanged += delegate
                {
                    if (_syncingUi) return;
                    ComboBoxItem item = _layoutTemplateCombo.SelectedItem as ComboBoxItem;
                    if (item != null && item.Tag is string)
                    {
                        string key = (string)item.Tag;
                        bool syncStyle = !PackagingPresets.IsPromptDriven(key) && string.IsNullOrWhiteSpace(_session.Brief.CustomPrompt);
                        _session.ApplyLayoutTemplate(key, syncStyle);
                        TriggerFlatRefreshWithCollab(false);
                    }
                };
            if (_visualStyleCombo != null)
                _visualStyleCombo.SelectionChanged += delegate
                {
                    if (_syncingUi) return;
                    ComboBoxItem item = _visualStyleCombo.SelectedItem as ComboBoxItem;
                    if (item != null && item.Tag is string)
                    {
                        _session.ApplyVisualStyle((string)item.Tag, true);
                        TriggerFlatRefreshWithCollab(false);
                    }
                };
            if (_clearColorsBtn != null)
                _clearColorsBtn.Click += delegate
                {
                    _session.Brief.PrimaryColorHex = "";
                    _session.Brief.AccentColorHex = "";
                    _session.Brief.StyleKey = PackagingPresets.PromptDrivenKey;
                    _session.Brief.LayoutTemplateKey = PackagingPresets.PromptDrivenKey;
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

            // Tab 2: 素材
            if (_addProductPhotoBtn != null) _addProductPhotoBtn.Click += delegate { PromptAddReferenceImages(ReferenceImageRole.ProductPhoto, true); };
            if (_retouchProductBtn != null) _retouchProductBtn.Click += delegate { HandleRetouchProductClick(); };
            if (_retouchShowAfterBtn != null)
                _retouchShowAfterBtn.Checked += delegate
                {
                    _showRetouchedPreview = true;
                    UpdateRetouchCompareImage();
                };
            if (_retouchShowBeforeBtn != null)
                _retouchShowBeforeBtn.Checked += delegate
                {
                    _showRetouchedPreview = false;
                    UpdateRetouchCompareImage();
                };
            if (_clearRetouchBtn != null)
                _clearRetouchBtn.Click += delegate
                {
                    _session.ClearRetouchedProduct();
                    _session.NotifyToast("已清除精修图", ToastLevel.Info);
                };
            if (_addLogoBtn != null) _addLogoBtn.Click += delegate { PromptAddReferenceImages(ReferenceImageRole.BrandLogo, false); };
            if (_addStyleRefBtn != null) _addStyleRefBtn.Click += delegate { PromptAddReferenceImages(ReferenceImageRole.StyleReference, true); };
            if (_clearAllRefsBtn != null)
                _clearAllRefsBtn.Click += delegate
                {
                    _session.ClearReferenceImages(null);
                    _session.ClearRetouchedProduct();
                    _session.NotifyToast("已清空素材", ToastLevel.Info);
                };

            WireRoleDropCard(_productPhotoDropCard, ReferenceImageRole.ProductPhoto);
            WireRoleDropCard(_logoDropCard, ReferenceImageRole.BrandLogo);
            WireRoleDropCard(_styleRefDropCard, ReferenceImageRole.StyleReference);

            // Tab 3: 生成
            if (_openImageApiSettingsBtn != null) _openImageApiSettingsBtn.Click += delegate { _session.OpenUnifiedImageApiSettings(); };
            if (_relayModelCombo != null)
                _relayModelCombo.SelectionChanged += delegate
                {
                    if (_syncingUi || _relayModelCombo.SelectedItem == null) return;
                    string chosen = Convert.ToString(_relayModelCombo.SelectedItem, CultureInfo.InvariantCulture);
                    if (string.IsNullOrWhiteSpace(chosen)) return;
                    ApplySelectedRelayModel(chosen.Trim());
                };

            if (_step1RunBtn != null) _step1RunBtn.Click += delegate { HandleRetouchProductClick(); };
            if (_step2RunBtn != null)
                _step2RunBtn.Click += delegate
                {
                    _session.Brief.Mode = PackagingGenerationMode.FlatDielineArtwork;
                    HandlePrimaryGenerateClick();
                };
            if (_step3RunBtn != null) _step3RunBtn.Click += delegate { HandleOptimizeAndOutlineClick(); };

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

            if (_outlineTextToggle != null)
                _outlineTextToggle.Click += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.EnableVectorCurveExport = _outlineTextToggle.IsChecked == true;
                    _session.IsDirty = true;
                };
            if (_embedBitmapToggle != null)
                _embedBitmapToggle.Click += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.EmbedHighResBitmapInSvg = _embedBitmapToggle.IsChecked == true;
                    _session.IsDirty = true;
                };
            if (_vectorizeMotifsToggle != null)
                _vectorizeMotifsToggle.Click += delegate
                {
                    if (_syncingUi) return;
                    _session.Brief.EnableMotifVectorization = _vectorizeMotifsToggle.IsChecked == true;
                    _session.IsDirty = true;
                };

            if (_togglePromptPreviewBtn != null)
                _togglePromptPreviewBtn.Click += delegate
                {
                    _isPromptPreviewExpanded = !_isPromptPreviewExpanded;
                    if (_promptPreviewPanel != null) _promptPreviewPanel.Visibility = _isPromptPreviewExpanded ? Visibility.Visible : Visibility.Collapsed;
                    if (_promptPreviewToggleLabel != null) _promptPreviewToggleLabel.Text = _isPromptPreviewExpanded ? "收起" : "展开";
                    if (_isPromptPreviewExpanded)
                        UpdatePromptBoxPreview();
                };
            if (_autoBuildPromptBtn != null)
                _autoBuildPromptBtn.Click += delegate
                {
                    ReadContentInputsIntoBrief();
                    _userEditedCompiledPrompt = false;
                    _compiledPromptOverride = "";
                    UpdatePromptBoxPreview();
                };
            if (_promptPreviewBox != null)
                _promptPreviewBox.TextChanged += delegate
                {
                    if (_syncingUi) return;
                    _userEditedCompiledPrompt = true;
                    _compiledPromptOverride = _promptPreviewBox.Text ?? "";
                };

            // Pinned footer
            if (_generatePrimaryBtn != null) _generatePrimaryBtn.Click += delegate { HandlePrimaryGenerateClick(); };
        }

        private void ApplySelectedRelayModel(string modelName)
        {
            if (string.IsNullOrWhiteSpace(modelName))
                return;
            try
            {
                if (_session.Settings != null)
                {
                    _session.Settings.ImageModel = modelName;
                    _session.Settings.SaveImageApiSettings(true);
                }
                else
                {
                    _session.ApiConfig.Model = modelName;
                }
            }
            catch
            {
                _session.ApiConfig.Model = modelName;
            }
            UpdateGenerateApiStatusCard();
            SyncFooterUi();
        }

        private void UpdateBriefPlaceholderVisibility()
        {
            if (_briefPromptPlaceholder == null || _briefPromptBox == null)
                return;
            _briefPromptPlaceholder.Visibility = string.IsNullOrEmpty(_briefPromptBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void UpdateDielineToggleVisuals()
        {
            bool isFlat = _session.ViewMode == PackagingGenerationMode.FlatDielineArtwork;
            if (_showDielineHostBtn != null)
            {
                _showDielineHostBtn.Visibility = isFlat ? Visibility.Visible : Visibility.Collapsed;
                _showDielineHostBtn.Tag = _session.ShowDielineOverlay ? "Active" : null;
            }
            if (_showDielineDot != null)
            {
                _showDielineDot.SetResourceReference(
                    Border.BackgroundProperty,
                    _session.ShowDielineOverlay ? "SuccessBrush" : "TextDisabledBrush");
            }
            if (_showDielineLabel != null)
            {
                _showDielineLabel.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    _session.ShowDielineOverlay ? "TextPrimaryBrush" : "TextMutedBrush");
            }
        }

        // ==================== Live Host AI-Turn Multi-Cursor Collaboration ====================

        private void SubscribeHostAiActivity()
        {
            if (_detached || _subscribedToAiActivity)
                return;
            if (_aiActivityHost == null)
                _aiActivityHost = _session.ResolveAiActivityHost();
            if (_aiActivityHost == null)
                return;

            _aiActivityHost.AiActivityChanged += OnHostAiActivityChanged;
            _subscribedToAiActivity = true;
        }

        private void UnsubscribeHostAiActivity()
        {
            if (!_subscribedToAiActivity || _aiActivityHost == null)
                return;
            _aiActivityHost.AiActivityChanged -= OnHostAiActivityChanged;
            _subscribedToAiActivity = false;
        }

        internal void SyncHostAiActivityOnActivated()
        {
            if (_detached)
                return;
            SubscribeHostAiActivity();
            if (_aiActivityHost != null && _aiActivityHost.IsAiBusy && (IsLoaded || _isViewLoaded))
            {
                ApplyHostAiActivity(true, _aiActivityHost.CurrentAiPhaseText, false);
            }
        }

        private void OnViewLoaded(object sender, RoutedEventArgs e)
        {
            if (_detached)
                return;
            _isViewLoaded = true;
            SubscribeHostAiActivity();

            if (_aiActivityHost != null && _aiActivityHost.IsAiBusy)
            {
                ApplyHostAiActivity(true, _aiActivityHost.CurrentAiPhaseText, false);
            }
        }

        private void OnViewUnloaded(object sender, RoutedEventArgs e)
        {
            _isViewLoaded = false;
            _isHostAiTurnRunning = false;
            UnsubscribeHostAiActivity();
            if (_collabCanvas != null)
                _collabCanvas.StopImmediate();
        }

        private void OnHostAiActivityChanged(bool isBusy, string phaseText)
        {
            if (_detached)
                return;

            if (Dispatcher.CheckAccess())
                HandleHostAiActivityOnUi(isBusy, phaseText);
            else
                Dispatcher.BeginInvoke(new Action(delegate { HandleHostAiActivityOnUi(isBusy, phaseText); }));
        }

        private void HandleHostAiActivityOnUi(bool isBusy, string phaseText)
        {
            if (_detached)
                return;
            if (!IsLoaded && !_isViewLoaded)
                return;

            ApplyHostAiActivity(isBusy, phaseText, false);
        }

        private void ApplyHostAiActivity(bool isBusy, string phaseText, bool forceMotionForAudit)
        {
            if (_detached || _collabCanvas == null)
                return;

            if (isBusy)
            {
                _isHostAiTurnRunning = true;

                if (forceMotionForAudit)
                {
                    _collabCanvas.SetReduceMotion(false);
                }
                else
                {
                    SyncReduceMotionToCollabCanvas();
                    if (_collabCanvas.ReduceMotion)
                        return;
                }

                if (_session.IsBusy || _collabCanvas.IsLiveAiMode)
                {
                    if (_collabCanvas.IsLiveAiMode)
                    {
                        LayoutCanvasArtwork();
                        _collabCanvas.SetArtboardViewportRect(ResolveArtboardViewportRect());
                        _collabCanvas.UpdateLiveGeometry(
                            _session.Dieline,
                            ComputeCurrentNormalizedDielineRect(),
                            _session.GetActiveCertificationCodes());
                        _collabCanvas.UpdateLivePhaseText(phaseText);
                    }
                    return;
                }

                LayoutCanvasArtwork();
                SyncEnabledAgentsToCollabCanvas();
                _collabCanvas.SetArtboardViewportRect(ResolveArtboardViewportRect());
                _collabCanvas.StartLiveAiMode(
                    _session.Dieline,
                    ComputeCurrentNormalizedDielineRect(),
                    _session.GetActiveDesignTitleForCollab(),
                    _session.GetActiveCertificationCodes(),
                    delegate
                    {
                        if (_session.IsBusy)
                            _session.CancelWork();
                        if (_aiActivityHost != null && _aiActivityHost.IsAiBusy)
                            _aiActivityHost.RequestStopAiTurn();
                        _isHostAiTurnRunning = false;
                        if (_collabCanvas != null)
                            _collabCanvas.StopImmediate();
                    });

                if (!string.IsNullOrWhiteSpace(phaseText))
                    _collabCanvas.UpdateLivePhaseText(phaseText);
            }
            else
            {
                bool wasRunning = _isHostAiTurnRunning;
                _isHostAiTurnRunning = false;

                if (_session.IsBusy)
                    return;

                if (_collabCanvas.IsLiveAiMode || (wasRunning && _collabCanvas.IsAnimating))
                {
                    _collabCanvas.FinishWithReveal(
                        delegate
                        {
                            if (!_detached)
                            {
                                RefreshPreviewCanvas(false);
                                RebuildGalleryStrip();
                            }
                        },
                        null);
                }
            }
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

        private void SyncEnabledAgentsToCollabCanvas()
        {
            if (_collabCanvas == null || _session.Brief == null)
                return;
            _collabCanvas.SetEnabledAgents(_session.Brief.EnabledAgentKeys);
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
            bool liveAiActive = _session.IsBusy || _isHostAiTurnRunning || (_collabCanvas != null && _collabCanvas.IsLiveAiMode);
            if (!playChoreography || _collabCanvas == null || liveAiActive)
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
            if (_detached || _collabCanvas == null || _session.IsBusy || _isHostAiTurnRunning || _collabCanvas.IsLiveAiMode)
                return;

            SyncReduceMotionToCollabCanvas();
            if (renderNewFlatAtMidpoint && _session.LatestFlatRender == null)
            {
                _session.RenderOfflineFlatPreview(true, true);
                FitView();
            }

            LayoutCanvasArtwork();
            SyncEnabledAgentsToCollabCanvas();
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
                UpdateDielineToggleVisuals();

                // Right tab active state
                SyncActiveRightTabVisuals();

                // Tab 1: 设计
                PackagingBrief b = _session.Brief;
                SetTextIfDifferent(_briefPromptBox, b.CustomPrompt);
                UpdateBriefPlaceholderVisibility();
                SelectComboByTag(_categoryCombo, b.CategoryKey);
                SetTextIfDifferent(_brandNameBox, b.BrandName);
                SetTextIfDifferent(_productNameBox, b.ProductName);
                SetTextIfDifferent(_taglineBox, b.Tagline);
                SetTextIfDifferent(_modelCodeBox, b.ModelCode);
                SetTextIfDifferent(_sellingPointsBox, b.SellingPoints);
                SetTextIfDifferent(_specSummaryBox, b.SpecSummary);
                if (_includeBarcodeToggle != null)
                    _includeBarcodeToggle.IsChecked = b.IncludeBarcode;
                SelectComboByTag(_layoutTemplateCombo, b.LayoutTemplateKey);
                SelectComboByTag(_visualStyleCombo, b.StyleKey);
                SetTextIfDifferent(_primaryColorBox, b.PrimaryColorHex);
                SetTextIfDifferent(_accentColorBox, b.AccentColorHex);
                UpdateColorSwatchPreviews();
                RebuildCertIconTiles();
                SyncEnabledAgentsToCollabCanvas();

                // Tab 2: 素材
                RebuildReferenceLists();
                UpdateRetouchSectionUi();

                // Tab 3: 生成
                PopulateRelayModelsDropdown();
                SelectComboByTag(_renderAngleCombo, b.AngleKey);
                SelectComboByString(_aspectRatioCombo, b.AspectRatio);
                SelectComboByString(_outputSizeCombo, b.OutputSize);
                int vc = b.GetClampedVariantCount();
                if (_variant1Btn != null) _variant1Btn.IsChecked = (vc == 1);
                if (_variant2Btn != null) _variant2Btn.IsChecked = (vc == 2);
                if (_variant3Btn != null) _variant3Btn.IsChecked = (vc == 3);
                if (_variant4Btn != null) _variant4Btn.IsChecked = (vc == 4);
                if (_outlineTextToggle != null)
                    _outlineTextToggle.IsChecked = b.EnableVectorCurveExport;
                if (_embedBitmapToggle != null)
                    _embedBitmapToggle.IsChecked = b.EmbedHighResBitmapInSvg;
                if (_vectorizeMotifsToggle != null)
                    _vectorizeMotifsToggle.IsChecked = b.EnableMotifVectorization;
                UpdateGenerateTabControls();
                UpdateGenerateApiStatusCard();
                UpdatePipelineStripUi();

                // Footer
                SyncFooterUi();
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

            if (_collabCanvas != null && _collabCanvas.IsLiveAiMode)
            {
                _collabCanvas.UpdateLiveGeometry(
                    _session.Dieline,
                    ComputeCurrentNormalizedDielineRect(),
                    _session.GetActiveCertificationCodes());
                if (_session.IsBusy && !string.IsNullOrWhiteSpace(_session.BusyMessage))
                    _collabCanvas.UpdateLivePhaseText(_session.BusyMessage);
            }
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
                UpdatePipelineStripUi();
                if (_isPromptPreviewExpanded)
                    UpdatePromptBoxPreview();
            }
            if (_paramsScroll != null)
                _paramsScroll.ScrollToTop();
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
            SyncFooterUi();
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

                if (_emptyStateTitle != null)
                {
                    _emptyStateTitle.Text = _session.ViewMode == PackagingGenerationMode.Studio3DMockup
                        ? "暂无 3D 预览"
                        : "同步刀线开始设计";
                }

                if (_canvasMetaText != null)
                {
                    _canvasMetaText.Text = "";
                    _canvasMetaText.ToolTip = null;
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
                string meta = BuildConciseCanvasMeta(caption);
                _canvasMetaText.Text = meta;
                _canvasMetaText.ToolTip = string.IsNullOrWhiteSpace(caption) ? (string.IsNullOrEmpty(meta) ? null : meta) : caption;
            }

            if (resetViewport)
            {
                _session.Zoom = 1.0;
                _session.Pan = new Vector(0, 0);
            }
            LayoutCanvasArtwork();
            UpdateZoomLabel();
        }

        private string BuildConciseCanvasMeta(string rawCaption)
        {
            List<string> segs = new List<string>();

            // 1. Dimensions (e.g., 2200×1950)
            if (_currentCanvasBitmap != null && _currentCanvasBitmap.PixelWidth > 0 && _currentCanvasBitmap.PixelHeight > 0)
            {
                segs.Add(_currentCanvasBitmap.PixelWidth.ToString(CultureInfo.InvariantCulture)
                    + "×"
                    + _currentCanvasBitmap.PixelHeight.ToString(CultureInfo.InvariantCulture));
            }

            // 2. Source / model name
            PackagingDesignResult sel = _session.SelectedResult;
            if (sel != null && !string.IsNullOrWhiteSpace(sel.ModelName))
            {
                string m = sel.ModelName.Trim();
                if (!string.Equals(m, "标准包装版面", StringComparison.Ordinal))
                    segs.Add(m);
            }
            else if (_session.HasGeneratedFlatBitmap && _session.LatestFlatBitmap != null && !string.IsNullOrWhiteSpace(_session.LatestFlatBitmap.ModelName))
            {
                segs.Add(_session.LatestFlatBitmap.ModelName.Trim());
            }

            // 3. Curve path count
            if (_session.HasCurvedSvgOutput)
            {
                int totalCurves = _session.LastOutlinedCurveCount + _session.LastVectorizedMotifCount;
                if (totalCurves > 0)
                    segs.Add(totalCurves.ToString(CultureInfo.InvariantCulture) + " 曲线");
            }

            if (segs.Count > 0)
                return string.Join(" · ", segs.ToArray());

            return string.IsNullOrWhiteSpace(rawCaption) ? "" : rawCaption.Trim();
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
                _galleryCountText.Text = items.Count.ToString(CultureInfo.InvariantCulture);
            if (_galleryEmptyText != null)
                _galleryEmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            for (int i = 0; i < items.Count; i++)
            {
                PackagingDesignResult rec = items[i];
                bool isSelected = ReferenceEquals(_session.SelectedResult, rec);

                Border card = new Border
                {
                    Width = 92,
                    Padding = new Thickness(4),
                    Margin = new Thickness(0, 0, 8, 0),
                    BorderThickness = new Thickness(isSelected ? 1.5 : 1.0),
                    Cursor = Cursors.Hand,
                    SnapsToDevicePixels = true
                };
                card.SetResourceReference(Border.CornerRadiusProperty, "RadiusField");
                card.SetResourceReference(Border.BackgroundProperty, isSelected ? "SelectedBg" : "SurfaceElevatedBg");
                card.SetResourceReference(Border.BorderBrushProperty, isSelected ? "BorderBrushStrong" : "BorderBrushSubtle");

                Grid cardGrid = new Grid();
                cardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
                cardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                Border thumbBox = new Border
                {
                    CornerRadius = new CornerRadius(0),
                    ClipToBounds = true
                };
                thumbBox.SetResourceReference(Border.BackgroundProperty, "CanvasBg");
                Grid thumbOverlay = new Grid();
                byte[] thumbBytes = PackagingDesignSession.ReadResultBytes(rec);
                BitmapSource thumbBmp = PackagingDesignSession.DecodeBitmapSource(thumbBytes, 140);
                if (thumbBmp != null)
                {
                    Image img = new Image { Source = thumbBmp, Stretch = Stretch.Uniform };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    thumbOverlay.Children.Add(img);
                }

                string modeShort;
                string badgeBgKey;
                string badgeBorderKey;
                string badgeFgKey;
                if (rec.Mode == PackagingGenerationMode.Studio3DMockup)
                {
                    modeShort = "3D";
                    badgeBgKey = "WarningSoftBrush";
                    badgeBorderKey = "WarningBorderBrush";
                    badgeFgKey = "WarningBrush";
                }
                else if (rec.IsOfflineLayout)
                {
                    modeShort = "排版";
                    badgeBgKey = "InfoSoftBrush";
                    badgeBorderKey = "InfoBorderBrush";
                    badgeFgKey = "InfoBrush";
                }
                else
                {
                    modeShort = "AI";
                    badgeBgKey = "SuccessSoftBrush";
                    badgeBorderKey = "SuccessBorderBrush";
                    badgeFgKey = "SuccessBrush";
                }

                Border modeBadge = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(3, 0, 0, 3),
                    Padding = new Thickness(4, 1, 4, 1),
                    BorderThickness = new Thickness(1),
                    IsHitTestVisible = false,
                    SnapsToDevicePixels = true
                };
                modeBadge.SetResourceReference(Border.CornerRadiusProperty, "RadiusField");
                modeBadge.SetResourceReference(Border.BackgroundProperty, badgeBgKey);
                modeBadge.SetResourceReference(Border.BorderBrushProperty, badgeBorderKey);
                TextBlock modeBadgeText = new TextBlock
                {
                    Text = modeShort,
                    FontSize = 10,
                    FontWeight = FontWeights.Medium,
                    VerticalAlignment = VerticalAlignment.Center
                };
                modeBadgeText.SetResourceReference(TextBlock.ForegroundProperty, badgeFgKey);
                modeBadge.Child = modeBadgeText;
                thumbOverlay.Children.Add(modeBadge);

                thumbBox.Child = thumbOverlay;
                Grid.SetRow(thumbBox, 0);
                cardGrid.Children.Add(thumbBox);

                Button delBtn = new Button
                {
                    Width = 18,
                    Height = 18,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2, 2, 0),
                    ToolTip = "移除"
                };
                delBtn.SetResourceReference(FrameworkElement.StyleProperty, "IconButtonCompact");
                UiTheme.ConfigureIconButton(delBtn, "IconGeoClose", 9, "删除记录", null, "IconDefaultBrush");
                string delId = rec.Id;
                delBtn.Click += delegate(object s, RoutedEventArgs ev)
                {
                    ev.Handled = true;
                    _session.DeleteGalleryItem(delId);
                };
                Grid.SetRow(delBtn, 0);
                cardGrid.Children.Add(delBtn);

                TextBlock meta = new TextBlock
                {
                    Text = rec.Timestamp.ToString("HH:mm", CultureInfo.InvariantCulture),
                    FontSize = 10.5,
                    FontWeight = isSelected ? FontWeights.Medium : FontWeights.Normal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(2, 3, 2, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                meta.SetResourceReference(TextBlock.ForegroundProperty, isSelected ? "TextPrimaryBrush" : "TextMutedBrush");
                Grid.SetRow(meta, 1);
                cardGrid.Children.Add(meta);

                card.Child = cardGrid;
                string pickId = rec.Id;
                card.MouseLeftButtonDown += delegate { _session.SelectGalleryItem(pickId); };

                _galleryStripPanel.Children.Add(card);
            }
        }

        // ==================== Tab 2: Assets & Product Retouching ====================

        private void RebuildReferenceLists()
        {
            RebuildCompactRefRows(ReferenceImageRole.ProductPhoto, _productPhotoListPanel, _productPhotoCountText, _productPhotoEmptyHint);
            RebuildCompactRefRows(ReferenceImageRole.BrandLogo, _logoListPanel, _logoCountText, _logoEmptyHint);
            RebuildStyleRefGrid();

            if (_clearAllRefsBtn != null)
                _clearAllRefsBtn.Visibility = (_session.ReferenceImages.Count > 0 || _session.HasRetouchedProduct)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }

        private void RebuildCompactRefRows(ReferenceImageRole role, StackPanel host, TextBlock countLabel, TextBlock emptyHint)
        {
            if (host == null) return;
            host.Children.Clear();

            List<ReferenceImageItem> items = _session.GetReferenceImagesByRole(role);
            if (countLabel != null)
                countLabel.Text = items.Count.ToString(CultureInfo.InvariantCulture);
            if (emptyHint != null)
                emptyHint.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            for (int i = 0; i < items.Count; i++)
            {
                ReferenceImageItem item = items[i];
                Border rowBorder = new Border
                {
                    Padding = new Thickness(6),
                    Margin = new Thickness(0, 0, 0, i < items.Count - 1 ? 6 : 0),
                    BorderThickness = new Thickness(1)
                };
                rowBorder.SetResourceReference(Border.CornerRadiusProperty, "RadiusField");
                rowBorder.SetResourceReference(Border.BackgroundProperty, "DrawerSurfaceBg");
                rowBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Border thumbWrap = new Border
                {
                    Width = 36,
                    Height = 36,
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
                    Text = string.IsNullOrWhiteSpace(item.Label) ? System.IO.Path.GetFileName(item.FilePath) : item.Label,
                    FontSize = 12,
                    FontWeight = FontWeights.Medium,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                nameText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                info.Children.Add(nameText);

                if (item.PixelWidth > 0 && item.PixelHeight > 0)
                {
                    TextBlock dimText = new TextBlock
                    {
                        Text = item.PixelWidth + "×" + item.PixelHeight,
                        FontSize = 10.5,
                        Margin = new Thickness(0, 1, 0, 0)
                    };
                    dimText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                    info.Children.Add(dimText);
                }
                Grid.SetColumn(info, 1);
                g.Children.Add(info);

                Button delBtn = new Button
                {
                    Width = 24,
                    Height = 24,
                    Padding = new Thickness(0),
                    Margin = new Thickness(4, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "移除"
                };
                delBtn.SetResourceReference(FrameworkElement.StyleProperty, "InspectorToolbarButton");
                UiTheme.ConfigureIconButton(delBtn, "IconGeoTrash", 12, "移除图片", null, "IconMutedBrush");
                string capturedId = item.Id;
                delBtn.Click += delegate { _session.RemoveReferenceImage(capturedId); };
                Grid.SetColumn(delBtn, 2);
                g.Children.Add(delBtn);

                rowBorder.Child = g;
                host.Children.Add(rowBorder);
            }
        }

        private void RebuildStyleRefGrid()
        {
            if (_styleRefListPanel == null)
                return;
            _styleRefListPanel.Children.Clear();

            List<ReferenceImageItem> items = _session.GetReferenceImagesByRole(ReferenceImageRole.StyleReference);
            if (_styleRefCountText != null)
                _styleRefCountText.Text = items.Count.ToString(CultureInfo.InvariantCulture);
            if (_styleRefEmptyHint != null)
                _styleRefEmptyHint.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            for (int i = 0; i < items.Count; i++)
            {
                ReferenceImageItem item = items[i];
                Border tile = new Border
                {
                    Width = 88,
                    Height = 66,
                    Margin = new Thickness(0, 0, 6, 6),
                    CornerRadius = new CornerRadius(0),
                    BorderThickness = new Thickness(1),
                    ClipToBounds = true,
                    ToolTip = string.IsNullOrWhiteSpace(item.Label) ? System.IO.Path.GetFileName(item.FilePath) : item.Label
                };
                tile.SetResourceReference(Border.BackgroundProperty, "CanvasBg");
                tile.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");

                Grid cell = new Grid();
                BitmapSource bmp = !string.IsNullOrWhiteSpace(item.FilePath)
                    ? PackagingDesignSession.DecodeBitmapFromFile(item.FilePath, 140)
                    : PackagingDesignSession.DecodeBitmapSource(item.InlineBytes, 140);
                if (bmp != null)
                {
                    Image img = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    cell.Children.Add(img);
                }

                Border delWrap = new Border
                {
                    Width = 18,
                    Height = 18,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 3, 3, 0),
                    Opacity = 0.88
                };
                delWrap.SetResourceReference(Border.CornerRadiusProperty, "RadiusSegment");
                delWrap.SetResourceReference(Border.BackgroundProperty, "CanvasToolBg");

                Button delBtn = new Button
                {
                    Width = 18,
                    Height = 18,
                    ToolTip = "移除"
                };
                delBtn.SetResourceReference(FrameworkElement.StyleProperty, "IconButtonCompact");
                UiTheme.ConfigureIconButton(delBtn, "IconGeoClose", 9, "移除参考图", null, "CanvasTextBrush");
                string capturedId = item.Id;
                delBtn.Click += delegate { _session.RemoveReferenceImage(capturedId); };
                delWrap.Child = delBtn;
                cell.Children.Add(delWrap);

                tile.Child = cell;
                _styleRefListPanel.Children.Add(tile);
            }
        }

        private void UpdateRetouchSectionUi()
        {
            bool hasProduct = _session.HasReferenceRole(ReferenceImageRole.ProductPhoto);
            bool isRetouching = _session.IsRetouchingProduct;
            bool hasRetouched = _session.HasRetouchedProduct && _session.LatestRetouchedProduct != null;

            if (_retouchProductBtn != null)
            {
                _retouchProductBtn.IsEnabled = !isRetouching && !_session.IsBusy;
                if (hasProduct && !hasRetouched)
                {
                    _retouchProductBtn.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButtonCompact");
                    _retouchProductBtn.ClearValue(Control.BackgroundProperty);
                    _retouchProductBtn.ClearValue(Control.BorderBrushProperty);
                    _retouchProductBtn.ClearValue(Control.BorderThicknessProperty);
                }
                else
                {
                    _retouchProductBtn.SetResourceReference(FrameworkElement.StyleProperty, "InspectorToolbarButton");
                    _retouchProductBtn.SetResourceReference(Control.BackgroundProperty, "SurfaceBg");
                    _retouchProductBtn.SetResourceReference(Control.BorderBrushProperty, "BorderBrushSubtle");
                    _retouchProductBtn.BorderThickness = new Thickness(1);
                }
            }
            if (_retouchProductIcon != null)
            {
                string brushKey = (hasProduct && !hasRetouched) ? "PrimaryBtnFg" : "IconPrimaryBrush";
                _retouchProductIcon.Content = UiTheme.BuildStrokeIcon("IconGeoSparkleSmall", 13, brushKey);
            }
            if (_retouchProductLabel != null)
            {
                _retouchProductLabel.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    (hasProduct && !hasRetouched) ? "PrimaryBtnFg" : "TextPrimaryBrush");
                if (isRetouching)
                    _retouchProductLabel.Text = "精修中…";
                else if (hasRetouched)
                    _retouchProductLabel.Text = "重新精修";
                else
                    _retouchProductLabel.Text = "精修产品图";
            }

            if (_retouchStatusBadge != null)
                _retouchStatusBadge.Visibility = hasRetouched ? Visibility.Visible : Visibility.Collapsed;
            if (_retouchStatusBadgeText != null)
                _retouchStatusBadgeText.Text = "已精修";

            if (_retouchCompareCard != null)
                _retouchCompareCard.Visibility = hasRetouched ? Visibility.Visible : Visibility.Collapsed;

            if (hasRetouched)
            {
                RetouchedProductAsset asset = _session.LatestRetouchedProduct;
                if (_retouchCompareMeta != null)
                {
                    _retouchCompareMeta.Text = (asset.Width > 0 && asset.Height > 0)
                        ? (asset.Width + "×" + asset.Height)
                        : "";
                }
                if (_retouchShowAfterBtn != null) _retouchShowAfterBtn.IsChecked = _showRetouchedPreview;
                if (_retouchShowBeforeBtn != null) _retouchShowBeforeBtn.IsChecked = !_showRetouchedPreview;
                UpdateRetouchCompareImage();
            }
            else if (_retouchCompareImage != null)
            {
                _retouchCompareImage.Source = null;
                _lastDecodedRetouchBytes = null;
                _cachedRetouchBitmap = null;
            }
        }

        private void UpdateRetouchCompareImage()
        {
            if (_retouchCompareImage == null)
                return;

            RetouchedProductAsset asset = _session.LatestRetouchedProduct;
            if (asset == null)
            {
                _retouchCompareImage.Source = null;
                return;
            }

            if (_showRetouchedPreview)
            {
                byte[] bytes = asset.ImageBytes;
                if ((bytes == null || bytes.Length == 0) && !string.IsNullOrWhiteSpace(asset.RetouchedFilePath) && File.Exists(asset.RetouchedFilePath))
                {
                    try { bytes = File.ReadAllBytes(asset.RetouchedFilePath); }
                    catch { bytes = null; }
                }
                if (bytes != null && !ReferenceEquals(bytes, _lastDecodedRetouchBytes))
                {
                    _lastDecodedRetouchBytes = bytes;
                    _cachedRetouchBitmap = PackagingDesignSession.DecodeBitmapSource(bytes, 360);
                }
                _retouchCompareImage.Source = _cachedRetouchBitmap;
            }
            else
            {
                string srcPath = asset.SourceFilePath ?? "";
                if (string.IsNullOrWhiteSpace(srcPath))
                {
                    List<ReferenceImageItem> prods = _session.GetReferenceImagesByRole(ReferenceImageRole.ProductPhoto);
                    if (prods.Count > 0)
                        srcPath = prods[0].FilePath ?? "";
                }
                if (!string.Equals(srcPath, _lastRetouchOrigPath, StringComparison.OrdinalIgnoreCase))
                {
                    _lastRetouchOrigPath = srcPath;
                    _cachedRetouchOrigBitmap = !string.IsNullOrWhiteSpace(srcPath)
                        ? PackagingDesignSession.DecodeBitmapFromFile(srcPath, 360)
                        : null;
                    if (_cachedRetouchOrigBitmap == null)
                    {
                        List<ReferenceImageItem> prods = _session.GetReferenceImagesByRole(ReferenceImageRole.ProductPhoto);
                        if (prods.Count > 0 && prods[0].InlineBytes != null)
                            _cachedRetouchOrigBitmap = PackagingDesignSession.DecodeBitmapSource(prods[0].InlineBytes, 360);
                    }
                }
                _retouchCompareImage.Source = _cachedRetouchOrigBitmap;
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
                _session.NotifyToast("已添加 " + added + " 张图片", ToastLevel.Success);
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
                    _session.NotifyToast("已添加 " + added + " 张图片", ToastLevel.Success);
                }
                e.Handled = true;
            };
        }

        // ==================== Tab 3: Generate & Connected 3-Step Pipeline ====================

        private void UpdateGenerateTabControls()
        {
            bool is3D = _session.ViewMode == PackagingGenerationMode.Studio3DMockup
                || _session.Brief.Mode == PackagingGenerationMode.Studio3DMockup;
            if (_angleSection != null)
                _angleSection.Visibility = is3D ? Visibility.Visible : Visibility.Collapsed;
            if (_isPromptPreviewExpanded)
                UpdatePromptBoxPreview();
        }

        private void SetVariantCountFromUi(int count)
        {
            if (_syncingUi) return;
            _session.Brief.VariantCount = count;
            SyncFooterUi();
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
            bool ready = _session.HasEffectiveApiKey();
            string model = string.IsNullOrWhiteSpace(_session.ApiConfig.Model)
                ? PackagingApiConfigStore.DefaultImageModel
                : _session.ApiConfig.Model.Trim();

            if (_engineStatusDot != null)
                _engineStatusDot.SetResourceReference(Shape.FillProperty, ready ? "SuccessBrush" : "WarningBrush");

            if (ready)
            {
                if (_genApiStatusTitle != null)
                    _genApiStatusTitle.Text = "已就绪 · " + model;
                if (_openImageApiSettingsBtn != null)
                    _openImageApiSettingsBtn.Content = "更改设置";
            }
            else
            {
                if (_genApiStatusTitle != null)
                    _genApiStatusTitle.Text = "未配置";
                if (_openImageApiSettingsBtn != null)
                    _openImageApiSettingsBtn.Content = "前往设置配置";
            }
        }

        private void UpdatePipelineStripUi()
        {
            bool busy = _session.IsBusy;
            bool hasProduct = _session.HasReferenceRole(ReferenceImageRole.ProductPhoto);
            bool retouchDone = _session.HasRetouchedProduct;
            bool flatDone = _session.HasGeneratedFlatBitmap;
            bool curveDone = _session.HasCurvedSvgOutput;

            // Step 1: 产品图精修
            SetStepDotStyle(_step1Dot, _step1DotText, retouchDone, _session.IsRetouchingProduct);
            if (_step1StatusText != null)
            {
                if (_session.IsRetouchingProduct) _step1StatusText.Text = "精修中…";
                else if (retouchDone) _step1StatusText.Text = "已精修";
                else if (hasProduct) _step1StatusText.Text = "可精修";
                else _step1StatusText.Text = "未上传";
            }
            if (_step1RunBtn != null)
            {
                _step1RunBtn.IsEnabled = !busy;
                _step1RunBtn.Content = retouchDone ? "重修" : "精修";
            }

            // Step 2: 平面位图生成
            bool isGenFlat = busy && !_session.IsRetouchingProduct && !_session.IsOptimizingCurves;
            SetStepDotStyle(_step2Dot, _step2DotText, flatDone, isGenFlat);
            if (_step2StatusText != null)
            {
                if (isGenFlat)
                    _step2StatusText.Text = "生成中…";
                else if (flatDone && _session.LatestFlatBitmap != null && _session.LatestFlatBitmap.Width > 0)
                    _step2StatusText.Text = _session.LatestFlatBitmap.Width + "×" + _session.LatestFlatBitmap.Height;
                else if (flatDone)
                    _step2StatusText.Text = "已生成";
                else
                    _step2StatusText.Text = "待生成";
            }
            if (_step2RunBtn != null)
            {
                _step2RunBtn.IsEnabled = !busy;
                _step2RunBtn.Content = flatDone ? "重绘" : "生成";
            }

            // Step 3: 排版优化转曲
            SetStepDotStyle(_step3Dot, _step3DotText, curveDone, _session.IsOptimizingCurves);
            if (_step3StatusText != null)
            {
                int totalCurves = _session.LastOutlinedCurveCount + _session.LastVectorizedMotifCount;
                if (_session.IsOptimizingCurves)
                    _step3StatusText.Text = "转曲中…";
                else if (curveDone && totalCurves > 0)
                    _step3StatusText.Text = totalCurves + " 曲线";
                else if (curveDone)
                    _step3StatusText.Text = "已转曲";
                else
                    _step3StatusText.Text = "待优化";
            }
            if (_step3RunBtn != null)
            {
                _step3RunBtn.IsEnabled = !busy;
                _step3RunBtn.Content = "转曲";
            }
        }

        private static void SetStepDotStyle(Border dot, TextBlock dotText, bool completed, bool active)
        {
            if (dot != null)
            {
                if (completed)
                {
                    dot.SetResourceReference(Border.BackgroundProperty, "SelectedBg");
                    dot.SetResourceReference(Border.BorderBrushProperty, "BorderBrushStrong");
                }
                else if (active)
                {
                    dot.SetResourceReference(Border.BackgroundProperty, "PrimaryBtnBg");
                    dot.SetResourceReference(Border.BorderBrushProperty, "PrimaryBtnBg");
                }
                else
                {
                    dot.SetResourceReference(Border.BackgroundProperty, "DrawerSurfaceBg");
                    dot.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");
                }
            }
            if (dotText != null)
            {
                if (active)
                    dotText.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBtnFg");
                else if (completed)
                    dotText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                else
                    dotText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            }
        }

        // ==================== Pipeline Actions & Export ====================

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
                ShowBanner("未检测到当前包装刀线", ToastLevel.Warning, "导入 JSON", delegate { PromptImportDielineJson(); });
            }
        }

        private void PromptImportDielineJson()
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "选择包装刀线文件 (.json)";
            dlg.Filter = "刀线参数 (*.json)|*.json|所有文件 (*.*)|*.*";
            if (dlg.ShowDialog() != true)
                return;

            if (_session.LoadDielineFromJsonFile(dlg.FileName, true, false))
            {
                HideBanner();
                FitView();
                PlayCollabShowcaseOnCanvas(false);
            }
        }

        private async void HandleRetouchProductClick()
        {
            if (_session.IsBusy)
                return;

            if (!_session.HasReferenceRole(ReferenceImageRole.ProductPhoto))
            {
                SwitchRightTab("refs");
                _session.NotifyToast("请先上传产品图", ToastLevel.Info);
                return;
            }

            _session.ReloadApiConfigFromDisk();
            if (!_session.HasEffectiveApiKey())
            {
                ShowBanner("未配置图像引擎密钥", ToastLevel.Warning, "前往设置", delegate { _session.OpenUnifiedImageApiSettings(); });
                _session.OpenUnifiedImageApiSettings();
                return;
            }

            HideBanner();
            StartLiveCollabIfVisible("精修产品图");

            RetouchedProductAsset retouched = await _session.RetouchProductPhotoAsync(
                null,
                _session.Brief != null ? _session.Brief.ProductRetouchStyle : "studio_clean",
                null,
                CancellationToken.None);

            if (_detached) return;

            if (retouched != null)
            {
                _showRetouchedPreview = true;
                FinishOrStopCollab(true);
                _session.NotifyToast("产品图精修完成", ToastLevel.Success);
            }
            else
            {
                if (_collabCanvas != null) _collabCanvas.StopImmediate();
                string err = !string.IsNullOrWhiteSpace(_session.LastPipelineError) ? _session.LastPipelineError : "产品图精修失败";
                ShowBanner(err, ToastLevel.Error, "检查设置", delegate { _session.OpenUnifiedImageApiSettings(); });
                _session.NotifyToast(err, ToastLevel.Error);
            }
        }

        private async void HandleOptimizeAndOutlineClick()
        {
            if (_session.IsBusy)
                return;

            ReadContentInputsIntoBrief();
            HideBanner();
            StartLiveCollabIfVisible("优化排版并转曲");

            FlatArtworkRenderResult res = await _session.OptimizeBitmapAndOutlineCurvesAsync(false, null, CancellationToken.None);
            if (_detached) return;

            if (res != null)
            {
                FinishOrStopCollab(false);
                int totalCurves = res.OutlinedCurvePathCount + res.VectorizedMotifPathCount;
                if (totalCurves <= 0)
                    totalCurves = _session.LastOutlinedCurveCount + _session.LastVectorizedMotifCount;
                _session.NotifyToast(totalCurves > 0 ? ("排版转曲完成 · " + totalCurves + " 曲线") : "排版转曲完成", ToastLevel.Success);
            }
            else
            {
                if (_collabCanvas != null) _collabCanvas.StopImmediate();
                string err = !string.IsNullOrWhiteSpace(_session.LastPipelineError) ? _session.LastPipelineError : "排版转曲失败";
                _session.NotifyToast(err, ToastLevel.Error);
            }
        }

        private async void HandlePrimaryGenerateClick()
        {
            if (_session.IsBusy)
            {
                _session.CancelWork();
                if (_collabCanvas != null)
                    _collabCanvas.StopImmediate();
                _session.NotifyToast("已停止生成", ToastLevel.Info);
                return;
            }

            ReadContentInputsIntoBrief();
            _session.ReloadApiConfigFromDisk();

            if (!_session.HasEffectiveApiKey())
            {
                ShowBanner("未配置图像引擎密钥", ToastLevel.Warning, "前往设置", delegate { _session.OpenUnifiedImageApiSettings(); });
                _session.OpenUnifiedImageApiSettings();
                return;
            }

            HideBanner();
            StartLiveCollabIfVisible("生成平面位图");

            string promptOverride = _userEditedCompiledPrompt && !string.IsNullOrWhiteSpace(_compiledPromptOverride)
                ? _compiledPromptOverride
                : null;

            ImageGenerationResponse resp = await _session.GenerateAiAsync(null, CancellationToken.None, promptOverride);
            if (_detached) return;

            if (resp != null && resp.Success)
            {
                FinishOrStopCollab(true);
                int count = resp.Images != null ? resp.Images.Count : 0;
                _session.NotifyToast("已生成 " + count + " 张设计稿", ToastLevel.Success);
            }
            else
            {
                if (_collabCanvas != null)
                    _collabCanvas.StopImmediate();
                if (resp != null && !string.IsNullOrWhiteSpace(resp.ErrorMessage))
                {
                    ShowBanner(resp.ErrorMessage, ToastLevel.Error, "检查设置", delegate { _session.OpenUnifiedImageApiSettings(); });
                    _session.NotifyToast(resp.ErrorMessage, ToastLevel.Error);
                }
            }
        }

        private void StartLiveCollabIfVisible(string phaseText)
        {
            SyncReduceMotionToCollabCanvas();
            if (_session.LatestFlatRender == null && _session.HasDieline)
            {
                _session.RenderOfflineFlatPreview(false, true);
                FitView();
            }
            LayoutCanvasArtwork();
            SyncEnabledAgentsToCollabCanvas();
            if (_collabCanvas != null)
            {
                _collabCanvas.SetArtboardViewportRect(ResolveArtboardViewportRect());
                _collabCanvas.StartLiveAiMode(
                    _session.Dieline,
                    ComputeCurrentNormalizedDielineRect(),
                    _session.GetActiveDesignTitleForCollab(),
                    _session.GetActiveCertificationCodes(),
                    delegate { _session.CancelWork(); });
                if (!string.IsNullOrWhiteSpace(phaseText))
                    _collabCanvas.UpdateLivePhaseText(phaseText);
            }
        }

        private void FinishOrStopCollab(bool resetViewport)
        {
            if (_isHostAiTurnRunning)
            {
                RefreshPreviewCanvas(resetViewport);
                RebuildGalleryStrip();
            }
            else if (_collabCanvas != null && _collabCanvas.IsAnimating)
            {
                _collabCanvas.FinishWithReveal(
                    delegate
                    {
                        if (!_detached)
                        {
                            RefreshPreviewCanvas(resetViewport);
                            RebuildGalleryStrip();
                        }
                    },
                    null);
            }
            else
            {
                if (resetViewport) FitView();
                else RefreshPreviewCanvas(false);
            }
        }

        private void HandleExportCurvedSvgClick()
        {
            try
            {
                ReadContentInputsIntoBrief();
                bool useCurves = _session.Brief == null || _session.Brief.EnableVectorCurveExport;
                PackagingExportResult res = useCurves
                    ? _session.ExportCurvedSvgPackageNow()
                    : _session.ExportFlatPackageNow();
                if (res != null)
                {
                    ShowBanner("已导出转曲 SVG", ToastLevel.Success, "打开目录", delegate { _session.OpenFolderPath(res.OutputDirectory); });
                    _session.NotifyToast("已导出转曲 SVG", ToastLevel.Success);
                }
            }
            catch (Exception ex)
            {
                _session.NotifyToast("导出失败：" + ex.Message, ToastLevel.Error);
            }
        }

        private void HandleExportPngClick()
        {
            try
            {
                ReadContentInputsIntoBrief();
                PackagingExportResult res = _session.ExportCurrentPreviewNow();
                if (res != null)
                {
                    ShowBanner("已导出 PNG", ToastLevel.Success, "打开目录", delegate { _session.OpenFolderPath(res.OutputDirectory); });
                    _session.NotifyToast("已导出 PNG", ToastLevel.Success);
                }
            }
            catch (Exception ex)
            {
                _session.NotifyToast("导出失败：" + ex.Message, ToastLevel.Error);
            }
        }

        private void SyncFooterUi()
        {
            if (_footerSummaryText == null)
                return;

            List<string> segs = new List<string>();
            if (_session.HasDieline)
                segs.Add((_session.Dieline.BoxCode ?? "刀线") + " " + PackagingDesignSession.FormatDimensions(_session.Dieline));
            else
                segs.Add("未同步刀线");

            string model = string.IsNullOrWhiteSpace(_session.ApiConfig.Model)
                ? PackagingApiConfigStore.DefaultImageModel
                : _session.ApiConfig.Model.Trim();
            segs.Add(model);
            _footerSummaryText.Text = string.Join(" · ", segs.ToArray());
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
                        ? "生成平面位图"
                        : "生成 3D 预览";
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
                _rightPanel.Width = Math.Min(RightPanelWidth, Math.Max(290.0, width - 32.0));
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
                _rightPanelCol.Width = _session.IsRightPanelOpen ? new GridLength(RightPanelWidth) : new GridLength(0);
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
                UpdateStudioMatBackdrop();
                UpdateDielineToggleVisuals();
                RebuildCertIconTiles();
                UpdateRetouchSectionUi();
                UpdateGenerateApiStatusCard();
                UpdatePipelineStripUi();
                UpdateBusyAndCtaState();
                RebuildGalleryStrip();
            }));
        }

        internal void DetachFromSession()
        {
            if (_detached) return;
            _detached = true;
            _isViewLoaded = false;
            _isHostAiTurnRunning = false;
            Loaded -= OnViewLoaded;
            Unloaded -= OnViewUnloaded;
            UnsubscribeHostAiActivity();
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
    }
}
